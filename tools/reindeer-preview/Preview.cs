// Draws Reindeer.cs (the game's own model code) to PNGs: Preview.exe <out folder> [frames]
// A small software renderer: orthographic, depth buffer, smooth shading, the same palette lookup as the game.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using ColdWatersMP;
using UnityEngine;
using Color = UnityEngine.Color;

static class Preview
{
    const int SS = 3;
    class Tri { public Vector3 a, b, c, na, nb, nc; public float ua, ub, uc; public int kind; } // kind 0 lit, 1 nose, 2 glow

    static Vector3 RotX(Vector3 p, float deg) // forward swing by deg, as Quaternion.Euler(-deg, 0, 0) in the game
    {
        float a = deg * Mathf.PI / 180f, c = Mathf.Cos(a), s = Mathf.Sin(a);
        return new Vector3(p.x, p.y * c + p.z * s, -p.y * s + p.z * c);
    }

    static List<Tri> Scene(float phase)
    {
        List<Reindeer.Part> parts = Reindeer.Parts();
        List<Tri> tris = new List<Tri>();
        for (int pi = 0; pi < parts.Count; pi++)
        {
            Reindeer.Part part = parts[pi];
            Vector3[] n = new Vector3[part.V.Length];
            for (int i = 0; i < part.Tri.Length; i += 3)
            {
                Vector3 a = part.V[part.Tri[i]], b = part.V[part.Tri[i + 1]], c = part.V[part.Tri[i + 2]];
                Vector3 fn = Vector3.Cross(b - a, c - a);
                n[part.Tri[i]] += fn; n[part.Tri[i + 1]] += fn; n[part.Tri[i + 2]] += fn;
            }
            int copies = pi >= Reindeer.FrontUpper ? 2 : 1;
            for (int copy = 0; copy < copies; copy++)
            {
                float side = copy == 0 ? -1f : 1f;
                bool hind = pi >= Reindeer.HindUpper, lower = pi == Reindeer.FrontLower || pi == Reindeer.HindLower;
                float up = 0, low = 0;
                if (pi >= Reindeer.FrontUpper) Reindeer.Pose(phase + (copy == 0 ? 0f : 0.07f), hind, out up, out low);
                Vector3 pivot = hind ? Reindeer.HindPivot : Reindeer.FrontPivot, knee = hind ? Reindeer.HindKnee : Reindeer.FrontKnee;
                pivot.x *= side;
                Vector3[] v = new Vector3[part.V.Length], vn = new Vector3[part.V.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 p = part.V[i], q = n[i].normalized;
                    if (pi >= Reindeer.FrontUpper)
                    {
                        if (lower) { p = RotX(p, low) + knee; q = RotX(q, low); }
                        p = RotX(p, up) + pivot; q = RotX(q, up);
                    }
                    v[i] = p; vn[i] = q;
                }
                for (int i = 0; i < part.Tri.Length; i += 3)
                {
                    int a = part.Tri[i], b = part.Tri[i + 1], c = part.Tri[i + 2];
                    Tri t = new Tri();
                    t.a = v[a]; t.b = v[b]; t.c = v[c]; t.na = vn[a]; t.nb = vn[b]; t.nc = vn[c];
                    t.ua = part.UV[a].x; t.ub = part.UV[b].x; t.uc = part.UV[c].x;
                    t.kind = pi == Reindeer.Nose ? 1 : pi == Reindeer.Glow ? 2 : 0;
                    tris.Add(t);
                }
            }
        }
        return tris;
    }

    static Vector3 Pal(float u)
    {
        float x = u * Reindeer.Cells - 0.5f;
        int i = Mathf.Clamp((int)Math.Floor(x), 0, Reindeer.Cells - 2);
        float f = Mathf.Clamp01(x - i);
        Color a = Reindeer.Palette[i], b = Reindeer.Palette[i + 1];
        return new Vector3(a.r + (b.r - a.r) * f, a.g + (b.g - a.g) * f, a.b + (b.b - a.b) * f);
    }

