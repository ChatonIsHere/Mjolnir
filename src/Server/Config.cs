using MelonLoader;

namespace Runeforged;

// Which players (PvP on) a hammer will home on, lock onto or chain to.
internal enum PlayerTargets
{
    // Any player, as any creature.
    Always,
    // Players in the game's own combat state (hurt or hurting anything lately).
    Combat,
    // Only players in a fight with the hammer's owner: a hit either way within CombatSeconds (Foes.cs).
    Fights,
}

internal enum RecallFromHolder
{
    // Drag whoever is holding the hammer along with it.
    Pull,
    // Pull the hammer out of their hand.
    Rip,
}

// [Mjolnir] in UserData/MelonPreferences.cfg on the server. Changes apply on the next start.
internal static class Config
{
    private static MelonPreferences_Category _cat;
    private static MelonPreferences_Entry<float> _throwSpeed, _maxThrowSpeed, _freeFlight, _homingRange, _homingCone, _homingVertical,
        _lockGiveUp, _steer, _minSpeed, _returnSpeed, _catchRadius, _recallHold, _recallGrip, _recallReach, _recallDrop, _recallShare,
        _teleportAfter, _recallHard, _skyRoute, _unseenSpeed, _unseenDegrees, _recallJump, _leash, _odinCone, _attuneSeconds, _chargeStrike, _catchLead, _flickMeters, _flickSeconds, _hoverSeconds, _hoverHeight, _hoverSpin, _dashSpeed, _dashCone, _dashConeSeconds, _teleportRadius, _recallRamp, _l2Cone, _l2Vertical, _l2Range, _l2Damage, _unattuneSeconds, _overchargeStart, _overchargeBuild, _overchargeLasts, _blastRadius, _blastDamage, _blastEdge, _shrineRadius, _raiseSeconds, _damageStart, _damageFull, _damageMax, _effFloor, _shrineHeight, _bindAbove,
        _weightRef, _weightExp, _weightMin, _weightMax, _knockFrom, _knockFull, _knockMeters, _knockSeconds, _blastKnock, _streamCone, _streamRange, _streamDamage, _bifrostRadius, _bifrostRange, _bifrostLift,
        _groundLift, _spinThrow, _flightSpeed, _flightMomentum, _flightSeconds, _flightBoost, _perfectSeconds, _perfectCharge, _curveRadius, _lightForgeCharge, _lightForgeSeconds, _lightForgeDamage, _flightGravity, _cruise, _throwAccel, _dashAccel, _stormBoost, _stormSnow, _stormStrike, _stormStrikeMeters, _combat,
        _dropGravity, _thudSpeed, _stun, _clapSpeed, _clapRadius, _clapDamage, _clapKnock, _clapStun;
    private static MelonPreferences_Entry<string> _fromHolder, _adminRoles, _playerTargets, _legendSites;
    private static MelonPreferences_Entry<float> _legendRadius, _legendStorm;
    private static MelonPreferences_Entry<float> _timberDamage, _braceDamage, _vaultSpeed, _vaultHeight, _harpoonSpeed, _harpoonSize;
    private static MelonPreferences_Entry<bool> _debug, _recallDouble, _heavyDrop, _lodestone;

