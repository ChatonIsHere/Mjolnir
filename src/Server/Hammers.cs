using System.Collections.Generic;
using Alta.Impact;
using Alta.Networking;
using UnityEngine;

namespace Runeforged;

internal enum Mode
{
    // Lying about, docked or held: ordinary physics.
    Idle,
    // Thrown hard, flying without gravity, looking for a target.
    Thrown,
    // Steering toward a creature (or a player, with PvP on).
    Homing,
    // Called back to its owner's hand.
    Returning,
    // Hanging at grabbing height, handle down, turning slowly (a flick up).
    Hover,
}

// Which hand a weapon is attuned to: each player has one slot per hand.
internal enum Hand : byte
{
    Left,
    Right,
}

internal static class Hands
{
    public static string Name(Hand hand) => hand == Hand.Left ? "left" : "right";

    public static Hand? Parse(string s) => s == "left" ? Hand.Left : s == "right" ? Hand.Right : null;

    public static Controller Controller(PlayerController pc, Hand hand) => pc == null ? null : hand == Hand.Left ? pc.LeftController : pc.RightController;

    public static Hand? Of(PlayerController pc, Controller c) =>
        pc == null || c == null ? null : c == pc.LeftController ? Hand.Left : c == pc.RightController ? Hand.Right : null;

    // The hand holding this item (by its top level), or null.
    public static Hand? Holding(PlayerController pc, Pickup pickup)
    {
        if (pc == null || pickup == null) return null;
        if (Top(pc.RightController) == pickup) return Hand.Right;
        if (Top(pc.LeftController) == pickup) return Hand.Left;
        return null;
    }

    // What this hand holds, by its top level.
    public static Pickup Top(Controller c)
    {
        if (c?.Interactor?.InteractingWith is not Pickup held) return null;
        return held.CraftingPart?.GetTopLevel()?.Pickup ?? held;
    }
}

// Something a flying hammer is steering at.
internal sealed class Target
{
    public uint Id;
    public NetworkEntity Entity;
    public HealthObject Health;
    public Collider Collider;
    public Player Player;

    public bool Alive
    {
        get
        {
            if (Entity == null || Entity.IsBeingDestroyed) return false;
            if (Player != null) return Player.PlayerController != null && Player.PlayerController.IsAlive && Runeforged.Recall.Playing(Player);
            return Health != null && Health.Health > 0f;
        }
    }

    public Vector3 Aim
    {
        get
        {
            if (Player != null) return Player.PlayerController.Head.position - Vector3.up * 0.4f;
            return Collider != null ? Collider.bounds.center : Entity.transform.position;
        }
    }
}

// One bound hammer and everything its flight needs. Nothing here outlives the binding.
internal sealed class Bound
{
    public Pickup Pickup;
    public NetworkEntity Entity;
    public Rigidbody Body;
    public ImpactTool Tool;
    public int Owner;
    public string OwnerName;
    // The owner's hand it's attuned to: only that hand calls it.
    public Hand Hand;
    public HammerRecipe Recipe;
    // Lent to a player practising the orb, for one throw. Never saved.
    public bool Trial;
    // A trial binding that lasts the whole practice (Practice.cs), not just one throw: its skills work as a real one's.
    public bool Lent;

    public Mode Mode;
    public Vector3 LastPosition;
    public float Distance;
    // When it was thrown: an unlocked throw flies without gravity for FreeFlightSeconds.
    public float ThrownAt;
    public Target Lock;
    public float LockStarted;
    public float NextScan;
    public Vector3 Detour;
    // From the handle to the head, in the hammer's own space: which way is head first.
    public Vector3 HeadAxis = Vector3.up;
    public float DetourUntil;
    public readonly HashSet<uint> Targeted = new();
    // Creatures hit this throw (ricochets and pierces get weaker with each), its velocity before the physics step
    // (a pierce carries on with it), and the collider pairs a pass-through switched off until the flight ends.
    public int Hits;
    // Trees a thrown axe has felled or split this throw, and until when the wood it just cut doesn't stop it.
    public int Felled;
    // How far (radians) a sidearm-thrown axe has curved round this throw (Boomerang).
    public float Turned;
    public float CutUntil;
    // From the head's metal (Metals.cs): how fast Thor's charge builds. From the whole hammer's weight, metals
    // included: how it flies (its recipe's profile, weighed) and how far it knocks things back.
    public float ChargeRate = 1f;
    public string Metal = "";
    public float Weight;
    public FlightProfile Flight;
    // A Rope Clump tied on (Tassel.cs), and the true Mjolnir's stream: the trigger held in that hand, the next zap.
    public bool Tassel;
    // An axe blade beside the head (an axe-hammer) and its metal; a charged throw chains once.
    public Alta.Crafting.CraftingPart Axe;
    public string AxeMetal = "";
    // The legendaries, by what the legendary rite made it (its record).
    public bool Stormbreaker => Def == Weapons.Stormbreaker;
    public bool Gungnir => Def == Weapons.Gungnir;
    public bool TrueMjolnir => Def == Weapons.Mjolnir;
    // A legendary's rank (1-3), 0 for the rest.
    public int Rank => Print?.Rank ?? 0;
    public bool Chained;
    // The storm (TownRain) answers the true Mjolnir's hits no oftener than this.
    public float NextStormStrike;
    // Lightning forging: where the head was last step, and when the next strike can count.
    public Vector3 SmithHead;
    public float NextSmith;
    // Its owner's trigger is held on an empty hand (Wire Fire): a call made meanwhile opens Stormbreaker's Bifrost.
    public bool TriggerHeld;
    public float TriggerLetGoAt = -100f; // when the trigger was last let go (Stormbreaker; see Recall.TriggerGrace)

