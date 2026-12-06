// Cold Waters MP - BepInEx entry point, config and debug overlay. C# 5 / .NET 3.5.
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace ColdWatersMP
{
    [BepInPlugin("cwmp", "Cold Waters MP", PluginVersionNumber)]
    public class CwmpPlugin : BaseUnityPlugin
    {
        public static string ModHash = "";
        public static bool DevKeysOn;
        bool _confirmDisconnect;
        float _confirmReconnectUntil = -1f;
        float _ctrlSince = -1f; // when Ctrl went down (realtime), to spot a Ctrl the game thinks is still held // mid-duel Reconnect / Ctrl+F12 needs a second press within 3 s
        public const string PluginVersion = "1.1.1-dev";   // shown to players and compared at connect
        public const string PluginVersionNumber = "1.1.1";    // BepInEx needs a plain version number

        ConfigEntry<string> _role, _hostAddress, _playerName, _fakeHash;
        ConfigEntry<bool> _verbose;
        ConfigEntry<int> _port;
        ConfigEntry<string> _password;
        ConfigEntry<bool> _autoStart, _devKeys;
        ConfigEntry<float> _rangeMin, _rangeMax;
        ConfigEntry<bool> _windowed;
        ConfigEntry<float> _teleportNm;
        Session _session;
        int _overlayMode; // 0 full, 1 compact, 2 off
        bool _showSettings;
        ConfigEntry<int> _overlayCfg;
        ConfigEntry<int> _cond, _weather, _sea, _layer, _duct, _time, _ambient;
        ConfigEntry<bool> _pauseBoth, _allowTC;
        ConfigEntry<bool> _reducedVis, _secondChance, _threeHits;
        ConfigEntry<int> _breakoutDist;
        ConfigEntry<int> _coopEnemies, _coopAggression; ConfigEntry<bool> _coopWire, _coopShared, _coopTeams, _coopEscorts; ConfigEntry<int> _coopRange, _coopSpacing, _coopCommanders;
        ConfigEntry<bool> _holidayHat;
        ConfigEntry<int> _traffic, _engagement, _ambushFormation;
        GUIStyle _letterStyle;
        Rect _settingsRect = new Rect(540, 10, 470, 520);
        Vector2 _settingsScroll;
        const float SettingsWidth = 470f;
        float _settingsContentH;
        readonly List<string> _logLines = new List<string>();

        void Awake()
        {
            _role = Config.Bind("Network", "Role", "Host", "Host or Client");
            _hostAddress = Config.Bind("Network", "HostAddress", "127.0.0.1", "Host IP or name (client only)");
            _port = Config.Bind("Network", "Port", 7777, "UDP port");
            _password = Config.Bind("Network", "SessionPassword", "", "Optional: both players type the same password, or the host refuses the join");
            _autoStart = Config.Bind("Network", "AutoStart", false, "Host/join automatically at startup with the last role (otherwise use the MULTIPLAYER button)");
            _playerName = Config.Bind("Player", "Name", "Player", "Shown to your opponent");
            _devKeys = Config.Bind("Debug", "DevKeys", false, "Testing only: Ctrl+F7 teleport, Ctrl+F11 test chat, full overlay and FakeDllHash. Off in normal play (the teleport is a cheat).");
            DevKeysOn = _devKeys.Value;
            HudSelfTest.Mode = Config.Bind("Debug", "HudSelfTest", 0, "Testing only (needs DevKeys): at the main menu run BuildHUD with alternating HUD files and log the helm toolbars. 0 off, 1 fix off, 2 fix on").Value;
            Ambient.ForceWhales =Config.Bind("Debug", "ForceWhales", false, "Testing only (needs DevKeys): every duel with traffic on gets whales").Value && _devKeys.Value;
            int slots = Config.Bind("Debug", "GhostSlots", 5, "Testing only (needs DevKeys): decoy ghost slots per duel (5 normally; more tests the game's ship cap)").Value;
            if (_devKeys.Value && slots >= 1 && slots <= 40) Ghosts.Slots = slots;
            int split = Config.Bind("Debug", "TrackSplit", 0, "Testing only (needs DevKeys): a new contact next to a tracked one: 0 coin flip, 1 always swap identities, 2 never").Value;
            Tracks.SplitMode = _devKeys.Value ? split : 0;
            _verbose = Config.Bind("Debug", "VerboseLog", false, "Testing: write the periodic diagnostic lines to the log (sonar and tracks every 10 s, dipping, towed decoys, shells). Off in normal play; events and errors are always logged.");
            Duel.Verbose = _verbose.Value;
            _fakeHash = Config.Bind("Debug", "FakeDllHash", "", "Testing only (needs DevKeys): pretend Assembly-CSharp.dll has this hash");
            _rangeMin = Config.Bind("Duel", "RangeMinNm", 4f, "Host: shortest starting distance (the actual one is random in the band)");
            _rangeMax = Config.Bind("Duel", "RangeMaxNm", 9f, "Host: longest starting distance");
            _teleportNm = Config.Bind("Debug", "TeleportNm", 1.5f, "Testing: F7 jumps your sub this far off the opponent's bow");
            _cond = Config.Bind("Match", "Conditions", 0, "Host: 0 = as the mission says, 1 = random (same for both), 2 = custom below");
            _weather = Config.Bind("Match", "Weather", 0, "Host, custom: weather index (0 = clear ...)");
            _sea = Config.Bind("Match", "SeaState", 2, "Host, custom: sea state index");
            _layer = Config.Bind("Match", "Layer", 0, "Host, custom: 0 = random, 1..6 = none .. strongest");
            _duct = Config.Bind("Match", "Duct", 0, "Host, custom: 0 = random, 1..6 = none .. strongest");
            _time = Config.Bind("Match", "Time", 0, "Host, custom: 0 random, 1 dawn, 2 day, 3 dusk, 4 night");
            _ambient = Config.Bind("Match", "AmbientNoise", 0, "Host, custom: 0 = from sea state and weather, 1..10 = fixed 65..110 dB");
            _pauseBoth = Config.Bind("Match", "PauseBoth", false, "Host: true = the Esc menu pauses both games; false = no pausing");
            _allowTC = Config.Bind("Match", "TimeCompression", true, "Host: allow time compression when both players ask for it");
            _reducedVis = Config.Bind("Match", "ReducedVisibility", true, "Host: DotMod Reduced Visibility (denser underwater fog) for both players; false = clear water");
            _secondChance = Config.Bind("Match", "SecondChance", true, "Host: DotMod second chance for player ships (under 3% damage, a sinking hit leaves 90-99% instead); false = a big enough hit sinks it");
            _holidayHat = Config.Bind("Display", "HolidayHat", true, "Holiday decorations for the Knox and Permit from 1 December to 6 January");
            Holiday.Enabled = _holidayHat.Value;
            _breakoutDist = Config.Bind("Duel", "BreakoutDistance", 3, "Host, Breakout: escape zone distance in kyd (km with the metric option): 0 = test (3), 1..5 = 20, 30, 40, 60, 80");
            _threeHits = Config.Bind("Match", "ThreeHitsSinkSub", true, "Host: a torpedo hit on a sub does at least 34% of its hull, so three hits sink any sub (Elite difficulty: 51%, two hits); false = the game's damage (warhead / 4)");
            _traffic = Config.Bind("Match", "NeutralTraffic", 1, "Host: neutral traffic (merchants, fishing boats, whales): 0 off, 1 random, 2 low, 3 medium, 4 high");
            _engagement = Config.Bind("Match", "Engagement", 0, "Host: 0 = meeting (the sides start off each other's bow), 1 = ambush (one side in formation, the other on its flanks), 2 = pursuit (the other side astern of it), 3 = barrier (the other side in a line across its course ahead), 4 = scatter, 5 = breakout, 6 = co-op vs AI (both players against the mission's enemies)");
            _ambushFormation = Config.Bind("Match", "AmbushFormation", 0, "Host, ambush/pursuit/barrier: which team sails in formation: 0 = team A, 1 = team B");
            _coopEnemies = Config.Bind("Match", "CoopEnemies", 0, "Host, co-op vs AI: 0 = the mission's enemies, 1 = half as many again, 2 = twice as many (at most 12)");
            _coopAggression = Config.Bind("Match", "CoopAggression", 1, "Host, co-op vs AI: 0 = as the difficulty, 1 = aggressive (+1 torpedo per salvo, 50% more weapons in the water), 2 = relentless (+2, twice as many)");
            _coopWire = Config.Bind("Match", "CoopWireGuidance", true, "Host, co-op vs AI: AI torpedoes on the wire are steered to the launcher's current track until their seeker locks on");
            _coopShared = Config.Bind("Match", "CoopSharedContacts", true, "Host, co-op vs AI: enemies either player's sonar holds show on both maps (false: each crew finds its own)");
            _coopRange = Config.Bind("Match", "CoopStartRange", 0, "Host, co-op vs AI: 0 = start where the mission puts you, 1/2/3 = about 5/10/20 nm from the enemy's centre");
            _coopSpacing = Config.Bind("Match", "CoopSpacing", 0, "Host, co-op vs AI: 0 = the two subs start 1 nm apart, 1 = 4 nm apart");
            _coopTeams = Config.Bind("Match", "CoopTeams", true, "Host, co-op vs AI: the enemy may run a hunter-killer team against each player (false: one team for the whole fleet, as the game does)");
            _coopCommanders = Config.Bind("Match", "CoopCommanders", 1, "Host, co-op vs AI: 0 = every enemy unit fights as the game makes it, 1 = mixed commanders (bold, steady or cautious, at random per unit)");
            _coopEscorts = Config.Bind("Match", "CoopEscorts", true, "Host, co-op vs AI: when an attack starts, enemy escorts with a sonar turn to face it and listen (false: they turn away from it, as the game does)");
            LoadMatchSettings();
            _overlayCfg = Config.Bind("Display", "Overlay", 1, "0 = full (testing), 1 = compact one-liner, 2 = off. Ctrl+F9 cycles.");
            Duel.RangeMinNm = _rangeMin.Value; Duel.RangeMaxNm = _rangeMax.Value;
            _overlayMode = Mathf.Clamp(_overlayCfg.Value, _devKeys.Value ? 0 : 1, 2);
            _windowed = Config.Bind("Display", "ForceWindowed1280x720", false, "Testing only: force a 1280x720 window. Don't change the window size afterwards: the game keeps the HUD layout of the size it first had.");
            // Keep simulating and networking while the window is not focused (two copies on one PC, Alt+Tab).
            Application.runInBackground = true;
            Diagnostics.Init(Log);

            Dictionary<string, string> fp = new Dictionary<string, string>();
            string dll = Path.Combine(Paths.ManagedPath, "Assembly-CSharp.dll");
            fp["Assembly-CSharp.dll"] = (!_devKeys.Value || string.IsNullOrEmpty(_fakeHash.Value)) ? Fingerprint.HashFile(dll) : _fakeHash.Value;
            Log("Fingerprint Assembly-CSharp.dll = " + fp["Assembly-CSharp.dll"]);
            // The mod itself: two different builds (or a changed copy) are refused at connect.
            try { ModHash = Fingerprint.HashFile(typeof(CwmpPlugin).Assembly.Location); fp["ColdWatersMP.dll"] = ModHash; Log("ColdWatersMP.dll SHA-256 " + ModHash); }
            catch (System.Exception ex) { Log("Could not hash the mod DLL: " + ex.Message); }
            // Game data that changes combat: both players must have the same (edited weapons.txt etc. are refused).
            try
            {
                foreach (string root in Directory.GetDirectories(Application.streamingAssetsPath))
                {
                    string top = Path.GetFileName(root);
                    foreach (string sub in new string[] { "weapons", "vessels", "sensors", "aircraft", "environment" })
                        if (Directory.Exists(Path.Combine(root, sub))) fp[top + "/" + sub] = Fingerprint.HashFolder(Path.Combine(root, sub));
                    foreach (string file in new string[] { "config.txt", "subsystems.txt" })
                        if (File.Exists(Path.Combine(root, file))) fp[top + "/" + file] = Fingerprint.HashFile(Path.Combine(root, file));
                }
                Log("Fingerprinted " + (fp.Count - 1) + " game data sets");
                if (fp["Assembly-CSharp.dll"] == DataCheck.DotModDllSha)
                {
                    Fingerprint.LocalDeviations = DataCheck.Deviations(Path.Combine(Application.streamingAssetsPath, "dotmod"));
                    if (Fingerprint.LocalDeviations.Count == 0) Log("DotMod data: all files match DotMod v0.4c");
                    else Log("DotMod data differs from DotMod v0.4c in " + Fingerprint.LocalDeviations.Count + " file(s): " + string.Join(", ", Fingerprint.LocalDeviations.ToArray())
                        + ". Players with different files can't play each other. Fix: in JSGME disable and enable DotMod (its installer only updates MODS\\DotMod).");
                }
            }
            catch (System.Exception ex) { Log("Game data fingerprint failed: " + ex.Message); }

            _session = new Session(new UdpTransport(), _playerName.Value, PluginVersion, fp, Log);
            Duel.Init(_session, Log, 6f);
            MenuTab.OpenWindow = delegate { _showSettings = true; };
            new Harmony("cwmp").PatchAll(typeof(CwmpPlugin).Assembly);
            Log("Harmony patches applied");
            if (_autoStart.Value) StartSession();
            Log("Cold Waters MP " + PluginVersion + " loaded. Ctrl+F5: tag contact as decoy, Ctrl+F6: multiplayer window, Ctrl+F8: start a held mission, Ctrl+F9: overlay, Ctrl+F12: reconnect" + (_devKeys.Value ? ". DEV KEYS ON: Ctrl+F7 teleport, Ctrl+F11 test chat, Ctrl+F3 render probe, Ctrl+F2 render test steps" : ""));
        }

        void Start()
        {
            if (_windowed.Value) Screen.SetResolution(1280, 720, false);
        }

        void StartSession()
        {
            try
            {
                _session.Password = (_password.Value ?? "").Trim();
                if (_role.Value.Trim().ToLowerInvariant() == "client")
                {
                    // "host" or "host:port" (tunnels such as playit.gg give their own port). One colon only, so IPv6 isn't split.
                    string a = (_hostAddress.Value ?? "").Trim(); int port = _port.Value;
                    int c = a.LastIndexOf(':'), p;
                    if (c > 0 && a.IndexOf(':') == c && int.TryParse(a.Substring(c + 1), out p) && p > 0 && p < 65536) { port = p; a = a.Substring(0, c); }
                    _session.Join(a, port);
                }
                else _session.Host(_port.Value);
            }
            catch (System.Exception ex) { Log("Session start failed: " + ex.Message); }
        }

        /// <summary>Reconnect (button or Ctrl+F12). Mid-duel it drops every player out of the match and nobody can rejoin
        /// that mission (1v2 on 29 Nov: the host pressed it after sinking and both others were cut off), so it needs a
        /// second press within 3 s.</summary>
        void RequestReconnect(bool key)
        {
            // Say what asked for it (1v2, 29 Nov: an unexplained host reconnect mid-match). A Ctrl held for many seconds
            // is likely "stuck": Unity misses the key release when the window loses focus, and a plain F12 then counts.
            string src = key ? "Ctrl+F12" : "the Reconnect button";
            if (key && _ctrlSince >= 0f)
            {
                float held = Time.realtimeSinceStartup - _ctrlSince;
                src += ", Ctrl held for " + held.ToString("F1") + " s" + (held > 10f ? " (possibly stuck)" : "");
            }
            Log("Reconnect requested by " + src + (Duel.InDuel ? " during a match" : ""));
            bool live = Duel.InDuel && _session.State == SessionState.Ready;
            if (live && Time.realtimeSinceStartup >= _confirmReconnectUntil)
            {
                _confirmReconnectUntil = Time.realtimeSinceStartup + 3f;
                string what = (key ? "Press Ctrl+F12 again" : "Click Reconnect again") + " within 3 s to reconnect: "
                    + (_session.IsHost ? "as host this drops every player out of the match" : "this drops you out of the match") + ", and nobody can rejoin it";
                Log(what);
                try { PlayerFunctions pf = UIFunctions.globaluifunctions.playerfunctions; pf.PlayerMessage(what, pf.messageLogColors["Helm"], "CWMP"); }
                catch (System.Exception) { }
                return;
            }
            _confirmReconnectUntil = -1f;
            _session.Leave(); StartSession();
        }

        void Update()
        {
            HudSelfTest.Tick();
            // All mod keys are Ctrl + F-key: the plain F-keys belong to the game (F6 signature, F7 stores, F8 damage,
            // F9 time compression, F10 hide HUD, F11 stop time compression).
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (!ctrl) _ctrlSince = -1f; else if (_ctrlSince < 0f) _ctrlSince = Time.realtimeSinceStartup;
            if (ctrl)
            {
                if (Input.GetKeyDown(KeyCode.F9)) { _overlayMode = (_overlayMode + 1) % 3; if (!_devKeys.Value && _overlayMode == 0) _overlayMode = 1; _overlayCfg.Value = _overlayMode; }
                if (Input.GetKeyDown(KeyCode.F6)) _showSettings = !_showSettings;
                if (Input.GetKeyDown(KeyCode.F12))
                {
                    if (_devKeys.Value && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) { try { CoopGuest.DevDamageSelf(); } catch (System.Exception ex) { Log("~Dev damage failed: " + ex.Message); } }
                    else RequestReconnect(true);
                }
                if (_devKeys.Value && Input.GetKeyDown(KeyCode.F7)) Duel.DebugTeleportNearOpponent(_teleportNm.Value);
                if (_devKeys.Value && Input.GetKeyDown(KeyCode.F3)) { if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) Coop.ToggleTruth(); else RenderProbe.Start(); } // dev: watch the render state for 20 s
                if (_devKeys.Value && Input.GetKeyDown(KeyCode.F2)) { if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) Coop.DevSinkNearest(); else RenderProbe.NextStep(); } // dev: switch render candidates off one at a time
                if (Input.GetKeyDown(KeyCode.F5)) { if (_devKeys.Value && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) CoopCommanders.DevRecklessNearest(); else Ghosts.ToggleMarkCurrent(); } // tag the selected contact as DECOY (dev, with Shift: nearest enemy reckless)
                if (Input.GetKeyDown(KeyCode.F8)) { Duel.ReleaseHeldLoad("Ctrl+F8 pressed"); Duel.ReleaseStations("Ctrl+F8 pressed"); }
                if (_devKeys.Value && Input.GetKeyDown(KeyCode.F10))
                {
                    PlayerInfo me = _session.Players.Find(p => p.Id == _session.MyId);
                    if (me != null) { Log("~Ctrl+F10: switching own team"); _session.PickTeam(me.Id, 1 - me.Team); }
                }
                if (_devKeys.Value && Input.GetKeyDown(KeyCode.F4)) { if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) Coop.PartnerBeside(); else Coop.CycleStandIn(); } // dev: co-op test, a mission vessel becomes the partner
                if (_devKeys.Value && Input.GetKeyDown(KeyCode.F1)) { if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) Coop.MoveNear(); else Coop.ToggleDeaf(); } // dev: co-op test, AI ignores the player
                if (_devKeys.Value && Input.GetKeyDown(KeyCode.F11)) { if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) Coop.DevSinkSelf(); else _session.SendChat("ping from " + _playerName.Value + " at " + Time.realtimeSinceStartup.ToString("F1") + "s"); }
            }
            try { _session.Update(); }
            catch (System.Exception ex) { Log("Session error: " + ex); }
            try { Duel.Update(); }
            catch (System.Exception ex) { Log("Duel error: " + ex); }
            try { SnowFix(); } catch (System.Exception) { }
            try { RenderProbe.Tick(); } catch (System.Exception) { }
            try { Match.HoldVisibility(); } catch (System.Exception) { }
            try { Diagnostics.Tick(_session); } catch (System.Exception) { }
            try { Coop.Tick(); } catch (System.Exception) { }
        }

        void OnApplicationQuit() { Diagnostics.BackupSession(); }

        /// <summary>After the game's own Update (sinking, movement) and before the next physics step: vessels with an
        /// invalid position are put back (or, sinking, hidden).</summary>
        void LateUpdate()
        {
            try { NanGuard.LateUpdate(); }
            catch (System.Exception ex) { if (!_nanGuardFailed) { _nanGuardFailed = true; Log("~NaN guard failed: " + ex.Message); } }
        }
        static bool _nanGuardFailed;

        /// <summary>The game switches snow on in GetEnvironment, then CreateEnvironment switches it off again and
        /// nothing turns it back on (rain has that code, snow doesn't). Show it above water with the map closed.</summary>
        static void SnowFix()
        {
            if (UIFunctions.globaluifunctions == null) return;
            LevelLoadManager llm = UIFunctions.globaluifunctions.levelloadmanager;
            if (llm == null || llm.snow == null) return;
            bool want = GameDataManager.HUDActive && LevelLoadManager.isSnowing && !ManualCameraZoom.underwater && !llm.tacticalmap.background.activeSelf;
            if (llm.snow.activeSelf != want) llm.snow.SetActive(want);
        }

        void OnDestroy() { if (_session != null) _session.Leave(); }

        void LoadMatchSettings()
        {
            Match.Conditions = (Match.CondMode)Mathf.Clamp(_cond.Value, 0, 2);
            Match.Weather = _weather.Value; Match.SeaState = _sea.Value; Match.Layer = _layer.Value;
            Match.Duct = _duct.Value; Match.TimeChoice = _time.Value; Match.AmbientChoice = Mathf.Clamp(_ambient.Value, 0, Match.AmbientChoices);
            Match.HostPauseBoth = _pauseBoth.Value; Match.HostAllowTC = _allowTC.Value; Match.HostReducedVisibility = _reducedVis.Value; Match.HostSecondChance = _secondChance.Value; Match.HostThreeHits = _threeHits.Value;
            Ambient.HostLevel = (Ambient.Level)Mathf.Clamp(_traffic.Value, 0, 4);
            Duel.Engagement = Mathf.Clamp(_engagement.Value, 0, Duel.EngagementNames.Length - 1);
            Duel.AmbushFormation = Mathf.Clamp(_ambushFormation.Value, 0, 1);
            Breakout.DistanceChoice = Mathf.Clamp(_breakoutDist.Value, 0, Breakout.Choices - 1);
            CoopSettings.EnemyMore = Mathf.Clamp(_coopEnemies.Value, 0, 2); CoopSettings.Aggression = Mathf.Clamp(_coopAggression.Value, 0, 2); CoopSettings.WireGuide = _coopWire.Value; CoopContacts.Shared = _coopShared.Value; CoopSettings.StartRange = Mathf.Clamp(_coopRange.Value, 0, 3); CoopSettings.Spacing = Mathf.Clamp(_coopSpacing.Value, 0, 1); CoopSettings.Teams = _coopTeams.Value; CoopCommanders.Mode = Mathf.Clamp(_coopCommanders.Value, 0, 1); CoopSettings.Escorts = _coopEscorts.Value;
        }

        void SaveMatchSettings()
        {
            _cond.Value = (int)Match.Conditions; _weather.Value = Match.Weather; _sea.Value = Match.SeaState;
            _layer.Value = Match.Layer; _duct.Value = Match.Duct; _time.Value = Match.TimeChoice; _ambient.Value = Match.AmbientChoice;
            _rangeMin.Value = Duel.RangeMinNm; _rangeMax.Value = Duel.RangeMaxNm;
            _pauseBoth.Value = Match.HostPauseBoth; _allowTC.Value = Match.HostAllowTC; _reducedVis.Value = Match.HostReducedVisibility; _secondChance.Value = Match.HostSecondChance; _threeHits.Value = Match.HostThreeHits;
            _traffic.Value = (int)Ambient.HostLevel;
            _engagement.Value = Duel.Engagement; _ambushFormation.Value = Duel.AmbushFormation; _breakoutDist.Value = Breakout.DistanceChoice;
            _coopEnemies.Value = CoopSettings.EnemyMore; _coopAggression.Value = CoopSettings.Aggression; _coopWire.Value = CoopSettings.WireGuide; _coopShared.Value = CoopContacts.Shared; _coopRange.Value = CoopSettings.StartRange; _coopSpacing.Value = CoopSettings.Spacing; _coopTeams.Value = CoopSettings.Teams; _coopCommanders.Value = CoopCommanders.Mode; _coopEscorts.Value = CoopSettings.Escorts;
        }

        /// <summary>One "&lt; value &gt;" row; returns the new index.</summary>
        static int Stepper(string label, int value, int count, string text)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(110));
            if (GUILayout.Button("<", GUILayout.Width(28))) value = (value - 1 + count) % count;
            GUILayout.Label(text, GUILayout.Width(200));
            if (GUILayout.Button(">", GUILayout.Width(28))) value = (value + 1) % count;
            GUILayout.EndHorizontal();
            return value;
        }

        static string _ownAddresses;
        /// <summary>This PC's IPv4 addresses (LAN and VPN adapters), looked up once.</summary>
        static string OwnAddresses()
        {
            if (_ownAddresses != null) return _ownAddresses;
            List<string> list = new List<string>();
            try
            {
                foreach (System.Net.IPAddress a in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
                    if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a)
                        && !a.ToString().StartsWith("169.254.")) list.Add(a.ToString()); // 169.254: Windows' fallback address, unreachable
            }
            catch (System.Exception) { }
            _ownAddresses = list.Count > 0 ? string.Join(", ", list.ToArray()) : "unknown (see your VPN tool)";
            return _ownAddresses;
        }

        /// <summary>Connection part of the multiplayer window: role, address, name, connect.</summary>
        void ConnectionSection()
        {
            bool connected = _session.State == SessionState.Ready;
            bool host = _role.Value.Trim().ToLowerInvariant() != "client";
            GUILayout.BeginHorizontal();
            GUILayout.Label("I am the", GUILayout.Width(110));
            if (GUILayout.Button(host ? "[ Host ]" : "Host", GUILayout.Width(100)) && !host) { _role.Value = "Host"; host = true; }
            if (GUILayout.Button(!host ? "[ Client ]" : "Client", GUILayout.Width(100)) && host) { _role.Value = "Client"; host = false; }
            GUILayout.EndHorizontal();
            if (!host)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Host address", GUILayout.Width(110));
                _hostAddress.Value = GUILayout.TextField(_hostAddress.Value, 64, GUILayout.Width(200));
                GUILayout.EndHorizontal();
                GUILayout.Label("The host's address, optionally with :port (LAN, VPN or tunnel address). The host sees it in this window.");
            }
            else GUILayout.Label("Your addresses (give one to the client): " + OwnAddresses());
            GUILayout.BeginHorizontal();
            GUILayout.Label("Password", GUILayout.Width(110));
            _password.Value = GUILayout.PasswordField(_password.Value ?? "", '*', 32, GUILayout.Width(200));
            _session.Password = (_password.Value ?? "").Trim(); // takes effect for the next join, also while hosting
            GUILayout.Label("optional, the same on both sides");
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            SessionState stateAtLayout = _session.State; // fixed for this GUI event: the buttons below may change it
            if (stateAtLayout == SessionState.Idle || !Duel.InDuel) _confirmDisconnect = _confirmDisconnect && stateAtLayout != SessionState.Idle && Duel.InDuel;
            string rl = connected ? (Time.realtimeSinceStartup < _confirmReconnectUntil ? "Sure? Ends the match" : "Reconnect") : (host ? "Start hosting" : "Join");
            if (GUILayout.Button(rl, GUILayout.Width(150))) RequestReconnect(false);
            string dl = _confirmDisconnect ? "Sure? Ends the duel" : (_session.IsHost ? "Stop hosting" : "Disconnect");
            if (stateAtLayout != SessionState.Idle && GUILayout.Button(dl, GUILayout.Width(150)))
            {
                if (Duel.InDuel && !_confirmDisconnect) _confirmDisconnect = true; // mid-duel: second click
                else
                {
                    _confirmDisconnect = false;
                    _session.Leave(); // tells the other side, which sees "Disconnected (Peer left)"
                    Log("Connection closed by you" + (Duel.InDuel ? ". Leave the mission through Esc." : ""));
                }
            }
            if (GUILayout.Button("Close", GUILayout.Width(100))) { _showSettings = false; _confirmDisconnect = false; }
            GUILayout.EndHorizontal();
            if (Holiday.Season)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Holiday cheer?", GUILayout.Width(110));
                if (GUILayout.Button(Holiday.Enabled ? "Yes, hats on" : "Bah, humbug", GUILayout.Width(150)))
                {
                    _holidayHat.Value = !Holiday.Enabled;
                    Holiday.SetEnabled(_holidayHat.Value);
                    Log(Holiday.Enabled ? "Holiday cheer: decorations on" : "Holiday cheer: bah, humbug (no decorations)");
                }
                GUILayout.EndHorizontal();
                Note("Holiday decorations for the Knox and Permit until 6 January, on your screen only.");
            }
            GUILayout.Label("To play: both connect here, then Single Mission. Pick any mission and your sub or ship; the host's map, conditions and difficulty are used.");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Bug report?", GUILayout.Width(110));
            if (GUILayout.Button("Save logs", GUILayout.Width(150)))
            {
                try { Diagnostics.SaveForReport(); }
                catch (System.Exception ex) { Log("Saving the logs failed: " + ex.Message); }
            }
            GUILayout.EndHorizontal();
            Note("Copies both log files into one folder and opens it: send that folder's files. The last 5 sessions are also kept in BepInEx\\cwmp-logs.");
            GUILayout.Label("Mod " + PluginVersion + (ModHash.Length >= 16 ? ", DLL SHA-256 " + ModHash.Substring(0, 16) + "... (compare with the release page)" : ""));
        }

        /// <summary>The players in the session by team. Everyone can switch their own team; the host can move anyone.</summary>
        void PlayersSection()
        {
            // your name: used at the next connect, and sent at once while connected (Raf, 4 Dec)
            GUILayout.BeginHorizontal();
            GUILayout.Label("Your name", GUILayout.Width(110));
            _nameEdit = GUILayout.TextField(_nameEdit ?? _playerName.Value, 24, GUILayout.Width(180));
            bool changed = Session.CleanName(_nameEdit) != Session.CleanName(_playerName.Value);
            if (GUILayout.Button(changed ? "Set" : "set", GUILayout.Width(50)) && changed)
            {
                _playerName.Value = Session.CleanName(_nameEdit); _nameEdit = _playerName.Value;
                _session.Rename(_playerName.Value);
                Log("Your name is now " + _playerName.Value);
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            if (_session.PlayerCount == 0) { GUILayout.Label("Nobody connected yet: start hosting or join on the Connect tab."); return; }
            GUILayout.Label("Players (" + _session.PlayerCount + " of " + Session.MaxPlayers + "):");
            for (int team = 0; team < 2; team++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(team == 0 ? "Team A" : "Team B", GUILayout.Width(60));
                GUILayout.BeginVertical();
                bool any = false;
                foreach (PlayerInfo p in _session.Players.ToArray())
                {
                    if (p.Team != team) continue;
                    any = true;
                    GUILayout.BeginHorizontal();
                    string who = p.Name + (p.Id == 0 ? " (host)" : "") + (p.Id == _session.MyId ? " (you)" : "")
                               + (p.Id != 0 && _session.IsHost ? "  " + p.RttMs.ToString("F0") + " ms" : "");
                    if (Duel.IsHvt(p.Id) || (_session.IsHost && Duel.LobbyHvt.Contains(p.Id))) who += "  [HVT]";
                    GUILayout.Label(who, GUILayout.Width(200));
                    if ((p.Id == _session.MyId || _session.IsHost) && GUILayout.Button(team == 0 ? "to B" : "to A", GUILayout.Width(50)))
                    {
                        Log("~Team button: " + p.Name + " to " + (team == 0 ? "B" : "A"));
                        _session.PickTeam(p.Id, 1 - team);
                    }
                    if (_session.IsHost && GUILayout.Button(Duel.LobbyHvt.Contains(p.Id) ? "no HVT" : "HVT", GUILayout.Width(62)))
                        Duel.ToggleLobbyHvt(p.Id, p.Team);
                    GUILayout.EndHorizontal();
                }
                if (!any) GUILayout.Label("-");
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }
            if (_session.IsHost) Note("HVT (high-value target, one per team): if it is sunk or its player leaves, its team loses. In Breakout only the breaking-out team's HVT can escape. Each side is told the other's HVT class at the start, not which contact it is.");
            if (_session.PlayerCount > 2)
                GUILayout.Label("Battle (test): every other vessel is a contact, teammates too (nothing is shared). Two teams fight it out; with everyone on one team, it is every sub for itself.");
        }

        /// <summary>The window's content scrolls inside a window no taller than the screen (Raf, 29 Nov: with three players
        /// and the engagement sketch it no longer fitted).</summary>
        void SettingsWindow(int id)
        {
            float max = Mathf.Max(200f, Screen.height - _settingsRect.y - 50f);
            float h = _settingsContentH > 0f ? Mathf.Min(max, _settingsContentH + 6f) : max;
            _settingsScroll = GUILayout.BeginScrollView(_settingsScroll, false, false, GUILayout.Height(h), GUILayout.Width(SettingsWidth - 12f));
            GUILayout.BeginVertical(GUILayout.Width(SettingsWidth - 40f));
            SettingsBody();
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) _settingsContentH = GUILayoutUtility.GetLastRect().height;
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        // ---------- window body: a header (status, DotMod warning), then tabs (Raf, 4 Dec: one long column was hard to oversee) ----------
        static int _tab;
        string _nameEdit;
        static bool _showDeviations, _showSketch = true;
        static readonly string[] HostTabs = { "Connect", "Players", "Map", "Battle", "Rules" };
        static readonly string[] ClientTabs = { "Connect", "Players", "Host's match" };

        void SettingsBody()
        {
            GUILayout.Label("Status: " + _session.Status + (_session.Transport.IsConnected ? "  (" + _session.Transport.RttMs.ToString("F0") + " ms)" : ""));
            if (Fingerprint.LocalDeviations.Count > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Your DotMod data differs from DotMod v0.4c in " + Fingerprint.LocalDeviations.Count + " file(s).");
                if (GUILayout.Button(_showDeviations ? "hide" : "details", GUILayout.Width(70))) _showDeviations = !_showDeviations;
                GUILayout.EndHorizontal();
                if (_showDeviations)
                {
                    int n = Mathf.Min(10, Fingerprint.LocalDeviations.Count);
                    for (int i = 0; i < n; i++) GUILayout.Label("   " + Fingerprint.LocalDeviations[i]);
                    if (Fingerprint.LocalDeviations.Count > n) GUILayout.Label("   ... and " + (Fingerprint.LocalDeviations.Count - n) + " more (full list in the log)");
                    GUILayout.Label("In JSGME, disable and enable DotMod to restore it.");
                }
            }
            // before hosting starts, the role picked on the Connect tab decides (so the host can set up the match first)
            bool host = _session.State == SessionState.Idle ? _role.Value.Trim().ToLowerInvariant() != "client" : _session.IsHost;
            string[] names = (string[])(host ? HostTabs : ClientTabs).Clone();
            if (_session.PlayerCount > 0) names[1] = "Players (" + _session.PlayerCount + ")";
            if (_tab >= names.Length) _tab = 0;
            _tab = GUILayout.Toolbar(_tab, names);
            GUILayout.Space(6);

            int before = MatchKey();
            float rangeBefore = Duel.RangeMinNm * 100f + Duel.RangeMaxNm;
            bool otherBefore = false;
            if (_tab == 0) ConnectionSection();
            else if (_tab == 1) PlayersSection();
            else if (!host) HostMatchTab();
            else if (_tab == 2) MapTab();
            else if (_tab == 3) otherBefore = BattleTab();
            else if (_tab == 4) otherBefore = RulesTab();
            if (otherBefore || MatchKey() != before || rangeBefore != Duel.RangeMinNm * 100f + Duel.RangeMaxNm) SaveMatchSettings();
        }

        static int MatchKey()
        {
            return (int)Match.Conditions * 1000 + Match.Weather * 100 + Match.SeaState * 10 + Match.Layer + Match.Duct * 7 + Match.TimeChoice * 13 + Match.AmbientChoice * 100000
                + (int)Ambient.HostLevel * 7000000;
        }

        /// <summary>Client: what the host sent, read only.</summary>
        void HostMatchTab()
        {
            GUILayout.Label("The host picks the map, conditions and rules; pick any mission and your sub or ship as usual.");
            if (!Match.HaveHostMatch) { GUILayout.Label("Nothing from the host yet: it arrives when the host starts its mission."); return; }
            GUILayout.Label("Map: " + Match.LastSummary);
            InfoRow("Pause", Match.PauseBoth ? "Esc pauses both" : "Blocked");
            InfoRow("Time compr.", Match.TimeCompressionAllowed ? "When both ask" : "Off");
            InfoRow("Visibility", Match.ReducedVisibility ? "Reduced Visibility on" : "Reduced Visibility off");
            InfoRow("Ships", Match.SecondChance ? "Second chance (no one-shot)" : "Can be one-shot");
            InfoRow("Subs", Match.ThreeHits ? "3 torpedo hits sink any sub (2 on Elite)" : "Game damage");
            if (CoopMatch.HostIsCoop)
            {
                InfoRow("Engagement", "Co-op vs AI: " + CoopMatch.Count + " enemy vessels (" + CoopSettings.EnemyMoreNames[Mathf.Clamp(CoopMatch.HostEnemyMore, 0, 2)] + ")");
                InfoRow("AI", CoopSettings.AggressionNames[Mathf.Clamp(CoopMatch.HostAggression, 0, 2)] + (CoopMatch.HostWire ? ", wire guidance" : "") + (CoopMatch.HostShared ? "; shared contacts" : ""));
            }
            GUILayout.Label("Difficulty: the host's.");
            Note("The host's settings are locked in when the host accepts its vessel and its mission starts loading.");
        }

        static void InfoRow(string label, string text)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(110));
            GUILayout.Label(text);
            GUILayout.EndHorizontal();
        }

        void MapTab()
        {
            GUILayout.Label("Map: the single mission you start (its ships are removed).");
            string[] modes = { "As the mission says", "Random (same for both)", "Custom" };
            Match.Conditions = (Match.CondMode)Stepper("Conditions", (int)Match.Conditions, 3, modes[(int)Match.Conditions]);
            if (Match.Conditions == Match.CondMode.Custom)
            {
                SensorManager sm = UIFunctions.globaluifunctions != null ? UIFunctions.globaluifunctions.playerfunctions.sensormanager : null;
                string[] weather = sm != null ? sm.weather : new string[] { "0", "1", "2", "3", "4", "5", "6", "7" };
                string[] seas = sm != null ? sm.seaStates : new string[] { "0", "1", "2", "3", "4", "5", "6" };
                string[] str = sm != null ? sm.strengthTypes : new string[] { "0", "1", "2", "3", "4", "5" };
                Match.Weather = Stepper("Weather", Mathf.Clamp(Match.Weather, 0, weather.Length - 1), weather.Length, Match.Name(weather, Match.Weather));
                Match.SeaState = Stepper("Sea state", Mathf.Clamp(Match.SeaState, 0, seas.Length - 1), seas.Length, Match.Name(seas, Match.SeaState));
                Match.Layer = Stepper("Layer", Mathf.Clamp(Match.Layer, 0, str.Length), str.Length + 1, Match.Layer == 0 ? "Random" : Match.Name(str, Match.Layer - 1));
                Match.Duct = Stepper("Surface duct", Mathf.Clamp(Match.Duct, 0, str.Length), str.Length + 1, Match.Duct == 0 ? "Random" : Match.Name(str, Match.Duct - 1));
                Match.TimeChoice = Stepper("Time", Mathf.Clamp(Match.TimeChoice, 0, 4), 5, Match.TimeNames[Mathf.Clamp(Match.TimeChoice, 0, 4)]);
                Match.AmbientChoice = Stepper("Ambient noise", Mathf.Clamp(Match.AmbientChoice, 0, Match.AmbientChoices), Match.AmbientChoices + 1,
                    Match.AmbientChoice == 0 ? "From sea and weather" : Match.AmbientDb(Match.AmbientChoice).ToString("0") + " dB (ignores weather)");
            }
            else GUILayout.Label(Match.Conditions == Match.CondMode.Random ? "Weather, sea, layers and time are rolled at random, the same for every player."
                                                                            : "Weather, sea, layers and time come from the mission you start.");
            Ambient.HostLevel = (Ambient.Level)Stepper("Traffic", (int)Ambient.HostLevel, 5, Ambient.LevelText(Ambient.HostLevel));
            Note("Neutral merchants and trawlers, run by the host's game and the same for everyone: extra noise and contacts to sort out. Fewer is lighter on the host.");
            LockNote();
            if (Match.LastSummary.Length > 0) GUILayout.Label("Last match: " + Match.LastSummary);
        }

        /// <summary>Engagement type, formation, sketch and the start range band. Returns true when something not in the
        /// match key changed (so the settings are saved).</summary>
        bool BattleTab()
        {
            int engBefore = Duel.Engagement * 10 + Duel.AmbushFormation;
            Duel.Engagement = Stepper("Engagement", Duel.Engagement, Duel.EngagementNames.Length, Duel.EngagementNames[Duel.Engagement]);
            if (Duel.PicksTeam(Duel.Engagement)) // Meeting and Scatter have no formation
                Duel.AmbushFormation = Stepper(Duel.Engagement == Duel.BreakoutMode ? "Breaking out" : "In formation", Duel.AmbushFormation, 2, Duel.AmbushFormationNames[Duel.AmbushFormation]);
            int escBefore = Breakout.DistanceChoice;
            int coopBefore = CoopSettings.EnemyMore * 1000 + CoopSettings.Aggression * 100 + (CoopSettings.WireGuide ? 10 : 0) + (CoopContacts.Shared ? 1 : 0) + CoopSettings.StartRange * 10000 + CoopSettings.Spacing * 100000 + (CoopSettings.Teams ? 1000000 : 0) + CoopCommanders.Mode * 10000000 + (CoopSettings.Escorts ? 100000000 : 0);
            if (Duel.Engagement == Duel.CoopMode)
            {
                Note("Both players on one side against the mission's own enemies, run by the host's game. Pick any single mission; the client gets the host's.");
                CoopSettings.EnemyMore = Stepper("Enemies", CoopSettings.EnemyMore, 3, CoopSettings.EnemyMoreNames[CoopSettings.EnemyMore]);
                CoopSettings.Aggression = Stepper("AI aggression", CoopSettings.Aggression, 3, CoopSettings.AggressionNames[CoopSettings.Aggression]);
                Note(CoopSettings.Aggression == 0 ? "Salvo size and weapons in the water as the game's difficulty sets them." : CoopSettings.Aggression == 1 ? "One more torpedo per salvo, half as many weapons again in the water at once." : "Two more torpedoes per salvo, twice as many weapons in the water at once.");
                GUILayout.BeginHorizontal();
                GUILayout.Label("Wire guidance", GUILayout.Width(110));
                if (GUILayout.Button(CoopSettings.WireGuide ? "on" : "off", GUILayout.Width(70))) CoopSettings.WireGuide = !CoopSettings.WireGuide;
                GUILayout.EndHorizontal();
                Note("On: enemy torpedoes on the wire follow their launcher's track of you until they lock on. Off: they run to where you were at launch, as in single player.");
                GUILayout.BeginHorizontal();
                GUILayout.Label("Shared contacts", GUILayout.Width(110));
                if (GUILayout.Button(CoopContacts.Shared ? "on" : "off", GUILayout.Width(70))) CoopContacts.Shared = !CoopContacts.Shared;
                GUILayout.EndHorizontal();
                Note("On: an enemy either player's sonar holds is on both maps. Off: each crew finds its own (your partner is always shown).");
                CoopSettings.StartRange = Stepper("Start range", CoopSettings.StartRange, 4, CoopSettings.StartRangeNames[CoopSettings.StartRange]);
                CoopSettings.Spacing = Stepper("Start spacing", CoopSettings.Spacing, 2, CoopSettings.SpacingNames[CoopSettings.Spacing]);
                Note("Start range: where the two of you begin, measured from the middle of the enemy force (as the mission: the mission's own start). You start facing the enemy.");
                GUILayout.BeginHorizontal();
                GUILayout.Label("Enemy teams", GUILayout.Width(110));
                if (GUILayout.Button(CoopSettings.Teams ? "one per player" : "one", GUILayout.Width(110))) CoopSettings.Teams = !CoopSettings.Teams;
                GUILayout.EndHorizontal();
                Note("The enemy fleet attacks with a hunter-killer team. One per player: a ship hunting one of you no longer calls off the attack on the other. One: the game's own rule.");
                GUILayout.BeginHorizontal();
                GUILayout.Label("Escorts", GUILayout.Width(110));
                if (GUILayout.Button(CoopSettings.Escorts ? "face the threat" : "turn away", GUILayout.Width(110))) CoopSettings.Escorts = !CoopSettings.Escorts;
                GUILayout.EndHorizontal();
                Note("When an attack starts the game turns every other surface ship away from it, sterns (and deaf baffles) towards you. Face the threat: escorts with a sonar turn towards it and listen for a minute or two instead.");
                CoopCommanders.Mode = Stepper("Commanders", CoopCommanders.Mode, 2, CoopCommanders.ModeNames[CoopCommanders.Mode]);
                Note(CoopCommanders.Mode == 1 ? "Each enemy unit gets a commander at random: bold (attacks on a weak contact, reloads faster), steady, or cautious (waits for a firm contact, reloads slower, keeps its active sonar off unless it leads the attack; cautious subs creep until the fight starts). Rarely, a reckless one: charges at full speed and ignores torpedoes." : "Every enemy unit fights as the game makes it.");
            }
            if (Duel.Engagement == Duel.BreakoutMode)
            {
                Breakout.DistanceChoice = Stepper("Escape zone", Breakout.DistanceChoice, Breakout.Choices, Breakout.DistanceName(Breakout.DistanceChoice) + " away");
                Note("Experimental. A circle on every player's map, " + Breakout.InUnits(Breakout.RadiusFor(Breakout.HostDistanceNm), "0.0") + " radius. The first vessel of the breaking-out team inside it wins the match for its team; sinking all of them wins it for the others.");
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("Sketch", GUILayout.Width(110));
            if (GUILayout.Button(_showSketch ? "hide" : "show", GUILayout.Width(70))) _showSketch = !_showSketch;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Texture2D pic = null;
            if (_showSketch) try { pic = EngagementPicture.For(Duel.Engagement); } catch (System.Exception) { }
            if (pic != null)
            {
                GUILayout.Label(pic, GUILayout.Width(EngagementPicture.Width), GUILayout.Height(EngagementPicture.Height));
                if (Event.current.type == EventType.Repaint)
                {
                    // team letters on the sketch, as in the lobby (Team A / Team B)
                    Rect pr = GUILayoutUtility.GetLastRect();
                    string rl, bl; EngagementPicture.Letters(Duel.Engagement, Duel.AmbushFormation, Duel.MyTeam, out rl, out bl);
                    Vector2 rs; Vector2[] bs; EngagementPicture.LetterSpots(Duel.Engagement, out rs, out bs);
                    if (_letterStyle == null) { _letterStyle = new GUIStyle(GUI.skin.label); _letterStyle.fontStyle = FontStyle.Bold; _letterStyle.fontSize = 15; }
                    _letterStyle.normal.textColor = EngagementPicture.RedColor;
                    GUI.Label(new Rect(pr.x + rs.x, pr.y + EngagementPicture.Height - rs.y - 10f, 60f, 22f), rl, _letterStyle);
                    _letterStyle.normal.textColor = EngagementPicture.BlueColor;
                    foreach (Vector2 b in bs) GUI.Label(new Rect(pr.x + b.x, pr.y + EngagementPicture.Height - b.y - 10f, 60f, 22f), bl, _letterStyle);
                }
            }
            GUILayout.Label(EngagementPicture.Caption(Duel.Engagement, Duel.AmbushFormation, Duel.MyTeam));
            GUILayout.EndHorizontal();
            // Start range band, in the game's units (kyd, or km with the metric option); stored in nm. The actual
            // range is random inside the band and not shown to anyone. One row: Range < lo > to < hi >.
            bool metric = AddFields.metricSystem;
            float perNm = metric ? 1.852f : 2.0254f; string unit = metric ? " km" : " kyd";
            int lo = System.Math.Max(1, Mathf.RoundToInt(Duel.RangeMinNm * perNm)), hi = System.Math.Max(1, Mathf.RoundToInt(Duel.RangeMaxNm * perNm));
            int nlo = lo, nhi = hi;
            GUILayout.BeginHorizontal();
            GUILayout.Label(Duel.Engagement == Duel.ScatterMode ? "Spacing" : Duel.Engagement == Duel.BreakoutMode ? "Interceptors" : "Range", GUILayout.Width(110));
            Rect track = GUILayoutUtility.GetRect(230f, 22f, GUILayout.Width(230f), GUILayout.Height(22f));
            RangeSlider(track, ref nlo, ref nhi, 1, 50);
            GUILayout.Label("  " + nlo + (nhi != nlo ? " to " + nhi : "") + unit);
            GUILayout.EndHorizontal();
            if (nlo != lo) Duel.RangeMinNm = nlo / perNm;
            if (nhi != hi) Duel.RangeMaxNm = nhi / perNm;
            Note(Duel.Engagement == Duel.ScatterMode ? "Distance from each vessel to the nearest other one at the start, friend or foe; random inside this band, not shown to anyone."
               : Duel.Engagement == Duel.BreakoutMode ? "How far ahead of the breaking-out team the interceptors start, towards the zone (kept short of it); random inside this band."
                                                       : "The start range is random inside this band and not shown to anyone.");
            LockNote();
            return engBefore != Duel.Engagement * 10 + Duel.AmbushFormation || escBefore != Breakout.DistanceChoice || coopBefore != CoopSettings.EnemyMore * 1000 + CoopSettings.Aggression * 100 + (CoopSettings.WireGuide ? 10 : 0) + (CoopContacts.Shared ? 1 : 0) + CoopSettings.StartRange * 10000 + CoopSettings.Spacing * 100000 + (CoopSettings.Teams ? 1000000 : 0) + CoopCommanders.Mode * 10000000 + (CoopSettings.Escorts ? 100000000 : 0);
        }

        // ---------- a slider with two knobs (IMGUI in Unity 5.4 has none) ----------
        static int _rangeDrag; // 0 none, 1 low knob, 2 high knob
        static GUIStyle _noteStyle;

        /// <summary>Two knobs on one track for an integer band lo..hi in [min, max]. Click or drag: the knob nearer the
        /// mouse moves (the high one when they overlap and the mouse is right of them).</summary>
        static void RangeSlider(Rect r, ref int lo, ref int hi, int min, int max)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            const float knob = 12f;
            float x0 = r.x + knob / 2f, w = r.width - knob;
            Event e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && r.Contains(e.mousePosition))
                    {
                        float xl = XOf(lo, x0, w, min, max), xh = XOf(hi, x0, w, min, max);
                        float dl = Mathf.Abs(e.mousePosition.x - xl), dh = Mathf.Abs(e.mousePosition.x - xh);
                        _rangeDrag = dl < dh || (dl == dh && e.mousePosition.x < xl) ? 1 : 2;
                        GUIUtility.hotControl = id;
                        MoveKnob(VOf(e.mousePosition.x, x0, w, min, max), ref lo, ref hi);
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) { MoveKnob(VOf(e.mousePosition.x, x0, w, min, max), ref lo, ref hi); e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; _rangeDrag = 0; e.Use(); }
                    break;
                case EventType.Repaint:
                    float cy = r.y + r.height / 2f, pl = XOf(lo, x0, w, min, max), ph = XOf(hi, x0, w, min, max);
                    GUI.Box(new Rect(r.x, cy - 2f, r.width, 4f), GUIContent.none);
                    Color c = GUI.color;
                    GUI.color = new Color(0.45f, 0.75f, 1f, 1f);
                    GUI.DrawTexture(new Rect(pl, cy - 2f, Mathf.Max(1f, ph - pl), 4f), Texture2D.whiteTexture);
                    GUI.color = c;
                    GUI.skin.button.Draw(new Rect(pl - knob / 2f, r.y + 2f, knob, r.height - 4f), GUIContent.none, id);
                    GUI.skin.button.Draw(new Rect(ph - knob / 2f, r.y + 2f, knob, r.height - 4f), GUIContent.none, id);
                    break;
            }
        }

        static float XOf(int v, float x0, float w, int min, int max) { return x0 + w * (v - min) / (float)(max - min); }
        static int VOf(float x, float x0, float w, int min, int max) { return Mathf.Clamp(min + Mathf.RoundToInt((x - x0) / w * (max - min)), min, max); }

        static void MoveKnob(int v, ref int lo, ref int hi)
        {
            if (_rangeDrag == 1) lo = Mathf.Min(v, hi);
            else if (_rangeDrag == 2) hi = Mathf.Max(v, lo);
        }

        static GUIStyle _lockStyle;
        /// <summary>When the host's settings are fixed (Raf, 4 Dec): all of them when the host accepts its vessel and its mission
        /// starts loading (map, conditions, rules, traffic, difficulty), the start positions a few seconds later.</summary>
        void LockNote()
        {
            if (Duel.InDuel)
            {
                if (_lockStyle == null) { _lockStyle = new GUIStyle(GUI.skin.label); _lockStyle.wordWrap = true; _lockStyle.normal.textColor = new Color(1f, 0.8f, 0.35f, 1f); }
                GUILayout.Label("A match is running: these settings were locked in when it started. Changes count from the next mission.", _lockStyle);
            }
            else Note("Locked in when you accept your vessel and your mission starts loading; until then you can change them.");
        }

        /// <summary>A short explanation under a setting: smaller, grey, wrapped.</summary>
        static void Note(string text)
        {
            if (_noteStyle == null)
            {
                _noteStyle = new GUIStyle(GUI.skin.label);
                _noteStyle.fontSize = Mathf.Max(9, GUI.skin.label.fontSize > 0 ? GUI.skin.label.fontSize - 2 : 11);
                _noteStyle.wordWrap = true;
                _noteStyle.normal.textColor = new Color(0.75f, 0.75f, 0.75f, 1f);
                _noteStyle.padding = new RectOffset(114, 0, 0, 4);
            }
            GUILayout.Label(text, _noteStyle);
        }

        bool RulesTab()
        {
            bool pb = Match.HostPauseBoth, tc = Match.HostAllowTC, rv = Match.HostReducedVisibility, sc = Match.HostSecondChance, th = Match.HostThreeHits;
            Match.HostPauseBoth = Stepper("Pause", Match.HostPauseBoth ? 1 : 0, 2, Match.HostPauseBoth ? "Esc pauses both" : "Blocked") == 1;
            Note(Match.HostPauseBoth ? "Opening the Esc menu pauses every player's game until it is closed." : "The Esc menu opens, but the game keeps running for everyone.");
            Match.HostAllowTC = Stepper("Time compr.", Match.HostAllowTC ? 1 : 0, 2, Match.HostAllowTC ? "When both ask" : "Off") == 1;
            Note(Match.HostAllowTC ? "Time compression runs only once every player has pressed it; one press of stop ends it for all. A launch or torpedo callout stops it too." : "No time compression in the match.");
            Match.HostReducedVisibility = Stepper("Visibility", Match.HostReducedVisibility ? 1 : 0, 2, Match.HostReducedVisibility ? "Reduced Visibility on" : "Reduced Visibility off") == 1;
            Note("DotMod's denser underwater fog, the same for every player. Only what you see in the 3D view changes; sonar and visual detection do not.");
            Match.HostSecondChance = Stepper("Ships", Match.HostSecondChance ? 1 : 0, 2, Match.HostSecondChance ? "Second chance (no one-shot)" : "Can be one-shot") == 1;
            Note(Match.HostSecondChance ? "DotMod's rule: a player ship with under 3% damage that takes a sinking hit is left at 90-99% instead, so it needs a second hit." : "A hit big enough to sink a fresh player ship sinks it.");
            Match.HostThreeHits = Stepper("Subs", Match.HostThreeHits ? 1 : 0, 2, Match.HostThreeHits ? "3 torpedo hits sink any sub (2 on Elite)" : "Game damage") == 1;
            Note(Match.HostThreeHits ? "Every torpedo hit on a sub (tube, ship, helicopter or rocket) does at least a third of its hull, half on Elite. Heavier hits keep their own damage." : "The game's formula: a quarter of the warhead, so a light torpedo does only 15-20% to a big sub.");
            GUILayout.Label("Difficulty: yours (set it in the game options); every player uses it. Contact noise is not scaled by difficulty in duels.");
            LockNote();
            return pb != Match.HostPauseBoth || tc != Match.HostAllowTC || rv != Match.HostReducedVisibility || sc != Match.HostSecondChance || th != Match.HostThreeHits;
        }

        void OnGUI()
        {
            VesselPicker.OnGUI();
            if (_showSettings) { _settingsRect.height = 10f; _settingsRect.width = SettingsWidth; // fixed: the content is sized from it (it grew every frame otherwise)
                _settingsRect = GUILayout.Window(0xC3A1, _settingsRect, SettingsWindow, "Cold Waters Multiplayer (Ctrl+F6)"); } // height 10: the window fits its content (it only grows otherwise)
            if (_overlayMode == 2) return;
            if (_overlayMode == 1)
            {
                string c = _session.Transport.IsConnected ? "MP " + (_session.IsHost ? "host" : "client") + " " + _session.Transport.RttMs.ToString("F0") + " ms" : "MP: " + _session.Status;
                if (Duel.WaitingForOpponentChoice) c += " | waiting (Ctrl+F8 starts)";
                string t = TimeSync.StatusLine; if (t.Length > 0) c += " | " + t;
                string co = CoopMatch.StatusLine(); if (co.Length > 0) c += " | " + co;
                if (Duel.Result.Length > 0) c += " | " + Duel.Result;
                GUI.Label(new Rect(10, 4, 900, 22), c);
                return;
            }
            GUILayout.BeginArea(new Rect(10, 10, 520, 260), GUI.skin.box);
            GUILayout.Label("Cold Waters MP " + PluginVersion + "  [" + (_session.IsHost ? "HOST" : "CLIENT") + "]");
            GUILayout.Label(_session.Status);
            if (_session.Transport.IsConnected) GUILayout.Label("RTT: " + _session.Transport.RttMs.ToString("F1") + " ms");
            string duel = Duel.StatusLine;
            if (duel.Length > 0) GUILayout.Label(duel);
            string ts = TimeSync.StatusLine;
            if (ts.Length > 0) GUILayout.Label(ts);
            for (int i = System.Math.Max(0, _logLines.Count - 6); i < _logLines.Count; i++) GUILayout.Label(_logLines[i]);
            GUILayout.EndArea();
        }

        void Log(string msg)
        {
            bool quiet = msg.StartsWith("~"); // file only: things players must not see (exact range, sonar readings)
            if (quiet) msg = msg.Substring(1);
            msg = System.DateTime.Now.ToString("HH:mm:ss.f") + " " + msg;
            Logger.LogInfo("CWMP " + msg);
            if (quiet) return;
            _logLines.Add(msg);
            if (_logLines.Count > 50) _logLines.RemoveAt(0);
        }
    }
}
