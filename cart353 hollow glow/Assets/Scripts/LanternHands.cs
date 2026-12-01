using UnityEngine;

namespace HollowGlow
{
    // Retro first-person hands, in the style of 90s shooters: a flat, pre-shaded sprite of a forearm and fist
    // holding the lantern, pinned to the bottom of the screen. It's drawn in code, pixel by pixel, from simple
    // rounded shapes lit warmly from below by the lantern, with a slight dither for that chunky look. The
    // flame flickers through a few frames (the lantern's real light flickers along with it), the arm swings
    // up into view when picked up, and it bobs in a figure-eight as you walk.
    public class LanternHands : MonoBehaviour
    {
        // Wide, so the arm has room to run off toward the bottom-right corner of the screen.
        private const int Width = 224;
        private const int Height = 128;
        private const int Frames = 4;
        private const float FrameTime = 0.11f;
        private const float RaiseTime = 0.4f;

        private Texture2D[] _frames;
        private Light _light;
        private float _baseIntensity;
        private Transform _player;
        private Vector3 _lastPosition;
        private float _bobPhase;
        private float _bobAmount;
        private float _raised;

        public void Setup(Light light, Transform player)
        {
            _light = light;
            _baseIntensity = light.intensity;
            _player = player;
            _lastPosition = player.position;
            _frames = new Texture2D[Frames];
            for (int f = 0; f < Frames; f++) _frames[f] = HandArt.Draw(f);
        }

        private void Update()
        {
            if (_player == null) return;
            // How fast the player is walking, from how far they moved along the ground this frame.
            Vector3 moved = _player.position - _lastPosition;
            _lastPosition = _player.position;
            moved.y = 0;
            float speed = Time.deltaTime > 0 ? moved.magnitude / Time.deltaTime : 0;
            _bobPhase += Time.deltaTime * Mathf.Lerp(1.2f, 9f, Mathf.Clamp01(speed / 6f));
            _bobAmount = Mathf.Lerp(_bobAmount, Mathf.Clamp01(speed / 3.5f), 1f - Mathf.Exp(-8f * Time.deltaTime));
            _raised = Mathf.Min(_raised + Time.deltaTime / RaiseTime, 1f);

            // The real light breathes with the drawn flame.
            if (_light != null) _light.intensity = _baseIntensity * (0.9f + 0.05f * Frame() + 0.04f * Mathf.Sin(Time.time * 17f));
        }

        private int Frame() => (int)(Time.time / FrameTime) % Frames;

        private void OnGUI()
        {
            if (_frames == null || Event.current.type != EventType.Repaint) return;
            // A little over half the screen tall, sitting low and right of centre, like a held weapon.
            float drawn = Screen.height * 0.62f;
            float pixel = drawn / Height;
            float swing = 0.55f + 0.45f * _bobAmount;
            float bobX = Mathf.Sin(_bobPhase) * 9f * pixel * swing;
            float bobY = Mathf.Abs(Mathf.Cos(_bobPhase)) * 6f * pixel * swing;
            float raise = 1f - Mathf.SmoothStep(0, 1, _raised);
            // Whole pixels only, so the sprite's chunky pixels never shimmer as it moves.
            float x = Mathf.Round((Screen.width * 0.6f - 64f * pixel + bobX) / pixel) * pixel;
            // Tucked a few pixels below the bottom edge, so the arm always runs out of frame, even mid-bob.
            float y = Mathf.Round((Screen.height - drawn + 3f * pixel + bobY + raise * drawn) / pixel) * pixel;
            GUI.DrawTexture(new Rect(x, y, Width * pixel, drawn), _frames[Frame()]);
        }

        private void OnDestroy()
        {
            if (_frames == null) return;
            foreach (Texture2D frame in _frames) Destroy(frame);
        }

        // Paints one frame of the sprite. Coordinates run x to the right and y up, in sprite pixels.
        private static class HandArt
        {
            private static readonly Color Skin = new Color(0.78f, 0.52f, 0.34f);
            private static readonly Color Metal = new Color(0.16f, 0.14f, 0.12f);
            private static readonly Color Glass = new Color(1f, 0.62f, 0.22f);
            private static readonly Color Cloth = new Color(0.3f, 0.26f, 0.32f);
            private static readonly Vector3 LampPosition = new Vector3(60, 34, 14);
            private static readonly Vector3 CaveLight = new Vector3(-0.5f, 0.8f, 0.3f).normalized;

