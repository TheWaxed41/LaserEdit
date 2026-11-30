using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// The procedural parts' built-in texture, made in code (no image files): light grey stock-like panels, one tile
    /// per 2 m (WingMesh.UvScale), panel seams every metre with rivet rows beside them, and a faint grain. The alpha is
    /// KSP/Specular's gloss (seams and rivets duller). Tinted per material by _Color.
    /// </summary>
    internal static class WingTextures
    {
        const int Size = 512;
        static Texture2D panel;

        public static Texture2D Panel
        {
            get
            {
                if (panel == null) panel = MakePanel();
                return panel;
            }
        }

        static Texture2D edge;

        /// <summary>The edges' texture: plain metal with a faint lengthwise grain and a joint every metre (edge UVs run
        /// one tile per metre along the edge; across it they wrap round the profile).</summary>
        public static Texture2D Edge
        {
            get
            {
                if (edge != null) return edge;
                const int S = 256;
                edge = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "LaserEdit edges", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                var px = new Color[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        uint h = (uint)(y * 19349663 ^ (x / 16) * 83492791);
                        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                        float v = 0.9f + 0.03f * ((h & 1023) / 1023f);
                        float gloss = 0.5f;
                        int d = Mathf.Min(x, S - x);
                        if (d < 1) { v = 0.66f; gloss = 0.15f; }
                        else if (d < 2) { v = 0.78f; gloss = 0.2f; }
                        px[y * S + x] = new Color(v, v, v, gloss);
                    }
                edge.SetPixels(px);
                edge.Apply(true, false);
                return edge;
            }
        }

        static Texture2D MakePanel()
        {
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = "LaserEdit panels", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var px = new Color[Size * Size];
            const int seam = Size / 2;        // 1 m panels on a 2 m tile
            const int rivetStep = Size / 32;  // rivets every 6.25 cm
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    // grain: cheap hash noise, very faint
                    uint h = (uint)(x * 73856093 ^ y * 19349663);
                    h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                    float n = (h & 1023) / 1023f;
                    float v = 0.92f + 0.03f * n;
                    float gloss = 0.45f;
                    // panel seams (wrapping), 2 px dark line with a 1 px light lip
                    int dx = Mathf.Min(x % seam, seam - x % seam), dy = Mathf.Min(y % seam, seam - y % seam);
                    int d = Mathf.Min(dx, dy);
                    if (d < 1) { v = 0.62f; gloss = 0.15f; }
                    else if (d < 2) { v = 0.74f; gloss = 0.2f; }
                    else if (d < 3) { v = 0.97f; }
                    // rivet rows 6 px inside each seam
                    int rx = x % seam, ry = y % seam;
                    bool nearX = Mathf.Abs(rx - 6) < 2 || Mathf.Abs(rx - (seam - 6)) < 2;
                    bool nearY = Mathf.Abs(ry - 6) < 2 || Mathf.Abs(ry - (seam - 6)) < 2;
                    if ((nearX && Mathf.Abs(y % rivetStep - rivetStep / 2) < 2) || (nearY && Mathf.Abs(x % rivetStep - rivetStep / 2) < 2))
                    { v *= 0.86f; gloss = 0.3f; }
                    px[y * Size + x] = new Color(v, v, v, gloss);
                }
            t.SetPixels(px);
            t.Apply(true, false);
            return t;
        }
    }
}
