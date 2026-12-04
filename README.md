<p align="center"><img src="assets/badge-256.png" width="128" alt=""></p>

# Runeforged

A MelonLoader mod for A Township Tale. Enchant your weapons and attune them to yourself at the shrines, then throw
them, call them back to your hand and learn what each class can do. Hammers carry lightning, spears brace and vault,
axes fell trees from afar, bows guide their arrows and picks mine where they land. Smiths can forge six legendaries.
Install it on the server and every client.

## Playing

### Getting a weapon

1. **Enchant it.** A smith with **Enchanter** lays a mundane weapon and a Crystal Gem Blue close together on an anvil,
   under open sky, and strikes the anvil with any hammer. Lightning forges them: the weapon gets runes and its
   class's magic, and keeps its look and stats.
2. **Attune it.** Stand at the weapon's shrine with that shrine's **Attuned** skill. Hold the weapon straight up over
   your head and keep it there for 10 seconds, until the lightning strikes it. Lowering it or stepping away breaks
   the ritual off.

| Class | Shrine | A valid weapon |
| --- | --- | --- |
| Hammer | Forging | A Hammer Head, Hammer Head Small, Metal Hammer Head or WarHammer on Rod Medium, Rod Slim, Rod Long, Handle Tonfa, Handle Medium Straight, Handle Long Straight, Handle Medium Cool, Handle Large Cool, Handle Large Branch or Hebios Handle Naginata |
| Spear | Melee | A spear head (Standard, Pyramid or Spiky) on Rod Long, Rod Medium or Handle Spear. Spear heads snap onto these at a crafting station, and a mundane spear thrown point first flies like an arrow. |
| Sword | Melee | Any sword |
| Axe | Woodcutting | An axe head on a handle |
| Bow | Ranged | A Bow or a Metal Bow |
| Pick | Mining | A Pickaxe Head on any handle |

You have two attunements, one per hand. Attuning in your left hand fills the left one, and the weapon that was there
goes back to plain enchanted. Calling, flicks, the trigger and the catch only answer on the attuned hand. A weapon's
magic works only for the player attuned to it; anyone else can use it as the mundane weapon it is. Attunements
survive logging out, restarts and death. To unattune, hold the weapon down at your side at any shrine for 5 seconds.

**Legendsmith** lets a smith attune to and use every class's basic magic, so they can try what they forge. The
skills past Attuned still need each shrine's own tree.

### Skills

Each shrine gets its own tree. Attuned is a root: it needs no other skill, so it can be your first point there.

| Shrine | Attuned (1) | Next (1 each) | Last (2 each) |
| --- | --- | --- | --- |
| Forging | enchanted hammers | Stormcaller; Enchanter (2) | Stormrider (after Stormcaller); Legendsmith (3, after Enchanter) |
| Melee | enchanted spears and swords | Skewer, Brace | Harpoon (after Skewer), Vault (after Brace) |
| Woodcutting | enchanted axes | Feller, Splitter, Storm Edge | Timber and Boomerang (after Feller), Woodsman's Call (after Splitter) |
| Ranged | enchanted bows | Seeker, Pinning Shot | Arrow Rain (after Seeker), Phase Shot (after Pinning Shot) |
| Mining | enchanted picks | Vein Splitter, Grapple | Lodestone (after Vein Splitter), Tremor (after Grapple) |

Every skill except Stormrider has a real practice at its orb. A practice weapon of the right class appears in front
of you (with an anvil, a boulder or ore if the practice needs one), lent to you for the practice. Do the move with it
and the practice passes: throw it so it hits, shoot something alive, hold it up for the storm, strike the anvil, or
do the skill itself (a brace, a vault, a curving throw, a shower of arrows). Everything lent goes when you stop.

### Throwing and calling

Attuned hammers, spears, axes and picks can be thrown and called. Bows and swords are only called.

- **Throw it** hard and it flies without gravity, locking onto a creature in a narrow cone ahead. Each creature is
  hit once a throw, and the damage grows with the distance flown (from 5 m to the full bonus at 25 m). Thrown low or
  downward by mistake, it levels out half a metre above the ground instead of diving in. Hammers spin in a true plane
  picked by how you threw: overarm head over handle, sidearm flat. Spears fly point first, axes whirl and cut through
  up to two creatures, and a pick mines whatever boulder it hits.
