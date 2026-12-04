// Cold Waters MP - a small sketch of each engagement type for the host window (Raf, 29 Nov). C# 5 / .NET 3.5.
// Drawn once per type into a texture: red = side A (the host's side in Meeting, the formation in Ambush), blue = side B,
// outlined bands = where B can start, arrows = start course.
using System.Collections.Generic;
using UnityEngine;

namespace ColdWatersMP
{
    public static class EngagementPicture
    {
        const int W = 220, H = 130;
        static readonly Color Red = new Color(0.95f, 0.3f, 0.3f, 1f), Blue = new Color(0.3f, 0.65f, 1f, 1f), Clear = new Color(0f, 0f, 0f, 0f);
        static readonly Dictionary<int, Texture2D> _cache = new Dictionary<int, Texture2D>();

        public static Texture2D For(int engagement)
        {
            Texture2D t;
            if (_cache.TryGetValue(engagement, out t) && t != null) return t;
            t = new Texture2D(W, H, TextureFormat.ARGB32, false);
            t.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[W * H];
            for (int i = 0; i < px.Length; i++) px[i] = Clear;
            t.SetPixels(px);
            if (engagement == 1) Ambush(t);
            else if (engagement == 2) Pursuit(t);
            else if (engagement == 3) Barrier(t);
            else if (engagement == 4) Scatter(t);
            else if (engagement == 5) Breakout(t);
            else Meeting(t);
            t.Apply();
            _cache[engagement] = t;
            return t;
        }

        /// <summary>Team letters for the sketch: the red side and the blue side. Meeting: red is the host's team. The others:
        /// red is the team in formation (formation 0 = Team A, 1 = Team B).</summary>
        public static void Letters(int engagement, int formation, int hostTeam, out string red, out string blue)
        {
            int redTeam = engagement == 0 || engagement == 4 ? hostTeam : formation;
            red = redTeam == 1 ? "B" : "A"; blue = redTeam == 1 ? "A" : "B";
        }

        public static string Caption(int engagement, int formation, int hostTeam)
        {
            string r, b; Letters(engagement, formation, hostTeam, out r, out b);
            string R = "Team " + r, B = "team " + b;
            switch (engagement)
            {
                case 1: return R + " sails in formation; each vessel of " + B + " waits on its flanks (between Range from and Range to), heading in.";
                case 2: return R + " sails in formation; " + B + " starts astern of it, in its baffles (between Range from and Range to), on about the same course.";
                case 3: return R + " sails in formation; " + B + " waits in a line across its course ahead (Range from-Range to ahead, 3 nm apart), patrolling along the line.";
                case 5: return R + " must reach the escape zone (a circle on every map) ahead of it; " + B + " starts between them and the zone to intercept. One vessel of " + r + " inside the zone wins the match.";
                case 4: return "Every vessel starts on its own, team-mates too, at a random spot on a random heading. The range is the distance to the nearest other vessel.";
                default: return R + " (the host's) starts where the mission puts the host; " + B + " starts in the range band off " + r + "'s bow, heading towards it.";
            }
        }

        /// <summary>Where the letters go on the sketch (texture pixels, y up): red's spot, blue's spots.</summary>
        public static void LetterSpots(int engagement, out Vector2 red, out Vector2[] blue)
        {
            switch (engagement)
            {
                case 1: red = new Vector2(128f, 78f); blue = new Vector2[] { new Vector2(48f, 118f), new Vector2(166f, 22f) }; break;
                case 2: red = new Vector2(136f, 104f); blue = new Vector2[] { new Vector2(168f, 28f) }; break;
                case 3: red = new Vector2(136f, 34f); blue = new Vector2[] { new Vector2(6f, 112f) }; break;
                case 5: red = new Vector2(132f, 14f); blue = new Vector2[] { new Vector2(150f, 70f) }; break;
                case 4: red = new Vector2(48f, 98f); blue = new Vector2[] { new Vector2(150f, 112f) }; break;
                default: red = new Vector2(126f, 22f); blue = new Vector2[] { new Vector2(150f, 118f) }; break;
            }
        }

