using System;
using System.Collections.Generic;
using Alta.Networking;
using Alta.Networking.Scripts.Player;
using Alta.Serialization;

namespace Mjolnir;

internal enum WireKind : uint
{
    // Server to client.
    // The hammer is flying under the server's control: no gravity, follow the server at once.
    Flight = 1,
    // You are holding a hammer being called back: follow it.
    Pull = 2,
    // The hammer was just bound: lightning from the sky onto it.
    Bound = 3,
    // The flying hammer just hit something: a burst of sparks.
    Shock = 4,
    // How charged with lightning the hammer is (Level 0-100; 0 and On false: not at all): arcs crackle on it.
    Overcharged = 5,
    // An overcharged hammer's impact: lightning from the sky and a blast.
    Explode = 6,

    // Client to server: which of your hands are holding something (Entity: 1 left, 2 right). The bank, the shrines
    // and other world things are held only on the client, so the server can't see them; this only switches off that
    // player's own gestures, so a client can't gain anything by lying.
    HandsBusy = 7,

    // Server to client: you are an admin here (On), or not any more. The admin tablet app shows only then.
    Admin = 8,
    // Both ways: client asks for Odin mode on or off (On); the server says what it is now.
    Odin = 9,
    // Client asks for the list of bound hammers; the server answers with List (Entity: how many rows) then the Rows.
    List = 10,
    // Server to client: one bound hammer, as tab-separated fields (the row format in Odin.cs).
    Row = 11,
    // Client to server: do this (Text) to the hammer bound to this owner (Entity). Admins only.
    Act = 12,
    // Server to client: a line for the admin tablet (what happened, or why not).
    Note = 13,
    // Server to client: one of Mjolnir's own sounds (Level: which SoundId) on this hammer, from Millis into it (On),
    // or stop it (not On).
    Sound = 14,
    // Server to client: a bolt from the sky onto a point (Text: "x y z"), with the bind sound's thunder from Millis
    // into it. Only looks: nothing is hurt or changed. The last kind the 4 bits hold.
    Strike = 15,
}

// Mjolnir's own sounds. Each is timed against what it goes with, which the server holds back to match.
internal enum SoundId : uint
{
    // From the raise to the sky; the bolt and the binding come BindStrikeSeconds in.
    Bind = 1,
    // A called hammer; the catch comes CatchLeadSeconds in.
    Catch = 2,
    // Thor's raise; the first bolt comes ChargeStrikeSeconds in.
    Charge = 3,
}

internal struct WireMessage
{
    public uint Kind;
    public uint Entity;
    public bool On;
    public string Text;
    public uint Level;
    public uint Millis;
}

// Messages on each player's own Player entity, so they need nothing but the game. The game never uses this entity
// message type; a client without the mod logs "Unsupported message type" and carries on. The server takes only the
// client kinds, and only from the player whose entity it is; everything they ask for is checked there.
internal static class Wire
{
    public const EntityMessageType Type = (EntityMessageType)104;

    private static readonly Dictionary<Player, MethodSyncStruct<WireMessage>> Syncs = new();

    // Client: a message from the server.
    public static event Action<WireMessage> Received;
    // Server: a message from a player's own client.
    public static event Action<Player, WireMessage> FromClient;

    public static int Count => Syncs.Count;

    private static bool IsFromClient(WireKind kind) =>
        kind is WireKind.HandsBusy or WireKind.Odin or WireKind.List or WireKind.Act;

    private static bool HasText(WireKind kind) => kind is WireKind.Row or WireKind.Act or WireKind.Note or WireKind.Strike;

    public static void Start()
    {
        Player.OnPlayerAdded += Added;
        Player.OnPlayerRemoved += Removed;
    }

    private static void Added(Player player) => Core.Guard("wire add", () =>
    {
        if (player == null) return;
        Syncs[player] = new MethodSyncStruct<WireMessage>(player, Type,
            (sender, stream, message) => Handle(player, sender, stream, message));
    });

    private static void Removed(Player player)
    {
        if (player != null) Syncs.Remove(player);
    }

    // Server: to that player's game.
    public static void Send(Player to, WireKind kind, uint entity, bool on, string text = null, uint level = 0, uint millis = 0)
    {
        if (to == null || !Syncs.TryGetValue(to, out var sync)) return;
        Core.Guard("wire send", () => sync.SendToPlayer(to, new WireMessage { Kind = (uint)kind, Entity = entity, On = on, Text = text, Level = level, Millis = millis }));
    }

    // Server: start (from millis in) or stop one of Mjolnir's sounds on a hammer, for everyone.
    public static void Sound(SoundId id, uint entity, bool on, float fromSeconds = 0f)
    {
        uint millis = (uint)Math.Min(4095, Math.Max(0, (int)(fromSeconds * 1000f)));
        foreach (var pair in Syncs) Send(pair.Key, WireKind.Sound, entity, on, level: (uint)id, millis: millis);
    }

    // Client: to the server, about our own player.
    public static void SendToServer(Player me, WireKind kind, uint entity, bool on, string text = null)
    {
        if (me == null || !Syncs.TryGetValue(me, out var sync)) return;
        Core.Guard("wire send", () => sync.SendToChunks(new WireMessage { Kind = (uint)kind, Entity = entity, On = on, Text = text }));
    }

    // Server: a bolt onto that point for everyone, with the thunder from that far into the bind sound.
    public static void Strike(UnityEngine.Vector3 at, float fromSeconds)
    {
        string text = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F2} {1:F2} {2:F2}", at.x, at.y, at.z);
        uint millis = (uint)Math.Min(4095, Math.Max(0, (int)(fromSeconds * 1000f)));
        foreach (var pair in Syncs) Send(pair.Key, WireKind.Strike, 0, true, text, millis: millis);
    }

    public static void SendToAll(WireKind kind, uint entity, bool on, uint level = 0)
    {
        foreach (var pair in Syncs) Send(pair.Key, kind, entity, on, level: level);
    }

    private static void Handle(Player owner, IPlayer sender, Stream stream, WireMessage message)
    {
        stream.SerializeBits(ref message.Kind, 4);
        stream.SerializeUnsignedInt(ref message.Entity);
        stream.SerializeBool(ref message.On);
        if (HasText((WireKind)message.Kind))
        {
            message.Text ??= "";
            stream.SerializeString(ref message.Text, Stream.StringEncoding.UTF8);
        }
        if ((WireKind)message.Kind is WireKind.Overcharged or WireKind.Sound) stream.SerializeBits(ref message.Level, 7);
        if ((WireKind)message.Kind is WireKind.Sound or WireKind.Strike) stream.SerializeBits(ref message.Millis, 12);
        if (!stream.IsReading) return;
        var kind = (WireKind)message.Kind;
        if (NetworkSceneManager.IsServer)
        {
            if (!IsFromClient(kind) || !ReferenceEquals(sender, owner))
            {
                StreamAuthorityHelper.LogUnauthorizedMessage(sender);
                return;
            }
            var from = FromClient;
            if (from != null) Core.Guard("wire from client", () => from(owner, message));
            return;
        }
        if (kind is WireKind.HandsBusy or WireKind.List or WireKind.Act) return;
        var received = Received;
        if (received != null) Core.Guard("wire receive", () => received(message));
    }
}
