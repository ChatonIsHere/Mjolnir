# Runeforged: design

Runeforged turns Mjolnir into a mod about enchanted weapons. Mjolnir becomes one of its built-in legendaries. The
mod is written as if it had never been released: there's no backwards compatibility with Mjolnir's skills, saves,
config or commands.

This document covers:
- the game rules: skills, attunement, forging and each weapon;
- the code structure that keeps weapons modular;
- the order of work.

Anything marked **Open** still needs a decision.

## 1. The rules in one page

- **Magic is a skill.** Each of the five skill shrines (Forging, Melee, Woodcutting, Ranged, Mining) has an
  **Attuned** skill. Attuned at a shrine lets you attune to that shrine's weapons and use their basic magic: throw and
  recall for the throwing weapons, and the basic enchantment for the rest.
- **More skills branch off Attuned,** two levels deep, in each tree. Each tree is complete on its own: attune at one
  shrine and you can work up to every skill in its tree without touching another. The only skills outside that are
  the smithing ones (Enchanter, Legendsmith), which belong to Forging.
- **Weapons come in three tiers:**

  | Tier | What it is |
  | --- | --- |
  | Mundane | Normal game items. This mod adds snap-together spears. |
  | Enchanted | A mundane weapon forged with magic by a smith with **Enchanter**. |
  | Legendary | A named weapon forged by a smith with **Legendsmith**, at a legendary site, with a forge core from a combat trial, in a storm when TownRain is installed. |

- **To use a weapon's magic, you must be attuned to it.** You attune at the weapon's shrine, in a 10-second ritual
  that ends in a lightning strike. You need that shrine's Attuned skill.
- **Two attunements per player, one per hand.** Grip, recall and trigger only work for the hand the weapon was
  attuned with.
