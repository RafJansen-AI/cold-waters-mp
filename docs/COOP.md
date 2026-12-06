# Co-op against the AI (exploratory analysis, 28 Nov 2026)

Question (Raf): can two or more players fight the game's AI together, in single missions and maybe later a campaign?
What would have to change? No code yet; this is for a future release.

Everything marked *read* was read in the game's code (Cold Waters 1.15g + DotMod v0.4c, via Cecil); *guess* is not
verified. Rough probabilities where it matters.

## Short answer

Possible, but it is the biggest change the mod would make. The hard part is not the network (the mod already
copies vessels, weapons, helicopters and AI traffic between games). It is that the game's AI, sensors and mission
logic are written for exactly **one** player. The most promising way is to keep the game's AI unchanged and, for each
AI unit, make "the player" mean whichever human it is hunting at that moment. Estimate: a first playable prototype
(two subs vs a small AI group, AI torpedoes only) is several weeks of work; full parity with single player (aircraft,
missiles, guns, mission endings, campaign) much more. Chance the main approach works without rewriting the AI: about
65-70%.

## What the game does today (read)

- **One player everywhere.** `GameDataManager.playervesselsonlevel[0]` is read 926 times in 48 classes: mission
  logic (126), sensors (118), campaign (114), map, weapons, damage control, and the AI itself (VesselAI 22,
  CombatAI 15, Enemy_Missile 20). The array has room for more, but nothing looks past index 0.
- **The AI hunts a track, not a vessel.** Every AI unit keeps one `SensorData`: `playerDetected`,
  `decibelsTotalDetected`, `lastKnownTargetPosition`, `rangeYardsLastDetected`... Sonar, radar, MAD and ESM
  (`SensorManager.CheckSingleSonar`, `CheckEnemyUnitRADAR`, `CheckEnemyUnitMAD`) write into it; the AI then attacks a
  *position* (`CombatAI.AttackPosition`, `BeginAttackOnPosition`, hunter/killer assignment from
  `lastKnownTargetPosition`).
- **Why the MOSS fools the AI (your observation).** When an AI unit hears a decoy, `CheckSingleSonar` (contact =
  torpedo, weapon type DECOY) falls through to the same code that updates the "player" track: the decoy becomes "the
  player" for that unit (`VesselAI.vesselIsDecoyed`, `decoyTimer`). So the AI is not tied to the player's vessel object:
  it follows whatever detection it has. That is good news (the AI can be pointed at something else), and it shows the
  limit: there is only one track per AI unit, so two players would merge into one target unless we manage it.
- **Weapons already home on more than one vessel.** `Torpedo.SetTorpedoTargetsList`: every torpedo's target list is
  the player plus every non-sinking vessel in the enemy list (that is how friendly fire works in single player). A
  co-op partner present as a vessel can already be hit physically; what is missing is the AI *deciding* to shoot at it.
- **Aircraft** (helicopters, MPA) hunt the player through the same `SensorData` (dipping, sonobuoys, MAD, radar) and
  drop weapons at the player's position.
- **Mission end.** `MissionManager` ends the mission when the player sinks or all hostiles are gone or left.

## What the mod already has that co-op would reuse

| Need | Already in the mod |
|---|---|
| Host runs AI, others see it | `Ambient.cs`: host runs neutral traffic AI, streams position/course/speed/damage/sinking; clients show copies with AI off; the host decides hits on them (`G_AMB_HIT`). |
| Other players' vessels in your game | Puppets (`Duel.cs`): another player's sub or ship as an AI vessel with AI off, driven by their state; noise corrected to their real class. |
| Weapons between games | `Weapons.cs`: firer runs the real weapon, others see copies; the target's game decides hits/damage. Rounds, missiles (shoot-downs, chaff), towed decoys, helicopters (`Helos.cs`) too. |
| Friends vs foes | Team battles: side colours on the map, team placement (1 nm apart), `Duel.IsAlly`, team-mates' missiles ignored by our air defence (`Weapons.MaskAllies`). |
| Time | `Sync.cs`: time compression by agreement, pause. |
| Mission choice and conditions | `Match.cs`: host's map, conditions, difficulty sent to everyone. |

## What has to change

### 1. One authority for the AI (host)
All AI enemies run in the host's game only, like neutral traffic today. Clients get them as copies with AI off
(extend `Ambient` from neutrals to hostiles: same spawn list, state stream, host-decided hits on them). Clients'
weapons against AI vessels: as for neutrals, the host decides (the client's torpedo copy in the host's game hits the
real AI ship there). Effort: medium; the pattern exists.

### 2. The AI must see and hunt every player (the core problem)
In the host's game, each client is a puppet. The AI must detect it, track it and attack it as if it were the player.
Three ways, best first:

