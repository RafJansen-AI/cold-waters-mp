// Cold Waters MP - guard against vessels with an invalid (NaN/Infinity) position or rotation.
// 4v4 on 5 Dec: in one player's game a sinking Los Angeles puppet (sunk at crush depth) got a NaN transform; Unity then
// logged 13 collider errors a frame (72,000 in 3 min) and that game lagged until the mission ended (ping shown 1500 ms).
// The other games, with the same network states, were fine, so the bad value came from that game's own frames.
// Every frame (LateUpdate, before the next physics step) each non-player vessel in the mission is checked: a bad one is
// put back at its last good pose and logged once. A sinking vessel that goes bad again is hidden for the rest of the
// mission (Raf, 5 Dec: a sinking sub is cosmetic), which stops its errors for good. C# 5 / .NET 3.5.
using System.Collections.Generic;
using UnityEngine;

namespace ColdWatersMP
{
    public static class NanGuard
    {
        class Pose { public Vector3 Pos; public Quaternion Rot; public bool Have; public int Bad; public bool Hidden; }
        static readonly Dictionary<Vessel, Pose> _poses = new Dictionary<Vessel, Pose>();

        public static bool Ok(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
        public static bool Ok(Vector3 v) { return Ok(v.x) && Ok(v.y) && Ok(v.z); }
        public static bool Ok(Vector2 v) { return Ok(v.x) && Ok(v.y); }
        public static bool Ok(Quaternion q) { return Ok(q.x) && Ok(q.y) && Ok(q.z) && Ok(q.w); }

        public static void Reset() { _poses.Clear(); }

        public static void LateUpdate()
        {
            if (!Duel.InDuel) { if (_poses.Count > 0) _poses.Clear(); return; }
            Vessel[] list = GameDataManager.enemyvesselsonlevel;
            if (list == null) return;
            for (int i = 0; i < list.Length; i++)
            {
                Vessel v = list[i];
                if (v == null) continue;
                Pose p;
                if (!_poses.TryGetValue(v, out p)) { p = new Pose(); _poses[v] = p; }
                if (p.Hidden) continue;
                Transform tr = v.transform;
                if (Ok(tr.position) && Ok(tr.rotation) && Ok(tr.localScale)) { p.Pos = tr.position; p.Rot = tr.rotation; p.Have = true; continue; }
                p.Bad++;
                string name = v.databaseshipdata != null ? v.databaseshipdata.shipPrefabName : v.name;
                if (p.Bad == 1)
                    Duel.Log("WARNING: vessel " + i + " (" + name + ", " + Kind(v) + (v.isSinking ? ", sinking" : "") + ") has an invalid position or rotation "
                        + tr.position + " " + tr.eulerAngles + "; last good " + (p.Have ? p.Pos.ToString() + ", depth " + ((1000f - p.Pos.y) * 75.13f / 3f).ToString("F0") + " ft" : "none") + ". Put back.");
                if (v.isSinking && p.Bad >= 2) { Hide(v, p, i, name); continue; }
                if (p.Have) { tr.position = p.Pos; tr.rotation = p.Rot; }
                else { tr.position = new Vector3(0f, 1000f, 0f); tr.rotation = Quaternion.identity; }
                if (!Ok(tr.localScale)) tr.localScale = Vector3.one;
                if (p.Bad == 50 && !v.isSinking) Duel.Log("WARNING: vessel " + i + " (" + name + ") keeps getting an invalid position (50 times); still putting it back");
            }
        }

        static string Kind(Vessel v)
        {
            foreach (Opponent o in Duel.InGame) if (o.Puppet == v) return o.Label + "'s puppet";
            try { if (Ghosts.IsGhost(v)) return "decoy ghost"; if (Ambient.IsNeutral(v)) return "neutral"; } catch (System.Exception) { }
            return "other";
        }

        /// <summary>A sinking vessel that keeps breaking: switch it off for the rest of the mission (its colliders, renderers,
        /// sounds and scripts go with it), parked at its last good pose.</summary>
        static void Hide(Vessel v, Pose p, int i, string name)
        {
            p.Hidden = true;
            Transform tr = v.transform;
            if (p.Have) { tr.position = p.Pos; tr.rotation = p.Rot; }
            else tr.position = new Vector3(0f, -5000f, 0f);
            if (!Ok(tr.localScale)) tr.localScale = Vector3.one;
            try { v.gameObject.SetActive(false); }
            catch (System.Exception ex) { Duel.Log("~Hiding vessel " + i + " failed: " + ex.Message); }
            Duel.Log("Vessel " + i + " (" + name + ") is sinking with an invalid position: model hidden for the rest of the mission");
        }
    }
}