    public static float ThrowSpeed => _throwSpeed.Value;
    public static float MaxThrowSpeed => _maxThrowSpeed.Value;
    public static float RecallHoldSeconds => _recallHold.Value;
    public static float RecallGrip => _recallGrip.Value;
    public static float RecallReach => _recallReach.Value;
    public static float RecallReachShare => UnityEngine.Mathf.Clamp(_recallShare.Value, 0.3f, 1f);
    public static bool RecallDoubleGrip => _recallDouble.Value;
    public static bool Lodestone => _lodestone.Value;
    public static float RecallMaxDrop => _recallDrop.Value;
    public static float CatchRadius => _catchRadius.Value;
    public static float LockGiveUpSeconds => _lockGiveUp.Value;
    public static float TeleportAfterSeconds => _teleportAfter.Value;
    public static float RecallHardSeconds => _recallHard.Value;
    public static float SkyRouteMeters => _skyRoute.Value;
    public static float UnseenSpeed => _unseenSpeed.Value;
    public static float UnseenDegrees => _unseenDegrees.Value;
    public static float RecallJumpMeters => _recallJump.Value;
    public static float LeashSeconds => _leash.Value;
    public static float AttuneSeconds => _attuneSeconds.Value;
    public static float ChargeStrikeSeconds => _chargeStrike.Value;
    public static float CatchLeadSeconds => _catchLead.Value;
    public static float OdinConeDegrees => _odinCone.Value;
    public static string[] AdminRoles => (_adminRoles.Value ?? "").Split(new[] { ',', ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
    public static float FlickMeters => _flickMeters.Value;
    public static float FlickSeconds => _flickSeconds.Value;
    public static float HoverSeconds => _hoverSeconds.Value;
    public static float HoverHeight => _hoverHeight.Value;
    public static float HoverSpin => _hoverSpin.Value;
    public static float DashSpeed => _dashSpeed.Value;
    public static float DashConeDegrees => _dashCone.Value;
    public static float DashConeSeconds => _dashConeSeconds.Value;
    public static float RecallRampSeconds => _recallRamp.Value;
    public static float UnattuneSeconds => _unattuneSeconds.Value;
    public static float OverchargeStart => _overchargeStart.Value;
    public static float OverchargeBuildSeconds => _overchargeBuild.Value;
    public static float OverchargeSeconds => _overchargeLasts.Value;
    public static float ShrineRadius => _shrineRadius.Value;
    public static float RaiseSeconds => _raiseSeconds.Value;
    public static float BlastRadius => _blastRadius.Value;
    public static float BlastDamage => _blastDamage.Value;
    public static float BlastEdge => _blastEdge.Value;
    public static float TeleportRadius => _teleportRadius.Value;
    public static float ShrineHeight => _shrineHeight.Value;
    public static float BindAboveHead => _bindAbove.Value;
    public static float WeightReference => _weightRef.Value;
    public static float WeightSpeedExponent => _weightExp.Value;
    public static float WeightSpeedMin => _weightMin.Value;
    public static float WeightSpeedMax => _weightMax.Value;
    public static float KnockbackFromWeight => _knockFrom.Value;
    public static float KnockbackFullWeight => _knockFull.Value;
    public static float KnockbackMeters => _knockMeters.Value;
    public static float KnockbackSeconds => _knockSeconds.Value;
    public static float BlastKnockbackMeters => _blastKnock.Value;
    public static float StreamConeDegrees => _streamCone.Value;
    public static float StreamRangeMeters => _streamRange.Value;
    public static float StreamDamagePerSecond => _streamDamage.Value;
    public static float BifrostRadius => _bifrostRadius.Value;
    public static float BifrostRange => System.Math.Max(5f, _bifrostRange.Value);
    public static float BifrostLift => System.Math.Max(0f, _bifrostLift.Value);
    public static float GroundLiftMeters => _groundLift.Value;
    public static float ThrowCruiseSpeed => _cruise.Value;
    public static float StormBoost => System.Math.Max(0f, _stormBoost.Value);
    public static float StormStrikeDamage => System.Math.Max(0f, _stormStrike.Value);
    public static float StormStrikeMeters => System.Math.Max(1f, _stormStrikeMeters.Value);
    public static float CombatSeconds => System.Math.Max(1f, _combat.Value);
    public static bool HeavyDrop => _heavyDrop.Value;
    public static float DropGravity => UnityEngine.Mathf.Clamp(_dropGravity.Value, 1f, 4f);
    public static float ThudSpeed => System.Math.Max(0.5f, _thudSpeed.Value);
    public static float TimberDamage => System.Math.Max(0f, _timberDamage.Value);
    public static float BraceDamage => System.Math.Max(0f, _braceDamage.Value);
    public static float VaultSpeed => UnityEngine.Mathf.Clamp(_vaultSpeed.Value, 0f, 10f);
    public static float VaultHeight => UnityEngine.Mathf.Clamp(_vaultHeight.Value, 0f, 4f);
    public static float HarpoonSpeed => UnityEngine.Mathf.Clamp(_harpoonSpeed.Value, 0.5f, 20f);
    public static float HarpoonMostSize => System.Math.Max(0.5f, _harpoonSize.Value);
    public static float StunSeconds => System.Math.Max(0f, _stun.Value);
    public static float ClapSpeed => System.Math.Max(1f, _clapSpeed.Value);
    public static float ClapRadius => System.Math.Max(1f, _clapRadius.Value);
    public static float ClapDamage => System.Math.Max(0f, _clapDamage.Value);
    public static float ClapKnockbackMeters => System.Math.Max(0f, _clapKnock.Value);
    public static float ClapStunSeconds => System.Math.Max(0f, _clapStun.Value);
    public static float StormSnowShare => UnityEngine.Mathf.Clamp01(_stormSnow.Value);
    public static float ThrowAcceleration => _throwAccel.Value;
    public static float DashAcceleration => _dashAccel.Value;
    public static float SpinThrowSpeed => _spinThrow.Value;
    public static float FlightSpeed => _flightSpeed.Value;
    public static float FlightMinMomentum => _flightMomentum.Value;
    public static float FlightSeconds => _flightSeconds.Value;
    public static float FlightBoostCharge => _flightBoost.Value;
    public static float PerfectCatchSeconds => _perfectSeconds.Value;
    public static float PerfectCatchCharge => _perfectCharge.Value;
    public static float CurveRadius => _curveRadius.Value;
    public static float LightForgeCharge => _lightForgeCharge.Value;
    public static float LightForgeSeconds => _lightForgeSeconds.Value;
    public static float LightForgeDamage => _lightForgeDamage.Value;
    public static float FlightGravity => _flightGravity.Value;
    public static PlayerTargets PlayerTargets =>
        System.Enum.TryParse(_playerTargets.Value?.Trim(), true, out PlayerTargets t) ? t : PlayerTargets.Fights;

    public static string LegendarySites => _legendSites.Value;
    public static float LegendarySiteRadius => _legendRadius.Value;
    public static float LegendaryStorm => _legendStorm.Value;

    public static void SetLegendarySites(string sites)
    {
        _legendSites.Value = sites;
        _cat.SaveToFile(false);
    }

    public static void SetPlayerTargets(PlayerTargets t)
    {
        _playerTargets.Value = t.ToString();
        _cat.SaveToFile(false);
    }

    public static RecallFromHolder FromHolder =>
        _fromHolder.Value?.Trim().ToLowerInvariant() == "rip" ? RecallFromHolder.Rip : RecallFromHolder.Pull;
    public static bool Debug { get => _debug.Value; set => _debug.Value = value; }

    public static void Init()
    {
        _cat = MelonPreferences.CreateCategory("Runeforged");
        _throwSpeed = Entry("ThrowSpeed", 4.5f, "Release speed (m/s) that counts as a throw. Slower is a normal drop or toss.");
        _maxThrowSpeed = Entry("MaxThrowSpeed", 25f, "The client reports release speed, so it's capped at this (m/s).");
        _freeFlight = Entry("FreeFlightSeconds", 10f, "How long (s) a throw flies without gravity when it finds no target.");
        _homingRange = Entry("HomingRangeMeters", 30f, "How far ahead a flying hammer looks for a target.");
        _homingCone = Entry("HomingConeDegrees", 8f, "How far to either side (degrees) of its flight a target can be and still be locked onto.");
        _homingVertical = Entry("HomingVerticalDegrees", 20f, "How far above or below (degrees) its flight a target can be, so a throw with an arc still finds it.");
        _lockGiveUp = Entry("LockGiveUpSeconds", 4f, "A hammer that hasn't hit its target by then gives up on it.");
        _steer = Entry("SteerAcceleration", 40f, "How hard (m/s²) the hammer can turn toward its target.");
        _minSpeed = Entry("MinFlightSpeed", 10f, "Slowest the hammer flies toward a target (m/s).");
        _returnSpeed = Entry("ReturnSpeed", 20f, "Top speed (m/s) when called back.");
        _catchRadius = Entry("CatchRadius", 0.35f, "How close (m) to the hand the hammer is caught.");
        _recallHold = Entry("RecallHoldSeconds", 0.5f, "How long the grip must be held, arm out and hand empty, to call the hammer.");
        _recallGrip = Entry("RecallGrip", 0.7f, "How far (0-1) the grip must be squeezed.");
        _recallReach = Entry("RecallReach", 0.4f, "How far (m) the hand must be from the head sideways or forward.");
        _recallShare = Entry("RecallReachShare", 0.8f, "How much of their own reach (the furthest out they've held a hand) a player's arm must be out to call; RecallReach is the most it asks.");
        _recallDouble = _cat.CreateEntry("RecallDoubleGrip", true, null, "Call from anywhere with a quick grip and let go, then grip and hold, on an empty hand.");
        _lodestone = _cat.CreateEntry("Lodestone", true, null, "Lodestone: loose ore and gems drift to a player holding their attuned pick (each player can also turn it off for themselves).");
        _recallDrop = Entry("RecallMaxDrop", 0.6f, "How far (m) below the head the hand can be and still count as held out.");
        _teleportAfter = Entry("TeleportAfterSeconds", 5f, "A called hammer that hasn't moved a metre in this long jumps to near the caller.");
        _recallHard = Entry("RecallHardSeconds", 15f, "A called hammer still on its way after this long jumps to near the caller, however it's doing.");
        _flickMeters = Entry("FlickMeters", 0.25f, "How far (m) the gripping hand must move, quickly, to flick the hammer.");
        _flickSeconds = Entry("FlickSeconds", 0.15f, "How quickly (s) that move must be made.");
        _hoverSeconds = Entry("HoverSeconds", 15f, "A flick up: how long the hammer hovers.");
        _hoverHeight = Entry("HoverHeight", 1.2f, "A flick up: how high (m) above the ground it hovers.");
        _hoverSpin = Entry("HoverSpin", 0.6f, "A flick up: how fast (rad/s) it turns while hovering.");
        _dashSpeed = Entry("DashSpeed", 20f, "A flick sideways: how fast (m/s) the hammer goes off.");
        _dashCone = Entry("DashConeDegrees", 30f, "A flick sideways: its lock-on cone (degrees either side) for a moment.");
        _dashConeSeconds = Entry("DashConeSeconds", 1f, "A flick sideways: how long the wide cone lasts.");
        _skyRoute = Entry("SkyRouteMeters", 80f, "Called from further than this, with open sky over it and the caller and a hill in the straight line between, it climbs over and arcs down.");
        _unseenSpeed = Entry("UnseenReturnSpeed", 2.5f, "Called back and out of the caller's sight (behind them or hidden), it flies this many times faster and harder, until it comes into view or the last stretch (1 for never).");
        _unseenDegrees = Entry("UnseenDegrees", 60f, "Further than this (degrees) from where the caller looks, a called hammer is out of their sight.");
        _recallJump = Entry("RecallJumpMeters", 250f, "Called from further than this, it jumps to near the caller at once: it couldn't fly there in time.");
        _odinCone = Entry("OdinConeDegrees", 15f, "Odin mode: a call goes to the bound hammer the arm (head to hand) points at, within this many degrees.");
        _adminRoles = _cat.CreateEntry("AdminRoles", "owner, admin", description: "Roles in TavernLib's users.json that get Runeforged's admin tablet app and Odin mode.");
        _attuneSeconds = Entry("AttuneSeconds", 10f, "Attuning: how long (s) the weapon is held up at its shrine before the strike attunes it.");
        _chargeStrike = Entry("ChargeStrikeSeconds", 0.6f, "Stormcaller: how far into the charge sound the first bolt comes.");
        _catchLead = Entry("CatchLeadSeconds", 1.7f, "A call: how far into the catch sound the catch is; it starts that long before the hammer's due.");
        _leash = Entry("LeashSeconds", 120f, "How long (s) after it lands the chunk a hammer is in stays loaded, so it can still fly back when called.");
        _recallRamp = Entry("RecallRampSeconds", 1.6f, "A called hammer builds up to full speed over this long (0: at once).");
        _unattuneSeconds = Entry("UnattuneSeconds", 5f, "Unattuning: how long (s) the weapon is held down at your side at a shrine.");
        _shrineRadius = Entry("ShrineRadius", 2.5f, "Attuning: how far (m, across the ground) from a shrine's centre counts as at the shrine.");
        _raiseSeconds = Entry("StormcallerRaiseSeconds", 1f, "Stormcaller and Storm Edge: how long (s) the weapon is held straight up before the storm answers.");
        _overchargeStart = Entry("OverchargeStart", 0.2f, "Thor: the charge (0-1) the first lightning strike gives the hammer.");
        _overchargeBuild = Entry("OverchargeBuildSeconds", 4f, "Thor: how long (s) held up it takes to build from nothing to a full charge.");
        _overchargeLasts = Entry("OverchargeSeconds", 30f, "Thor: how long (s) a charge lasts once the hammer is lowered, if it isn't thrown.");
        _blastRadius = Entry("BlastRadius", 4f, "How far (m) an overcharged hammer's blast reaches.");
        _blastDamage = Entry("BlastDamage", 1.25f, "Blast damage at the centre, as a multiple of the head's own combat damage.");
        _blastEdge = Entry("BlastEdge", 0.3f, "Share of the blast damage left at the edge of the radius (0-1).");
        _l2Cone = Entry("EmpoweredConeDegrees", 14f, "Empowered: how far to either side (degrees) a target can be.");
        _l2Vertical = Entry("EmpoweredVerticalDegrees", 25f, "Empowered: how far above or below (degrees) a target can be.");
        _l2Range = Entry("EmpoweredRangeMeters", 40f, "Empowered: how far ahead the hammer looks for a target.");
        _l2Damage = Entry("EmpoweredDamageMaxMultiplier", 2.6f, "Empowered: damage multiplier at full distance.");
        _teleportRadius = Entry("TeleportRadius", 30f, "When a called hammer jumps: the furthest (m) from the caller it reappears, in their sight but off to the side.");
        _damageStart = Entry("DamageStartMeters", 5f, "Flight distance (m) before the damage bonus starts.");
        _damageFull = Entry("DamageFullMeters", 25f, "Flight distance (m) at which the damage bonus is full.");
        _damageMax = Entry("DamageMaxMultiplier", 2.25f, "Damage multiplier at full distance.");
        _effFloor = Entry("EffectivenessFloor", 0.6f, "Lowest effectiveness a thrown hit counts as (0-1).");
        _shrineHeight = Entry("ShrineHeight", 4f, "Attuning: how far (m) above or below a shrine's centre still counts as at the shrine.");
        _bindAbove = Entry("RaiseAboveHead", 0.15f, "Attuning and charging: how far (m) above the head the hand holding the weapon must go.");
        _weightRef = Entry("WeightReference", 1.75f, "A hammer this heavy (the game's weight, metals included) flies at the speeds above: a standard iron Hammer Head on a Rod Medium.");
        _weightExp = Entry("WeightSpeedExponent", 0.4f, "How much weight slows a hammer: speed x (WeightReference / weight) to this power. Turning goes 1.4 times as hard.");
        _weightMin = Entry("WeightSpeedMin", 0.9f, "The slowest a heavy hammer gets, as a share of the speeds above.");
        _weightMax = Entry("WeightSpeedMax", 1.35f, "The fastest a light hammer gets, as a share of the speeds above.");
        _knockFrom = Entry("KnockbackFromWeight", 2.5f, "Hammers lighter than this don't knock anything back.");
        _knockFull = Entry("KnockbackFullWeight", 7f, "Hammers this heavy knock back the full KnockbackMeters.");
        _knockMeters = Entry("KnockbackMeters", 3.5f, "How far (m) the heaviest hammer knocks a person-sized creature back (bigger ones move less).");
        _knockSeconds = Entry("KnockbackSeconds", 0.3f, "How long (s) a knockback slide takes.");
        _blastKnock = Entry("BlastKnockbackMeters", 3f, "How far (m) a full Thor blast throws things outward at its centre (less with less charge and further out).");
        _streamCone = Entry("StreamConeDegrees", 15f, "True Mjolnir: how far (degrees) from where the hand points the lightning finds a creature.");
        _streamRange = Entry("StreamRangeMeters", 30f, "True Mjolnir: how far (m) the lightning reaches.");
        _streamDamage = Entry("StreamDamagePerSecond", 2f, "True Mjolnir: damage each second of the stream, as a multiple of the head's own combat damage.");
        _bifrostRadius = Entry("BifrostRadius", 4f, "Stormbreaker: the radius (m) of the two circles the Bifrost swaps, round its owner and round itself.");
        _bifrostRange = Entry("BifrostRange", 60f, "Stormbreaker: how far (m) from its owner it can open the Bifrost (twice as far from rank II).");
        _bifrostLift = Entry("BifrostLift", 30f, "Stormbreaker: the Bifrost carries the players it swaps this many metres up, and lowers them from as high at the other end (0: no lift).");
        _groundLift = Entry("GroundLiftMeters", 4f, "A thrown hammer that isn't chasing anything levels out half a metre above the ground instead of diving into it, once it's within this (m); 0: off.");
        _stormStrike = Entry("StormStrikeDamage", 0.6f, "With TownRain: in a storm, each hit by the true Mjolnir (thrown or in the hand) brings lightning down on up to three others nearby (one at a storm's edges), each this hard, as a multiple of the head's own combat damage, before the storm's boost; 0: off.");
        _stormStrikeMeters = Entry("StormStrikeMeters", 8f, "How far (m) from what Mjolnir hit the storm's lightning finds others (more at a storm's height).");
        _combat = Entry("CombatSeconds", 30f, "With PlayerTargets Fights: a hammer homes on a player only if its owner hit them, or they hit its owner, within this many seconds.");
        _stormBoost = Entry("StormBoost", 0.5f, "With TownRain on the server: how much stronger Thor's lightning is at the height of a rain storm (0.5: half again; charging, blasts, chains and the stream); 0: off.");
        _stormSnow = Entry("StormSnowShare", 0.5f, "How much of that a snow storm gives (0-1).");
        _cruise = Entry("ThrowCruiseSpeed", 18f, "A thrown hammer picks up speed to this (m/s, for a hammer of WeightReference; heavier slower), unless thrown faster.");
        _throwAccel = Entry("ThrowAcceleration", 15f, "How fast (m/s per s) a thrown hammer picks up speed to its cruise.");
        _dashAccel = Entry("DashAcceleration", 20f, "A flick: how fast (m/s per s) the hammer builds up to DashSpeed (it starts from the speed it had).");
        _spinThrow = Entry("SpinThrowSpeed", 22f, "Let go of a strapped hammer mid-spin: it leaves at up to this speed (m/s) at full spin, along the circle.");
        _flightSpeed = Entry("FlightSpeed", 20f, "Thor flight: launch speed (m/s) at full spin, for a hammer of WeightReference (heavier slower).");
        _flightMomentum = Entry("FlightMinMomentum", 0.6f, "Thor flight: how much spin (0-1) it takes before a thrust launches you.");
        _flightSeconds = Entry("FlightSeconds", 10f, "Thor flight: the longest a flight lasts (s) before you're let down where you are.");
        _perfectSeconds = Entry("PerfectCatchSeconds", 0.1f, "A catch by the handle this close (s) to the catch sound's own catch is a perfect catch: a thump in the hand, and Thor's charge back.");
        _lightForgeCharge = Entry("LightForgeCharge", 0.3f, "How much of Thor's charge (0-1) a lightning-forging strike on the anvil spends (finishing a hot part, or charging a weapon).");
        _lightForgeSeconds = Entry("LightForgeSeconds", 30f, "How long (s) a weapon charged on the anvil crackles and hits harder.");
        _lightForgeDamage = Entry("LightForgeDamage", 1.5f, "How much harder a weapon charged on the anvil hits.");
        _curveRadius = Entry("CurveRadius", 9f, "Boomerang: how tight (m) a sidearm-thrown axe curves round before it heads home (0: it flies straight).");
        _perfectCharge = Entry("PerfectCatchCharge", 0.1f, "How much Thor charge (0-1) a perfect catch gives back, for players with Thor (0 for none).");
        _flightBoost = Entry("FlightBoostCharge", 0.25f, "Thor flight: how much of Thor's charge (0-1) a thrust in the air spends to launch again the way it thrust (0 for free, more than 1 for never).");
        _flightGravity = Entry("FlightGravity", 4.5f, "Thor flight: how fast (m/s per s) the arc bends back down (the game's own gravity is 9.8).");
        _heavyDrop = _cat.CreateEntry("HeavyDrop", true, null,
            "Bound hammers let go of are heavy at the head: they lean head down as they fall, fall faster and land with a thud, then lie where they land. Coming down on a stunned creature, one rests on it and keeps it down until lifted.");
        _dropGravity = Entry("DropGravity", 1.6f, "How much faster than the game's gravity a dropped bound hammer falls (1: the same).");
        _thudSpeed = Entry("ThudSpeed", 2.5f, "Landing at this speed (m/s) or more, a dropped bound hammer thuds.");
        _stun = Entry("StunSeconds", 2f, "A thrown hit, or a hit in the hand from a charged hammer (Power Strike or overcharged) or one heavy enough to knock things back (KnockbackFromWeight), stuns the creature for at least this long (the kinds that can be stunned); 0: no stun.");
        _clapSpeed = Entry("ThunderclapSpeed", 3f, "Thunderclap: how fast (m/s) a charged hammer's head must be coming down when it meets the ground.");
        _clapRadius = Entry("ThunderclapRadius", 6f, "Thunderclap: the ring's reach (m) at full charge (half at none, more in a storm).");
        _clapDamage = Entry("ThunderclapDamage", 0.5f, "Thunderclap: damage at the centre at full charge, as a multiple of the head's own combat damage (less further out).");
        _clapKnock = Entry("ThunderclapKnockbackMeters", 2.5f, "Thunderclap: how far (m) it throws things outward at its centre at full charge.");
        _clapStun = Entry("ThunderclapStunSeconds", 5f, "Thunderclap: how long (s) it stuns creatures in the ring at full charge.");
        _playerTargets = _cat.CreateEntry("PlayerTargets", "Fights", null,
            "Which players (PvP on) a hammer homes on, locks onto or chains to: Always (any player), Combat (players in the game's combat state) or Fights (only players in a fight with its owner: a hit either way within CombatSeconds).");
        _fromHolder = _cat.CreateEntry("RecallFromOtherHolder", "Pull", null,
            "When someone else holds a called hammer: Pull drags them along, Rip takes it out of their hand.");
        _legendSites = _cat.CreateEntry("LegendarySites", "-834,214,377", null,
            "The legendary rite: where its anvils stand (x,y,z; x,y,z). `runeforged site add <player>` adds where a player stands.");
        _legendRadius = Entry("LegendarySiteRadius", 8f, "The legendary rite: how far (m) from a site its anvil may be.");
        _legendStorm = Entry("LegendaryStorm", 0.5f, "The legendary rite: with TownRain, how strong (0-1) the storm must be (snow counts StormSnowShare of rain); without it, none is needed.");
        _timberDamage = Entry("TimberDamage", 3f, "Timber: the damage a tree felled by a throw does to a creature it comes down on, falling at 8 m/s (less slower, up to half again faster).");
        _braceDamage = Entry("BraceDamage", 2.5f, "Brace: the damage a creature takes running onto a braced spear at 4 m/s (less slower, up to half again faster), before a legendary's rank.");
        _vaultSpeed = Entry("VaultSpeed", 3.2f, "Vault: how fast (m/s) a vault carries you forward, for a firm push (a hard one up to a fifth more).");
        _vaultHeight = Entry("VaultHeight", 1.6f, "Vault: how high (m) a vault lifts you, for a firm push: enough for a ledge at chest height.");
        _harpoonSpeed = Entry("HarpoonSpeed", 6f, "Harpoon: how fast (m/s) a skewered creature is dragged in.");
        _harpoonSize = Entry("HarpoonMostSize", 3f, "Harpoon: creatures bigger than this (m, their biggest extent) are too heavy to drag; you leap to them instead.");
        _debug = _cat.CreateEntry("Debug", false, null, "Log every throw, lock, hit and recall.");
        Apply();
    }

    private static MelonPreferences_Entry<float> Entry(string name, float value, string description) =>
        _cat.CreateEntry(name, value, null, description);

    // Copies the flight settings into every recipe. A recipe with its own numbers can skip this later.
    private static void Apply()
    {
        foreach (var recipe in Recipes.All)
        {
            var f = recipe.Flight;
            // Speed for weight is per hammer (its metals count), when it's bound: FlightProfile.Weighed.
            float turn = 1f;
            // The handle: a long one carries more of the distance bonus but turns slower, a short one is snappier.
            var handle = recipe.Handle;
            float reach = handle.Length switch { HandleLength.Long => 1.1f, HandleLength.Short => 0.9f, _ => 1f };
            float nimble = handle.Length switch { HandleLength.Long => 0.9f, HandleLength.Short => 1.15f, _ => 1f };
            turn *= nimble;
            f.SpeedScale = 1f;
            f.FreeFlightSeconds = _freeFlight.Value;
            // Hebios wood reaches further; a rough branch tumbles, a little less true.
            float range = handle.Kind == HandleKind.Hebios ? 5f : 0f;
            float cone = handle.Kind == HandleKind.Rough ? -2f : 0f;
            f.HomingRangeMeters = _homingRange.Value + range;
            f.HomingConeDegrees = System.Math.Max(1f, _homingCone.Value + cone);
            f.HomingVerticalDegrees = _homingVertical.Value;
            f.SteerAcceleration = _steer.Value * turn;
            f.MinFlightSpeed = _minSpeed.Value;
            f.ReturnSpeed = _returnSpeed.Value * (handle.Length == HandleLength.Short ? 1.15f : 1f);
            f.DamageStartMeters = _damageStart.Value;
            f.DamageFullMeters = _damageFull.Value;
            f.DamageMaxMultiplier = 1f + (_damageMax.Value - 1f) * recipe.Head.BonusShare * reach;
            f.EffectivenessFloor = _effFloor.Value;
            f.EmpoweredConeDegrees = System.Math.Max(1f, _l2Cone.Value + cone);
            f.EmpoweredVerticalDegrees = _l2Vertical.Value;
            f.EmpoweredRangeMeters = _l2Range.Value + range;
            f.EmpoweredDamageMaxMultiplier = 1f + (_l2Damage.Value - 1f) * recipe.Head.BonusShare * reach;
        }
    }
}