    /// <summary>One view: camera looks along dir (need not be unit), centred on target, span model units across.</summary>
    static Bitmap Render(List<Tri> tris, int w, int h, Vector3 dir, Vector3 target, float span, bool sky)
    {
        int W = w * SS, H = h * SS;
        Vector3 f = dir.normalized, r = Vector3.Cross(Vector3.up, f).normalized, u = Vector3.Cross(f, r);
        Vector3 light = (f * -0.55f + u * 0.75f + r * -0.45f).normalized, fill = (f * -0.3f + u * -0.4f + r * 0.8f).normalized;
        float sc = W / span;
        float[] zb = new float[W * H]; Vector3[] col = new Vector3[W * H];
        for (int y = 0; y < H; y++)
        {
            float g = y / (float)H;
            Vector3 bg = sky ? new Vector3(0.10f + 0.16f * g, 0.16f + 0.2f * g, 0.3f + 0.2f * g) : new Vector3(0.16f, 0.2f, 0.27f);
            for (int x = 0; x < W; x++) { zb[y * W + x] = float.MaxValue; col[y * W + x] = bg; }
        }
        for (int pass = 0; pass < 2; pass++)
            foreach (Tri t in tris)
            {
                if ((t.kind == 2) != (pass == 1)) continue;
                Vector3 fn = Vector3.Cross(t.b - t.a, t.c - t.a);
                bool back = Vector3.Dot(fn, f) >= 0f;
                if (back && t.kind == 2) continue;
                Vector3 A = t.a - target, B = t.b - target, C = t.c - target;
                float ax = W / 2f + Vector3.Dot(A, r) * sc, ay = H / 2f - Vector3.Dot(A, u) * sc, az = Vector3.Dot(A, f);
                float bx = W / 2f + Vector3.Dot(B, r) * sc, by = H / 2f - Vector3.Dot(B, u) * sc, bz = Vector3.Dot(B, f);
                float cx = W / 2f + Vector3.Dot(C, r) * sc, cy = H / 2f - Vector3.Dot(C, u) * sc, cz = Vector3.Dot(C, f);
                float area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
                if (Math.Abs(area) < 1e-6f) continue;
                int x0 = Math.Max(0, (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx)))), x1 = Math.Min(W - 1, (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx))));
                int y0 = Math.Max(0, (int)Math.Floor(Math.Min(ay, Math.Min(by, cy)))), y1 = Math.Min(H - 1, (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy))));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float w0 = ((bx - px) * (cy - py) - (cx - px) * (by - py)) / area;
                        float w1 = ((cx - px) * (ay - py) - (ax - px) * (cy - py)) / area;
                        float w2 = 1f - w0 - w1;
                        if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                        float z = az * w0 + bz * w1 + cz * w2;
                        int k = y * W + x;
                        if (z >= zb[k]) continue;
                        if (t.kind == 2)
                        {
                            Color gc = Reindeer.GlowRed;
                            col[k] = col[k] * (1f - gc.a) + new Vector3(gc.r, gc.g, gc.b) * gc.a;
                            continue;
                        }
                        zb[k] = z;
                        if (back) { col[k] = new Vector3(1f, 0f, 1f); continue; } // inside-out faces show magenta
                        if (t.kind == 1) { col[k] = new Vector3(Reindeer.NoseRed.r, Reindeer.NoseRed.g, Reindeer.NoseRed.b); continue; }
                        Vector3 n = (t.na * w0 + t.nb * w1 + t.nc * w2).normalized;
                        Vector3 c = Pal(t.ua * w0 + t.ub * w1 + t.uc * w2);
                        float d = 0.34f + 0.72f * Math.Max(0f, Vector3.Dot(n, light)) + 0.16f * Math.Max(0f, Vector3.Dot(n, fill));
                        col[k] = c * d;
                    }
            }
        Bitmap big = new Bitmap(W, H, PixelFormat.Format24bppRgb);
        BitmapData bd = big.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        byte[] px8 = new byte[bd.Stride * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                Vector3 c = col[y * W + x]; int o = y * bd.Stride + x * 3;
                px8[o] = (byte)(255f * Mathf.Clamp01(c.z)); px8[o + 1] = (byte)(255f * Mathf.Clamp01(c.y)); px8[o + 2] = (byte)(255f * Mathf.Clamp01(c.x));
            }
        System.Runtime.InteropServices.Marshal.Copy(px8, 0, bd.Scan0, px8.Length);
        big.UnlockBits(bd);
        Bitmap small = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (Graphics g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(big, 0, 0, w, h); }
        big.Dispose();
        return small;
    }

    static void Main(string[] args)
    {
        string dir = args.Length > 0 ? args[0] : ".";
        int frames = args.Length > 1 ? int.Parse(args[1]) : 0;
        Directory.CreateDirectory(dir);
        Vector3 mid = new Vector3(0f, 0.17f, 0.1f);
        int tv = 0, tt = 0;
        foreach (Reindeer.Part p in Reindeer.Parts()) { tv += p.V.Length; tt += p.Tri.Length / 3; Console.WriteLine(p.Name + ": " + p.V.Length + " vertices, " + p.Tri.Length / 3 + " triangles"); }
        Console.WriteLine("meshes total: " + tv + " vertices, " + tt + " triangles");

        using (Bitmap sheet = new Bitmap(1800, 1500, PixelFormat.Format24bppRgb))
        using (Graphics g = Graphics.FromImage(sheet))
        using (Font font = new Font("Segoe UI", 15f))
        {
            g.Clear(System.Drawing.Color.FromArgb(22, 28, 38));
            List<Tri> pose = Scene(0.2f);
            object[][] views =
            {
                new object[] { "Side", new Vector3(-1f, -0.05f, 0f), 0, 0, 900, 620, 1.55f },
                new object[] { "Three-quarter front", new Vector3(-0.75f, -0.3f, -0.8f), 900, 0, 900, 620, 1.55f },
                new object[] { "Front", new Vector3(0f, -0.05f, -1f), 0, 620, 450, 500, 1.1f },
                new object[] { "Above", new Vector3(0f, -1f, 0.01f), 450, 620, 450, 500, 1.25f },
                new object[] { "Three-quarter rear", new Vector3(0.8f, -0.35f, 0.75f), 900, 620, 900, 500, 1.9f },
            };
            foreach (object[] v in views)
            {
                int w = (int)v[4], h = (int)v[5];
                using (Bitmap b = Render(pose, w - 8, h - 8, (Vector3)v[1], mid, (float)v[6], true)) g.DrawImage(b, (int)v[2] + 4, (int)v[3] + 4);
                g.DrawString((string)v[0], font, Brushes.White, (int)v[2] + 16, (int)v[3] + 12);
            }
            for (int i = 0; i < 6; i++)
            {
                using (Bitmap b = Render(Scene(i / 6f), 292, 372, new Vector3(-1f, -0.05f, 0f), mid, 1.22f, true)) g.DrawImage(b, 4 + i * 300, 1124);
            }
            g.DrawString("The gallop, one stride", font, Brushes.White, 16, 1132);
            sheet.Save(Path.Combine(dir, "reindeer-sheet.png"), ImageFormat.Png);
        }
        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)frames, a = t * Mathf.PI * 2f;
            using (Bitmap b = Render(Scene(t * 6f), 560, 480, new Vector3(-Mathf.Cos(a), -0.25f, -Mathf.Sin(a)), mid, 1.5f, true))
                b.Save(Path.Combine(dir, "frame" + i.ToString("000") + ".png"), ImageFormat.Png);
        }
    }
}
