using System;
using System.Collections.Generic;
using System.Threading;
using MelonLoader;
using UnityEngine;

namespace Mjolnir;

// Mjolnir's own sounds (bind, charge, catch), played straight through Windows: the game has Unity's audio switched
// off and plays everything through Wwise, and a Wwise bank of our own needs Wwise 2019.2 to build. Each sound follows
// its hammer: louder close by, quieter out to FarMeters, and panned by where it is from your head, worked out each
// frame. A background thread mixes and keeps about AheadBuffers of sound queued, so a game hitch doesn't cut it up; it
// writes nothing while nothing plays. Clips are raw 16-bit mono PCM at Rate, built into the DLL.
internal static class Mixer
{
    private const int Rate = 44100;
    private const int Frames = 1024;      // ~23 ms a buffer
    private const int AheadBuffers = 4;   // ~90 ms queued
    private const float NearMeters = 2f;
    private const float FarMeters = 45f;

    private sealed class Voice
    {
        public SoundId Id;
        public uint Entity;
        public short[] Samples;
        public int Cursor;
        public Transform Follow;
        // Or a fixed point.
        public bool Fixed;
        public Vector3 At;
        public float Started;
        // Set on the main thread each frame, read by the mixer.
        public volatile float Left, Right;
        public volatile bool Stopped;
    }

    private static readonly Dictionary<SoundId, short[]> Clips = new();
    private static readonly List<Voice> Voices = new();
    private static readonly object Gate = new();
    private static readonly Predicate<Voice> Finished = v => v.Stopped || v.Cursor >= v.Samples.Length;
    private static readonly float[] Mix = new float[Frames * 2];
    private static readonly short[] Out = new short[Frames * 2];
    private static Thread _thread;
    private static volatile bool _running;
    private static bool _off;
    private static MelonPreferences_Entry<float> _volume;
    private static MelonPreferences_Entry<string> _device;

    public static void Init()
    {
        var c = MelonPreferences.CreateCategory("MjolnirClient", "Mjolnir (client)");
        _volume = c.CreateEntry("SoundVolume", 0.8f, description: "Mjolnir's own sounds: 0 (off) to 1.");
        _device = c.CreateEntry("SoundDevice", "", description: "Play them on this device (part of its name); empty: the Windows default.");
    }

    public static void Play(SoundId id, uint entity, float offsetSeconds)
    {
        if (_off || _volume == null || _volume.Value <= 0f) return;
        if (ApplicationManager.IsHeadless)
        {
            _off = true;
            return;
        }
        var samples = Clip(id);
        if (samples == null) return;
        var v = new Voice { Id = id, Entity = entity, Samples = samples, Cursor = Mathf.Max(0, (int)(offsetSeconds * Rate)), Follow = Lightning.HeadOf(entity) };
        if (v.Cursor >= samples.Length) return;
        Place(v, Listener());
        lock (Gate)
        {
            foreach (var other in Voices)
                if (other.Id == id && other.Entity == entity) other.Stopped = true;
            Voices.Add(v);
        }
        Start();
    }

    // At a fixed point instead of on a hammer.
    public static void PlayAt(SoundId id, Vector3 at, float offsetSeconds)
    {
        if (_off || _volume == null || _volume.Value <= 0f) return;
        if (ApplicationManager.IsHeadless)
        {
            _off = true;
            return;
        }
        var samples = Clip(id);
        if (samples == null) return;
        var v = new Voice { Id = id, Samples = samples, Cursor = Mathf.Max(0, (int)(offsetSeconds * Rate)), Fixed = true, At = at, Started = Time.time };
        if (v.Cursor >= samples.Length) return;
        Place(v, Listener());
        lock (Gate)
        {
            // Several at once in one place (a group teleport): one thunder, not a stack of them.
            foreach (var other in Voices)
                if (other.Fixed && other.Id == id && Time.time - other.Started < 0.25f && (other.At - at).sqrMagnitude < 36f) return;
            Voices.Add(v);
        }
        Start();
    }

