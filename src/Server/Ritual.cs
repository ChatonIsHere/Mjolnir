using System.Collections.Generic;
using UnityEngine;

namespace Runeforged;

// Attuning at a shrine: stand at the weapon's own shrine with its Attuned skill, hold the weapon straight up over your
// head in the hand to attune it to, and keep it there for AttuneSeconds. The Runeworks attunement plays out round you
// and ends in a strike: the weapon is attuned to that hand, replacing what was there. Lowering it or stepping away
// breaks it off. Unattuning: hold your own weapon straight down at your side at any shrine for UnattuneSeconds.
internal static class Ritual
{
    private const float CheckSeconds = 0.1f;
    // How upright (dot with up, or down) the weapon must point, and how far below the head the hand is when held down.
    private const float Upright = 0.6f, BelowHead = 0.6f;

    private sealed class State
    {
        public Pickup Item;
        public Hand Hand;
        public bool Undo;
        public Site Site;
        public float Since;
        public uint Fx;
        // The last reason a held-up weapon didn't start, said once until it changes.
        public string Told;
    }

    private static readonly Dictionary<int, State> States = new();
    private static float _next;

    public static int Count => States.Count;

    public static void Left(Player player)
    {
        if (player?.UserInfo == null || !States.TryGetValue(player.UserInfo.Identifier, out var s)) return;
        Stop(s, quiet: true);
        States.Remove(player.UserInfo.Identifier);
    }

    public static void Tick()
    {
        float now = Time.time;
        if (now < _next) return;
        _next = now + CheckSeconds;
        foreach (var p in Player.AllPlayers)
        {
            if (p is not Player player || player.UserInfo == null) continue;
            int id = player.UserInfo.Identifier;
            var pc = player.PlayerController;
            var site = pc != null && pc.IsAlive && Recall.Playing(player) ? Shrines.At(pc.PlayerFeetPosition) : null;
            States.TryGetValue(id, out var s);
            if (site == null)
            {
                if (s != null)
                {
                    Stop(s, quiet: false);
                    States.Remove(id);
                }
                continue;
            }
            if (s == null) States[id] = s = new State();
            if (!Held(player, pc, site, s, out var item, out var hand, out bool undo))
            {
                Stop(s, quiet: false);
                continue;
            }
            if (s.Item != item || s.Hand != hand || s.Undo != undo || s.Site != site)
            {
                Stop(s, quiet: false);
                Begin(player, s, item, hand, undo, site);
            }
            if (now - s.Since >= (undo ? Config.UnattuneSeconds : Config.AttuneSeconds)) Finish(player, s);
        }
    }

    // A weapon held up to attune (or one of theirs held down to unattune), and which hand.
    private static bool Held(Player player, PlayerController pc, Site site, State s, out Pickup item, out Hand hand, out bool undo)
    {
        item = null;
        hand = Hand.Right;
        undo = false;
        int id = player.UserInfo.Identifier;
        foreach (var h in new[] { Hand.Right, Hand.Left })
        {
            var c = Hands.Controller(pc, h);
            var top = Hands.Top(c);
            var recipe = top == null ? null : Recipes.Match(top);
            if (recipe == null) continue;
            float up = Vector3.Dot(Pointing(top, recipe), Vector3.up);
            float y = c.transform.position.y - pc.Head.position.y;
            var bound = Hammers.Of(top);
            if (y >= Config.BindAboveHead && up >= Upright)
            {
                string no = WhyNot(player, site, top, recipe, h, bound);
                if (no != null)
                {
                    if (s.Told != no) Core.Log.Msg($"{player.UserInfo.Username} holds a weapon up at the {site.Shrine} shrine, but {no}.");
                    s.Told = no;
                    continue;
                }
                item = top;
                hand = h;
                return true;
            }
            if (y <= -BelowHead && up <= -Upright && bound is { Trial: false } && bound.Owner == id)
            {
                item = top;
                hand = h;
                undo = true;
                return true;
            }
        }
        return false;
    }

    // What the ritual sees of the player's hands now, for the console.
    public static string Describe(Player player)
    {
        var pc = player.PlayerController;
        if (pc == null) return $"{player.UserInfo.Username} has no body.";
        var site = Shrines.At(pc.PlayerFeetPosition);
        var nearest = Shrines.All[0];
        foreach (var x in Shrines.All)
            if ((x.Centre - pc.PlayerFeetPosition).sqrMagnitude < (nearest.Centre - pc.PlayerFeetPosition).sqrMagnitude) nearest = x;
        var d = pc.PlayerFeetPosition - nearest.Centre;
        var text = new System.Text.StringBuilder($"{(site != null ? $"At the {site.Shrine} shrine" : "At no shrine")}: the {nearest.Shrine} shrine's centre is "
            + $"{new Vector2(d.x, d.z).magnitude:F1} m across (within {Config.ShrineRadius}) and {d.y:F1} m up (within {Config.ShrineHeight}).");
        foreach (var h in new[] { Hand.Right, Hand.Left })
        {
            var c = Hands.Controller(pc, h);
            var top = Hands.Top(c);
            var recipe = top == null ? null : Recipes.Match(top);
            text.Append($" {Hands.Name(h)}: ");
            if (recipe == null)
            {
                text.Append(top == null ? "empty." : $"{top.Entity?.SafeName}, not a weapon.");
                continue;
            }
            float y = c.transform.position.y - pc.Head.position.y, up = Vector3.Dot(Pointing(top, recipe), Vector3.up);
            text.Append($"{recipe.Name}, hand {y:F2} m over the head (needs {Config.BindAboveHead}), pointing {up:F2} up (needs {Upright})");
            text.Append(site == null ? "." : $"; {WhyNot(player, site, top, recipe, h, Hammers.Of(top)) ?? "can attune"}.");
        }
        return text.ToString();
    }

