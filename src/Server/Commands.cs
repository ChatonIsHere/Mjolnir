using System.Collections.Generic;
using System.Text;
using Alta.Console;
using Alta.Networking;
using UnityEngine;

namespace Runeforged;

[Module("runeforged", "Runeforged: enchanted and legendary weapons")]
[Alias("rf")]
public static class Commands
{
    [ServerOnly]
    [Command("status", "Bound hammers, and what the mod is keeping track of.")]
    private static string Status()
    {
        var s = new StringBuilder();
        s.Append($"Runeforged {Core.Version}. Skills {(Skills.Added > 0 ? $"added ({string.Join(", ", System.Linq.Enumerable.Select(Skills.All, x => $"{x.Name} in {x.Tree}"))})" : "NOT added")}. ")
            .Append($"Bound: {Hammers.Count}, parked (chunk unloaded or not loaded yet): {Store.Parked}, saved: {Store.Count}. ")
            .Append($"Tracking {Targets.Count} creatures, {Recall.Count} recall states, {Ritual.Count} players at shrines, {Stormcall.Count} practising, {Leash.Count} chunks held for flying hammers, {Knockback.Count} knockbacks sliding, {Odin.Count} admin states, {Regrab.Count} Grippy marks, {Foes.Count} fights, {Stun.Count} stunned, {Drop.Pinning} pinning, ")
            .Append($"{Wire.Count} players' message channels. PvP {(Targets.Pvp ? "on" : "off")}, players targeted: {Config.PlayerTargets}. Debug {(Config.Debug ? "on" : "off")}.")
            .Append(Storm.Strength > 0f ? $" Storm: {Storm.What}, Thor's lightning x{Storm.Boost:F2}." : "");
        foreach (var b in Hammers.All)
            s.Append($"\n{b.OwnerName} ({Hands.Name(b.Hand)}){(b.Trial ? " (trial)" : "")}: {b.Def.Name}, {b.Entity.SafeName}, {b.Mode}, {b.Distance:F1} m flown"
                + $"{(b.Lock != null ? $", locked on {b.Lock.Entity?.SafeName}" : "")}{(b.Pinned ? ", pinned by another player" : "")}"
                + $"{(b.Tassel ? (Tassel.IsTrueMjolnir(b) ? ", the true Mjolnir" : ", tasselled") : "")}{(b.Stormbreaker ? ", Stormbreaker" : b.Axe != null ? $", {b.AxeMetal} axe-hammer" : "")}{(b.Firing ? ", streaming" : "")}, weight {b.Weight:F2}"
                + $"{(b.Overcharged ? $", {b.Overcharge:P0} charged" : "")}, sky {(Sky.Open(b.Body.position) ? "open" : "covered")}, "
                + $"{b.Body.velocity.magnitude:F1} m/s{(b.Body.isKinematic ? ", kinematic" : "")}{(b.Pickup.IsInteractedWith ? ", held" : "")}{(b.Pickup.IsDocked ? ", docked" : "")}, at {b.Body.position:F1}"
                + $"{(Flight.Clearance(b) is float c && !float.IsNaN(c) ? $", handle {c:F2} m off the ground" : "")}{(ThorFlight.Flying(b) ? ", flying its owner" : "")}"
                + $"{(ThorFlight.Momentum(b) > 0f ? $", spun {ThorFlight.Momentum(b):P0}" : "")}.");
        return s.ToString();
    }

    [ServerOnly]
    [Command("debug", "Log every throw, lock, hit and recall.")]
    private static string Debug(bool on)
    {
        Config.Debug = on;
        return $"Runeforged debug {(on ? "on" : "off")}.";
    }

    [ServerOnly]
    [Alias("attune")]
    [Command("bind", "Bind the valid hammer the player is holding (in that hand: left or right; either if not given) to that hand, without the ritual.")]
    private static string Bind(Player player, string hand = "either")
    {
        var only = Hands.Parse(hand);
        if (only == null && hand != "either") return "left, right or either";
        var pickup = Held(player, only);
        if (pickup == null) return $"{player.UserInfo.Username} isn't holding a hammer that can be bound{(only == null ? "" : $" in the {hand} hand")}.";
        var h = Hands.Holding(player.PlayerController, pickup) ?? Hand.Right;
        Hammers.Bind(player.UserInfo.Identifier, player.UserInfo.Username, h, pickup, Recipes.Match(pickup), trial: false);
        Hits.Celebrate(player);
        Wire.SendToAll(WireKind.Bound, pickup.Entity.Identifier, true);
        return $"Bound {pickup.Entity.SafeName} to {player.UserInfo.Username}'s {Hands.Name(h)} hand.";
    }

    [ServerOnly]
    [Alias("unattune")]
    [Command("unbind", "Unbind the player's weapons, both hands' or one (left or right); a tassel comes off as a Rope Clump.")]
    private static string Unbind(Player player, string hand = "both")
    {
        int id = player.UserInfo.Identifier;
        var only = Hands.Parse(hand);
        if (only == null && hand != "both") return "left, right or both";
        foreach (var h in new[] { Hand.Left, Hand.Right })
        {
            if (only != null && h != only) continue;
            var b = Hammers.Of(id, h);
            if (b != null) Hammers.Unbind(b, "a command", forget: true);
            else Store.Forget(id, h);
        }
        return $"{player.UserInfo.Username} has no bound weapon in {(only == null ? "either hand" : $"the {hand} hand")} now.";
    }

    // The hammer the last give made, for unique to bind.
    private static Pickup _lastGiven;

