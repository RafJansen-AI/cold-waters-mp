# Testing the co-op campaign (development builds)

A step-by-step test of the co-op campaign prototype: the host plays a campaign, the partner joins each encounter as a
guest. Works with two copies of the game on one PC (host and client connected on 127.0.0.1) or with two PCs. Both games
need the same development build of the mod. How to play and the options: `COOP-PLAYING.md`. Design and test notes:
`COOP.md`.

## Before you start: back up the campaign saves
Every copy of the game on a PC (test copies included) writes its campaign saves to the same folder as your normal
install, `%USERPROFILE%\AppData\LocalLow\Killerfish Games\Cold Waters\savegame`. Back it up first (pick your own
backup folder):

```powershell
Copy-Item "$env:USERPROFILE\AppData\LocalLow\Killerfish Games\Cold Waters\savegame" "D:\Backup\savegame-before-coop-test-$(Get-Date -Format yyyyMMdd-HHmm)" -Recurse
```

Use a campaign you are not playing for real, so its save slot is free (NATO 1984, North Atlantic, is what we tested).

## 1. Set up (host)
1. Start both games; connect as for a duel (host and client, same version).
2. Host: multiplayer window (Ctrl+F6), **Battle** tab, **Engagement: Co-op vs AI**.
3. For a first run keep it simple: Enemies as the mission, AI aggression Aggressive, Start range as the mission, Escorts
   face the threat, Commanders Mixed.

## 2. Client waits
- Single Mission, any mission, pick a sub, Accept, Accept. Stop at the briefing ("waiting for the host").
- Pick **the same class every time** (another class gives a fresh sub; that is a test of its own, below).

## 3. Host starts the campaign
1. Campaign, NATO 1984, new campaign.
2. News: Continue; orders: Continue; **Cast Off**.
3. On the strategic map, **hold** the left mouse button towards an enemy marker or patrol area (left = flank speed,
   right = patrol speed; a click does nothing) until "new sonar contact": that is the encounter.
4. The encounter loads in **both** games: same map, same enemies; the top line shows "Enemies afloat N/N".

## 4. Fight
- Both: **All hands man battlestations**. Both may press F9 for time compression (it starts when both have asked).
- At the end (VICTORY, or your sub sunk): Esc, **Leave Combat**. The host gets the after-action report (enemy ships
  only) and is back on the strategic map.

## 5. Next encounter (the carry-over test)
1. Client: leave the mission, start a single mission again (same class), wait at the briefing.
2. Host: sail to the next contact.
3. When the encounter loads the client gets a message like "your Sturgeon as you left it: N weapons aboard (tubes
   included), ..., hull damage X%, out of action: ...".
4. Check on the client: torpedo and countermeasure counts as you left them, empty tubes reloaded from stores, same
   hull damage, and at battlestations the broken systems still out in the Damage Control panel.

## What to try (in rough order)
| Test | How | Expected |
|---|---|---|
| Basic carry-over | Fire a few torpedoes in encounter 1 | Fewer weapons aboard in encounter 2 |
| Damage carry-over | Client: Ctrl+Shift+F12 (dev key: +20% hull, one more system out) | Same hull %, same system still out next time |
| Flooding (untested so far) | Take a real hit that floods | Flooding still there in the next encounter |
| Fresh sub after a loss | Client: Ctrl+Shift+F11 (sink your own sub) | Next encounter: a fresh sub ("last sub was lost") |
| Fresh sub after port | Host sails into port and restocks | Client gets a fresh sub ("host stores went up") |
| Fresh sub, other class | Client picks another class | Fresh sub |
| AI options in a campaign | Watch enemy teams, escorts, commanders | As in single missions |
| Surface groups, special missions | Whatever the campaign gives | Not tested yet: report what happens |

Dev keys need `DevKeys = true` in `BepInEx\config\cwmp.cfg`. Two more that save time: host Ctrl+Shift+F2 sinks the
nearest enemy; Ctrl+Shift+F1 moves your sub away from the nearest enemy.

## Known limits
- The client starts a single mission by hand for every encounter.
- Only the host's campaign progresses. The client's sub is kept in `BepInEx\cwmp-coop-guest.txt` in the client's game
  folder; delete it for a fresh start.
- Hull damage decals are not carried over.
- A restarted campaign under the same save name counts as the same campaign for the client.

## Afterwards
1. Save both games' logs: the multiplayer window's **Save logs** button, or copy `BepInEx\LogOutput.log` from each game.
2. Remove the test campaign: delete it from the campaign menu, or put the backup back. With **every** copy of the game
   closed (this replaces the whole savegame folder with the backup):

```powershell
$b = "D:\Backup\savegame-before-coop-test-YYYYMMDD-HHMM"   # the folder you made above
$s = "$env:USERPROFILE\AppData\LocalLow\Killerfish Games\Cold Waters\savegame"
Remove-Item $s -Recurse -Force; Copy-Item $b $s -Recurse
```

If something goes wrong, note the time and keep the logs: the mod's lines carry the time ("CWMP hh:mm:ss").
