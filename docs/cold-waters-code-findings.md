# Cold Waters code findings (1v1 sub duel feasibility)

Source: DotMod repo (github.com/DotModGroup/ColdWaters-DotMod, last commit 2024-10-20), which ships its own
`ColdWaters_Data/Managed/Assembly-CSharp.dll` (1.64 MB) plus `Assembly-CSharp.bak` (1.07 MB, presumed vanilla).
Both decompiled with ILSpy 8.2. Raf's actual install NOT yet checked (device unreachable 2026-11-24).

| Metric | Vanilla | DotMod |
|---|---|---|
| Decompiled files / lines | 334 / 78k | 409 / 109k |
| `playervesselsonlevel[0]` hard-coded refs | 416 | 858 |
| `playervesselsonlevel[activePlayerSlot]` refs | 5 | 5 |

Findings
- Player and AI ships are the same `Vessel` class with a `playercontrolled` flag (set in LevelLoadManager / VesselBuilder).
- Two-sided world: `GameDataManager.playervesselsonlevel[]` vs `enemyvesselsonlevel[]`. Player side is an array with an
  `activePlayerSlot`, but only slot 0 is ever used, and ~99% of code hard-codes `[0]`.
- Enemy AI (`VesselAI`) caches `playervesselsonlevel[0]` as its target.
- Time compression = `Time.timeScale` + `fixedDeltaTime` set in `PlayerFunctions.SetTimeCompression()` (single choke point).
- Mid-mission saves don't exist (only campaign saves), so Sea Power's "ship the save file" scene sync doesn't apply;
  single missions are text files, so ship the mission file + a seed instead.
- DotMod is a replaced DLL, not a BepInEx/Harmony mod. No BepInEx/Harmony references inside it. A BepInEx mod would
  have to patch DotMod's DLL (not vanilla), and each DotMod release can move/rename methods.
- DotMod adds player surface ships, helicopters, SAMs, friendly task forces, rewritten torpedo logic.

Duel architecture this implies (inference)
- Each instance: own sub = player[0] (unchanged). Opponent's sub = an extra entry in enemyvesselsonlevel with AI off,
  driven by network state. Mirror image on the other side. No need to make the game support 2 player slots.
- Torpedoes: firer owns guidance/wire; target's instance decides detonation/damage (Sea Power's rule).
- Time compression: patch SetTimeCompression to propose/vote; host broadcasts.

## Raf's install (verified 2026-11-24)
- GOG Cold Waters 1.15g (Unity 5.4.0f3) + DotMod v0.4c installed with JSGME; no other mods, no BepInEx.
- Assembly-CSharp.dll SHA-256 fcbed6e1... = the DotMod GitHub DLL analysed above; the .bak is vanilla 1.15g.
- DotMod code build dates from 2022-08-06 (script version VS220806F), so the code has been stable for ~4 years.
- GOG build: Steam P2P/lobbies unavailable; plan on direct UDP (e.g. LiteNetLib) or a relay.

## Underwater flicker after the player's vessel sinks (investigated 29 Nov 2026, not fixed)

**Symptom.** Some time after your own vessel has sunk, with the camera underwater (watching the wreck), the water
"above" the scene pulses between two brightnesses every rendered frame: a lighter fog-blue and a darker frame where
the night sky and a hard horizon line show through. The seafloor and the sub itself look normal. Seen before this
mod's surface work too; not reproduced with a living vessel at the same camera depth (about 3.2 units below the
surface, camera y about 996.8).

**Narrowed to the Ceto water underside.** Tools: `RenderProbe.cs` (dev keys only). Ctrl+F3 logs every change in the
render state for 20 s. Ctrl+F2 switches candidates off one at a time.
- No change at all between frames in what scripts control: the same three cameras each frame (Ceto reflection camera
  into a render texture, Main Camera, HUD Camera), the same clear flags and background colours, fog (exponential,
  density about 0.068, colour (0.04,0.18,0.24)), ambient light, light rays, both directional lights, `Time.timeScale` 1.
  The only other active light is the "Secondary Light" at intensity about 0.001. All 12 top-side and 12 underside
  projected-grid meshes stay active, enabled and visible. All camera effects stay on (Amplify Occlusion, Bloom,
  Color, OceanTiling). Ceto's `UnderWater` component is disabled in Cold Waters: the game does its own underwater fog
  and lights in `ManualCameraZoom.LateUpdate`, by the depth of the watched vessel (thresholds 328 and 1312 ft).
- Switching off, while it flickers: Amplify Occlusion, Bloom or Color, the light rays, `Ceto.PlanarReflection`,
  the sinking-bubble particles (`DamageSystem.sinkingBubbles`), the water's top-side meshes, the own vessel's Kelvin
  wave overlay (`VesselMovement.kelvinWaveOverlay`) or the foam trails: **still flickers**. Hiding the **12 underside
  meshes** (`ProjectedGrid.oceanUnderSideMat`): **stops it**. (Other vessels' wave overlays were not found enabled,
  so only the own one was tested.)
