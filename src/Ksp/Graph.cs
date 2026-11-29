using System;
using System.Collections.Generic;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// A line graph drawn into a texture (redrawn only when its data changes), with axis labels and a legend drawn by
    /// IMGUI around it. Lines are anti-aliased in software; a vertical marker shows a chosen x.
    /// </summary>
    internal sealed class Graph
    {
        public struct Series { public string Name; public Color Color; public double[] Y; }

        const int W = 400, H = 150;
        Texture2D tex;
        double[] xs;
        readonly List<Series> series = new List<Series>();
        double xMax, yMax, yStep, xStep, marker = double.NaN;
        string xUnit = "", yUnit = "";
        bool dirty;

        public void Set(double[] x, string xUnit, string yUnit, double marker, params Series[] s)
        {
            xs = x; this.xUnit = xUnit; this.yUnit = yUnit; this.marker = marker;
            series.Clear(); series.AddRange(s);
            double ymax = 0;
            foreach (var se in s) if (se.Y != null) foreach (var y in se.Y) if (!double.IsNaN(y) && !double.IsInfinity(y)) ymax = Math.Max(ymax, y);
            Units.NiceAxis(ymax, 4, out yMax, out yStep);
            double xmax = x != null && x.Length > 0 ? x[x.Length - 1] : 1;
            Units.NiceAxis(xmax, 5, out xMax, out xStep);
            dirty = true;
        }

        public void Draw(float width)
        {
            if (xs == null) return;
            if (tex == null) tex = new Texture2D(W, H, TextureFormat.ARGB32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            if (dirty) { Render(); dirty = false; }
            const float left = 46, bottom = 18;
            float gw = width - left - 6, gh = gw * H / W;
            var area = GUILayoutUtility.GetRect(width, gh + bottom + 4);
            var g = new Rect(area.x + left, area.y + 4, gw, gh);
            GUI.DrawTexture(g, tex);
            // y labels
            for (double y = 0; y <= yMax + 1e-9; y += yStep)
            {
                float py = g.yMax - (float)(y / yMax) * g.height;
                GUI.Label(new Rect(area.x, py - 9, left - 4, 18), Units.Num(y), Style.AxisY);
            }
            // x labels
            for (double x = 0; x <= xMax + 1e-9; x += xStep)
            {
                float px = g.x + (float)(x / xMax) * g.width;
                GUI.Label(new Rect(px - 30, g.yMax + 1, 60, 16), Units.Num(x) + (x + xStep > xMax + 1e-9 ? " " + xUnit : ""), Style.AxisX);
            }
            // legend, with the y unit; the x unit goes after the last x label
            GUILayout.BeginHorizontal();
            GUILayout.Label(yUnit, Style.Small, GUILayout.Width(left - 4));
            foreach (var s in series)
            {
                var r = GUILayoutUtility.GetRect(12, 12, GUILayout.Width(12), GUILayout.Height(12));
                r.y += 4;
                var c = GUI.color; GUI.color = s.Color; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = c;
                GUILayout.Label(s.Name, Style.Small, GUILayout.ExpandWidth(false));
                GUILayout.Space(8);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        void Render()
        {
            var px = new Color[W * H];
            var bg = new Color(0.075f, 0.08f, 0.09f, 1);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            var grid = new Color(0.22f, 0.23f, 0.25f, 1);
            for (double y = 0; y <= yMax + 1e-9; y += yStep) HLine(px, (int)Math.Round(y / yMax * (H - 1)), grid);
            for (double x = 0; x <= xMax + 1e-9; x += xStep) VLine(px, (int)Math.Round(x / xMax * (W - 1)), grid);
            if (!double.IsNaN(marker) && marker > 0 && marker < xMax) VLine(px, (int)Math.Round(marker / xMax * (W - 1)), new Color(0.6f, 0.62f, 0.65f, 1));
            foreach (var s in series)
            {
                if (s.Y == null) continue;
                for (int i = 1; i < xs.Length && i < s.Y.Length; i++)
                {
                    if (!Finite(s.Y[i - 1]) || !Finite(s.Y[i])) continue;
                    Line(px, X(xs[i - 1]), Y(s.Y[i - 1]), X(xs[i]), Y(s.Y[i]), s.Color);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false);
        }

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        float X(double x) => (float)(x / xMax * (W - 1));
        float Y(double y) => (float)(Math.Min(y, yMax * 1.05) / yMax * (H - 1));

        static void HLine(Color[] px, int y, Color c) { if (y < 0 || y >= H) return; for (int x = 0; x < W; x++) px[y * W + x] = c; }
        static void VLine(Color[] px, int x, Color c) { if (x < 0 || x >= W) return; for (int y = 0; y < H; y++) px[y * W + x] = c; }

        /// <summary>An anti-aliased line about 2 px wide (distance-to-segment coverage over its bounding box).</summary>
        static void Line(Color[] px, float x0, float y0, float x1, float y1, Color c)
        {
            int minX = Mathf.Max(0, (int)Mathf.Floor(Mathf.Min(x0, x1) - 2)), maxX = Mathf.Min(W - 1, (int)Mathf.Ceil(Mathf.Max(x0, x1) + 2));
            int minY = Mathf.Max(0, (int)Mathf.Floor(Mathf.Min(y0, y1) - 2)), maxY = Mathf.Min(H - 1, (int)Mathf.Ceil(Mathf.Max(y0, y1) + 2));
            var a = new Vector2(x0, y0); var ab = new Vector2(x1 - x0, y1 - y0); float len2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x, y);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                    float d = (p - (a + t * ab)).magnitude;
                    float cov = Mathf.Clamp01(1.6f - d);
                    if (cov <= 0) continue;
                    int i = y * W + x;
                    px[i] = Color.Lerp(px[i], c, cov);
                }
        }

        public void Dispose()
        {
            if (tex != null) UnityEngine.Object.Destroy(tex);
            tex = null;
        }
    }
}
