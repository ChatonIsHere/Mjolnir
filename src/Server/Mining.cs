using System;
using System.Collections.Generic;
using Alta.Impact;
using Alta.Networking;
using HarmonyLib;
using Runeworks;
using UnityEngine;

namespace Runeforged;

// Enchanted picks (design section 2, Mining; section 4, Brokkr's Pick). A pick is bound like a hammer: thrown and called,
// and thrown it mines what it hits with the game's own hit.
// - A thrown pick that hits a boulder gives it the pick's own mining blow (whatever part of it touched), then drops.
// - Vein Splitter: that blow carries on along its way: every boulder within SplitReach behind it takes it too.
// - Grapple: thrown hard into rock or earth, it sticks there; called while stuck, it pulls its owner up to it first.
// - Tremor: slammed down onto the ground in its owner's hand, it shakes the ground: creatures near are knocked down
//   and pushed away, boulders near take a blow.
// - Lodestone: while its owner holds it, loose ore and gems near drift to their feet (each player can turn it off).
// - Brokkr's Pick: a charged strike (Mining Power Strike) on a boulder breaks every boulder within BrokkrReach in sight
//   (rank II: further, through rock) and gathers the ore; from rank III the ore comes out as ingots.
internal static class Mining
{
    private const float SplitReach = 4f, SplitRadius = 0.8f;
    private const float GrappleSpeed = 6f, GrappleNear = 2f;
    private const float TremorCooldown = 6f, TremorRadius = 5f, TremorRocks = 4f, TremorStun = 2f, TremorPush = 1.5f, GroundMeters = 0.35f;
    private const float LodestoneReach = 8f, LodestoneSpeed = 4f, LodestoneSeconds = 0.1f, GatherSeconds = 4f;
    private const float BrokkrReach = 6f, BrokkrFar = 10f, BrokkrCooldown = 10f;

    // Copper, Iron, Gold, Silver and Mythril ore, and the ingot each smelts to; Coal; the gems.
    private static readonly Dictionary<uint, uint> Ingots = new() { [2484] = 32850, [61652] = 23012, [61650] = 30092, [9586] = 23528, [11702] = 24774 };
    private static readonly HashSet<uint> Loose = new() { 2484, 61652, 61650, 9586, 11702, 19658, Rites.CrystalGemBlue, 34986, 41638, 46508 };

    // What practice puts in front of a miner: a boulder to mine (Vein Splitter, Attuned Mining), copper ore to draw in
    // (Lodestone).
    public const uint PracticeBoulder = 45344, PracticeOre = 2484;

    private static readonly Collider[] Found = new Collider[128];
    private static readonly RaycastHit[] Cast = new RaycastHit[32];
    private static readonly HashSet<HealthObject> Done = new();
    private static readonly HashSet<Rigidbody> Pulled = new();
    private static readonly int Earth = LayerMask.GetMask("Terrain");

    // Picks stuck in rock (Grapple), and the leap to one: when it lands, the pick is called.
    private sealed class Anchor
    {
        public Vector3 At;
        public Player Caller;
        public Controller Hand;
        public float CallAt;
    }

    private static readonly Dictionary<Bound, Anchor> Anchors = new();
    // Players who turned Lodestone off for themselves; ore being gathered to a player after Brokkr's strike, until when.
    private static readonly HashSet<int> NoLodestone = new();
    private static readonly Dictionary<int, float> Gathering = new();
    private static readonly Dictionary<int, float> NextBrokkr = new();
    private static float _nextPull;
    // Brokkr's rank III strike under way: what its boulders spawn is smelted.
    private static bool _smelting;
    // A test command's swing counts as charged.
    public static bool PretendCharged;

    public static bool IsPick(Bound b) => b.Recipe.Head.Kind == HeadKind.Pick;