    [ServerOnly]
    [Command("give", "Put a new hammer in the player's empty hand: a handle and a head (names like \"Rod Long\", \"WarHammer\", \"Hammer Head Small\", or prefab numbers; default Hammer Head on Rod Medium), the head in a metal (\"mythril\", \"evinon steel alloy\"; - for the default). Not bound: use bind after.")]
    private static string Give(Player player, string handle = "-", string head = "-", string headMetal = "-")
    {
        _lastGiven = null;
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        var recipe = Recipes.All[0];
        var at = pc.Head.position + pc.Head.forward * 0.6f;
        uint handleHash = Part(handle, recipe.HandlePrefab), headHash = Part(head, recipe.HeadPrefab);
        if (handleHash == 0 || headHash == 0) return $"No part called {(handleHash == 0 ? handle : head)}.";
        var handleEntity = SpawnHelper.Spawn(handleHash, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.identity);
        var headEntity = SpawnHelper.Spawn(headHash, SpawnData.Default, (Alta.Chunks.Chunk)null, at + Vector3.up * 0.3f, Quaternion.identity);
        if (headEntity != null && !Metal(headEntity, headMetal)) return $"No metal called {headMetal}.";
        // A forged head (a spear head) comes out of the mould unfinished, and can't be joined on until it's done.
        if (headEntity != null)
            foreach (var forged in headEntity.GetComponentsInChildren<Alta.Blacksmithing.ForgedModel>())
                if (!forged.IsDone) forged.ForceComplete(isPlayingEffects: false);
        var handlePart = handleEntity?.CommonPickup?.CraftingPart;
        var headPart = headEntity?.CommonPickup?.CraftingPart;
        if (handlePart == null || headPart?.Insert == null) return "Couldn't spawn the parts.";
        // A spear head only goes on as Gungnir's forging puts it.
        bool joined = Join(handlePart, headPart) || Join(headPart, handlePart)
            || (Recipes.IsSpearHead(headHash) && Gungnir.Fuse(handlePart, headPart))
            || JoinAnywhere(handlePart, headPart);
        if (!joined)
            return $"Spawned the parts, but couldn't join them. Head: {Describe(headPart)}. Handle: {Describe(handlePart)}.";
        var top = handlePart.GetTopLevel().Pickup;
        _lastGiven = top;
        var hand = pc.RightController.Interactor.IsInteracting ? pc.LeftController : pc.RightController;
        if (hand.Interactor.IsInteracting) return $"Spawned {handleEntity.SafeName} in front of {player.UserInfo.Username}; both hands are full.";
        hand.Interactor.StartInteract(top, isFromNetwork: false, isForced: true, isForcingHold: true);
        return $"Spawned {handleEntity.SafeName} in {player.UserInfo.Username}'s hand"
            + $" ({(Recipes.Match(top) != null ? "a valid hammer" : "NOT a valid hammer")}, top part {top.Entity.SafeName}).";
    }

