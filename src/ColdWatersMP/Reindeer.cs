// Cold Waters MP - the reindeer the Knox's missiles fly as (Raf, 4 Dec 2026). C# 5 / .NET 3.5.
// A sculpted model instead of stacked primitives: every shape is a tube lofted along a curve with its own
// cross-sections (body, neck, head, antlers with tines, jointed legs), smooth-shaded, coloured through one small
// palette texture so the coat can fade to a cream belly. The legs are separate pieces and gallop.
// The shapes use only Vector3/Vector2/Color/Mathf, so tools\reindeer-preview can compile this same file outside
// the game (CWMP_PREVIEW) and draw exactly what the game will show.
using System.Collections.Generic;
using UnityEngine;

namespace ColdWatersMP
{
    public static class Reindeer
    {
        public class Part { public string Name; public Vector3[] V; public Vector2[] UV; public int[] Tri; }

        // parts, in the order Parts() returns them
        public const int Body = 0, Nose = 1, Glow = 2, FrontUpper = 3, FrontLower = 4, HindUpper = 5, HindLower = 6;

        /// <summary>Model units are missile lengths; the model is a little under one unit long, so scale it up to fill
        /// the missile, and shift it back so its middle (not its shoulder) sits on the missile's middle.</summary>
        public const float Scale = 1.12f;
        public static readonly Vector3 Offset = new Vector3(0f, 0.02f, -0.1f);
        public const float Strides = 2.4f; // gallop strides a second

        // where the legs hinge (x is mirrored for the other side), and the knee below each hinge
        public static readonly Vector3 FrontPivot = new Vector3(0.068f, -0.05f, 0.185f), HindPivot = new Vector3(0.072f, -0.03f, -0.215f);
        public static readonly Vector3 FrontKnee = new Vector3(0f, -0.15f, 0f), HindKnee = new Vector3(0f, -0.16f, 0f);

        // ---------- colours: one row of cells; 0-4 are a ramp the coat blends along, the rest are flat colours ----------
        public const int Cells = 16;
        const float Dark = 0f, Coat = 1f, Tan = 2f, Cream = 3f, White = 4f, AntlerDark = 5f, AntlerPale = 7f, Hoof = 8f, Red = 9f, Gold = 10f, Black = 11f;
        public static readonly Color[] Palette =
        {
            new Color(0.22f, 0.12f, 0.06f), new Color(0.47f, 0.29f, 0.14f), new Color(0.68f, 0.50f, 0.32f), new Color(0.91f, 0.85f, 0.73f),
            new Color(0.97f, 0.96f, 0.93f), new Color(0.50f, 0.38f, 0.24f), new Color(0.80f, 0.70f, 0.52f), new Color(0.94f, 0.90f, 0.78f),
            new Color(0.09f, 0.07f, 0.06f), new Color(0.74f, 0.05f, 0.06f), new Color(0.96f, 0.74f, 0.16f), new Color(0.03f, 0.03f, 0.03f),
            new Color(0.97f, 0.96f, 0.93f), new Color(0.97f, 0.96f, 0.93f), new Color(0.97f, 0.96f, 0.93f), new Color(0.97f, 0.96f, 0.93f)
        };
        public static readonly Color NoseRed = new Color(1f, 0.1f, 0.08f, 1f), GlowRed = new Color(1f, 0.15f, 0.1f, 0.22f);

        /// <summary>Leg angles in degrees at a point in the stride (phase 0..1): how far the upper leg swings forward
        /// from straight down, and how far the lower leg bends from the upper one (front knees fold back, hocks forward).
        /// A flying gallop: front legs reach forward as the hind legs stretch back, then all four gather under the belly.</summary>
        public static void Pose(float phase, bool hind, out float upper, out float lower)
        {
            float a = phase * Mathf.PI * 2f, s = Mathf.Sin(a);
            if (!hind) { upper = 20f + 48f * s; lower = -(56f - 48f * Mathf.Sin(a - 0.45f)); }
            else { upper = -20f - 42f * s; lower = 30f - 24f * Mathf.Sin(a - 0.25f); }
        }