**A. "Whose turn" swap (recommended).** Each AI unit gets a current target: the host's own vessel or one of the
client puppets (whichever it hears best, sticky for a while so it doesn't flip every sweep). Around that unit's own
AI work (its sensor checks against "the player", its attack decisions, its weapon launches) the mod sets
`playervesselsonlevel[0]` to its target for the duration of the call and restores it right after: the same trick as
`Weapons.MaskAllies` (masking for the length of one call). The AI then uses all its senses (sonar, radar, MAD, ESM,
visual) and all its weapons against either player, unchanged.
- Risk: `SensorManager.FixedUpdate` runs the player's own sensing and the AI's in one method, so the swap has to sit
  on the inner AI calls (`CheckEnemyUnitSONAR/RADAR/MAD`, `CheckSingleSonar` with an AI listener, `VesselAI.FixedUpdate`,
  `CombatAI.*Attack*`, `Enemy_Torpedo.FireTorpedo`, `Enemy_Missile.LaunchMissile`, aircraft drops), not on the whole
  frame. Finding every entry point is the main work; anything missed makes the AI look at the host while hunting the
  client. *Guess:* 20-40 patch points.
- The puppet must look enough like a player vessel to the AI code (acoustics values, `playercontrolled` checks,
  depth/mast state for radar/ESM). The puppet already carries the player's noise; masts, depth, speed and active sonar
  are in the state message.
- The AI fleet logic (`CombatAI`) shares one picture per fleet (WarnFleet, hunter/killer assignment). With two
  targets it needs one picture per target (keep the game's code, run it per target with the swap).

**B. Stand-in decoy (the MOSS trick).** Represent each client to the AI as a decoy-like object at the client's
position, emitting the client's noise; the AI hunts it as it hunts a MOSS. No AI changes, quick prototype. Limits:
sonar only (decoys don't show on radar/ESM/MAD, so a surface ship or a sub at periscope depth is invisible except by
sound), the single track merges host and client, and the AI's "decoyed" logic may give up on it. Good for an
experiment, not for release.

**C. Rewrite the AI's targeting** (several tracks per unit, choose a target). Cleanest, but means re-implementing a
large, undocumented AI. Not recommended.

### 3. AI weapons have to reach the client
An AI torpedo fired at a client exists in the host's game. Under "target decides" the client's game must decide the
hit: send AI weapons to clients the way player weapons are sent (spawn + state stream, the client's game reports hits;
reuse `Weapons.cs` with the host's AI as firer). Same for AI missiles, guns, depth bombs, RBU, helicopter torpedoes,
sonobuoys and active pings (clients must hear the AI's pings and see its sonobuoys). Effort: medium-large, mostly
plumbing.

### 4. Players are allies
- Each player sees the other as a friendly contact (side colours, ID, no torpedo warnings for the partner's weapons,
  air defence ignores them: `MaskAllies` exists for team battles).
- Friendly fire: torpedoes already home on any vessel in their list, so a partner can be hit. Keep it (as in single
  player) or add a setting.
- Sharing contacts: arcade (shared picture, as planned for teams) or hardcore (each crew on its own). Same choice as
  team battles; same code.

### 5. Mission flow
- Both games load the same mission. The host's game spawns the AI; the client's spawns copies (no AI). Start
  positions: partners near the mission's player start (team placement exists).
- A player whose vessel sinks: spectator camera until the end (the game ends the mission when "the player" sinks, so
  the host's game must not end while the client fights on, and vice versa: needs a patch on the mission-end checks).
- Victory/defeat when all hostiles are gone or all players are lost; result line per player.
- Mission types: start with the single missions (hunt, escort, ambush); some missions script the player's own role
  (land attack, rescue) and may not make sense for two.

### 6. Aircraft
AI helicopters and patrol aircraft run on the host. Clients need copies (the remote-helicopter builder in `Helos.cs`
can show AI aircraft too) and their weapons/sonobuoys (point 3). Their hunting goes through the same "whose turn" swap
(point 2).

### 7. Limits
- The enemy list holds 15 vessels; puppets, ghosts and neutrals share it with the AI. Large missions plus two
  players plus decoy ghosts may not fit (*read*: the mod already budgets 15 = opponent + 5 ghosts + 9 neutrals).
- Performance: the host runs all AI; clients run copies only (cheap).
- Determinism is not needed (one authority), but latency matters for close AI torpedo attacks on a client (same as
  player-vs-player today, acceptable at LAN/VPN latency).

### 8. Campaign (later, if ever)
The campaign (`CampaignManager`, 114 reads of the single player) adds ports, repairs, the strategic map, saves. A
co-op campaign would need a shared save on the host and both players' vessels in the campaign state. Single missions
first.

## Suggested order (when we get there)
1. **Prototype B (stand-in decoy), one evening:** confirm the AI hunts a client by sound in the host's game. Cheap
   proof that the AI can be steered at a second target.
2. **Host-run hostiles visible to the client** (extend Ambient): client invulnerable, AI weapons not yet sent.
3. **Approach A (whose-turn swap) for sonar and torpedo attacks:** AI hunts and shoots at either sub.
4. **AI torpedoes to the client** (client decides hits). First real co-op test: two subs vs a small surface group.
5. Radar/ESM/MAD, missiles, guns, depth bombs, aircraft.
6. Mission flow (spectator, mission end, result), friendly contacts, shared picture option.
7. Ships as co-op players (surface work done for duels carries over).

## Decisions (Raf, 28 Nov)
- **Players:** up to 4 if possible, 2 if that is the limit. Design for 4: the "whose turn" swap picks among up to four
  targets per AI unit; the enemy list (15) must fit the AI plus up to three player puppets (fewer decoy ghosts per
  player in co-op, or none).
- **Contact picture:** a setting (shared / separate); separate is fine if only one. Same choice and code as team
  battles' arcade / hardcore.
- **Friendly fire: "smart".** On for weapons that hit vessels (torpedoes, shells, depth bombs: a stray torpedo can
  hit your partner, as in single player), off for air defence: no shooting down your partner's missiles or
  helicopters (`Weapons.MaskAllies` already does the missile part for team battles; partners' helicopters are not
  air targets, `Duel.IsAlly`).
- **A player sinks:** the mission goes on; the lost player spectates (free camera / follow the partner) until it ends.
  Mission end checks must count all players.
- **Missions:** custom missions first (DotMod's mission editor, `EditorMission` / `DotModEditorMenuController`);
  the stock single missions should then be easy. Check: how editor missions define the player's start and vessel
  (for extra start positions) and how they are loaded (the host sends the mission file or its name; both players need
  the same file, like the DotMod data check).

## Findings 6 Dec (start of the work; *read* in the game's code)

How the AI senses "the player", per sensor, and where a second target can be hooked in:

| Sensor / step | Where | Hook for a second target |
|---|---|---|
| Passive and active sonar (the AI hearing the player) | `SensorManager.SonarCheck()`: one loop over all enemies. Inside it, the player's sonar hearing enemy *i* and enemy *i* hearing the player are computed together; the player's noise is computed once before the loop. | **Hard.** Swapping the player for one enemy is impossible here without also moving the host's own sonar picture. Plan: after `SonarCheck`, for each AI unit, run the "AI hears a target" part again for each client with our own copy of the game's formula (target noise from `GetVesselNoiseLevel`, the same spreading/attenuation/layer/baffle terms, the unit's sensitivity), and write the unit's `SensorData` the same way the game does when a client is heard better than the host. |
| Radar | `CheckEnemyUnitRADAR(i, radarID, distance, size, sensordata, unitType, targetPosition)`: called per enemy | Easy: the target position and distance are arguments. Call it a second time per client. |
| MAD | `CheckEnemyUnitMAD(i, distance, sensordata, unitType, targetPosition)`: per enemy | Easy, as radar. |
| ESM (the player's mast seen by the AI) | `CycleThroughESM` → `CheckESMAtPosition` | Medium; later. |
| Torpedoes, sonobuoys, dipping sonar | `CheckSingleSonar(listener, contact, ..., sensordata, ...)`: from `VesselAI.CheckTorpedoes`, `CombatAI.GetSonobuoyData`, `Helicopter.CheckDippingSonar` | Sonobuoys/dipping: later, with aircraft. |
| Attacking | The AI attacks a *position* (`SensorData.lastKnownTargetPosition`, `CombatAI.BeginAttackOnPosition`, `CheckToAttackPlayer(Vessel)`). `VesselAI` caches the player in `playerVessel` (set in `Start`, used in `GetAttackType`, `CommenceAttack`). | If the track points at a client, most of the attack follows by itself. `playerVessel` must be swapped around `CommenceAttack`/`GetAttackType` (range, depth, weapon choice). |
| Fleet picture | `CombatAI` is one object for the whole AI side: `playerWasDetected`, hunter/killer, `WarnFleet`. | One shared picture is acceptable for a first test: the fleet hunts whoever was heard last. Per-target pictures later if needed. |
| AI torpedoes homing | `Torpedo.SetTorpedoTargetsList`: player + all non-sinking vessels in the enemy list (puppets are there). | Already works in the host's game; the hit on a client puppet must go to the client (step 4). |

**Change to the suggested order.** Prototype B (stand-in decoy) proves little: Raf's MOSS observation already shows the AI
follows whatever it hears. The real risk is whether the AI will detect, close and shoot at a vessel that is not the
player. Test that in **one game, no network**: a dev key in a stock single mission parks a second sub (AI off, its noise
as a normal sub) a few miles from the player, and the hooks above (sonar copy, radar/MAD second call, `playerVessel`
swap) let the AI hunt it. Success: the AI detects it, closes, fires, and its torpedoes home on it while the player
stays quiet. Then continue with step 2 (host-run hostiles on the client).

## Step 1 result (6 Dec, one game, `Coop.cs`, dev keys)

Test build: Ctrl+F4 makes a mission vessel the stand-in partner (AI off), Ctrl+F1 cycles normal / AI deaf to the player /
deaf + partner 25 dB louder. Mission "In the Presence of Wolves", player LA 17-19 kyd away.
- The second sonar pass works: the transpiler redirects all 37 player reads in `SonarCheck`; AI subs heard the stand-in
  (Juliett at 11.9 kyd, Whiskey at 6.0 kyd, with the +25 dB switch; a parked diesel at normal noise was not heard at 6 kyd).
- The AI took the partner's track, became KILLER and closed (Whiskey 6.0 -> 2.8 kyd in two minutes).
- The Whiskey fired three torpedoes with "the player" swapped to the partner (5.9, 4.0, 3.0 kyd). About 15 s after the
  last log line the stand-in Kilo was sinking or gone (the test stops when it is); the hit itself was not logged or watched.
- Not yet checked: the player's own picture during the second pass (no visible side effects seen), AI behaviour with
  both tracks live (deaf off), radar/MAD/ESM, aircraft.
Next: log hits on the partner, run with deaf off (track choice between two targets), then step 2.

## 6 Dec, later: per-read targeting, masking fix, and the 2-player design

### Change of method: no global swap any more
The first test swapped `playervesselsonlevel[0]` to the partner around whole AI updates. That leaked into the real
player's screen (Raf saw AI ping lines at an empty bearing: the line was drawn from the partner's bearing). A call-graph
walk from the AI's update methods (`research\cecil-reach.ps1`) found every place where game code inside the AI's update
reads "the player": about 20 methods. They split cleanly:
- **AI decisions** (where to attack, target depth, torpedo lead, attack type, line of sight, retreat): `VesselAI`
  CommenceAttack / ActionCheck / GetTorpedoToAttack / GetAttackType, `CombatAI` GetActualPositionToAttack /
  BeginAttackOnPosition / PlayerIsCombatWorthy / Retreat / CheckClearLOSToTarget, plus one read in `VesselAI.FixedUpdate`
  (last known target position) and two in `Enemy_Torpedo.FireTorpedo` (the target's speed for the lead). 25 reads.
- **The real player's feedback**: ping line and "range gating" icon (`VesselAI.FixedUpdate`), launch transient and its
  message (`FireTorpedo`, 5 reads), noisemaker message, event camera, voice choice, the torpedo's target list.
Now each decision read is redirected (transpiler) to `Coop.Target()`: the partner if the AI unit currently running acts
on the partner's track, else the player. Which unit is running is set by small prefixes (VesselAI.FixedUpdate,
Enemy_Torpedo.FixedUpdate, CombatAI methods with a vessel argument). The global player is never changed. The log at
start lists each patched method with "n of m player reads go to the unit's target", so a game update that moves code
shows up at once.

### Bug found: the partner masked itself
With no boost, a stand-in Kilo at 139 dB was not heard at 4 kyd, while the player (LA, 134 dB) was heard and attacked at
9.5 kyd from the same AI. Cause (read in `SonarCheck`): the game casts a ray from the listener towards "the player" and,
if it hits another vessel's masking collider, divides the signal by 3-4. The real player has no such collider; the
partner, a mission vessel, has one, so in its own pass it masked itself. Fixed: its masking collider is off during its
pass only (other vessels still mask it, and it still masks the player in the normal pass, as the game would).
Not yet re-tested in game (the screen-control card timed out).

### The 2-player game: design
Almost every piece exists already; co-op is a new combination.

| Piece | In the host's game | In the client's game | Built from |
|---|---|---|---|
| Mission | the chosen single mission with its own enemies (not rewritten to one enemy); helicopters/aircraft off at first | same enemy list, received from the host | `Duel.BeforeLoadLevel` (puppet block first), `Ambient.Assign` (append a host-rolled list) |
| The other player | puppet (AI off, driven by G_STATE) = `Coop.Partner` | puppet of the host, friendly | `Duel` puppets, team colours (`IsAlly`) |
| AI enemies | real, AI on; hunt both players with `Coop` | copies, AI off, follow the host's states (position, speed, damage, sinking) | `Ambient` (exactly its pattern, for hostiles) |
| AI hearing the client | second sonar pass (tested) | - | `Coop` |
| AI torpedoes | real; their hits on the client's puppet ignored here | copies; the client's game decides hits on its own sub | `Weapons` (firer runs the real torpedo, target decides): register AI launches as the host's "own" torpedoes |
| Client's torpedoes on AI | copy hits the real AI ship: host applies damage, tells the client it exploded | real torpedo; hits on AI copies ignored here | `Ambient.AllowHit` / `AfterTouch` / `G_AMB_HIT` |
| Host's torpedoes on AI | normal game | AI copy shows damage/sinking from state | `Ambient` |
| Mission end | when all AI enemies are gone, or both players are lost; the partner puppet must not count as an enemy | same rule, from the host's result | new: patch the mission-end checks |
| A player sinks | spectates until the end | | Raf's decision 28 Nov |

Order: (1) co-op engagement type in the window (host), mission with its enemies + partner puppet in both games, AI
copies on the client, no AI weapons sent yet (client invulnerable) - first two-copy test; (2) AI torpedoes to the
client; (3) client's torpedoes on AI ships; (4) mission end and result; (5) helicopters, aircraft, surface weapons.

### Other ways to build co-op (kept open, Raf 6 Dec)
- **A. Per-read targeting (current).** The game's AI, sensors and weapons stay as they are; we change only where each
  AI unit's decision code looks for "the player" and give each unit a second sonar track. Cost so far: one file, ~400
  lines, 37 + 25 redirected reads, two bugs found and fixed in one session. Risk: hidden reads we haven't met yet (other
  weapons, aircraft, DotMod's own AI code), and fleet-level logic that still has one picture (fine for 2, weaker for 4).
- **B. Stand-in decoy** (the MOSS trick): no AI changes, but sonar only and one merged track. A quick experiment at
  best; superseded by A.
- **C. Hand the AI unit to the hunted player's game.** Each AI unit runs in the game of the player it is hunting, where
  that player *is* the player, so no retargeting at all. But moving an AI unit's whole state (VesselAI, its SensorData,
  CombatAI's fleet roles, weapons in the air) between games mid-fight is hard, the two games' AI would each sense only
  its own player (a unit owned by the host could not hear the client), and a handover during an attack would look
  jumpy. Interesting for 4 players spread far apart; not first.
- **D. Our own AI for co-op.** Full control (several tracks, target choice, fleet tactics) and no hidden reads, but a
  re-write of the game's sub and ship AI: weeks to months, and it would play differently from single player.
- **E. Both games run the AI in lockstep.** Not workable: the game is not deterministic (Random, physics, frame rate).
Recommendation: keep A while it holds; C becomes worth a look if 4-player co-op hits limits of one shared fleet picture.

## 6 Dec, morning (Raf away, working on my own): network test results and co-op features

All tested with two copies on one PC (host MP, client MP2, ping ~20 ms), stock single missions "In the Presence of
Wolves" and "Stalking the Red Bear". Logs in the local `logs\coop-net-*` folders.

| Feature | State |
|---|---|
| Co-op vs AI engagement; host's mission enemies in both games; client shows them as copies | **works** (net-1..8) |
| AI hears both players, chooses a target per unit, attacks both | **works**: e.g. Juliett on the client (87 vs 44), Whiskey on the host (142 vs 93) |
| Target stickiness (keep target while heard; switch only if the other is twice as strong, 45 s apart) | in, less flip-flopping seen; not measured precisely |
| AI torpedoes reach the client; the client's game decides hits | **works**: Kilo's USET-80 homed on the client, "hit us", damage 114% sinking, reported to the host |
| Client's torpedoes on AI ships (host decides) | **works**: client's Mk 48 sank the Tango; client told "hit", Tango sinking in both games |
| Host's torpedoes on AI ships | normal game (one went for a whale) |
| Result: VICTORY when every enemy combat vessel is sunk, DEFEAT when both players are lost | VICTORY tested (dev key sinks), on both games; DEFEAT path written, see below |
| Host sinking: host's game keeps running the AI for the client | seen once: 2.5 min after the host sank, the client was still being hunted and hit |
| More enemies (half again / double: copies of the mission's combat vessels, max 12) | **works**: 2 -> 4, 3 -> 6, 5 -> 7 (whales not copied) |
| AI aggression (salvo +1/+2, weapons in water x1.5/x2) | **works** (log: salvo 3 -> 4, weapons 14 -> 21) |
| AI wire guidance (wired torpedoes follow the launcher's track) | written, **not seen working**: under DotMod the Zulu/Kilo/Sierra/Tango fire USET-80/SET-65, which are not wire-guided. Only TEST-71/71M/71MKE and UMGT-1 are; needs a mission with those boats |
| Overlay: partner class, bearing, range, damage; enemies afloat | **works** (screenshot logs\coop-screens) |
| Partner always on the map, identified, never "lost" | **works** on the host's map ("S1 Los Angeles", friendly blue) |
| Whales in a mission's enemy list | found and fixed: not counted as enemies, not copied |
| Wording: "AI torpedo", "Partner", "Enemy X is sinking" instead of opponent/neutral | in |

Known gaps (next):
- **Spectating** after your sub sinks (Raf 28 Nov: follow the partner). Today the sunk player sees their own wreck.
- The game itself never ends the mission (the partner's puppet counts as an enemy for it): the result shows in the
  overlay, players leave with Leave Combat.
- Aircraft, helicopters, surface ships' guns/missiles/RBU: not shared yet (mission helicopters/aircraft are off).
- The client's window does not show the host's co-op settings yet.
- Shared contacts (arcade picture): each crew still finds the enemy on its own sonar; only the partner is shared.

### Co-op campaign (exploration, read in the game's code; nothing built)
- A campaign encounter is a `LevelLoadData` like a single mission (`CampaignManager.PopulateLevelLoadData` fills
  `kmShipClasses`, behaviours, positions). The co-op path (host's enemy list sent with the match, puppet block +
  hostiles in both games) could therefore run on an encounter with little change: today `Duel.BeforeLoadLevel` only acts
  in single missions (`GameDataManager.missionMode`).
- After combat, `CampaignManager.EndCampaignCombat` deactivates the task force, writes the player's campaign data
  (`SetPlayerCampaignData`: damage, stores), awards prestige, autosaves, and returns to the strategic map. The host's
  campaign would carry on as in single player; the partner is a guest.
- **Proposed v0 ("wingman"):** the host plays the campaign as usual; the guest starts any single mission and waits; when
  the host enters an encounter, the guest's mission is rebuilt from it (same as single-mission co-op). The guest's sub is
  fresh each encounter (full stores, no damage), so nothing of the guest's needs saving. Risks: the puppet in the host's
  enemy list must not count in the campaign's tally (an "enemy escaped" or a kill credited wrongly), and encounters that
  start in port or with special scripts.
- **v1:** the guest's sub persists (damage, torpedoes used) in a small side file next to the host's save, keyed by the
  campaign; the guest gets the host's prestige/awards as a share.
- **v2 (big):** both players move on the strategic map (two task forces); not worth it before v0/v1 are played.
- Effort guess: v0 1-2 sessions incl. testing on the strategic map; v1 2-3 more.

### Co-op campaign prototype (6 Dec, late morning; on dev, off unless the host's engagement is Co-op vs AI)
- **Hook:** a co-op host's campaign encounter takes the co-op path (Duel.BeforeLoadLevel). The flag to use is
  `CampaignManager.isEncounter`: `GameDataManager.campaignMode` is false in an encounter (logged:
  "LoadLevel outside single missions: missionMode False, campaignMode False ... campaign encounter").
- **Tested once (NATO North Atlantic 1984, new campaign, test copies):** the host met 2 Victor I; the client, waiting in
  a single mission, was rebuilt with the same two Victors run by the host; partner puppets on both sides; overlay
  "Enemies afloat 2/2". So the encounter -> co-op path works.
- **Broken:** the map. A campaign encounter keeps its location in CampaignManager (mapNavigation, the strategic-map
  position), not in LevelLoadData: the match went out as "map 'mission 0' at 0,0" with no terrain, and the client's
  game then threw IndexOutOfRange every frame (PlayerFunctions.TowedArrayToggle, HUD button colours; likely a knock-on
  of the broken load). Next: send the campaign's combat map (CampaignManager.mapNavigation / GetCombatMapCoords and
  whatever SetupTerrain reads when !missionMode) after the host's own terrain setup, and apply it on the client.
- Test route (dev keys): host new campaign -> news screens -> orders -> Cast Off -> on the strategic map **hold** the
  left mouse button towards an enemy marker (left = flank, right = patrol speed; a click does nothing) -> "new sonar
  contact" = the encounter. DotMod's "Skip Mission" (Left Alt + Numpad /) gives new orders, not an encounter.
- Campaign saves are in `%USERPROFILE%\AppData\LocalLow\Killerfish Games\Cold Waters\savegame`, shared with the GOG
  install. NATO 1984 uses campaign002 (empty on this PC); no save was written in the tests (no autosave reached).
- **Update, 09:30: a full co-op campaign encounter works** (NATO North Atlantic 1984, new campaign): the host met
  2 Victor I/II; the client, waiting in a single mission, loaded the same encounter on the campaign's map (the match
  now carries the combat coordinates, elevation map and navigation map: `..._bathymetry` -> `..._navmap`; the client
  keeps its own date when the host's is empty); both fought; a Victor II's TEST-71M was steered on the wire ("waypoint
  moved 5387 yd"); VICTORY on both; the host left combat (the partner no longer blocks it: MissionManager.HaveContact
  sees the puppet slots as BIOLOGIC), got a clean after-action report (only the two Victors, 48,680 experience) and was
  back on the strategic map. No save file was written in these tests (the shared savegame folder is unchanged).
- Still open for campaign co-op: the client has to start a single mission again for every encounter; the client's sub
  is fresh each time (v0 by design); only the host's campaign progresses; the navigation map name is derived, not read
  from campaign_data.txt; untested with surface groups, ports, special missions.

### 6 Dec, mid-morning: helicopters, salvo spread (logs coop-net-23..25)
- **Helicopters go for the partner** (mission 5 "Beating the Odds", client moved next to the Kirov group, host 10 kyd
  away): host log "AI helicopter goes for the partner" (x2), both helicopters shown airborne on the client. They did not
  drop before the client was sunk (by the Sierra's USET-80, a host-run AI torpedo hitting the client: "AI torpedo #1 hit
  us", damage 133%), so helicopter drops on the client are still unseen.
- **Spectating after real sinking** confirmed again: the sunk client's camera followed the host's Sturgeon.
- **Salvo spread (new, Aggressive/Relentless only).** Read in `Enemy_Torpedo.FireTorpedo`: every torpedo of a salvo
  gets the same waypoint (a lead point from the target's position, heading and speed, 80% of the way); the only variety
  is the search pattern (straight/snake/left). Now the host fans a launcher's follow-on torpedoes at the same target
  (within 45 s): 0, +a, -a, +2a, -2a, ... with a = atan(600 yd / range to the lead point), 3-12 deg. Wire-guided
  torpedoes keep their place in the fan when the wire steers them. Seen once: "Kirov fans shot 2 of its salvo +3.9 deg
  (599 yd off the lead point at 8799 yd)". A third shot 6 s later was not fanned; the reason is now logged
  ("shot not fanned (...)").
- Note on the Kirov: most of its weapons are Metel rockets carrying AT-2 / USET-80 payloads (missile path, not fanned).
  With Aggressive it put 12 weapons in the water in 75 s and sank the host with an AT-2 payload. Heavy for a 2-sub
  team; worth watching when picking missions for co-op.
- Dev key Ctrl+Shift+F1 (move near the nearest enemy) skipped nothing and twice picked a humpback whale; it now skips
  non-combatants.

### 6 Dec, 09:50: interface: the partner's torpedoes (log coop-net-27)
- Before: the partner's torpedo copy was an enemy weapon in our game: enemy colour, icon only while our sonar heard it,
  and a "launch transient" sonar report for a friendly launch. Also, the enemy-weapon colour (navyColors[1]: noisemakers,
  knuckles, wakes, towed decoys) was set to the partner's side, i.e. friendly blue for the AI's own noisemakers.
- Now (co-op only): the partner's torpedoes are drawn in our own torpedo colour (torpedoColors[0], set once in
  Torpedo.InitialiseTorpedo, read), always on the map (postfix on TacticalMap.RecordTorpedoPositions, which otherwise
  hides an unheard enemy torpedo each check), and the launch gives the message "Partner fired Mark 48 Mod 4 (#1)" instead
  of a launch transient report. The enemy-weapon colour is the hostiles' side colour (log "Opponent colour on the map:
  WP red" on both games).
- Tested: client fired a Mk 48 away from the host; on the host's map it showed at once in the own-torpedo colour with
  its track and stayed for 40 s+; the message appeared. A partner torpedo homing on us still gives the game's "torpedo
  in the water" warning (not changed; not tested).

### 6 Dec, 10:20: co-op campaign v1: the guest's sub carries over (logs coop-campaign-9..11)
- **What:** in a co-op campaign encounter the guest (client) keeps its sub's state in `BepInEx\cwmp-coop-guest.txt`
  (written every 10 s: class, torpedoes aboard incl. tubes, VLS, tube states, noisemakers, towed decoys, hull damage
  points). At the next encounter of the same campaign it is restored where the game restores a campaign player's sub
  (transpiler: `PlayerFunctions.InitialiseWeapons`, at the `GetPlayerCampaignData` branch, read). The host adds a campaign
  block to the match: its save name + commander, its torpedoes + noisemakers at the start of the encounter, time played.
- **Fresh sub when:** another campaign; another class; the guest's last sub was lost (sinking is saved); the host loaded
  an earlier save; the host's stores went up since the last encounter (a port visit: resupplied and repaired).
- **Between encounters the crew reloads:** a tube saved empty or still draining after a shot (weaponInTube -100; the
  drain timer is not saved) gets its default weapon from the spare stock. The totals don't change (currentTorpsOnBoard
  counts the tubes too: "Mk 48 10 (3)" = 13).
- **Tested (NATO 1984, new campaign each run, two encounters per run):** first encounter "fresh Los Angeles (first
  encounter)"; client fired; next encounter "your Los Angeles as you left it" with Mk 48 "10 (3)", 25/26 aboard; later
  "2 tube(s) reloaded between encounters", all four tubes loaded, "8 (4)", 24/26, and the reloaded tube fired.
- **Not kept (v1):** flooding, broken subsystems, damage decals; the hull damage points are restored but untested with
  real damage. A restarted campaign with the same save name counts as the same campaign. The guest still starts a
  single mission for every encounter. Campaign saves untouched in all runs (folder checked).
- **Bug found and fixed (all modes):** when a player left a match that went on, their torpedo copies in the other games
  stayed frozen where they were, for good. The host's game then said "weapons nearby" and kept Leave Combat away. Now
  their copies are removed when they leave ("1 weapon copy from CptRed removed (they left the mission)"), and the host
  could leave combat.

### 6 Dec, 10:25: stress test (log coop-stress-1)
Mission 5, Enemies "Twice as many" (8 hostiles: Kashin, Kirov, Krivak I/Kresta, Sierra, doubled), AI "Relentless" (salvo
3 -> 5, weapons in play 13 -> 26). Both games: 32 fps average (as in every other test on this PC with two copies), no
stalls over 0.5 s after the load, ping 35-46 ms, 0 resent messages, 0 Unity errors. The Kirov group put 10 weapons in
the water in 100 s and sank the host 2 min after it was moved 5 kyd from a Kashin. Balance note: Relentless against a
surface group with Metel rockets is very hard for two subs; "Aggressive" is the better default for surface-group
missions.

### 6 Dec, 10:30: helicopter test again (log coop-net-28)
Time compression (both agreed), client moved 5 kyd from a Kresta II, host far off: "AI helicopter goes for the partner"
again, but the client was sunk 70 s later by a Kirov Metel's AT-2 payload ("AI torpedo #3 (AT-2) from Kirov ... HIT our
partner"). That is the first rocket-delivered AI torpedo seen hitting the client. Helicopter drops on the client remain
unseen: near a Kirov group the client doesn't live long enough. They use the same path as rocket payloads (launcher -2
instead of the ship's index), which now works.

### 6 Dec, 10:45: guest campaign save: broken systems and flooding (logs coop-campaign-12, 13)
- The guest save now also keeps flooding per compartment and destroyed systems, the way the campaign itself does
  (CampaignManager.SetPlayerCampaignData / GetPlayerCampaignData, read): destroyed = repair timer 10000; restored with
  `KnockoutSubsystem(name, true)`; TUBES only via its timer, destroyed tubes carry status -200 and are never reloaded.
- Found in testing: knocked out in `InitialiseWeapons`, the system came back working before the fight (something resets
  damage control after that point; the hull damage points do stay). Systems and flooding are now restored at
  battlestations (2 s after the HUD is up), and the guest file isn't written before that.
- Tested with a new dev key, Ctrl+Shift+F12 (+20% hull damage, knocks out the next working system): encounter 1 "knocked
  out BOWSONAR"; next encounter "hull damage 40%, out of action: BOWSONAR", at battlestations "damage carried over",
  damage control showed Bow Sonar out and Hull 60%, and the next dev knockout went to TOWED (so Bow Sonar stayed out).
  Flooding: carried the same way, untested (no flooding in the tests). Damage decals: not carried.

### 6 Dec, afternoon: fixes from Raf's test, and enemy teams, start options, commanders
**Fixes from Raf's first co-op session (LA host, Permit client; log coop-raf-1):**
- The client's copies of AI torpedoes ran the launch-transient check from the host's puppet: the client's crew called
  every Krivak/Kresta launch "launch transient from S1 Los Angeles", with the LA's bearing. Now from the launcher.
- Co-op placement used a random heading (both subs started with their backs to the enemy): now towards the enemy's
  centre +-30 deg, partner abeam.
- The AI never heard the partner (8 units, a 137 dB partner 2 kyd behind the player: every track "-"). Cause: each unit's
  partner snapshot of SensorData also froze the unit's equipment (passive/active sonar, towed array, sonobuoys,
  waypoints) at its first check. The equipment now follows the live data on every swap. Seen after: "Kirov: signal
  you 13.6, partner 13.4", then "Kirov now acts on the partner's track" (log coop-hearing-1).

**Enemy teams (read: CombatAI.BeginAttackOnPosition, AssignNewHunter, AssignNewHunterKillers).** The game fights with one
hunter-killer team: a surface ship that begins an attack becomes the KILLER, every other surface ship goes back to
DEFENDER (takingAction 2, converging on the attack position), and the nearest DEFENDER with an active sonar becomes its
HUNTER. Sub attackers don't reset anyone. With two players this meant a ship starting on the partner called off the
attack on the player and back. Option "Enemy teams: one per player" (default): around BeginAttackOnPosition the host
snapshots KILLER/HUNTER units and restores those whose target is the other player; if the game's new hunter was one of
them, another is picked. Log coop-teams-2: "Kirov [7] stays KILLER on the partner while Kanin [11] attacks the player",
both teams firing at once, no errors.

**Start options (host).** Start range: as the mission / 5 / 10 / 20 nm from the enemy's centre (13 bearings either side
of the mission's own approach, first with 600 ft of water). Start spacing: 1 or 4 nm (partner moved to the other side
if the seabed there is under 300 ft). Seen: "start 10 nm from the enemy's centre (was 9.2 nm), seabed 2014 ft", partner
8.1 kyd abeam.

**Commanders (CoopCommanders.cs).** "Mixed" (default): each hostile combat unit gets bold / steady / cautious at random
when first seen. Bold reads its contact x1.6 in CheckToAttackPlayer (attacks sooner) and a shot adds 0.6x the game's
reload time; cautious x0.6 and 1.4x, and SwitchToActiveSonar is refused unless it is the KILLER or HUNTER. Log
coop-commanders-1: "bold 1, steady 2, cautious 3; reloads faster 1, slower 2; pings held back 8; team keeps 9".
Untested for feel: whether players notice the difference. Ideas not built: a "wolfpack" sub commander that waits for a
partner unit before firing, commanders that use noisemakers earlier, and showing the client the host's new options.

### 6 Dec, late afternoon: cautious subs creep, reckless commanders (Raf's ideas; logs coop-commanders-2..7)
- **Cautious subs** stay at telegraph 2 (a fifth of top speed; telegraph 1 = stop, 6 = full, engine = (t-1)/5 of top
  speed, read in CombatAI.AIAdjustTelegraph) until they are in the fight (KILLER/HUNTER, attacking, or a torpedo after
  them). The sub AI writes telegraphValue directly too (VesselAI.SubmarineAI, SubmarineAI_EM), so a host tick checks
  every second as well as the AIAdjustTelegraph prefix. Seen: Victor III at 6 kt t2; "sub speed capped 4".
- **Reckless** (4% of units; dev key Ctrl+Shift+F5): eagerness x3, reload x0.5, VesselAI.CheckTorpedoes / EvadeTorpedo
  and CombatAI.Retreat skipped (no evasion, no noisemakers, no retreat), telegraph 6 once it holds a track. To charge it
  is kept on takingAction 1 (VesselAI.FixedUpdate steers that at sensordata.lastKnownTargetPosition) as KILLER for 2 min
  after its last contact, and while it hears its target the last known position is the target itself (the game steers
  an attacker at an attack position off the target; within 5 units it does the same). Seen: Kirov t6, speed 8 -> 11 kt,
  bow 110 -> 89 deg off its target in 90 s, then both subs were sunk by the group: big ships charge slowly. Not seen: a
  charge to close range, or torpedoes switching to us from a reckless ship.
- **Why ships "turn their back" (Raf's screenshot):** in that test the top group never had a track on either sub
  (signal 0, DEFENDER, action 0): they followed the formation's zig-zag legs. A unit with a sub in its baffles hears 300
  less (SensorManager.SonarCheck: CheckIfIsInBaffles -> -300); a Kashin DEFENDER sat stern-on, deaf (-307), for minutes.
  The test line now shows each unit's speed, telegraph and "bow N deg off its target". Idea not built: once the fleet is
  alerted, escorts turn to clear their baffles / face the last attack position.

### 6 Dec, 17:00: escorts face the threat (logs coop-escorts-1, coop-escorts-2)
Read in VesselAI.FixedUpdate: takingAction 2 steers the ship's STERN to actionPosition (LookAt + 180), and
CombatAI.BeginAttackOnPosition gives every surface ship but the attacker action 2 with actionPosition = the attack
position. So by design the escorts turn away from the sub, and the sub sits in their baffles (-300): the "turning their
back" Raf saw. Option Escorts (default "face the threat", host tick in CoopCommanders.Escort): a surface ship in action
2, with a sonar, not actDefensively, not KILLER/HUNTER and not a cautious commander, gets action 5 instead (bow to
listenPosition; the game completes it there or when actionTimeToFinish runs out): a point up to 3000 yd towards the
attack position, telegraph 3, 60-120 s; at most once per 30 s per ship (new attacks keep setting action 2).
Test (mission 5 x2, commanders "As the game"): 14 turns in 2 min; the Kirov [7], Kresta I [8] and Sierra had no track
before, and within 15-30 s every one of the 8 enemies held both subs. Big ships turn slowly (bows came from ~70 to
50-65 deg off in the first 30 s). Balance: the enemy finds you much better; "turn away" gives the game's old behaviour.

### 6 Dec, 17:30: identification speed and the ID book (Raf's test)
- **Fast identification.** The game identifies a contact by itself when timeTrackingContact x signalFromContacts beats a
  random 500-900 (SensorManager.CalculatePlayerTMA, read); tracking time grows every check while the contact counts as
  detected (SensorManager.FixedUpdate). A contact shared by the partner counts as detected on our side, so our time grew
  and the roll ran with our own signal even below the detection threshold: our crew identified contacts it couldn't hear,
  on top of the partner's identification that the data link shares by design. Now (prefix on ContactIdentified) our crew
  identifies only contacts our own sonar holds; the partner's identification still comes over (shared contacts on).
  Identification is still faster than single player: two crews, and the nearer one usually wins.
- **ID book.** The duel code built the book from the puppets' classes; in co-op the puppet is the partner, so the book
  held the partner's side (25 NATO subs on a Whiskey/Zulu mission). Now built from the enemy's classes (their side's subs,
  their ships, plus whale pages). Untested in a game yet.
