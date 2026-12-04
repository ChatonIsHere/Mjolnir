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
            .Append($"Tracking {Targets.Count} creatures, {Recall.Count} recall states, {Ritual.Count} players at shrines, {Rites.Count} smiths resting, {Javelins.Count} spears flying, {RuneMarks.Count} rune-marked items, {Practice.Count} practising, {Leash.Count} chunks held for flying hammers, {Knockback.Count} knockbacks sliding, {Odin.Count} admin states, {Regrab.Count} Grippy marks, {Foes.Count} fights, {Stun.Count} stunned, {Drop.Pinning} pinning, {Timber.Count} trees falling, {Ranks.Count} lightning walls, ")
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
        // A sword or bow is attuned (a record), not bound.
        if (Recipes.Match(pickup) == null)
        {
            if (Store.Of(pickup) == null) return $"{pickup.Entity.SafeName} isn't enchanted: enchant it first.";
            Store.Attune(pickup, Recipes.KindOf(pickup), player.UserInfo.Identifier, player.UserInfo.Username, h);
            return $"Attuned {pickup.Entity.SafeName} to {player.UserInfo.Username}'s {Hands.Name(h)} hand.";
        }
        Hammers.Bind(player.UserInfo.Identifier, player.UserInfo.Username, h, pickup, Recipes.Match(pickup), trial: false);
        Hits.Celebrate(player);
        Wire.SendToAll(WireKind.Bound, pickup.Entity.Identifier, true);
        return $"Bound {pickup.Entity.SafeName} to {player.UserInfo.Username}'s {Hands.Name(h)} hand.";
    }

    [ServerOnly]
    [Command("enchant", "Make the weapon the player holds (in that hand: left or right; either if not given) an enchanted item, as the enchanting rite would; off takes its magic away.")]
    private static string Enchant(Player player, string hand = "either", bool on = true)
    {
        var only = Hands.Parse(hand);
        if (only == null && hand != "either") return "left, right or either";
        var pickup = Held(player, only);
        if (pickup == null) return $"{player.UserInfo.Username} isn't holding a weapon{(only == null ? "" : $" in the {hand} hand")}.";
        if (!on)
        {
            if (Hammers.Of(pickup) is { Trial: false } b) Hammers.Unbind(b, "its magic was taken away", forget: true);
            Store.Forget(Store.Of(pickup));
            return $"{pickup.Entity.SafeName} is mundane now.";
        }
        var p = Store.Enchant(pickup, Recipes.KindOf(pickup), Tier.Enchanted);
        return $"{pickup.Entity.SafeName} is {p.What} now.";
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
            else Store.Unattune(id, h);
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
        Forged.Finish(headEntity);
        var handlePart = handleEntity?.CommonPickup?.CraftingPart;
        var headPart = headEntity?.CommonPickup?.CraftingPart;
        if (handlePart == null || headPart?.Insert == null) return "Couldn't spawn the parts.";
        // A spear head only goes on as Gungnir's forging puts it.
        bool joined = Join(handlePart, headPart) || Join(headPart, handlePart)
            || (Recipes.IsSpearHead(headHash) && SpearForge.Fuse(handlePart, headPart))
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
    [Command("tassel", "Tie a tassel on the player's bound hammer (short and medium handles only), wrapped in this material if named (spaces as _; as a dyed rope would; a leather one wraps the grip as leather strips do), or take it off (it drops as what it was tied from).")]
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
                material = material.Replace('_', ' ');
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
    [Command("hofund", "Raise the Hofund the player holds as holding it straight up over their head would: the Bifrost opens on them (the mini Bifrost without the Heimdall mod; needs the Melee Attuned skill). check: only say how it's held; mini: the mini Bifrost even with Heimdall here.")]
    private static string HofundCommand(Player player, string how = "") =>
        how == "check" ? Hofund.Pose(player) : Hofund.Raise(player, mini: how == "mini");

    [ServerOnly]
    [Command("hofundto", "From the Bifrost bridge (or the player's mini Bifrost), send everyone on it as the player letting go of Hofund's trigger would: to a destination (spawn, smithy, tower), a player (player: Rally) or back.")]
    private static string HofundTo(Player player, string destination) => Hofund.SendFrom(player, destination.Trim().ToLowerInvariant());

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
                var holder = Metals.Holder(part.GetComponentInChildren<Alta.Crafting.CraftingPart>()) ?? part.GetComponentInChildren<PhysicalMaterialPart>();
                if (holder == null) return false;
                holder.SetMaterial(m);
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
    [Command("unique", "Make a finished legendary of this rank (1-3) in the player's empty hand, attuned to it, as the legendary rite would: mjolnir (a mythril Hammer Head on a Handle Medium Straight, tasselled), stormbreaker (a mythril Axe Head GreatCurve on a Handle Medium Straight, a mythril Metal Hammer Head forged on its side), gungnir (a mythril Spear Head Standard on a Rod Long, a Guard Pointy Ends forged on), hofund (a gold great sword), ullr (a Metal Bow) or brokkr (a mythril Pickaxe Head on a Handle Medium Straight). sword: a plain gold great sword, not magic, for testing the rites.")]
    private static string Unique(Player player, string which, int rank = 1)
    {
        string kind = which.Trim().ToLowerInvariant();
        rank = Mathf.Clamp(rank, 1, 3);
        int id = player.UserInfo.Identifier;
        string name = player.UserInfo.Username;
        if (kind is "hofund" or "sword")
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
            Forged.Finish(blade);
            if (guard == null || bladePart == null || !Metal(blade, "Gold") || !Join(guard, bladePart))
                return $"Couldn't put the blade on. Guard: {(guard == null ? "none" : Describe(guard))}.";
            if (kind == "sword") return $"{name} holds a gold great sword ({hilt.Entity.SafeName}).";
            string swordKind = Recipes.KindOf(hilt);
            Store.Enchant(hilt, swordKind, Tier.Legendary, Weapons.Hofund.Id, rank);
            Legends.Remake(Weapons.Hofund, hilt, null, null, out _);
            Store.Attune(hilt, swordKind, id, name, Hands.Holding(player.PlayerController, hilt) ?? Hand.Right);
            Hits.Celebrate(player);
            return $"{name} holds Hofund (rank {rank}, {hilt.Entity.SafeName}), attuned to them: hold it straight up over your head to open the Bifrost.";
        }
        if (kind == "ullr")
        {
            // Ullr's Bow, as a record on a Metal Bow (the rite's mythril blades aren't fitted here).
            string held = Hold(player, "25100");
            var bow = _lastGiven;
            if (bow == null) return held;
            string bowKind = Recipes.KindOf(bow);
            Store.Enchant(bow, bowKind, Tier.Legendary, Weapons.Ullr.Id, rank);
            Store.Attune(bow, bowKind, id, name, Hands.Holding(player.PlayerController, bow) ?? Hand.Right);
            Hits.Celebrate(player);
            return $"{name} holds Ullr's Bow (rank {rank}, {bow.Entity.SafeName}), attuned to them.";
        }
        var legend = kind switch
        {
            "mjolnir" or "true mjolnir" => Weapons.Mjolnir,
            "stormbreaker" => Weapons.Stormbreaker,
            "gungnir" => Weapons.Gungnir,
            "brokkr" => Weapons.Brokkr,
            _ => null,
        };
        if (legend == null) return "mjolnir, stormbreaker, gungnir, hofund, ullr, brokkr or sword";
        string given = legend == Weapons.Stormbreaker ? Give(player, "19180", "10056", "Mythril")
            : legend == Weapons.Brokkr ? Give(player, "19180", "35878", "Mythril")
            : legend == Weapons.Gungnir ? Give(player, "44066", "13816", "Mythril") : Give(player, "19180", "43146", "Mythril");
        // The weapon just made (in a hand, or in front of them if both are full), not whatever else they hold.
        var pickup = _lastGiven;
        if (pickup == null) return given;
        var recipe = Recipes.Match(pickup);
        // The parts the rite forges on.
        var extras = new List<Pickup>();
        var above = pickup.transform.position + Vector3.up * 0.4f;
        if (legend == Weapons.Stormbreaker)
        {
            extras.Add(SpawnPart(22876u, "Mythril", above));
            extras.Add(SpawnPart(24046u, "-", above + Vector3.up * 0.2f));
        }
        else if (legend == Weapons.Gungnir) extras.Add(SpawnPart(Recipes.Guard, "-", above));
        else if (legend == Weapons.Brokkr) extras.Add(SpawnPart(Rites.CrystalGemBlue, "-", above));
        if (extras.Contains(null)) return "Couldn't make the parts it forges on.";
        if (!Legends.Remake(legend, pickup, recipe, extras, out string why)) return $"Couldn't remake it: {why}.";
        Store.Enchant(pickup, recipe.Name, Tier.Legendary, legend.Id, rank);
        var b = Hammers.Bind(id, name, Hands.Holding(player.PlayerController, pickup) ?? Hand.Right, pickup, Recipes.Match(pickup), trial: false);
        if (legend == Weapons.Mjolnir)
        {
            b.Tassel = true;
            Tassel.Send(b);
        }
        Store.Track(b);
        Hits.Celebrate(player);
        Wire.SendToAll(WireKind.Bound, pickup.Entity.Identifier, true);
        return $"{name} holds {legend.Name} (rank {rank}, {pickup.Entity.SafeName}), attuned to them.";
    }

    [ServerOnly]
    [Command("hold", "Put a new item (a prefab's name, spaces left out, or hash) in the player's empty hand, optionally in a metal, for tests: a Bow, a Metal Bow, an Arrow.")]
    private static string Hold(Player player, string prefab, string metal = "-")
    {
        _lastGiven = null;
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        uint hash = Part(prefab, 0);
        if (hash == 0) return $"No prefab called {prefab}.";
        var hand = pc.RightController.Interactor.IsInteracting ? pc.LeftController : pc.RightController;
        if (hand.Interactor.IsInteracting) return $"Both of {player.UserInfo.Username}'s hands are full.";
        var e = SpawnHelper.Spawn(hash, SpawnData.Default, (Alta.Chunks.Chunk)null, pc.Head.position + pc.Head.forward * 0.6f, Quaternion.identity);
        if (e?.CommonPickup == null || !Metal(e, metal)) return "Couldn't spawn it (or no such metal).";
        _lastGiven = e.CommonPickup;
        hand.Interactor.StartInteract(e.CommonPickup, isFromNetwork: false, isForced: true, isForcingHold: true);
        return $"{player.UserInfo.Username} holds {e.SafeName}.";
    }

    [ServerOnly]
    [Command("shoot", "Loose an arrow from the bow the player holds, as a draw this strong (0-1) would, the way they look tipped up this many degrees (and turned this many to the side), for tests. at: look at this creature (its entity id) instead.")]
    private static string Shoot(Player player, float strength = 1f, float up = 0f, float side = 0f, int at = 0)
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        Bow bow = null;
        foreach (var c in new[] { pc.RightController, pc.LeftController })
            if (Hands.Top(c) is { } top && top.GetComponent<Bow>() is { } b) bow = b;
        var bowString = bow != null ? bow.GetComponentInChildren<BowString>() : null;
        var shooter = bowString != null ? bowString.GetComponent<Shooter>() ?? bowString.GetComponentInParent<Shooter>() ?? bow.GetComponentInChildren<Shooter>() : null;
        if (shooter == null) return $"{player.UserInfo.Username} isn't holding a bow (or it has no string).";
        // Looking at the creature named (if any), or the way their head points.
        var look = pc.Head.forward;
        if (at != 0 && NetworkSceneManager.Current?.GetEntity((uint)at) is { } aimed) look = (Targets.AimAt(aimed) - pc.Head.position).normalized;
        var right = Vector3.Cross(Vector3.up, look).normalized;
        var way = Quaternion.AngleAxis(side, Vector3.up) * Quaternion.AngleAxis(-up, right) * look;
        var e = SpawnHelper.Spawn(56460u, SpawnData.Default, (Alta.Chunks.Chunk)null, pc.Head.position + way * 0.8f, Quaternion.LookRotation(way));
        var arrow = e?.CommonPickup;
        if (arrow == null) return "Couldn't spawn an arrow.";
        // Credited as the archer's own draw would be: the string's last hand is theirs.
        arrow.LastPlayerInteractor = pc;
        if (bowString.GetComponent<Pickup>() is { } stringPickup) stringPickup.LastPlayerInteractor = pc;
        Archery.LookOverride = at != 0 ? look : null;
        try
        {
            shooter.Shoot(arrow, Mathf.Clamp01(strength), isFromNetwork: true, direction: way);
        }
        finally
        {
            Archery.LookOverride = null;
        }
        return $"Loosed an arrow at {arrow.Rigidbody.velocity.magnitude:F1} m/s ({strength:P0} drawn).";
    }

    // A loose part spawned at a point, in a metal ("-": as it comes).
    private static Pickup SpawnPart(uint prefab, string metal, Vector3 at)
    {
        if (prefab == 0) return null;
        var e = SpawnHelper.Spawn(prefab, SpawnData.Default, (Alta.Chunks.Chunk)null, at, Quaternion.identity);
        return e != null && Metal(e, metal) ? e.CommonPickup : null;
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
    [Command("mark", "Mark a creature (its entity id) with the player's rank III Gungnir, as pointing it there would (Odin's mark), for tests.")]
    private static string MarkCmd(Player player, int entity)
    {
        if (Hammers.Mine(player.UserInfo.Identifier) is not { Gungnir: true, Rank: >= 3 } b) return $"{player.UserInfo.Username} has no rank III Gungnir.";
        if (NetworkSceneManager.Current?.GetEntity((uint)entity) is not { } target) return "No such entity.";
        Ranks.MarkNow(b, player, target);
        return $"Marked {target.SafeName}.";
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
    [Command("prefabs", "List the game's prefabs whose name contains this (up to 40), with their hashes.")]
    private static string Prefabs(string name)
    {
        var s = new StringBuilder();
        int n = 0;
        foreach (var p in PrefabManager.AllPrefabs)
        {
            if (p?.Entity == null || p.Entity.name.IndexOf(name, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (n++ >= 40) break;
            s.Append($"{p.Entity.name} ({p.Hash}); ");
        }
        return n == 0 ? $"No prefab named like {name}." : s.ToString().TrimEnd(' ', ';');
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

    [Command("swing", "Hit an entity (its id) with the player's bound weapon in hand, as a swing would (charged: as if its Power Strike were charged), for tests.")]
    private static string Swing(Player player, int entity, bool charged = false)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        if (b == null) return $"{player.UserInfo.Username} has no bound weapon.";
        var e = NetworkSceneManager.Current?.GetEntity((uint)entity);
        var detector = e != null ? e.GetComponentInChildren<Alta.Impact.ImpactDetector>() : null;
        if (detector == null) return "No such entity, or nothing on it takes hits.";
        var hit = Mining.Blow(b, detector.transform.position, detector, out _);
        if (hit == null) return "The weapon has no mining impactor (only picks swing here).";
        Mining.PretendCharged = charged;
        try
        {
            detector.OnToolHit(hit);
        }
        finally
        {
            Mining.PretendCharged = false;
        }
        return $"Hit {e.SafeName}{(charged ? ", charged" : "")}: it has {(detector.HealthTarget != null ? detector.HealthTarget.Health : 0f):F1} health now.";
    }

    [Command("tremor", "Shake the ground at the player's feet with their bound pick, as slamming it down with Tremor would, for tests.")]
    private static string TremorCommand(Player player)
    {
        var b = Hammers.Mine(player.UserInfo.Identifier);
        if (b == null || !Mining.IsPick(b) || player.PlayerController == null) return $"{player.UserInfo.Username} has no bound pick.";
        Mining.Shake(b, player, player.PlayerController.PlayerFeetPosition);
        return "Shaken.";
    }

    [Command("rite", "Strike the item (its entity id) lying on an anvil with the hammer the player holds, as a hit on the anvil would: a forging rite if its ingredients are there (the player needs the smith's skill).")]
    private static string Rite(Player player, int entity)
    {
        var hammer = Held(player);
        if (hammer == null) return $"{player.UserInfo.Username} isn't holding a hammer.";
        var target = NetworkSceneManager.Current?.GetEntity((uint)entity)?.CommonPickup;
        if (target == null) return "No such item.";
        if (!Forge.OnAnvil(target.transform.position)) return $"{target.name} isn't on an anvil.";
        if (!Skills.Has(player, Skills.Enchanter)) return $"{player.UserInfo.Username} doesn't have Enchanter.";
        return Rites.Strike(player, hammer, target.transform.position, out string done) ? done : "No rite's ingredients lie there: nothing happens.";
    }

    [ServerOnly]
    [Command("site", "Legendary sites: list them, add where the player stands (with an anvil if none stands within 3 m), or remove one (its number in the list).")]
    private static string Site(string what, Player player = null, int number = 0)
    {
        var sites = new System.Collections.Generic.List<Vector3>(Legends.Sites);
        switch (what.Trim().ToLowerInvariant())
        {
            case "list":
                break;
            case "add":
                if (player?.PlayerController == null) return "Whose position? site add <player>.";
                var feet = player.PlayerController.PlayerFeetPosition;
                sites.Add(feet);
                Legends.SetSites(sites);
                if (!Forge.OnAnvil(feet))
                {
                    var ahead = feet + Vector3.ProjectOnPlane(player.PlayerController.Head.forward, Vector3.up).normalized * 1.5f + Vector3.up * 0.2f;
                    SpawnHelper.Spawn(23182u, SpawnData.Default, (Alta.Chunks.Chunk)null, ahead, Quaternion.identity);
                }
                break;
            case "remove":
                if (number < 1 || number > sites.Count) return $"There are {sites.Count} site(s); remove takes a number from the list.";
                sites.RemoveAt(number - 1);
                Legends.SetSites(sites);
                break;
            default:
                return "list, add <player> or remove <number>.";
        }
        var s = new StringBuilder($"{sites.Count} legendary site(s), within {Config.LegendarySiteRadius:F0} m:");
        for (int i = 0; i < sites.Count; i++) s.Append($" {i + 1}. {sites[i]:F1}{(Forge.OnAnvil(sites[i]) ? " (an anvil there)" : "")};");
        return s.ToString().TrimEnd(';');
    }

    [ServerOnly]
    [Command("spawnat", "Spawn a prefab (name, spaces left out, or hash) at a point, optionally in a metal, for setting up tests.")]
    private static string SpawnAt(string prefab, float x, float y, float z, int count = 1, string metal = "-")
    {
        var p = PrefabManager.GetPrefab(uint.TryParse(prefab, out var hash) ? hash : Part(prefab, 0));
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
    [Command("finish", "Finish forging a part (its entity id), as if forged to the end, for tests.")]
    private static string Finish(int entity)
    {
        var e = NetworkSceneManager.Current?.GetEntity((uint)entity);
        if (e == null) return "No such item.";
        int n = 0;
        foreach (var model in e.GetComponentsInChildren<Alta.Blacksmithing.ForgedModel>())
            if (!model.IsDone)
            {
                model.ForceComplete(isPlayingEffects: true);
                n++;
            }
        return $"Finished {n} forged part(s) of {e.SafeName}.";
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

    [ServerOnly]
    [Command("practise", "Practise a Runeforged skill (its icon name: VeinSplitter, AttunedMining...) as if at its orb, without one: the practice weapon and props appear, and doing its move passes it. off: stop.")]
    private static string Practise(Player player, string skill)
    {
        if (skill.Equals("off", System.StringComparison.OrdinalIgnoreCase))
        {
            Practice.Stand(player, null);
            return $"{player.UserInfo.Username} stops practising.";
        }
        foreach (var s in Skills.All)
            if (s.IconName.Equals(skill, System.StringComparison.OrdinalIgnoreCase))
            {
                Practice.Stand(player, s);
                return $"{player.UserInfo.Username} practises {s.Name} ({s.Tree}): {Skills.MoveOf(s)}.";
            }
        return "No such skill: " + string.Join(", ", System.Array.ConvertAll(Skills.All, s => s.IconName));
    }

    [Command("skills", "Each Runeforged skill: whether the player has it, and what the game says of its slot.")]
    private static string SkillsOf(Player player)
    {
        var pm = player.ProgressionManager;
        if (pm == null) return "No progression for them.";
        var s = new StringBuilder();
        foreach (var d in Skills.All)
            s.Append($"{d.Name} ({d.Tree}): {(Skills.Has(player, d) ? "has" : "hasn't")}, {(d.Slot == null ? "no slot" : pm.IsSlotAvailable(d.Slot).ToString())}; ");
        return s.ToString().TrimEnd(' ', ';');
    }

    [ServerOnly]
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
                // As the game's own loading does: no points, and not having enough (CantBuy) doesn't stop it.
                pm.UnlockSlot(s.Slot, isConsumingPoints: false, isFromLoad: true);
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
    [Command("hurl", "Throw what the player holds from their head the way they look, at this speed, as letting go mid-swing would: a mundane spear flies as one (for tests).")]
    private static string Hurl(Player player, float speed = 15f)
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        var top = Hands.Top(pc.RightController) ?? Hands.Top(pc.LeftController);
        if (top == null || top.Rigidbody == null) return $"{player.UserInfo.Username} holds nothing to throw.";
        top.ForceDrop(isForcingClient: true);
        var at = pc.Head.position + pc.Head.forward * 0.8f;
        top.transform.position = at;
        top.Rigidbody.position = at;
        top.Rigidbody.velocity = pc.Head.forward * speed;
        top.Entity.ForcePositionSync();
        bool spear = Recipes.Match(top) is { Head.Kind: HeadKind.Spear } r && Hammers.Of(top) == null;
        if (spear) Javelins.Thrown(top, Recipes.Match(top), player);
        return $"Threw {top.Entity.SafeName} at {speed:F1} m/s{(spear ? " as a spear" : "")}.";
    }

    [ServerOnly]
    [Command("put", "Lay a loose item (its entity id) flat at a point, resting on it and still, for setting up tests (laying things on an anvil). Frozen, it stays there even on a slope (for pictures).")]
    private static string Put(int entity, float x, float y, float z, bool freeze = false)
    {
        var e = NetworkSceneManager.Current?.GetEntity((uint)entity);
        var pickup = e?.CommonPickup;
        if (pickup == null) return "No such item.";
        if (pickup.IsInteractedWith || pickup.IsDocked) return $"{e.SafeName} is held or put away.";
        var top = pickup.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
        // Lying down, its lowest point on the given height: stood on end it would be pushed out of what it's put on.
        top.transform.position = new Vector3(x, y, z);
        // Of three square turns, the one it lies lowest in: its longest side flat, whatever way it fell.
        var yaw = Quaternion.Euler(0f, top.transform.eulerAngles.y, 0f);
        Quaternion flattest = top.transform.rotation;
        float lowest = float.MaxValue;
        foreach (var turn in new[] { Quaternion.identity, Quaternion.Euler(90f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f) })
        {
            top.transform.rotation = yaw * turn;
            if (Bounds(top) is { } b && b.size.y < lowest)
            {
                lowest = b.size.y;
                flattest = top.transform.rotation;
            }
        }
        top.transform.rotation = flattest;
        if (Bounds(top) is { } laid) top.transform.position += new Vector3(x - laid.center.x, y + 0.02f - laid.min.y, z - laid.center.z);
        Physics.SyncTransforms();
        var body = top.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            if (freeze) body.isKinematic = true;
        }
        top.Entity.ForcePositionSync();
        return $"Put {top.Entity.SafeName} at {x:F1}, {y:F1}, {z:F1}{(freeze && body != null ? ", frozen" : "")}.";
    }

    [ServerOnly]
    [Command("pos", "Where an item (its entity id) is now: x y z of its middle, or of a weapon's head or blade, for aiming a camera at it.")]
    private static string Pos(int entity)
    {
        var e = NetworkSceneManager.Current?.GetEntity((uint)entity);
        if (e == null) return "No such item.";
        var top = e.CommonPickup?.CraftingPart?.GetTopLevel()?.Pickup ?? e.CommonPickup;
        Component main = top == null ? e
            : Recipes.Match(top) is { } recipe && Recipes.Parts(top, recipe, out var head, out _) ? head
            : (Component)HofundSword.AnyBladeOf(top) ?? top;
        var at = Bounds(main) is { } b ? b.center : main.transform.position;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "pos {0:F2} {1:F2} {2:F2}", at.x, at.y, at.z);
    }

    [ServerOnly]
    [Command("clear", "Destroy every loose item (not anvils, held, put away or bound ones) and creature within a radius of a point, for a clean test setup.")]
    private static string Clear(float x, float y, float z, float radius = 2f)
    {
        var gone = new HashSet<Pickup>();
        foreach (var c in Physics.OverlapSphere(new Vector3(x, y, z), radius, ~0, QueryTriggerInteraction.Ignore))
        {
            var pickup = c.attachedRigidbody?.GetComponentInParent<Pickup>();
            var top = pickup == null ? null : pickup.CraftingPart?.GetTopLevel()?.Pickup ?? pickup;
            if (top?.Entity?.Prefab == null || top.Entity.IsBeingDestroyed || top.IsInteractedWith || top.IsDocked
                || top.Entity.name.IndexOf("Anvil", System.StringComparison.OrdinalIgnoreCase) >= 0 || Hammers.Of(top) != null || !gone.Add(top)) continue;
        }
        foreach (var top in gone) top.Entity.SceneDestroy();
        var creatures = new List<NetworkEntity>(Targets.Near(new Vector3(x, y, z), radius, radius));
        foreach (var creature in creatures) creature.SceneDestroy();
        return $"Cleared {gone.Count} item(s) and {creatures.Count} creature(s).";
    }

    private static Bounds? Bounds(Component item)
    {
        Physics.SyncTransforms();
        Bounds? all = null;
        foreach (var c in item.GetComponentsInChildren<Collider>())
        {
            if (c.isTrigger) continue;
            if (all is { } b)
            {
                b.Encapsulate(c.bounds);
                all = b;
            }
            else all = c.bounds;
        }
        return all;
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
            s.Append($"Magic: {p.What}"
                + $"{(p.Attuned ? $", attuned to {p.OwnerName} ({p.Owner}, {Hands.Name(p.Hand)} hand)" : "")}{(p.Pickup != null ? ", loaded" : ", parked")}"
                + $" at {p.Position:F1}, integrity {p.Integrity:F3}, chunk {p.Chunk}\n");
        return s.Length == 0 ? "No valid weapons loaded and no magic items saved." : s.ToString().TrimEnd();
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
            return $"{name}: grip {Recall.Grip(c):F2}, out {new Vector2(d.x, d.z).magnitude:F2} m, down {-d.y:F2} m, pointing {c.transform.forward:F2}, "
                + $"{(c.Interactor.IsInteracting ? "holding " + c.Interactor.InteractingWith.name : "empty")}";
        }
        var aimed = Odin.IsOn(player) ? Odin.Aimed(pc, pc.RightController) : null;
        return Hand("Left", pc.LeftController) + "\n" + Hand("Right", pc.RightController)
            + $"\n{Recall.ReachOf(player.UserInfo.Identifier)}"
            + $"\nHead at {head:F2}, facing {pc.Head.forward:F2}; feet at {pc.PlayerFeetPosition:F2}"
            + $"\nState {player.StateManager?.CurrentStateType}{(Recall.Playing(player) ? "" : " (no gestures)")}"
            + (Odin.IsOn(player) ? $", Odin mode: the right arm points at {(aimed != null ? aimed.OwnerName + "'s hammer" : "no hammer")}" : "");
    }

    internal static bool Join(Alta.Crafting.CraftingPart into, Alta.Crafting.CraftingPart part)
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
            if ((hand == null || hand == h) && Hands.Top(Hands.Controller(pc, h)) is { } top && Recipes.KindOf(top) != null)
                return top;
        return null;
    }
}
