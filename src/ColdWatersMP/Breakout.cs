// Cold Waters MP - Breakout engagement (Raf, 4 Dec, experimental): one team must reach an escape zone; the first of its
// vessels inside the zone ends the match, a win for that team. The host picks the zone at placement and sends it to every
// player; every game draws it on the tactical map as a circle with a label, sized with the map like the game's own lines.
// C# 5 / .NET 3.5.
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace ColdWatersMP
{
    public static class Breakout
    {
        public const byte G_ZONE = 31, G_REACHED = 32;

        // ---- host setting: distance from the runners' start to the zone's centre ----
        // In the game's own units (kyd, or km with the metric option; Raf, 4 Dec), round steps.
        static readonly float[] Steps = { 3f, 20f, 30f, 40f, 60f, 80f };
        public static int Choices { get { return Steps.Length; } }
        public static int DistanceChoice = 3;
        static float PerNm { get { return AddFields.metricSystem ? 1.852f : 2.0254f; } }
        public static string Unit { get { return AddFields.metricSystem ? "km" : "kyd"; } }
        public static string InUnits(float nm, string fmt) { return (nm * PerNm).ToString(fmt) + " " + Unit; }
        public static string DistanceName(int c) { c = Mathf.Clamp(c, 0, Steps.Length - 1); return (c == 0 ? "Test: " : "") + Steps[c].ToString("0") + " " + Unit; }
        public static float HostDistanceNm { get { return Steps[Mathf.Clamp(DistanceChoice, 0, Steps.Length - 1)] / PerNm; } }
        /// <summary>Zone radius: a tenth of the distance, 0.5 to 2 nm.</summary>
        public static float RadiusFor(float distNm) { return Mathf.Clamp(distNm * 0.1f, 0.5f, 2f); }

        // ---- the zone of the current match ----
        static bool _have;
        static int _seq = -1;
        static Vector3 _centre;          // world position (y ignored)
        static float _radiusNm;
        public static int RunnerTeam = -1; // lobby team that breaks out (0 = A, 1 = B)
        static bool _reached, _told;

        /// <summary>The zone belongs to the match now being played (not a leftover of an earlier one).</summary>
        public static bool Active
        {
            get
            {
                if (!_have || !Duel.InDuel || Duel.Session == null) return false;
                return _seq == (Duel.Session.IsHost ? Match.SentSeq : Match.AppliedSeq);
            }
        }

        static bool IsRunner { get { return RunnerTeam >= 0 && Duel.MyTeam == RunnerTeam; } }

        /// <summary>Host, from the placement: keep the zone and send it to everyone.</summary>
        public static void HostSet(Vector3 centre, float radiusNm, int runnerTeam)
        {
            int seq = Match.SentSeq;
            Take(seq, centre, radiusNm, runnerTeam);
            Duel.Session.SendGame(G_ZONE, w => { w.Write(seq); w.Write(centre.x); w.Write(centre.z); w.Write(radiusNm); w.Write(runnerTeam); }, true);
        }

        static void Take(int seq, Vector3 centre, float radiusNm, int runnerTeam)
        {
            _have = true; _seq = seq; _centre = centre; _radiusNm = radiusNm; RunnerTeam = runnerTeam; _reached = false; _told = false;
            Duel.Log("Breakout: escape zone of " + radiusNm.ToString("F1") + " nm radius, team " + (runnerTeam == 1 ? "B" : "A") + " breaks out");
        }

        public static bool OnMessage(byte type, BinaryReader r)
        {
            if (type == G_ZONE)
            {
                int seq = r.ReadInt32(); float x = r.ReadSingle(), z = r.ReadSingle(), rad = r.ReadSingle(); int team = r.ReadInt32();
                if (!(rad > 0f) || rad > 50f || team < 0 || team > 1 || !NanGuard.Ok(x) || !NanGuard.Ok(z)) throw new IOException("bad zone message");
                // only the host sets the zone (audit, 6 Dec: any player's message was taken)
                if (!Duel.Session.IsHost && Duel.Session.LastSender == 0) Take(seq, new Vector3(x, 1000f, z), rad, team);
                return true;
            }
            if (type == G_REACHED)
            {
                int id = r.ReadInt32();
                // a player reports only itself, in a match with a zone, and only from the breaking-out team
                if (id != Duel.Session.LastSender || !Active || !Duel.CanEscape(id)) { Duel.Log("~Breakout: 'reached' from player " + Duel.Session.LastSender + " for player " + id + " ignored"); return true; }
                Duel.OnBreakout(id);
                return true;
            }
            return false;
        }

        public static void Reset()
        {
            _have = false; _reached = false; _told = false;
            if (_ring != null) Object.Destroy(_ring);
            if (_label != null) Object.Destroy(_label);
            _ring = null; _label = null; _lr = null; _labelT = null;
        }

        /// <summary>Every frame in a match: our own check for reaching the zone, the start message, the map circle.</summary>
        public static void Update()
        {
            if (!Active) { if (_ring != null) _ring.SetActive(false); if (_label != null) _label.SetActive(false); return; }
            Vessel own = GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 ? GameDataManager.playervesselsonlevel[0] : null;
            if (own != null && Duel.PlacementApplied)
            {
                Vector3 d = own.transform.position - _centre; d.y = 0f;
                float nm = d.magnitude / Duel.UnitsPerNm;
                if (!_told && Duel.InCombat)
                {
                    _told = true;
                    float brg = Mathf.Repeat(Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg, 360f);
                    int hvt = Duel.HvtOfTeam(RunnerTeam);
                    // the message log shows one line per message: short lines (Raf, 4 Dec: the long ones were cut off)
                    Say("Breakout: escape zone " + InUnits(nm, "0.0") + " away, bearing " + brg.ToString("000") + " (circle on the map).");
                    if (!IsRunner) Say("Stop the other side reaching it.");
                    else Say(hvt < 0 ? "The first of your side inside wins." : hvt == Duel.Session.MyId ? "Only you count: get inside." : "Only your high-value target counts: escort it in.");
                }
                int escaper = Duel.HvtOfTeam(RunnerTeam); // with an HVT on the breaking-out team, only it can escape
                if (IsRunner && (escaper < 0 || escaper == Duel.Session.MyId) && !_reached && !Duel.OwnSunk && nm <= _radiusNm)
                {
                    _reached = true;
                    Duel.Log("Breakout: we reached the escape zone");
                    Duel.Session.SendGame(G_REACHED, w => w.Write(Duel.Session.MyId), true);
                    Duel.OnBreakout(Duel.Session.MyId);
                }
            }
            try { DrawZone(); } catch (System.Exception ex) { Duel.Log("~Escape zone drawing failed: " + ex.Message); }
        }

        static void Say(string what)
        {
            Duel.Log(what);
            try { PlayerFunctions pf = UIFunctions.globaluifunctions.playerfunctions; pf.PlayerMessage(what, pf.messageLogColors["Helm"], "CWMP"); }
            catch (System.Exception) { }
        }

        // ---------- the circle on the tactical map ----------
        // Contacts sit at world (x, z) * zoomFactor in their parent's local space; a zoom only moves the map camera, and the
        // game sizes lines by waypointLineSize * orthFactor (TacticalMapZoom). The circle is a world-space LineRenderer
        // under the contacts' parent (shown and hidden with the map), its points recomputed every frame from that space.
        const int Segments = 72;
        static readonly Color ZoneColor = new Color(1f, 0.82f, 0.25f, 0.9f);
        static GameObject _ring, _label;
        static LineRenderer _lr;
        static Transform _labelT;
        static RectTransform _labelIcon;

        static void DrawZone()
        {
            TacticalMap tm = UIFunctions.globaluifunctions.playerfunctions.sensormanager.tacticalmap;
            if (tm == null || tm.zoomFactor == 0f || tm.mapContact == null || tm.mapContact.Length == 0 || tm.mapContact[0] == null) return;
            MapContact proto = tm.mapContact[0];
            Transform parent = proto.transform.parent;
            if (_ring == null)
            {
                _ring = new GameObject("CWMP escape zone");
                _ring.layer = tm.waypointLine != null ? tm.waypointLine.gameObject.layer : proto.gameObject.layer;
                _ring.transform.SetParent(parent, false);
                _lr = _ring.AddComponent<LineRenderer>();
                if (tm.waypointLine != null) _lr.sharedMaterial = tm.waypointLine.sharedMaterial;
                _lr.useWorldSpace = true;
                _lr.SetVertexCount(Segments + 1);
                _lr.SetColors(ZoneColor, ZoneColor);
                _lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _lr.receiveShadows = false;
                BuildLabel(proto, parent);
                Duel.Log("~Escape zone drawn on the map (layer " + _ring.layer + ")");
            }
            if (!_ring.activeSelf) _ring.SetActive(true);
            float cx = _centre.x * tm.zoomFactor, cz = _centre.z * tm.zoomFactor, rr = _radiusNm * Duel.UnitsPerNm * tm.zoomFactor;
            for (int i = 0; i <= Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                _lr.SetPosition(i, parent.TransformPoint(new Vector3(cx + Mathf.Sin(a) * rr, cz + Mathf.Cos(a) * rr, -5f)));
            }
            float w = tm.waypointLineSize * tm.orthFactor * 1.5f;
            _lr.SetWidth(w, w);
            if (_label != null)
            {
                if (!_label.activeSelf) _label.SetActive(true);
                _label.transform.localPosition = new Vector3(cx, cz + rr, -5f);
                float t = tm.textMinMaxSize;
                if (_labelT != null) { _labelT.localScale = new Vector3(t, t, t); _labelT.localPosition = new Vector3(0f, tm.textYOffset * tm.orthFactor, 0f); }
                if (_labelIcon != null) _labelIcon.sizeDelta = Vector2.zero;
            }
        }

        /// <summary>"ESCAPE ZONE" above the circle: a copy of a contact marker with its icon hidden (as the last-known
        /// markers), so it takes the map's label font and the same zoom sizing.</summary>
        static void BuildLabel(MapContact proto, Transform parent)
        {
            GameObject h = (GameObject)Object.Instantiate(proto.gameObject);
            h.transform.SetParent(parent, false);
            h.transform.localRotation = proto.transform.localRotation;
            h.transform.localScale = proto.transform.localScale;
            h.name = "CWMP escape zone label";
            MapContact hc = h.GetComponent<MapContact>();
            Text txt = hc != null && hc.contactText != null ? hc.contactText : h.GetComponentInChildren<Text>(true);
            Image icon = hc != null ? hc.shipDisplayIcon : null;
            _labelIcon = hc != null ? hc.shipRectTransform : null;
            if (hc != null) Object.Destroy(hc);
            foreach (Button b in h.GetComponentsInChildren<Button>(true)) Object.Destroy(b);
            foreach (LineRenderer l in h.GetComponentsInChildren<LineRenderer>(true)) l.enabled = false;
            if (icon != null) { Color c = icon.color; c.a = 0f; icon.color = c; icon.raycastTarget = false; }
            if (txt != null) { txt.text = "ESCAPE ZONE"; txt.color = ZoneColor; txt.raycastTarget = false; _labelT = txt.transform; txt.gameObject.SetActive(true); }
            h.SetActive(true);
            _label = h;
        }
    }
}
