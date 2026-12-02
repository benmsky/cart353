using UnityEngine;

namespace HollowGlow
{
    // little pixel icons for the hotbar, painted in code once and kept
    public static class ItemIcons
    {
        private const int Size = 32;
        private static Texture2D _lantern, _pickaxe, _shard, _can;

        public static Texture2D For(Item item)
        {
            switch (item)
            {
                case Item.Lantern: return _lantern != null ? _lantern : _lantern = Paint(Lantern);
                case Item.Pickaxe: return _pickaxe != null ? _pickaxe : _pickaxe = Paint(Pickaxe);
                case Item.Shard: return _shard != null ? _shard : _shard = Paint(Shard);
                case Item.Can: return _can != null ? _can : _can = Paint(Can);
                default: return null;
            }
        }

        // runs a shape function over every pixel, then outlines + dithers it like the hand sprites
        private static Texture2D Paint(System.Func<Vector2, Color> shape)
        {
            var colours = new Color[Size * Size];
            var parts = new int[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                Color c = shape(new Vector2(x + 0.5f, y + 0.5f));
                colours[y * Size + x] = c;
                parts[y * Size + x] = c.a > 0 ? 1 : 0;
            }
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels(LanternHands.HandArt.Ink(colours, parts, Size, Size, int.MaxValue));
            texture.Apply();
            return texture;
        }

        // dark caps, glowing glass with a flame, wire handle on top
        private static Color Lantern(Vector2 p)
        {
            var metal = new Color(0.22f, 0.2f, 0.19f);
            if (In(p, new Vector2(11, 26), new Vector2(13, 29), 0.9f) || In(p, new Vector2(21, 26), new Vector2(19, 29), 0.9f)
                || In(p, new Vector2(13, 29), new Vector2(19, 29), 0.9f)) return metal * 1.6f;
            if (p.y >= 5 && p.y < 8 && Mathf.Abs(p.x - 16) < 7) return metal;
            if (p.y >= 23 && p.y < 26 && Mathf.Abs(p.x - 16) < 6.5f) return metal;
            if (p.y >= 8 && p.y < 23 && Mathf.Abs(p.x - 16) < 5.5f)
            {
                if (Mathf.Abs(p.x - 16) >= 4.5f) return metal * 1.3f; // posts
                if (In(p, new Vector2(16, 11), new Vector2(16, 17), 1.8f)) return new Color(1f, 0.95f, 0.7f);
                float glow = 1f - Vector2.Distance(p, new Vector2(16, 13)) / 12f;
                return new Color(1f, 0.6f, 0.2f) * (0.6f + glow * 0.6f);
            }
            return Color.clear;
        }

        // diagonal handle, curved iron head across the top end
        private static Color Pickaxe(Vector2 p)
        {
            var dir = new Vector2(0.707f, 0.707f);
            var side = new Vector2(-0.707f, 0.707f);
            var head = new Vector2(23, 23);
            for (int s = 0; s < 8; s++)
            {
                float u0 = -1f + s / 4f, u1 = -1f + (s + 1) / 4f;
                Vector2 a = head + side * (u0 * 12f) - dir * (u0 * u0 * 4f);
                Vector2 b = head + side * (u1 * 12f) - dir * (u1 * u1 * 4f);
                float r = Mathf.Lerp(2.8f, 0.7f, Mathf.Abs((u0 + u1) * 0.5f));
                if (In(p, a, b, r)) return new Color(0.62f, 0.63f, 0.68f) * (0.85f + 0.25f * Mathf.Abs(u0));
            }
            if (In(p, new Vector2(5, 5), head + dir * 1.5f, 1.9f)) return new Color(0.55f, 0.35f, 0.17f);
            return Color.clear;
        }

        // violet crystal, light facet on one side, dark on the other
        private static Color Shard(Vector2 p)
        {
            var root = new Vector2(10, 6);
            var tip = new Vector2(23, 27);
            Vector2 axis = (tip - root).normalized;
            float along = Vector2.Dot(p - root, axis) / (tip - root).magnitude;
            if (along < 0 || along > 1) return Color.clear;
            float half = along < 0.72f ? 4.2f : Mathf.Lerp(4.2f, 0.3f, (along - 0.72f) / 0.28f);
            float across = Vector2.Dot(p - root, new Vector2(-axis.y, axis.x));
            if (Mathf.Abs(across) > half) return Color.clear;
            var deep = new Color(0.4f, 0.2f, 0.7f);
            var bright = new Color(0.85f, 0.65f, 1f);
            Color c = Color.Lerp(deep, bright, along);
            return c * (across > 0 ? 1.15f : 0.75f) * (Mathf.Abs(across) < 0.8f ? 1.25f : 1f);
        }

        // green watering can: round body, spout up to the left with a rose on the end, handle on top
        private static Color Can(Vector2 p)
        {
            var paint = new Color(0.32f, 0.52f, 0.36f);
            if (In(p, new Vector2(4, 22), new Vector2(7, 25), 2.4f)) return paint * 1.25f; // rose
            if (In(p, new Vector2(10, 13), new Vector2(5, 23), 1.3f)) return paint * 1.1f;   // spout
            if (In(p, new Vector2(13, 22), new Vector2(15, 26), 1.1f) || In(p, new Vector2(15, 26), new Vector2(23, 26), 1.1f)
                || In(p, new Vector2(23, 26), new Vector2(25, 22), 1.1f)) return paint * 0.8f; // handle
            if (p.x > 10 && p.x < 28 && p.y > 5 && p.y < 22)
            {
                // round-ish body, lit from the left
                float shade = Mathf.Lerp(1.25f, 0.7f, Mathf.InverseLerp(10, 28, p.x));
                return paint * shade;
            }
            return Color.clear;
        }

        private static bool In(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0;
            return Vector2.Distance(p, a + ab * t) < r;
        }
    }
}
