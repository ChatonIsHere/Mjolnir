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
    // Client to server, the one kind that way: which of your hands are holding something (Entity: 1 left, 2 right).
    // The bank, the shrines and other world things are held only on the client, so the server can't see them; this
    // only switches off that player's own gestures, so a client can't gain anything by lying.
    HandsBusy = 7,
}

internal struct WireMessage
{
    public uint Kind;
    public uint Entity;
    public bool On;
}

// Server-to-client messages, sent on each player's own Player entity so they need nothing but the game. The game
// never uses this entity message type; a client without the mod logs "Unsupported message type" and carries on.
// Clients send only HandsBusy, about themselves: the server refuses anything else.
internal static class Wire
{
    public const EntityMessageType Type = (EntityMessageType)104;

    private static readonly Dictionary<Player, MethodSyncStruct<WireMessage>> Syncs = new();

    // Client: a message for this game.
    public static event Action<WireMessage> Received;
    // Server: a player's client says which of their hands are busy.
    public static event Action<Player, uint> HandsBusy;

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
            (sender, stream, message) => Handle(player, sender, stream, message));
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

    // Client: tell the server about our own player.
    public static void SendToServer(Player me, WireKind kind, uint entity, bool on)
    {
        if (me == null || !Syncs.TryGetValue(me, out var sync)) return;
        Core.Guard("wire send", () => sync.SendToChunks(new WireMessage { Kind = (uint)kind, Entity = entity, On = on }));
    }

    public static void SendToAll(WireKind kind, uint entity, bool on)
    {
        foreach (var pair in Syncs) Send(pair.Key, kind, entity, on);
    }

    private static void Handle(Player owner, IPlayer sender, Stream stream, WireMessage message)
    {
        stream.SerializeBits(ref message.Kind, 4);
        stream.SerializeUnsignedInt(ref message.Entity);
        stream.SerializeBool(ref message.On);
        if (!stream.IsReading) return;
        if (NetworkSceneManager.IsServer)
        {
            if ((WireKind)message.Kind != WireKind.HandsBusy || !ReferenceEquals(sender, owner))
            {
                StreamAuthorityHelper.LogUnauthorizedMessage(sender);
                return;
            }
            var busy = HandsBusy;
            if (busy != null) Core.Guard("hands busy", () => busy(owner, message.Entity & 3u));
            return;
        }
        var received = Received;
        if (received != null) Core.Guard("wire receive", () => received(message));
    }
}
