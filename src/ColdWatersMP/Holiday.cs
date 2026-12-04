// Cold Waters MP - a Santa hat on the Permit's sail over the holidays (Raf, 4 Dec 2026). C# 5 / .NET 3.5.
// Built from plain shapes when the game builds a Permit (VesselBuilder.CreateVessel: missions, vessel select, unit
// reference), 1 Dec to 6 Jan only, config [Display] HolidayHat. Child of the vessel's mesh holder, so it hides with the
// vessel (unseen contact, decoy look); no colliders, so it changes nothing in play.
using HarmonyLib;
using UnityEngine;

namespace ColdWatersMP
{
    public static class Holiday
    {
        public static bool Enabled = true;

        public static bool Season
        {
            get { System.DateTime d = System.DateTime.Now; return d.Month == 12 || (d.Month == 1 && d.Day <= 6); }
        }

        static readonly Color HatRed = new Color(0.72f, 0.04f, 0.05f, 1f), HatWhite = new Color(0.95f, 0.95f, 0.93f, 1f);

        public static void MaybeHat(GameObject go)
        {
            if (!Enabled || !Season || go == null) return;
            Vessel v = go.GetComponent<Vessel>();
            if (v == null || v.databaseshipdata == null || v.databaseshipdata.shipPrefabName == null) return;
            if (!v.databaseshipdata.shipPrefabName.Contains("_ssn_permit")) return;
            Transform holder = v.meshHolder != null ? v.meshHolder : go.transform;
            if (holder.Find("CWMP santa hat") != null) return;

            // the hull (largest mesh) gives the length and the top of the sail; the periscope or sail planes its x/z
            MeshFilter hull = null; float hullSize = 0f; Transform sail = null;
            foreach (MeshFilter mf in holder.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                float s = mf.sharedMesh.bounds.size.sqrMagnitude * mf.transform.lossyScale.sqrMagnitude;
                if (s > hullSize) { hullSize = s; hull = mf; }
                string n = mf.sharedMesh.name.ToLowerInvariant();
                if (sail == null && n.Contains("periscope")) sail = mf.transform;
            }
            if (sail == null)
                foreach (MeshFilter mf in holder.GetComponentsInChildren<MeshFilter>(true))
                    if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name.ToLowerInvariant().Contains("sailplanes")) { sail = mf.transform; break; }
            if (hull == null) return;
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            Bounds b = hull.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                Vector3 p = holder.InverseTransformPoint(hull.transform.TransformPoint(c));
                min = Vector3.Min(min, p); max = Vector3.Max(max, p);
            }
            float length = Mathf.Max(max.z - min.z, max.x - min.x);
            Vector3 top;
            if (sail != null) { Vector3 s = holder.InverseTransformPoint(sail.position); top = new Vector3(s.x, max.y, s.z); }
            else top = new Vector3((min.x + max.x) / 2f, max.y, min.z + (max.z - min.z) * 0.65f);

            float h = length * 0.055f, r = length * 0.017f;
            GameObject hat = new GameObject("CWMP santa hat");
            hat.layer = hull.gameObject.layer;
            hat.transform.SetParent(holder, false);
            hat.transform.localPosition = top - new Vector3(0f, h * 0.08f, 0f); // sits down on the sail a little
            hat.transform.localRotation = Quaternion.Euler(-18f, 0f, 0f);       // leans back, towards the stern

            Material red = null, white = null;
            // brim: a flat white cylinder
            GameObject brim = Shape(PrimitiveType.Cylinder, hat, new Vector3(0f, h * 0.04f, 0f), new Vector3(r * 2.35f, h * 0.06f, r * 2.35f), HatWhite, ref white);
            // the hat: a red cone
            GameObject cone = new GameObject("cone");
            cone.layer = hat.layer;
            cone.transform.SetParent(hat.transform, false);
            cone.AddComponent<MeshFilter>().sharedMesh = Cone(r, h, 24);
            MeshRenderer cr = cone.AddComponent<MeshRenderer>();
            if (red == null) { red = new Material(brim.GetComponent<Renderer>().sharedMaterial); red.color = HatRed; }
            cr.sharedMaterial = red;
            cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // bobble on the tip
            Shape(PrimitiveType.Sphere, hat, new Vector3(0f, h, 0f), Vector3.one * (r * 0.75f), HatWhite, ref white);
            Duel.Log("~Holiday: Santa hat on " + v.databaseshipdata.shipPrefabName + " (length " + length.ToString("F2") + ", sail top " + top.ToString("F3") + ")");
        }

        static GameObject Shape(PrimitiveType type, GameObject parent, Vector3 pos, Vector3 scale, Color col, ref Material mat)
        {
            GameObject g = GameObject.CreatePrimitive(type);
            Collider c = g.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c); // no hits, no raycasts
            g.layer = parent.layer;
            g.transform.SetParent(parent.transform, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            Renderer rn = g.GetComponent<Renderer>();
            if (mat == null) { mat = new Material(rn.sharedMaterial); mat.color = col; }
            rn.sharedMaterial = mat;
            rn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g;
        }

        /// <summary>An open cone, both sides drawn: base circle of radius r at y = 0, tip at y = h.</summary>
        static Mesh Cone(float r, float h, int n)
        {
            // outside and inside get their own vertices, so each side has its own normals
            Vector3[] v = new Vector3[(n + 1) * 2];
            int[] tri = new int[n * 6];
            for (int side = 0; side < 2; side++)
            {
                int o = side * (n + 1);
                v[o + n] = new Vector3(0f, h, 0f);
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2f / n;
                    v[o + i] = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                    int k = (side * n + i) * 3, j = (i + 1) % n;
                    if (side == 0) { tri[k] = o + i; tri[k + 1] = o + n; tri[k + 2] = o + j; }
                    else { tri[k] = o + j; tri[k + 1] = o + n; tri[k + 2] = o + i; }
                }
            }
            Mesh m = new Mesh();
            m.name = "CWMP santa hat cone";
            m.vertices = v;
            m.triangles = tri;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    [HarmonyPatch(typeof(VesselBuilder), "CreateVessel")]
    static class Patch_CreateVessel_Holiday
    {
        static void Postfix(GameObject __result)
        {
            try { Holiday.MaybeHat(__result); } catch (System.Exception ex) { Duel.Log("~Holiday hat failed: " + ex.Message); }
        }
    }
}