            // A 4x4 ordered-dither pattern, for the slightly gritty, low-colour look.
            private static readonly float[] Bayer =
            {
                0, 8, 2, 10,
                12, 4, 14, 6,
                3, 11, 1, 9,
                15, 7, 13, 5,
            };

            public static Texture2D Draw(int frame)
            {
                var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "Lantern Hands " + frame,
                };
                var colours = new Color[Width * Height];
                var parts = new int[Width * Height];
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    colours[y * Width + x] = Shade(new Vector2(x + 0.5f, y + 0.5f), frame, out parts[y * Width + x]);

                // Ink lines, like a hand-drawn sprite: a dark outline round the whole silhouette, and a crease
                // wherever one part sits in front of another (a finger over the next, the thumb over the fist).
                var pixels = new Color[Width * Height];
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x;
                    int part = parts[i];
                    if (part == 0)
                    {
                        bool touches = Part(parts, x - 1, y) > 0 || Part(parts, x + 1, y) > 0 || Part(parts, x, y - 1) > 0 || Part(parts, x, y + 1) > 0;
                        pixels[i] = touches ? new Color(0.03f, 0.02f, 0.02f, 1f) : Color.clear;
                        continue;
                    }
                    Color colour = colours[i];
                    // Only skin and sleeve get creases; the lantern draws its own lines.
                    if (part >= (int)Layer.Arm && (InFront(parts, x - 1, y, part) || InFront(parts, x + 1, y, part) ||
                                                   InFront(parts, x, y - 1, part) || InFront(parts, x, y + 1, part)))
                        colour *= 0.42f;
                    colour.a = 1f;
                    pixels[i] = Dither(colour, x, y);
                }
                texture.SetPixels(pixels);
                texture.Apply();
                return texture;
            }

            // Which part each pixel belongs to, back to front.
            private enum Layer { None, Lantern, Bail, Arm, Sleeve, Fist, Finger4, Finger3, Finger2, Finger1, Thumb }