    [ServerOnly]
    [Command("throw", "Throw the player's bound hammer from their head, the way they're looking (tipped down this many degrees), at this speed, spinning flat at spin rad/s (a sidearm throw; minus for the other way) if given.")]
    private static string Throw(Player player, float speed = 15f, float down = 0f, float spin = 0f)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        var pc = player.PlayerController;
        if (b == null || pc == null) return $"{player.UserInfo.Username} has no bound hammer, or no body.";
        if (b.Pickup.IsInteractedWith) b.Pickup.ForceDrop(isForcingClient: true);
        if (b.Pickup.IsDocked) b.Pickup.Undock(null, isScalingBack: true, 1);
        var at = pc.Head.position + pc.Head.forward * 0.8f;
        b.Entity.transform.position = at;
        b.Body.position = at;
        b.Body.isKinematic = false;
        b.Body.velocity = Quaternion.AngleAxis(down, pc.Head.right) * pc.Head.forward * speed;
        b.Body.angularVelocity = Vector3.up * spin;
        b.Entity.ForcePositionSync();
        Flight.Thrown(b, player, null, 1f);
        return b.Flying ? $"Thrown at {speed:F1} m/s." : $"{speed:F1} m/s is too slow for a throw (ThrowSpeed {Config.ThrowSpeed}).";
    }

    [ServerOnly]
    [Command("throwat", "Throw the player's bound hammer toward an entity, turned this many degrees to the side, from their head or from this many metres off, to test homing.")]
    private static string ThrowAt(Player player, int entity, float offsetDegrees = 5f, float speed = 15f, float from = 0f)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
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
    [Command("tassel", "Tie a tassel on the player's bound hammer (short and medium handles only), wrapped in this material if named (as a dyed rope would), or take it off (it drops as a Rope Clump).")]
    private static string TasselCommand(Player player, bool on = true, string material = "-")
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        if (on && !Tassel.Fits(b)) return $"{b.Recipe.Handle.Name} is too long for a tassel.";
        if (on)
        {
            b.Tassel = true;
            if (material != "-")
            {
                PhysicalMaterial found = null;
                foreach (var m in PhysicalMaterial.All)
                    if (m != null && string.Equals(m.name, material, System.StringComparison.OrdinalIgnoreCase)) found = m;
                if (found == null) return $"No material named {material}.";
                b.Wrap = (uint)found.Hash;
            }
        }
        else Tassel.Untie(b);
        Store.Track(b);
        Store.Changed();
        Tassel.Send(b);
        return $"{player.UserInfo.Username}'s hammer: {(b.Tassel ? "tasselled" : "no tassel")}{(Tassel.IsTrueMjolnir(b) ? ", the true Mjolnir" : "")}.";
    }

    [ServerOnly]
    [Command("fire", "Pull or let go of the trigger for the player: on the true Mjolnir in hand it streams lightning; for Stormbreaker out of hand, the next call opens the Bifrost.")]
    private static string Fire(Player player, bool on = true)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        if (b.Stormbreaker)
        {
            b.TriggerHeld = on && !Weight.HeldBy(b, b.Owner);
            return b.TriggerHeld ? "Trigger held: the next call opens the Bifrost." : "Trigger let go.";
        }
        Discharge.Set(b, player, on);
        return b.Firing ? $"Streaming ({b.Overcharge:P0} charged)." : $"Not streaming (true Mjolnir {Tassel.IsTrueMjolnir(b)}, {b.Overcharge:P0} charged, flying {b.Flying}).";
    }

    [ServerOnly]
    [Command("bifrost", "Open the Bifrost from the player's Stormbreaker as a call with the trigger held would (needs its charge, open sky, and it hovering; sight isn't checked).")]
    private static string BifrostCommand(Player player)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        return Bifrost.Try(b, player, sight: false) ? "The Bifrost opens." : $"No Bifrost (Stormbreaker {b.Stormbreaker}, {b.Overcharge:P0} charged, held {b.Pickup.IsInteractedWith}).";
    }

    [ServerOnly]
    [Command("hofund", "Raise the Hofund the player holds as holding it straight up over their head would: the Bifrost opens on them (needs the Mjolnir skill and the Heimdall mod). check true: only say how it's held.")]
    private static string HofundCommand(Player player, bool check = false) => check ? Hofund.Pose(player) : Hofund.Raise(player);

    [ServerOnly]
    [Command("hofundto", "From the Bifrost bridge, send everyone on it as the player pulling the trigger with Hofund would: to a destination (spawn, smithy, tower) or back.")]
    private static string HofundTo(Player player, string destination) => Hofund.SendFrom(player, destination.Trim().ToLowerInvariant());

    [ServerOnly]
    [Command("forge", "Forge the player's bound hammer with the nearest loose mythril Axe Head GreatCurve and Craft Piece Side within 3 m, as an anvil strike with a charged hammer would, for tests.")]
    private static string ForgeCommand(Player player)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        if (!Forge.Candidate(b)) return "It isn't a mythril Metal Hammer Head on a Rod Long without a blade.";
        var blade = Forge.BladeNear(b.Body.position, 3f, needAnvil: false);
        if (blade == null) return "No loose mythril Axe Head GreatCurve within 3 m.";
        var piece = Forge.PieceNear(b.Body.position, 3f);
        if (piece == null) return "No loose Craft Piece Side 2Way or 4Way within 3 m.";
        return Forge.Fuse(b, blade, piece) ? $"Forged: {(b.Stormbreaker ? "Stormbreaker" : "an axe-hammer")}." : "The blade wouldn't go on.";
    }

    [ServerOnly]
    [Command("build", "Build a hammer standing on the ground at a point, for looking at: a handle and a head (names or prefab numbers), the head's metal, and optionally an axe blade, its metal, a craft piece to put it on (- for none), a handle slot to force the head into (any type, as forging does; -1 for the usual fit), the handle's material (- to leave it), a handle slot to force the blade (or its craft piece) into (-1 for the usual fit), and the craft piece's slot for the blade (-1: the first that takes it).")]
    private static string Build(float x, float y, float z, string handle, string head, string headMetal = "-", string axe = "-", string axeMetal = "-", string adapter = "-", int headSlot = -1, string handleMetal = "-", int axeSlot = -1, int pieceSlot = -1)
    {
        uint handlePrefab = Part(handle, 0), headPrefab = Part(head, 0), axePrefab = Part(axe, 0), adapterPrefab = Part(adapter, 0);
        if (handlePrefab == 0 || headPrefab == 0) return $"No part called {(handlePrefab == 0 ? handle : head)}.";
        var at = new Vector3(x, y, z);
        var handleEntity = SpawnHelper.Spawn(handlePrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.identity);
        var headEntity = SpawnHelper.Spawn(headPrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at + Vector3.up * 0.3f, Quaternion.identity);
        var handlePart = handleEntity?.CommonPickup?.CraftingPart;
        var headPart = headEntity?.CommonPickup?.CraftingPart;
        if (handlePart == null || headPart == null) return "Couldn't spawn the handle and head.";
        if (!Metal(headEntity, headMetal)) return $"No metal called {headMetal}.";
        if (!Metal(handleEntity, handleMetal)) return $"No material called {handleMetal}.";
        if (headSlot >= 0)
        {
            if (headSlot >= handlePart.Slots.Length || handlePart.Slots[headSlot].IsUsed || !handlePart.Slots[headSlot].TryConnect(headPart, true))
                return $"Couldn't force the head into slot {headSlot}. Handle: {Describe(handlePart)}.";
        }
        else if (!Join(handlePart, headPart) && !Join(headPart, handlePart)) return $"The head didn't fit. Handle: {Describe(handlePart)}.";
        string withAxe = "";
        if (axePrefab > 0)
        {
            var blade = SpawnHelper.Spawn(axePrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at + Vector3.right * 0.3f, Quaternion.identity);
            var bladePart = blade?.CommonPickup?.CraftingPart;
            if (bladePart == null) return "Couldn't spawn the axe blade.";
            if (!Metal(blade, axeMetal)) return $"No metal called {axeMetal}.";
            var into = handlePart;
            if (adapterPrefab > 0)
            {
                var piece = SpawnHelper.Spawn(adapterPrefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at + Vector3.left * 0.3f, Quaternion.identity);
                var piecePart = piece?.CommonPickup?.CraftingPart;
                if (piecePart == null) return "Couldn't spawn the craft piece.";
                // A slot given: the piece is forced into it (and the blade into the piece), as forging would.
                if (axeSlot >= 0 ? axeSlot >= handlePart.Slots.Length || !handlePart.Slots[axeSlot].TryConnect(piecePart, true) : !Join(handlePart, piecePart))
                    return $"The craft piece didn't fit. Handle: {Describe(handlePart)}.";
                into = piecePart;
                if (pieceSlot >= 0)
                {
                    if (pieceSlot >= into.Slots.Length || !into.Slots[pieceSlot].TryConnect(bladePart, true))
                        return $"Couldn't force the blade into the piece's slot {pieceSlot}: {Describe(into)}.";
                }
                else if (!Join(into, bladePart))
                {
                    foreach (var slot in into.Slots)
                        if (!slot.IsUsed && slot.TryConnect(bladePart, true)) break;
                    if (bladePart.ConnectedTo == null) return $"The blade didn't go on the craft piece: {Describe(into)}.";
                }
                axeSlot = -2;
            }
            if (axeSlot == -2) { }
            else if (axeSlot >= 0)
            {
                if (axeSlot >= handlePart.Slots.Length || handlePart.Slots[axeSlot].IsUsed || !handlePart.Slots[axeSlot].TryConnect(bladePart, true))
                    return $"Couldn't force the blade into slot {axeSlot}. Handle: {Describe(handlePart)}.";
            }
            else if (!Join(into, bladePart)) return $"The axe blade didn't fit. Into: {Describe(into)}.";
            withAxe = $" with a {blade.SafeName}";
        }
        var top = handlePart.GetTopLevel().Pickup;
        var recipe = Recipes.Match(top, out var headOn, out var found);
        StandSoon(top, headOn ?? headPart, at);
        return $"Built {top.Entity.SafeName}{withAxe}: {(recipe != null ? recipe.Name : "NOT a valid hammer")}{(found != null ? " (an axe-hammer)" : "")}.";
    }

    // A freshly spawned item is still being set up for a moment (and its body let go), so it's stood up after that.
    private static async void StandSoon(Pickup top, Alta.Crafting.CraftingPart head, Vector3 foot)
    {
        foreach (int wait in new[] { 500, 1000 })
        {
            await System.Threading.Tasks.Task.Delay(wait);
            if (top == null || head == null) return;
            Core.Guard("stand", () => Stand(top, head.transform.position, foot));
        }
    }

    // Stands a built hammer on its handle end, head up, its foot at the point, held still (for looking at).
    private static void Stand(Pickup top, Vector3 head, Vector3 foot)
    {
        var body = top.Rigidbody;
        if (body != null) body.isKinematic = true;
        var colliders = top.GetComponentsInChildren<Collider>();
        Bounds All()
        {
            var b = new Bounds(top.transform.position, Vector3.zero);
            bool any = false;
            foreach (var c in colliders)
            {
                if (c == null || c.isTrigger) continue;
                if (!any) b = c.bounds;
                else b.Encapsulate(c.bounds);
                any = true;
            }
            return b;
        }
        var up = head - All().center;
        if (up.sqrMagnitude > 0.0001f) top.transform.rotation = Quaternion.FromToRotation(up.normalized, Vector3.up) * top.transform.rotation;
        Physics.SyncTransforms();
        var bounds = All();
        top.transform.position += new Vector3(foot.x - bounds.center.x, foot.y - bounds.min.y + 0.02f, foot.z - bounds.center.z);
        if (body != null)
        {
            body.position = top.transform.position;
            body.rotation = top.transform.rotation;
        }
        top.Entity.ForcePositionSync();
    }

    // Sets a spawned part's metal by name; "-" leaves it as it came.
    private static bool Metal(Alta.Networking.NetworkEntity part, string name)
    {
        if (string.IsNullOrEmpty(name) || name == "-") return true;
        name = name.Replace('_', ' ');
        foreach (var m in Resources.FindObjectsOfTypeAll<PhysicalMaterial>())
            if (m != null && string.Equals(m.name, name, System.StringComparison.OrdinalIgnoreCase))
            {
                part.GetComponent<PhysicalMaterialPart>()?.SetMaterial(m);
                return true;
            }
        return false;
    }

    [ServerOnly]
    [Command("summon", "Call a player's bound hammer to someone's empty hand (the owner's own if no one is named), loading it first if it's parked far away, as the admin tablet's Summon does.")]
    private static string Summon(Player owner, Player to = null) => Odin.Do(to ?? owner, owner.UserInfo.Identifier, null, "summon");

    [ServerOnly]
    [Command("pose", "What the attunement ritual sees of the player: the nearest shrine, and each hand's weapon, height and pointing.")]
    private static string Pose(Player player) => Ritual.Describe(player);

    [ServerOnly]
    [Command("act", "Do an admin tablet action (summon, goto, hover, drop, unbind) as this player on the owner's weapon in that hand (left or right; the right's first if not given).")]
    private static string Act(Player player, Player owner, string action, string hand = "either") =>
        Odin.Do(player, owner.UserInfo.Identifier, Hands.Parse(hand), action);

    [ServerOnly]
    [Command("goto", "Send a player to where another player's bound hammer is (or was last seen), as the admin tablet's Go to does.")]
    private static string GoTo(Player player, Player owner) => Odin.Do(player, owner.UserInfo.Identifier, null, "goto");

    [ServerOnly]
    [Command("unique", "Put a finished legendary hammer in the player's empty hand, bound to them: mjolnir (mythril Hammer Head on a mythril Handle Medium Straight, tasselled) or stormbreaker (mythril Metal Hammer Head on a Rod Long, with a mythril Axe Head GreatCurve on a Craft Piece Side 2Way) or gungnir (a mythril Spear Head Standard on a Rod Long). It replaces any hammer they had bound. hofund: a gold Great Sword Blade in a gold Large Guard TShape on a Handle Large Standard (a sword, never bound).")]
    private static string Unique(Player player, string which)
    {
        string kind = which.Trim().ToLowerInvariant();
        if (kind == "hofund")
        {
            // A sword is built from its handle (which is what hits: the game's ImpactTool is on it): the guard on the
            // handle, the blade in the guard.
            string sword = Give(player, "43252", "23552", "Gold");
            var hilt = _lastGiven;
            if (hilt == null) return sword;
            Alta.Crafting.CraftingPart guard = null;
            foreach (var slot in hilt.CraftingPart.Slots)
                if (slot.ConnectedPart != null) guard = slot.ConnectedPart;
            var blade = SpawnHelper.Spawn(63886u, SpawnData.Default, (Alta.Chunks.Chunk)null, hilt.transform.position + Vector3.up * 0.4f, Quaternion.identity);
            var bladePart = blade?.CommonPickup?.CraftingPart;
            if (blade != null)
                foreach (var forged in blade.GetComponentsInChildren<Alta.Blacksmithing.ForgedModel>())
                    if (!forged.IsDone) forged.ForceComplete(isPlayingEffects: false);
            if (guard == null || bladePart == null || !Metal(blade, "Gold") || !Join(guard, bladePart))
                return $"Couldn't put the blade on. Guard: {(guard == null ? "none" : Describe(guard))}.";
            return $"{player.UserInfo.Username} holds Hofund: hold it straight up over your head to open the Bifrost.";
        }
        bool storm = kind == "stormbreaker", spear = kind == "gungnir";
        if (!storm && !spear && kind is not ("mjolnir" or "true mjolnir")) return "mjolnir, stormbreaker, gungnir or hofund";
        string given = storm ? Give(player, "44066", "22876", "Mythril") : spear ? Give(player, "44066", "13816", "Mythril") : Give(player, "19180", "43146", "Mythril");
        // The hammer just made (in a hand, or in front of them if both are full), not whatever else they hold.
        var pickup = _lastGiven;
        if (pickup == null) return given;
        var b = Hammers.Bind(player.UserInfo.Identifier, player.UserInfo.Username, Hands.Holding(player.PlayerController, pickup) ?? Hand.Right, pickup, Recipes.Match(pickup), trial: false);
        if (storm)
        {
            var blade = SpawnHelper.Spawn(10056u, SpawnData.Default, (Alta.Chunks.Chunk)null, pickup.transform.position + Vector3.up * 0.3f, Quaternion.identity);
            var bladePart = blade?.CommonPickup?.CraftingPart;
            var piece = SpawnHelper.Spawn(24046u, SpawnData.Default, (Alta.Chunks.Chunk)null, pickup.transform.position + Vector3.up * 0.5f, Quaternion.identity);
            var piecePart = piece?.CommonPickup?.CraftingPart;
            if (bladePart == null || piecePart == null || !Metal(blade, "Mythril") || !Metal(piece, "Mythril") || !Forge.Fuse(b, bladePart, piecePart))
                return "Couldn't put the blade on.";
        }
        else if (!spear)
        {
            b.Tassel = true;
            Tassel.Send(b);
        }
        Store.Track(b);
        Store.Changed();
        Hits.Celebrate(player);
        Wire.SendToAll(WireKind.Bound, pickup.Entity.Identifier, true);
        return $"{player.UserInfo.Username} holds {(storm ? "Stormbreaker" : spear ? "Gungnir" : "the true Mjolnir")}, bound to them.";
    }

    // A part by prefab number or name ("Rod Long", "warhammer"; spaces and case don't matter); "-" or nothing: the fallback.
    private static uint Part(string name, uint fallback)
    {
        if (string.IsNullOrWhiteSpace(name) || name == "-") return fallback;
        if (uint.TryParse(name, out var hash)) return hash;
        string want = name.Replace(" ", "");
        foreach (var p in PrefabManager.AllPrefabs)
            if (p?.Entity != null && string.Equals(p.Entity.name.Replace(" ", ""), want, System.StringComparison.OrdinalIgnoreCase))
                return p.Hash;
        return 0;
    }

    [ServerOnly]
    [Command("drop", "Make the player let go of whatever is in their hands.")]
    private static string DropHands(Player player)
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        pc.LeftController.Interactor.StopInteract(isFromServer: false, isForced: true);
        pc.RightController.Interactor.StopInteract(isFromServer: false, isForced: true);
        return $"{player.UserInfo.Username}'s hands are empty.";
    }

    [ServerOnly]
    [Command("overcharge", "Charge the player's attuned weapon with lightning (0-1, default full), as raising it to the sky would; charged, it's empowered.")]
    private static string Overcharge(Player player, float level = 1f)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        Stormcall.SetOvercharge(b, level);
        return $"{player.UserInfo.Username}'s weapon is {b.Overcharge:P0} charged.";
    }

    [ServerOnly]
    [Command("fall", "Let go of the player's bound hammer this high (m) above the ground in front of them, head up, or above an entity (its id) to test pinning; dropped false makes it fall as a thrown one does (it can't pin).")]
    private static string DropCmd(Player player, float height = 2f, int entity = 0, bool dropped = true)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        var pc = player.PlayerController;
        if (b == null || pc == null) return $"{player.UserInfo.Username} has no bound hammer, or no body.";
        Flight.Stop(b);
        Drop.Unstand(b);
        if (b.Pickup.IsInteractedWith) b.Pickup.ForceDrop(isForcingClient: true);
        if (b.Pickup.IsDocked) b.Pickup.Undock(null, isScalingBack: true, 1);
        // Not seen as let go of from the hand: dropped says how it falls.
        b.WasHeld = false;
        var under = pc.PlayerFeetPosition + Vector3.ProjectOnPlane(pc.Head.forward, Vector3.up).normalized * 1.5f;
        if (entity != 0)
        {
            var target = NetworkSceneManager.Current?.GetEntity((uint)entity);
            if (target == null) return "No such entity.";
            under = (target.PrefabRoot ?? target).transform.position;
        }
        var at = under + Vector3.up * height;
        b.HeadAxis = Flight.HeadAxis(b);
        // Head up, the worst way round for it to land.
        var rot = Quaternion.FromToRotation(b.Body.rotation * b.HeadAxis, Vector3.up) * b.Body.rotation;
        b.Entity.transform.SetPositionAndRotation(at, rot);
        b.Body.position = at;
        b.Body.rotation = rot;
        b.Body.isKinematic = false;
        b.Body.useGravity = true;
        b.Body.velocity = Vector3.zero;
        b.Body.angularVelocity = Vector3.zero;
        b.Body.WakeUp();
        b.Entity.ForcePositionSync();
        b.DropVy = 0f;
        b.Dropped = dropped;
        return $"{(dropped ? "Dropped" : "Fell")} from {height:F1} m{(entity != 0 ? " over entity " + entity : "")}.";
    }

    [ServerOnly]
    [Command("standing", "Whether the player's bound hammer rests on a creature it pins, and which way its head points.")]
    private static string StandingCmd(Player player)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        var head = b.Body.rotation * b.HeadAxis;
        return $"Resting {b.Resting}{(b.StandOn != null ? ", pinning " + b.StandOn.SafeName + (Stun.Stunned(b.StandOn) ? " (stunned)" : "") + ", doing " + Stun.Doing(b.StandOn) : "")}, "
            + $"head {Vector3.Angle(head, Vector3.down):F0}° from straight down, kinematic {b.Body.isKinematic}, at {b.Body.position:F2}, "
            + $"lowest {Flight.Clearance(b):F2} m above the ground.";
    }

    [ServerOnly]
    [Command("stun", "Stun a creature (its entity id) for this long, as a heavy hit would, for tests.")]
    private static string StunCmd(int entity, float seconds = 5f)
    {
        var target = NetworkSceneManager.Current?.GetEntity((uint)entity);
        if (target == null) return "No such entity.";
        var root = target.PrefabRoot ?? target;
        return Stun.Hit(root, seconds) ? $"Stunned {root.SafeName} for {seconds:F1} s." : $"{root.SafeName} ({Stun.AgentOf(root)?.GetType().Name ?? "not a creature"}) can't be stunned.";
    }

    [ServerOnly]
    [Command("clap", "Charge the player's bound hammer (0-1) and let it out as a Thunderclap at their feet, as a slam or a flight's landing would, for tests.")]
    private static string ClapCmd(Player player, float charge = 1f)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        var pc = player.PlayerController;
        if (b == null || pc == null) return $"{player.UserInfo.Username} has no bound hammer, or no body.";
        Stormcall.SetOvercharge(b, charge);
        float was = b.Overcharge;
        Clap.Go(b, pc.PlayerFeetPosition);
        return $"Thunderclap at {pc.PlayerFeetPosition:F1} ({was:P0} charged); charge now {b.Overcharge:P0}.";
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
    [Command("touch", "Lay the player's bound hammer head to head with another player's, to test charge sharing.")]
    private static string Touch(Player player, Player other)
    {
        var a = Hammers.Mine(player.UserInfo.Identifier);
        var b = Hammers.Mine(other.UserInfo.Identifier);
        if (a == null || b == null || a == b) return "Both need a bound hammer of their own.";
        if (!Recipes.Parts(a.Pickup, a.Recipe, out var headA, out _) || !Recipes.Parts(b.Pickup, b.Recipe, out var headB, out _)
            || headA == null || headB == null) return "Couldn't find both heads.";
        Flight.Stop(a);
        Drop.Unstand(a);
        if (a.Pickup.IsInteractedWith) a.Pickup.ForceDrop(isForcingClient: true);
        a.WasHeld = false;
        var move = headB.transform.position + Vector3.up * 0.15f - headA.transform.position;
        var at = a.Body.position + move;
        a.Entity.transform.position = at;
        a.Body.position = at;
        a.Body.velocity = Vector3.zero;
        a.Entity.ForcePositionSync();
        return $"{player.UserInfo.Username}'s hammer head laid on {other.UserInfo.Username}'s (heads were {move.magnitude:F2} m apart).";
    }

    [Command("ragnarok", "Ragnarok, as the admin tablet runs it: start (centred on the player), stop, clear (its creatures) or status.")]
    private static string RagnarokCmd(string what, Player player = null) => what switch
    {
        "start" => player != null ? Ragnarok.Start(player) : "Name a player to centre it on.",
        "stop" => Ragnarok.Stop("The console"),
        "clear" => Ragnarok.Clear(),
        _ => Ragnarok.Status(),
    };

    [Command("grow", "Grow a tree now at a tree spawner (its id, as spawnat gives it), for testing clear-cutting.")]
    private static string Grow(int spawner)
    {
        var e = NetworkSceneManager.Current?.GetEntity((uint)spawner);
        var at = e != null ? e.GetComponentInChildren<Alta.Woodcutting.TreeSpawner>() : null;
        if (at == null) return "No tree spawner with that id.";
        at.SpawnRandom();
        return $"Grew a tree at {e.transform.position:F1}.";
    }

    [Command("heat", "Heat every metal point of an entity (its id) to this temperature, as a forge would, for testing lightning forging.")]
    private static string Heat(int entity, float temperature = 1500f)
    {
        var e = NetworkSceneManager.Current?.GetEntity((uint)entity);
        if (e == null) return "No such entity.";
        int n = 0;
        foreach (var p in (e.PrefabRoot ?? e).GetComponentsInChildren<Alta.Blacksmithing.MetalHeatPoint>())
        {
            p.Temperature = temperature;
            n++;
        }
        return $"Heated {n} point(s) of {e.SafeName} to {temperature:F0}.";
    }

    [Command("anvilstrike", "Strike the item lying on an anvil within reach with the player's bound hammer, as a charged strike would (lightning forging), for tests.")]
    private static string AnvilStrike(Player player, int entity)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound hammer.";
        var target = NetworkSceneManager.Current?.GetEntity((uint)entity)?.CommonPickup;
        if (target == null) return "No such item.";
        if (!Forge.OnAnvil(target.transform.position)) return $"{target.name} isn't on an anvil.";
        if (b.Overcharge < Config.LightForgeCharge) return $"The hammer has {b.Overcharge:P0} charge, under the {Config.LightForgeCharge:P0} a strike spends.";
        return Lightforge.Strike(b, target) ? $"Struck {target.name}: charge now {b.Overcharge:P0}." : $"Nothing to do to {target.name} (not hot and unfinished, nor a weapon).";
    }

    [Command("spawnat", "Spawn a prefab (name or hash) at a point, optionally in a metal, for setting up tests.")]
    private static string SpawnAt(string prefab, float x, float y, float z, int count = 1, string metal = "-")
    {
        var p = uint.TryParse(prefab, out var hash) ? PrefabManager.GetPrefab(hash) : PrefabManager.GetPrefab(prefab);
        if (p == null) return $"No prefab {prefab}.";
        var s = new StringBuilder();
        for (int i = 0; i < Mathf.Clamp(count, 1, 20); i++)
        {
            var at = new Vector3(x, y, z) + (count > 1 ? new Vector3(Random.Range(-2f, 2f), 0f, Random.Range(-2f, 2f)) : Vector3.zero);
            var e = SpawnHelper.Spawn(p, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.identity);
            if (e != null && !Metal(e, metal)) return $"No metal called {metal}.";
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
    [Command("odin", "Turn Odin mode on or off for a player (lets them grab, use and call anyone's hammer; their own is set aside).")]
    private static string OdinCmd(Player player, bool on) => Odin.Force(player, on);

    [ServerOnly]
    [Command("shape", "Show where the player's bound hammer's parts are: origin, centre of mass, head, handle and the ground below, and which way is head.")]
    private static string Shape(Player player)
    {
        if (Hammers.Mine(player.UserInfo.Identifier) is not { } b) return $"{player.UserInfo.Username} has no bound hammer.";
        Recipes.Parts(b.Pickup, b.Recipe, out var head, out var handle);
        var grip = b.Grip != null ? b.Grip : Flight.FindGrip(b);
        var s = new System.Text.StringBuilder($"{b.Entity.SafeName}: origin y {b.Body.position.y:F2}, centre of mass y {b.Body.worldCenterOfMass.y:F2}, head way {(b.Body.rotation * b.HeadAxis):F2}");
        if (head != null) s.Append($", head {head.name} at y {head.transform.position.y:F2}");
        if (grip != null) s.Append($", handle collider {grip.name} ({grip.GetType().Name}) y {grip.bounds.min.y:F2} to {grip.bounds.max.y:F2}");
        if (handle != null) s.Append($", handle part {handle.name} at y {handle.transform.position.y:F2}");
        if (head != null && handle != null && grip != null)
        {
            var end = Recipes.Pommel(head, handle, grip);
            var mid = Recipes.Middle(head);
            s.Append($", a tassel ties at {end:F2}, {Vector3.Distance(end, mid):F2} m from the head's middle {mid:F2} (the grip's middle is {Vector3.Distance(grip.bounds.center, mid):F2} m from it)");
        }
        float c = Flight.Clearance(b);
        if (!float.IsNaN(c) && grip != null) s.Append($", ground y {grip.bounds.min.y - c:F2}");
        return s.ToString() + ".";
    }

    [Command("colliders", "An entity's colliders (its id): name, parent, trigger or solid, rigidbody, size.")]
    private static string CollidersCmd(int entity)
    {
        var e = NetworkSceneManager.Current?.GetEntity((uint)entity);
        var root = e == null ? null : e.PrefabRoot ?? e;
        if (root == null) return "No such entity.";
        var s = new StringBuilder($"{root.SafeName}:");
        foreach (var c in root.GetComponentsInChildren<Collider>(true))
            s.Append($" {c.name} (in {c.transform.parent?.name ?? "-"}, {(c.isTrigger ? "trigger" : "solid")}{(c.enabled ? "" : ", off")}, "
                + $"layer {LayerMask.LayerToName(c.gameObject.layer)}{(c.attachedRigidbody != null ? ", body" : "")}, {c.bounds.size:F2});");
        return s.ToString();
    }

    [Command("tree", "Every slot of a skill tree (Forging if none is named) with its position on the shrine and what it needs.")]
    private static string TreeCmd(ProgressionPath path = ProgressionPath.Forging)
    {
        var tree = ProfessionSkillTree.GetProfessionTree(path);
        if (tree == null) return $"No {path} tree.";
        var s = new StringBuilder($"{path}:");
        foreach (var slot in tree.Slots)
            s.Append($" {slot.Name} ({slot.Hash}) at {slot.Position:F2} after [{string.Join(",", slot.Dependencies ?? new List<uint>())}];");
        return s.ToString();
    }

    [Command("learn", "Unlock every Runeforged skill the player is allowed, in order, without spending points.")]
    private static string Learn(Player player)
    {
        var pm = player.ProgressionManager;
        if (pm == null || Skills.Added == 0) return "No progression for them, or no Runeforged skills.";
        var got = new System.Collections.Generic.List<string>();
        // Points aren't spent, so not having enough (CantBuy) doesn't stop it; a skill whose skill before it was just
        // learnt comes on the next pass.
        var not = new System.Collections.Generic.List<string>();
        var tried = new System.Collections.Generic.HashSet<SkillDef>();
        for (bool more = true; more;)
        {
            more = false;
            not.Clear();
            foreach (var s in Skills.All)
            {
                if (Skills.Owns(player, s) || tried.Contains(s)) continue;
                var status = pm.IsSlotAvailable(s.Slot);
                if (status is not (SkillStatus.Allowed or SkillStatus.CantBuy))
                {
                    not.Add($"{s.Name} ({s.Tree}): {status}");
                    continue;
                }
                tried.Add(s);
                pm.UnlockSlot(s.Slot, isConsumingPoints: false);
                got.Add($"{s.Name} ({s.Tree})");
                more = true;
            }
        }
        if (not.Count > 0) got.Add("not: " + string.Join(", ", not));
        return got.Count > 0 ? $"{player.UserInfo.Username} learnt {string.Join(", ", got)}." : $"Nothing more {player.UserInfo.Username} can learn now.";
    }

    [Command("targets", "Set which players hammers go after (PvP on): Always, Combat (the game's combat state) or Fights (in a fight with the owner). Saved.")]
    private static string TargetsCmd(string which)
    {
        if (!System.Enum.TryParse(which?.Trim(), true, out PlayerTargets t)) return "Always, Combat or Fights.";
        Config.SetPlayerTargets(t);
        return $"Hammers now go after players: {Config.PlayerTargets}.";
    }

    [Command("fight", "Start a fight as the attacker's hit on the victim would, for tests: the hammer's record of it (PlayerTargets Fights) and the game's combat state for both (Combat).")]
    private static string FightCmd(Player attacker, Player victim)
    {
        if (attacker?.UserInfo == null || victim?.UserInfo == null || attacker == victim) return "Name two players.";
        Foes.Mark(attacker.UserInfo.Identifier, victim.UserInfo.Identifier);
        foreach (var p in new[] { attacker, victim })
            if (p.StateManager != null && p.StateManager.CurrentStateType == Alta.PlayerStates.PlayerStateType.Playing)
                p.StateManager.SetState(Alta.PlayerStates.PlayerStateType.Combat);
        return $"{attacker.UserInfo.Username} hit {victim.UserInfo.Username}: states {attacker.StateManager?.CurrentStateType} and {victim.StateManager?.CurrentStateType}, targets {Config.PlayerTargets}.";
    }

    [Command("storm", "Pretend there's a storm this strong (0-1; rain at its height is 1) for Thor's lightning, or -1 to go back to TownRain's weather, for tests.")]
    private static string StormCmd(float strength)
    {
        Storm.Pretend(strength);
        return Storm.Strength > 0f ? $"Storm: {Storm.What}, Thor's lightning x{Storm.Boost:F2}." : "No storm.";
    }

    [Command("spin", "Set how spun up (0-1) the player's strapped hammer is, as their game would report it, for tests.")]
    private static string SpinCmd(Player player, float momentum)
    {
        if (Hammers.Mine(player.UserInfo.Identifier) is not { } b) return $"{player.UserInfo.Username} has no bound hammer.";
        ThorFlight.Spun(b, momentum);
        return $"Spin {b.SpinMomentum:P0}{(b.Tassel ? "" : " (no strap: it doesn't count)")}.";
    }

    [Command("fly", "Ask for Thor flight for the player as a thrust after a spin would (x y z: the thrust's way), for tests.")]
    private static string FlyCmd(Player player, float x = 0f, float y = 1f, float z = 1f)
    {
        if (Hammers.Mine(player.UserInfo.Identifier) is not { } b) return $"{player.UserInfo.Username} has no bound hammer.";
        ThorFlight.Launch(b, player, string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2}", x, y, z));
        return ThorFlight.Flying(b) ? "Flying." : "Refused (see the log).";
    }

    [Command("hover", "Make the player's bound hammer hover where it is, as a flick up would.")]
    private static string HoverCmd(Player player)
    {
        if (Hammers.Mine(player.UserInfo.Identifier) is not { } b) return $"{player.UserInfo.Username} has no bound hammer.";
        Flight.Hover(b, player);
        return b.Mode == Mode.Hover ? "Hovering." : "It's in someone's hand.";
    }

    [ServerOnly]
    [Command("dash", "Send the player's bound hammer off this way (x y z), as a flick would, for tests.")]
    private static string DashCmd(Player player, float x, float y, float z)
    {
        if (Hammers.Mine(player.UserInfo.Identifier) is not { } b) return $"{player.UserInfo.Username} has no bound hammer.";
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
    [Command("recall", "Call the player's weapon attuned to that hand (left or right; the first empty one if not given) back to it, as if they held it out.")]
    private static string Call(Player player, string which = "either")
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        var only = Hands.Parse(which);
        if (only == null && which != "either") return "left, right or either";
        var hand = only != null ? Hands.Controller(pc, only.Value)
            : !pc.RightController.Interactor.IsInteracting ? pc.RightController
            : !pc.LeftController.Interactor.IsInteracting ? pc.LeftController : null;
        if (hand == null || hand.Interactor.IsInteracting) return $"{player.UserInfo.Username}'s {(only == null ? "hands are both" : which + " hand is")} full.";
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
            + $"\n{Recall.ReachOf(player.UserInfo.Identifier)}"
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

    // Any free slot that takes it, by the game's own connect: a sword handle's guard slot names no type to match.
    private static bool JoinAnywhere(Alta.Crafting.CraftingPart into, Alta.Crafting.CraftingPart part)
    {
        if (part.Insert == null) return false;
        foreach (var slot in into.Slots)
            if (!slot.IsUsed && slot.TryConnect(part, true)) return true;
        return false;
    }

    private static string Describe(Alta.Crafting.CraftingPart part) =>
        $"insert {part.Insert?.Type?.name ?? "none"}, slots "
        + string.Join(", ", System.Linq.Enumerable.Select(part.Slots,
            s => string.Join("/", System.Linq.Enumerable.Select(s.Types, t => t.name))));

    // The valid hammer in either hand.
    // A valid hammer in that hand, or in either (the right first).
    private static Pickup Held(Player player, Hand? hand = null)
    {
        var pc = player.PlayerController;
        if (pc == null) return null;
        foreach (var h in new[] { Hand.Right, Hand.Left })
            if ((hand == null || hand == h) && Hands.Top(Hands.Controller(pc, h)) is { } top && Recipes.Match(top) != null)
                return top;
        return null;
    }
}