        // ---------- the shapes ----------
        delegate Vector3 Path(float t);
        delegate Vector3 Ring(float t);                       // x = half width, y = radius on the "up" side, z = on the other
        delegate float Shade(float t, float sin, float cos);  // palette cell (may be fractional on the ramp)

        class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> tri = new List<int>();

            /// <summary>A closed tube along path: n steps, s points round; side is the direction the width lies in.</summary>
            public void Tube(Path path, Ring ring, Shade shade, int n, int s, Vector3 side)
            {
                int first = v.Count, t0 = tri.Count;
                Vector3 right = side;
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n;
                    Vector3 p = path(t);
                    Vector3 tan = (path(Mathf.Min(1f, t + 0.01f)) - path(Mathf.Max(0f, t - 0.01f))).normalized;
                    right = (right - tan * Vector3.Dot(right, tan)).normalized;
                    Vector3 up = Vector3.Cross(tan, right);
                    Vector3 r = ring(t);
                    for (int j = 0; j < s; j++)
                    {
                        float ang = j * Mathf.PI * 2f / s, c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                        v.Add(p + right * (r.x * c) + up * ((sn >= 0f ? r.y : r.z) * sn));
                        uv.Add(new Vector2((shade(t, sn, c) + 0.5f) / Cells, 0.5f));
                    }
                }
                int a = v.Count; v.Add(path(0f)); uv.Add(new Vector2((shade(0f, 0f, 0f) + 0.5f) / Cells, 0.5f));
                int b = v.Count; v.Add(path(1f)); uv.Add(new Vector2((shade(1f, 0f, 0f) + 0.5f) / Cells, 0.5f));
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < s; j++)
                    {
                        int p0 = first + i * s + j, p1 = first + i * s + (j + 1) % s, q0 = p0 + s, q1 = p1 + s;
                        tri.Add(p0); tri.Add(q0); tri.Add(p1);
                        tri.Add(p1); tri.Add(q0); tri.Add(q1);
                    }
                for (int j = 0; j < s; j++)
                {
                    int j1 = (j + 1) % s;
                    tri.Add(a); tri.Add(first + j); tri.Add(first + j1);
                    tri.Add(b); tri.Add(first + n * s + j1); tri.Add(first + n * s + j);
                }
                // faces outward whichever way the path ran: a closed shape wound outward has a positive volume
                float vol = 0f;
                for (int i = t0; i < tri.Count; i += 3) vol += Vector3.Dot(v[tri[i]], Vector3.Cross(v[tri[i + 1]], v[tri[i + 2]]));
                if (vol < 0f) for (int i = t0; i < tri.Count; i += 3) { int x = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = x; }
            }

            public void Ball(Vector3 c, Vector3 r, float cell, int n, int s)
            {
                Tube(delegate(float t) { return c + new Vector3(0f, 0f, -Mathf.Cos(t * Mathf.PI) * r.z); },
                     delegate(float t) { float k = Mathf.Sin(t * Mathf.PI); return new Vector3(r.x * k, r.y * k, r.y * k); },
                     delegate(float t, float sn, float cs) { return cell; }, n, s, Vector3.right);
            }

            public Part ToPart(string name)
            {
                Part p = new Part();
                p.Name = name; p.V = v.ToArray(); p.UV = uv.ToArray(); p.Tri = tri.ToArray();
                return p;
            }
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float Mix(float a, float b, float t) { return a + (b - a) * t; }
        static Vector3 Bez(Vector3 a, Vector3 b, Vector3 c, float t) { float u = 1f - t; return a * (u * u) + b * (2f * u * t) + c * (t * t); }
        static Vector3 Bez(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) { float u = 1f - t; return a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t); }

        /// <summary>A smooth curve through evenly spaced keys (Catmull-Rom), t 0..1 over the whole list.</summary>
        static float Key(float[] k, float t)
        {
            float x = t * (k.Length - 1);
            int i = Mathf.Clamp((int)x, 0, k.Length - 2);
            float f = x - i, p0 = k[Mathf.Max(i - 1, 0)], p1 = k[i], p2 = k[i + 1], p3 = k[Mathf.Min(i + 2, k.Length - 1)];
            return 0.5f * (2f * p1 + (p2 - p0) * f + (2f * p0 - 5f * p1 + 4f * p2 - p3) * f * f + (3f * p1 - p0 - 3f * p2 + p3) * f * f * f);
        }

        // body, tail to chest: where each cross-section sits (z, height) and its half width, radius above, radius below
        static readonly float[] BZ = { -0.335f, -0.31f, -0.24f, -0.14f, -0.04f, 0.07f, 0.16f, 0.225f, 0.275f, 0.295f };
        static readonly float[] BY = { 0.04f, 0.032f, 0.02f, 0.014f, 0.006f, 0f, 0.005f, 0.015f, 0.03f, 0.036f };
        static readonly float[] BW = { 0.01f, 0.068f, 0.104f, 0.096f, 0.098f, 0.108f, 0.108f, 0.088f, 0.05f, 0.01f };
        static readonly float[] BT = { 0.01f, 0.058f, 0.086f, 0.078f, 0.077f, 0.082f, 0.09f, 0.082f, 0.05f, 0.01f };
        static readonly float[] BB = { 0.01f, 0.064f, 0.1f, 0.082f, 0.09f, 0.114f, 0.12f, 0.1f, 0.06f, 0.01f };
        static Vector3 BodyPath(float t) { return new Vector3(0f, Key(BY, t), Key(BZ, t)); }
        static Vector3 BodyRing(float t) { return new Vector3(Mathf.Max(0.004f, Key(BW, t)), Mathf.Max(0.004f, Key(BT, t)), Mathf.Max(0.004f, Key(BB, t))); }

        static readonly Vector3 N0 = new Vector3(0f, 0.045f, 0.21f), N1 = new Vector3(0f, 0.17f, 0.265f), N2 = new Vector3(0f, 0.262f, 0.338f);
        static Vector3 NeckPath(float t) { return Bez(N0, N1, N2, t); }
        static Vector3 NeckRing(float t) { return new Vector3(Mix(0.076f, 0.044f, t), Mix(0.078f, 0.046f, t), Mix(0.1f, 0.05f, t)); }

        static readonly Vector3 H0 = new Vector3(0f, 0.27f, 0.312f), H1 = new Vector3(0f, 0.205f, 0.5f);
        static readonly float[] HW = { 0.012f, 0.04f, 0.05f, 0.047f, 0.039f, 0.034f, 0.032f, 0.029f, 0.012f };
        static readonly float[] HT = { 0.012f, 0.038f, 0.047f, 0.043f, 0.035f, 0.03f, 0.028f, 0.026f, 0.012f };
        static readonly float[] HB = { 0.012f, 0.036f, 0.046f, 0.047f, 0.041f, 0.036f, 0.033f, 0.029f, 0.012f };

        static List<Part> _parts;

        /// <summary>The seven pieces: body (with head, antlers, harness, tail), nose, nose glow, and the four leg
        /// segments, each leg segment hanging down from its own hinge at the origin. Built once.</summary>
        public static List<Part> Parts()
        {
            if (_parts != null) return _parts;
            List<Part> parts = new List<Part>();
            Builder b = new Builder();

            // body: darker along the back, cream belly, white rump and chest
            b.Tube(BodyPath, BodyRing, delegate(float t, float sn, float cs)
            {
                float s = Coat - 0.5f * Smooth(0.45f, 0.95f, sn);
                s = Mix(s, Cream, Smooth(-0.2f, -0.8f, sn));
                s = Mix(s, White, Smooth(0.2f, 0.07f, t));
                return Mix(s, 3.4f, Smooth(0.72f, 0.92f, t) * Smooth(0.5f, -0.3f, sn));
            }, 36, 20, Vector3.right);

            // neck with the white ruff down its front
            b.Tube(NeckPath, NeckRing, delegate(float t, float sn, float cs)
            {
                return Mix(Coat - 0.35f * Smooth(0.5f, 0.95f, sn), 3.4f, Smooth(0.35f, -0.6f, sn));
            }, 12, 16, Vector3.right);

            // head: pale muzzle and jaw
            b.Tube(delegate(float t) { return Vector3.Lerp(H0, H1, t); },
                   delegate(float t) { return new Vector3(Key(HW, t), Key(HT, t), Key(HB, t)); },
                   delegate(float t, float sn, float cs)
                   {
                       float s = Mix(Coat, 2.7f, Smooth(0.5f, 0.92f, t));
                       return Mix(s, Cream, Smooth(-0.35f, -0.9f, sn) * Smooth(0.15f, 0.4f, t));
                   }, 18, 16, Vector3.right);

            // tail: a short white upturned tuft
            Vector3 t0 = new Vector3(0f, 0.055f, -0.3f), t1 = new Vector3(0f, 0.1f, -0.355f), t2 = new Vector3(0f, 0.15f, -0.35f);
            b.Tube(delegate(float t) { return Bez(t0, t1, t2, t); },
                   delegate(float t) { float r = 0.004f + 0.028f * Mathf.Sin(Mathf.PI * (0.2f + 0.8f * t)); return new Vector3(r, r * 0.8f, r * 0.8f); },
                   delegate(float t, float sn, float cs) { return White; }, 8, 10, Vector3.right);

            // collar and bell
            b.Tube(delegate(float t) { return NeckPath(Mix(0.3f, 0.43f, t)); },
                   delegate(float t) { return NeckRing(Mix(0.3f, 0.43f, t)) * 1.14f + new Vector3(0.004f, 0.004f, 0.004f); },
                   delegate(float t, float sn, float cs) { return Red; }, 2, 20, Vector3.right);
            {
                Vector3 p = NeckPath(0.365f), tan = (NeckPath(0.375f) - NeckPath(0.355f)).normalized, up = Vector3.Cross(tan, Vector3.right);
                b.Ball(p - up * (NeckRing(0.365f).z * 1.14f + 0.02f), Vector3.one * 0.026f, Gold, 8, 12);
            }

            // harness girth behind the shoulders, three bells a side
            const float G0 = 0.588f, G1 = 0.628f;
            b.Tube(delegate(float t) { return BodyPath(Mix(G0, G1, t)); },
                   delegate(float t) { return BodyRing(Mix(G0, G1, t)) * 1.03f + new Vector3(0.004f, 0.004f, 0.004f); },
                   delegate(float t, float sn, float cs) { return Red; }, 2, 24, Vector3.right);
            {
                Vector3 p = BodyPath((G0 + G1) / 2f), r = BodyRing((G0 + G1) / 2f) * 1.03f + new Vector3(0.008f, 0.008f, 0.008f);
                for (int side = -1; side <= 1; side += 2)
                    for (int k = -1; k <= 1; k++)
                    {
                        float ang = k * 0.6f, sn = Mathf.Sin(ang);
                        b.Ball(p + new Vector3(side * r.x * Mathf.Cos(ang), (sn >= 0f ? r.y : r.z) * sn, 0f), Vector3.one * 0.014f, Gold, 6, 8);
                    }
            }

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 m = new Vector3(side, 1f, 1f);
                // eye
                b.Ball(new Vector3(0.042f * side, 0.259f, 0.386f), Vector3.one * 0.0115f, Black, 6, 8);
                // ear: a leaf, out and back
                Vector3 e0 = Vector3.Scale(m, new Vector3(0.034f, 0.272f, 0.326f)), e1 = Vector3.Scale(m, new Vector3(0.105f, 0.335f, 0.268f));
                b.Tube(delegate(float t) { return Vector3.Lerp(e0, e1, t); },
                       delegate(float t) { float r = 0.003f + 0.026f * Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.75f)); return new Vector3(r, r * 0.45f, r * 0.45f); },
                       delegate(float t, float sn, float cs) { return Mix(Coat, 1.6f, Smooth(0f, 1f, sn)); }, 8, 8, new Vector3(0f, 0.2f, 1f));

                // antler: the main beam sweeps up and back, then curls forward at the top
                Vector3 a0 = Vector3.Scale(m, new Vector3(0.026f, 0.272f, 0.335f)), a1 = Vector3.Scale(m, new Vector3(0.075f, 0.40f, 0.25f)),
                        a2 = Vector3.Scale(m, new Vector3(0.175f, 0.5f, 0.2f)), a3 = Vector3.Scale(m, new Vector3(0.165f, 0.585f, 0.35f));
                b.Tube(delegate(float t) { return Bez(a0, a1, a2, a3, t); },
                       delegate(float t) { float r = Mix(0.017f, 0.007f, t); return new Vector3(r, r, r); },
                       delegate(float t, float sn, float cs) { return Mix(AntlerDark, AntlerPale, t); }, 24, 8, Vector3.forward);
                // tines: where on the beam, the bend, the tip
                float[] at = { 0.05f, 0.24f, 0.56f, 0.76f, 0.9f };
                Vector3[] mid = { new Vector3(0.05f, 0.36f, 0.4f), new Vector3(0.13f, 0.4f, 0.33f), new Vector3(0.17f, 0.5f, 0.13f), new Vector3(0.2f, 0.6f, 0.2f), new Vector3(0.15f, 0.63f, 0.3f) };
                Vector3[] tip = { new Vector3(0.04f, 0.37f, 0.47f), new Vector3(0.15f, 0.44f, 0.4f), new Vector3(0.15f, 0.6f, 0.09f), new Vector3(0.22f, 0.67f, 0.21f), new Vector3(0.13f, 0.69f, 0.31f) };
                for (int k = 0; k < at.Length; k++)
                {
                    Vector3 q0 = Bez(a0, a1, a2, a3, at[k]), q1 = Vector3.Scale(m, mid[k]), q2 = Vector3.Scale(m, tip[k]);
                    float r0 = Mix(0.017f, 0.007f, at[k]) * 0.85f, c0 = Mix(AntlerDark, AntlerPale, at[k]);
                    b.Tube(delegate(float t) { return Bez(q0, q1, q2, t); },
                           delegate(float t) { float r = Mix(r0, 0.0045f, t); return new Vector3(r, r, r); },
                           delegate(float t, float sn, float cs) { return Mix(c0, AntlerPale, t); }, 10, 6, Vector3.forward);
                }
                // the brow tine forks over the face
                {
                    Vector3 q0 = Bez(Bez(a0, a1, a2, a3, at[0]), Vector3.Scale(m, mid[0]), Vector3.Scale(m, tip[0]), 0.55f), q2 = Vector3.Scale(m, new Vector3(0.075f, 0.41f, 0.44f));
                    b.Tube(delegate(float t) { return Vector3.Lerp(q0, q2, t); },
                           delegate(float t) { float r = Mix(0.008f, 0.0045f, t); return new Vector3(r, r, r); },
                           delegate(float t, float sn, float cs) { return AntlerPale - 0.5f; }, 5, 6, Vector3.forward);
                }
            }
            parts.Add(b.ToPart("body"));

            b = new Builder(); b.Ball(new Vector3(0f, 0.203f, 0.506f), Vector3.one * 0.031f, Red, 10, 14); parts.Add(b.ToPart("nose"));
            b = new Builder(); b.Ball(new Vector3(0f, 0.203f, 0.506f), Vector3.one * 0.058f, Red, 10, 14); parts.Add(b.ToPart("glow"));

            // legs hang straight down from the origin; the game (and the preview) turn them at the hinge
            b = new Builder();
            b.Tube(delegate(float t) { return new Vector3(0f, Mix(0.03f, FrontKnee.y, t), 0f); },
                   delegate(float t) { float k = Smooth(-0.05f, 0.15f, t); return new Vector3(Mix(0.03f, 0.017f, t) * k, Mix(0.04f, 0.019f, t) * k, Mix(0.042f, 0.019f, t) * k); },
                   delegate(float t, float sn, float cs) { return Mix(Coat, 0.6f, t); }, 10, 12, Vector3.right);
            b.Ball(FrontKnee, Vector3.one * 0.02f, 0.6f, 6, 10);
            parts.Add(b.ToPart("front upper"));

            parts.Add(Shin("front lower", 0.14f));

            b = new Builder();
            b.Tube(delegate(float t) { return new Vector3(0f, Mix(0.04f, HindKnee.y, t), 0f); },
                   delegate(float t) { float k = Smooth(-0.05f, 0.15f, t), u = Mathf.Pow(t, 0.7f); return new Vector3(Mix(0.042f, 0.017f, t) * k, Mix(0.058f, 0.019f, u) * k, Mix(0.074f, 0.019f, u) * k); },
                   delegate(float t, float sn, float cs) { return Mix(Mix(Coat, 0.6f, t), 3.2f, Smooth(-0.5f, -1f, sn) * Smooth(0.5f, 0.1f, t)); }, 10, 12, Vector3.right);
            b.Ball(HindKnee, Vector3.one * 0.0205f, 0.6f, 6, 10);
            parts.Add(b.ToPart("hind upper"));

            parts.Add(Shin("hind lower", 0.15f));
            _parts = parts;
            return parts;
        }

        /// <summary>The lower leg: slim cannon bone darkening downward, a white sock, a dark hoof angled forward.</summary>
        static Part Shin(string name, float len)
        {
            Builder b = new Builder();
            b.Tube(delegate(float t) { return new Vector3(0f, Mix(0.008f, -len, t), 0f); },
                   delegate(float t) { float r = 0.0135f + 0.0045f * (2f * t - 1f) * (2f * t - 1f); return new Vector3(r, r, r); },
                   delegate(float t, float sn, float cs) { return Mix(Mix(0.6f, 0.15f, Smooth(0f, 0.7f, t)), 3.6f, Smooth(0.78f, 0.92f, t)); }, 8, 10, Vector3.right);
            Vector3 h0 = new Vector3(0f, -len + 0.006f, 0f), h1 = new Vector3(0f, -len - 0.042f, 0.014f);
            b.Tube(delegate(float t) { return Vector3.Lerp(h0, h1, t); },
                   delegate(float t) { float k = Mix(0.72f, 1f, Smooth(0f, 0.7f, t)) * Mix(1f, 0.86f, Smooth(0.85f, 1f, t)); return new Vector3(0.024f * k, 0.033f * k, 0.024f * k); },
                   delegate(float t, float sn, float cs) { return Hoof; }, 5, 10, Vector3.right);
            return b.ToPart(name);
        }