    // The trigger is held for Stormbreaker's Bifrost, or was let go a moment ago: a trigger eased off (or a call
    // that latches just after) still counts.
    public bool TriggerCounts => TriggerHeld || UnityEngine.Time.time - TriggerLetGoAt <= Recall.TriggerGrace;
    // Spun by its strap in its owner's hand (ThorFlight): momentum now, the last real spin and when, and when it was
    // last spun up enough to fly.
    public float SpinMomentum, SpinLast, SpinSeen = -10f, SpinFullAt = -10f;
    // Flying its owner (Thor flight): who, since when, and the next sweep for creatures in the way.
    public Player FlightPlayer;
    public float FlightStart, NextFlightSweep;
    public bool Firing;
    public Controller FireHand;
    public float NextStreamHit;
    public Vector3 LastVelocity;
    // A tumbling throw's spin: about the way it was thrown spinning at first, settling to end over end or flat
    // (SpinFlat), whichever that was nearer.
    public Vector3 SpinAxis;
    public bool SpinFlat;
    public float NextSweep;
    public readonly List<(Collider, Collider)> Ignored = new();
    public PickupBasedSkill ChargedSkill;
    // Charged, it's empowered: the wider cone, more range, higher damage cap.
    public bool Empowered => Overcharged;
    // Stormcaller: held straight up over the head since then (-1: it isn't), until the storm answers.
    public float RaisedSince = -1f;
    // Held up with lightning building on it; the charge (0-1), and until when it lasts once lowered.
    public bool Charging;
    // While it's held up charging, the next bolt down onto it (the only time the sky strikes it, besides abilities).
    public float NextChargeBolt;
    public float Overcharge;
    public float OverchargedUntil;
    // The line drawn while Harpoon or Woodsman's Call drags something (a Runeworks effect).
    public uint Tether;
    public int SentLevel;
    public float ChargeTick;
    // Thor's raise: the charge sound is playing, and the first bolt comes at this time (0: not waiting).
    public float StrikeAt;
    // The handle's collider: its middle is where a hand takes it. Found when it's bound.
    public Collider Grip;
    // All its solid colliders (Flight.Lowest), found when first needed and again after its parts change.
    public Collider[] Solids;
    // Hovering: how far it hangs below its middle (the most seen), and the height it holds, eased (Flight.HoverPoint).
    public float HoverBelow, HoverBase = float.NaN;
    // In the last metre to the hand since then (0: not), for the catch that can't wait any longer.
    public float UprightSince;
    // A call: the catch sound has started (timed to end on the catch), and whether it's being caught now.
    public bool CatchSounded;
    // When the catch sound's catch lands (server time): caught by the handle this close to it is a perfect catch.
    public float CatchDueAt;
    public bool Catching;
    // The next impact of a throw lets the charge out as a lightning blast, bigger the more it built.
    public bool Overcharged => Overcharge > 0f;
    public float ChargedMultiplier = 1f;
    public Player Thrower;

    public Player Caller;
    public Controller CallerHand;
    public float RecallStarted;
    public bool Teleported;
    // Jumps this call: each one after the first lands closer.
    public int Jumps;
    // The jump to the caller comes now: it's too far to fly there inside the hard limit.
    public bool TeleportNow;
    // Where it was when it last made a metre's progress, and when: stuck for long enough, it jumps.
    public Vector3 StuckFrom;
    public float StuckSince;
    // Called from far off under open sky: it climbs to this height first, then arcs down to the caller.
    public bool SkyRoute;
    public float SkyHeight;
    // Called back and out of the caller's sight (looked at again every LookSeconds): it comes faster.
    public bool Unseen;
    public float NextLook;
    // A flick sideways: the way it's sent, until when it's still turning onto it, and until when its lock-on cone is wide.
    public Vector3 DashDirection;
    public float DashUntil;
    public float WideConeUntil;
    // A flick up: hovering until then.
    public float HoverUntil;
    public Player Pulled;
    // Chunks kept loaded for it while it flies and for a while after (Leash), until then.
    public readonly List<Alta.Chunks.Chunk> Leashed = new();
    public float LeashUntil;
    public float NextLeash;

