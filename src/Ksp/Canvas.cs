using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// A picture drawn in software into a texture, then shown with one GUI.DrawTexture: whatever is drawn stays inside
    /// its rectangle. (Rotated GUI textures, GUIUtility.RotateAroundPivot, put lines in the wrong place under a
    /// scaled GUI.matrix and aren't clipped by groups.) Coordinates are GUI units from the top left; the texture has
    /// UI-scale pixels per unit, so it's sharp at any UI scale.
    /// </summary>
    internal sealed class Canvas
    {
        Texture2D tex;
        Color32[] px;
        int w, h;
        float s = 1;

        public void Begin(float width, float height, float scale, Color background)
        {
            s = Mathf.Max(0.25f, scale);
            int nw = Mathf.Max(1, Mathf.RoundToInt(width * s)), nh = Mathf.Max(1, Mathf.RoundToInt(height * s));
            if (tex == null || nw != w || nh != h)
            {
                Dispose();
                w = nw; h = nh;
                tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                px = new Color32[w * h];
            }
            Color32 c = background;
            for (int i = 0; i < px.Length; i++) px[i] = c;
        }

        public void Show(Rect r)
        {
            if (tex == null) return;
            tex.SetPixels32(px);
            tex.Apply(false);
            GUI.DrawTexture(r, tex);
        }

        public void Dispose()
        {
            if (tex != null) Object.Destroy(tex);
            tex = null; px = null; w = h = 0;
        }

        void Blend(int x, int y, Color c, float cover)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            float a = c.a * Mathf.Clamp01(cover);
            if (a <= 0) return;
            int i = (h - 1 - y) * w + x;
            var o = px[i];
            px[i] = new Color32(
                (byte)(o.r + (c.r * 255 - o.r) * a),
                (byte)(o.g + (c.g * 255 - o.g) * a),
                (byte)(o.b + (c.b * 255 - o.b) * a),
                255);
        }

        /// <summary>A filled rectangle (GUI units).</summary>
        public void Rect(float x, float y, float rw, float rh, Color c)
        {
            int x0 = Mathf.RoundToInt(x * s), y0 = Mathf.RoundToInt(y * s);
            int x1 = Mathf.Max(x0 + 1, Mathf.RoundToInt((x + rw) * s)), y1 = Mathf.Max(y0 + 1, Mathf.RoundToInt((y + rh) * s));
            x0 = Mathf.Max(0, x0); y0 = Mathf.Max(0, y0); x1 = Mathf.Min(w, x1); y1 = Mathf.Min(h, y1);
            for (int yy = y0; yy < y1; yy++)
                for (int xx = x0; xx < x1; xx++) Blend(xx, yy, c, 1);
        }

        /// <summary>One-pixel lines across the whole picture (grids).</summary>
        public void HLine(float y, Color c) { int py = Mathf.FloorToInt(y * s); for (int x = 0; x < w; x++) Blend(x, py, c, 1); }
        public void VLine(float x, Color c) { int px_ = Mathf.FloorToInt(x * s); for (int y = 0; y < h; y++) Blend(px_, y, c, 1); }

        /// <summary>An anti-aliased line of the given width (GUI units), walked along its longer axis.</summary>
        public void Line(Vector2 a, Vector2 b, Color c, float width)
        {
            a *= s; b *= s;
            float hw = Mathf.Max(0.5f, width * s / 2);
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            bool steep = Mathf.Abs(d.y) > Mathf.Abs(d.x);
            if (steep) { a = new Vector2(a.y, a.x); b = new Vector2(b.y, b.x); d = new Vector2(d.y, d.x); }
            if (a.x > b.x) { var t = a; a = b; b = t; d = -d; }
            float slope = d.y / d.x, cos = Mathf.Abs(d.x) / len, half = hw / cos;
            // keep the walk inside the picture
            int limMajor = steep ? h : w, limMinor = steep ? w : h;
            int i0 = Mathf.Max(0, Mathf.FloorToInt(a.x)), i1 = Mathf.Min(limMajor - 1, Mathf.CeilToInt(b.x));
            for (int i = i0; i <= i1; i++)
            {
                float cx = Mathf.Clamp(i + 0.5f, a.x, b.x);
                float endCover = Mathf.Clamp01(Mathf.Min(i + 1 - a.x, b.x - i) + 0.5f);
                float cy = a.y + slope * (cx - a.x);
                int j0 = Mathf.Max(0, Mathf.FloorToInt(cy - half - 1)), j1 = Mathf.Min(limMinor - 1, Mathf.CeilToInt(cy + half + 1));
                for (int j = j0; j <= j1; j++)
                {
                    float dist = Mathf.Abs(j + 0.5f - cy) * cos;
                    float cover = Mathf.Clamp01(hw + 0.5f - dist) * endCover;
                    if (steep) Blend(j, i, c, cover); else Blend(i, j, c, cover);
                }
            }
        }

        /// <summary>A filled triangle (GUI units) with a colour per corner, blended across it.</summary>
        public void Triangle(Vector2 a, Vector2 b, Vector2 c, Color ca, Color cb, Color cc)
        {
            a *= s; b *= s; c *= s;
            float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            if (Mathf.Abs(area) < 1e-4f) return;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
            const float eps = -1e-4f;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px_ = x + 0.5f, py = y + 0.5f;
                    float wa = ((b.x - px_) * (c.y - py) - (c.x - px_) * (b.y - py)) / area;
                    float wb = ((c.x - px_) * (a.y - py) - (a.x - px_) * (c.y - py)) / area;
                    float wc = 1 - wa - wb;
                    if (wa < eps || wb < eps || wc < eps) continue;
                    var col = ca * wa + cb * wb + cc * wc;
                    Blend(x, y, col, 1);
                }
        }

        /// <summary>A square handle centred on p; selected ones get a white rim, hovered ones a thin one.</summary>
        public void Box(Vector2 p, float size, Color c, bool selected, bool hover = false)
        {
            if (selected || hover)
            {
                float rim = selected ? 2 : 1;
                Rect(p.x - size / 2 - rim, p.y - size / 2 - rim, size + 2 * rim, size + 2 * rim, Color.white);
            }
            Rect(p.x - size / 2, p.y - size / 2, size, size, c);
        }
    }
}