- **Call it** by holding an empty hand out, gripping, for half a second. "Out" is measured against your own arm:
  once you've reached out, most of your reach is enough. Or, from anywhere, grip once quickly and let go, then grip
  and hold. It flies back and turns for the catch, faster while it's out of your sight. If it's stuck or too far, it
  reappears nearby, out of sight, and flies in the rest of the way. Fallen out of the world, it's put back on the
  ground above. A called bow flies straight to your hand.
- **Perfect catch:** catch a hammer by the handle on the beat of the catch sound and you feel a hard thump; charged,
  it gives back a tenth of a charge.
- **Flick** a gripping empty hand up to make it hover where it is, or sideways to send it off that way.
- **It's heavy,** heaviest at the head. Let go of it in the air and it leans head down as it falls, falls faster and
  lands with a thud.
- **Pin** a creature that's down by letting go of your hammer over it, head down: it sticks where its head lands, and
  the creature stays down until you lift it or it dies. Only creatures that can be stunned (Turabada, Babu, Gotera,
  Greater Gotera and Dragonfly), never players. A thrown hit stuns them for a moment, and so does a charged or heavy
  hit in the hand.
- **Rune edge:** an attuned sword hits creatures a little harder, with a spark.

### Lightning

- **Stormcaller** (hammers and spears) and **Storm Edge** (axes): hold the weapon straight up under open sky. After a
  second the storm answers and lightning charges it, more the longer you hold it up. A charge lasts 30 seconds once
  lowered. A charged hammer homes wider and further and hits harder; its hits explode, harder and wider the more
  charge it built. A charged axe chains lightning through nearby creatures instead.
- **Thunderclap:** slam a charged hammer down into the ground, or land a flight with a charge, and the whole charge
  goes out as a shockwave. Everything alive in the ring is hit, thrown outward and stunned.
- **Conduction:** the lightning carries through water and metal. Anything standing in water, out under open sky in a
  storm, or holding metal takes more from a chain, a blast or the stream, and a chain leaps further on from it.
- **Lightning forging:** strike something lying on an anvil with your own charged hammer. A hot part still being
  forged is finished in that one blow; a finished weapon is charged instead, crackling and hitting harder for 30
  seconds. Either spends 30% of the charge.