    // Made kinematic because only other players hold it.
    public bool Pinned;
    // Heavy (Drop.cs): held last step, its weight moved toward the head, let go of from a hand and not landed yet (only
    // that can pin), its fall speed last step, and resting on a stunned creature it pins (the creature, the body part it
    // sticks to, where and how turned on that part, where it was last put, its walker's power to give back, the next fresh
    // stun if its own runs out).
    public bool WasHeld, HeadHeavy, Dropped, Resting;
    public float DropVy;
    // When Drop next looks whether it has fallen out of the world.
    public float NextLostLook;
    public NetworkEntity StandOn;
    public Transform StandPart;
    public Vector3 StandOffset, StandRoot;
    public Quaternion StandTurn = Quaternion.identity;
    public float StandPower = 1f, NextRestun;
    // Thunderclap (Clap.cs): the head where it was last measured and when (0: not watching), and the next allowed.
    public Vector3 ClapHead;
    public float ClapAt, NextClap;
    public ImpactTool.OnCollidedHit Collided;
    // Tassel.cs: a Rope Clump held at the handle's end, and when it was last there: let go of there, it ties on.
    public Pickup TieRope;
    // The material (hash) of the rope its tassel was tied from: a dyed rope colours the wrap. 0: plain.
    public uint Wrap;
    public float TieSeen;

    public bool Flying => Mode != Mode.Idle;

    // Its magic item record (tier, legendary, rank); null for a trial throw.
    public Fingerprint Print => Store.Of(Pickup);

    // What weapon it is: the legendary its record says, or else its class's enchanted weapon.
    public Definition Def => Metals.DefOf(Print, Recipe);

    // Whoever threw or called it has this skill (or is in Odin mode): what a throw can do is theirs.
    public bool ThrowerHas(SkillDef s) => Thrower != null && (Skills.Has(Thrower, s) || Odin.IsOn(Thrower));

    // An axe: an enchanted one or Stormbreaker (not a hammer with an axe blade beside its head).
    public bool IsAxe => Recipe.Head.Kind == HeadKind.Axe;

    // A felled tree it drags home (Woodsman's Call), while it's called back.
    public Rigidbody Log;
    // Spearcraft: a skewered creature being dragged in by this caller's call (Harpoon), until then at most; held braced,
    // with where each creature near the point was last look (w: when it may be hit again) and the next look; an end
    // planted for a vault, where and since when, the hand's highest point since PushFromAt, and the next vault allowed.
    public Player HarpoonBy;
    public Controller HarpoonHand;
    public float HarpoonUntil;
    public bool Braced;
    public readonly Dictionary<uint, Vector4> BraceSeen = new();
    public float NextBraceLook, BraceSince = -1f;
    public float PlantedAt = -1f, PushFromAt, NextVault;
    public Vector3 Plant, PushFrom;
    // Gungnir rank III (Odin's mark): the creature marked, until when, and its marker; what it's pointed at now and since
    // when, and the next look. Stormbreaker rank III (Thunder cleave): a charged throw's wall to come, from where.
    public NetworkEntity Marked, MarkAim;
    public float MarkedUntil, MarkAimSince, NextMarkLook;
    public uint MarkFx;
    public bool Cleaving;
    public Vector3 CleaveFrom;

    // Never hurts its owner, nor whoever threw or called it.
    public bool Spares(int player) => player == Owner || (Thrower?.UserInfo != null && Thrower.UserInfo.Identifier == player);
}

// The live bindings: at most one weapon per owner's hand, found by entity or by owner and hand.
internal static class Hammers
{
    private static readonly Dictionary<uint, Bound> ByEntity = new();
    private static readonly Dictionary<long, Bound> BySlot = new();
    private static readonly List<Bound> Scratch = new();

    public static int Count => ByEntity.Count;
    public static IEnumerable<Bound> All => ByEntity.Values;

    public static long Slot(int owner, Hand hand) => ((long)owner << 1) | (byte)hand;

    public static Bound Of(Pickup pickup) =>
        pickup?.Entity != null && ByEntity.TryGetValue(pickup.Entity.Identifier, out var b) ? b : null;