        public static Color RedColor { get { return Red; } }
        public static Color BlueColor { get { return Blue; } }
        public const int Width = W, Height = H;

        static void Formation(Texture2D t, float cx, float cy, float course)
        {
            Vector2 fwd = Dir(course), right = Dir(course - 90f);
            Vector2 c = new Vector2(cx, cy);
            Vector2[] spots = { c, c - fwd * 12f + right * 12f, c - fwd * 12f - right * 12f };
            foreach (Vector2 s in spots) Arrow(t, s.x, s.y, course, 11f, Red);
        }

        // Pursuit: A's formation in the upper part heading up; B in a band astern (30 deg either side of the wake), same course.
        static void Pursuit(Texture2D t)
        {
            float cx = W / 2f, cy = H - 34f;
            Formation(t, cx, cy, 90f);
            Band(t, cx, cy, 58f, 88f, 270f - 30f, 270f + 30f, Blue);
            Arrow(t, cx - 14f, cy - 70f, 90f + 8f, 13f, Blue);
            Arrow(t, cx + 16f, cy - 76f, 90f - 6f, 13f, Blue);
        }

        // Barrier: A's formation at the bottom heading up; B in a line across its course ahead, patrolling sideways.
        static void Barrier(Texture2D t)
        {
            float cx = W / 2f, cy = 26f, ly = H - 22f;
            Formation(t, cx, cy, 90f);
            // the line: a thin band across the course
            Line(t, 28f, ly - 9f, W - 28f, ly - 9f, Blue);
            Line(t, 28f, ly + 9f, W - 28f, ly + 9f, Blue);
            Line(t, 28f, ly - 9f, 28f, ly + 9f, Blue);
            Line(t, W - 28f, ly - 9f, W - 28f, ly + 9f, Blue);
            Arrow(t, cx - 50f, ly, 0f, 14f, Blue);
            Arrow(t, cx, ly, 180f, 14f, Blue);
            Arrow(t, cx + 50f, ly, 0f, 14f, Blue);
        }

        // Scatter: both teams mixed at random spots and headings; one vessel's keep-out ring (the lower end of the band).
        static void Scatter(Texture2D t)
        {
            float[,] v = { { 40f, 84f, 300f, 0f }, { 150f, 98f, 200f, 1f }, { 100f, 52f, 40f, 0f }, { 182f, 40f, 130f, 1f },
                           { 62f, 20f, 160f, 1f }, { 128f, 112f, 330f, 0f }, { 196f, 86f, 250f, 0f }, { 24f, 46f, 80f, 1f } };
            for (int i = 0; i < v.GetLength(0); i++) Arrow(t, v[i, 0], v[i, 1], v[i, 2], 13f, v[i, 3] == 0f ? Red : Blue);
            Arc(t, 100f, 52f, 26f, 0f, 360f, new Color(0.8f, 0.8f, 0.8f, 0.8f));
        }

        // Breakout: A's formation at the bottom heading up to the escape zone (circle, top); B in between, heading down to meet it.
        static void Breakout(Texture2D t)
        {
            float cx = W / 2f;
            Formation(t, cx, 22f, 90f);
            Color zone = new Color(1f, 0.82f, 0.25f, 1f);
            Arc(t, cx, H - 20f, 15f, 0f, 360f, zone);
            Arrow(t, cx - 34f, 66f, 270f + 15f, 13f, Blue);
            Arrow(t, cx + 2f, 74f, 270f, 13f, Blue);
            Arrow(t, cx + 34f, 62f, 270f - 20f, 13f, Blue);
        }

        // Meeting: A at the bottom heading up; B somewhere in the band 60 deg either side of A's bow, heading down.
        static void Meeting(Texture2D t)
        {
            float ax = W / 2f, ay = 14f;
            Band(t, ax, ay, 82f, 108f, 30f, 150f, Blue);
            Arrow(t, ax, ay, 90f, 18f, Red);
            Arrow(t, ax - 8f, ay + 102f, 270f - 10f, 16f, Blue);
        }

