using System.Collections.Generic;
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
        /// <summary>Set while the game builds a preview model (vessel select, unit reference, campaign map): no decorations
        /// there, they are a surprise for the mission (Raf, 4 Dec).</summary>
        public static bool BuildingPreview;

        static bool InMission(Vessel v)
        {
            if (GameDataManager.playervesselsonlevel != null) foreach (Vessel p in GameDataManager.playervesselsonlevel) if (p == v) return true;
            if (GameDataManager.enemyvesselsonlevel != null) foreach (Vessel p in GameDataManager.enemyvesselsonlevel) if (p == v) return true;
            return false;
        }

        /// <summary>The window's "Holiday cheer?" switch: hats on or off at once on every Permit already built.</summary>
        public static void SetEnabled(bool on)
        {
            Enabled = on;
            if (!on) { foreach (Torpedo t in new List<Torpedo>(_deer.Keys)) Undress(t); }
            _seen.Clear();
            foreach (Vessel v in Object.FindObjectsOfType<Vessel>())
            {
                if (v == null) continue;
                Transform holder = v.meshHolder != null ? v.meshHolder : v.transform;
                Transform hat = holder.Find("CWMP santa hat"), lights = holder.Find("CWMP holiday lights");
                if (!on) { if (hat != null) Object.Destroy(hat.gameObject); if (lights != null) Object.Destroy(lights.gameObject); }
                else if (hat == null && lights == null && InMission(v)) { try { MaybeHat(v.gameObject); } catch (System.Exception) { } }
            }
        }

        public static bool Season
        {
            get { System.DateTime d = System.DateTime.Now; return d.Month == 12 || (d.Month == 1 && d.Day <= 6); }
        }

        static readonly Color HatRed = new Color(0.72f, 0.04f, 0.05f, 1f), HatWhite = new Color(0.95f, 0.95f, 0.93f, 1f);

        public static void MaybeHat(GameObject go)
        {
            if (!Enabled || !Season || go == null || BuildingPreview) return;
            Vessel v = go.GetComponent<Vessel>();
            if (v == null || v.databaseshipdata == null || v.databaseshipdata.shipPrefabName == null) return;
            Transform holder = v.meshHolder != null ? v.meshHolder : go.transform;
            if (v.databaseshipdata.shipPrefabName.Contains("_ff_knox")) { Lights(v, holder); return; }
            if (!v.databaseshipdata.shipPrefabName.Contains("_ssn_permit")) return;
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
            // the mast meshes sit at the hull origin with their offset inside the mesh: use the mesh's centre (Raf, 4 Dec:
            // the hat landed mid-hull when this used the transform's position)
            if (sail != null)
            {
                MeshFilter smf = sail.GetComponent<MeshFilter>();
                Vector3 s = smf != null && smf.sharedMesh != null ? holder.InverseTransformPoint(sail.TransformPoint(smf.sharedMesh.bounds.center)) : holder.InverseTransformPoint(sail.position);
                top = new Vector3(s.x, max.y, s.z);
            }
            else top = new Vector3((min.x + max.x) / 2f, max.y, min.z + (max.z - min.z) * 0.65f);

            // hat A (Raf, 4 Dec): a red tube tapering along a curve that rises, then bends back and down; white fur ring
            // at the base, white bobble on the tip. Sizes in the proportions of the preview (r 0.42, height 1.15).
            float r = length * 0.017f, k = r / 0.42f;
            GameObject hat = new GameObject("CWMP santa hat");
            hat.layer = hull.gameObject.layer;
            hat.transform.SetParent(holder, false);
            // tilted back so the front of the fur ring rests on the sail top instead of cutting into it (Raf, 4 Dec):
            // the hat turns about its front edge, which stays at sail-top height
            const float Tilt = 12f;
            float ring = r * 1.3f; // fur ring outer radius
            hat.transform.localRotation = Quaternion.Euler(-Tilt, 0f, 0f);
            // a little smaller, and narrower across so it fits the sail seen from ahead (Raf, 4 Dec)
            Vector3 size = new Vector3(0.68f, 0.85f, 0.85f);
            hat.transform.localScale = size;
            Vector3 front = hat.transform.localRotation * Vector3.Scale(size, new Vector3(0f, -r * 0.28f, ring)); // lowest front point of the ring
            hat.transform.localPosition = top + new Vector3(0f, 0f, r * 0.25f) - new Vector3(0f, front.y, 0f);

            Vector3 p0 = Vector3.zero, p1 = new Vector3(0f, 1.15f * 0.9f * k, 0f), p2 = new Vector3(0.5f * k, 0.72f * k, -0.55f * k); // tip back and off to the side
            Material red = null, white = null;
            Piece(hat, "hat", Tube(p0, p1, p2, r, 0.18f, 40, 20), HatRed, ref red);
            Piece(hat, "fur", Torus(r * 1.02f, r * 0.28f, 32, 12), HatWhite, ref white);
            Vector3 tip = Bezier(p0, p1, p2, 1f);
            Piece(hat, "bobble", null, HatWhite, ref white, PrimitiveType.Sphere, tip, Vector3.one * (r * 0.84f));
            Duel.Log("~Holiday: Santa hat on " + v.databaseshipdata.shipPrefabName + " (length " + length.ToString("F2") + ", sail top " + top.ToString("F3") + ")");
        }

        // ---------- Christmas lights on the Knox (Raf, 4 Dec): the ship dressed overall, bow to mast top to stern ----------
        static readonly Color[] BulbColors = { new Color(1f, 0.15f, 0.12f), new Color(0.15f, 0.95f, 0.25f), new Color(0.25f, 0.5f, 1f), new Color(1f, 0.82f, 0.2f) };

        static void Lights(Vessel v, Transform holder)
        {
            if (holder.Find("CWMP holiday lights") != null) return;
            MeshFilter hull = null; float hullSize = 0f; Vector3 mast = Vector3.zero; bool haveMast = false; float gunY = float.NaN;
            foreach (MeshFilter mf in holder.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                float s = mf.sharedMesh.bounds.size.sqrMagnitude * mf.transform.lossyScale.sqrMagnitude;
                if (s > hullSize) { hullSize = s; hull = mf; }
                string n = mf.sharedMesh.name.ToLowerInvariant();
                Vector3 p = holder.InverseTransformPoint(mf.transform.position);
                if ((n.Contains("sps") || n.Contains("radar")) && (!haveMast || p.y > mast.y)) { mast = p; haveMast = true; }
                if (n.Contains("127mm_turret")) gunY = p.y;
            }
            if (hull == null) return;
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            Bounds b = hull.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                Vector3 p = holder.InverseTransformPoint(hull.transform.TransformPoint(c));
                min = Vector3.Min(min, p); max = Vector3.Max(max, p);
            }
            float length = max.z - min.z;
            if (!haveMast) mast = new Vector3(0f, max.y, (min.z + max.z) / 2f);
            if (float.IsNaN(gunY)) gunY = max.y * 0.22f;
            Vector3 top = mast + new Vector3(0f, length * 0.01f, 0f);
            Vector3 bow = new Vector3(0f, gunY + length * 0.012f, max.z - length * 0.02f);
            Vector3 stern = new Vector3(0f, gunY * 0.8f, min.z + length * 0.02f);

            GameObject root = new GameObject("CWMP holiday lights");
            root.layer = hull.gameObject.layer;
            root.transform.SetParent(holder, false);
            Material[] mats = new Material[BulbColors.Length];
            Shader unlit = Shader.Find("Sprites/Default");
            float bulb = length * 0.0045f, step = length * 0.022f;
            Material cable = unlit != null ? new Material(unlit) : null;
            if (cable != null) cable.color = new Color(0.08f, 0.08f, 0.07f, 1f);
            int count = 0;
            count += String(root, bow, top, step, bulb, mats, unlit, count, cable);
            count += String(root, top, stern, step, bulb, mats, unlit, count, cable);
            root.AddComponent<Twinkle>().Setup(root.transform, mats);
            Duel.Log("~Holiday: " + count + " Christmas lights on " + v.databaseshipdata.shipPrefabName + " (mast top " + top.ToString("F3") + ", bow " + bow.ToString("F3") + ", stern " + stern.ToString("F3") + ")");
        }

        /// <summary>Bulbs every step from a to b with a slight sag; colours in turn from where the last string ended.</summary>
        static int String(GameObject root, Vector3 a, Vector3 b, float step, float size, Material[] mats, Shader unlit, int first, Material cable)
        {
            int n = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, b) / step));
            float sag = Vector3.Distance(a, b) * 0.03f;
            // the cable the bulbs hang on (Raf, 4 Dec): a thin dark line along the same sagging curve, finer steps
            if (cable != null)
            {
                GameObject line = new GameObject("cable");
                line.layer = root.layer;
                line.transform.SetParent(root.transform, false);
                LineRenderer lr = line.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.sharedMaterial = cable;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                int m = n * 3;
                lr.SetVertexCount(m + 1);
                for (int i = 0; i <= m; i++)
                {
                    float t = i / (float)m;
                    lr.SetPosition(i, Vector3.Lerp(a, b, t) - new Vector3(0f, sag * 4f * t * (1f - t) + size * 0.45f, 0f));
                }
                float w = size * 0.22f * root.transform.lossyScale.y;
                lr.SetWidth(w, w);
            }
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                Vector3 p = Vector3.Lerp(a, b, t) - new Vector3(0f, sag * 4f * t * (1f - t), 0f);
                int ci = (first + i) % BulbColors.Length;
                GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Collider c = g.GetComponent<Collider>();
                if (c != null) Object.DestroyImmediate(c);
                g.name = "bulb " + ci;
                g.layer = root.layer;
                g.transform.SetParent(root.transform, false);
                g.transform.localPosition = p;
                g.transform.localScale = Vector3.one * size;
                Renderer rn = g.GetComponent<Renderer>();
                if (mats[ci] == null)
                {
                    mats[ci] = unlit != null ? new Material(unlit) : new Material(rn.sharedMaterial);
                    mats[ci].color = BulbColors[ci];
                }
                rn.sharedMaterial = mats[ci];
                rn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rn.receiveShadows = false;
            }
            return n + 1;
        }

        // ---------- the Knox's missiles are reindeer (Raf, 4 Dec): Harpoon and ASROC, own and other players' copies ----------
        static readonly Dictionary<int, Vessel> _seen = new Dictionary<int, Vessel>(); // missile instance -> launcher checked
        static readonly Dictionary<Torpedo, List<Renderer>> _deer = new Dictionary<Torpedo, List<Renderer>>();
        static readonly Color DeerBrown = new Color(0.45f, 0.28f, 0.14f), AntlerBrown = new Color(0.28f, 0.18f, 0.09f), NoseRed = new Color(1f, 0.1f, 0.08f);
        static Material _brown, _antler, _nose, _tail;

        /// <summary>Torpedo.Update postfix: a missile fired by a Knox gets a reindeer (once per launch; pooled objects are checked again).</summary>
        public static void CheckMissile(Torpedo t)
        {
            if (!Enabled || !Season || t == null) return;
            int id = t.GetInstanceID();
            Vessel from = t.vesselFiredFrom;
            Vessel was;
            if (_seen.TryGetValue(id, out was) && was == from) return;
            _seen[id] = from;
            if (_deer.ContainsKey(t)) Undress(t); // reused for another launch
            if (from == null || from.databaseshipdata == null || from.databaseshipdata.shipPrefabName == null || !from.databaseshipdata.shipPrefabName.Contains("_ff_knox")) return;
            if (t.databaseweapondata == null || t.databaseweapondata.weaponType != "MISSILE") return;
            Dress(t);
        }

        static void Dress(Torpedo t)
        {
            List<Renderer> hidden = new List<Renderer>();
            Bounds b = new Bounds(Vector3.zero, Vector3.zero); bool any = false;
            List<GameObject> parts = new List<GameObject>();
            if (t.torpedoMeshes != null) parts.AddRange(t.torpedoMeshes);
            if (t.boosterMesh != null) parts.Add(t.boosterMesh);
            foreach (GameObject g in parts)
            {
                if (g == null) continue;
                foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        Bounds mb = mf.sharedMesh.bounds;
                        for (int i = 0; i < 8; i++)
                        {
                            Vector3 c = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
                            Vector3 p = t.transform.InverseTransformPoint(mf.transform.TransformPoint(c));
                            if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                        }
                    }
                    if (r.enabled) { r.enabled = false; hidden.Add(r); }
                }
            }
            float L = any ? Mathf.Max(b.size.z, Mathf.Max(b.size.x, b.size.y)) : 1f;
            Vector3 c0 = any ? b.center : Vector3.zero;
            GameObject deer = new GameObject("CWMP reindeer");
            deer.layer = t.gameObject.layer;
            deer.transform.SetParent(t.transform, false);
            deer.transform.localPosition = c0;
            if (_brown == null)
            {
                GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Material std = tmp.GetComponent<Renderer>().sharedMaterial;
                Object.DestroyImmediate(tmp);
                _brown = new Material(std); _brown.color = DeerBrown;
                _antler = new Material(std); _antler.color = AntlerBrown;
                _tail = new Material(std); _tail.color = HatWhite;
                Shader unlit = Shader.Find("Sprites/Default");
                _nose = unlit != null ? new Material(unlit) : new Material(std); _nose.color = NoseRed; // glows: Rudolph
            }
            // a reindeer in full flight, nose forward (+z), as long as the missile
            Part(deer, PrimitiveType.Sphere, _brown, new Vector3(0f, 0f, 0f), new Vector3(0.22f, 0.22f, 0.55f) * L, Vector3.zero);           // body
            Part(deer, PrimitiveType.Sphere, _brown, new Vector3(0f, 0.13f, 0.24f) * L, new Vector3(0.1f, 0.2f, 0.1f) * L, new Vector3(35f, 0f, 0f)); // neck
            Part(deer, PrimitiveType.Sphere, _brown, new Vector3(0f, 0.24f, 0.33f) * L, new Vector3(0.13f, 0.12f, 0.2f) * L, Vector3.zero);    // head
            Part(deer, PrimitiveType.Sphere, _nose, new Vector3(0f, 0.22f, 0.44f) * L, Vector3.one * 0.065f * L, Vector3.zero);                 // red nose
            for (int s = -1; s <= 1; s += 2)
            {
                Part(deer, PrimitiveType.Cylinder, _antler, new Vector3(0.05f * s, 0.35f, 0.29f) * L, new Vector3(0.022f, 0.07f, 0.022f) * L, new Vector3(-15f, 0f, -30f * s)); // antler
                Part(deer, PrimitiveType.Cylinder, _antler, new Vector3(0.1f * s, 0.43f, 0.29f) * L, new Vector3(0.018f, 0.045f, 0.018f) * L, new Vector3(-20f, 0f, 20f * s)); // tine
                Part(deer, PrimitiveType.Cylinder, _antler, new Vector3(0.07f * s, 0.41f, 0.25f) * L, new Vector3(0.016f, 0.035f, 0.016f) * L, new Vector3(-60f, 0f, -10f * s)); // back tine
                Part(deer, PrimitiveType.Cylinder, _brown, new Vector3(0.07f * s, -0.12f, 0.2f) * L, new Vector3(0.04f, 0.1f, 0.04f) * L, new Vector3(-60f, 0f, 0f));  // front leg, stretched forward
                Part(deer, PrimitiveType.Cylinder, _brown, new Vector3(0.07f * s, -0.12f, -0.2f) * L, new Vector3(0.04f, 0.1f, 0.04f) * L, new Vector3(60f, 0f, 0f)); // hind leg, stretched back
                Part(deer, PrimitiveType.Sphere, _brown, new Vector3(0.05f * s, 0.32f, 0.3f) * L, new Vector3(0.03f, 0.05f, 0.02f) * L, new Vector3(0f, 0f, 30f * s)); // ear
            }
            Part(deer, PrimitiveType.Sphere, _tail, new Vector3(0f, 0.06f, -0.29f) * L, Vector3.one * 0.06f * L, Vector3.zero);                 // tail
            _deer[t] = hidden;
            Duel.Log("~Holiday: a " + t.databaseweapondata.weaponName + " from a Knox is a reindeer (length " + L.ToString("F3") + ")");
        }

        static void Part(GameObject parent, PrimitiveType type, Material mat, Vector3 pos, Vector3 scale, Vector3 euler)
        {
            GameObject g = GameObject.CreatePrimitive(type);
            Collider c = g.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            g.layer = parent.layer;
            g.transform.SetParent(parent.transform, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = scale;
            Renderer r = g.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Undress(Torpedo t)
        {
            List<Renderer> hidden;
            if (!_deer.TryGetValue(t, out hidden)) return;
            _deer.Remove(t);
            if (t == null) return;
            foreach (Renderer r in hidden) if (r != null) r.enabled = true;
            Transform d = t.transform.Find("CWMP reindeer");
            if (d != null) Object.Destroy(d.gameObject);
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
    /// <summary>The lights twinkle: every 0.7 s one of the four colours dims, in turn.</summary>
    public class Twinkle : MonoBehaviour
    {
        Material[] _mats; Color[] _base; float _next; int _dim;
        public void Setup(Transform root, Material[] mats)
        {
            _mats = mats; _base = new Color[mats.Length];
            for (int i = 0; i < mats.Length; i++) if (mats[i] != null) _base[i] = mats[i].color;
        }
        void Update()
        {
            if (_mats == null || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.7f;
            _dim = (_dim + 1) % _mats.Length;
            for (int i = 0; i < _mats.Length; i++)
                if (_mats[i] != null) _mats[i].color = i == _dim ? _base[i] * 0.25f : _base[i];
        }
    }

    [HarmonyPatch(typeof(LevelLoadManager), "BackgroundMuseumRender")]
    static class Patch_Museum_NoDecorations
    {
        static void Prefix() { Holiday.BuildingPreview = true; }
        static void Postfix() { Holiday.BuildingPreview = false; }
    }

    [HarmonyPatch(typeof(CampaignManager), "SetCampaignPrefab")]
    static class Patch_CampaignPrefab_NoDecorations
    {
        static void Prefix() { Holiday.BuildingPreview = true; }
        static void Postfix() { Holiday.BuildingPreview = false; }
    }

    [HarmonyPatch(typeof(Torpedo), "Update")]
    static class Patch_Torpedo_Update_Reindeer
    {
        static void Postfix(Torpedo __instance)
        {
            try { Holiday.CheckMissile(__instance); } catch (System.Exception) { }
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