#if !CWMP_PREVIEW
        // ---------- in the game ----------
        static Mesh[] _mesh;
        static Material _coat, _nose, _glow;

        static void Init()
        {
            if (_mesh != null && _coat != null) return;
            List<Part> parts = Parts();
            _mesh = new Mesh[parts.Count];
            for (int i = 0; i < parts.Count; i++)
            {
                Mesh m = new Mesh();
                m.name = "CWMP reindeer " + parts[i].Name;
                m.vertices = parts[i].V;
                m.uv = parts[i].UV;
                m.triangles = parts[i].Tri;
                m.RecalculateNormals();
                m.RecalculateBounds();
                _mesh[i] = m;
            }
            Texture2D tex = new Texture2D(Cells, 1, TextureFormat.RGB24, false);
            tex.name = "CWMP reindeer colours";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels(Palette);
            tex.Apply(false, true);
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Material std = tmp.GetComponent<Renderer>().sharedMaterial;
            Object.DestroyImmediate(tmp);
            _coat = new Material(std);
            _coat.color = Color.white;
            _coat.mainTexture = tex;
            if (_coat.HasProperty("_Glossiness")) _coat.SetFloat("_Glossiness", 0.12f); // fur, not plastic
            Shader unlit = Shader.Find("Sprites/Default");
            _nose = unlit != null ? new Material(unlit) : new Material(std); _nose.color = NoseRed; // glows: Rudolph
            _glow = unlit != null ? new Material(unlit) : null; if (_glow != null) _glow.color = GlowRed;
        }

        /// <summary>A reindeer under parent, nose toward +z, as long as length, its middle at centre (parent's local
        /// space). Named "CWMP reindeer"; no colliders.</summary>
        public static GameObject Build(Transform parent, Vector3 centre, float length)
        {
            Init();
            float k = Scale * length;
            GameObject root = new GameObject("CWMP reindeer");
            root.layer = parent.gameObject.layer;
            root.transform.SetParent(parent, false);
            root.transform.localPosition = centre + Offset * k;
            root.transform.localScale = Vector3.one * k;
            Transform rig = Piece(root.transform, "rig", -1, null, Vector3.zero);
            Piece(rig, "body", Body, _coat, Vector3.zero);
            Piece(rig, "nose", Nose, _nose, Vector3.zero);
            if (_glow != null) Piece(rig, "nose glow", Glow, _glow, Vector3.zero);
            ReindeerGallop g = root.AddComponent<ReindeerGallop>();
            g.Rig = rig;
            for (int i = 0; i < 4; i++)
            {
                bool hind = i >= 2; float side = (i & 1) == 0 ? -1f : 1f;
                Vector3 pivot = hind ? HindPivot : FrontPivot;
                g.Upper[i] = Piece(rig, "leg " + i, hind ? HindUpper : FrontUpper, _coat, new Vector3(pivot.x * side, pivot.y, pivot.z));
                g.Lower[i] = Piece(g.Upper[i], "shin " + i, hind ? HindLower : FrontLower, _coat, hind ? HindKnee : FrontKnee);
            }
            g.Phase = Random.value;
            g.Apply();
            return root;
        }

        static Transform Piece(Transform parent, string name, int mesh, Material mat, Vector3 pos)
        {
            GameObject g = new GameObject(name);
            g.layer = parent.gameObject.layer;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            if (mesh >= 0)
            {
                g.AddComponent<MeshFilter>().sharedMesh = _mesh[mesh];
                MeshRenderer r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return g.transform;
        }
#endif
    }

