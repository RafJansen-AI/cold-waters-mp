# Surface vessels (design draft)

Status: plan only, nothing built (27 Nov). Goal of the next release: a player can command a surface ship instead of a
submarine, against subs and against other ships, in 1v1 and in team battles ([TEAMS.md](TEAMS.md)).

**Decided by Raf (27 Nov):** balance waits for a later release (proper matches with match mode and battle rating,
[MATCH-MODE.md](MATCH-MODE.md), [BATTLE-RATING.md](BATTLE-RATING.md)). For this release **any ship can be picked and
any matchup is possible** (sub vs ship, ship vs ship, mixed teams), for fun and testing. No `Allow ships` setting, no
exclusions. The helicopter dipping sonar goes in this release (step 5, section 7). Plan agreed by Raf, 27 Nov.

Sources: Cold Waters 1.15g + DotMod v0.4c, read with Mono.Cecil (`Assembly-CSharp.dll`) and from the DotMod data files
(`StreamingAssets/dotmod`). "Read in code" = seen in the IL; "data" = from the text files; nothing below was tried in
a game yet, with or without the mod. Ranges are computed with the game's formulas, not measured.

## What the game allows

### Player ships exist, as "submarines that can't dive"
- DotMod ships **46 player ship classes** (files `vessels/02_Surface/**/..._pl.txt`): US (Knox, Perry, Gearing,
  Spruance, Arleigh Burke I/II/IIA, Belknap, Ticonderoga, Iowa, Nimitz), Soviet (Poti, Grisha III, Riga, Krivak I,
  Kotlin, Kashin, Kanin, Udaloy, Sovremenny, Sverdlov, Kresta I/II, Kara, Kirov, Moskva, Kiev), UK (Type 21, Type 42,
  County), Australia (Adelaide), China (Huangfeng, Chengdu, Jianghu, Jiangwei, Luda, Luhu, Sovremenny). The testing
  grounds mission (single001) lists all of them as selectable, and several normal single missions offer some.
- Each `_pl` file is typed `ShipType=SUBMARINE` with `TestDepth=40` ft, `Diesel=TRUE`, `SubmergedAt=0.2`. The game
  sets `Vessel.isPlayerSurfaceShip` when the player vessel's test depth is below 42 ft
  (`LevelLoadManager.SpawnPlayerVessel`, read in code). So a player ship is the normal player sub code with a
  surface-ship flag on top: same helm, same torpedo tubes, same sonar screens, a ship HUD (`hud/default_usn`, ...).
- Every `_pl` has an AI twin (`..._ai.txt`, or the plain name for China) typed `ESCORT`, `CAPITALSHIP` and so on,
  checked for all 46. The twins differ: `_pl` Spruance has SelfNoise 160 (twin 175), Mk46 tubes + ASROC and Harpoon as
  VLS "torpedoes", a towed array and a Nixie towed decoy.
- **The mod filters player ships out today** (`Patch_PopulateLevelLoadData_AllSubs.IsRealSub` drops `_pl` names).

### What the flag changes (read in code, `isPlayerSurfaceShip`)
- Hull: `DamageInit` gives a `_pl` ship the submarine half (it is typed SUBMARINE), then x1.35, then x0.8 above
  20,000 t (more cuts above 50,000 t). Spruance: 160 points, Perry 98, Ticonderoga 184, Udaloy 154, Krivak 78,
  Kirov 315.
- **Torpedo hits on a player ship do x2.2 damage**, depth charges x1.48 (`Compartment.OnTriggerEnter`). So against
  torpedoes a Spruance (160 / 2.2 = 73) is about as tough as a Kilo (70), a Perry (45) like an Oberon.
- Towed array: no "too close to the bottom" check (`GetArrayBonus`). AI anti-ship missiles fly low against a player
  ship (`Enemy_Missile.LaunchMissile`); AI picks missiles instead of torpedoes against one (`VesselAI.GetAttackType`).
- Ballast and Battlestations have player-ship branches (`VesselMovement.SubBallast`, `MissionManager.Battlestations`;
  seen, not followed in detail).

