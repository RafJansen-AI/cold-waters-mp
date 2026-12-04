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

        /// <summary>The window's "Holiday cheer?" switch: hats on or off at once on every Permit already built.</summary>
        public static void SetEnabled(bool on)
        {
            Enabled = on;
            foreach (Vessel v in Object.FindObjectsOfType<Vessel>())
            {
                if (v == null) continue;
                Transform holder = v.meshHolder != null ? v.meshHolder : v.transform;
                Transform hat = holder.Find("CWMP santa hat");
                if (!on && hat != null) Object.Destroy(hat.gameObject);
                else if (on && hat == null) { try { MaybeHat(v.gameObject); } catch (System.Exception) { } }
            }
        }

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

            // hat A (Raf, 4 Dec): a red tube tapering along a curve that rises, then bends back and down; white fur ring
            // at the base, white bobble on the tip. Sizes in the proportions of the preview (r 0.42, height 1.15).
            float r = length * 0.017f, k = r / 0.42f;
            GameObject hat = new GameObject("CWMP santa hat");
            hat.layer = hull.gameObject.layer;
            hat.transform.SetParent(holder, false);
            hat.transform.localPosition = top - new Vector3(0f, r * 0.15f, 0f); // sits down on the sail a little

            Vector3 p0 = Vector3.zero, p1 = new Vector3(0f, 1.15f * 0.9f * k, 0f), p2 = new Vector3(0f, 0.75f * k, -0.75f * k); // tip towards the stern (-z)
            Material red = null, white = null;
            Piece(hat, "hat", Tube(p0, p1, p2, r, 0.18f, 40, 20), HatRed, ref red);
            Piece(hat, "fur", Torus(r * 1.02f, r * 0.28f, 32, 12), HatWhite, ref white);
            Vector3 tip = Bezier(p0, p1, p2, 1f);
            Piece(hat, "bobble", null, HatWhite, ref white, PrimitiveType.Sphere, tip, Vector3.one * (r * 0.84f));
            Duel.Log("~Holiday: Santa hat on " + v.databaseshipdata.shipPrefabName + " (length " + length.ToString("F2") + ", sail top " + top.ToString("F3") + ")");
        }

        /// <summary>One part of the hat: our own mesh, or a primitive (its collider removed: no hits, no raycasts).
        /// The material is a copy of the primitive default material in the part's colour, shared per colour.</summary>
        static void Piece(GameObject parent, string name, Mesh mesh, Color col, ref Material mat) { Piece(parent, name, mesh, col, ref mat, PrimitiveType.Sphere, Vector3.zero, Vector3.one); }

        static void Piece(GameObject parent, string name, Mesh mesh, Color col, ref Material mat, PrimitiveType prim, Vector3 pos, Vector3 scale)
        {
            GameObject g = GameObject.CreatePrimitive(prim);
            Collider c = g.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            g.name = name;
            g.layer = parent.layer;
            g.transform.SetParent(parent.transform, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            if (mesh != null) g.GetComponent<MeshFilter>().sharedMesh = mesh;
            Renderer rn = g.GetComponent<Renderer>();
            if (mat == null) { mat = new Material(rn.sharedMaterial); mat.color = col; }
            rn.sharedMaterial = mat;
            rn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t) { float u = 1f - t; return u * u * a + 2f * u * t * b + t * t * c; }

        /// <summary>A tube along the quadratic curve a-b-c (in the y-z plane), radius r at the base tapering to r * rEnd.</summary>
        static Mesh Tube(Vector3 a, Vector3 b, Vector3 c, float r, float rEnd, int n, int s)
        {
            Vector3[] v = new Vector3[(n + 1) * (s + 1)];
            int[] tri = new int[n * s * 6];
            Vector3 side = Vector3.right;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                Vector3 p = Bezier(a, b, c, t);
                Vector3 tan = (2f * (1f - t) * (b - a) + 2f * t * (c - b)).normalized;
                Vector3 nn = Vector3.Cross(tan, side).normalized;
                float rad = r * (1f - (1f - rEnd) * Mathf.Pow(t, 0.9f));
                for (int j = 0; j <= s; j++)
                {
                    float ang = j * Mathf.PI * 2f / s;
                    v[i * (s + 1) + j] = p + rad * (Mathf.Cos(ang) * nn + Mathf.Sin(ang) * side);
                }
            }
            int q = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < s; j++)
                {
                    int p0 = i * (s + 1) + j, p1 = p0 + s + 1;
                    tri[q++] = p0; tri[q++] = p1; tri[q++] = p0 + 1;
                    tri[q++] = p1; tri[q++] = p1 + 1; tri[q++] = p0 + 1;
                }
            return TwoSided(v, tri, "CWMP santa hat");
        }

        /// <summary>A ring in the x-z plane: radius big, tube radius small.</summary>
        static Mesh Torus(float big, float small, int nu, int nv)
        {
            Vector3[] v = new Vector3[(nu + 1) * (nv + 1)];
            int[] tri = new int[nu * nv * 6];
            for (int i = 0; i <= nu; i++)
            {
                float u = i * Mathf.PI * 2f / nu;
                Vector3 radial = new Vector3(Mathf.Cos(u), 0f, Mathf.Sin(u));
                for (int j = 0; j <= nv; j++)
                {
                    float w = j * Mathf.PI * 2f / nv;
                    v[i * (nv + 1) + j] = radial * big + small * (Mathf.Cos(w) * radial + Mathf.Sin(w) * Vector3.up);
                }
            }
            int q = 0;
            for (int i = 0; i < nu; i++)
                for (int j = 0; j < nv; j++)
                {
                    int p0 = i * (nv + 1) + j, p1 = p0 + nv + 1;
                    tri[q++] = p0; tri[q++] = p1; tri[q++] = p0 + 1;
                    tri[q++] = p1; tri[q++] = p1 + 1; tri[q++] = p0 + 1;
                }
            return TwoSided(v, tri, "CWMP santa hat fur");
        }

        /// <summary>Both windings, each on its own copy of the vertices, so whichever faces outward also has outward
        /// normals (RecalculateNormals follows the winding), and the shape looks right from outside either way.</summary>
        static Mesh TwoSided(Vector3[] v, int[] tri, string name)
        {
            Vector3[] v2 = new Vector3[v.Length * 2];
            int[] t2 = new int[tri.Length * 2];
            for (int i = 0; i < v.Length; i++) { v2[i] = v[i]; v2[i + v.Length] = v[i]; }
            for (int i = 0; i < tri.Length; i += 3)
            {
                t2[i] = tri[i]; t2[i + 1] = tri[i + 1]; t2[i + 2] = tri[i + 2];
                t2[tri.Length + i] = tri[i] + v.Length; t2[tri.Length + i + 1] = tri[i + 2] + v.Length; t2[tri.Length + i + 2] = tri[i + 1] + v.Length;
            }
            Mesh m = new Mesh();
            m.name = name;
            m.vertices = v2;
            m.triangles = t2;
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