- **Legendaries are better versions of a weapon, and look it.** Each has three ranks, one per combat trial:
  - Rank I (forged with the first trial's core) unlocks its signature ability;
  - Rank II and III (each a later trial's core) improve the signature or add a new ability, with stats rising each
    rank.
- **Runes are cut into the metal parts** of every magical weapon, one rune per property. They light up for the
  properties you can use. Only Mjolnir carries the triquetra knot.

## 2. Skill trees

The `lN` labels give a skill's depth: l1 is Attuned, l2 sits one level above it, l3 two levels above.

| Shrine | l1 (a root: no skill needed first) | l2 | l3 |
| --- | --- | --- | --- |
| Forging | Attuned: enchanted hammers (throw, recall, flick, catch, pin) | Stormcaller (hammer lightning); Enchanter (smithing) | Stormrider (flight, needs Stormcaller); Legendsmith (smithing, needs Enchanter) |
| Melee | Attuned: enchanted spears (throw, recall) and swords (recall, rune edge) | Skewer, Brace | Vault, Harpoon |
| Woodcutting | Attuned: enchanted axes (whirling throw, recall) | Feller, Splitter, Storm Edge (axe lightning) | Timber, Woodsman's Call, Boomerang |
| Ranged | Attuned: enchanted bows (guided arrows, recall) | Seeker, Pinning Shot | Arrow Rain, Phase Shot |
| Mining | Attuned: enchanted picks (thrown mining, recall) | Vein Splitter, Grapple | Tremor, Lodestone |

**Attuned is a root:** it needs no other skill, so it can be a player's very first point at that shrine. The game's
trees already have several roots each (Power Strike, and the Gatherers; Ranged has Quickdraw, Slowdraw and Feather
Gatherer), and CustomSkillsAPI takes an empty list of what a slot needs. It's placed on the shrine beside the
tree's other roots.

**Not doubling vanilla skills:** the game already has these, so Runeforged's skills avoid them:
- Ranged: Two-Shot and Three-Shot (more arrows), Arrow Gatherer;
- Mining: Echo (finding ore), Boulder Destroy, Dynamite Strike, Ore Gatherer;
- Woodcutting: Branch Shatter;
- Melee: Power Hit, Shockwave, CrossSlash.

**Costs:** Attuned 1 point, l2 skills 1 point, l3 skills 2 points. Enchanter costs 2 and Legendsmith 3: they're the
gate to the whole economy.

**No cross-tree links.** Hammers and axes each have their own lightning: Stormcaller in Forging, Storm Edge in
Woodcutting. They share code (one charge trait with a profile per class) but never a skill, so Mjolnir and
Stormbreaker work separately.

Forging holds two branches side by side: the hammer branch (Stormcaller, Stormrider) for fighters, and the smithing
branch (Enchanter, Legendsmith) for smiths. A hammer fighter never needs the smithing branch.

**Legendsmith:** it gives basic magic for every class, so a smith can test what they forge. Every skill past l1 still
needs that shrine's own tree.

**Moving off Heartcall.** Mjolnir leaned on the game's Heartcall skill in three places. Each one changes:

| Was | Becomes |
| --- | --- |
| Worthy sat after Heartcall in the Forging tree | Attuned is a root in every tree, needing nothing first |
| Binding: Heartcall, then raise within 3 s | Attuning: the shrine ritual |
| Thor: Heartcall, then raise to charge | Stormcaller: raise and hold for a second |
| Heartcall on your own hammer empowered it for 10 s | Empowering comes with Stormcaller's charge; an uncharged hammer isn't empowered |
| Rites and lightning forging wanted a Heartcall-empowered hammer | Rites: a strike from any hammer. Lightning forging: a Stormcaller charge |

Heartcall itself keeps working as the game made it; Runeforged just stops hooking it.

**What each skill does:**
- **Forging**
  - **Stormcaller:** raise an attuned hammer straight up over your head and hold it there: after a second the storm
    answers and lightning charges it, more the longer you hold it up. No Heartcall first (see "Moving off Heartcall"
    above). As built, it charges an attuned spear the same way. A charged hammer is also empowered: a wider homing cone, more range and a higher damage cap, growing with
    the charge. Charged hits explode, chain, Thunderclap, share charge, and do lightning forging. (Today's Thor,
    renamed.)
  - **Stormrider:** spin a tasselled hammer to full, then thrust: flight, as now.
  - **Enchanter:** forge enchanted weapons (the enchanting rite, section 5).
  - **Legendsmith:** forge legendary weapons (the legendary rite).
- **Melee**
  - **Skewer:** a thrown spear pins a small creature where it lands (the stunnable ones, as hammer pinning) until you
    pull the spear out.
  - **Brace:** plant the spear butt-down and hold it pointing forward. A creature that runs onto it takes heavy
    damage and stops.
  - **Vault:** plant the spear ahead of you and push off from it. You arc over it, far enough to cross a small gap
    (about 3 m) or onto a ledge at chest height. The push-off is aimed by where you plant it and how you push.
  - **Harpoon:** call the spear back while it's stuck in a creature. The creature is dragged toward you, or you
    toward it if it's too heavy.
- **Woodcutting**
  - **Storm Edge:** raise an attuned axe to the sky and lightning charges it, as Stormcaller does a hammer. A charged
    hit chains lightning through nearby creatures, and a charged throw crackles through every tree it fells.
  - **Feller:** a hard throw through a standing tree fells it the way the axe was going and flies on, up to three
    trees a throw (what Stormbreaker does today).
  - **Splitter:** a thrown hit on a log splits it, as a felling strike would.
  - **Timber:** a tree felled by your throw hurts creatures it falls on.
  - **Woodsman's Call:** calling the axe back drags a felled log within 3 m of where it was along with it.
  - **Boomerang:** thrown sidearm, spinning flat, it curves round and comes home (today's Stormbreaker sidearm throw).
- **Ranged**
  - **Seeker:** a fully drawn arrow curves round cover to a creature you looked at as you loosed it (a stronger, slower
    homing than the basic guidance).
  - **Pinning Shot:** an arrow pins a small creature, as Skewer does.
  - **Arrow Rain:** an arrow loosed straight up comes down as a shower on the spot you looked at.
  - **Phase Shot:** an arrow passes through the first creature and carries on.
- **Mining**
  - **Vein Splitter:** a thrown pick that hits an ore vein bores on through it, mining every chunk along its line.
  - **Grapple:** throw the pick into rock and call it while gripping: you're pulled to it instead. Climbing and cave
    crossing.
  - **Tremor:** slam the pick into the ground. A shockwave stuns creatures nearby and loosens ore round you (the
    Thunderclap code, earth-flavoured). It's a fight skill: Dynamite Strike breaks rock, Tremor stops creatures.
  - **Lodestone:** while you hold an attuned pick, loose ore and gems within 8 m drift to your feet.

**As built (phase 5):**
- **Where they sit:** Melee: Skewer and Brace after Attuned; Harpoon after Skewer, Vault after Brace. Woodcutting:
  Feller and Splitter after Attuned; Timber and Boomerang after Feller, Woodsman's Call after Splitter.
- **Skewer:** the spear sticks in the creature part nearest its head, stunned and held still, until it's called.
- **Harpoon:** a creature bigger than `HarpoonMostSize` isn't dragged: the player leaps to it instead (an arc that
  lands 1.5 m short), and the spear comes back to the hand. Dragging stops 1.8 m away, or after 6 s.
- **Brace:** the butt within 0.35 m of the ground by the feet, the shaft rising 5° to 60°, held for a quarter second.
  A creature running onto the point takes `BraceDamage` (×0.75 to ×1.5 by how fast it ran on), with a stun and a
  push; each creature once every 1.5 s.
- **Vault:** the low end planted 0.5 m to 2.2 m ahead, then a push down of 12 cm within a quarter second. The arc is
  `VaultSpeed` forward and `VaultHeight` up, scaled by the push; 1.5 s between vaults.
- **Feller** fells the whole tree from its stump, the way the axe was going; the axe flies on at 85% speed.
  **Splitter** splits a felled log at its nearest joint, or breaks the last piece into wood.
- **Timber:** for 8 s each falling piece hurts the creatures it touches, `TimberDamage` scaled by its speed.
- **Woodsman's Call** drags a felled log lying within 3 m of the axe home behind it.
- **Boomerang is axes only:** a hammer thrown spinning flat no longer curves. Axes never blast or Thunderclap: a
  charged axe chains instead.

**Rank II and III, as built:**
- **Mjolnir:** II, the stream forks on to the nearest other creature within 8 m (60% of the damage) and drains 40%
  slower. III, storm call: in a storm, its hits bring lightning down (moved here from rank I).
- **Gungnir:** II, pierce: a throw passes through a creature in line, up to three. III, Odin's mark: held pointing at
  a creature (within 3°, out to 80 m) for 0.6 s marks it for 60 s, with a gold marker only its owner sees. A throw
  within 60° of the way to it, from up to 120 m, locks straight on.
- **Stormbreaker:** II, circles half as big again and twice the range (`BifrostRange`, 60 m, so 120 m). III, thunder
  cleave: an overcharged throw leaves a lightning wall along its first 25 m (or to where it stopped) for 4 s,
  standing from the ground to just over the path; each creature crossing it is hit once.
- **Hofund:** II, Heimdall's sight: creatures (red) and players (blue) within 40 m show as small diamonds through
  walls, refreshed twice a second. It's a per-player setting ("Heimdall's sight", on by default). III, Rally: on the
  bridge, pulling the trigger while pointing at no destination looks for a player within 4° of the blade, in sight;
  everyone on the bridge goes to them.

## 3. Attunement

- **Who:** you need the Attuned skill of the weapon's shrine, or Legendsmith.

  | Class | Shrine |
  | --- | --- |
  | Hammer | Forging |
  | Sword, spear | Melee |
  | Axe | Woodcutting |
  | Bow | Ranged |
  | Pick | Mining |

- **Slots:** two per player, one per hand. Attuning a weapon in your left hand fills the left slot, replacing what
  was there; that weapon goes back to being plain enchanted, unowned. A weapon can only be attuned to one player at a
  time.
- **Per hand:** grip-to-recall, flicks, the trigger and the catch only answer on the attuned hand. This removes every
  "which hand did they mean" question: the Stormbreaker trigger bug, and Hofund's left or right aim.
- **What it does:**
  - An attuned weapon's magic works only for its owner.
  - Anyone can pick up and use an enchanted weapon, but only as the mundane item it is.
  - Legendaries can only be lifted by their owner: the Mjolnir rule, kept and widened. Others find them too heavy.
    As built: a bound legendary is weighed as Mjolnir is; a whole one (Hofund, Ullr's Bow) stays fixed where it is
    while only someone else holds it.
- **Persistence:** attunements survive logging out, restarts and death, as bindings do now.

### The attunement ritual

Stand within 2 m of the shrine's centre, hold the weapon up in the hand to attune (the hand above your head, the
weapon pointing up), and keep it there for 10 seconds:

| Time | What happens |
| --- | --- |
| 0-2 s | A low hum. Sparks crackle along the weapon's metal; its runes flicker faintly. |
| 2-4 s | A rune circle burns into the ground round the shrine with a deep chime, in the shrine's pattern and colour. |
| 4-6 s | A second, smaller circle rises up round you to waist height and turns. Wind; dust lifts. |
| 6-8 s | The weapon's runes light one by one, each with a click. Crackles grow louder and arc between weapon and circle. |
| 8-9.5 s | Everything goes quiet for a moment. The sky dims overhead, and the circles flare white. |
| 10 s | A big lightning strike down onto the weapon. Thunder, a shockwave across the ground (no damage), and the runes burn in and stay lit. |

**Breaking it off:** lowering the weapon or stepping out of the centre stops the ritual. The circles collapse with a
fizzle, and you start again.

**Visuals:** each shrine has its own circle pattern and colour, all existing Runeworks rune-circle patterns:
- Forging: `compass`, orange;
- Melee: `valknut`, red;
- Woodcutting: `spiral`, green;
- Ranged: `star8`, ice blue;
- Mining: `star6`, amber.

**Shrine centres:** taken from the game's shrine positions, so no setup is needed:
- Forging (-641, 152, 28)
- Melee (-1400, 177, 169)
- Woodcutting (-413, 164, 19)
- Ranged (-834, 214, 377)
- Mining (-822, 181, -54)

**As built (phase 7):** the ground circle is 2.4 m across the shrine's centre (a rune circle at scale 1.5). From 6 s
bolts jump from the weapon to the circle's rim every quarter to half second. The weapon's runes flare one by one, each
with a small crackle for its click. The hush darkens the sky for everyone within 80 m (Runeworks `sky-dim`) until just
after the strike.

Unattuning is the same ritual at any shrine with the weapon held down at your side, 5 s. Admins have
`runeforged attune` / `unattune` for testing.

## 4. Weapons

### Mundane spears (new)

- **Building:** spear heads (Standard, Pyramid, Spiky) snap onto Rod Long, Rod Medium and Handle Spear at a crafting
  station like any other part.
  - The game ships spear heads with an untyped insert, so nothing takes them. At load, both server and client give
    the insert a spear type and add that type to those handles' end slots.
  - This is a prefab change, so it needs the mod on every client, which the mod requires anyway.
- **Thrown:** it flies like an arrow, point first, turning to follow its arc. It hits with the head's damage, sticks
  in what it hits, and can be pulled out.
- **Light aim help:** a 2-3° cone gently bends the path toward a creature. There's no lock and no return: good aim,
  not magic.
- Usable by anyone, no skill.

### Enchanted weapons

Any mundane weapon of a class, enchanted by the enchanting rite (section 5). It keeps its look and stats, gets runes,
and gains its class's basic magic for whoever is attuned to it:

| Class | Basic magic (shrine Attuned) |
| --- | --- |
| Hammer | Throw (homing, distance bonus), recall, flicks, perfect catch, pin, and every head and handle trait Mjolnir has now (ricochet, pierce, spring back, tumble...) |
| Spear | Throw (point first, light homing, distance bonus), recall |
| Sword | Recall to the attuned hand; rune edge: hits on creatures add a small spark of damage |
| Axe | Whirling throw that cleaves up to two creatures, recall |
| Bow | Guided arrows (light homing on a full draw), recall to the attuned hand |
| Pick | Thrown pick mines where it hits, as a strike; recall |

**As built (phase 6):**
- **Where they sit:** Ranged: Seeker and Pinning Shot after Attuned; Arrow Rain after Seeker, Phase Shot after Pinning
  Shot. Mining: Vein Splitter and Grapple after Attuned; Lodestone after Vein Splitter, Tremor after Grapple.
- **Bows are whole items:** an enchanted bow is recorded as "Bow: <prefab>", like swords, and attuned rather than
  bound. Calling one (Fetch) lifts it and flies it straight to the hand with gravity off; after 4 s it appears there.
- **Guidance:** the server flies loosed arrows, so it steers them: a postfix on the arrow's flight step turns its
  velocity toward the target and keeps its speed. A full draw (85%) homes lightly (70°/s) on a creature within 8° of
  its line. **Seeker** takes the creature the archer was looking at (6° to the side, 12° up or down, out to 90 m)
  and turns hard (260°/s, harder close in so it never circles its target), aiming up to 3 m higher until it first sees it
  (less the nearer it gets, so a bump in the ground doesn't make it weave). It needn't see the creature when loosed.
  Arrows aim at the creature's body collider, not its outstretched arms (an arm takes the arrow, as in the game). A guided arrow that passes its target flies on unguided.
- **Pinning Shot** holds a small creature down for 4 s. **Phase Shot** passes through the first creature once, on
  at the speed it had. **Arrow Rain:** an arrow loosed within 21° of straight up is gone after 0.7 s; ten arrows fall
  on the spot the archer last looked at on the ground (within 10 s; else 25 m ahead), half of them on creatures
  there. They're cleared away after 8 s. Rain arrows count as the archer's (pinning, Winter's arrows).
- **Picks are recipe items** (a Pickaxe Head on any handle), bound and thrown like hammers. A thrown pick isn't
  lifted off the ground: it's meant to bite into rock. Whatever part of it touches a boulder (anything with health
  on the mining channel), the boulder takes the pick's own mining blow once a throw, and the pick drops (or sticks,
  with Grapple).
- **Vein Splitter:** that blow carries on to every boulder within 4 m behind it, along its way (the hardness check
  the game's area skills use applies).
- **Grapple:** a pick thrown at 6 m/s or more into terrain, a cave wall or a boulder sticks there. Called while stuck,
  its owner leaps to it (landing a metre short and a metre under it), then it comes to the hand.
- **Tremor:** the head of a held pick coming down onto the ground as fast as a Thunderclap needs (no charge) stuns
  creatures within 5 m for 2 s and pushes them out, and gives each boulder within 4 m the pick's own mining blow.
  6 s between tremors.
- **Lodestone:** while its owner holds the pick, loose ore (and coal) and gems within 8 m drift to their feet at up to
  4 m/s. A per-player setting ("Lodestone", on by default); the server's `Lodestone` setting can turn it off.
- **Ullr's Bow:** Winter's arrows leave a frost circle (2.5 m; 4 m from rank II) that slows creatures to 40% for 4 s;
  from rank II small creatures in it freeze solid for 1.5 s. Ullr's hunt (rank III): a creature hit leaves a trail
  only its archer sees for 30 s (Runeworks "trail").
- **Brokkr's Pick:** a charged strike (the game's Mining Power Strike) on a boulder breaks every boulder within 6 m
  in sight, and for 4 s loose ore drifts to the striker as Lodestone's does; 10 s between strikes. Rank II: 10 m,
  through rock. Rank III: ore from the boulders it breaks comes out as ingots (copper, iron, gold, silver, mythril;
  coal and gems stay as they are).

### Legendary weapons

A legendary has three ranks, one per combat trial. It's forged at rank I and upgraded by striking it on a legendary
anvil again with the next trial's core, in order:

| Rank | Forge core | Stats over the enchanted version | Abilities |
| --- | --- | --- | --- |
| I | First trial | +10% damage, +10% throw speed, recall 20% faster | The signature ability |
| II | Second trial | +20%, +20%, 35% faster | The signature improved, or a new ability |
| III | Third trial | +30%, +30%, 50% faster | A new ability, or the signature improved again |

The game has three trial tiers (section 5), so three ranks. Each rank also shows on the weapon (section 4a).

One per shrine, at least:

| Legendary | Shrine | Made from | Rank I: signature | Rank II | Rank III |
| --- | --- | --- | --- | --- | --- |
| **Mjolnir** | Forging | An enchanted mythril Hammer Head on a Handle Medium Straight, tasselled | **Stream:** charged, point and hold the trigger to stream lightning at creatures | Improve: the stream forks to a second creature and drains slower | Add: **Storm call:** in a storm, its hits call lightning from the sky onto the target and up to three others |
| **Gungnir** | Melee | An enchanted spear with a mythril head, and a Guard Pointy Ends | **Never misses:** its lock never breaks and it always comes back | Improve: it pierces through its target to the next one in line | Add: **Odin's mark:** point it at a creature to mark it; a throw anywhere near finds it |
| **Hofund** | Melee | An enchanted gold great sword (Great Sword, Thick Great Sword or Large Longsword blade) | **Bifrost:** held up, opens the Bifrost; hold the trigger, point at a destination and let go to send everyone on it there (full bridge with Heimdall, a mini Bifrost without: see below) | Add: **Heimdall's sight:** while held, creatures and players within 40 m show through walls for you | Add: **Rally:** point at a player anywhere in sight instead of a destination and everyone goes to them |
| **Stormbreaker** | Woodcutting | An enchanted mythril Axe Head GreatCurve on a Handle Medium Straight, plus a mythril Metal Hammer Head and a Craft Piece Side 2Way or 4Way | **Short Bifrost:** flick it to hover, call with the trigger held; the circles round you and it swap | Improve: bigger circles, from twice as far | Add: **Thunder cleave:** a charged throw leaves a lightning wall along its path that hits what crosses it |
| **Ullr's Bow** | Ranged | An enchanted Metal Bow with two mythril Bow Blades on it | **Winter's arrows:** arrows freeze where they hit, slowing creatures in a small frost circle | Improve: a wider circle, and small creatures freeze solid for a moment | Add: **Ullr's hunt:** a hit marks the creature; you see its trail for 30 s |
| **Brokkr's Pick** | Mining | An enchanted mythril Pickaxe Head (any handle), with a Crystal Gem Blue | **Heart of the mountain:** a charged strike breaks every ore chunk within 6 m loose and draws it to you | Improve: 10 m, through rock | Add: **Brokkr's touch:** ore it breaks falls as ingots |

Brokkr and his brother Sindri forged Mjolnir in the myth, so the Mining legendary is a nod to its maker.

**Bows in the game:** a Bow (wood) and a Metal Bow are whole items with their own string and arrow dock; a Metal Bow
takes Bow Blades (forged metal blades on its limbs) through Craft Piece Sides. Either can be enchanted. A wooden Bow
has no metal, so its runes are burnt into the wood instead (Runeworks' scorch style). Ullr's Bow needs the Metal
Bow, so its blades carry the runes and the rime.
- **As built (phase 6):** runes go along the bow itself, wood or metal, and the rime is a pale shimmer over the whole
  bow.

**Hofund's Bifrost, with or without Heimdall:**
- **With Heimdall:** the full bridge high over the spawn, with its destinations, keeper and stranding rule (as built).
- **Without Heimdall, the mini Bifrost:**
  - Held up, Hofund opens a circle on the ground round the holder, the size of Stormbreaker's Bifrost circles.
    Everyone standing in it is Hofund's company.
  - Pointing straight up and sending takes them back: the column centres on where the circle was and sets them down
    round it.
  - The circle closes after 60 s, or when the holder lets go of Hofund.
- **Choosing where to go, in both modes: hold, point, release.**
  - Hold the trigger: every destination shows as a beacon (a light pillar and its name), visible through walls and
    terrain, for the holder alone. A beam runs along the blade.
  - Point at one: it lights up.
  - Let go of the trigger: everyone goes there. Letting go while pointing at nothing (or after lowering the sword)
    cancels.
  - On the ground, through-wall beacons matter: the destinations are usually behind hills and buildings. On the
    bridge they help too, so both modes work the same way.

### 4a. How a weapon looks

Each tier changes how a weapon looks, so you can tell at a glance what you're holding:

- **Enchanted:** its runes appear on the metal parts (section 6). Nothing else changes.
- **Legendary:** the rite remakes it.

  | Legendary | What the rite changes |
  | --- | --- |
  | Mjolnir | Turns full mythril: the wooden handle becomes mythril. The triquetra knot burns into the head's faces. |
  | Stormbreaker | The Metal Hammer Head is forged onto the side of the axe (on a Craft Piece Side), facing out. |
  | Gungnir | The wooden shaft turns white gold, and a small guard (Guard Pointy Ends) is forged on below the head: a winged spear. |
  | Hofund | The guard and handle turn gold to match the blade. A faint Bifrost shimmer runs along the blade's edge. |
  | Ullr's Bow | The Bow Blades turn white gold, with frost rime on them that never melts. |
  | Brokkr's Pick | The Crystal Gem Blue is set into the head, and a forge glow plays over it. A metal handle turns gold. (Not red iron: that would make the head softer than mythril.) As built: the gem is used up by the rite, and the ember forge glow over the head stands for it. |

- **Ranks:** each rank burns in one more ring of runes round the weapon's main metal part. At rank III the runes
  glow faintly all the time, and sparks drift off it in a storm.
- **As built (phase 4):** Hofund's blade has a faint rainbow shimmer. A rank III legendary sparks while the storm is
  past the legendary rite's threshold. Both are Runeworks item auras (ItemAuras).
- **As built (phase 6):** Ullr's rime is a pale blue shimmer, Brokkr's forge glow an ember one (both ItemAuras).

Material swaps use what binding uses now (a part's PhysicalMaterial set by the server, synced to everyone). Extra
parts are forged on with the same slot joining the Stormbreaker and Gungnir forges use. The shimmer, the rime and the
glow are Runeworks effects on top (section 7a).

**Weapon changes from today:**
- **Stormbreaker:**
  - starts as an axe: the Axe Head GreatCurve on the end of a wooden Handle Medium Straight, which is shorter than
    the Rod Long it uses now (the GreatCurve's insert fits a handle's end, like a hammer head);
  - the legendary rite adds the hammer head on the side, facing out (confirm the side in game);
  - the handle stays wood: nothing turns it mythril;
- **Gungnir:** made from an enchanted spear with a mythril head (a mundane spear snapped together, then enchanted),
  no longer from a loose spear head and a rod.
- **Hofund:** it's never thrown, so it doesn't need throw or recall magic. Like every magical weapon, its owner
  attunes to it (at the Melee shrine) to use the Bifrost. Its rite is the legendary rite like the rest, which makes
  it expensive: a gold great sword, a forge core, a legendary site and a storm.

## 5. Forging rites

A rite takes three things:
1. items laid on an anvil (within 1.2 m of it, close together);
2. a strike on the anvil from any hammer the smith holds: a plain one does, with no charge and no skill move, so the
   first rite on a new server needs nothing magic (user decision, 3 Dec). Setting items down never sets a rite off,
   because only a hit from a held hammer counts. Only a rite's own ingredient on the anvil (the Crystal Gem Blue, a
   forge core) makes a strike a rite, so ordinary forging on the anvil goes on as the game made it;
3. conditions that must hold at that moment.

**Only smiths forge.** Enchanting needs Enchanter; forging a legendary and every rank upgrade need Legendsmith. A smith
can forge for anyone: what comes off the anvil belongs to nobody until someone attunes to it.

When they all hold, lightning forges the items into the result. When one fails, the strike fizzles: a spark and a
dull clang, and the server log and the smith's game say what's missing.

| Rite | Laid on the anvil | Who | Where and when |
| --- | --- | --- | --- |
| Enchanting | A mundane weapon, plus a Crystal Gem Blue (the game files it as a Magical Resource) | Enchanter | Any anvil, under open sky |
| Legendary (forge, or upgrade a rank) | The legendary's base weapon and any parts it adds (Stormbreaker's hammer head and Craft Piece Side, Gungnir's guard), plus the forge core; to upgrade, the legendary and the next core | Legendsmith | An anvil at a legendary site, under open sky, in a storm if TownRain is installed |
| Lightning forging | Anything hot and part-forged, or a finished weapon to charge | Stormcaller | Any anvil |

**Forge cores:** the combat trials' rewards.
- There are three: **Smelter Gem 1, 2 and 3**, one from each combat trial.
- Gem 1 forges a legendary at rank I, Gem 2 takes it to II, Gem 3 to III.
- In the game they unlock smelting: Gem 1 silver and red iron, Gem 2 mythril, carsi and white gold, Gem 3 Evinon
  steel and orchi. Spending one on a legendary means not putting it in the smelter: a real choice.

**Legendary sites:**
- An anvil at a position on high ground, from a configurable list.
- `runeforged site add <player>` saves where that player stands.
- Testing starts with one by the Ranged Shrine (-834, 214, 377), about 85 m above the town.
- **As built:** the first time a player comes within 40 m of a site, an anvil is spawned there if none stands within
  the site's radius. Each site is checked once a server run.
- **Open:** the real hill.

**Storms:**
- With TownRain, the rite needs a storm past half strength. Its strike calls a real bolt down onto the anvil.
- Without TownRain, the site and the core are enough.
- An admin's made-up storm counts, for tests.
- Snow counts as it does for the storm boost now: a snowstorm is weaker than a rain storm at the same height (it
  counts the `StormSnowShare` part of one), so only heavy snow reaches the threshold.

## 6. Runes

Every magical weapon has runes cut into its metal parts. A rune stands for a property:
- a rune glows when you can use that property (you're attuned and have the skill);
- it stays dark when you can't;
- it flares when the property fires.

So a weapon shows what it can do, and what you can do with it.

| Rune | Meaning | Property |
| --- | --- | --- |
| ᚱ Raidho | journey | Throw and recall |
| ᚦ Thurisaz | thunder | Lightning (Stormcaller, Storm Edge, chain, Stream) |
| ᛖ Ehwaz | horse | Stormrider flight, Vault |
| ᛏ Tiwaz | Tyr, true aim | Homing, Never misses |
| ᛉ Algiz | protection | Brace |
| ᛜ Ingwaz | seed, holding | Skewer, Pinning Shot |
| ᚷ Gebo | gift | Charge sharing |
| ᛃ Jera | harvest | Feller, Splitter, Timber |
| ᛁ Isa | ice | Winter's arrows |
| ᛇ Eihwaz | yew, the bow | Seeker, Arrow Rain, Phase Shot |
| ᚠ Fehu | wealth | Vein Splitter, Lodestone, Heart of the mountain |
| ᛚ Laguz | flowing, pull | Grapple, Harpoon, Woodsman's Call |
| ᚺ Hagalaz | hail, storm | Storm call, Thunder cleave |
| ᛞ Dagaz | breakthrough | Bifrost, short Bifrost |
| ᛋ Sowilo | sun | An enchanted sword's edge |
| ᚨ Ansuz | Odin | Odin's mark |
| ᛟ Othala | heritage | Marks a legendary (one on every legendary) |

**Placement:** along the flat faces of metal parts, both sides. Wooden parts get none.

| Part | Where the runes go |
| --- | --- |
| Blades | A line along the centre of each face |
| Hammer heads | Each cheek |
| Axe heads | The cheek above the edge |
| Spear heads | Down the centre ridge |
| Pick heads | Along the top |
| Guards | One rune each side |
| Bow Blades | Along each blade; on a wooden Bow, burnt into the limbs |

Mjolnir alone wears the triquetra knot on its head's two faces, with its runes round the head's sides.

**As built (phase 4):** the runes are read from the hand end, and a legendary's rank bands sit next to the hand.
- Every rune is lit by the owner being attuned and able to use the weapon. Thurisaz and Hagalaz also need
  Stormcaller (on hammers) or Storm Edge (on axes), and Ehwaz needs Stormrider.
- Rank III makes every rune and band glow faintly all the time.
- Thurisaz brightens with a held charge. Raidho flares when flight starts, and Hagalaz flares when lightning chains.
- **As built (phase 7):** a rune flares whenever what it stands for fires: Tiwaz on a homing lock, Jera on a felled
  tree, Laguz on a haul, harpoon or grapple, Algiz on a brace hit, Ehwaz on a vault, Ingwaz on a skewer or pin,
  Eihwaz on Seeker, Arrow Rain or Phase Shot, Isa on Winter's arrows, Fehu on a split vein or Brokkr's strike,
  Sowilo on the rune edge, Ansuz on Odin's mark, Gebo on a shared charge, Dagaz when a Bifrost opens.
- **Other parts:** a guard carries the weapon's first rune on each side; Stormbreaker's side hammer head carries its
  last two (Hagalaz, Dagaz). Bows carry their row along the bow itself, not per blade.
- The server sends each loaded magic item's runes and glow when they change, and everything again every 10 s.

| Weapon | Runes |
| --- | --- |
| Enchanted hammer | Raidho, Tiwaz, Thurisaz (Stormcaller), Ehwaz (Stormrider) |
| Mjolnir | Othala, then the hammer's, then Gebo, Hagalaz (Stormcaller) |
| Enchanted axe | Raidho, Tiwaz, Thurisaz (Storm Edge), Jera (Feller, Splitter or Timber), Laguz (Woodsman's Call) |
| Stormbreaker | Othala, then the axe's, then Hagalaz (Storm Edge), Dagaz |
| Enchanted spear | Raidho, Tiwaz, Thurisaz (Stormcaller), Ingwaz (Skewer), Algiz (Brace), Ehwaz (Vault), Laguz (Harpoon) |
| Gungnir | Othala, then the spear's, then Ansuz |
| Enchanted sword | Sowilo |
| Hofund | Othala, Sowilo, Dagaz |
| Enchanted bow | Raidho, Tiwaz, Eihwaz (Seeker, Arrow Rain or Phase Shot), Ingwaz (Pinning Shot) |
| Ullr's Bow | Othala, then the bow's, then Isa |
| Enchanted pick | Raidho, Fehu (Vein Splitter or Lodestone), Laguz (Grapple) |
| Brokkr's Pick | Othala, Raidho, Fehu, Laguz (Grapple) |

A rune with skills in brackets glows once its owner has any one of them; the rest glow for anyone attuned who can
use the weapon.

**Runeworks needs a new decal:** `Decals.Runes(part, runes, ...)`, laying a row of runes along a part's longest flat
face, with per-rune glow (section 7a).

## 6a. Wraps and colour

Leather and rope are the only parts a player can colour. Metal and wood keep their material's look.

- **Wraps:** tie a Rope Clump or Soft Fabric Medium Strips (the game's leather strips, Dais Leather) to a magical
  weapon's handle, as a tassel is tied now, and it wraps the grip. The wrap takes the colour of what it was tied
  from.
- **Tassels** (Mjolnir) work as now.
- **Handles with a leather grip of their own:** the grip's leather is tinted to the wrap's colour. Only its leather
  sub-material is touched; which handles have one is checked when building.
- **DyeingAPI (optional):** it dyes items by giving them a dyed material, so a rope or leather dipped in dye carries
  its colour into the wrap or tassel tied from it. Without DyeingAPI, wraps take the material's natural colour.
- Wraps are cosmetic, saved with the weapon, and shown to everyone.
- **As built (phase 7):** wraps and tassels go on bound weapons with a short or medium handle (hammers, axes,
  spears, picks). Swords and bows, which are attuned as whole items, take neither. No handle has its own leather
  grip tinted, and there's no DyeingAPI support yet: a wrap takes its material's natural colour. All three are left
  for later (section 9).
- **As built (phase 4):** a rope tie makes the tassel. A leather tie (strips, or any leather or fabric material)
  winds a spiral strip up the grip instead: one turn every 2.5 cm, over the lower half of the handle. Untying gives
  back what was tied.

## 6b. Skill icons and tutorials

**Icons:**
- Every skill gets its own icon, drawn to sit naturally among the game's: the same size, line weight and palette.
- The game's own icons are extracted first (UnityPy, already set up) to match their style.
- One motif per skill, for example:
  - Attuned: the shrine's symbol inside a rune ring;
  - Stormcaller: a raised hammer under a bolt;
  - Stormrider: a hammer with motion lines;
  - Skewer: a spear through a ring;
  - Brace: a planted spear;
  - Vault: an arc over a spear;
  - Harpoon: a spear on a line;
  - Feller: an axe through a trunk;
  - Storm Edge: an axe under a bolt;
  - Enchanter: a rune over an anvil;
  - Legendsmith: a crown over an anvil.
- The icons are drawn as vectors and rendered to the game's texture size, so they can be redrawn or tinted.

**Tutorials:**
- Mjolnir's practice orbs passed as soon as they started. Runeforged makes them real.
- The game's practice is built into each skill:
  - props to spawn at the practice spot (`staticContentPrefabs`, `dynamicContentPrefabs`);
  - a practice trigger that completes it when the skill is used;
  - glyph pictures showing the steps (`practiceGlyphSprites`).
- Each skill gets all three:
  - a practice weapon, attuned to the practising player for the practice only and gone after;
  - a target to use it on (a dummy, a log, a stump, a boulder);
  - two to four step glyphs, in the icons' style.

  The practice completes when the server sees the move done properly: a throw that lands and a recall that's
  caught; a brace that stops a charge; a vault over the practice gap.
- **Checked:** the game completes a practice when the skill it executes has the practising orb's
  `SkillPracticeTrigger`. So a practice passes by executing the skill once for the player.
- **As built (phase 4):** practice starts when a player begins at the orb, and an iron practice weapon of the
  skill's class appears in front of them at waist height. Strike practices get an anvil too. All of it goes when they
  stop or leave.
  - **Attuned Forging, Melee and Woodcutting:** throw the practice hammer, spear or axe so that it hits.
  - **Stormcaller and Storm Edge:** hold the hammer or axe straight up under open sky until the storm answers.
  - **Enchanter and Legendsmith:** strike the anvil with the hammer.
  - **Attuned Mining** (phase 6): throw the practice pick so it hits. **Attuned Ranged:** a bow and five arrows
    appear; loose an arrow that hits something alive.
  - **Stormrider:** still passes at once: it needs your own tasselled hammer.
  - Each moving practice has two step pictures, drawn in the icons' style.
  - **Known issue:** a spear head the server spawns and finishes itself shows no blade on clients, though it's
    whole on the server. The practice spear has this; spear heads players forge don't.
- **As built (phase 7):** every skill but Stormrider has a real practice. The move table lives in Shared
  (`Skills.MoveOf`), so the server's practice and the client's pictures agree.
  - The practice hammer, spear, axe or pick is bound to the player for the whole practice, as a lent trial binding
    that a throw doesn't end, so the skill being practised works with it. A practice bow counts as an enchanted bow
    attuned to them.
  - **Do it:** Brace, Vault, Boomerang, Arrow Rain, Grapple, Tremor, Vein Splitter and Lodestone pass when the skill
    itself fires, with the practice weapon. Their picture is the skill's own icon.
  - **Throw so it hits:** the Attuned throwing skills, Skewer, Harpoon, Feller, Splitter, Timber and Woodsman's Call.
  - **Shoot so it hits something alive:** Attuned Ranged, Seeker, Pinning Shot, Phase Shot.
  - Mining practices put a boulder (Attuned Mining, Vein Splitter) or three copper ore (Lodestone) 2.5 m ahead.
  - The recall-and-catch half of "a throw that lands and a recall that's caught" isn't checked.
  - `rf practise <player> <skill>` practises without an orb, for tests.

## 7. Code structure

**As built:** the definitions (`Definition.cs`, `Spears.cs`, `Recipes.cs`), the skill table (`Skills.cs`) and the runes
(`Futhark.cs`) are data in Shared, as planned. Behaviour stayed in one file per feature in `src/Server/` (Flight,
Recall, Weight, Ritual, Rites, Spearcraft, Clearcut, Archery, Mining, Hofund, Ranks...), with each skill gate checked
where it acts (`Skills.Has` / `CanUse`), rather than in trait classes. The trait layer below was put off: the feature
files are small enough, and traits would have meant rewriting working code for no change in play. The plan as it was:

The point of the restructure is to make a weapon mostly data, with behaviour in small reusable traits.

```
Runeforged/
  src/Shared/          both builds
    Weapons/           the definitions: one file per class (Hammers.cs, Spears.cs, Swords.cs, Axes.cs, Bows.cs, Picks.cs)
    Definition.cs      a weapon: id, name, class, tier, recipe (parts, metals), shrine, traits, runes, rite
    Skills.cs          every skill: tree, position, cost, what it needs, which traits it gates
    Runes.cs           the rune for each trait
    Wire.cs            one message id, as now
  src/Server/
    Core/              Attunement (two per-hand slots, saved), Ritual (shrine attuning), Rites (anvil recipes),
                       Flight (one throw, home and return engine), Recall, Trigger, Weight, Store
    Traits/            one file per trait: Throw, Homing, Ricochet, Pierce, Cleave, Boomerang, Feller, Splitter,
                       Timber, WoodsmansCall, Lightning, Stream, StormCall, Clap, ShortBifrost, Skewer, Brace,
                       Vault, Harpoon, ...
    Commands.cs        runeforged ... (short alias rf)
  src/Client/          visuals only: rune decals, the ritual, aim beams, the tablet's settings
  docs/                this design; one page per weapon class
```

**Traits** hook a fixed set of events. A trait asks the skill registry whether the owner may use it, so the skill
gate lives in one place:

```csharp
internal abstract class Trait
{
    public string Id;
    public Skill Needs;                                   // null: the class's Attuned is enough
    public virtual void Thrown(Weapon w, Throw t) { }
    public virtual void Hit(Weapon w, Hit h) { }
    public virtual void Returning(Weapon w) { }
    public virtual void Caught(Weapon w, Controller hand) { }
    public virtual void Trigger(Weapon w, bool down) { }
    public virtual void HeldTick(Weapon w, float dt) { }
}
```

**Definitions** read as a list of what the weapon is:

```csharp
Legendary("mjolnir", "Mjolnir", WeaponClass.Hammer)
    .Parts(head: HammerHead, handle: HandleMediumStraight, metal: Mythril, tassel: true)
    .Traits(Throw.Hammer, Recall, Stream, StormCall.Awakened)
    .Runes(Othala, Raidho, Thurisaz, Hagalaz)
    .Knot();
```

**Flight** is today's hammer flight, generalised:
- one engine with a profile per class: hammers tumble, spears and arrows fly point first, axes whirl;
- homing, the distance bonus, avoidance, teleport-home and the catch stay shared.

Spear throw and recall are hammer throw and recall with a different profile, as asked.

**Per-hand everything:** Recall, Trigger and Weight take a (player, hand) pair rather than a player. That's the
biggest refactor; it touches nearly every server file.

**Memory rules carry over:**
- no `ConditionalWeakTable`;
- every dictionary emptied on leave or destroy;
- no allocations per physics step;
- every subscription unsubscribed.

**Naming:**

| | Value |
| --- | --- |
| Repo | ChatonIsHere/Runeforged |
| DLLs | Runeforged.Server and Runeforged.Client |
| Mod id | ChatonIsHere.Runeforged |
| Config section | `[Runeforged]` |
| Saves | `UserData/Runeforged/` |
| Console | `runeforged ...`, alias `rf` |

- Skill hashes are all new.
- The Mjolnir listing on TavernMods is retired by PR when Runeforged is listed.
- Heimdall's voice commands that call `mjolnir ...` move to the new names (ask the Heimdall session).

**Dependencies:**

| Mod | Required? | What for |
| --- | --- | --- |
| CustomSkillsAPI | Required | Skills |
| Runeworks | Required | Every effect (section 7a) |
| TownRain | Optional | Storms |
| Heimdall | Optional | Hofund's full Bifrost bridge (without it, the mini Bifrost) |
| TabletUILib | Optional (client) | The Runeforged tablet app: each player's settings, and the admin pages. Without it, settings are in the MelonPreferences file |
| Grippy | Optional (client) | Tells a slid grip from a real drop, so sliding your hand along a handle isn't a throw |
| DyeingAPI | Optional | Colour for wraps and tassels (leather and rope only) |

## 7a. Effects live in Runeworks

Every visual and sound effect goes into Runeforged's dependency Runeworks, so other mods can reuse it. Runeforged
only decides when to play them. They're built on a `runeforged` branch of Runeworks (the user's call), in a separate
worktree so the Heimdall session's own Runeworks work isn't disturbed, and told to that session as they land.

Wanted from Runeworks, beyond what it has (rune circles, sky beam, lightning, Bifrost, frost burst, scorches, knot):

| Effect | Used by |
| --- | --- |
| A rune row on a part, with per-rune glow and flare (`Decals.Runes`) | All runes, rank rings |
| An attunement sequence: build-up crackles, rising and turning circles, a hush, a big strike and shockwave, in a shrine's pattern and colour, cancellable | The attunement ritual |
| A forging flash and a fizzle (spark, dull clang) | Every rite |
| Crackling sparks along an item's metal, at a level (0 to 1) | Charge on hammers and axes, the ritual's build-up |
| An edge shimmer along a blade, in rainbow or a colour | Hofund |
| Rime on an item's metal | Ullr's Bow |
| A steady faint glow on an item's runes, and drifting sparks | Rank III |
| A lightning wall along a path, for a time | Thunder cleave |
| A frost circle that lingers, and frozen-solid creatures | Winter's arrows |
| A dimming of the sky round a spot | The attunement's hush |
| A trail left by a creature, seen by one player | Ullr's hunt |
| See-through outlines of creatures and players, for one player | Heimdall's sight |
| A Bifrost circle on the ground that holds while open | Hofund's mini Bifrost |
| Destination beacons (a light pillar and a name) seen through walls by one player, with a lit state | Hofund's aiming |
| An earth shockwave that cracks the ground | Tremor |
| A pulling line from a weapon to what it drags | Harpoon, Woodsman's Call |

## 8. Order of work

1. **Restructure, same gameplay:**
   - rename to Runeforged;
   - definitions, traits and skill registry;
   - per-hand attunement with two slots;
   - Flight generalised;
   - today's weapons rebuilt as definitions.

   Tests: the existing rover recipes, ported.
2. **Skills and attunement:** the five Attuned skills and the tree layout above; the shrine ritual; Thor renamed Stormcaller, and
   Storm Edge split off for axes.
3. **Rites and tiers:**
   - mundane spears;
   - the enchanting rite;
   - the legendary rite with sites, storms and forge cores;
   - Stormbreaker, Gungnir and Hofund reworked;
   - tier bonuses.
4. **Looks:** the Runeworks rune decal, the rune map and glow rules, legendary appearance changes, wraps and dye,
   skill icons and real tutorials.
5. **New skills:**
   - spear (Skewer, Brace, Vault, Harpoon);
   - woodcutting (Feller, Splitter, Timber, Woodsman's Call, Boomerang);
   - the legendaries' rank II and III abilities.
6. **New classes:** bows (Ranged) and picks (Mining) with their skills, Ullr's Bow and Brokkr's Pick.
7. **Rename and release:**
   - rename the repo to ChatonIsHere/Runeforged (the user's go-ahead first: it's public);
   - README in the Steady voice, CI releases;
   - list ChatonIsHere.Runeforged on TavernMods and retire the Mjolnir listing, by PR;
   - merge the Runeworks branch;
   - point Heimdall's voice commands at the new names, through the Heimdall session.

**Testing:**
- Each phase is tested headless with rovers and console commands on mjolnir-test, with test scripts kept on a
  separate tests branch.
- VR checks go on a list for the user: the ritual's look, per-hand recall, Vault, Brace, aiming. From phase 4:
  practice moves and where the practice weapon appears, the practice pictures, the skill icons in the tree, the
  leather wrap, whether runes read well, and the strength of Hofund's shimmer and the storm sparks. From phase 5:
  how Brace and Vault feel (the plant, the push), Odin's mark (3° is tight in a shaking hand), Heimdall's sight
  diamonds, Rally's pointing, the lightning wall and the stream's fork. From phase 6: drawing and loosing (does a
  real full draw read as 85%?), Seeker picking what you look at, Arrow Rain's spot, the frost circle and Ullr's
  trail, the bow's runes and rime, Grapple's leap, Tremor's slam (how hard it must be; headless, only
  the shake is tested, by `rf tremor`), Lodestone's pull, and Brokkr's charged strike, with its ore gather and smelting
  on natural boulders (boulders spawned by command drop no ore). From phase 7: Hofund's hold, point and release with
  the destination beacons (the lit one is untested headless), the tethers on Harpoon and Woodsman's Call, the rune
  flares and the runes on guards and Stormbreaker's side head, the ritual's arcs, rune clicks and dimmed sky, and the
  real practices (where the boulder and ore land; Tremor's slam with the practice pick).

## 9. Open questions

1. Where's the real legendary site (the hill)? Until then, the Ranged Shrine.

Left for later (phase 7 audit):
- wraps for swords and bows (attuned whole items, not bindings), a handle's own leather grip tinted to the wrap, and
  DyeingAPI colours;
- the true Brokkr look with the gem set into the head (now the ember glow stands for it);
- the recall-and-catch check in throw practices.

Checked when building rather than decided:
- which handles have a leather grip of their own;
- which side slot puts Stormbreaker's hammer head facing out.

Settled:
- forge cores are the three Smelter Gems;
- enchanting costs a Crystal Gem Blue;
- heavy snow counts as a storm;
- Ullr's Bow is a Metal Bow with mythril Bow Blades;
- Hofund without Heimdall opens the mini Bifrost;
- only their owner can lift legendaries.