            private static int Part(int[] parts, int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? 0 : parts[y * Width + x];

            private static bool InFront(int[] parts, int x, int y, int part) => Part(parts, x, y) > part;

            // The colour of one pixel and which part it belongs to: whichever shape is nearest the viewer there.
            private static Color Shade(Vector2 p, int frame, out int part)
            {
                Color colour = Color.clear;
                part = 0;

                Color lantern = Lantern(p, frame);
                if (lantern.a > 0)
                {
                    colour = lantern;
                    part = (int)Layer.Lantern;
                }

                // The wire bail rising from the lantern's cap up into the fist.
                if (Line(p, new Vector2(52, 59), new Vector2(57, 74), 1.3f) || Line(p, new Vector2(68, 59), new Vector2(63, 74), 1.3f))
                {
                    colour = Metal * 2.2f;
                    part = (int)Layer.Bail;
                }

                // The forearm, reaching in from the bottom-right corner of the screen, with the lamp catching its underside.
                if (Capsule(p, new Vector2(215, -40), new Vector2(84, 84), 19f, 12.5f, out Vector3 armNormal, out float armEdge, out _))
                {
                    colour = Lit(Skin * 0.92f, armNormal, p, armNormal.z * 15f, armEdge);
                    part = (int)Layer.Arm;
                }

                // A rolled-up sleeve of dark, rough cloth, folds running round it, carrying on out of frame.
                if (Capsule(p, new Vector2(228, -52), new Vector2(150, 22), 23f, 20f, out Vector3 sleeveNormal, out float sleeveEdge, out float sleeveT))
                {
                    float folds = 0.82f + 0.18f * Mathf.Sin(sleeveT * 34f + sleeveNormal.x * 2f);
                    colour = Lit(Cloth * folds, sleeveNormal, p, sleeveNormal.z * 20f, sleeveEdge, 0.05f);
                    part = (int)Layer.Sleeve;
                }

                // The back of the fist, with the knuckle ridge as a brighter bump along its left side.
                if (Blob(p, new Vector2(72, 88), new Vector2(18, 15), out Vector3 fistNormal, out float fistEdge))
                {
                    colour = Lit(Skin, fistNormal, p, fistNormal.z * 15f, fistEdge);
                    float ridge = Mathf.Exp(-Mathf.Pow((p.x - 60f) / 3.5f, 2f));
                    colour *= 1f + 0.18f * ridge;
                    part = (int)Layer.Fist;
                }

                // Four fingers curled round the handle, bottom one first so each sits over the one below. Each
                // has a crease at its middle joint, a slightly fatter tip, and a nail catching the light.
                Vector2[] starts = { new Vector2(66, 99), new Vector2(66, 90), new Vector2(65, 81), new Vector2(63, 73) };
                float[] lengths = { 19f, 20f, 18f, 14f };
                for (int f = 3; f >= 0; f--)
                {
                    Vector2 tip = starts[f] - new Vector2(lengths[f], 2f);
                    if (!Capsule(p, starts[f], tip, 5.2f, 5.6f, out Vector3 fingerNormal, out float fingerEdge, out float along)) continue;
                    Color finger = Lit(Skin * 1.03f, fingerNormal, p, fingerNormal.z * 6f, fingerEdge * 0.7f);
                    finger *= 1f - 0.35f * Mathf.Exp(-Mathf.Pow((along - 0.5f) / 0.05f, 2f));
                    // The nail: a paler, glossier patch on the tip, toward the viewer.
                    if (along > 0.82f && fingerNormal.y > -0.2f && fingerNormal.z > 0.55f)
                        finger = Color.Lerp(finger, new Color(1f, 0.82f, 0.7f) * finger.maxColorComponent * 1.25f, 0.55f);
                    colour = finger;
                    part = (int)Layer.Finger1 - f;
                }

                // The thumb, wrapped over the top of the fingers.
                if (Capsule(p, new Vector2(84, 104), new Vector2(53, 102), 6.4f, 5.4f, out Vector3 thumbNormal, out float thumbEdge, out float thumbT))
                {
                    Color thumb = Lit(Skin * 0.98f, thumbNormal, p, thumbNormal.z * 7f, thumbEdge * 0.8f);
                    thumb *= 1f - 0.3f * Mathf.Exp(-Mathf.Pow((thumbT - 0.55f) / 0.05f, 2f));
                    if (thumbT > 0.84f && thumbNormal.y > 0f && thumbNormal.z > 0.5f)
                        thumb = Color.Lerp(thumb, new Color(1f, 0.82f, 0.7f) * thumb.maxColorComponent * 1.25f, 0.55f);
                    colour = thumb;
                    part = (int)Layer.Thumb;
                }

                return colour;
            }

            // The lantern hanging below the fist: a cap, glass lit from within by a flickering flame, posts and a base.
            private static Color Lantern(Vector2 p, int frame)
            {
                // Base and cap: dark iron with a faint warm edge where the glow catches them.
                if (p.y >= 14 && p.y < 22 && p.x >= 46 && p.x < 74) return Metal * (1f + 0.6f * Mathf.InverseLerp(14, 22, p.y));
                float capWidth = Mathf.Lerp(12f, 8f, Mathf.InverseLerp(52, 58, p.y));
                if (p.y >= 52 && p.y < 58 && Mathf.Abs(p.x - 60) < capWidth) return Metal * (1f + 0.5f * Mathf.InverseLerp(58, 52, p.y));
                if (p.y >= 58 && p.y < 61 && Mathf.Abs(p.x - 60) < 4) return Metal;
                if (p.y < 22 || p.y >= 52 || p.x < 49 || p.x >= 71) return Color.clear;

                // Corner posts, and a band holding the glass halfway up.
                if (p.x < 51 || p.x >= 69) return Metal * (p.x < 51 ? 1.1f : 1.6f);
                if (p.y >= 41 && p.y < 43) return Metal * 1.5f;

                // The flame: a teardrop that stretches and leans a little differently each frame.
                float height = 12f + (frame % 2) * 2.5f + (frame == 3 ? 1.5f : 0f);
                float lean = (frame - 1.5f) * 0.6f;
                Vector2 local = p - new Vector2(60 + lean * (p.y - 26) / height, 26);
                float along = local.y / height;
                float width = 4.2f * Mathf.Sin(Mathf.Clamp01(along) * Mathf.PI * 0.95f + 0.15f) * (1f - along * 0.35f);
                float inFlame = along >= 0 && along <= 1 ? 1f - Mathf.Abs(local.x) / Mathf.Max(width, 0.01f) : -1f;
                if (inFlame > 0)
                {
                    Color hot = Color.Lerp(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.97f, 0.75f), Mathf.Clamp01(inFlame * 1.6f) * (1f - along * 0.5f));
                    return hot * 1.6f;
                }

                // The glass, glowing brightest close to the flame, with a pale streak of reflection down one side.
                float glow = 1f / (1f + Vector2.Distance(p, new Vector2(60, 31)) * 0.12f);
                Color glass = Glass * (0.35f + glow * 1.1f);
                if (p.x >= 53 && p.x < 55 && p.y > 24 && p.y < 49) glass = Color.Lerp(glass, new Color(1f, 0.95f, 0.8f), 0.45f);
                return glass;
            }

