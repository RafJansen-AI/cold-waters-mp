// Cold Waters MP - diagnostics for bug reports (Raf, 5 Dec, after the 4v4 where one player's game lagged and only the
// game's own 13 MB Unity log showed why):
// - errors and exceptions from the game itself (Unity's log) also go to our log, with the time; repeats are collapsed
//   into one line per 10 s ("x13000");
// - frame stalls over 0.5 s in a mission are logged, and once a minute a summary: frame rate, worst frame, stalls,
//   each player's ping, resent messages, Unity errors;
// - the PC (CPU, GPU, RAM, resolution, quality level) once at start;
// - copies of both logs: after each mission and at quit into BepInEx\cwmp-logs\session-<start time> (the last 5 sessions
//   are kept; a new game start overwrites both originals), and on request ("Save logs" in the window) into a
//   report-<time> folder that is opened in Explorer.
// C# 5 / .NET 3.5.
using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;

namespace ColdWatersMP
{
    public static class Diagnostics
    {
        static System.Action<string> _log;
        static readonly string Started = System.DateTime.Now.ToString("yyyyMMdd-HHmmss");

        public static void Init(System.Action<string> log)
        {
            _log = log;
            Application.logMessageReceived += OnUnityLog;
            try
            {
                string q = QualitySettings.names.Length > QualitySettings.GetQualityLevel() ? QualitySettings.names[QualitySettings.GetQualityLevel()] : QualitySettings.GetQualityLevel().ToString();
                _log("PC: " + SystemInfo.operatingSystem + "; CPU " + SystemInfo.processorType + " (" + SystemInfo.processorCount + " threads); RAM " + SystemInfo.systemMemorySize
                    + " MB; GPU " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsMemorySize + " MB, " + SystemInfo.graphicsDeviceVersion + "); screen "
                    + Screen.width + "x" + Screen.height + (Screen.fullScreen ? " fullscreen" : " windowed") + "; quality " + q);
            }
            catch (System.Exception ex) { _log("PC info failed: " + ex.Message); }
        }

        // ---------- errors from the game (Unity's log) ----------
        class Err { public string Text; public int Count, Total; public bool Known; }
        static readonly Dictionary<string, Err> _errs = new Dictionary<string, Err>();
        static bool _inHandler;
        static int _minuteErrors, _otherErrors;
        const int MaxKinds = 300;

        static void OnUnityLog(string text, string stack, LogType type)
        {
            if (type == LogType.Log || type == LogType.Warning || _inHandler || _log == null) return;
            _inHandler = true;
            try
            {
                _minuteErrors++;
                string key = text == null ? "" : text.Length > 200 ? text.Substring(0, 200) : text;
                Err e;
                if (_errs.TryGetValue(key, out e)) { e.Count++; e.Total++; if (e.Known) _minuteErrors--; return; }
                if (_errs.Count >= MaxKinds) { _otherErrors++; return; }
                _errs[key] = new Err { Text = key };
                string where = "";
                if (type == LogType.Exception && !string.IsNullOrEmpty(stack))
                {
                    string[] lines = stack.Split('\n');
                    where = " | at " + string.Join(" <- ", lines, 0, System.Math.Min(3, lines.Length)).Replace("\r", "").Trim();
                }
                // Every install logs these two at start and while loading (Raf's GOG copy too, 5 Dec): say so, or players
                // reading "corrupted! Remove it" think their game is broken.
                bool known = key.Contains("is corrupted! Remove it and launch unity again") || key.Contains("Unable to Parse Vector3 from string") || key.Contains("has a different serialization layout when loading");
                _log("~Unity " + type.ToString().ToLower() + ": " + key.Replace("\n", " ").Trim() + where + (known ? "  (known and harmless: every install logs this)" : ""));
                if (known) _errs[key].Known = true;
            }
            catch (System.Exception) { }
            finally { _inHandler = false; }
        }

        static void FlushErrors()
        {
            foreach (Err e in _errs.Values)
                if (e.Count > 0 && e.Known) e.Count = 0; // the harmless ones: once is enough
                else if (e.Count > 0) { _log("~Unity error repeated x" + e.Count + " in the last 10 s (" + e.Total + " in all): " + Short(e.Text)); e.Count = 0; }
            if (_otherErrors > 0) { _log("~Unity errors of other kinds (not listed): " + _otherErrors); _otherErrors = 0; }
        }

        static string Short(string s) { s = s.Replace("\n", " ").Trim(); return s.Length > 140 ? s.Substring(0, 140) + "..." : s; }

        // ---------- frames, stalls, minute summary ----------
        static float _flushAt, _minuteAt, _inMissionSince = -1f, _smoothDt = 1f / 30f;
        static int _frames, _stalls, _stallLines, _resendsAtMinute;
        static float _sumDt, _worstDt;
        static bool _wasInMission;

