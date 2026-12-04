using System;
using System.Linq;
using System.Reflection;
using Alta.Crafting;
using Alta.Impact;
using Alta.Intelligence;
using Alta.Networking.Servers;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(Runeforged.ServerMod), "Runeforged", Runeforged.Core.Version, "ChatonIsHere", "https://github.com/ChatonIsHere/Runeforged")]
[assembly: MelonGame("Alta", "A Township Tale")]
[assembly: MelonAdditionalDependencies("CustomSkillsAPI", "Runeworks.Server")]

namespace Runeforged;

// The server build. It does nothing in a client process: install Mjolnir.Client there.
public class ServerMod : MelonMod
{
    public static bool IsServer { get; } =
        Environment.GetCommandLineArgs().Any(a => string.Equals(a, "/start_server", StringComparison.OrdinalIgnoreCase));

    private static bool _subscribed;

    private static float _nextCheck;

    public override void OnInitializeMelon()
    {
        Core.Init(LoggerInstance, HarmonyInstance);
        if (!IsServer)
        {
            LoggerInstance.Warning("This is Runeforged's server build, in a client: it does nothing here. Install Runeforged.Client.");
            return;
        }
        Config.Init();
        Skills.Register();
        Wire.Start();
        Recall.Start();
        Odin.Start();
        Regrab.Start();
        Discharge.Start();
        ThorFlight.Start();
        Hofund.Start();
        Store.Load();

        Core.Patch(AccessTools.Method(typeof(ImpactDetector), nameof(ImpactDetector.OnToolHit)), "Hits",
            typeof(Hits), prefix: nameof(Hits.ToolHit));
        Core.Patch(AccessTools.Method(typeof(Pickup), nameof(Pickup.NetworkStopInteraction)), "Throws",
            typeof(Throws), prefix: nameof(Throws.Prefix), postfix: nameof(Throws.Postfix));
        Core.Patch(AccessTools.Method(typeof(Agent), nameof(Agent.InitializeAsServer)), "Creatures",
            typeof(ServerMod), postfix: nameof(AgentSpawned));
        Core.Patch(AccessTools.Method(typeof(HealthObject), nameof(HealthObject.Initialize)), "Dummies",
            typeof(ServerMod), postfix: nameof(HealthReady));
        Core.Patch(AccessTools.Method(typeof(CraftingPart), nameof(CraftingPart.Crafted)), "Reloads",
            typeof(ServerMod), postfix: nameof(PartCrafted));
        Core.Patch(AccessTools.Method(typeof(Bow), "Awake"), "Bows found again", typeof(ServerMod), postfix: nameof(BowAwake));
        Archery.Start();
        Mining.Start();
        Core.Patch(AccessTools.Method(typeof(Chunker), nameof(Chunker.EvaluateChunk)), "Leash",
            typeof(Leash), prefix: nameof(Leash.Evaluate));
        Core.Patch(AccessTools.Method(typeof(Pickup), nameof(Pickup.DockInto)), "Docks",
            typeof(ServerMod), prefix: nameof(Docking));
        Alta.Console.CommandService.CommandCollection.Collect(Assembly.GetExecutingAssembly());
        LoggerInstance.Msg($"Runeforged {Core.Version} (server).");
    }

    private static void AgentSpawned(Agent __instance) => Targets.Spawned(__instance);

    private static void HealthReady(HealthObject __instance) => Targets.HealthReady(__instance);

    // A flying hammer isn't docked: an automatic dock area (a shop's slots) would take it straight back as it leaves.
    private static bool Docking(Pickup __instance, ref Alta.Inventory.PickupDock.AllowedResult __result)
    {
        if (Hammers.Count == 0 || Hammers.Of(__instance) is not { Flying: true }) return true;
        __result = Alta.Inventory.PickupDock.AllowedResult.Disabled;
        return false;
    }

    private static void BowAwake(Bow __instance) => Core.Guard("bow made", () => Store.BowMade(__instance));

    private static void PartCrafted(CraftingPart __instance, bool isLoad) =>
        Core.Guard("part crafted", () => Store.Crafted(__instance, isLoad));

