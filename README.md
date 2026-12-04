<p align="center"><img src="assets/badge-256.png" width="128" alt=""></p>

# Mjolnir

A MelonLoader mod for A Township Tale. Bind a hammer to yourself through the Forging skills, throw it, and call it
back to your hand. It homes in on creatures, hits harder the further it flies, and with the Thor skill carries
lightning. Install it on the server and every client.

## Playing

### Skills

Three skills in the Forging tree, after Heartcall:

| Skill | Cost | What it gives |
| --- | --- | --- |
| Worthy | 2 | Binding a hammer, throwing it, calling it back, flicks, and empowering it with Heartcall. |
| Thor | 1 | Calling lightning down onto your hammer and everything that comes with the charge. |
| Stormrider | 1 | Thor flight (beside Thor, which it needs). |

Practising at any of the three orbs counts as soon as it starts: there's nothing to pass.

### Binding

Hold a valid hammer, charge Heartcall (hammer to your heart), then raise it above your head within 3 seconds. A
bolt comes down and the hammer is yours. It needs open sky. One hammer per player; binding a new one frees the old.
Nobody else can bind or move your hammer while it's yours. A binding survives logging out, restarts and death.

A valid hammer is any hammer head on a handle with a hammer slot: Rod Medium, Rod Slim, Rod Long, Handle Tonfa,
Handle Medium Straight, Handle Long Straight, Handle Medium Cool, Handle Large Cool, Handle Large Branch or the
Hebios Handle Naginata.

### Throwing and calling

- **Throw it** hard and it flies without gravity, locking onto a creature in a narrow cone ahead. Each creature is
  hit once a throw, and the damage grows with the distance flown (from 5 m to the full bonus at 25 m). Thrown low or
  downward by mistake, it levels out half a metre above the ground instead of diving in (not while it chases a
  creature). Hammers that tumble spin in a true plane picked by how you threw: overarm head over handle, sidearm flat.