    private static void Start()
    {
        if (_thread != null) return;
        _running = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "Mjolnir sound" };
        _thread.Start();
    }

    public static void Stop(SoundId id, uint entity)
    {
        lock (Gate)
            foreach (var v in Voices)
                if (v.Id == id && v.Entity == entity) v.Stopped = true;
    }

    // Each frame: where each sound is from your head.
    public static void Tick()
    {
        if (_thread == null) return;
        var listener = Listener();
        lock (Gate)
            foreach (var v in Voices) Place(v, listener);
    }

    public static void Clear()
    {
        lock (Gate) Voices.Clear();
    }

    public static void Shutdown()
    {
        _running = false;
        _thread?.Join(500);
        _thread = null;
    }

    private static Transform Listener()
    {
        var cam = Camera.main;
        if (cam != null) return cam.transform;
        return PlayerController.Current != null ? PlayerController.Current.Head : null;
    }

    private static void Place(Voice v, Transform listener)
    {
        float volume = Mathf.Clamp01(_volume?.Value ?? 0f);
        if (listener == null || (v.Follow == null && !v.Fixed))
        {
            v.Left = v.Right = volume * 0.707f;
            return;
        }
        var to = (v.Fixed ? v.At : v.Follow.position) - listener.position;
        float d = to.magnitude;
        float fade = d <= NearMeters ? 1f : Mathf.Clamp01(1f - (d - NearMeters) / (FarMeters - NearMeters));
        fade *= fade;
        // Equal-power pan; centred when it's in your own hand.
        float pan = d > 0.01f ? Vector3.Dot(to / d, listener.right) * Mathf.Clamp01(d) : 0f;
        float angle = (pan + 1f) * Mathf.PI * 0.25f;
        v.Left = Mathf.Cos(angle) * fade * volume;
        v.Right = Mathf.Sin(angle) * fade * volume;
    }

    private static short[] Clip(SoundId id)
    {
        if (Clips.TryGetValue(id, out var samples)) return samples;
        using var stream = typeof(Mixer).Assembly.GetManifestResourceStream($"Mjolnir.Sounds.{id.ToString().ToLowerInvariant()}.pcm");
        if (stream == null)
        {
            Core.Log.Warning($"No {id} sound built in.");
            Clips[id] = null;
            return null;
        }
        var bytes = new byte[stream.Length];
        int read = 0;
        while (read < bytes.Length) read += stream.Read(bytes, read, bytes.Length - read);
        samples = new short[bytes.Length / 2];
        Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * 2);
        Clips[id] = samples;
        return samples;
    }

    private static void Run()
    {
        WaveOut output = null;
        try
        {
            output = WaveOut.Open(Rate, 2, _device.Value);
            Core.Log.Msg($"Mjolnir's sounds play on {output.Name}.");
            while (_running)
            {
                output.Reap();
                while (output.Queued < AheadBuffers && MixChunk()) output.Write(Out, Out.Length);
                Thread.Sleep(5);
            }
        }
        catch (Exception e)
        {
            _off = true;
            Core.Log.Warning($"Mjolnir's sounds are off: {e.Message}");
        }
        finally
        {
            output?.Dispose();
        }
    }

    // One buffer of every playing sound mixed; false if nothing is playing.
    private static bool MixChunk()
    {
        lock (Gate)
        {
            Voices.RemoveAll(Finished);
            if (Voices.Count == 0) return false;
            Array.Clear(Mix, 0, Mix.Length);
            foreach (var v in Voices)
            {
                float l = v.Left, r = v.Right;
                int n = Math.Min(Frames, v.Samples.Length - v.Cursor);
                for (int i = 0; i < n; i++)
                {
                    float s = v.Samples[v.Cursor + i];
                    Mix[i * 2] += s * l;
                    Mix[i * 2 + 1] += s * r;
                }
                v.Cursor += n;
            }
        }
        for (int i = 0; i < Mix.Length; i++) Out[i] = (short)Mathf.Clamp(Mix[i], short.MinValue, short.MaxValue);
        return true;
    }
}