    public override void OnUpdate()
    {
        if (!IsServer) return;
        if (!_subscribed && ServerHandler.Current != null)
        {
            _subscribed = true;
            ServerHandler.Current.PlayerLeft += PlayerLeft;
        }
        Core.Guard("store", Store.Tick);
        Core.Guard("stormcall", Stormcall.Tick);
        Core.Guard("ritual", Ritual.Tick);
        Core.Guard("legendary sites", Legends.Tick);
        Core.Guard("weight", Weight.TickWhole);
        Core.Guard("archery look", Archery.Look);
        Core.Guard("lodestone", Mining.Pull);
        Core.Guard("odin", Odin.Tick);
        Core.Guard("targets", Targets.Tick);
        Core.Guard("knockback", Knockback.Tick);
        Core.Guard("tassel", Tassel.Tick);
        Core.Guard("share", Share.Tick);
        Core.Guard("lightforge", Lightforge.TickAll);
        Core.Guard("ragnarok", Ragnarok.Tick);
        Core.Guard("storm", Storm.Tick);
        Core.Guard("foes", Foes.Tick);
        Core.Guard("stun", Stun.Tick);
        Core.Guard("timber", Timber.Tick);
        Core.Guard("ranks", Ranks.Tick);
        Core.Guard("hofund", Hofund.Tick);
        Core.Guard("rune marks", RuneMarks.Tick);
        Core.Guard("practice", Practice.Tick);
    }

    private static void PlayerLeft(Player player) => Core.Guard("player left", () =>
    {
        Recall.Left(player);
        Fetch.Left(player);
        Archery.Left(player);
        Mining.Left(player);
        Hofund.Left(player);
        Odin.Left(player);
        Regrab.Left(player);
        Ritual.Left(player);
        Rites.Left(player);
        Practice.Left(player);
        ThorFlight.Left(player);
        Foes.Left(player);
        foreach (var b in Hammers.Snapshot())
        {
            if (b.Caller == player || b.Pulled == player) Flight.Stop(b);
            if (b.Trial && b.Owner == player.UserInfo?.Identifier) Hammers.Unbind(b, "its owner left", forget: true);
        }
    });

    public override void OnFixedUpdate()
    {
        if (!IsServer) return;
        float dt = Time.fixedDeltaTime;
        if (Javelins.Count > 0) Core.Guard("spears", () => Javelins.Tick(dt));
        if (Fetch.Count > 0) Core.Guard("fetch", () => Fetch.Tick(dt));
        if (Archery.Count > 0) Core.Guard("archery", () => Archery.Tick(dt));
        if (Hammers.Count == 0 && Store.Count == 0) return;
        bool check = Time.time >= _nextCheck;
        if (check) _nextCheck = Time.time + 1f;
        foreach (var b in Hammers.Snapshot())
        {
            try
            {
                if (b.Pickup == null || b.Entity == null || b.Entity.IsBeingDestroyed)
                {
                    Hammers.Unbind(b, "it's gone", forget: true);
                    continue;
                }
                if (check && !StillValid(b)) continue;
                Weight.Tick(b, check);
                Stormcall.TickHammer(b);
                Flight.Tick(b, dt);
                Discharge.Tick(b, dt);
                ThorFlight.Tick(b);
                Lightforge.Tick(b, dt);
                if (Mining.IsPick(b)) Mining.Tick(b);
                else Clap.Tick(b);
                Drop.Tick(b);
                Spearcraft.Tick(b);
                Leash.Tick(b);
            }
            catch (Exception e)
            {
                Core.Log.Error($"hammer tick: {e}");
                Flight.Stop(b);
            }
        }
        Core.Guard("recall", Recall.Tick);
    }