        /// <summary>Recent frames per second (smoothed).</summary>
        public static float Fps() { return _smoothDt > 0f ? 1f / _smoothDt : 0f; }

        /// <summary>Every frame (Plugin.Update).</summary>
        public static void Tick(Session session)
        {
            float now = Time.realtimeSinceStartup, dt = Time.unscaledDeltaTime;
            _smoothDt = _smoothDt * 0.95f + Mathf.Min(dt, 5f) * 0.05f;
            if (now >= _flushAt) { _flushAt = now + 10f; FlushErrors(); }

            bool inMission = Duel.InDuel && Duel.PlacementApplied;
            if (inMission && !_wasInMission) { _inMissionSince = now; _minuteAt = now + 60f; ResetMinute(session); }
            if (!inMission && _wasInMission) { _inMissionSince = -1f; FlushErrors(); BackupSession(); }
            _wasInMission = inMission;
            if (!inMission) return;

            _frames++; _sumDt += dt; if (dt > _worstDt) _worstDt = dt;
            if (dt > 0.5f && now - _inMissionSince > 10f) // the first seconds after loading stall anyway
            {
                _stalls++;
                if (_stallLines < 5) { _stallLines++; _log("~Frame stall: " + dt.ToString("F2") + " s" + (_stallLines == 5 ? " (more this minute only in the summary)" : "")); }
            }
            if (now >= _minuteAt)
            {
                _minuteAt = now + 60f;
                string pings = "";
                try
                {
                    if (session.IsHost) { foreach (PlayerInfo p in session.Players) if (p.Id != 0) pings += (pings.Length > 0 ? ", " : "") + "player " + p.Id + (string.IsNullOrEmpty(p.Name) ? "" : " " + p.Name) + " " + p.RttMs.ToString("F0") + " ms"; }
                    else pings = "host " + session.Transport.RttMs.ToString("F0") + " ms";
                }
                catch (System.Exception) { }
                int resends = session.Transport.Resends;
                _log("~Performance (last minute): " + (_sumDt > 0f ? (_frames / _sumDt).ToString("F0") : "?") + " fps average, worst frame " + _worstDt.ToString("F2") + " s, stalls over 0.5 s: " + _stalls
                    + "; ping " + (pings.Length > 0 ? pings : "-") + "; resent messages " + (resends - _resendsAtMinute) + "; Unity errors " + _minuteErrors);
                ResetMinute(session);
            }
        }

        static void ResetMinute(Session session)
        {
            _frames = 0; _sumDt = 0f; _worstDt = 0f; _stalls = 0; _stallLines = 0; _minuteErrors = 0;
            try { _resendsAtMinute = session.Transport.Resends; } catch (System.Exception) { }
        }

        // ---------- copies of the logs ----------
        static string Root { get { return Path.Combine(Paths.BepInExRootPath, "cwmp-logs"); } }
        static string ModLog { get { return Path.Combine(Paths.BepInExRootPath, "LogOutput.log"); } }
        static string UnityLog { get { return Path.Combine(Application.dataPath, "output_log.txt"); } }

        /// <summary>After each mission and at quit: this session's logs, the last 5 sessions kept.</summary>
        public static void BackupSession()
        {
            try
            {
                string dir = Path.Combine(Root, "session-" + Started);
                CopyLogs(dir);
                List<string> all = new List<string>(Directory.GetDirectories(Root, "session-*"));
                all.Sort(System.StringComparer.Ordinal);
                for (int i = 0; i < all.Count - 5; i++) { try { Directory.Delete(all[i], true); } catch (System.Exception) { } }
            }
            catch (System.Exception ex) { if (_log != null) _log("~Log backup failed: " + ex.Message); }
        }

        /// <summary>"Save logs" in the window: both logs into a new folder, opened in Explorer. Returns the folder.</summary>
        public static string SaveForReport()
        {
            FlushErrors();
            string dir = Path.Combine(Root, "report-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            CopyLogs(dir);
            _log("Logs saved to " + dir);
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\""); }
            catch (System.Exception) { try { Application.OpenURL("file:///" + dir.Replace('\\', '/')); } catch (System.Exception) { } }
            return dir;
        }

        static void CopyLogs(string dir)
        {
            Directory.CreateDirectory(dir);
            CopyShared(ModLog, Path.Combine(dir, "LogOutput.log"));
            CopyShared(UnityLog, Path.Combine(dir, "output_log.txt"));
        }

        /// <summary>Copy a file another writer still has open (both logs are open while the game runs).</summary>
        static void CopyShared(string from, string to)
        {
            if (!File.Exists(from)) return;
            using (FileStream src = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (FileStream dst = new FileStream(to, FileMode.Create, FileAccess.Write))
            {
                byte[] buf = new byte[65536]; int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0) dst.Write(buf, 0, n);
            }
        }
    }
}
