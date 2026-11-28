using System;
using System.Collections.Generic;
using Alta.Networking;
using Alta.Networking.Scripts.Player;
using Alta.Serialization;

namespace Mjolnir;

internal enum WireKind : uint
{
    // The hammer is flying under the server's control: no gravity, follow the server at once.
    Flight = 1,
    // You are holding a hammer being called back: follow it.
    Pull = 2,
    // The hammer was just bound: lightning from the sky onto it.
    Bound = 3,
    // The flying hammer just hit something: a burst of sparks.
    Shock = 4,
    // Overcharged (On) or not any more: arcs crackle on the hammer, held or flying.
    Overcharged = 5,
    // An overcharged hammer's impact: lightning from the sky and a blast.
    Explode = 6,
}

internal struct WireMessage
{
    public uint Kind;
    public uint Entity;
    public bool On;
}

// Server-to-client messages, sent on each player's own Player entity so they need nothing but the game. The game
// never uses this entity message type; a client without the mod logs "Unsupported message type" and carries on.
// Clients never send these: the server refuses any that arrive.
internal static class Wire
{
    public const EntityMessageType Type = (EntityMessageType)104;

    private static readonly Dictionary<Player, MethodSyncStruct<WireMessage>> Syncs = new();

    // Client: a message for this game.
    public static event Action<WireMessage> Received;

    public static int Count => Syncs.Count;

    public static void Start()
    {
        Player.OnPlayerAdded += Added;
        Player.OnPlayerRemoved += Removed;
    }

    private static void Added(Player player) => Core.Guard("wire add", () =>
    {
        if (player == null) return;
        Syncs[player] = new MethodSyncStruct<WireMessage>(player, Type,
            (sender, stream, message) => Handle(sender, stream, message));
    });

    private static void Removed(Player player)
    {
        if (player != null) Syncs.Remove(player);
    }

    public static void Send(Player to, WireKind kind, uint entity, bool on)
    {
        if (to == null || !Syncs.TryGetValue(to, out var sync)) return;
        Core.Guard("wire send", () => sync.SendToPlayer(to, new WireMessage { Kind = (uint)kind, Entity = entity, On = on }));
    }

    public static void SendToAll(WireKind kind, uint entity, bool on)
    {
        foreach (var pair in Syncs) Send(pair.Key, kind, entity, on);
    }

    private static void Handle(IPlayer sender, Stream stream, WireMessage message)
    {
        stream.SerializeBits(ref message.Kind, 4);
        stream.SerializeUnsignedInt(ref message.Entity);
        stream.SerializeBool(ref message.On);
        if (!stream.IsReading) return;
        if (NetworkSceneManager.IsServer)
        {
            StreamAuthorityHelper.LogUnauthorizedMessage(sender);
            return;
        }
        var received = Received;
        if (received != null) Core.Guard("wire receive", () => received(message));
    }
}
