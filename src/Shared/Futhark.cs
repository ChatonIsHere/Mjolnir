using System.Collections.Generic;

namespace Runeforged;

// The runes on a magic weapon (design section 6): one per property, in futhark order numbers as Runeworks draws them.
// A rune glows while its weapon's owner can use that property: attuned to it, with the skill it needs.
internal static class Futhark
{
    public const int Fehu = 0, Thurisaz = 2, Ansuz = 3, Raidho = 4, Gebo = 6, Hagalaz = 8, Isa = 10, Jera = 11, Eihwaz = 12, Algiz = 14,
        Sowilo = 15, Tiwaz = 16, Ehwaz = 18, Laguz = 20, Ingwaz = 21, Dagaz = 22, Othala = 23;

    // A rune and the skills that light it, any one of them (none: the weapon's own Attuned skill, or Legendsmith).
    internal readonly struct Mark
    {
        public readonly int Rune;
        public readonly SkillDef[] Skills;

        public Mark(int rune, params SkillDef[] skills)
        {
            Rune = rune;
            Skills = skills;
        }

        public bool Lit(Player owner)
        {
            if (Skills.Length == 0) return true;
            foreach (var s in Skills)
                if (Runeforged.Skills.Has(owner, s)) return true;
            return false;
        }
    }

    private static readonly Dictionary<Definition, Mark[]> Map = new()
    {
        // Throw and recall, homing, Stormcaller's lightning, Stormrider's flight.
        [Weapons.Hammer] = new[] { new Mark(Raidho), new Mark(Tiwaz), new Mark(Thurisaz, Skills.Stormcaller), new Mark(Ehwaz, Skills.Stormrider) },
        // The above, charge sharing, and the storm it calls; marked legendary.
        [Weapons.Mjolnir] = new[]
        {
            new Mark(Othala), new Mark(Raidho), new Mark(Tiwaz), new Mark(Thurisaz, Skills.Stormcaller), new Mark(Ehwaz, Skills.Stormrider),
            new Mark(Gebo), new Mark(Hagalaz, Skills.Stormcaller),
        },
        // Throw and recall, homing, Storm Edge's lightning, the felling skills, Woodsman's Call.
        [Weapons.Axe] = new[]
        {
            new Mark(Raidho), new Mark(Tiwaz), new Mark(Thurisaz, Skills.StormEdge), new Mark(Jera, Skills.Feller, Skills.Splitter, Skills.Timber),
            new Mark(Laguz, Skills.WoodsmansCall),
        },
        // The above, its chain lightning and the Bifrost.
        [Weapons.Stormbreaker] = new[]
        {
            new Mark(Othala), new Mark(Raidho), new Mark(Tiwaz), new Mark(Thurisaz, Skills.StormEdge), new Mark(Jera, Skills.Feller, Skills.Splitter, Skills.Timber),
            new Mark(Laguz, Skills.WoodsmansCall), new Mark(Hagalaz, Skills.StormEdge), new Mark(Dagaz),
        },
        // Throw and recall, homing, Stormcaller's charge, then Skewer, Brace, Vault and Harpoon.
        [Weapons.Spear] = new[]
        {
            new Mark(Raidho), new Mark(Tiwaz), new Mark(Thurisaz, Skills.Stormcaller), new Mark(Ingwaz, Skills.Skewer), new Mark(Algiz, Skills.Brace),
            new Mark(Ehwaz, Skills.Vault), new Mark(Laguz, Skills.Harpoon),
        },
        // The above, and Odin's mark.
        [Weapons.Gungnir] = new[]
        {
            new Mark(Othala), new Mark(Raidho), new Mark(Tiwaz), new Mark(Thurisaz, Skills.Stormcaller), new Mark(Ingwaz, Skills.Skewer),
            new Mark(Algiz, Skills.Brace), new Mark(Ehwaz, Skills.Vault), new Mark(Laguz, Skills.Harpoon), new Mark(Ansuz),
        },
        // An enchanted sword's edge.
        [Weapons.Sword] = new[] { new Mark(Sowilo) },
        // The edge, and the Bifrost.
        [Weapons.Hofund] = new[] { new Mark(Othala), new Mark(Sowilo), new Mark(Dagaz) },
        // Recall, guided arrows, Seeker, Arrow Rain and Phase Shot, Pinning Shot.
        [Weapons.Bow] = new[] { new Mark(Raidho), new Mark(Tiwaz), new Mark(Eihwaz, Skills.Seeker, Skills.ArrowRain, Skills.PhaseShot), new Mark(Ingwaz, Skills.PinningShot) },
        // The above, and Winter's arrows.
        [Weapons.Ullr] = new[]
        {
            new Mark(Othala), new Mark(Raidho), new Mark(Tiwaz), new Mark(Eihwaz, Skills.Seeker, Skills.ArrowRain, Skills.PhaseShot),
            new Mark(Ingwaz, Skills.PinningShot), new Mark(Isa),
        },
        // Throw and recall, Vein Splitter and Lodestone, Grapple.
        [Weapons.Pick] = new[] { new Mark(Raidho), new Mark(Fehu, Skills.VeinSplitter, Skills.Lodestone), new Mark(Laguz, Skills.Grapple) },
        // Heart of the mountain, and the above.
        [Weapons.Brokkr] = new[] { new Mark(Othala), new Mark(Raidho), new Mark(Fehu), new Mark(Laguz, Skills.Grapple) },
    };

    private static readonly Mark[] None = new Mark[0];

    public static Mark[] Of(Definition weapon) => weapon != null && Map.TryGetValue(weapon, out var marks) ? marks : None;
}
