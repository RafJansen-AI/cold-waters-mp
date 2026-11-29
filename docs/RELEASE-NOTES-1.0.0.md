# Cold Waters MP 1.0.0

Surface ships, helicopters and team battles of up to 4v4. Both (all) players need 1.0.0: older versions are refused at connect.

## New since 0.2.0-beta.1

**Surface ships**
- Every DotMod player ship can join a battle, against subs or other ships. The other players see it as the ship it is (its AI twin), with its real noise.
- Naval guns, RBU and depth-charge mortars, ASROC and other rocket-delivered torpedoes, anti-ship missiles.
- Air defence decided by the defender: CIWS, SAMs and chaff against incoming missiles; the attacker sees the defender's CIWS fire and the shoot-down.
- Towed decoys (Nixie): pull torpedoes in the firer's game too; a torpedo the decoy destroys is destroyed for everyone; the decoy's position is synced; steady, smaller map icon. Handling the decoy outside its speed range now gives a readable message.
- A ship's MOSS works as in single player (a quiet decoy); a sub's MOSS or Korund is still a ghost sub.

**Helicopters**
- Other players see your helicopter, and SAMs and CIWS can shoot it down (no more DotMod error screen when that happens).
- Helicopters with a dipping sonar hover at their waypoint, dip low, lower the cable and build their own solution from the game's own sonar sums (scaled by the difficulty's TMA rate). The other side gets the game's dipping icon while the cable is down.
- The enemy helicopter shows on your map only with your radar mast up, as in single player. Clicking a helicopter's map icon takes the camera to it.
- A helicopter that dropped a weapon rearms on deck in 20 minutes (game time), with an update every 5 minutes; two-helicopter ships keep separate timers.

**Battles**
- Team battles up to 4v4 (8 players), with team-mates' missiles and helicopters never engaged by your air defence.
- Engagement types: Meeting, Ambush, Pursuit and Barrier, with a sketch in the host window; the host picks which team sails in formation.
- Result line counts every weapon: torpedoes and missiles, hits, shells, mortar rounds, SAMs, shoot-downs, decoy kills, helicopters.

**Sensors**
- A player's sub on radar by its masts, with DotMod's own odds (the ones the AI uses against you); ESM hears a sub only with its radar mast up.
- Radar, visual and ESM contacts drop when the target dives or slips away (a ship used to hold a dived sub at 95%).
- The map no longer shows another player's true position through their trail or towed decoy when your solution doesn't support it.

**Interface**
- Vessel picker on the selection screen: search, nation and sub/ship filters.
- The multiplayer window scrolls when it is taller than the screen.
- Leaner log: the periodic diagnostics are off unless `VerboseLog = true` under `[Debug]` in `cwmp.cfg`.

## Downloads

| File | SHA-256 |
|---|---|
| `ColdWatersMP-1.0.0.zip` (JSGME) | (filled in at release) |
| `ColdWatersMP-Setup-1.0.0.zip` (setup) | (filled in at release) |
| `ColdWatersMP.dll` | (filled in at release) |