- **Call it** by holding an empty hand out, gripping, for half a second. "Out" is measured against your own arm:
  once you've reached out, most of your reach is enough, so shorter arms don't have to stretch as far. Or, from
  anywhere, grip once quickly and let go, then grip and hold. It flies back and turns upright for the
  catch, faster while it's out of your sight. If it's stuck or too far, it reappears nearby, out of sight, and flies in the rest of the way.
  Fallen out of the world (through ground that hadn't loaded), it's put back on the ground above.
- **Perfect catch:** catch it by the handle on the beat of the catch sound and you feel a hard thump; with Thor, it
  gives back a tenth of a charge.
- **Flick** a gripping empty hand up to make it hover where it is (high enough for its handle, however long), or
  sideways to send it off that way.
- **It's heavy,** heaviest at the head. Let go of it in the air and it leans head down as it falls, falls faster and
  lands with a thud, then lies wherever it ends up.
- **Pin** a creature that's down by letting go of your hammer over it, head down, or setting it on it head first:
  the hammer sticks where its head lands, on that part of the body, and the creature stays down until you lift the
  hammer or it dies. Only a hammer let go of from your hand pins: a thrown or called one falling on a creature doesn't. Only creatures that can be stunned
  (Turabada, Babu, Gotera, Greater Gotera and Dragonfly), never players. A thrown hit stuns them for a moment, and so
  does a hit in the hand with a charged hammer (Power Strike or Thor's charge) or one heavy enough to knock things
  back; a Thunderclap stuns everything in its ring for longer.
- **Heartcall** charged on your own hammer empowers it for 10 seconds: a wider cone, more range, a higher damage cap.
- **Thor:** after Heartcall, raise the hammer overhead and lightning strikes it, building a charge the longer you
  hold it up (open sky only). A charged hammer explodes where it hits, harder and wider the more charge it built.
- **Thunderclap:** slam a charged hammer down into the ground, or land a Thor flight with a charge, and the whole
  charge goes out as a shockwave along the ground. Everything alive in the ring is hit, thrown outward and stunned;
  more charge makes it bigger and harder.
- **Conduction:** Thor's lightning carries through water and metal. Anything standing in water, out under open sky in
  a storm, or holding metal takes more from a chain, a blast or the stream, and a chain leaps further on from it.
- **Lightning forging:** strike something lying on an anvil with your own Thor-charged hammer. A hot part still being
  forged is finished in that one blow; a finished weapon is charged instead, crackling and hitting harder for 30
  seconds. Either spends 30% of the charge.
- **Charge sharing:** touch the heads of two charged hammers together and an arc jumps between them, evening out the
  charge, so a friend can top you up mid-fight.
- **Spin** a hammer with a tassel by circling the hand that holds it, steadily. The spin builds over a couple of
  seconds (you feel it in the hand, with a thump when it's full). Let go mid-spin and it flies off hard along the
  circle.
- **Thor flight** (Stormrider): spin it up fully, stop, and thrust it up and forward within a second and a half. It
  carries you in an arc the way you thrust. Walls make you skid along them, creatures in the way get hit, and you land
  where the arc meets the ground. Let go and you drop from where you are (the game's own fall damage).
  Reach the hammer arm out to steer: the arc bends toward where it points. Thrust again in the air to launch afresh
  the way you thrust, which spends a quarter of Thor's charge.
- **Helicopter glide** (Stormrider): falling, whirl the strapped hammer over your head and you come down slowly,
  drifting the way you look; the faster the spin, the slower the fall. It works on the way down from a flight too.

### Hammer builds

Every part matters:

- **Weight** sets speed and knockback. It's the game's own weight: each part's weight times its material's, as
  arrows use. Light hammers fly faster and turn sharper; heavy ones (2.5 and up) knock creatures back, up to 3.5 m.
  The game's metal damage applies on top, so mythril is light and strong, Evinon Steel heavy and strong.
- **Heads:** Hammer Head Small ricochets to two more targets, the Hammer Head springs back to your hand after a hit,
  the Metal Hammer Head pierces through two, and the WarHammer spins through everything in its path.
- **Handles:** long ones carry more of the distance bonus but turn slower, short ones return faster, rough branches
  tumble, metal handles (the Cool handles) charge Thor's lightning faster, and the Tonfa comes back on its own.
- **Head metals** that conduct (copper, silver, gold and others) charge Thor's lightning faster.

### Legendary hammers

- **The true Mjolnir:** a mythril Hammer Head on a Handle Medium Straight with a tassel. Binding it turns the handle
  mythril too. Tie the tassel by holding a Rope Clump to the end of your bound hammer's handle, away from the head,
  and letting go of the rope (short and medium handles only). Holding both, the game's snap line shows where it goes and
  turns green when letting go will tie it. The wrap takes the colour of the rope it was tied from, so a rope dyed
  with CG-Nik's DyeingAPI (optional) colours it; tie another rope on the same way to wrap it again.
  Charged with Thor, hold it, point and pull the trigger to stream lightning at the nearest creature you aim at, for
  as long as the charge lasts.
- **Stormbreaker:** a mythril Metal Hammer Head on a Rod Long, with a mythril Axe Head GreatCurve standing out to the
  side. The game won't let the blade on there, so it's forged: under open sky, lay the blade on an anvil with a Craft
  Piece Side 2Way or 4Way beside it and strike them with your charged hammer.
  Thrown, it whirls, cleaves through up to four creatures and comes back by itself. Thrown hard through a standing
  tree, it fells it the way it was going and flies on (up to three trees a throw). Thrown sidearm, spinning flat, it
  curves round like a boomerang and flies home. Its charged hits chain lightning through up to five more creatures. Flick it up to hover, then hold the trigger while calling it, and the Bifrost
  opens instead: a circle round you and a circle round the hammer swap their players, creatures and loose items.
  It needs a charge, open sky over both, and the hammer in sight.
- **Gungnir:** a spear head (Standard, Pyramid or Spiky) on a Rod Long. The game has no way to fit a spear head, so
  it's forged too: lay a spear head and a bare Rod Long together on an anvil and strike them with your charged hammer.
  Bind it like any hammer. Thrown, its lock on a target never breaks off, and it always comes back to you, after a hit
  or with nothing hit at all.
- **Hofund:** Heimdall's sword, a gold Great Sword Blade, Thick Great Sword Blade or Large Longsword Blade on any guard
  and handle. It isn't bound or thrown. Hold it straight up over your head for a moment and, with
  [Heimdall](https://github.com/ChatonIsHere/Heimdall) on the server, the Bifrost opens: you and everyone and everything
  near you go up to its bridge. Only the worthy (with the Mjolnir skill) can open it.

  Up on the bridge, point Hofund around: a beam runs along the blade, and when it points at a destination (the spawn,
  the smithy, the climbing tower) a sphere lights up over it, which only you see. Pull the trigger and everyone on the
  bridge goes there, spread round a landing spot. Point it straight up (the beam turns gold) and pull to send everyone
  back where they came from. While you're on the bridge holding Hofund, it has a keeper; if nobody worthy holds it up
  there (you drop it, or log off), Heimdall warns everyone and sends them back 15 seconds later.

## Dependencies

| Dependency | Where | | What for |
| --- | --- | --- | --- |
| [CustomSkillsAPI](https://github.com/CG-Nik/CustomSkillsAPI) | client and server | required | the Worthy and Thor skills |
| [Runeworks](https://github.com/ChatonIsHere/Runeworks) | client and server | required | lightning, the Bifrost and the scorched knot |
| [TownRain](https://github.com/calebv2/TownRain) | server (and clients, to see the weather) | optional | storms make Thor's lightning stronger: faster charging, bigger blasts, longer chains and a harder stream, and the true Mjolnir's hits bring lightning down on others nearby |
| [TabletUILib](https://github.com/SmoothieBrain/TabletUILib) | client | optional | the Mjolnir app on your tablet: your own settings, and the admin pages |
| [Grippy](https://github.com/ChatonIsHere/Grippy) | client | optional | sliding your grip along the handle without it counting as a throw |
| [Heimdall](https://github.com/ChatonIsHere/Heimdall) | server | optional | Hofund's Bifrost, and Heimdall saying Ragnarok's news |

## Admins

With TabletUILib, everyone has a Mjolnir app in the Dox Box bubble (the golden swirl) on their tablet, with their
own settings. Players with a role in `AdminRoles` (default `owner, admin`, read from TavernLib's `users.json`) also get
its admin pages: every bound hammer on the server, with summon, go to, hover, drop and unbind. It also turns on Odin
mode, which lets an admin hold, throw and call any hammer; a call goes to whichever hammer their arm points at.

**Ragnarok** is on the admin pages too, and only an admin starts it. A storm sets in (Thor's lightning at its
strongest, charging faster), the true Mjolnir, Stormbreaker and Gungnir glow with a charge that doesn't fade, and five waves of
Turabada, Babu and Gotera come down on lightning in a ring round where the admin stood, 40 seconds apart. Everyone
sees the news at the top of their Mjolnir app, and with [Heimdall](https://github.com/ChatonIsHere/Heimdall) on the
server Heimdall says it too. It ends when the last wave falls or an admin stops it; Clear up removes every creature it
brought (they're never saved, so a restart clears them as well).

The same actions are console commands, which [Heimdall](https://github.com/ChatonIsHere/Heimdall) can run by voice.
`mjolnir status` shows every bound hammer; `help mjolnir` lists the rest, among them `bind`, `unbind`, `summon`,
`goto`, `give`, `tassel`, `overcharge`, `unique` (a finished true Mjolnir, Stormbreaker or Gungnir, bound, or Hofund) and `learn` (the
Mjolnir skills without spending points). `ragnarok start|stop|clear|status` runs Ragnarok. `spin`, `fly`, `shape`, `fall`, `standing`, `stun`, `clap`,
`colliders`, `tree`, `touch`, `grow`, `heat`, `anvilstrike`, `hofund` and `hofundto` (send everyone on the Bifrost as
the trigger would) are for testing.

## Settings

Under `[Mjolnir]` in the server's `UserData/MelonPreferences.cfg`, read at startup. The main ones:

| Setting | Default | What it does |
| --- | --- | --- |
| `ThrowSpeed` | 4.5 | Release speed (m/s) that counts as a throw. |
| `HomingConeDegrees`, `HomingRangeMeters` | 8, 30 | How far to either side, and how far ahead, a thrown hammer looks for a target. |
| `DamageFullMeters`, `DamageMaxMultiplier` | 25, 2.25 | Flight distance for the full damage bonus, and that bonus. |
| `WeightSpeedExponent`, `WeightSpeedMin` | 0.4, 0.9 | How much weight slows a hammer, and the slowest a heavy one gets. |
| `GroundLiftMeters` | 4 | How close to the ground a free-flying hammer starts levelling out (0: off). |
| `KnockbackMeters` | 3.5 | How far the heaviest hammer knocks a person-sized creature back. |
| `BlastRadius`, `BlastDamage` | 4, 1.25 | A full Thor charge's blast. |
| `StreamDamagePerSecond` | 2 | The true Mjolnir's stream. |
| `BifrostRadius`, `BifrostLift` | 4, 30 | Stormbreaker's Bifrost circles, and how high it carries players. |
| `BifrostRange` | 60 | How far (m) from its owner Stormbreaker can open the Bifrost (twice as far from rank II). |
| `SpinThrowSpeed` | 22 | How fast a hammer let go at full spin leaves. |
| `PerfectCatchSeconds`, `PerfectCatchCharge` | 0.1, 0.1 | How close (s) to the catch sound's own catch a catch by the handle must be to be perfect, and how much Thor charge (0-1) it gives back. |
| `LightForgeCharge`, `LightForgeSeconds`, `LightForgeDamage` | 0.3, 30, 1.5 | Lightning forging: how much of Thor's charge a strike on the anvil spends, how long a charged weapon lasts (s), and how much harder it hits. |
| `CurveRadius` | 9 | How tight (m) an axe thrown sidearm with Boomerang curves before it heads home (0: straight). |
| `TimberDamage` | 3 | Timber: a felled tree's hit on a creature it falls on (a multiple of the game's damage, more the faster it falls). |
| `BraceDamage` | 2.5 | Brace: a creature running onto a braced spear (more the faster it ran). |
| `VaultSpeed`, `VaultHeight` | 3.2, 1.6 | Vault: how fast (m/s) forward and how high (m) a full push-off sends the player. |
| `HarpoonSpeed`, `HarpoonMostSize` | 6, 3 | Harpoon: how fast (m/s) a speared creature is dragged in, and the biggest it drags (bigger: the player leaps to it). |
| `FlightBoostCharge` | 0.25 | How much of Thor's charge a thrust in mid-flight spends to launch again (0 free, over 1 off). |
| `StormBoost`, `StormSnowShare` | 0.5, 0.5 | With TownRain: how much stronger Thor's lightning is at the height of a rain storm, and how much of that snow gives. |
| `StormStrikeDamage`, `StormStrikeMeters` | 0.6, 8 | With TownRain: in a storm, each hit by the true Mjolnir, thrown or in the hand, brings lightning down on what it hit and on up to three others within this many metres, this hard (a multiple of the head's damage). 0 turns it off. |
| `PlayerTargets` | Fights | Which players (PvP on) a hammer homes on, locks onto, chains to or hits with a blast, sweep or Thunderclap: `Always` (any player), `Combat` (players in the game's combat state, from hurting or being hurt by anything) or `Fights` (only players in a fight with its owner). Creatures are always fair game. |
| `CombatSeconds` | 30 | With `Fights`: a player is a target if the owner hit them, or they hit the owner, within this many seconds. |
| `HeavyDrop`, `DropGravity`, `ThudSpeed` | true, 1.6, 2.5 | Bound hammers let go of are head-heavy, lean head down and fall this much faster than the game's gravity, and thud when they land at this speed (m/s) or more. |
| `StunSeconds` | 2 | The shortest stun from a thrown hit, or a hit in the hand with a charged or heavy hammer (0: no stun). |
| `ThunderclapSpeed`, `ThunderclapRadius` | 3, 6 | How fast (m/s) a charged head must come down onto the ground, and the ring's reach (m) at full charge. |
| `ThunderclapDamage`, `ThunderclapKnockbackMeters`, `ThunderclapStunSeconds` | 0.5, 2.5, 5 | At its centre and full charge: damage (a multiple of the head's), how far it throws things, and how long it stuns. |
| `FlightSpeed`, `FlightGravity`, `FlightSeconds` | 20, 4.5, 10 | Thor flight's launch speed (heavier slower), how fast the arc bends down, and its longest. |
| `RecallFromOtherHolder` | Pull | When someone else holds a called hammer: Pull drags them along, Rip takes it. |
| `RecallReach`, `RecallReachShare` | 0.4, 0.8 | How far (m) a hand must be out from the head to call: this share of the player's own reach, but never more than RecallReach. |
| `SkyRouteMeters` | 80 | Called from further than this with a hill in the straight line (and open sky over both), it climbs over and arcs down. |
| `UnseenReturnSpeed`, `UnseenDegrees` | 2.5, 60 | Called back and out of sight (more than this many degrees from where you look, or hidden), it comes this many times faster until it's in view or within 12 m. |
| `RecallDoubleGrip` | true | Allow calling from anywhere with a quick grip and let go, then grip and hold. Each player can also turn it off for themselves. |
| `Lodestone` | true | Lodestone: loose ore and gems drift to a player holding their attuned pick. Each player can also turn it off for themselves. |
| `AdminRoles` | owner, admin | Roles that get the admin app and Odin mode. |

Each player has their own settings, under `[MjolnirClient]` in their game's preferences and in the tablet app:

| Setting | Default | What it does |
|---|---|---|
| `DoubleGripCall` | true | Call your hammer from anywhere with a quick grip and let go, then grip and hold (if the server's `RecallDoubleGrip` allows it). |
| `CallRumble` | true | Feel your hammer coming: two pulses, then a rumble that grows until the catch. |
| `SpinRumble` | true | Feel the pulses as a strapped hammer spins up. |
| `HeimdallSight` | true | Holding a rank II Hofund, see creatures and players near you through walls. |
| `Lodestone` | true | With Lodestone, loose ore and gems drift to you while you hold your attuned pick (if the server's `Lodestone` allows it). |
| `SoundVolume` | 0.8 | Mjolnir's own sounds, 0 (off) to 1. |

## Network

Mjolnir uses entity message 104 on each player's entity. The server decides every throw, hit and call; clients only
draw what it sends and report their trigger, their spin and thrust, and which hands hold things the server can't
see. A flyer's own game moves their body along the arc the server launched (as the game has players move
themselves); the server checks the skill, strap, hold and spin first and knows who is flying. Clients need the mod
to see flights and the skills, so servers should require it.

## Building

Set `GameDir` in `Local.props` (or pass `-p:GameDir=...`) to a game install with MelonLoader, or to a checkout of
[att-stubs](https://github.com/ChatonIsHere/att-stubs)' `full` branch. Put `Runeworks.Client.dll`,
`Runeworks.Server.dll` and `TabletUILib.dll` in `lib/`, then run `dotnet build -c Release`. Put
`bin/Release/Mjolnir.Server.dll` in the server's `Mods` folder and `Mjolnir.Client.dll` in each client's. Each push
to main is released as `YY.M.N` (year, month, release number that month); local builds are `0.0.0-dev`.

## Credits

[CustomSkillsAPI](https://github.com/CG-Nik/CustomSkillsAPI) by CG-Nik (MIT) is included in `lib/`.

The bind, catch and charge sounds are recreations of Marvel's. If one of them is yours and you'd like it credited or
removed, [open an issue](https://github.com/ChatonIsHere/Mjolnir/issues).

Icon: <a href="https://www.flaticon.com/free-icons/thor-hammer" title="thor hammer icons">Thor hammer icons created by Magnific - Flaticon</a>
