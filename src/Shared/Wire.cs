using System;
using System.Collections.Generic;
using Alta.Networking;
using Alta.Networking.Scripts.Player;
using Alta.Serialization;

namespace Runeforged;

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
    // Server to client: a line for the admin tablet (what happened, or why not); On: news for everyone (Ragnarok).
    Note = 13,
    // Server to client: one of Runeforged's own sounds (Level: which SoundId) on this hammer, from Millis into it (On),
    // or stop it (not On).
    Sound = 14,
    // Client to server: Grippy (a client-only sliding-grip mod) is about to re-report this hand's grip on the item
    // (Entity) as a drop and a grab. That drop isn't a throw. It only touches the sender's own next release of that
    // item, so a client that lies loses a throw at most.
    Regrab = 15,
    // Server to client: a heavy hammer knocks you back (PvP) by this much (Text "x,y,z", metres) over Millis.
    Knockback = 16,
    // Server to client: this hammer is bound (On) with these Tassel.Flags (Level), or no longer (not On). Sent when it
    // changes and again every 10 s, for players who join or come into range. Millis: the tassel wrap's material hash.
    State = 17,
    // Client to server: the trigger is down (On) or up on this hammer (Entity), held by its owner. The server checks
    // it's the true Mjolnir, charged and held, before anything streams.
    Fire = 18,
    // Server to client: this hammer's lightning streams to an entity (Text: its id) or a point (Text "x,y,z"), or
    // stops (not On). Mjolnir from rank II: "id|id", forking on from the first to the second.
    Stream = 19,
    // Server to client: a charged axe's chain lightning from it through these entities in order (Text: ids).
    Chain = 20,
    // Server to client: the Bifrost carries you up (On, before it moves you) or lowers you (not On, once you've
    // arrived), over Millis, from Text metres up.
    Lift = 21,
    // Client to server: how spun up the strapped hammer in your hand is (Level 0-100) and round which way it circles
    // (Text "x,y,z"), sent as it changes.
    Spin = 22,
    // Client to server: a hard thrust after a spin asks to fly that way (On, Text "x,y,z"), or the flight is over
    // (not On: landed). The server checks the skill, strap, hold and spin before anything happens.
    Launch = 23,
    // Server to client: fly (On) from where you are at this velocity, bending down at this gravity, for at most this
    // long (Text "vx,vy,vz,gravity,seconds"), holding the hammer (Entity; 0: nothing held, a Harpoon leap); or stop
    // flying (not On). Thor flight, and a spear's Vault.
    Fly = 24,
    // Server to client: your call worked, the hammer is coming to this hand (Level: 1 left, 2 right). Felt in the hand.
    Called = 25,
    // Server to client: someone else's hammer is being spun (On, Level 0-100, Text: the axis "x,y,z"), or stopped (not
    // On), so every game shows it whirling round their hand.
    SpinShow = 26,
    // Server to client: in a storm (TownRain), the true Mjolnir's hit brought lightning down from the sky onto these
    // entities (Text: ids).
    StormStrike = 27,
    // Client to server: this player's own settings (Entity: bit 1, call with a double grip; bit 2, Lodestone), sent on
    // change and every 30 s. They only change how things work for the sender.
    Prefs = 28,
    // Server to client: the hammer hit the ground hard (Level 1: a heavy hammer's thud; 2: a Thunderclap).
    Slam = 29,
    // Server to client: two touching hammers (Entity and Text: the other's id) just shared their charge: an arc between.
    Share = 30,
    // Both ways, Hofund on the Bifrost bridge. Server to client: you're holding Hofund on the bridge and can send
    // everyone on it somewhere (On), or not any more. Client to server: pulled the trigger aiming at a destination
    // (Text: its id, or "back"). The server checks the sword, the skill and the bridge before anyone goes.
    Hofund = 31,
    // Server to client: this loaded item is magic (On) with these runes (Text "legend;rank;rune,rune,...;glow bits",
    // RuneMarks.cs), or no longer (not On). Sent when it changes and again every 10 s.
    // (The kind goes in 6 bits: 63 is the last.)
    Magic = 32,
    // Server to client: Hofund's Heimdall's sight (rank II): these creatures and players (Text: ids, a player's with a P
    // in front) are within reach of the Hofund you hold; mark them through walls until the next (every half second).
    Sight = 33,
    // Server to client: this arrow (Entity) is guided (On): Text "target,degrees a second" (Archery.cs), so its game
    // steers it the same way as it flies; not On, no longer.
    Arrow = 34,
    // Server to client: one of this magic item's runes flares (Level: the rune's futhark number), as what it stands for
    // fires.
    Flare = 35,
}