- In a capture video (48 fps, the game at about 140 fps) the brightness of the upper screen flips between two levels
  about 9/255 apart, irregularly in the video, so probably every rendered frame in the game.

**Open.** What the underside shader reads that alternates. Candidates not yet checked: Ceto's GPU wave-spectrum
buffers (FourierGPU ping-pong), the overlay maps that Ceto renders per camera (`OverlayManager.RenderWaveOverlays`),
depth/mask textures left unset because `UnderWater` is off, and what the sinking changes (the player vessel's
`SinkShip` path: sensors cleared, time compression reset, `CombatAI.DisengageAllShips`).

**Possible workaround (not done).** Hide the underside meshes while the player's vessel is sinking or sunk and the
camera is underwater. At that point the fog mostly hides the surface anyway, but the surface seen from below would
be lost for that view.

**Side finding.** `ManualCameraZoom.LateUpdate` is discontinuous at 328 ft (depth of the watched vessel): above it the
secondary directional light has intensity 1; just below it about 0.001 (`(983-d)/654*0.001`). A vessel hovering at
328 ft would make the scene blink. Ambient light and fog are continuous there.

**Related (same session).** A sunk vessel is not removed: `Vessel.FixedUpdate` sets a sinking vessel inactive and
moves it 500 units down once it passes y 975. The mod keeps running and the connection holds (tested 29 Nov).

## Torpedo and missile damage (Compartment.OnTriggerEnter, DotMod v0.4c; read 29 Nov 2026)

Hit points (`DamageSystem.DamageInit`): displacement D gives D/20 (D <= 500), D/30+9 (<= 5000), D/50+76 (<= 12000),
else D/60+116; x0.5 for subs and merchants; AI x0.9; player x difficulty `PlayerHullPoints`; DotMod player surface
ship x1.35 more (x0.8 above 20000 t and again above 50000 t). Kresta II (7500 t) as a player ship: 226 x 1.35 = about 305.

One hit, in the compartment whose collider the weapon touched:
1. Damage = warhead / 2 for a torpedo (missile: warhead / 3, against a player surface ship / 2.2 more). Against a
   submarine / 2. +18 if the weapon is the player's (`whichNavy == 0`; the mod's weapon copies are navy 1, so
   player-vs-player hits never get it). Added to the hull damage points.
2. Number of damage rolls = clamp(floor(10 x hull damage fraction after the hit) + Random 1..6 - 5, 0, 10). It uses
   the total damage so far, not this hit's.
3. Each roll is 1..10 against weights (flooding, fire, explosion): default (1,2,3); submarine (4,2,0); torpedo
   against a non-sub (4,4,1) and one free flooding; merchant (2,3,3); missile: 50% one free fire. A roll above the
   sum does nothing. Supercavitating torpedo: +2 flooding, +2 fire, +3 explosion. Player surface ship: flooding
   count halved. Then `ApplyFlooding(n)`, `ApplyFire(n)`, `ApplyExplosion(n)` on that one compartment.
4. If hull damage >= 100%: it sinks, except a DotMod **second chance**: a player surface ship that had under 3%
   damage before the hit is set to Random(90%, 99%) instead.
5. Player vessel: `CheckSubsystemsDamage(p)` with p = clamp01(5 x this hit's damage / total hit points). Each
   subsystem whose primary or secondary position is **this compartment** is knocked out with chance p / 2 (max 50%).
   DotMod: a player surface ship's REACTOR is spared 20% of those times. Other compartments' systems are not touched
   by the hit itself (only by fires/flooding later).

The hull readout (`DamageControl.hullStatusReadout`) shows the hull left: (1 - damage fraction) x 100.

Example: Mk48 (DotMod warhead 550) on a fresh player Kresta II: 275 points, about 90% (or second chance 90-99%);
5-10 rolls of flooding/fire (explosion 10%) in the hit compartment; each system located there 50% knocked out. With
two systems in that compartment, a 25% chance that neither goes.

Correction (30 Nov): the +18 comes after both halvings and only for warheads under 121 (lightweight torpedoes);
V_3 in the IL is "direct torpedo hit", V_6 the hit's damage (used for the hull and the subsystem chance).
Example: Mk46 (warhead 70) on a player Charlie II (5350 t: 183 x 0.5 = 91.5 points at PlayerHullPoints 1):
17.5 points, about 19% per hit; in single player the player's own Mk46 would do 35.5 (39%).

Mod host settings (30 Nov, dev): `SecondChance` (off: the 0.03 threshold becomes -1) and `ThreeHitsSinkSub`
(a direct torpedo hit on a submarine does at least 34% of its hull points); both by transpiler on OnTriggerEnter.

Stock 1.15g has no player surface ships. DotMod adds the surface-ship parts (1.35, /2.2, halved flooding, second
chance, reactor protection, changes in ApplyFire/ApplyExplosion/ApplyFlooding). `GetNumberOfHits` is unchanged.