            // A surface lit warmly from below by the lantern, with a glossy glint where the lamp reflects
            // toward the viewer, a faint cool rim of cave light along its upper edges, and darker toward the
            // edge of each shape so it reads as round.
            private static Color Lit(Color baseColour, Vector3 normal, Vector2 p, float depth, float edge, float shine = 0.22f)
            {
                Vector3 toLamp = LampPosition - new Vector3(p.x, p.y, depth);
                float distance = toLamp.magnitude;
                toLamp /= distance;
                float falloff = 2400f / (distance * distance + 900f);
                float lamp = Mathf.Max(Vector3.Dot(normal, toLamp), 0) * falloff;
                float glint = Mathf.Pow(Mathf.Max(Vector3.Dot(normal, (toLamp + Vector3.forward).normalized), 0), 14f) * falloff * shine;
                float rim = Mathf.Pow(Mathf.Clamp01(1f - normal.z), 2f) * Mathf.Max(Vector3.Dot(normal, CaveLight), 0);
                var warm = new Color(1f, 0.78f, 0.5f);
                Color colour = baseColour * (new Color(0.13f, 0.13f, 0.14f) + warm * lamp * 1.15f)
                               + warm * glint + new Color(0.25f, 0.42f, 0.42f) * rim * 0.55f;
                colour *= Mathf.Lerp(0.6f, 1f, edge);
                colour.a = 1f;
                return colour;
            }

            // A rounded tube from a to b whose radius tapers from ra to rb. Gives the surface normal there,
            // treating the tube as round, and how far inside the edge the point is (0 at the edge, 1 well inside).
            private static bool Capsule(Vector2 p, Vector2 a, Vector2 b, float ra, float rb, out Vector3 normal, out float edge, out float t)
            {
                Vector2 ab = b - a;
                t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                Vector2 closest = a + ab * t;
                float radius = Mathf.Lerp(ra, rb, t);
                Vector2 offset = p - closest;
                float d = offset.magnitude;
                normal = Vector3.forward;
                edge = 0;
                if (d > radius) return false;
                Vector2 flat = offset / radius;
                normal = new Vector3(flat.x, flat.y, Mathf.Sqrt(Mathf.Max(1f - flat.sqrMagnitude, 0f))).normalized;
                edge = Mathf.Clamp01((radius - d) / 2.5f);
                return true;
            }

            // A rounded lump (the back of the fist), shaded like a squashed ball.
            private static bool Blob(Vector2 p, Vector2 centre, Vector2 half, out Vector3 normal, out float edge)
            {
                Vector2 local = new Vector2((p.x - centre.x) / half.x, (p.y - centre.y) / half.y);
                float r = Mathf.Pow(Mathf.Pow(Mathf.Abs(local.x), 3f) + Mathf.Pow(Mathf.Abs(local.y), 3f), 1f / 3f);
                normal = Vector3.forward;
                edge = 0;
                if (r > 1f) return false;
                normal = new Vector3(local.x * 0.8f, local.y * 0.8f, Mathf.Sqrt(Mathf.Max(1f - r * r, 0.05f))).normalized;
                edge = Mathf.Clamp01((1f - r) * 6f);
                return true;
            }

            private static bool Line(Vector2 p, Vector2 a, Vector2 b, float thickness)
            {
                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                return Vector2.Distance(p, a + ab * t) < thickness;
            }

            // Steps each colour channel down to a few levels, nudged by the dither pattern.
            private static Color Dither(Color colour, int x, int y)
            {
                const float levels = 18f;
                float nudge = (Bayer[(y % 4) * 4 + x % 4] / 16f - 0.5f) / levels;
                return new Color(
                    Mathf.Round(Mathf.Clamp01(colour.r + nudge) * levels) / levels,
                    Mathf.Round(Mathf.Clamp01(colour.g + nudge) * levels) / levels,
                    Mathf.Round(Mathf.Clamp01(colour.b + nudge) * levels) / levels,
                    1f);
            }
        }
    }
}