// What a bound hammer has (Wire State's Level).
[System.Flags]
internal enum HammerFlags : uint
{
    None = 0,
    Tassel = 1,
    TrueMjolnir = 2,
    // An axe blade beside the head.
    Axe = 4,
    Stormbreaker = 8,
    // Only in the copy sent to its owner: this one is yours (so your game knows what the trigger calls).
    Yours = 16,
    // Only in the owner's copy too: they have Stormrider (flight and the glide). The flags go in 7 bits: 64 is the last.
    Rider = 32,
}

// Runeforged's own sounds. Each is timed against what it goes with, which the server holds back to match.
internal enum SoundId : uint
{
    // The old binding sound: no longer sent (the shrine attunement is Runeworks'), kept so the ids stay put.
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
        kind is WireKind.HandsBusy or WireKind.Odin or WireKind.List or WireKind.Act or WireKind.Regrab or WireKind.Fire
            or WireKind.Spin or WireKind.Launch or WireKind.Prefs or WireKind.Hofund;

    private static bool HasText(WireKind kind) => kind is WireKind.Row or WireKind.Act or WireKind.Note or WireKind.Knockback or WireKind.Stream or WireKind.Chain or WireKind.StormStrike or WireKind.Lift
        or WireKind.Launch or WireKind.Fly or WireKind.Spin or WireKind.SpinShow or WireKind.Share or WireKind.Hofund or WireKind.Magic or WireKind.Sight or WireKind.Arrow;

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

    // Server: start (from millis in) or stop one of Runeforged's sounds on a hammer, for everyone.
    public static void Sound(SoundId id, uint entity, bool on, float fromSeconds = 0f)
    {
        uint millis = (uint)Math.Min(4095, Math.Max(0, (int)(fromSeconds * 1000f)));
        foreach (var pair in Syncs) Send(pair.Key, WireKind.Sound, entity, on, level: (uint)id, millis: millis);
    }

    // Client: to the server, about our own player.
    public static void SendToServer(Player me, WireKind kind, uint entity, bool on, string text = null, uint level = 0)
    {
        if (me == null || !Syncs.TryGetValue(me, out var sync)) return;
        Core.Guard("wire send", () => sync.SendToChunks(new WireMessage { Kind = (uint)kind, Entity = entity, On = on, Text = text, Level = level }));
    }

    public static void SendToAll(WireKind kind, uint entity, bool on, uint level = 0, string text = null)
    {
        foreach (var pair in Syncs) Send(pair.Key, kind, entity, on, text, level);
    }

    private static void Handle(Player owner, IPlayer sender, Stream stream, WireMessage message)
    {
        // 6 bits: kinds up to 63 (fewer would cut the higher kinds down to their low bits).
        stream.SerializeBits(ref message.Kind, 6);
        stream.SerializeUnsignedInt(ref message.Entity);
        stream.SerializeBool(ref message.On);
        if (HasText((WireKind)message.Kind))
        {
            message.Text ??= "";
            stream.SerializeString(ref message.Text, Stream.StringEncoding.UTF8);
        }
        if ((WireKind)message.Kind is WireKind.Overcharged or WireKind.Sound or WireKind.State or WireKind.Spin or WireKind.Called or WireKind.SpinShow or WireKind.Slam) stream.SerializeBits(ref message.Level, 7);
        if ((WireKind)message.Kind is WireKind.Sound or WireKind.Knockback or WireKind.Lift) stream.SerializeBits(ref message.Millis, 12);
        // A bound hammer's tassel wrap: the material it was tied from (0: plain rope).
        if ((WireKind)message.Kind is WireKind.State) stream.SerializeBits(ref message.Millis, 16);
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
        // (Odin and Hofund go both ways.)
        if (IsFromClient(kind) && kind is not (WireKind.Odin or WireKind.Hofund)) return;
        var received = Received;
        if (received != null) Core.Guard("wire receive", () => received(message));
    }
}