    public static Bound OfEntity(uint id) => ByEntity.TryGetValue(id, out var b) ? b : null;

    public static Bound Of(int owner, Hand hand) => BySlot.TryGetValue(Slot(owner, hand), out var b) ? b : null;

    // Either of the owner's weapons, the right hand's first (for commands that act on "their weapon").
    public static Bound Mine(int owner) => Of(owner, Hand.Right) ?? Of(owner, Hand.Left);

    // A copy to loop over, so a tick can unbind as it goes.
    public static List<Bound> Snapshot()
    {
        Scratch.Clear();
        Scratch.AddRange(ByEntity.Values);
        return Scratch;
    }

    public static Bound Bind(int owner, string ownerName, Hand hand, Pickup pickup, HammerRecipe recipe, bool trial)
    {
        // The weapon that hand already has: nothing changes (its tassel and the rest stay).
        Bound old = null;
        if (!trial && BySlot.TryGetValue(Slot(owner, hand), out old) && old.Pickup == pickup) return old;
        if (old != null) Unbind(old, "a new weapon was attuned to that hand", forget: true);
        if (Of(pickup) is { } taken) Unbind(taken, "it was bound again", forget: true);
        var tool = pickup.GetComponent<ImpactTool>();
        var b = new Bound
        {
            Pickup = pickup,
            Entity = pickup.Entity,
            Body = pickup.Rigidbody,
            Tool = tool,
            Owner = owner,
            OwnerName = ownerName,
            Hand = hand,
            Recipe = recipe,
            Trial = trial,
        };
        Metals.Apply(b);
        b.Grip = Flight.FindGrip(b);
        Runeforged.Tassel.Send(b);
        ByEntity[b.Entity.Identifier] = b;
        if (!trial) BySlot[Slot(owner, hand)] = b;
        b.Entity.DestroyedByScene += Destroyed;
        if (tool != null)
        {
            b.Collided = (collision, _, _) => Flight.Collided(b, collision);
            tool.OnCollided += b.Collided;
        }
        if (!trial)
        {
            Store.Attune(pickup, recipe.Name, owner, ownerName, hand);
            Store.Track(b);
        }
        if (Config.Debug) Core.Log.Msg($"Bound {b.Entity.SafeName} to {ownerName}'s {Hands.Name(hand)} hand ({owner}){(trial ? " for a trial throw" : "")}.");
        return b;
    }

    // Ends a binding. forget = false keeps it in the store, for a hammer whose chunk unloaded.
    public static void Unbind(Bound b, string why, bool forget)
    {
        Flight.Stop(b, endTrial: false);
        Discharge.Stop(b);
        Runeforged.Tassel.Unsent(b);
        if (forget) Runeforged.Tassel.Untie(b);
        Drop.Unstand(b);
        Ranks.Unmark(b);
        Weight.Release(b);
        Stormcall.EndOvercharge(b);
        Leash.Release(b);
        Odin.Forget(b);
        Mining.Forget(b);
        ByEntity.Remove(b.Entity != null ? b.Entity.Identifier : 0);
        if (!b.Trial && BySlot.TryGetValue(Slot(b.Owner, b.Hand), out var current) && current == b) BySlot.Remove(Slot(b.Owner, b.Hand));
        if (b.Entity != null) b.Entity.DestroyedByScene -= Destroyed;
        if (b.Tool != null && b.Collided != null) b.Tool.OnCollided -= b.Collided;
        b.Collided = null;
        b.Targeted.Clear();
        b.Lock = null;
        b.Caller = null;
        b.Pulled = null;
        b.Thrower = null;
        ThorFlight.End(b, "it was unbound");
        if (!b.Trial)
        {
            if (forget) Store.Unattune(b.Owner, b.Hand);
            Store.Changed();
        }
        if (Config.Debug) Core.Log.Msg($"Unbound {b.Entity?.SafeName ?? "a hammer"} from {b.OwnerName}: {why}.");
    }

    private static void Destroyed(NetworkEntity entity, bool isUnload) => Core.Guard("hammer destroyed", () =>
    {
        if (entity == null || !ByEntity.TryGetValue(entity.Identifier, out var b)) return;
        // Unloaded, its record stays attuned (Store parks it) and it's bound again when it loads.
        if (isUnload && !b.Trial) Unbind(b, "its chunk unloaded (parked, still attuned: found again when it loads)", forget: false);
        else Unbind(b, "it was destroyed", forget: true);
    });

    public static void Clear()
    {
        foreach (var b in Snapshot()) Unbind(b, "the server is stopping", forget: false);
    }
}
