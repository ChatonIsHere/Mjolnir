using System.Collections.Generic;
using System.Text;
using Alta.Console;
using Alta.Networking;
using UnityEngine;

namespace Mjolnir;

[Module("mjolnir", "Mjolnir: bound, thrown and recalled hammers")]
public static class Commands
{
    [ServerOnly]
    [Command("status", "Bound hammers, and what the mod is keeping track of.")]
    private static string Status()
    {
        var s = new StringBuilder();
        s.Append($"Mjolnir {Core.Version}. Skill {(Skill.Instance != null ? $"in the Forging tree ({Skill.SlotHash})" : "NOT added")}. ")
            .Append($"Bound: {Hammers.Count}, parked (chunk unloaded or not loaded yet): {Store.Parked}, saved: {Store.Count}. ")
            .Append($"Tracking {Targets.Count} creatures, {Recall.Count} recall states, {Binding.Count} bindings being made, {Leash.Count} chunks held for flying hammers, {Knockback.Count} knockbacks sliding, {Odin.Count} admin states, {Regrab.Count} Grippy marks, ")
            .Append($"{Wire.Count} players' message channels. PvP {(Targets.Pvp ? "on" : "off")}. Debug {(Config.Debug ? "on" : "off")}.");
        foreach (var b in Hammers.All)
            s.Append($"\n{b.OwnerName}{(b.Trial ? " (trial)" : "")}: {b.Entity.SafeName}, {b.Mode}, {b.Distance:F1} m flown"
                + $"{(b.Lock != null ? $", locked on {b.Lock.Entity?.SafeName}" : "")}{(b.Pinned ? ", pinned by another player" : "")}"
                + $"{(b.Tassel ? (Tassel.IsTrueMjolnir(b) ? ", the true Mjolnir" : ", tasselled") : "")}{(b.Firing ? ", streaming" : "")}, weight {b.Weight:F2}"
                + $"{(b.Empowered ? $", empowered for {b.EmpoweredUntil - Time.time:F0} s more" : "")}{(b.Overcharged ? $", {b.Overcharge:P0} charged" : "")}, sky {(Sky.Open(b.Body.position) ? "open" : "covered")}, "
                + $"{b.Body.velocity.magnitude:F1} m/s{(b.Body.isKinematic ? ", kinematic" : "")}{(b.Pickup.IsInteractedWith ? ", held" : "")}{(b.Pickup.IsDocked ? ", docked" : "")}, at {b.Body.position:F1}.");
        return s.ToString();
    }

    [ServerOnly]
    [Command("debug", "Log every throw, lock, hit and recall.")]
    private static string Debug(bool on)
    {
        Config.Debug = on;
        return $"Mjolnir debug {(on ? "on" : "off")}.";
    }

    [ServerOnly]
    [Command("bind", "Bind the valid hammer the player holds to them, without the Heartcall ritual.")]
    private static string Bind(Player player)
    {
        var pickup = Held(player);
        if (pickup == null) return $"{player.UserInfo.Username} isn't holding a hammer that can be bound.";
        Hammers.Bind(player.UserInfo.Identifier, player.UserInfo.Username, pickup, Recipes.Match(pickup), trial: false);
        Hits.Celebrate(player);
        Wire.SendToAll(WireKind.Bound, pickup.Entity.Identifier, true);
        return $"Bound {pickup.Entity.SafeName} to {player.UserInfo.Username}.";
    }

    [ServerOnly]
    [Command("unbind", "Unbind the player's hammer.")]
    private static string Unbind(Player player)
    {
        var b = Hammers.OfOwner(player.UserInfo.Identifier);
        if (b != null) Hammers.Unbind(b, "a command", forget: true);
        else Store.Forget(player.UserInfo.Identifier);
        return $"{player.UserInfo.Username} has no bound hammer now.";
    }

