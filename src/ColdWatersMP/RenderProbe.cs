using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace ColdWatersMP
{
    /// <summary>Ctrl+F3: watch the render state for 20 s and log every change (the first state in full), to find what flips when the view through the water column
    /// pulses between underwater fog and a dark sky (Raf, 29 Nov; seen without the mod too). Per frame: which cameras
    /// render and how they clear, fog, ambient light, the depth-based lights, and Ceto's underwater state.</summary>
    static class RenderProbe
    {
        const float Seconds = 20f;
        static float _until = -1f;
        static int _frame, _changes;
        static string _last;
        static readonly List<string> _cams = new List<string>();
        static bool _hooked;

        public static void Start()
        {
            if (Time.realtimeSinceStartup < _until) return;
            if (!_hooked) { Camera.onPreRender += OnPreRender; _hooked = true; }
            _until = Time.realtimeSinceStartup + Seconds; _frame = 0; _changes = 0; _last = null; _cams.Clear();
            Duel.Log("Render probe: watching " + Seconds.ToString("0") + " s, logging each change");
        }

        static void OnPreRender(Camera c)
        {
            if (_until < 0f || c == null) return;
            try
            {
                _cams.Add(c.name + "[d" + c.depth.ToString("0") + " " + c.clearFlags + " bg" + Col(c.backgroundColor)
                    + " far" + c.farClipPlane.ToString("0") + " y" + c.transform.position.y.ToString("0.0")
                    + (c.targetTexture != null ? " RT" : "") + " mask" + c.cullingMask.ToString("X") + "]");
            }
            catch (System.Exception) { }
        }

        /// <summary>Called once per frame (Plugin.Update): writes the line for the frame just rendered.</summary>
        public static void Tick()
        {
            if (_until < 0f) return;
            _frame++;
            StringBuilder sb = new StringBuilder();
            try
            {
                Camera m = Camera.main;
                sb.Append("main ").Append(m != null ? m.name + " y" + m.transform.position.y.ToString("0.00") : "none");
                sb.Append(" uw ").Append(ManualCameraZoom.underwater);
                if (ManualCameraZoom.target != null) sb.Append(" target y").Append(ManualCameraZoom.target.position.y.ToString("0.00"));
                sb.Append(" fog ").Append(RenderSettings.fog).Append(" ").Append(RenderSettings.fogMode).Append(" d").Append(RenderSettings.fogDensity.ToString("0.0000"))
                  .Append(" col").Append(Col(RenderSettings.fogColor)).Append(" amb").Append(Col(RenderSettings.ambientLight))
                  .Append(" sky ").Append(RenderSettings.skybox != null ? RenderSettings.skybox.name : "none");
                LevelLoadManager llm = UIFunctions.globaluifunctions != null ? UIFunctions.globaluifunctions.levelloadmanager : null;
                if (llm != null)
                {
                    if (llm.lightRays != null) sb.Append(" rays ").Append(llm.lightRays.activeSelf);
                    if (llm.environment != null && llm.environment.directionalLights != null)
                        for (int i = 0; i < llm.environment.directionalLights.Length; i++)
                        {
                            Light l = llm.environment.directionalLights[i];
                            if (l != null) sb.Append(" L").Append(i).Append(l.gameObject.activeInHierarchy ? "on" : "off").Append(l.intensity.ToString("0.000"));
                        }
                }
                Ceto.UnderWater uw = Object.FindObjectOfType<Ceto.UnderWater>();
                if (uw != null)
                {
                    GameObject bottom = (GameObject)AccessTools.Field(typeof(Ceto.UnderWater), "m_bottomMask").GetValue(uw);
                    sb.Append(" ceto ").Append(uw.enabled ? "on" : "off").Append(" bottom ").Append(bottom == null ? "none" : bottom.activeSelf ? "on" : "off");
                }
                OceanState(sb, m);
                sb.Append(" ts").Append(Time.timeScale.ToString("0.##")).Append(" lights");
                foreach (Light l in Object.FindObjectsOfType<Light>())
                    if (l != null && l.enabled && l.intensity > 0f)
                        sb.Append(" ").Append(l.name).Append("(").Append(l.type.ToString()[0]).Append(" i").Append(l.intensity.ToString("0.00"))
                          .Append(l.type != LightType.Directional ? " r" + l.range.ToString("0") + " y" + l.transform.position.y.ToString("0") : "")
                          .Append(Col(l.color)).Append(")");
                sb.Append(" | cams ").Append(_cams.Count).Append(": ").Append(string.Join(" ", _cams.ToArray()));
            }
            catch (System.Exception ex) { sb.Append(" (probe failed: ").Append(ex.Message).Append(")"); }
            _cams.Clear();
            string s = sb.ToString();
            if (s != _last && _changes < 200)
            {
                Duel.Log("Render f" + _frame + " t" + Time.frameCount + " (+" + (Time.realtimeSinceStartup - (_until - Seconds)).ToString("0.000") + " s): " + s);
                _last = s; _changes++;
            }
            if (Time.realtimeSinceStartup >= _until) { _until = -1f; Duel.Log("Render probe done: " + _frame + " frames, " + _changes + " different state(s)"); }
        }

        static Renderer[] _ocean;
        static Material _top, _under;
        static int _oceanAt = -1000;

        /// <summary>Ceto's water surface (projected grid meshes, top side and underside materials): how many are active,
        /// enabled and visible; plus every effect component on the main camera and whether it is on.</summary>
        static void OceanState(StringBuilder sb, Camera m)
        {
            if (_ocean == null || _frame - _oceanAt > 120)
            {
                _oceanAt = _frame;
                Ceto.ProjectedGrid grid = Object.FindObjectOfType<Ceto.ProjectedGrid>();
                _top = grid != null ? grid.oceanTopSideMat : null; _under = grid != null ? grid.oceanUnderSideMat : null;
                List<Renderer> list = new List<Renderer>();
                foreach (MeshRenderer r in Resources.FindObjectsOfTypeAll<MeshRenderer>())
                    if (r != null && r.sharedMaterial != null && (r.sharedMaterial == _top || r.sharedMaterial == _under || r.sharedMaterial.name.StartsWith(_top != null ? _top.name : "~") || r.sharedMaterial.name.StartsWith(_under != null ? _under.name : "~")))
                        list.Add(r);
                _ocean = list.ToArray();
            }
            int ta = 0, te = 0, tv = 0, ua = 0, ue = 0, uv = 0;
            foreach (Renderer r in _ocean)
            {
                if (r == null) continue;
                bool under = _under != null && (r.sharedMaterial == _under || r.sharedMaterial.name.StartsWith(_under.name));
                bool a = r.gameObject.activeInHierarchy, e = r.enabled, v = r.isVisible;
                if (under) { if (a) ua++; if (a && e) ue++; if (v) uv++; } else { if (a) ta++; if (a && e) te++; if (v) tv++; }
            }
            sb.Append(" ocean top ").Append(ta).Append("/").Append(te).Append("/").Append(tv).Append(" under ").Append(ua).Append("/").Append(ue).Append("/").Append(uv);
            Ceto.Ocean oc = Ceto.Ocean.Instance;
            if (oc != null) sb.Append(" level ").Append(oc.level.ToString("0.00")).Append(oc.WasError ? " ERROR" : "");
            if (m != null)
            {
                sb.Append(" fx");
                foreach (Behaviour b in m.GetComponents<Behaviour>())
                    if (b != null && !(b is Camera)) sb.Append(" ").Append(b.GetType().Name).Append(b.enabled ? "+" : "-");
            }
        }

        // ---------- Ctrl+F2: switch candidates off one at a time ----------
        static readonly string[] StepNames = { "nothing (all on)", "own vessel's wave overlay", "every wave overlay", "every foam trail", "every wave overlay + foam trail", "water underside (reference)" };
        static int _step;
        static readonly List<Behaviour> _offB = new List<Behaviour>();
        static readonly List<Renderer> _offR = new List<Renderer>();

        public static void NextStep()
        {
            foreach (Behaviour b in _offB) if (b != null) b.enabled = true;
            foreach (Renderer r in _offR) if (r != null) r.enabled = true;
            _offB.Clear(); _offR.Clear();
            _step = (_step + 1) % StepNames.Length;
            try
            {
                if (_step == 1)
                {
                    Vessel own = GameDataManager.playervesselsonlevel != null && GameDataManager.playervesselsonlevel.Length > 0 ? GameDataManager.playervesselsonlevel[0] : null;
                    Behaviour k = own != null && own.vesselmovement != null ? (Behaviour)AccessTools.Field(typeof(VesselMovement), "kelvinWaveOverlay").GetValue(own.vesselmovement) : null;
                    if (k != null && k.enabled) { k.enabled = false; _offB.Add(k); }
                }
                if (_step == 2 || _step == 4)
                    foreach (Ceto.AddWaveOverlay o in Object.FindObjectsOfType<Ceto.AddWaveOverlay>()) if (o.enabled) { o.enabled = false; _offB.Add(o); }
                if (_step == 3 || _step == 4)
                    foreach (Ceto.AddFoamTrail o in Object.FindObjectsOfType<Ceto.AddFoamTrail>()) if (o.enabled) { o.enabled = false; _offB.Add(o); }
                if (_step == 5)
                {
                    _ocean = null; OceanState(new StringBuilder(), Camera.main);
                    foreach (Renderer r in _ocean)
                        if (r != null && r.enabled && _under != null && (r.sharedMaterial == _under || r.sharedMaterial.name.StartsWith(_under.name))) { r.enabled = false; _offR.Add(r); }
                }
            }
            catch (System.Exception ex) { Duel.Log("Render test step failed: " + ex.Message); }
            string what = "Render test " + _step + ": switched off " + StepNames[_step] + " (" + _offB.Count + " components, " + _offR.Count + " renderers). Ctrl+F2: next";
            Duel.Log(what);
            try { PlayerFunctions pf = UIFunctions.globaluifunctions.playerfunctions; pf.PlayerMessage(what, pf.messageLogColors["Helm"], "CWMP"); } catch (System.Exception) { }
        }

        public static void Reset() { _offB.Clear(); _offR.Clear(); _step = 0; }

        static string Col(Color c) { return "(" + c.r.ToString("0.00") + "," + c.g.ToString("0.00") + "," + c.b.ToString("0.00") + ")"; }
    }
}