### How a ship senses
- **Passive sonar**: the same sum as for subs ([MATCH-MODE.md](MATCH-MODE.md#how-passive-detection-works-in-the-game)).
  Ship hull sonars are weaker than sub sonars: SQS-26 37, SQS-56 38, SQS-53 39, Udaloy MGK-355 40, Bull Nose 32,
  Type 2016 36, most Chinese 21-26 (subs: 40 for 1984 boats, 46 Virginia). Only 15 of 46 have a towed array
  (SQR-18 44, SQR-19 48, Horse Tail 44, Mare Tail 40).
- **The ship's own noise does not hurt its own listening** (only its speed does), but **it makes the ship very easy
  to hear**: SelfNoise 157-200 against 105-152 for subs, so with the 3.2 compression a ship is 13-27 dB louder than a
  Los Angeles at the same speed, before speed.
- **Active sonar** (`SensorManager.GetActiveSonarNoise`, read in code): signal = SonarOutput - 2 x (spreading loss +
  attenuation) + target reflection x (0.6 bow-on to 1.0 broadside) - own noise + active sensitivity + layer/CZ.
  Ship sets are loud (SonarOutput 220-235; sub reflection 20-30). Threshold assumed to be the same 10 as passive.
- **Radar** (`CheckPlayerRADAR`): finds any vessel within radar range x signature factor, but a submarine only when it
  is at or very near the surface (mast or periscope up, or surfaced; exact depth not converted to feet).
- **Helicopter**: player ships with `AircraftTypes` (28 of 46) carry 1-2 helicopters (Moskva and Kiev 18), driven by
  DotMod's `DotModPlayerAircraft`: launch, fly waypoints, drop torpedoes, land, rearm. **The player's helicopter has
  no sensors in the code** (no dipping sonar, no sonobuoys, no radar: only the AI `Helicopter` class has those). It is
  a torpedo carrier aimed at what the ship already knows. Its torpedo is created in `DotModPlayerAircraft.DropWeapon`
  directly (`Instantiate` + `InitialiseTorpedo`), **not** through `WeaponSource.FireTube`, which the mod hooks today.

### Ship weapons against a submarine (data)
| Weapon | Who | How | Range | Payload / warhead |
|---|---|---|---|---|
| Mk46 mod 5 (tubes, 324 mm) | most NATO | lightweight torpedo, 40/45 kn, 1,500 ft | 12,000 yd | 70 |
| Mk50 | Perry '99 | 45/55 kn, 3,600 ft | 14,175 yd | 100 |
| Stingray | Type 21, Type 42 | 45 kn | 8,750 yd | 70 |
| SET-65M, 53-65K, UMGT-1 | Soviet ships | 533 mm tubes | 17,500-20,800 yd | 275-305 |
| ASROC RUR-5 (launcher/VLS) | Knox, Gearing, Spruance, Belknap, Tico '84 | rocket drops a Mk46 | 2,950-10,560 yd | Mk46 |
| VL-ASROC RUM-139 | Burke, Tico '99 | rocket drops a Mk46 | 2,950-21,945 yd | Mk46 |
| SS-N-14 (URK-5) | Krivak I, Kresta II, Kara, Udaloy | rocket drops a UMGT-1 | 7,655-98,425 yd (data) | UMGT-1 |
| RPK-6 | Sovremenny, Kirov, Kiev | rocket drops a UMGT-1 | 6,000-55,000 yd | UMGT-1 |
| RBU mortars (`Player_RBU`) | 24 Soviet/Chinese ships | salvo of depth bombs ahead of the ship | short | blast |
| Helicopter torpedo | 28 ships | Mk46 / Stingray / APR etc. dropped at a waypoint | helicopter radius | |

Plus naval guns (`Player_Guns`), SAMs (`Player_AntiAirMissile`, `Player_AutoMissile`), CIWS and chaff
(`Player_AntiMissileGuns`), noisemakers and towed Nixie decoys.

### How a submarine attacks a ship (data)
- **Torpedoes**: any torpedo the sub carries; the Soviet 53-65K and 65-76 (passive, 45-50 kn, 557 warhead, up to
  89,000 yd) are the anti-ship ones. With the x2.2 damage rule ships go down fast.
- **Anti-ship missiles** (`Torpedo` objects with `isMissile`, `HomeSettings=SHIP`): Harpoon UGM-84 (US '84+, UK '84+,
  Collins; 8,000-120,000 yd, 405 warhead), TASM (US '84+), Granit P-700 (Oscar), P-6 (Echo II, Juliet), P-70/P-120
  (Charlie, Papa), C-801 (Song, Han). Kilo, Victor III, Akula, Sierra carry none. A missile's target list leaves out
  vessels flagged `notMissileTarget`; ships defend with CIWS, SAMs and chaff.

### Who hears whom (computed, sea state 3, no layer or CZ, listener's array deployed)
Sub listening to a ship (sub at 5 kn), nm, for ship SelfNoise 160 (Spruance, Burke) / 185 (Tico, Belknap):

| Sub \ ship speed | 5 kn | 10 kn | 15 kn | 20 kn |
|---|---|---|---|---|
| Los Angeles '84, Akula | 8.6 / 12.0 | 10.7 / 14.3 | 13.0 / 16.7 | 15.3 / 19.3 |
| Victor III | 7.1 / 10.2 | 9.0 / 12.4 | 11.1 / 14.8 | 13.4 / 17.2 |
| Kilo (no array) | 5.0 / 7.7 | 6.7 / 9.8 | 8.6 / 12.0 | 10.7 / 14.3 |
| Virginia | 11.1 / 14.8 | 13.4 / 17.2 | 15.8 / 19.8 | 18.3 / 22.4 |

Ship listening passively to a sub at 5 kn, nm:

| Ship (hull + array) \ own speed | 5 kn: LA/Akula, Virginia, Kilo | 10 kn: LA/Akula | 15 kn: LA/Akula |
|---|---|---|---|
| Ticonderoga, Burke (39 + 48) | 3.8, 3.1, 3.3 | 1.8 | 0.7 |
| Spruance, Perry LH (38 + 44), Udaloy (40 + 44) | 2.9, 2.2, 2.4 | 1.4-1.6 | 0.6-0.8 |
| Krivak, Kara (32 + 40) | 2.1, 1.6, 1.7 | 0.9 | 0.3 |
| Knox, Type 42 (no array) | 1.5-1.6, 1.1-1.2, 1.2-1.3 | 0.9-1.0 | 0.5-0.6 |

Active: an SQS-53 pinging at 5 kn finds a Los Angeles broadside at about 6 nm, bow-on at about 4 nm; a 235-output set
(SQS-56, MGK-355) reaches further (rough, assumes threshold 10 and that the angle term is aspect). Pinging tells the
sub exactly where the ship is, from further than that (counter-detection range not computed yet).

**What this means:** passively, a ship is nearly blind and very loud. A sub hears it at 8-20 nm and can shoot from
outside ASROC range (Mk48: 43,000 yd = 21 nm; ASROC 5.2 nm). A ship wins only by pinging, by going slow, and with
help (teammates, or a sub on its own team). In 1v1, a careful sub should beat a single ship nearly every time; that
is realistic, but it is not a fair duel.

## What changes in the mod

### 1. Ship choice
- The vessel list in multiplayer includes all 46 `_pl` classes (from single001's `PlayerVessels`) next to the subs,
  in every mission, as the subs are today. No setting, no exclusions, any pairing (Raf, 27 Nov). Nimitz and Iowa have
  no real sonar (`nav_sonar` 12) and Huangfeng has 6 hull points: allowed anyway, just weak.

### 2. The opponent's ship in your game (the puppet)
- Spawn the **AI twin class** (`_ai` / plain name), not the `_pl` class: it is typed as a ship, so your torpedoes,
  missiles, radar, map icon and ID book treat it as a ship. Name mapping `_pl` -> twin is by file name (all 46 exist).
- Noise from the player's `_pl` SelfNoise (the twin is 10-15 dB louder): the existing `GetVesselNoiseLevel` patch
  gets the opponent's class from the session, not from the puppet's data.
- AI fully off, as now, **plus** the ship-only AI parts the twin brings: `Enemy_Missile`, `Enemy_AntiMissileGuns`,
  `Enemy_AntiAirMissile`, `Enemy_RBU`, guns, and **no AI helicopters spawned for it** (`CombatAI.enemyHelicopters`
  is filled from the mission's ships; an AI Seahawk hunting you would be a bug). To check in game: which of these
  run on their own when `VesselAI` is off.
- Moves by position, heading and speed (no depth). Hull state, decals, fire and smoke as now (ships do burn:
  `SetFire` only returns early for subs; fire sync to be tested).

### 3. Placement
- Ships at the surface, never moved by the spawn-depth check; deep water still required under the start point (subs
  around them need it). Range bands per pairing: sub vs ship starts further apart than sub vs sub (the ship is
  heard at 8+ nm); host setting, default to be found in playtests.

### 4. Weapons, by "the firer runs it, the target decides" (as for torpedoes today)
| Weapon | Today | Work |
|---|---|---|
| Tube torpedoes from a ship | via `FireTube`, probably works | test (324 mm tubes, Mk46) |
| ASROC, VL-ASROC, SS-N-14, RPK-6 from a ship | payload rockets work for subs (RPK-6) | test the VLS/launcher path |
| Helicopter torpedo | not seen (no `FireTube`) | hook `DotModPlayerAircraft.DropWeapon` or the torpedo's `InitialiseTorpedo`, send as a normal launch from the drop point; optional splash transient |
| RBU mortars, depth bombs | not synced | new message: salvo (launcher, aim point per round, sink rate, fuse depth); the target's game spawns the rounds and decides damage; the firer sees the explosions |
| Anti-ship missiles (sub -> ship, ship -> ship) | not synced | firer runs the missile; the target's game runs a copy that its CIWS, SAMs and chaff can engage; the target decides shot down, decoyed or hit and reports it; chaff replicated like noisemakers |
| Naval guns | not synced | ship vs ship and surfaced subs only; later step |
| Nixie towed decoy | side colour follows today | test that the firer's torpedo can be seduced by it (it must be replicated like a noisemaker) |

### 5. Sensors that cross games
- Active sonar pings are already sent (subs). Ship pings use the same path; check that a sub hears a ship's ping.
- Radar: each player's radar runs in their own game against puppets, so it works as is. Open: does the sub's
  ESM/mast warning (`strongestRadarSignal`) react to the ship's radar? If it needs the emitter's state, send "radar
  on/off" with the vessel state.
- The helicopter is not shown in the opponent's game at first (without a dipping sonar nothing gives it away, and
  subs can't shoot at it). Later: a visible helicopter model, which ship vs ship needs (SAMs can shoot helicopters).

### 7. Helicopter dipping sonar (looked into 27 Nov; in this release, Raf)
What the AI helicopter does (`Helicopter.CheckDippingSonar`, read in code): it hovers, then calls the game's general
sonar function `SensorManager.CheckSingleSonar(listener, contact, passiveSonarID, activeSonarID, mode, sensordata,
isSonobuoy, sonobuoy)` with itself as the listener and its own sonar (SH-60B: AQS-13F; Hormone, Helix, Lynx, Z-9 have
sets in the data too). The same function serves AI ships and the player's torpedo tracking. It works out what kind
of listener it has with `GetComponent` (`Vessel`, `Helicopter` or `Aircraft`).

What a player dipping sonar needs:
1. **A "dip" order.** The player's helicopter (`DotModPlayerAircraft`) already flies waypoints and hovers. Simplest:
   it dips by itself when it stops at its last waypoint, and lifts when given a new one. A key or button is nicer;
   DotMod's aircraft panel would need a new button (the mod already adds UI elsewhere).
2. **The detection.** Every sonar sweep (8 s game time, as the player's own sonar) while dipping, for each vessel in
   the enemy list, call `CheckSingleSonar` from the helicopter's position. The player's helicopter has none of the
   three components, so the call needs a stand-in: either a disabled `Helicopter` component on it, so the game takes
   its helicopter path (about 60% it works without side effects; the helicopter path reads fields I haven't traced),
   or the mod's own copy of the formula, which is already known (passive and active sums above). Either way it can
   be tested in single player, without a second game.
3. **Feeding the contact to the player's map.** Call the game's `ContactDetected(i, "SONAR")` and
   `CalculatePlayerTMA(i, ...)`, as `SonarCheck` does. The game draws a contact's estimate from the contact's true
   position plus an error, so a detection away from the ship shows in the right place. The delicate part: the ship's
   own `SonarCheck` calls `CheckIfContactLost` every sweep for contacts its own sonar doesn't hear, which would drop
   the helicopter's contact at once. A patch must keep a contact the helicopter heard in the last sweep or two. The
   mod already patches contact loss (tracks, decoys), so it fits next to that code.
4. **Multiplayer.** An active dip pings: the sub must hear it from the helicopter's position, so the ping message gets
   a position (today pings come from the vessel). A passive dip is silent and needs nothing.

**Estimate:** easier than feared. The game has a general sonar function and a contact display that works for
off-ship detections; the work is the dip order, the contact-loss patch and the ping position. Roughly 1-2 sessions of
work plus testing, about the size of the rule-2 track work. Risks: the stand-in listener (point 2) and how DotMod's
helicopter state machine reacts if the mod holds it in a hover. Sonobuoys (dropped by the helicopter) would reuse the
same pieces later.

### 6. Team battles and match mode
- A ship is just another player vessel: the lobby shows class and type, the hub, placement lists, results and
  scoring work the same. `Duel.cs`/`Weapons.cs` places that assume "the remote player is a sub" (depth, ballast,
  noise) get a vessel-kind check.
- Team setups are where ships make sense: a ship and a sub against two subs, or two ships against one sub. Arcade mode
  (shared contacts, step 3 of TEAMS.md) helps ships most: a ship's active contacts feed the team's subs.
- Area control: ships count like subs (real player vessels only, decoys never). A ship near the objective is loud,
  so it is a natural "holder" that the other side hunts.

## Balance (later release, Raf 27 Nov)

Not part of this release: any ship, any matchup. Kept here as the starting point for proper matches.

### Battle rating for ships
The sub formula (acoustic edge) would put every ship at the bottom, because their SelfNoise wipes out everything else.
Ships get their own formula on the same 1.0-6.1 scale, so the points budget (2^BR) mixes ships and subs:

| Part | Weight | From |
|---|---|---|
| Finding subs | 40% | best of passive (hull + array bonus, at 5 kn) and active (output + sensitivity); +bonus per helicopter (extends the attack, not the search) |
| Reaching subs | 25% | longest stand-off weapon (ASROC 5.2 nm, VL-ASROC 10.8, SS-N-14, RPK-6), helicopter torpedoes, tube torpedo quality, RBU |
| Surviving | 25% | hull points / 2.2 (torpedo rule), speed against the enemy torpedo's speed, CIWS + SAM + chaff against missiles, Nixie |
| Firepower | 10% | weapons carried, reload, anti-ship missiles (for ship vs ship) |

Then a hand-set offset per type in `cwmp-balance.cfg`, because the formula can't see that a ship alone can't find a
quiet sub. Expected order (my guess, to be computed): Ticonderoga, Burke, Udaloy, Spruance near the top; Perry,
Krivak, Kara in the middle; Knox, Kotlin, Riga, Chinese frigates at the bottom.

### Formats (ideas for later)
- 1v1 sub vs ship is lopsided by the numbers above (the sub wins almost always); team games with mixed teams are
  where ships fit. A mixed-team discount on ship costs is one idea to test.

## Seen in game (step 0, 27 Nov, test copy, single player, testing grounds)
- Picked from the normal vessel list: the ships come after the 66 subs (Knox first). Loaded an Arleigh Burke Flight I
  (meant the Spruance; one click too many). Loads and runs with the mod installed, 0 exceptions.
- **HUD works** (no `HudFix` trouble seen): helicopter panel (SH-60B, launch / plot course / recover, torpedo count),
  Nixie and towed array (SQR-19) panel, anti-ship missile (UGM-84) and SAM (RIM-66M) panel, telegraph, 5"/54 gun
  (680 rounds), masts, active sonar, decoys; six 324 mm tubes with Mk46; weapons tab: Mk46 13, VL-ASROC 25, SM-2 38,
  TLAM 10 (VLS 73). Depth stays 0 ft. Own noise shown 147.8 dB at 5 kn = 92.8 + 160 / 3.2 + 5, as computed.
- **Helicopter**: first press of launch arms it ("Aircraft ready to launch", 2 Mk46 loaded, tubes 15 -> 13), second
  press launches. "Plot aircraft course": the course line follows the cursor and a right-click commits it; it flew
  there. "Plot aircraft attack" (drop point) worked the same way but the point landed where the cursor rested, not
  where I clicked: the UI is fiddly, not understood yet. About two minutes later: "Air target SH-60B Seahawk is shot
  down" and the icon froze. No enemy was seen and nothing in the logs; the message comes from `Player_AntiMissileGuns`
  or a SAM (`AirTargetIntercepted`). Possibly a hostile in the testing grounds, possibly own fire: to check, because
  in multiplayer nobody should be shooting at your helicopter.
- VLS: selecting VL-ASROC for the VLS bar wasn't figured out (clicking the bar and the weapon did nothing visible).
- Not tried yet: firing tubes or VLS at a target, active sonar, guns, a ship in a duel.
- Logs: `logs\ship-look-0` (local folder).

## Step 1 test (27 Nov ~21:00, two copies, logs `logs\ships-1a`)
Host Udaloy (`wp_84_bpk_udaloy_pl`) vs client Los Angeles '84, testing grounds, 1.6 nm start. Code: `Ships.cs`
(twin lookup, noise correction, no AI helicopters), vessel list with ships (`Match.cs`), puppet as twin and ID book
with ships (`Duel.cs`).
- Vessel list: 111 vessels (subs + ships). The client's puppet was `wp_84_bpk_udaloy_ai`, AI off; no AI helicopter
  appeared. ID book: 57 Soviet/Chinese subs and ships; the LA classified the contact as "S1 Udaloy".
- Noise: the client heard the ship at 150.9 dB, the same as the host's own reading (Udaloy: 170 self noise, and its
  twin has 170 too, so the noise correction was not exercised; it matters for e.g. Spruance 160 vs twin 175).
  Signals at 3.1 kyd: sub hears ship 37.7, ship hears sub 20.5 (17 dB apart, as computed).
- LA's Mk48 (launch transient heard by the ship) ran past, came round and hit: Udaloy 94% damage from one torpedo
  (the x2.2 rule), hull decal shown on the puppet. The Udaloy's SET-65 (transient heard by the sub) hit the LA: 78%.
- 0 exceptions on both sides.
- SET-65 #2 and #3 were fired by Raf by hand (the first one wasn't aimed well), not by the game: no auto fire.
- Not tested yet: RBU, guns (both not synced: their hits would only land on the puppet in the firer's game), VLS
  (SS-N-14), helicopter, active sonar from a ship, ship vs ship.

## Guns and RBU (27 Nov ~21:15-21:45, `Rounds.cs`, logs `logs\ships-2-guns` .. `ships-6-rbu-sink`)
Both are `Projectile_DepthCharge` objects (shells have `isNavalShell`), started by hand in `Player_Guns.FireGun` and
`Player_RBU.FireRBUMortar`. The firer sends each round (`G_ROUND` = 22: type, position, rotation, speed, sink rate,
fuse depth, flags); every other game starts a copy, which can damage its own vessel; real rounds and copies never
damage puppets (the puppet's own game reports damage, as for torpedoes).
- Guns (host Udaloy AK-100 vs client Arleigh Burke): fire only with a good solution ("low solution" refused at 53%;
  radar gave 95%). 20 shells sent and copied, the Burke took 1-9% in its own game, the host saw the same damage and
  hull decals. Guns stay on fire-at-will until stopped.
- RBU-6000 (host Udaloy vs client LA at 125-180 ft, active sonar solution 95%): fire-at-will only engages submerged
  targets. 12-round salvos sent and copied. Copies first flew short in two ways: made from reused pool objects, and
  starting inside the firer's puppet hull (the twin's colliders deflected them). Now copies are fresh objects that
  ignore the firer's puppet: 10 of 12 landed 21-174 yd from the sub (the host's real rounds 28-117 yd), the LA went
  to 48% and then sank: VICTORY / DEFEAT on both sides at 1.7 min, 0 exceptions.
- Known: 2 of 12 copies still fell short (~420 yd from the firer). Cause unknown (rounds colliding with each other?).
  The result line counts torpedoes only. Diagnostics: a "~Rounds: ... mortar round exploded at" line per round
  (first 60 per mission).

## Gun and mortar fixes from Raf's tests (27 Nov, late)
Four separate faults, found one after the other (logs `logs\raf-*`, `logs\shell-diag-*`):
1. **Unaimed rounds sent.** The game's pool calls `Start` on a reused round when it hands it out, before the gun or
   RBU aims it; the mod sent that state. Now the round is sent when the fire call ends.
2. **Fuse reset on copies.** Unity calls `Start` once more on a new object; for an enemy-side round `Start` sets the
   fuse to the player's own depth (mortar copies exploded at the victim's exact depth, or at a ship's 2-17 ft). That
   second `Start` is skipped on copies.
3. **Extra downward push on copies.** The mod called the round's `FixedUpdate` by hand, as the firer's code does, but
   outside the physics step, so copies got the downward force twice at launch and splashed 12-47 yd short. Removed.
4. **First shells of a mission.** A new pool object on the firer's side also got Unity's extra `Start`, which resets
   its speed after a frame; no copy can match that moment. In a duel it is skipped on our own rounds too (in single
   player nothing changes).
Result (Udaloy AK-100 at a stopped Spruance, 2.1 kyd): all 40 shells splash on the same spot in both games (0.0 yd),
damage identical on both sides (83%), 0 exceptions. Earlier runs: gunfire sank a Perry (213%) with matching damage.
Raf confirmed the RBU works as intended. Noise correction confirmed: the Spruance (160 self noise, AI version 175) is
heard at 154.9 dB against its own 154.4 dB. Note: on the firer's screen a hit shows a splash at the hull, because the
firer's shell may not damage the puppet and carries on into the water; cosmetic.
Diagnostics kept for now (trim before a release): shell serials, `SHELL ... splashed` and `touched` lines, `HITVOL`
lines with every compartment collider of our vessel and the puppets (player ships and their AI versions match).
Also fixed: missions with preset positions (single008, single025) crashed in multiplayer (`PresetLocations`).

## Helicopter torpedoes (27 Nov, built; Raf: they work and do a lot of damage)
`DotModPlayerAircraft.DropWeapon` creates the torpedo itself (Instantiate + InitialiseTorpedo), so the `FireTube` hook
missed it. A patch on `DropWeapon` captures it the same way and sends it as a launch from the drop point, flagged like
a rocket's payload, so the other games give no launch transient from the ship's position (a helicopter drop is not
heard as a launch from the ship). Log line on the ship's side: "Helicopter dropped a torpedo".

What to check in the test:
- Ship side: "Helicopter dropped a torpedo" then "Fired torpedo #N"; sub side: "Opponent fired torpedo #N" with no
  "Launch transient" line; the torpedo runs from the drop point in both games, and a hit is reported both ways.
- The helicopter itself is not shown in the sub's game (expected for now).
- The "shot down" message seen in single player on 27 Nov: does the helicopter get shot down in a duel, and by what?
- Guns at longer range, RBU against a deep sub (fuse depth vs sub depth), RBU copies falling short (2 of 12 seen).

## Status before Raf's big test (28 Nov)
Built since the last tests, none tested in a game yet (DLL DE9278B8 in MP/MP2/MP3):
- **Missiles, the defender decides** (`Weapons.cs` G_TORP_DOWN, `Missiles.cs` G_CHAFF). Shoot-downs by guns or SAMs
  happen in the defender's game on its copy of the missile (`Torpedo.ShootMissileDown`; SAMs are Torpedo objects too,
  `CheckWithinSensorAngles` rolls the hit). The defender now reports it: the firer shoots its real missile down, other
  copies are removed (before: the copy burned on, the firer never knew). Chaff: the defender's `DeployChaff` rolls
  against that missile; the cloud and the result go to everyone, and a fooled missile is pointed at the chaff in the
  firer's game. Check: Harpoon vs a ship with CIWS/SAM/chaff, log lines "SHOT DOWN", "decoyed by chaff".
- **Hit sound**: gun hits play DotMod's unused "Small/Med Explosion 3" (below / from 5 in).
- **Towed decoys (Nixie)**: see step 7. Check: "Opponent's towed decoy: long tow, ACTIVE" in the firer's log.
- **Dipping sonar** (`Dipping.cs`): a hovering player helicopter with a sonar dips after each sonar sweep; passive, or
  active when the ship's active sonar is on (active dips announced to others with a bearing). Contacts go into the
  normal picture and are held 12 s. The sums follow the game's own AI dip (CheckSingleSonar, helicopter branch: layer,
  CZ, masking, land masking, active return by aspect), with the target noise our own sonar hears. Check: "Helicopter is dipping its sonar", "Dipping sonar
  (passive|active) detected vessel ...".
- **Wording**: vessel instead of sub in player-facing messages.
Looked into, no change: the helicopter torpedo that hit its own Perry was dropped ~400 yd from it and searched; the
game lets any player torpedo home on its own vessel (the player is always in the target list), single player too.
- **Helicopter visible to the other players** (`Helos.cs`, G_HELO 26 / G_HELO_GONE 27): the owner sends each airborne
  helicopter 5 times a second; the others build it like an AI helicopter (`VesselBuilder.CreateAircraft`) with all
  scripts, colliders and physics off, and move it. Visual only. Check: "~...'s helicopter is airborne" in the other log,
  and the model in the periscope or 3D view (rotor blades only turn if the model names them "rotor").
- **SAMs and guns vs helicopters** (`Helos.cs`, G_HELO_DOWN 28): an enemy player's helicopter (not a team-mate's) also
  goes into the game's enemy helicopter list (`CombatAI.enemyHelicopters`) with a map icon, durability 100 and the
  parts the game's code reads (sensor data, body, rigidbody), like a mission's AI helicopter. So the defender's radar,
  Scan Air, SAM (`Torpedo` interceptMode AIRCRAFT, `CheckWithinSensorAngles`: in the interception radius, then the
  hit roll) and CIWS (`Player_AntiMissileGuns`, durability down per burst) engage it. A kill (durability 0, the game
  adds `BoomAir`) is sent to everyone; the owner sets its helicopter's `Durability` to 0 (what DotMod's own SAMs do in
  `MissileHome.Tick`), the copies fall into the sea. Only kills are shared, CIWS damage short of a kill is not.
  Taken out of the list before the game's `DestroyAllAircraft`. Check: "~...'s helicopter is airborne (...), an air
  target", Scan Air lines to it, "We shot down ...'s helicopter", "Our helicopter was shot down" in the owner's log.
  Watch: does the opponent's puppet (an AI ship) also fire DotMod SAMs at the owner's helicopter in the owner's game
  (a second, local kill source)? Is the map icon always shown, or only when detected?
  **Duel 28 Nov (Igla sub vs Adelaide with S-70B, Z-9):** three kills, all reported to the owner. Fixed after it:
  DotMod error screen on the owner's side at the kill (DotMod bug: `AircraftDestroyed` empties the map icon trail but
  `UpdateTacMapIcon` keeps dequeuing; now skipped for a destroyed aircraft, single player too); the owner saw no SAM
  (`WeaponSource.FireAAM` was not sent; now sent like a launch with a SAM flag: shown, not counted, no transient).
- **Dipping needs a hover**: DotMod's helicopter circles its last waypoint forever (`AircraftOrbit.Tick`), so it never
  dipped, and my "speed below 3" test was meaningless (DotMod speed is in game units: it counted as dipping all flight).
  A helicopter with a dipping sonar now hovers at its last waypoint instead of orbiting, and dips while it hovers
  (state `AircraftOrbit`). New log line every sweep while dipping: `~Dip listen: vessel N at X kyd, signal ...`.
  Duel 28 Nov 07:00: hover worked, the dip heard the sub at 1.7 kyd (signal 17.7). Then: the helicopter descends to the
  template's dip altitude and pays out the cable from the game's helicopter template (DotMod skips
  DippingSonarPosition for player aircraft; the spot is read from a throwaway AI copy per type), 0.02 units/s to 0.35
  as the AI; it listens only with the cable down, reels in when it leaves. The cable length goes to the others (G_HELO
  +1 float). Igla copy invisible: missile trails start in Torpedo.FixedUpdate, which copies skip; now started in
  DrivePuppetTorpedo (anti-ship missile copies too), SAM copies in anti-air mode.
Still open: SAM launches and CIWS fire visible to the
firer (only the results are synced), surface-ship MOSS (step 8), result line counts torpedoes only, trim diagnostics.

## Order of work
0. **Look first**: load a `_pl` ship in the testing grounds on a test copy without a duel, to see the controls, HUD
   (does `HudFix` handle `default_usn`?), helicopter panel and VLS in normal play.
1. **Any ship as a player, any matchup.** Ships in the vessel list, puppet = AI twin with all ship AI off and no AI
   helicopters, noise from the `_pl` class, surface placement. Weapons: tube torpedoes, ASROC/VL-ASROC/SS-N-14/RPK-6,
   active sonar pings, Nixie. Test Spruance vs Los Angeles, Udaloy vs Akula, and Spruance vs Udaloy (torpedoes only)
   on the two copies.
2. **Helicopter torpedoes and RBU/depth bombs** (new launch hook, mortar salvo message).
3. **Anti-ship missiles, from subs and ships**: missile copy in the target's game, CIWS/SAM/chaff decide, chaff sync.
4. **Naval guns** (ship vs ship, surfaced subs), visible helicopter (SAMs can shoot it).
5. **Helicopter dipping sonar** (section 7).
6. Ships in team battles (mostly checks: lobby shows type, placement per team). Release 0.3.0 when 1-6 work.
7. **Towed decoys (Nixie).** Only 11 player ships have one (US/Australian Perry, Spruance, Burke, Ticonderoga, Iowa,
   Adelaide); no sub, and none of the AI versions. DotMod: `VesselMovement.towedDecoy` (`DotModTowedDecoy`: `SetDeployed`,
   short/long stay, `SetDecoyActive`, damaged/destroyed); torpedoes check it in `Torpedo.CheckTargetInSensorCone`. Plan:
   give the puppet (AI version) the player ship's decoy data before it is built, so it gets the same decoy, then send
   its state with the vessel state (as the towed array), so the firer's torpedoes can be seduced in the firer's game.
   Before the release (Raf, 28 Nov). Built 28 Nov (dev 5fa9928), untested.
8. **Surface-ship MOSS** (`usn_moss_surf`, "exists as a bug workaround" in DotMod; on Knox, Belknap '84, Nimitz). The
   mod's decoy handling (Ghosts.cs) shows a MOSS to the other players as a ghost sub of the launcher's class, which for a
   ship launcher would be a ghost of its AI ship. Raf (28 Nov): the ship version probably shouldn't get the sub
   treatment. To decide later (plain noisemaker-style decoy, or a generic sub ghost).

## Duel 28 Nov 07:13 (Kilo vs Adelaide with S-70B): towed decoy and helicopter
- Seen working: SAM launch, flight and shoot-down visible to the helicopter's owner; dipping cable shown; towed decoy
  seduced a torpedo ("first locked on a TOWED DECOY" in the Kilo's log).
- Towed decoy rule (read in `Noisemaker.Update`): an active towed decoy destroys any torpedo inside its exploder range
  and is knocked out (player: KnockoutSubsystem TOWEDDECOY, one of 10 spares). In the duel the Adelaide's decoy killed
  the *copy* in the Adelaide's game; the Kilo's real torpedo swam on. And the knocked-out decoy stayed a working
  noisemaker in the Kilo's game (DotMod's SetDecoyActive(false) does nothing on a damaged decoy): a phantom decoy 7 ft
  above the water kept pulling torpedoes. Fixed: owner's game decides and reports (G_TORP_DECOYED 29, firer sets
  destroyMe on its torpedo); the copy decoy in the firer's game only seduces (exploder range 0 during its Update); a
  decoy turned off/stowed/damaged by state is switched off by hand first.
- Helicopter: dip height 0.25 units (~55 ft) instead of the template's 1.75 (~390 ft); helicopters turn 60 deg/s in
  transit (DotMod 15); the opponent gets the AI's dipping icon on the map (PlaceHazardIconOnMap(pos, 6)) when the
  cable is down.

## 28 Nov evening: vessel picker, result line, ships in team battles
- **Vessel picker** (`VesselPicker.cs`): on the multiplayer selection screen (the museum viewer, `MissionManager.SelectShip`)
  a panel lists all vessels with a search box and nation / sub / ship filters; a click jumps the viewer there as
  next/previous do (`currentShipForSelection`, `currentMuseumItem`, `BackgroundMuseumRender(false)`); the game's
  Select button takes it. Untested.
- **Result line** counts every weapon: torpedoes/missiles (helicopter drops now count) and hits always; shells, mortar
  rounds, SAMs, missiles shot down, torpedoes stopped by towed decoys, helicopters shot down when used. Shell hits are
  not counted (no hit message for rounds).
- **Team battles with ships** (read in code): placement 1 nm side by side is fine; team-mates' helicopters are not air
  targets. Found: every copy of another player's weapon is an enemy weapon (whichNavy 1), team-mates' too, so our CIWS,
  chaff, missile warning, Scan Air, DotMod's auto SAM and our SAM's targeting would engage a team-mate's missiles.
  Now team-mates' copies count as ours (0) only while that code runs. Untested; check in a 2v1 with ships.
- **Duel 28 Nov 18:28 (Barbel vs Udaloy with Ka-27):** hover, low dip and cable fine. Fixed after it: no dip icon on the
  sub's map (PlaceHazardIconOnMap type 6 lives AddFields.dippingListeningTimer seconds, which the AI sets first; 0 =
  gone at once; now 40 s, renewed while dipping), and the dip did not improve the solution (CalculatePlayerTMA works
  from the ship's own bearing change; a passive dip now adds a cross-fix: up to +15% per detection and a smaller range
  error, scaled by the sine of the angle between the ship's and the helicopter's bearings, capped at the game's TMA
  limit; log "~Dipping cross-fix"). Balance of the 15% later.
  Changed the same evening (Raf: the helicopter is a sensor of its own): no cross-fix geometry; every passive dip
  detection adds 0.5 % per dB over the threshold (3-12 % per 8 s sweep) and shrinks the range error, whether the ship
  hears the contact or not (log "~Dipping solution"). Active dips use the game's active solution.

