using System.Collections.Generic;

namespace Runeforged;

// The runes on a magic weapon (design section 6): one per property, in futhark order numbers as Runeworks draws them.
// A rune glows while its weapon's owner can use that property: attuned to it, with the skill it needs.
internal static class Futhark
{
    public const int Fehu = 0, Thurisaz = 2, Raidho = 4, Gebo = 6, Hagalaz = 8, Isa = 10, Eihwaz = 12, Sowilo = 15, Tiwaz = 16, Ehwaz = 18,
        Laguz = 20, Ingwaz = 21, Dagaz = 22, Othala = 23;

    // A rune and the skill that lights it (null: the weapon's own Attuned skill, or Legendsmith).
    internal readonly struct Mark
    {
        public readonly int Rune;
        public readonly SkillDef Skill;

        public Mark(int rune, SkillDef skill = null)
        {
            Rune = rune;
            Skill = skill;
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
        [Weapons.Axe] = new[] { new Mark(Raidho), new Mark(Tiwaz), new Mark(Thurisaz, Skills.StormEdge) },
        // The above and its chain lightning.
        [Weapons.Stormbreaker] = new[] { new Mark(Othala), new Mark(Raidho), new Mark(Tiwaz), new Mark(Thurisaz, Skills.StormEdge), new Mark(Hagalaz, Skills.StormEdge) },
        [Weapons.Spear] = new[] { new Mark(Raidho), new Mark(Tiwaz) },
        [Weapons.Gungnir] = new[] { new Mark(Othala), new Mark(Raidho), new Mark(Tiwaz) },
        // An enchanted sword's edge.
        [Weapons.Sword] = new[] { new Mark(Sowilo) },
        // The Bifrost.
        [Weapons.Hofund] = new[] { new Mark(Othala), new Mark(Dagaz) },
        [Weapons.Bow] = new[] { new Mark(Raidho), new Mark(Tiwaz), new Mark(Eihwaz, Skills.Seeker), new Mark(Ingwaz, Skills.PinningShot) },
        // Winter's arrows.
        [Weapons.Ullr] = new[] { new Mark(Othala), new Mark(Raidho), new Mark(Tiwaz), new Mark(Isa) },
        [Weapons.Pick] = new[] { new Mark(Raidho), new Mark(Fehu, Skills.VeinSplitter), new Mark(Laguz, Skills.Grapple) },
        // Heart of the mountain.
        [Weapons.Brokkr] = new[] { new Mark(Othala), new Mark(Raidho), new Mark(Fehu) },
    };

    private static readonly Mark[] None = new Mark[0];

    public static Mark[] Of(Definition weapon) => weapon != null && Map.TryGetValue(weapon, out var marks) ? marks : None;
}
