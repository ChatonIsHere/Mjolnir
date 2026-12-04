using System.Collections.Generic;
using UnityEngine;

namespace Runeforged;

// Calling back a whole magic item (a sword or a bow: nothing to throw, so not bound): it lifts, flies straight to the
// calling hand with gravity off, and drops into it. Letting go of the grip on the way lets it fall; too long on the way
// (stuck behind something) and it appears in the hand. A legendary's rank brings it faster.
internal static class Fetch
{
    private const float TopSpeed = 14f, Accel = 30f, CatchMeters = 0.45f, GiveUpSeconds = 4f, LetGo = 0.3f;

    private sealed class Call
    {
        public Pickup Item;
        public Rigidbody Body;
        public Player Caller;
        public Controller Hand;
        public float Since, Speed, NextLog, Boost;
    }

    private static readonly List<Call> Calls = new();

    public static int Count => Calls.Count;

    public static bool Flying(Pickup item)
    {
        foreach (var c in Calls)
            if (c.Item == item) return true;
        return false;
    }

    // Its owner calls it to this hand. False if it isn't loaded or can't move.
    public static bool Start(Fingerprint print, Player caller, Controller hand)
    {
        var item = print.Pickup;
        if (item == null || item.Entity == null || item.Entity.IsBeingDestroyed || hand == null || item.Rigidbody == null) return false;
        if (Flying(item)) return true;
        if (item.IsInteractedWith)
        {
            // Already in the caller's hands: nothing to do. In someone else's: it's theirs to take back.
            if (Hands.Holding(caller.PlayerController, item) != null) return true;
            item.ForceDrop(isForcingClient: true);
        }
        if (item.IsDocked) item.Undock(null, isScalingBack: true, 1);
        var body = item.Rigidbody;
        body.isKinematic = false;
        body.useGravity = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        body.WakeUp();
        // A legendary's rank: called back faster.
        Calls.Add(new Call { Item = item, Body = body, Caller = caller, Hand = hand, Since = Time.time, Boost = Legends.Recall(print.Rank) });
        Wire.SendToAll(WireKind.Flight, item.Entity.Identifier, true);
        Core.Log.Msg($"{caller.UserInfo?.Username} called {print.What}.");
        return true;
    }

    public static void Tick(float dt)
    {
        float now = Time.time;
        for (int i = Calls.Count - 1; i >= 0; i--)
        {
            var c = Calls[i];
            if (c.Item == null || c.Item.Entity == null || c.Item.Entity.IsBeingDestroyed || c.Body == null || c.Hand == null
                || c.Caller?.PlayerController == null || c.Item.IsInteractedWith)
            {
                End(i, false);
                continue;
            }
            if (Recall.Grip(c.Hand) < LetGo && !Recall.Forced(c.Caller))
            {
                End(i, false);
                continue;
            }
            var hand = c.Hand.transform.position;
            var to = hand - c.Body.position;
            float d = to.magnitude;
            if (d <= CatchMeters || now - c.Since > GiveUpSeconds)
            {
                if (d > CatchMeters) c.Body.position = hand;
                End(i, true);
                continue;
            }
            // The game turns these back on (resting, or the chunk settling it): kept off for the flight.
            if (c.Body.useGravity) c.Body.useGravity = false;
            if (c.Body.isKinematic) c.Body.isKinematic = false;
            if (Config.Debug && now >= c.NextLog)
            {
                c.NextLog = now + 1f;
                Core.Log.Msg($"Fetching {c.Item.Entity.SafeName}: {d:F1} m off, at {c.Body.velocity.magnitude:F1} m/s.");
            }
            c.Speed = Mathf.Min(TopSpeed * c.Boost, c.Speed + Accel * c.Boost * dt);
            c.Body.velocity = to / d * Mathf.Min(c.Speed, d / Mathf.Max(dt, 0.001f) * 0.5f);
            c.Body.angularVelocity *= 0.9f;
        }
    }

    private static void End(int i, bool caught)
    {
        var c = Calls[i];
        Calls.RemoveAt(i);
        if (c.Body != null) c.Body.useGravity = true;
        if (c.Item?.Entity == null) return;
        Wire.SendToAll(WireKind.Flight, c.Item.Entity.Identifier, false);
        if (!caught) return;
        try
        {
            c.Hand.Interactor.StartInteract(c.Item, isFromNetwork: false, isForced: true, isForcingHold: false);
            if (Config.Debug) Core.Log.Msg($"{c.Caller.UserInfo?.Username} caught their {c.Item.Entity.SafeName}.");
        }
        catch (System.Exception e)
        {
            Core.Log.Warning($"Couldn't put {c.Item.Entity.SafeName} in {c.Caller.UserInfo?.Username}'s hand: {e.Message}");
        }
    }

    public static void Left(Player player)
    {
        for (int i = Calls.Count - 1; i >= 0; i--)
            if (Calls[i].Caller == player) End(i, false);
    }
}