        // Ambush: A's formation in the middle heading down-left; B on both flanks, heading in.
        static void Ambush(Texture2D t)
        {
            float cx = W / 2f, cy = H / 2f;
            float course = 225f; // down-left, as in Raf's sketch
            Band(t, cx, cy, 40f, 60f, course + 90f - 45f, course + 90f + 45f, Blue);
            Band(t, cx, cy, 40f, 60f, course - 90f - 45f, course - 90f + 45f, Blue);
            // formation: lead and a wedge behind it
            Vector2 fwd = Dir(course), right = Dir(course - 90f);
            Vector2 c = new Vector2(cx, cy) - fwd * 4f;
            Vector2[] spots = { c, c - fwd * 12f + right * 12f, c - fwd * 12f - right * 12f };
            foreach (Vector2 s in spots) Arrow(t, s.x, s.y, course, 11f, Red);
            // one ambusher on each flank, heading in
            for (int k = -1; k <= 1; k += 2)
            {
                float a = course + 90f * k;
                Vector2 p = new Vector2(cx, cy) + Dir(a) * 36f;
                Arrow(t, p.x, p.y, a + 180f, 12f, Blue);
            }
        }

        static Vector2 Dir(float deg) { float r = deg * Mathf.Deg2Rad; return new Vector2(Mathf.Cos(r), Mathf.Sin(r)); }

        /// <summary>Outline of a ring sector round (cx, cy) between radii r0..r1 and angles a0..a1 (degrees, 0 = right, CCW).</summary>
        static void Band(Texture2D t, float cx, float cy, float r0, float r1, float a0, float a1, Color col)
        {
            Arc(t, cx, cy, r0, a0, a1, col);
            Arc(t, cx, cy, r1, a0, a1, col);
            Vector2 c = new Vector2(cx, cy);
            Vector2 p0 = c + Dir(a0) * r0, p1 = c + Dir(a0) * r1, q0 = c + Dir(a1) * r0, q1 = c + Dir(a1) * r1;
            Line(t, p0.x, p0.y, p1.x, p1.y, col);
            Line(t, q0.x, q0.y, q1.x, q1.y, col);
        }

        static void Arc(Texture2D t, float cx, float cy, float r, float a0, float a1, Color col)
        {
            int n = Mathf.Max(8, Mathf.CeilToInt(Mathf.Abs(a1 - a0) * r / 120f));
            Vector2 c = new Vector2(cx, cy), prev = c + Dir(a0) * r;
            for (int i = 1; i <= n; i++)
            {
                Vector2 p = c + Dir(Mathf.Lerp(a0, a1, i / (float)n)) * r;
                Line(t, prev.x, prev.y, p.x, p.y, col);
                prev = p;
            }
        }

        /// <summary>An arrow from (x, y) pointing at angle deg, len pixels long.</summary>
        static void Arrow(Texture2D t, float x, float y, float deg, float len, Color col)
        {
            Vector2 tail = new Vector2(x, y) - Dir(deg) * (len / 2f), head = new Vector2(x, y) + Dir(deg) * (len / 2f);
            Line(t, tail.x, tail.y, head.x, head.y, col);
            Vector2 b1 = head + Dir(deg + 150f) * (len * 0.45f), b2 = head + Dir(deg - 150f) * (len * 0.45f);
            Line(t, head.x, head.y, b1.x, b1.y, col);
            Line(t, head.x, head.y, b2.x, b2.y, col);
        }

        static void Line(Texture2D t, float x0, float y0, float x1, float y1, Color col)
        {
            int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0))) * 2 + 1;
            for (int i = 0; i <= n; i++)
            {
                float f = i / (float)n;
                Dot(t, Mathf.Lerp(x0, x1, f), Mathf.Lerp(y0, y1, f), col);
            }
        }

        static void Dot(Texture2D t, float x, float y, Color col)
        {
            int ix = Mathf.RoundToInt(x), iy = Mathf.RoundToInt(y);
            for (int dx = 0; dx <= 1; dx++)
                for (int dy = 0; dy <= 1; dy++)
                {
                    int px = ix + dx, py = iy + dy;
                    if (px >= 0 && px < W && py >= 0 && py < H) t.SetPixel(px, py, col);
                }
        }
    }
}