## 29 Nov: ship decoys and CIWS fire (untested)
- **Surface-ship MOSS** (step 8, Raf: the single-player original): a decoy launched from a ship is no ghost sub; the
  others get the game's own decoy torpedo copy, audible and on the map when their sonar hears it (the game treats a
  DECOY torpedo as no threat). Sub decoys stay ghost subs. Check: "launched ship decoy #... shown as a decoy".
- **CIWS fire visible to the others** (`Missiles.cs` Ciws, G_CIWS 30): the defender's Player_AntiMissileGuns.FireGun
  sends (gun, aim point) 4 times a second, StopGun a stop; the others show it on the defender's puppet with the AI ship's
  own gun mounts (Enemy_AntiMissileGuns.FireGun/StopGun: turret, barrels, tracers, sound). Gun numbers wrap if the AI
  twin has fewer mounts. Check: "...'s CIWS gun N firing" in the firer's log, tracers from the ship in the 3D view.
- **Found while doing it (read in code):** the puppet's AI CIWS was only disabled, and `OnTriggerEnter` re-enables it
  when a missile comes in range: in the firer's game it could shoot down or chaff the firer's real missile, a second,
  unsynced decision. Now blocked for puppets (OnTriggerEnter and FixedUpdate); the defender's game alone decides.

