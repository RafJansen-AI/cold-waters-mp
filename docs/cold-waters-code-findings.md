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