    // Every SpawnHelper.Spawn taking a prefab (boulders drop ore through several of them).
    public static void Start()
    {
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(SpawnHelper)))
        {
            var ps = m.GetParameters();
            if (m.Name == nameof(SpawnHelper.Spawn) && ps.Length > 0 && ps[0].ParameterType == typeof(NetworkPrefab))
                Core.Patch(m, "Brokkr's smelting", typeof(Mining), prefix: nameof(Spawning));
        }
    }

    public static void Lodestone(int player, bool on)
    {
        if (on) NoLodestone.Remove(player);
        else NoLodestone.Add(player);
    }

    private static bool Has(Player p, SkillDef s) => p != null && (Skills.Has(p, s) || Odin.IsOn(p));

    // A boulder: something with health on the mining channel.
    private static bool Rock(ImpactDetector d)
    {
        if (d == null || !d.HasHealth || d.HealthTarget == null || d.HealthTarget.Health <= 0f || d.Channels == null) return false;
        foreach (var c in d.Channels)
            if (c != null && c.name.IndexOf("Mining", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    // The pick's mining impactor (its head, with its material's hardness), or null.
    private static ImpactGenerator Impactor(Bound b, out ImpactChannel channel)
    {
        channel = null;
        if (b.Tool == null) return null;
        foreach (var set in b.Tool.ImpactorsPerCollider.Values)
            foreach (var impactor in set)
            {
                if (impactor == null) continue;
                foreach (var c in impactor.Channels)
                    if (c != null && c.name.IndexOf("Mining", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        channel = c;
                        return impactor;
                    }
            }
        return null;
    }

    // The pick's own mining blow at a point, as the game makes it when the pick hits ore.
    public static ImpactHitWithTool Blow(Bound b, Vector3 at, ImpactDetector on, out uint hardness)
    {
        hardness = 0;
        var impactor = Impactor(b, out var channel);
        if (impactor == null) return null;
        hardness = impactor.HardnessLevel;
        return new ImpactHitWithTool(b.Tool, impactor, on, b.Tool.Damage, 1f, channel, at, Vector3.up);
    }

    // The boulder takes the blow, as a skill's area hit does (the pick must be hard enough for it); outright, it breaks.
    private static bool Strike(ImpactDetector d, ImpactHitWithTool hit, uint hardness, bool outright)
    {
        var health = d.HealthTarget;
        if (d.HardnessLevel > hardness || !Done.Add(health)) return false;
        var was = hit.ImpactDetector;
        hit.ImpactDetector = null;
        float multipliers = hit.Multipliers;
        try
        {
            // Outright: the same blow, made hard enough (as a hit, so whatever drops ore on a hit still does).
            if (outright && hit.HealthDamage > 0f) hit.Multipliers *= (health.Health + 1f) / hit.HealthDamage * 2f;
            health.DetectImpact(hit);
            if (outright && health.Health > 0f) health.ReceiveDamage(health.Health + 1f, 0f, hit);
        }
        finally
        {
            hit.ImpactDetector = was;
            hit.Multipliers = multipliers;
        }
        return true;
    }

    // The boulders (one detector each) within a radius.
    private static List<ImpactDetector> RocksNear(Vector3 at, float radius, List<ImpactDetector> into)
    {
        into.Clear();
        int n = Physics.OverlapSphereNonAlloc(at, radius, Found, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Found[i];
            Found[i] = null;
            if (c == null) continue;
            var d = c.attachedRigidbody != null ? c.attachedRigidbody.GetComponent<ImpactDetector>() : null;
            if (d == null) d = c.GetComponentInParent<ImpactDetector>();
            if (Rock(d) && !into.Contains(d)) into.Add(d);
        }
        return into;
    }

    private static readonly List<ImpactDetector> Rocks = new();

    // Flight.Collided: a thrown pick touched something. A boulder takes its blow (unless the game's own hit already
    // did this throw), the vein splits on with Vein Splitter, and the pick sticks (Grapple) or drops. True if it was a
    // boulder.
    public static bool Bite(Bound b, Collision collision, ImpactDetector detector)
    {
        if (!Rock(detector)) return false;
        var root = detector.HealthTarget.Entity?.PrefabRoot ?? detector.HealthTarget.Entity;
        var at = collision.contactCount > 0 ? collision.GetContact(0).point : b.Body.position;
        var hit = Blow(b, at, detector, out uint hardness);
        if (hit == null) return false;
        Done.Clear();
        if (root != null && b.Targeted.Add(root.Identifier) && Strike(detector, hit, hardness, outright: false) && Config.Debug)
            Core.Log.Msg($"{b.OwnerName}'s thrown pick bites into {root.SafeName}.");
        Done.Add(detector.HealthTarget);
        if (b.ThrowerHas(Skills.VeinSplitter)) Split(b, hit, hardness);
        Done.Clear();
        if (!Stick(b, collision, rock: true)) Flight.Stop(b);
        return true;
    }

    private static void Split(Bound b, ImpactHitWithTool hit, uint hardness)
    {
        var way = b.LastVelocity.sqrMagnitude > 0.01f ? b.LastVelocity.normalized : b.Body.velocity.normalized;
        int split = 0;
        int n = Physics.SphereCastNonAlloc(hit.Point - way * 0.2f, SplitRadius, way, Cast, SplitReach, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Cast[i].collider;
            Cast[i] = default;
            if (c == null) continue;
            var d = c.attachedRigidbody != null ? c.attachedRigidbody.GetComponent<ImpactDetector>() : c.GetComponentInParent<ImpactDetector>();
            if (Rock(d) && Strike(d, hit, hardness, outright: false)) split++;
        }
        if (split > 0) Fx.Play("earth-shards", hit.Point, new FxOptions { Scale = 0.6f });
        RuneMarks.Flare(b.Pickup, Futhark.Fehu);
        Practice.Did(b.Owner, Skills.VeinSplitter);
        if (Config.Debug) Core.Log.Msg($"{b.OwnerName}'s pick splits the vein: {split} more boulder(s) struck.");
    }

    // Hits.ToolHit: a pick in its owner's hand hit something. Brokkr's charged strike on a boulder.
    public static void Swung(Bound b, ImpactDetector detector, ImpactHitWithTool hit)
    {
        if (b.Def != Weapons.Brokkr) return;
        var holder = Weight.Holder(b);
        bool charged = holder?.UserInfo != null && (PretendCharged || Hits.Charged(holder, b.Pickup, out _) != null);
        if (!charged || !Rock(detector) || !Weight.HeldBy(b, b.Owner))
        {
            if (Config.Debug && charged) Core.Log.Msg($"{holder.UserInfo.Username}'s charged strike with Brokkr's Pick: not on a boulder ({detector.HealthTarget?.GetType().Name}) or not in its owner's hand.");
            return;
        }
        int id = holder.UserInfo.Identifier;
        if (NextBrokkr.TryGetValue(id, out float next) && Time.time < next) return;
        NextBrokkr[id] = Time.time + BrokkrCooldown;
        int rank = Mathf.Max(1, b.Rank);
        float reach = rank >= 2 ? BrokkrFar : BrokkrReach;
        var at = hit.Point;
        Done.Clear();
        int broke = 0;
        _smelting = rank >= 3;
        try
        {
            foreach (var d in RocksNear(at, reach, Rocks))
            {
                var aim = d.transform.position;
                if (d != detector && rank < 2 && !Targets.Clear(at + (aim - at).normalized * 0.3f, aim, d.HealthTarget.Entity)) continue;
                if (Strike(d, hit, uint.MaxValue, outright: true)) broke++;
            }
        }
        finally
        {
            _smelting = false;
            Rocks.Clear();
            Done.Clear();
        }
        Gathering[id] = Time.time + GatherSeconds;
        Fx.Play("shockwave", at, new FxOptions { Scale = reach / 3f, Color = new Color(1f, 0.75f, 0.2f, 1f) });
        Fx.Play("rune-circle", at, new FxOptions { Pattern = "star6", Duration = 2f, Scale = 1.5f, Color = new Color(1f, 0.75f, 0.2f, 1f) });
        RuneMarks.Flare(b.Pickup, Futhark.Fehu);
        if (Config.Debug) Core.Log.Msg($"{holder.UserInfo.Username}'s Brokkr's Pick (rank {rank}) breaks {broke} boulder(s) within {reach:F0} m{(rank >= 3 ? ", smelted" : "")}.");
    }

    // Prefix on SpawnHelper.Spawn: while Brokkr's rank III strike breaks boulders, their ore comes out as ingots.
    private static void Spawning(ref NetworkPrefab prefab)
    {
        if (!_smelting || prefab == null || !Ingots.TryGetValue(prefab.Hash, out uint ingot)) return;
        var smelted = PrefabManager.GetPrefab(ingot);
        if (smelted == null) return;
        if (Config.Debug) Core.Log.Msg($"Brokkr's touch: {prefab.name} comes out as {smelted.name}.");
        prefab = smelted;
    }

    // Flight.Collided: a thrown pick with Grapple going hard into rock or earth sticks there. True if it stuck.
    public static bool Stick(Bound b, Collision collision, bool rock = false)
    {
        if (!IsPick(b) || !b.ThrowerHas(Skills.Grapple) || b.LastVelocity.magnitude < GrappleSpeed || collision.collider == null) return false;
        var c = collision.collider;
        bool earth = rock || ((1 << c.gameObject.layer) & Earth) != 0 || c.GetComponentInParent<Alta.Caves.MarchingCubesChunkDisplay>() != null;
        if (!earth) return false;
        var at = collision.contactCount > 0 ? collision.GetContact(0).point : b.Body.position;
        var thrower = b.Thrower;
        Flight.Stop(b);
        b.Body.velocity = Vector3.zero;
        b.Body.angularVelocity = Vector3.zero;
        b.Body.isKinematic = true;
        Anchors[b] = new Anchor { At = at };
        Wire.SendToAll(WireKind.Shock, b.Entity.Identifier, true);
        RuneMarks.Flare(b.Pickup, Futhark.Laguz);
        Practice.Did(b.Owner, Skills.Grapple);
        if (Config.Debug) Core.Log.Msg($"{thrower?.UserInfo?.Username}'s pick sticks in {c.name} at {at:F1}.");
        return true;
    }

    // Flight.Recall: a stuck pick called by its owner pulls them to it first (a leap), then comes to the hand. True if
    // they leap.
    public static bool Pull(Bound b, Player caller, Controller hand)
    {
        if (!Anchors.TryGetValue(b, out var a)) return false;
        // Already on the way up to it.
        if (a.Caller != null) return true;
        var pc = caller?.PlayerController;
        if (pc == null || caller.UserInfo.Identifier != b.Owner || !Has(caller, Skills.Grapple))
        {
            Unstick(b);
            return false;
        }
        var feet = pc.PlayerFeetPosition;
        var flat = new Vector3(a.At.x - feet.x, 0f, a.At.z - feet.z);
        float distance = flat.magnitude - 1f;
        if (distance < GrappleNear && Mathf.Abs(a.At.y - feet.y) < GrappleNear)
        {
            Unstick(b);
            return false;
        }
        float seconds = Mathf.Clamp(Mathf.Max(distance, Mathf.Abs(a.At.y - feet.y)) / 12f, 0.5f, 1.6f);
        // Landing just short of it, a little below it (the hand reaches up to it).
        float rise = a.At.y - 1f - feet.y;
        var v = (distance > 0f ? flat.normalized * (distance / seconds) : Vector3.zero) + Vector3.up * ((rise + 0.5f * 9.8f * seconds * seconds) / seconds);
        Spearcraft.Fly(caller, 0, v, seconds + 1f);
        a.Caller = caller;
        a.Hand = hand;
        a.CallAt = Time.time + seconds;
        RuneMarks.Flare(b.Pickup, Futhark.Laguz);
        if (Config.Debug) Core.Log.Msg($"{caller.UserInfo.Username} pulls on their stuck pick: a leap of {(a.At - feet).magnitude:F1} m.");
        return true;
    }

    private static void Unstick(Bound b)
    {
        if (!Anchors.Remove(b)) return;
        if (b.Body != null && !b.Flying && !b.Pinned && !b.Pickup.IsDocked && !b.Pickup.IsInteractedWith) b.Body.isKinematic = false;
    }

    // Each physics step for a bound pick (after Flight): stuck picks, Tremor's slam, Lodestone.
    public static void Tick(Bound b)
    {
        if (Anchors.TryGetValue(b, out var a))
        {
            if (b.Flying || b.Pickup.IsInteractedWith || b.Pickup.IsDocked) Anchors.Remove(b);
            else
            {
                if (!b.Body.isKinematic) b.Body.isKinematic = true;
                if (a.Caller != null && Time.time >= a.CallAt)
                {
                    var caller = a.Caller;
                    var hand = a.Hand;
                    Unstick(b);
                    if (caller.PlayerController != null && hand != null && !hand.Interactor.IsInteracting) Flight.Recall(b, caller, hand);
                }
            }
        }
        Tremor(b);
    }

    // Tremor: the pick's head coming down hard onto the ground in its owner's hand.
    private static void Tremor(Bound b)
    {
        float now = Time.time;
        var owner = Weight.HeldBy(b, b.Owner) ? Weight.Holder(b) : null;
        if (owner == null || now < b.NextClap || !Has(owner, Skills.Tremor) || !Recipes.Parts(b.Pickup, b.Recipe, out var head, out _))
        {
            b.ClapAt = 0f;
            return;
        }
        if (now < b.ClapAt + 0.05f) return;
        var at = head.transform.position;
        float down = b.ClapAt > 0f ? (b.ClapHead.y - at.y) / (now - b.ClapAt) : 0f;
        b.ClapHead = at;
        b.ClapAt = now;
        if (down < Config.ClapSpeed) return;
        // From above: on a slope the head can go into the ground as it lands.
        if (!Physics.Raycast(at + Vector3.up, Vector3.down, out var ground, 1f + GroundMeters, Earth | 1, QueryTriggerInteraction.Ignore)
            || ground.collider.attachedRigidbody != null)
        {
            if (Config.Debug) Core.Log.Msg($"{owner.UserInfo?.Username}'s pick came down at {down:F1} m/s, but not onto the ground (head at {at:F2}).");
            return;
        }
        b.NextClap = now + TremorCooldown;
        Shake(b, owner, ground.point);
    }

    public static void Shake(Bound b, Player owner, Vector3 at)
    {
        Fx.Play("shockwave", at + Vector3.up * 0.05f, new FxOptions { Scale = TremorRadius / 3f, Color = new Color(0.8f, 0.6f, 0.35f, 1f) });
        Fx.Play("earth-shards", at, new FxOptions { Scale = 1.2f });
        Fx.Play("earth-crack", at, new FxOptions { Scale = TremorRadius / 3f, Silent = true });
        Wire.SendToAll(WireKind.Slam, b.Entity.Identifier, true, level: 1);
        int stunned = 0, struck = 0;
        foreach (var creature in new List<NetworkEntity>(Targets.Near(at, TremorRadius, 2.5f)))
        {
            float t = Mathf.Clamp01(Vector3.Distance(creature.transform.position, at) / TremorRadius);
            Knockback.Push(b, creature, creature.transform.position - at, TremorPush * (1f - t));
            if (Stun.Hit(creature, TremorStun)) stunned++;
        }
        var blow = Blow(b, at, null, out uint hardness);
        if (blow != null)
        {
            Done.Clear();
            foreach (var d in RocksNear(at, TremorRocks, Rocks))
                if (Strike(d, blow, hardness, outright: false)) struck++;
            Rocks.Clear();
            Done.Clear();
        }
        if (owner.UserInfo != null) Practice.Did(owner.UserInfo.Identifier, Skills.Tremor);
        if (Config.Debug) Core.Log.Msg($"{owner.UserInfo?.Username}'s pick shakes the ground (Tremor): {stunned} stunned, {struck} boulder(s) struck.");
    }

    // Each frame: loose ore and gems drift to players holding their attuned pick with Lodestone (or gathering after
    // Brokkr's strike).
    public static void Pull()
    {
        float now = Time.time;
        if (now < _nextPull) return;
        _nextPull = now + LodestoneSeconds;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null || player.PlayerController is not { } pc) continue;
            int id = player.UserInfo.Identifier;
            bool gathering = Gathering.TryGetValue(id, out float until) && now < until;
            if (!gathering) Gathering.Remove(id);
            if (!gathering && !(Config.Lodestone && !NoLodestone.Contains(id) && Has(player, Skills.Lodestone) && HoldsPick(pc, id))) continue;
            if (Draw(pc.PlayerFeetPosition + Vector3.up * 0.3f) > 0 && !gathering) Practice.Did(id, Skills.Lodestone);
        }
    }

    private static bool HoldsPick(PlayerController pc, int id)
    {
        foreach (var c in new[] { pc.LeftController, pc.RightController })
            if (Hammers.Of(Hands.Top(c)) is { } b && b.Owner == id && IsPick(b)) return true;
        return false;
    }

    // Loose ore and gems near drift to it: how many moved.
    private static int Draw(Vector3 to)
    {
        int moved = 0;
        Pulled.Clear();
        int n = Physics.OverlapSphereNonAlloc(to, LodestoneReach, Found, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = Found[i];
            Found[i] = null;
            var body = c != null ? c.attachedRigidbody : null;
            if (body == null || body.isKinematic || !Pulled.Add(body)) continue;
            var pickup = body.GetComponent<Pickup>();
            if (pickup?.Entity?.Prefab == null || !Loose.Contains(pickup.Entity.Prefab.Hash) || pickup.IsInteractedWith || pickup.IsDocked) continue;
            var way = to - body.position;
            float d = way.magnitude;
            if (d < 0.6f) continue;
            body.velocity = way / d * Mathf.Min(LodestoneSpeed, d * 2f);
            moved++;
        }
        Pulled.Clear();
        return moved;
    }

    public static void Forget(Bound b) => Anchors.Remove(b);

    public static void Left(Player player)
    {
        if (player?.UserInfo == null) return;
        Gathering.Remove(player.UserInfo.Identifier);
        NextBrokkr.Remove(player.UserInfo.Identifier);
        foreach (var a in Anchors.Values)
            if (a.Caller == player) a.Caller = null;
    }
}