## 29 Nov afternoon: decoy loudness, helicopter rearm time
- **Ship decoys "invisible"** (diagnostic, duel 13:38): the copies exist and the map runs the game's sonar check on them,
  but every DotMod decoy (MOSS, moss_surf, MG-14, MG-74) has WeaponNoiseValues 100,200, and CheckSingleSonar uses the
  first value for a DECOY: 135 + (100 - 135) / 3.2 (PassiveCompressionFactor) = 124 on the vessel scale, quieter than a
  Kilo's self-noise (108 raw = 127). Heard False at 0.6-1.9 kyd (own noise 160) and 4.8-6.3 kyd (own 142). Raf doubts it
  (ships hear quiet subs close by); sub-launched decoys show as ghost subs, so they are not comparable. Open.
- **Helicopter rearm time** (`HeloRearm.cs`, Raf): DotMod rearms a landed helicopter in full at once (WaitOnDeck.OnEnter:
  UnloadAircraft + RearmAircraft). In a duel a helicopter that dropped a weapon keeps what it carries on landing and is
  rearmed in full after 20 min on deck (game time); leaving the deck earlier cancels, the wait restarts at the next
  landing. Untested.
- **Idea for a later release (Raf, 29 Nov): player helicopter sonobuoys.** DotMod's data gives some player helicopters
  sonobuoys (Lynx HAS.3: SSQ-62), but a player helicopter can't drop them (Raf checked in game). Would need a drop
  command, the buoy's listening (as the AI's sonobuoys) and sync to the other players.

