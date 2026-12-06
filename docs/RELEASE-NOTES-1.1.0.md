# Cold Waters MP 1.1.0

New engagement types, high-value targets, host damage rules and a tidier multiplayer window. Also, one serious bug fixed. All players need 1.1.0: older versions are refused at connect.

**How to get it** (close the game first; your settings are kept):
- **Already have the mod, with JSGME:** disable ColdWatersMP in JSGME, delete `MODS\ColdWatersMP`, extract `ColdWatersMP-1.1.0.zip` into `MODS`, enable it again.
- **Already have the mod, without JSGME:** download `ColdWatersMP-Setup-1.1.0.zip`, extract it and double-click `Install.cmd`. Or copy the contents of the `ColdWatersMP` folder from the other zip over your Cold Waters folder.
- **New here:** download `ColdWatersMP-Setup-1.1.0.zip`, extract it and double-click `Install.cmd`. It installs DotMod too if you don't have it.

## New since 1.0.0

**Battles**
- **Scatter:** every vessel on its own at a random spot and heading, team-mates too. The range setting is the distance to the nearest other vessel.
- **Breakout (experimental):** one team must get a vessel into an escape zone, drawn as a circle on everyone's map; the other team starts in between to stop it. The host sets the escape distance (in kyd, or km with the metric option).
- **High-value targets:** the host can mark one player per team. If that vessel is sunk or leaves, its team loses. Each side is told the class of the other side's target, not which contact it is. In Breakout only the breaking-out team's high-value target can escape.
- Result line in a 1v1 when the opponent leaves: "the opponent left the match", whether they disconnect, leave combat or abandon ship. It used to say "is sinking", or nothing at all. A player who leaves after the match is decided no longer changes the result.

**Damage rules (host settings, both on by default)**
- **Three torpedo hits sink any sub:** a torpedo hit on a submarine, from a tube, a ship, a helicopter or a rocket, does at least 34% of its hull. The game's own damage for a light torpedo on a big sub is often under 20%. On Elite difficulty it is two hits. Heavier hits keep their own damage.
- **Second chance:** DotMod lets an undamaged player ship survive one sinking hit at 90-99% damage. The host can now switch that off.

**Multiplayer window (Ctrl+F6)**
- Tabs: Connect, Players, Map, Battle, Rules; clients see the host's choices on a "Host's match" tab. Rows that don't apply are hidden, and short notes explain the settings.
- Starting range as a slider with two knobs.
- The window says when the host's settings lock in: when the host accepts their vessel.
- **Your name** on the Players tab: type it, click Set, and it changes for everyone.

**Decoys**
- The other players' view of a tagged decoy: its propellers turn, and the camera zooms in as close as on a real torpedo.

**Stability and bug reports**
- A vessel that gets an invalid position (seen once: a sub sinking at crush depth made another player's game lag badly) is put back; a sinking one that keeps breaking is hidden.
- Torpedoes of a player who disconnected are removed instead of standing still in the water.
- A mid-duel reconnect needs a second press.
- **Save logs** on the Connect tab copies both log files into one folder and opens it. The last 5 sessions are kept in `BepInEx\cwmp-logs`, so a restart no longer loses them.
- The log now includes errors from the game itself, frame stalls, a performance line every minute (frame rate, ping, resent messages) and your PC's CPU, GPU, RAM and screen settings. Nothing personal.

**And** a seasonal touch until 6 January, with a switch on the Connect tab.

## Downloads

SHA-256 of both zips and of `ColdWatersMP.dll` are listed on the release page.