- **Charge sharing:** touch the heads of two charged hammers together and an arc evens out their charge.
- With [TownRain](https://github.com/calebv2/TownRain), a storm makes all of it stronger.

### Stormrider

- **Spin** a hammer with a tassel by circling the hand that holds it, steadily. The spin builds over a couple of
  seconds, with a thump when it's full. Let go mid-spin and it flies off hard along the circle.
- **Flight:** spin it up fully, stop, and thrust it up and forward within a second and a half. It carries you in an
  arc the way you thrust. Reach the hammer arm out to steer. Thrust again in the air to launch afresh, which spends a
  quarter of the charge. Let go and you drop from where you are (the game's own fall damage).
- **Helicopter glide:** falling, whirl the strapped hammer over your head and you come down slowly, drifting the way
  you look.

### Spears, axes, bows and picks

| Skill | What it does |
| --- | --- |
| Skewer | A thrown spear sticks in a small creature, stunned and held still, until you call it. |
| Brace | Plant the butt by your feet and hold the point forward and up. A creature running onto it takes heavy damage, a stun and a push. |
| Vault | Plant the low end ahead of you and push down: you arc forward and up, over a small gap or onto a chest-high ledge. |
| Harpoon | Call a spear stuck in a creature and it drags the creature to you, or you to it if it's too big. |
| Feller | A hard throw through a standing tree fells it the way the axe was going, and the axe flies on (up to three trees). |
| Splitter | A thrown hit on a felled log splits it. |
| Timber | A tree felled by your throw hurts the creatures it falls on. |
| Woodsman's Call | Calling the axe drags a felled log lying by it home too. |
| Boomerang | An axe thrown sidearm, spinning flat, curves round and comes home. |
| Seeker | A full draw's arrow goes to the creature you were looking at, over cover, out to 90 m. Without it, a full draw homes lightly. |
| Pinning Shot | An arrow holds a small creature down for 4 seconds. |
| Arrow Rain | Loose straight up: ten arrows fall on the spot you last looked at on the ground. |
| Phase Shot | An arrow passes through the first creature and carries on. |
| Vein Splitter | A thrown pick's blow carries on to every boulder within 4 m behind the one it hits. |
| Grapple | A pick thrown hard into rock or earth sticks. Call it and you leap up to it first. |
| Tremor | Slam a held pick's head onto the ground: creatures within 5 m are stunned and pushed out, and boulders near take a blow. |
| Lodestone | While you hold your pick, loose ore, coal and gems within 8 m drift to your feet. You can turn it off for yourself. |

### Hammer builds

Every part matters:

- **Weight** sets speed and knockback. It's the game's own weight, metals included. Light hammers fly faster and turn
  sharper; heavy ones (2.5 and up) knock creatures back, up to 3.5 m. The game's metal damage applies on top.
- **Heads:** Hammer Head Small ricochets to two more targets, the Hammer Head springs back to your hand after a hit,
  the Metal Hammer Head pierces through two, and the WarHammer spins through everything in its path.
- **Handles:** long ones carry more of the distance bonus but turn slower, short ones return faster, rough branches
  tumble, metal handles (the Cool handles) charge faster, and the Tonfa comes back on its own.
- **Head metals** that conduct (copper, silver, gold and others) charge faster.

### Tassels and wraps

Hold a Rope Clump to the end of your attuned hammer's, axe's, spear's or pick's handle, away from the head, and let go
of it (short and medium handles only). The game's snap line shows where it goes. A rope makes a tassel, which
Stormrider needs. Leather strips (or any leather or fabric) wind a wrap up the grip instead. Either takes the colour
of what it was tied from. Untying gives back what was tied.

### Legendaries

A smith with **Legendsmith** forges them at a legendary site's anvil, under open sky. Lay the base weapon, any parts it
adds and a forge core together on the anvil, and strike it. With TownRain the rite also needs a storm past half
strength. The forge cores are the combat trials' Smelter Gems: Gem 1 forges a legendary at rank I, and Gem 2 and Gem 3
take it to ranks II and III, in order. Each rank adds damage, throw speed and a faster call, burns another band of
runes into the weapon, and gives an ability. At rank III its runes glow all the time and it sparks in a storm. Only
its owner can lift a legendary; others find it too heavy.

| Legendary | Shrine | Laid on the anvil | Rank I | Rank II | Rank III |
| --- | --- | --- | --- | --- | --- |
| Mjolnir | Forging | An enchanted mythril Hammer Head on a Handle Medium Straight, tasselled | Stream: charged, point and hold the trigger to stream lightning at creatures | The stream forks to a second creature and drains slower | Storm call: in a storm, its hits call lightning onto the target and up to three others |
| Gungnir | Melee | An enchanted spear with a mythril head, and a Guard Pointy Ends | Its lock never breaks and it always comes back | It pierces through up to three creatures in line | Odin's mark: point it at a creature to mark it; a throw anywhere near finds it |
| Hofund | Melee | An enchanted gold great sword | The Bifrost (below) | Heimdall's sight: creatures and players within 40 m show through walls for you | Rally: point at a player in sight and everyone goes to them |
| Stormbreaker | Woodcutting | An enchanted mythril Axe Head GreatCurve on a Handle Medium Straight, a mythril Metal Hammer Head and a Craft Piece Side 2Way or 4Way | Short Bifrost: flick it to hover, then call it with the trigger held; the circles round you and it swap | Bigger circles, from twice as far | Thunder cleave: a charged throw leaves a lightning wall along its path |
| Ullr's Bow | Ranged | An enchanted Metal Bow with two mythril Bow Blades | Winter's arrows: a frost circle slows creatures | A wider circle, and small creatures freeze solid | Ullr's hunt: a creature hit leaves a trail only you see for 30 s |
| Brokkr's Pick | Mining | An enchanted mythril Pickaxe Head on any handle, with a Crystal Gem Blue | A charged strike on a boulder breaks every boulder within 6 m and draws the ore to you | 10 m, through rock | Ore it breaks comes out as ingots |

The rite remakes each one: Mjolnir's handle turns mythril, Stormbreaker gets the hammer head forged onto its side,
Gungnir a guard and a white gold shaft, Hofund a gold guard and a Bifrost shimmer on its blade, Ullr's Bow a frost
rime, and Brokkr's Pick a forge glow.

**Hofund's Bifrost:** hold Hofund straight up over your head. With
[Heimdall](https://github.com/ChatonIsHere/Heimdall) on the server, you and everyone near you go up to its bridge.
Without it, or off the bridge, a mini Bifrost opens instead: a circle on the ground round you, which closes after 60
seconds or when you let go of Hofund. To choose where to go, hold the trigger: every destination (the spawn, the
smithy, the climbing tower) shows as a light pillar with its name, through walls and hills, for you alone. Point at
one and it lights up; let go of the trigger and everyone goes there. Point straight up and let go to send them back.
On the bridge, Hofund needs a keeper: if nobody attuned holds it up there, Heimdall sends everyone back 15 seconds
later.

### Runes

Every magic weapon carries one rune for each thing it can do, cut into its metal: along a blade, on a hammer's cheeks,
down a spear head, along a bow. A guard carries the first rune on each side, and Stormbreaker's side hammer head its
last two. A rune glows while its owner can use what it stands for, and flares when it fires.

| Rune | Stands for |
| --- | --- |
| Othala | A legendary |
| Raidho, Tiwaz | The throw and call, and homing |
| Thurisaz, Hagalaz | Lightning (Stormcaller or Storm Edge) |
| Ehwaz | Stormrider on hammers, Vault on spears |
| Gebo | Mjolnir's charge sharing |
| Jera | Feller, Splitter and Timber |
| Laguz | Woodsman's Call, Harpoon, Grapple |
| Ingwaz | Skewer, Pinning Shot |
| Algiz | Brace |
| Eihwaz | Seeker, Arrow Rain, Phase Shot |
| Isa | Winter's arrows |
| Fehu | Vein Splitter and Lodestone, Brokkr's strike |
| Sowilo | A sword's rune edge |
| Ansuz | Odin's mark |
| Dagaz | The Bifrost |

## Dependencies

| Dependency | Where | | What for |
| --- | --- | --- | --- |
| [CustomSkillsAPI](https://github.com/CG-Nik/CustomSkillsAPI) | client and server | required | the skills |
| [Runeworks](https://github.com/ChatonIsHere/Runeworks) | client and server | required | every effect: the ritual, runes, lightning, the Bifrost, beacons |
| [TownRain](https://github.com/calebv2/TownRain) | server (and clients, to see the weather) | optional | storms: stronger lightning, Mjolnir's storm call, and the legendary rite needs one |
| [Heimdall](https://github.com/ChatonIsHere/Heimdall) | server | optional | Hofund's full Bifrost bridge, and Heimdall saying Ragnarok's news |
| [TabletUILib](https://github.com/SmoothieBrain/TabletUILib) | client | optional | the Runeforged app on your tablet: your own settings, and the admin pages |
| [Grippy](https://github.com/ChatonIsHere/Grippy) | client | optional | sliding your grip along a handle without it counting as a throw |

## Admins

With TabletUILib, everyone has a Runeforged app in the Dox Box bubble (the golden swirl) on their tablet, with their
own settings. Players with a role in `AdminRoles` (default `owner, admin`, read from TavernLib's `users.json`) also get
its admin pages: every attuned weapon on the server, with summon, go to, hover, drop and unbind. It also turns on Odin
mode, which lets an admin hold, throw and call anyone's weapon; a call goes to whichever one their arm points at.

**Ragnarok** is on the admin pages too, and only an admin starts it. A storm sets in, the legendaries glow with a
charge that doesn't fade, and five waves of Turabada, Babu and Gotera come down on lightning in a ring round where the
admin stood, 40 seconds apart. Everyone sees the news at the top of their Runeforged app, and with Heimdall on the
server Heimdall says it too. It ends when the last wave falls or an admin stops it; Clear up removes every creature it
brought (they're never saved, so a restart clears them as well).

The same actions are console commands under `runeforged`, or `rf` for short, which Heimdall can run by voice.
`rf status` shows every attuned weapon; `help runeforged` lists the rest, among them `attune` and `unattune` (without
the ritual), `enchant`, `summon`, `goto`, `give`, `tassel`, `overcharge`, `unique` (a finished legendary of a rank,
attuned), `learn` (every Runeforged skill without spending points), `site` (list, add or remove legendary sites) and
`ragnarok start|stop|clear|status`. Many more, such as `practise`, `throw`, `shoot`, `hofund` and `clear`, are for
testing.

## Settings

Under `[Runeforged]` in the server's `UserData/MelonPreferences.cfg`, read at startup. The main ones:

| Setting | Default | What it does |
| --- | --- | --- |
| `AttuneSeconds`, `UnattuneSeconds` | 10, 5 | How long a weapon is held up (or down) at a shrine to attune (or unattune) it. |
| `ShrineRadius` | 2.5 | How far (m) from a shrine's centre counts as at the shrine. |
| `LegendarySites` | -834,214,377 | Where the legendary rite's anvils stand (`x,y,z; x,y,z`). An anvil is spawned at a site the first time a player comes near, if none stands there. |
| `LegendarySiteRadius`, `LegendaryStorm` | 8, 0.5 | How far (m) from a site its anvil may be, and how strong a storm (0-1) the rite needs with TownRain. |
| `ThrowSpeed` | 4.5 | Release speed (m/s) that counts as a throw. |
| `HomingConeDegrees`, `HomingRangeMeters` | 8, 30 | How far to either side, and how far ahead, a thrown weapon looks for a target. |
| `DamageFullMeters`, `DamageMaxMultiplier` | 25, 2.25 | Flight distance for the full damage bonus, and that bonus. |
| `WeightSpeedExponent`, `WeightSpeedMin` | 0.4, 0.9 | How much weight slows a weapon, and the slowest a heavy one gets. |
| `GroundLiftMeters` | 4 | How close to the ground a free-flying weapon starts levelling out (0: off). |
| `KnockbackMeters` | 3.5 | How far the heaviest hammer knocks a person-sized creature back. |
| `StormcallerRaiseSeconds` | 1 | How long a weapon is held up before the storm answers. |
| `OverchargeBuildSeconds`, `OverchargeSeconds` | 4, 30 | How long held up builds a full charge, and how long a charge lasts once lowered. |
| `BlastRadius`, `BlastDamage` | 4, 1.25 | A full charge's blast. |
| `StreamDamagePerSecond` | 2 | Mjolnir's stream. |
| `BifrostRadius`, `BifrostLift`, `BifrostRange` | 4, 30, 60 | Stormbreaker's Bifrost circles, how high it carries players, and how far (m) from its owner it opens (twice as far from rank II). |
| `SpinThrowSpeed` | 22 | How fast a hammer let go at full spin leaves. |
| `PerfectCatchSeconds`, `PerfectCatchCharge` | 0.1, 0.1 | How close (s) to the catch sound a catch by the handle must be to be perfect, and how much charge (0-1) it gives back. |
| `LightForgeCharge`, `LightForgeSeconds`, `LightForgeDamage` | 0.3, 30, 1.5 | Lightning forging: the charge a strike spends, how long a charged weapon lasts (s), and how much harder it hits. |
| `CurveRadius` | 9 | How tight (m) a Boomerang throw curves (0: straight). |
| `TimberDamage` | 3 | A felled tree's hit on a creature it falls on. |
| `BraceDamage` | 2.5 | A creature running onto a braced spear (more the faster it ran). |
| `VaultSpeed`, `VaultHeight` | 3.2, 1.6 | How fast (m/s) forward and how high (m) a vault sends you. |
| `HarpoonSpeed`, `HarpoonMostSize` | 6, 3 | How fast (m/s) a skewered creature is dragged, and the biggest it drags (bigger: you leap to it). |
| `FlightSpeed`, `FlightGravity`, `FlightSeconds` | 20, 4.5, 10 | Stormrider's launch speed, how fast the arc bends down, and its longest flight. |
| `FlightBoostCharge` | 0.25 | How much charge a thrust in mid-flight spends (0 free, over 1 never). |
| `StormBoost`, `StormSnowShare` | 0.5, 0.5 | With TownRain: how much stronger lightning is at the height of a rain storm, and how much of that snow gives. |
| `StormStrikeDamage`, `StormStrikeMeters` | 0.6, 8 | Mjolnir's storm call: how hard its lightning hits, and how far from the target it finds others (0: off). |
| `PlayerTargets` | Fights | Which players (PvP on) a weapon homes on, locks onto, chains to or hits with a blast: `Always`, `Combat` (in the game's combat state) or `Fights` (in a fight with its owner). Creatures are always fair game. |
| `CombatSeconds` | 30 | With `Fights`: a player is a target if the owner hit them, or they hit the owner, within this long. |
| `HeavyDrop`, `DropGravity`, `ThudSpeed` | true, 1.6, 2.5 | Hammers let go of are head-heavy, fall this much faster than the game's gravity, and thud when they land this fast (m/s). |
| `StunSeconds` | 2 | The shortest stun from a thrown hit, or a charged or heavy hit in the hand (0: no stun). |
| `ThunderclapSpeed`, `ThunderclapRadius` | 3, 6 | How fast (m/s) a charged head must come down onto the ground, and the ring's reach (m) at full charge. |
| `ThunderclapDamage`, `ThunderclapKnockbackMeters`, `ThunderclapStunSeconds` | 0.5, 2.5, 5 | At its centre and full charge: damage, how far it throws things, and how long it stuns. |
| `RecallFromOtherHolder` | Pull | When someone else holds a called weapon: `Pull` drags them along, `Rip` takes it. |
| `RecallReach`, `RecallReachShare` | 0.4, 0.8 | How far (m) a hand must be out from the head to call: this share of the player's own reach, but never more than `RecallReach`. |
| `SkyRouteMeters` | 80 | Called from further than this with a hill in the way (and open sky over both), it climbs over and arcs down. |
| `UnseenReturnSpeed`, `UnseenDegrees` | 2.5, 60 | Called back out of sight, it comes this many times faster until it's in view. |
| `RecallDoubleGrip` | true | Allow calling from anywhere with a quick grip and let go, then grip and hold. Each player can also turn it off. |
| `Lodestone` | true | Lodestone's pull. Each player can also turn it off. |
| `AdminRoles` | owner, admin | Roles that get the admin pages and Odin mode. |
| `Debug` | false | Log every throw, lock, hit and call. |

Each player has their own settings, under `[RuneforgedClient]` in their game's preferences and in the tablet app:

| Setting | Default | What it does |
| --- | --- | --- |
| `DoubleGripCall` | true | Call from anywhere with a quick grip and let go, then grip and hold (if the server allows it). |
| `CallRumble` | true | Feel your weapon coming: two pulses, then a rumble that grows until the catch. |
| `SpinRumble` | true | Feel the pulses as a strapped hammer spins up. |
| `HeimdallSight` | true | Holding a rank II Hofund, see creatures and players near you through walls. |
| `Lodestone` | true | With Lodestone, loose ore and gems drift to you while you hold your pick (if the server allows it). |
| `SoundVolume` | 0.8 | Runeforged's own sounds, 0 (off) to 1. |
| `SoundDevice` | (empty) | Play them on this device (part of its name); empty: the Windows default. |

## Network

Runeforged uses entity message 104 on each player's entity. The server decides every rite, attunement, throw, hit and
call; clients only draw what it sends (runes, flights, beacons) and report their trigger, their spin and thrust, and
which hands hold things the server can't see. A flyer's own game moves their body along the arc the server launched;
the server checks the skill, strap, hold and spin first. Clients need the mod to see the skills and flights, so
servers should require it.

## Building

Set `GameDir` in `Local.props` (or pass `-p:GameDir=...`) to a game install with MelonLoader, or to a checkout of
[att-stubs](https://github.com/ChatonIsHere/att-stubs)' `full` branch. Put `Runeworks.Client.dll`,
`Runeworks.Server.dll` and `TabletUILib.dll` in `lib/`, then run `dotnet build -c Release`. Put
`bin/Release/Runeforged.Server.dll` in the server's `Mods` folder and `Runeforged.Client.dll` in each client's. Each
push to main is released as `YY.M.N` (year, month, release number that month); local builds are `0.0.0-dev`.

## Credits

[CustomSkillsAPI](https://github.com/CG-Nik/CustomSkillsAPI) by CG-Nik (MIT) is included in `lib/`.

The bind, catch and charge sounds are recreations of Marvel's. If one of them is yours and you'd like it credited or
removed, [open an issue](https://github.com/ChatonIsHere/Runeforged/issues).

Icon: <a href="https://www.flaticon.com/free-icons/thor-hammer" title="thor hammer icons">Thor hammer icons created by Magnific - Flaticon</a>