    [ServerOnly]
    [Command("give", "Spawn a valid hammer (Hammer Head on Rod Medium, or these handle and head prefabs, the head in this metal) in the player's hand, for testing.")]
    private static string Give(Player player, int handlePrefab = 0, int headPrefab = 0, string headMetal = "")
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        var recipe = Recipes.All[0];
        var at = pc.Head.position + pc.Head.forward * 0.6f;
        uint handleHash = handlePrefab > 0 ? (uint)handlePrefab : recipe.HandlePrefab;
        uint headHash = headPrefab > 0 ? (uint)headPrefab : recipe.HeadPrefab;
        var handle = SpawnHelper.Spawn(handleHash, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.identity);
        var head = SpawnHelper.Spawn(headHash, SpawnData.Default, (Alta.Chunks.Chunk)null, at + Vector3.up * 0.3f, Quaternion.identity);
        if (!string.IsNullOrEmpty(headMetal))
        {
            PhysicalMaterial metal = null;
            foreach (var m in Resources.FindObjectsOfTypeAll<PhysicalMaterial>())
                if (m != null && string.Equals(m.name, headMetal, System.StringComparison.OrdinalIgnoreCase)) metal = m;
            if (metal == null) return $"No metal called {headMetal}.";
            head?.GetComponent<PhysicalMaterialPart>()?.SetMaterial(metal);
        }
        var handlePart = handle?.CommonPickup?.CraftingPart;
        var headPart = head?.CommonPickup?.CraftingPart;
        if (handlePart == null || headPart?.Insert == null) return "Couldn't spawn the parts.";
        bool joined = Join(handlePart, headPart) || Join(headPart, handlePart);
        if (!joined)
            return $"Spawned the parts, but couldn't join them. Head: {Describe(headPart)}. Handle: {Describe(handlePart)}.";
        var top = handlePart.GetTopLevel().Pickup;
        var hand = pc.RightController.Interactor.IsInteracting ? pc.LeftController : pc.RightController;
        if (hand.Interactor.IsInteracting) return $"Spawned {handle.SafeName} in front of {player.UserInfo.Username}; both hands are full.";
        hand.Interactor.StartInteract(top, isFromNetwork: false, isForced: true, isForcingHold: true);
        return $"Spawned {handle.SafeName} in {player.UserInfo.Username}'s hand"
            + $" ({(Recipes.Match(top) != null ? "a valid hammer" : "NOT a valid hammer")}, top part {top.Entity.SafeName}).";
    }

    [ServerOnly]
    [Command("throw", "Throw the player's bound hammer from their head, the way they're looking, at this speed.")]
    private static string Throw(Player player, float speed = 15f)
    {
        var b = Hammers.OfOwner(player.UserInfo.Identifier);
        var pc = player.PlayerController;
        if (b == null || pc == null) return $"{player.UserInfo.Username} has no bound hammer, or no body.";
        if (b.Pickup.IsInteractedWith) b.Pickup.ForceDrop(isForcingClient: true);
        if (b.Pickup.IsDocked) b.Pickup.Undock(null, isScalingBack: true, 1);
        var at = pc.Head.position + pc.Head.forward * 0.8f;
        b.Entity.transform.position = at;
        b.Body.position = at;
        b.Body.isKinematic = false;
        b.Body.velocity = pc.Head.forward * speed;
        b.Entity.ForcePositionSync();
        Flight.Thrown(b, player, null, 1f);
        return b.Flying ? $"Thrown at {speed:F1} m/s." : $"{speed:F1} m/s is too slow for a throw (ThrowSpeed {Config.ThrowSpeed}).";
    }

    [ServerOnly]
    [Command("throwat", "Throw the player's bound hammer toward an entity, turned this many degrees to the side, from their head or from this many metres off, to test homing.")]
    private static string ThrowAt(Player player, int entity, float offsetDegrees = 5f, float speed = 15f, float from = 0f)
    {
        var b = Hammers.OfOwner(player.UserInfo.Identifier);
        var pc = player.PlayerController;
        var target = NetworkSceneManager.Current?.GetEntity((uint)entity);
        if (b == null || pc == null || target == null) return "Need a bound hammer, a body and that entity.";
        if (b.Pickup.IsInteractedWith) b.Pickup.ForceDrop(isForcingClient: true);
        if (b.Pickup.IsDocked) b.Pickup.Undock(null, isScalingBack: true, 1);
        var aim = target.transform.position + Vector3.up * 0.5f;
        var start = pc.Head.position + Vector3.up * 0.3f;
        if (from > 0f)
        {
            // From this far off along the line from the player, at the target's height plus a little.
            var flat = aim - start;
            flat.y = 0f;
            start = aim - flat.normalized * from + Vector3.up * 1f;
        }
        // Thrown with a little arc, as a person would: aimed above the target by a tenth of the distance.
        var lifted = aim + Vector3.up * (0.1f * Vector3.Distance(aim, start) + 0.5f);
        var dir = Quaternion.Euler(0f, offsetDegrees, 0f) * (lifted - start).normalized;
        var at = start + dir * 0.8f;
        b.Entity.transform.position = at;
        b.Body.position = at;
        b.Body.isKinematic = false;
        b.Body.velocity = dir * speed;
        b.Entity.ForcePositionSync();
        Flight.Thrown(b, player, null, 1f);
        return $"Thrown at {target.SafeName}, {Vector3.Distance(at, target.transform.position):F1} m away, {offsetDegrees}° off.";
    }

    [ServerOnly]
    [Command("tassel", "Tie a tassel on the player's bound hammer, or take it off (dropping a Rope Clump), for tests.")]
    private static string TasselCommand(Player player, bool on = true)
    {
        var b = Hammers.OfOwner(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        if (on && !Tassel.Fits(b)) return $"{b.Recipe.Handle.Name} is too long for a tassel.";
        if (on) b.Tassel = true;
        else Tassel.Untie(b);
        Store.Track(b);
        Store.Changed();
        Tassel.Send(b);
        return $"{player.UserInfo.Username}'s hammer: {(b.Tassel ? "tasselled" : "no tassel")}{(Tassel.IsTrueMjolnir(b) ? ", the true Mjolnir" : "")}.";
    }

    [ServerOnly]
    [Command("fire", "Pull or let go of the trigger on the player's bound hammer, as the true Mjolnir's owner would, for tests.")]
    private static string Fire(Player player, bool on = true)
    {
        var b = Hammers.OfOwner(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        Discharge.Set(b, player, on);
        return b.Firing ? $"Streaming ({b.Overcharge:P0} charged)." : $"Not streaming (true Mjolnir {Tassel.IsTrueMjolnir(b)}, {b.Overcharge:P0} charged, flying {b.Flying}).";
    }

    [ServerOnly]
    [Command("drop", "Make the player let go of whatever is in their hands, for tests.")]
    private static string Drop(Player player)
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        pc.LeftController.Interactor.StopInteract(isFromServer: false, isForced: true);
        pc.RightController.Interactor.StopInteract(isFromServer: false, isForced: true);
        return $"{player.UserInfo.Username}'s hands are empty.";
    }

    [ServerOnly]
    [Command("overcharge", "Empower the player's bound hammer and charge it with lightning (0-1, default full), as Thor's raise to the sky would, for tests.")]
    private static string Overcharge(Player player, float level = 1f)
    {
        var b = Hammers.OfOwner(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        b.EmpoweredUntil = Time.time + Config.EmpowerSeconds;
        Binding.SetOvercharge(b, level);
        return $"{player.UserInfo.Username}'s hammer is empowered for {Config.EmpowerSeconds:F0} s and {b.Overcharge:P0} charged.";
    }

    [ServerOnly]
    [Command("find", "List loaded entities whose name contains this (up to 25), with where they are.")]
    private static string Find(string name)
    {
        var s = new StringBuilder();
        int n = 0;
        foreach (var e in Object.FindObjectsOfType<NetworkEntity>())
        {
            if (e == null || e.name.IndexOf(name, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (n++ >= 25) break;
            s.Append($"{e.SafeName} at {e.transform.position:F1}\n");
        }
        return n == 0 ? $"Nothing loaded named like {name}." : s.ToString().TrimEnd();
    }

    [ServerOnly]
    [Command("spawnat", "Spawn a prefab (name or hash) at a point, for setting up tests.")]
    private static string SpawnAt(string prefab, float x, float y, float z, int count = 1)
    {
        var p = uint.TryParse(prefab, out var hash) ? PrefabManager.GetPrefab(hash) : PrefabManager.GetPrefab(prefab);
        if (p == null) return $"No prefab {prefab}.";
        var s = new StringBuilder();
        for (int i = 0; i < Mathf.Clamp(count, 1, 20); i++)
        {
            var at = new Vector3(x, y, z) + (count > 1 ? new Vector3(Random.Range(-2f, 2f), 0f, Random.Range(-2f, 2f)) : Vector3.zero);
            var e = SpawnHelper.Spawn(p, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.identity);
            s.Append(e != null ? e.SafeName + " " : "");
        }
        return $"Spawned {s.ToString().Trim()}.";
    }

    [ServerOnly]
    [Command("hammerparts", "List every part with a hammer-type joint insert, and every part with a slot that takes one: hash, mass, length and impact values, for designing recipes.")]
    private static string HammerParts(string insertFilter = "Hammer")
    {
        var heads = new List<(NetworkPrefab Prefab, Alta.Crafting.JointInsert Insert)>();
        var all = new List<NetworkPrefab>(PrefabManager.AllPrefabs);
        foreach (var p in all)
        {
            if (p?.Entity == null) continue;
            foreach (var insert in p.Entity.GetComponentsInChildren<Alta.Crafting.JointInsert>(true))
                if (insert.Type != null && insert.Type.name.IndexOf(insertFilter, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    heads.Add((p, insert));
        }
        var s = new StringBuilder($"{heads.Count} part(s) with a '{insertFilter}' insert:\n");
        foreach (var (p, insert) in heads)
            s.Append($"  {p.Entity.name} ({p.Hash}): insert {insert.Type.name}, {Stats(p)}\n");
        s.Append("Parts with a slot that takes one:\n");
        foreach (var p in all)
        {
            if (p?.Entity == null) continue;
            var takes = new List<string>();
            foreach (var slot in p.Entity.GetComponentsInChildren<Alta.Crafting.JointSlot>(true))
                foreach (var (head, insert) in heads)
                    if (slot.Supports(insert.Type) && !takes.Contains(head.Entity.name)) takes.Add(head.Entity.name);
            if (takes.Count > 0) s.Append($"  {p.Entity.name} ({p.Hash}): takes {string.Join(", ", takes)}; {Stats(p)}\n");
        }
        return s.ToString();
    }

    [ServerOnly]
    [Command("materials", "List the game's physical materials (metals and the rest): damage, durability, density, conductivity.")]
    private static string Materials(string filter)
    {
        var s = new StringBuilder();
        foreach (var m in Resources.FindObjectsOfTypeAll<PhysicalMaterial>())
        {
            if (m == null || (filter != "*" && m.name.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0)) continue;
            s.Append($"{m.name}: damage x{m.DamageMultiplier:F2}, weight x{m.WeightMultiplier:F2}, tightness x{m.TightnessMultiplier:F2}, durability x{m.DurabilityMultiplier:F2}, density {m.Density:F2}, "
                + $"conducts {m.InternalThermalConductivity:F2}, melts {m.MeltingPoint:F0}, forge x{m.ForgeMultiplier:F2}\n");
        }
        return s.Length > 0 ? s.ToString() : "None.";
    }

    // Weight, longest collider extent, the tool's own damage, and each impactor's health damage by channel.
    private static string Stats(NetworkPrefab p)
    {
        var e = p.Entity;
        var pickup = e.GetComponentInChildren<Pickup>(true);
        float length = 0f;
        foreach (var c in e.GetComponentsInChildren<Collider>(true))
        {
            if (c.isTrigger) continue;
            var scale = c.transform.lossyScale;
            Vector3 size = c switch
            {
                BoxCollider box => box.size,
                CapsuleCollider cap => new Vector3(cap.radius * 2f, cap.height, cap.radius * 2f),
                SphereCollider sph => Vector3.one * sph.radius * 2f,
                MeshCollider mesh when mesh.sharedMesh != null => mesh.sharedMesh.bounds.size,
                _ => Vector3.zero,
            };
            size = Vector3.Scale(size, scale);
            length = Mathf.Max(length, size.x, size.y, size.z);
        }
        var tool = e.GetComponentInChildren<Alta.Impact.ImpactTool>(true);
        var impacts = new List<string>();
        foreach (var g in e.GetComponentsInChildren<Alta.Impact.ImpactGenerator>(true))
        {
            var channels = g.Channels == null ? "?" : string.Join("/", System.Linq.Enumerable.Select(g.Channels, ch => ch != null ? ch.name : "?"));
            impacts.Add($"{channels} {g.HealthDamageModifier:F2}");
        }
        var material = e.GetComponentInChildren<PhysicalMaterialPart>(true)?.PhysicalMaterial;
        return $"{(material != null ? material.name : "no material")}, item weight {(pickup?.Item != null ? pickup.Item.Weight : 0f):F2}, longest collider {length:F2} m"
            + (tool != null ? $", tool damage {tool.Damage:F2}" : "") + (impacts.Count > 0 ? $", impactors {string.Join("; ", impacts)}" : "");
    }

    [ServerOnly]
    [Command("odin", "Turn Odin mode on or off for a player, admin or not (the console is), for tests.")]
    private static string OdinCmd(Player player, bool on) => Odin.Force(player, on);

    [ServerOnly]
    [Command("hover", "Make the player's bound hammer hover, as a flick up would, for tests.")]
    private static string HoverCmd(Player player)
    {
        if (Hammers.OfOwner(player.UserInfo.Identifier) is not { } b) return $"{player.UserInfo.Username} has no bound hammer.";
        Flight.Hover(b, player);
        return b.Mode == Mode.Hover ? "Hovering." : "It's in someone's hand.";
    }

    [ServerOnly]
    [Command("dash", "Send the player's bound hammer off this way (x y z), as a flick would, for tests.")]
    private static string DashCmd(Player player, float x, float y, float z)
    {
        if (Hammers.OfOwner(player.UserInfo.Identifier) is not { } b) return $"{player.UserInfo.Username} has no bound hammer.";
        Flight.Dash(b, player, new Vector3(x, y, z));
        return b.Mode == Mode.Thrown ? "Sent." : "It's in someone's hand.";
    }

    [ServerOnly]
    [Command("tp", "Teleport a player to a point (feet), for setting up tests.")]
    private static string Tp(Player player, float x, float y, float z)
    {
        if (player.PlayerController == null) return $"{player.UserInfo.Username} has no body.";
        player.PlayerController.ForceTeleportTo(new Vector3(x, y, z));
        return $"Sent {player.UserInfo.Username} to {x:F1}, {y:F1}, {z:F1}.";
    }

    [ServerOnly]
    [Command("open", "Find somewhere within 150 m of the player with 30 m clear all round, and send them there, for tests.")]
    private static string Open(Player player)
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        int mask = LayerMask.GetMask("Default", "Terrain");
        var origin = pc.PlayerFeetPosition;
        var rng = new System.Random(1);
        for (int i = 0; i < 400; i++)
        {
            var p = origin + new Vector3((float)(rng.NextDouble() * 300 - 150), 0f, (float)(rng.NextDouble() * 300 - 150));
            if (!Physics.Raycast(p + Vector3.up * 200f, Vector3.down, out var ground, 400f, mask, QueryTriggerInteraction.Ignore)) continue;
            var eye = ground.point + Vector3.up * 1.6f;
            bool clear = true;
            for (int a = 0; a < 360 && clear; a += 30)
                clear = !Physics.Raycast(eye, Quaternion.Euler(0f, a, 0f) * Vector3.forward, 30f, mask, QueryTriggerInteraction.Ignore);
            if (!clear) continue;
            pc.ForceTeleportTo(ground.point);
            return $"Sent {player.UserInfo.Username} to {ground.point:F1}, clear for 30 m all round.";
        }
        return "Nowhere open found nearby.";
    }

    [ServerOnly]
    [Command("hammers", "List every valid hammer loaded, bound or not, and where saved bindings were last seen.")]
    private static string List()
    {
        var s = new StringBuilder();
        foreach (var p in Object.FindObjectsOfType<Pickup>())
        {
            if (Recipes.Match(p) is not { } r) continue;
            var b = Hammers.Of(p);
            s.Append($"{p.Entity.SafeName} {r.Name} at {p.transform.position:F1}, integrity {Store.Integrity(p):F3}, "
                + $"chunk {p.Entity.Chunk?.ChunkIdentifier}{(b != null ? $", bound to {b.OwnerName}" : "")}\n");
        }
        foreach (var p in Store.AllPrints)
            s.Append($"Saved: {p.OwnerName} ({p.Owner}) {p.Recipe} at {p.Position:F1}, integrity {p.Integrity:F3}, chunk {p.Chunk}\n");
        return s.Length == 0 ? "No valid hammers loaded and none saved." : s.ToString().TrimEnd();
    }

    [ServerOnly]
    [Command("recall", "Call the player's hammer back to their right hand, as if they held it out.")]
    private static string Call(Player player)
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        var hand = !pc.RightController.Interactor.IsInteracting ? pc.RightController
            : !pc.LeftController.Interactor.IsInteracting ? pc.LeftController : null;
        if (hand == null) return $"{player.UserInfo.Username}'s hands are both full.";
        return Recall.Trigger(player, hand) ? "Called." : $"{player.UserInfo.Username} has no bound hammer.";
    }

    [ServerOnly]
    [Command("grip", "Show what the server sees of the player's hands: grip, reach, drop and whether each is empty.")]
    private static string Grip(Player player)
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        var head = pc.Head.position;
        string Hand(string name, Controller c)
        {
            var d = c.transform.position - head;
            return $"{name}: grip {Recall.Grip(c):F2}, out {new Vector2(d.x, d.z).magnitude:F2} m, down {-d.y:F2} m, "
                + $"{(c.Interactor.IsInteracting ? "holding " + c.Interactor.InteractingWith.name : "empty")}";
        }
        var aimed = Odin.IsOn(player) ? Odin.Aimed(pc, pc.RightController) : null;
        return Hand("Left", pc.LeftController) + "\n" + Hand("Right", pc.RightController)
            + $"\nState {player.StateManager?.CurrentStateType}{(Recall.Playing(player) ? "" : " (no gestures)")}"
            + (Odin.IsOn(player) ? $", Odin mode: the right arm points at {(aimed != null ? aimed.OwnerName + "'s hammer" : "no hammer")}" : "");
    }

    private static bool Join(Alta.Crafting.CraftingPart into, Alta.Crafting.CraftingPart part)
    {
        if (part.Insert == null) return false;
        foreach (var slot in into.Slots)
            if (!slot.IsUsed && slot.Supports(part.Insert.Type) && slot.TryConnect(part, true)) return true;
        return false;
    }

    private static string Describe(Alta.Crafting.CraftingPart part) =>
        $"insert {part.Insert?.Type?.name ?? "none"}, slots "
        + string.Join(", ", System.Linq.Enumerable.Select(part.Slots,
            s => string.Join("/", System.Linq.Enumerable.Select(s.Types, t => t.name))));

    // The valid hammer in either hand.
    private static Pickup Held(Player player)
    {
        var pc = player.PlayerController;
        if (pc == null) return null;
        foreach (var c in new[] { pc.RightController, pc.LeftController })
            if (c?.Interactor?.InteractingWith is Pickup p && p.CraftingPart?.GetTopLevel()?.Pickup is { } top
                && Recipes.Match(top) != null)
                return top;
        return null;
    }
}