    // Why this weapon can't be attuned here now, or null if it can.
    private static string WhyNot(Player player, Site site, Pickup top, HammerRecipe recipe, Hand hand, Bound bound)
    {
        var weapon = Metals.DefOf(top, recipe);
        if (weapon.Shrine != site.Shrine) return $"{weapon.Name.ToLowerInvariant()}s are attuned at the {weapon.Shrine} shrine";
        if (!Skills.CanUse(player, weapon)) return $"they don't have the {weapon.Shrine} Attuned skill";
        if (bound is { Trial: false } && bound.Owner != player.UserInfo.Identifier) return $"it's attuned to {bound.OwnerName}";
        if (bound is { Trial: false } && bound.Hand == hand) return $"it's already attuned to their {Hands.Name(hand)} hand";
        return null;
    }

    // Which way the weapon points: from the middle of its handle to the middle of its head.
    private static Vector3 Pointing(Pickup top, HammerRecipe recipe)
    {
        if (!Recipes.Parts(top, recipe, out var head, out var handle)) return Vector3.zero;
        var d = Recipes.Middle(head) - Recipes.Middle(handle);
        return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.zero;
    }

    private static void Begin(Player player, State s, Pickup item, Hand hand, bool undo, Site site)
    {
        s.Item = item;
        s.Hand = hand;
        s.Undo = undo;
        s.Site = site;
        s.Since = Time.time;
        s.Told = null;
        var ground = new Vector3(site.Centre.x, player.PlayerController.PlayerFeetPosition.y, site.Centre.z);
        if (undo)
            s.Fx = Runeworks.Fx.Play("rune-circle", ground, new Runeworks.FxOptions
            {
                Pattern = site.Pattern, Color = Color.Lerp(site.Colour, Color.grey, 0.6f), Duration = -1f, Scale = 1.2f,
            });
        else s.Fx = Runeworks.Rituals.Attune(ground, player, item.Entity.Identifier, site.Pattern, site.Colour, Config.AttuneSeconds);
        Core.Log.Msg($"{player.UserInfo.Username} {(undo ? "holds their weapon down to unattune it" : "begins attuning a weapon")} "
            + $"({Hands.Name(hand)} hand) at the {site.Shrine} shrine.");
    }

    // Broken off (or ended): the effect stops, with the attunement's fizzle unless quiet.
    private static void Stop(State s, bool quiet)
    {
        if (s.Item == null) return;
        if (s.Undo) Runeworks.Fx.Stop(s.Fx);
        else if (quiet) Runeworks.Fx.Stop(s.Fx);
        else if (Runeworks.Rituals.IsRunning(s.Fx))
        {
            Runeworks.Rituals.Cancel(s.Fx);
            Core.Log.Msg("An attunement was broken off.");
        }
        s.Item = null;
        s.Fx = 0;
    }

    private static void Finish(Player player, State s)
    {
        var item = s.Item;
        string name = player.UserInfo.Username;
        if (s.Undo)
        {
            Runeworks.Fx.Stop(s.Fx);
            Runeworks.Fx.Play("smoke-puff", item.transform.position, new Runeworks.FxOptions { Scale = 0.6f });
            if (Hammers.Of(item) is { } b) Hammers.Unbind(b, "unattuned at a shrine", forget: true);
            Core.Log.Msg($"{name} unattuned their {Hands.Name(s.Hand)}-hand weapon at the {s.Site.Shrine} shrine.");
        }
        else
        {
            // The strike that ends the Runeworks attunement comes as it attunes.
            var b = Hammers.Bind(player.UserInfo.Identifier, name, s.Hand, item, Recipes.Match(item), trial: false);
            Hits.Celebrate(player);
            Wire.SendToAll(WireKind.Bound, b.Entity.Identifier, true);
            Core.Log.Msg($"{name} attuned {b.Def.Name} to their {Hands.Name(s.Hand)} hand at the {s.Site.Shrine} shrine.");
        }
        // Held as it was, it doesn't start again until they lower it and raise it anew.
        s.Item = null;
        s.Fx = 0;
        s.Told = "done";
    }
}
