namespace Runeforged;

internal enum WeaponClass
{
    Hammer,
    Spear,
    Sword,
    Axe,
    Bow,
    Pick,
}

internal enum Tier
{
    // A normal game item (and this mod's snap-together spears).
    Mundane,
    // Forged with magic by a smith with Enchanter.
    Enchanted,
    // A named weapon forged by a smith with Legendsmith.
    Legendary,
}

// The five skill shrines. Each has its own Attuned skill, and a weapon is attuned at its own shrine.
internal enum Shrine
{
    Forging,
    Melee,
    Woodcutting,
    Ranged,
    Mining,
}

// What a weapon is: its class, its tier and the shrine it's attuned at.
internal sealed class Definition
{
    public readonly string Id;
    public readonly string Name;
    public readonly WeaponClass Class;
    public readonly Tier Tier;
    public readonly Shrine Shrine;

    public Definition(string id, string name, WeaponClass @class, Tier tier, Shrine shrine)
    {
        Id = id;
        Name = name;
        Class = @class;
        Tier = tier;
        Shrine = shrine;
    }

    public override string ToString() => Name;
}

internal static class Weapons
{
    public static readonly Definition Hammer = new("hammer", "Enchanted hammer", WeaponClass.Hammer, Tier.Enchanted, Shrine.Forging);
    public static readonly Definition Spear = new("spear", "Enchanted spear", WeaponClass.Spear, Tier.Enchanted, Shrine.Melee);
    public static readonly Definition Sword = new("sword", "Enchanted sword", WeaponClass.Sword, Tier.Enchanted, Shrine.Melee);
    public static readonly Definition Axe = new("axe", "Enchanted axe", WeaponClass.Axe, Tier.Enchanted, Shrine.Woodcutting);
    public static readonly Definition Mjolnir = new("mjolnir", "Mjolnir", WeaponClass.Hammer, Tier.Legendary, Shrine.Forging);
    public static readonly Definition Gungnir = new("gungnir", "Gungnir", WeaponClass.Spear, Tier.Legendary, Shrine.Melee);
    public static readonly Definition Hofund = new("hofund", "Hofund", WeaponClass.Sword, Tier.Legendary, Shrine.Melee);
    public static readonly Definition Stormbreaker = new("stormbreaker", "Stormbreaker", WeaponClass.Axe, Tier.Legendary, Shrine.Woodcutting);
    public static readonly Definition Bow = new("bow", "Enchanted bow", WeaponClass.Bow, Tier.Enchanted, Shrine.Ranged);
    public static readonly Definition Pick = new("pick", "Enchanted pick", WeaponClass.Pick, Tier.Enchanted, Shrine.Mining);
    public static readonly Definition Ullr = new("ullr", "Ullr's Bow", WeaponClass.Bow, Tier.Legendary, Shrine.Ranged);
    public static readonly Definition Brokkr = new("brokkr", "Brokkr's Pick", WeaponClass.Pick, Tier.Legendary, Shrine.Mining);

    public static readonly Definition[] All = { Hammer, Spear, Sword, Axe, Bow, Pick, Mjolnir, Gungnir, Hofund, Stormbreaker, Ullr, Brokkr };

    public static Definition Find(string id)
    {
        foreach (var d in All)
            if (d.Id == id) return d;
        return null;
    }
}