## 29 Nov: Ambush engagement (Raf)
Host setting **Engagement**: Meeting (as before: the other side starts in the range band off the host's bow) or
**Ambush**: one side sails in formation round the host's mission spot on one random course (lead in the middle, the
others in a wedge 0.8 nm back and 0.8 nm out per place); every vessel of the other side starts on its own at a random
spot on the formation's flanks (within 45 deg of either beam, the flanks in turn; Raf's sketch) between "Range from" and "Range to" (area-uniform, deep water preferred, at least
1 nm from its team-mates), heading roughly towards the formation (within 90 deg). **In formation**: Team A or Team B
(lobby teams; a 1v1 has the host in A; the surface-ships option was dropped, Raf 29 Nov). Needs exactly two sides
(1v1 or two teams); three or more fall back to Meeting. Placement is the host's alone (sent as today), so clients need
nothing new. Untested in game (a self-test hung a copy at the menu, my window restore, not this code).

The host window shows a small sketch of the chosen engagement type (EngagementPicture.cs; red A, blue B, bands, start courses). Seen working 29 Nov.
**Pursuit and Barrier** (Raf, 29 Nov), same "In formation" choice as Ambush: in **Pursuit** the other side starts
astern of the formation, inside 30 deg of its wake (its baffles), at a range from the band, on about the same course
(within 20 deg). In **Barrier** it waits in a line across the formation's course, a range from the band ahead, 3 nm
apart (line centre shifted up to 1.5 nm off the track), each patrolling along the line (course +-90, within 20 deg).
Sketches for both seen in the host window; placement not yet run in a match.

