# Co-op against the AI: how to play (development builds only)

Two players on one side against a mission's own enemies. Not in a release yet; this describes the `dev` branch
(6 Dec 2026). Design and test notes: `COOP.md`.

## Starting
1. Connect as for a duel (host and client, same version).
2. Host: multiplayer window (Ctrl+F6), **Battle** tab, **Engagement: Co-op vs AI**. Set the co-op options (below).
3. Both: start any single mission and pick a vessel. The client's mission is rebuilt from the host's: same map,
   conditions and enemies.
4. Both click **All hands man battlestations**. You start about a mile apart, near the mission's start point.

## Host's options (Battle tab)
| Option | Choices | What it does |
|---|---|---|
| Enemies | As the mission / Half as many again / Twice as many | Extra copies of the mission's combat vessels (whales are not copied), at most 12 in all. |
| AI aggression | As the difficulty / Aggressive (default) / Relentless | +1 / +2 torpedoes per salvo; 1.5x / 2x as many enemy weapons in the water at once; a launcher's follow-on torpedoes are fanned about 600 yd apart around its aim point instead of all running down the same line. |
| Start range | As the mission (default) / Close 5 nm / Medium 10 nm / Long 20 nm | Where you start, measured from the middle of the enemy force (deep water is searched around the mission's own approach). You always start facing the enemy. |
| Start spacing | Together 1 nm (default) / Apart 4 nm | How far your partner starts from you, abeam. |
| Enemy teams | one per player (default) / one | The game attacks with one hunter-killer team for the whole fleet: a ship that starts on one of you calls off the attack on the other. One per player: each of you can have a killer and a hunter at the same time. |
| Escorts | face the threat (default) / turn away | When an attack starts the game turns every other surface ship away from it, so their sterns (and deaf baffles) point at you. Face the threat: escorts with a sonar turn towards the attack and close up to 3,000 yd at 40% speed, listening, for a minute or two. Ships that act defensively and cautious commanders still turn away. This makes the enemy much better at finding you. |
| Commanders | Mixed (default) / As the game | Mixed: each enemy unit gets a commander at random. Bold (32%): starts an attack on a weak contact, reloads 40% faster. Steady (32%): as the game. Cautious (32%): waits for a firm contact, reloads 40% slower, keeps its active sonar off unless it leads the attack; a cautious sub creeps (a fifth of its top speed) until the fight starts. Reckless (4%): attacks on almost any contact, reloads twice as fast, goes to full speed and steers straight at you once it hears you (and keeps coming for 2 min after losing you), ignores incoming torpedoes and never retreats. You learn which is which by how they fight. |
| Wire guidance | on (default) / off | Enemy wire-guided torpedoes (TEST-71 family, UMGT-1) follow their launcher's track of you until they lock on. Most Soviet diesel boats carry straight runners, so this only matters against some nuclear boats. |

## In the mission
- **Your partner** is always on your map (identified, friendly blue), even when your sonar can't hear them.
- **Shared contacts:** an enemy your partner's sonar holds also shows on your map, with their solution quality.
- **Top line (compact overlay):** your partner's class, bearing, range and damage; how many enemies are still afloat.
- **The enemy hunts both of you.** Each enemy ship goes for whoever it hears better and sticks with that target unless
  the other becomes much louder. Enemy torpedoes, shells, mortar rounds and missiles reach both players.
- **Friendly fire is on** for weapons that hit vessels (a stray torpedo can hit your partner).
- **If your sub sinks**, after 10 seconds your camera follows your partner until the match ends.
- **Result:** VICTORY when every enemy combat vessel is sunk, DEFEAT when both subs are lost. It shows in the top line
  and as a message. The game itself does not close the mission: use Esc, Leave Combat.

## Also in
- **Enemy helicopters** take part: the host runs them, you see them on the map, they go for the nearer of the two subs
  (kept for a minute), and their torpedoes and depth bombs reach both players.
- The client's window shows the host's co-op options (Host's match tab).
- Leave Combat works with your partner close by; the after-action report lists only the enemy.

## Not yet
- Enemy patrol aircraft (missions are loaded without them).
- Campaign beyond the prototype below.
- Three or four players in one co-op match.

## Dev keys (cwmp.cfg DevKeys = true; testing only)
| Key | Effect |
|---|---|
| Ctrl+Shift+F1 | Move your sub 5 kyd from the nearest enemy |
| Ctrl+Shift+F2 | Host: sink the nearest enemy |
| Ctrl+Shift+F3 | Show every vessel on the map (the game's debug view) |
| Ctrl+Shift+F11 | Sink your own sub |
| Ctrl+Shift+F12 | Damage your own sub: +20% hull, one more system out of action (campaign carry-over tests) |
| Ctrl+Shift+F5 | Host, Mixed commanders: the nearest enemy that holds a track (else the nearest) becomes reckless |
| Ctrl+F4 / Ctrl+Shift+F4 / Ctrl+F1 | One-game test without a second player: a mission vessel becomes a stand-in partner / put it beside you / AI deaf to you |

## Campaign (prototype)
The host plays a campaign; the partner joins each encounter as a guest. Step-by-step test guide: `COOP-CAMPAIGN-TESTING.md`.
1. Host: Engagement **Co-op vs AI** (Battle tab), then start or load a campaign as usual.
2. Partner: start any single mission, pick a vessel and wait at its briefing ("waiting for the host").
3. When the host's sub meets the enemy on the strategic map (hold the left mouse button to sail at flank speed towards
   a spot; right button = patrol speed), the encounter loads in both games: same map, same enemies.
4. Fight it out; Leave Combat ends it for the host, whose campaign carries on (after-action report, experience).
5. For the next encounter the partner starts a single mission again. The partner's sub is fresh each time; only the
   host's campaign is saved.

### Campaign: the guest's sub carries over (dev, 6 Dec)
The guest's sub keeps its torpedoes, countermeasures and hull damage from one encounter to the next (file
`BepInEx\cwmp-coop-guest.txt`; delete it for a fresh sub). Empty tubes are reloaded from stores between encounters.
The guest gets a fresh sub when the host has been in port (the host's stores went up), when the guest's last sub was
lost, when the guest picks another class, or in another campaign. Broken systems and flooding are kept too (systems come back out of action at battlestations); hull decals are not.
