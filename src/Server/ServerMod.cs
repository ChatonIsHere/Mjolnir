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
    private static bool _heart;

    private static readonly AccessTools.FieldRef<HandToHeartInputStructure, Vector3> HeartOffset =
        AccessTools.FieldRefAccess<HandToHeartInputStructure, Vector3>("fromBodyPivotToHeart");
    private static readonly AccessTools.FieldRef<HandToHeartInputStructure, float> HeartReach =
        AccessTools.FieldRefAccess<HandToHeartInputStructure, float>("maxDistanceToHeartSquared");

    // Heartcall's heart spot sat low for players (closer to the stomach): raised and widened, once.
    private static void MoveHeart()
    {
        _heart = true;
        var tree = ProfessionSkillTree.GetProfessionTree(ProgressionPath.Forging);
        foreach (var slot in tree.Slots)
        {
            if (slot.Skill is not HeartCall h || h.InputStructure is not HandToHeartInputStructure heart) continue;
            HeartOffset(heart) += Vector3.up * Config.HeartRaise;
            HeartReach(heart) = Config.HeartRadius * Config.HeartRadius;
            Core.Log.Msg($"Heartcall's heart spot raised {Config.HeartRaise:F2} m, reach {Config.HeartRadius:F2} m.");
            return;
        }
    }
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
        if (!_heart && Skills.Added > 0) Core.Guard("heart", MoveHeart);
        Core.Guard("binding", Binding.Tick);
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
        Core.Guard("hofund", Hofund.Tick);
    }

    private static void PlayerLeft(Player player) => Core.Guard("player left", () =>
    {
        Recall.Left(player);
        Hofund.Left(player);
        Odin.Left(player);
        Regrab.Left(player);
        Binding.Left(player);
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
        if (!IsServer || (Hammers.Count == 0 && Store.Count == 0)) return;
        float dt = Time.fixedDeltaTime;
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
                Binding.TickHammer(b);
                Flight.Tick(b, dt);
                Discharge.Tick(b, dt);
                ThorFlight.Tick(b);
                Forge.Tick(b, dt);
                Lightforge.Tick(b, dt);
                Clap.Tick(b);
                Drop.Tick(b);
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
        if (b.Trial && !b.Flying)
        {
            Hammers.Unbind(b, "its trial throw is over", forget: true);
            return false;
        }
        // An axe blade put on or taken off: it's weighed again and everyone told.
        if (Recipes.AxeOf(b.Pickup) != b.Axe)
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
                // Practising the orb: any valid hammer flies like a bound one, once.
                if (!Skills.Has(player, Skills.Worthy) || Skills.Owns(player, Skills.Worthy) || __instance.Rigidbody == null) return;
                if (__instance.Rigidbody.velocity.magnitude < Config.ThrowSpeed) return;
                var recipe = Recipes.Match(__instance) ?? (Recipes.IsPracticeHammer(__instance) ? Recipes.All[0] : null);
                if (recipe == null) return;
                b = Hammers.Bind(id, player.UserInfo.Username, Hands.Of(interactor.Controller.PlayerController, interactor.Controller) ?? Hand.Right, __instance, recipe, trial: true);
            }
            else if (!Odin.IsOn(id) && (b.Owner != id || !Skills.Has(player, Skills.Worthy))) return;
            // Let go mid-flight: no throw, they just fall (the game's own fall damage).
            if (ThorFlight.Flying(b))
            {
                ThorFlight.End(b, "let go");
                return;
            }
            Odin.Used(player, b);
            Binding.Released(b);
            Flight.Thrown(b, player, __state.Skill, __state.Skill != null ? __state.Multiplier : 1f);
            if (b.Trial && !b.Flying) Hammers.Unbind(b, "it wasn't thrown hard enough", forget: true);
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