#if !CWMP_PREVIEW
    /// <summary>The gallop: swings the four legs at their hinges and rocks the body a little, on game time (so it
    /// stops with a pause and speeds up with time compression).</summary>
    public class ReindeerGallop : MonoBehaviour
    {
        public Transform Rig;
        public readonly Transform[] Upper = new Transform[4], Lower = new Transform[4];
        public float Phase;

        void Update() { Apply(); }

        public void Apply()
        {
            if (Rig == null) return;
            float p = Time.time * Reindeer.Strides + Phase;
            for (int i = 0; i < 4; i++)
            {
                if (Upper[i] == null || Lower[i] == null) continue;
                float up, low;
                Reindeer.Pose(p + ((i & 1) == 0 ? 0f : 0.07f), i >= 2, out up, out low); // the pair lands just apart
                Upper[i].localRotation = Quaternion.Euler(-up, 0f, 0f);
                Lower[i].localRotation = Quaternion.Euler(-low, 0f, 0f);
            }
            float a = p * Mathf.PI * 2f;
            Rig.localPosition = new Vector3(0f, 0.012f * Mathf.Sin(a + 0.8f), 0f);
            Rig.localRotation = Quaternion.Euler(3f * Mathf.Sin(a + 2f), 0f, 0f);
        }
    }
#endif
}