## 29 Nov afternoon: contacts held after a sub dives (Raf: Chengdu vs LA, Type 42 vs Guppy)
- A ship kept a sub at 95% after it dived, with sonar far below the lose threshold (MaintainContactThreshold 1).
  Read in code: the game drops a contact only when no detection type holds it (sonar, visual, radar, ESM; the last
  three count only while our matching mast is up, and a ship's always is). Visual is cleared only by lowering the
  periscope (DownScopeFunction), so a sub seen surfaced stayed "visual" for a ship. Radar and ESM are swept every ~10 s
  while the mast is up (SensorManager.FixedUpdate, CheckPlayerRADAR / CycleThroughESM), which should drop a dived sub;
  why the Guppy stayed is not yet known (the screenshot shows its sail at the waterline in the Type 42's game).
- Changes (Ships.cs): visual, radar and ESM flags re-checked after each sonar sweep with the game's rule (one failing
  is cleared and the game's contact-lost check runs).
- Player subs on radar/ESM now follow the masts rule the AI uses against the player (Raf): radar sees a sub when its
  hull is surfaced, always with its radar mast up, other masts only inside 0.04 x radar range each; ESM only with its
  radar mast up. Masts are sent with the vessel state (new byte: both players need this version).
- Diagnostic in the 10 s SONAR line: their depth here and as sent, which flags hold them (S V R E), our masts up.