    // Taken apart, built into something bigger, or its trial over.
    private static bool StillValid(Bound b)
    {
        if (Recipes.Match(b.Pickup) == null && !(b.Trial && Recipes.IsPracticeHammer(b.Pickup)))
        {
            Hammers.Unbind(b, "it was taken apart", forget: true);
            return false;
        }
        if (b.Trial && !b.Lent && !b.Flying)
        {
            Hammers.Unbind(b, "its trial throw is over", forget: true);
            return false;
        }
        // An axe blade put on or taken off a hammer: it's weighed again and everyone told. (An axe's own head is its b.Axe.)
        if (!b.IsAxe && Recipes.AxeOf(b.Pickup) != b.Axe)
        {
            Metals.Apply(b);
            Tassel.Send(b);
        }
        return true;
    }

    public override void OnApplicationQuit()
    {
        if (!IsServer) return;
        Store.Shutdown();
    }
}

// A bound hammer let go of by its owner: a throw if it's fast enough.
internal static class Throws
{
    internal struct Release
    {
        public bool Relevant;
        public PickupBasedSkill Skill;
        public float Multiplier;
    }

    public static void Prefix(Pickup __instance, Interactor interactor, out Release __state)
    {
        __state = default;
        try
        {
            if (Hammers.Of(__instance) == null && !MaybeHammer(__instance) && !Recipes.IsPracticeHammer(__instance)) return;
            var player = interactor?.Controller?.PlayerController?.NetworkPlayer;
            if (player == null) return;
            // Grippy moving the grip: the grab follows at once.
            if (Regrab.Take(player, __instance))
            {
                if (Config.Debug) Core.Log.Msg($"{player.UserInfo?.Username} slid their grip on a hammer (Grippy): not a throw.");
                return;
            }
            __state.Relevant = true;
            __state.Skill = Hits.Charged(player, __instance, out __state.Multiplier);
        }
        catch (Exception e)
        {
            Core.Log.Error($"release: {e}");
        }
    }

    public static void Postfix(Pickup __instance, Interactor interactor, Release __state)
    {
        if (!__state.Relevant) return;
        Core.Guard("throw", () =>
        {
            var player = interactor?.Controller?.PlayerController?.NetworkPlayer;
            if (player?.UserInfo == null || __instance.IsInteractedWith || __instance.IsDocked) return;
            int id = player.UserInfo.Identifier;
            var b = Hammers.Of(__instance);
            if (b == null)
            {
                // A mundane spear (or one nobody's attuned to) flies as a spear, for anyone.
                if (__instance.Rigidbody != null && __instance.Rigidbody.velocity.magnitude >= Config.ThrowSpeed
                    && Recipes.Match(__instance) is { Head.Kind: HeadKind.Spear } spear && Skills.Practising(player) == null)
                {
                    Javelins.Thrown(__instance, spear, player);
                    return;
                }
                // Practising the orb: any valid hammer flies like a bound one, once.
                if (Skills.Practising(player) is not { } practising || Skills.Owns(player, practising) || __instance.Rigidbody == null) return;
                if (__instance.Rigidbody.velocity.magnitude < Config.ThrowSpeed) return;
                var recipe = Recipes.Match(__instance) ?? (Recipes.IsPracticeHammer(__instance) ? Recipes.All[0] : null);
                if (recipe == null) return;
                b = Hammers.Bind(id, player.UserInfo.Username, Hands.Of(interactor.Controller.PlayerController, interactor.Controller) ?? Hand.Right, __instance, recipe, trial: true);
            }
            else if (!Odin.IsOn(id) && (b.Owner != id || !Skills.CanUse(player, b.Def))) return;
            // Let go mid-flight: no throw, they just fall (the game's own fall damage).
            if (ThorFlight.Flying(b))
            {
                ThorFlight.End(b, "let go");
                return;
            }
            Odin.Used(player, b);
            Flight.Thrown(b, player, __state.Skill, __state.Skill != null ? __state.Multiplier : 1f);
            if (b.Trial && !b.Lent && !b.Flying) Hammers.Unbind(b, "it wasn't thrown hard enough", forget: true);
        });
    }

    // A quick look before anything slower: is the top part one of the recipes' handles?
    private static bool MaybeHammer(Pickup pickup)
    {
        var part = pickup.CraftingPart;
        if (part == null || part.Entity?.Prefab == null) return false;
        return Recipes.CouldBeTop(part.Entity.Prefab.Hash);
    }
}
