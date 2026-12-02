using UnityEngine;
using UnityEngine.InputSystem;

namespace HollowGlow
{
    // right hand holding the pickaxe, same doom/duke sprite style as the lantern hand
    // click to swing: wind up -> swing -> strike -> back. each pose is its own drawn frame
    public class PickaxeHands : MonoBehaviour
    {
        private const int Width = 200;
        private const int Height = 176;
        private const float RaiseTime = 0.4f;

        // pose = where the fist is + which way the handle points (degrees, 0 = right, 90 = up)
        private static readonly (Vector2 fist, float angle)[] Poses =
        {
            (new Vector2(118, 52), 108f), // idle, resting up and to the left
            (new Vector2(128, 82), 72f),  // wind up, raised overhead
            (new Vector2(104, 72), 135f), // halfway down
            (new Vector2(80, 48), 168f),  // strike, head down near the middle of the screen
        };

        // swing timeline: (frame, how long it shows)
        private static readonly (int frame, float time)[] Swing =
        {
            (1, 0.13f), (2, 0.05f), (3, 0.14f), (2, 0.1f),
        };
        private const int StrikeStep = 2;

        private Texture2D[] _litFrames;  // with the lantern lighting it
        private Texture2D[] _darkFrames; // no lantern
        // drawn once and reused, drawing them is slow
        private static Texture2D[] _litCache, _darkCache;
        private Transform _player;
        private Vector3 _lastPosition;
        private float _bobPhase;
        private float _bobAmount;
        private float _raised;
        private int _swingStep = -1;
        private Target _target;
        private float _glow;
        private static Texture2D _ring, _haze;
        private float _swingTime;

        // draws all the frames up front (called while the cave loads so picking it up doesn't freeze)
        public static void Prewarm()
        {
            if (_litCache != null && _litCache[0] != null) return;
            _litCache = new Texture2D[Poses.Length];
            _darkCache = new Texture2D[Poses.Length];
            for (int f = 0; f < Poses.Length; f++)
            {
                _litCache[f] = PickaxeArt.Draw(Poses[f].fist, Poses[f].angle, true);
                _darkCache[f] = PickaxeArt.Draw(Poses[f].fist, Poses[f].angle, false);
            }
        }

        public void Setup(Transform player)
        {
            _player = player;
            _lastPosition = player.position;
            Prewarm();
            _litFrames = _litCache;
            _darkFrames = _darkCache;
        }

        private void Update()
        {
            if (_player == null) return;
            // same bob as the lantern hand so they move together
            Vector3 moved = _player.position - _lastPosition;
            _lastPosition = _player.position;
            moved.y = 0;
            float speed = Time.deltaTime > 0 ? moved.magnitude / Time.deltaTime : 0;
            _bobPhase += Time.deltaTime * Mathf.Lerp(1.2f, 9f, Mathf.Clamp01(speed / 6f));
            _bobAmount = Mathf.Lerp(_bobAmount, Mathf.Clamp01(speed / 3.5f), 1f - Mathf.Exp(-8f * Time.deltaTime));
            _raised = Mathf.Min(_raised + Time.deltaTime / RaiseTime, 1f);

            // reticle: what would a swing hit right now
            _target = Look(out _, out _);
            _glow = Mathf.MoveTowards(_glow, _target == Target.Crystal ? 1f : 0f, Time.deltaTime * 8f);

            // click to swing, only once the cursor's locked (that first click just locks it)
            bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked;
            if (click && _swingStep < 0 && _raised >= 1f)
            {
                _swingStep = 0;
                _swingTime = 0;
                Sfx.Swing(transform.position + transform.forward * 0.5f);
            }
            if (_swingStep < 0) return;
            _swingTime += Time.deltaTime;
            while (_swingStep >= 0 && _swingTime >= Swing[_swingStep].time)
            {
                _swingTime -= Swing[_swingStep].time;
                _swingStep++;
                if (_swingStep == StrikeStep) Strike();
                if (_swingStep >= Swing.Length) _swingStep = -1;
            }
        }

        private const float Reach = 3f;
        private const float AimHelp = 30f; // degrees off the crosshair a crystal can be and still get hit

        // what a swing right now would land on
        private enum Target { Nothing, Rock, Stump, Crystal }

        // forgiving on purpose: fat ray first, then the closest whole crystal near the crosshair
        // used by the swing and every frame by the reticle so they always agree
        private Target Look(out CrystalCluster cluster, out Vector3 point)
        {
            Vector3 eye = transform.position;
            Vector3 aim = transform.forward;

            // 1. fat ray straight ahead
            bool hitSomething = Physics.SphereCast(eye, 0.3f, aim, out RaycastHit hit, Reach, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            cluster = hitSomething ? hit.collider.GetComponentInParent<CrystalCluster>() : null;
            point = hit.point;
            if (cluster != null && !cluster.Broken) return Target.Crystal;

            // 2. didn't land square on a crystal, look for one just off the crosshair
            if (FindCrystal(eye, aim, out CrystalCluster nearby, out Vector3 nearbyPoint))
            {
                cluster = nearby;
                point = nearbyPoint;
                return Target.Crystal;
            }

            // 3. stumps, rock, whatever else
            if (!hitSomething) return Target.Nothing;
            return cluster != null ? Target.Stump : Target.Rock;
        }

        // crystals break, anything else just makes noise
        private void Strike()
        {
            switch (Look(out CrystalCluster cluster, out Vector3 point))
            {
                case Target.Crystal:
                case Target.Stump:
                    cluster.Hit(point, transform.forward);
                    break;
                case Target.Rock:
                    Noise.Make(point, 0.45f);
                    Sfx.Clink(point);
                    break;
            }
        }

        // whole crystal cluster in reach, closest to where you're looking, with nothing solid in the way
        private static bool FindCrystal(Vector3 eye, Vector3 aim, out CrystalCluster best, out Vector3 point)
        {
            best = null;
            point = Vector3.zero;
            float bestAngle = AimHelp;
            Collider[] near = Physics.OverlapSphere(eye + aim * Reach * 0.5f, Reach * 0.65f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            foreach (Collider collider in near)
            {
                var cluster = collider.GetComponentInParent<CrystalCluster>();
                if (cluster == null || cluster.Broken || cluster.Pieces == null) continue;
                foreach (CrystalPiece piece in cluster.Pieces)
                {
                    // aim at the middle of each crystal
                    Vector3 target = piece.Root + piece.Grow * piece.Length * 0.5f;
                    Vector3 toTarget = target - eye;
                    float distance = toTarget.magnitude;
                    if (distance > Reach + piece.Length * 0.5f) continue;
                    float angle = Vector3.Angle(aim, toTarget);
                    if (angle >= bestAngle) continue;
                    // rock in the way? (hitting the crystal itself first is fine)
                    if (Physics.Raycast(eye, toTarget / distance, out RaycastHit blocker, distance - 0.2f, Physics.DefaultRaycastLayers,
                            QueryTriggerInteraction.Ignore) && blocker.collider.GetComponentInParent<CrystalCluster>() != cluster)
                        continue;
                    bestAngle = angle;
                    best = cluster;
                    point = target;
                }
            }
            return best != null;
        }

        private int Frame() => _swingStep < 0 ? 0 : Swing[_swingStep].frame;

        private void OnGUI()
        {
            if (_litFrames == null || Event.current.type != EventType.Repaint) return;
            // same pixel size as the lantern hand
            float pixel = Screen.height * 0.62f / 128f;
            float swing = 0.55f + 0.45f * _bobAmount;
            float bobX = Mathf.Sin(_bobPhase) * 9f * pixel * swing;
            float bobY = Mathf.Abs(Mathf.Cos(_bobPhase)) * 6f * pixel * swing;
            float raise = 1f - Mathf.SmoothStep(0, 1, _raised);
            // fist sits about two thirds across, sprite bottom tucked under the screen edge
            float x = Mathf.Round((Screen.width * 0.66f - Poses[0].fist.x * pixel + bobX) / pixel) * pixel;
            float y = Mathf.Round((Screen.height - Height * pixel + 3f * pixel + bobY + raise * Height * pixel) / pixel) * pixel;
            Texture2D[] frames = Inventory.LanternInLeftHand ? _litFrames : _darkFrames;
            GUI.DrawTexture(new Rect(x, y, Width * pixel, Height * pixel), frames[Frame()]);
            DrawReticle();
        }

        // ring in the middle of the screen: faint = nothing in reach, white = rock/stump, glowing violet = crystal
        private void DrawReticle()
        {
            if (_ring == null) MakeReticle();
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            float size = Mathf.Round(Screen.height * 0.028f * (1f + 0.25f * _glow));
            var violet = new Color(0.85f, 0.6f, 1f);

            // soft pulsing glow behind it when a crystal's in reach
            if (_glow > 0.01f)
            {
                float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 7f);
                float glowSize = size * 3.2f;
                Color haze = violet;
                haze.a = 0.55f * _glow * pulse;
                GUI.DrawTexture(new Rect(centre.x - glowSize * 0.5f, centre.y - glowSize * 0.5f, glowSize, glowSize), _haze,
                    ScaleMode.StretchToFill, true, 0, haze, 0, 0);
            }

            Color ring = _target == Target.Nothing ? new Color(1f, 1f, 1f, 0.3f) : Color.white;
            ring = Color.Lerp(ring, violet, _glow);
            GUI.DrawTexture(new Rect(Mathf.Round(centre.x - size * 0.5f), Mathf.Round(centre.y - size * 0.5f), size, size), _ring,
                ScaleMode.StretchToFill, true, 0, ring, 0, 0);
        }

        // pixel ring with a dot in the middle + a soft round haze, made once
        private static void MakeReticle()
        {
            const int ringSize = 15;
            _ring = new Texture2D(ringSize, ringSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < ringSize; y++)
            for (int x = 0; x < ringSize; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(7, 7));
                bool on = Mathf.Abs(d - 5.5f) < 0.75f || d < 1f;
                // dark edge around the white so it shows on bright crystals too
                bool edge = !on && (Mathf.Abs(d - 5.5f) < 1.6f || d < 1.9f);
                _ring.SetPixel(x, y, on ? Color.white : edge ? new Color(0, 0, 0, 0.6f) : Color.clear);
            }
            _ring.Apply();

            const int hazeSize = 32;
            _haze = new Texture2D(hazeSize, hazeSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < hazeSize; y++)
            for (int x = 0; x < hazeSize; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(16, 16)) / 16f;
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2f);
                _haze.SetPixel(x, y, new Color(1, 1, 1, a));
            }
            _haze.Apply();
        }

        // draws one pose, x right y up. the hand part is shared with the shard hand
        internal static class PickaxeArt
        {
            private static readonly Color Skin = new Color(0.78f, 0.52f, 0.34f);
            private static readonly Color Cloth = new Color(0.3f, 0.26f, 0.32f);
            private static readonly Color Wood = new Color(0.46f, 0.29f, 0.15f);
            private static readonly Color Iron = new Color(0.36f, 0.37f, 0.42f);
            private const float HeadReach = 34f; // how far each point of the head sticks out
            private const float HeadBend = 11f;  // how much the points curve back toward the hand
            // lantern's in the left hand, so the light comes from off the left side
            private static readonly Vector3 LampPosition = new Vector3(-80, 30, 40);
            private static readonly Vector3 CaveLight = new Vector3(-0.5f, 0.8f, 0.3f).normalized;

            internal enum Layer { None, Handle, Head, Arm, Sleeve, Fist, Finger4, Finger3, Finger2, Finger1, Thumb }

            public static Texture2D Draw(Vector2 fist, float angle, bool lantern)
            {
                var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "Pickaxe Hands",
                };
                var colours = new Color[Width * Height];
                var parts = new int[Width * Height];
                float radians = angle * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)); // along the handle toward the head
                var side = new Vector2(-dir.y, dir.x);                         // the way the pick points
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    colours[y * Width + x] = Shade(new Vector2(x + 0.5f, y + 0.5f), fist, dir, side, lantern, out parts[y * Width + x]);
                texture.SetPixels(LanternHands.HandArt.Ink(colours, parts, Width, Height, (int)Layer.Handle));
                texture.Apply();
                return texture;
            }

            private static Color Shade(Vector2 p, Vector2 fist, Vector2 dir, Vector2 side, bool lantern, out int part)
            {
                Color colour = Color.clear;
                part = 0;

                Vector2 head = fist + dir * 66f;

                // thick wooden handle, wider knob at the bottom, grain running along it, tip poking out the top of the head
                if (Capsule(p, fist - dir * 30f, head + dir * 5f, 5.6f, 4.6f, out Vector3 n, out float edge, out float t)
                    || Capsule(p, fist - dir * 33f, fist - dir * 28f, 6.6f, 6f, out n, out edge, out t))
                {
                    float grain = 0.85f + 0.15f * Mathf.Sin(t * 70f + n.x * 3f);
                    colour = Lit(Wood * grain, n, p, n.z * 5f, edge, 0.08f, lantern);
                    part = (int)Layer.Handle;
                }

                // head: one long crescent across the top of the handle, pointed at both ends,
                // both points curving back down toward the hand. thick in the middle, sharp at the tips
                const int segments = 12;
                bool iron = false;
                float across = 0;
                for (int s = 0; s < segments && !iron; s++)
                {
                    float u0 = -1f + 2f * s / segments, u1 = -1f + 2f * (s + 1) / segments;
                    Vector2 a = head + side * (u0 * HeadReach) - dir * (u0 * u0 * HeadBend);
                    Vector2 b = head + side * (u1 * HeadReach) - dir * (u1 * u1 * HeadBend);
                    float ra = Mathf.Lerp(6.2f, 1f, Mathf.Pow(Mathf.Abs(u0), 1.4f));
                    float rb = Mathf.Lerp(6.2f, 1f, Mathf.Pow(Mathf.Abs(u1), 1.4f));
                    iron = Capsule(p, a, b, ra, rb, out n, out edge, out float segmentT);
                    across = Mathf.Lerp(u0, u1, segmentT);
                }
                // the eye: chunky block where the handle goes through
                bool eye = Capsule(p, head - dir * 7f, head + dir * 5f, 7.6f, 7f, out Vector3 eyeNormal, out float eyeEdge, out _);
                if (eye)
                {
                    n = eyeNormal;
                    edge = eyeEdge;
                }
                if (iron || eye)
                {
                    Color metal = Lit(Iron, n, p, n.z * 6f, edge, 0.7f, lantern);
                    // bright worn edge along the tips, darker near the eye
                    if (!eye) metal *= 0.9f + 0.35f * Mathf.Pow(Mathf.Abs(across), 3f);
                    colour = metal;
                    part = (int)Layer.Head;
                }

                DrawHand(p, fist, dir, side, lantern, ref colour, ref part);
                return colour;
            }

            // arm, sleeve, fist, fingers + thumb wrapped round something held along `dir`
            internal static void DrawHand(Vector2 p, Vector2 fist, Vector2 dir, Vector2 side, bool lantern, ref Color colour, ref int part)
            {
                Vector3 n;
                float edge;
                // forearm from the bottom right corner to the wrist
                Vector2 wrist = fist - dir * 6f - side * 4f;
                var corner = new Vector2(250, -60);
                if (Capsule(p, corner, wrist, 20f, 13f, out n, out edge, out _))
                {
                    colour = Lit(Skin * 0.92f, n, p, n.z * 15f, edge, 0.22f, lantern);
                    part = (int)Layer.Arm;
                }

                // rolled sleeve, same as the other arm
                if (Capsule(p, corner + new Vector2(14, -18), Vector2.Lerp(corner, wrist, 0.45f), 24f, 21f, out n, out edge, out float sleeveT))
                {
                    float folds = 0.82f + 0.18f * Mathf.Sin(sleeveT * 34f + n.x * 2f);
                    colour = Lit(Cloth * folds, n, p, n.z * 20f, edge, 0.05f, lantern);
                    part = (int)Layer.Sleeve;
                }

                // back of the hand wrapped round the handle
                if (Capsule(p, fist - dir * 10f, fist + dir * 9f, 13f, 12f, out n, out edge, out _))
                {
                    colour = Lit(Skin, n, p, n.z * 14f, edge, 0.22f, lantern);
                    part = (int)Layer.Fist;
                }

                // four fingers across the handle, knuckles toward the pick side
                for (int f = 3; f >= 0; f--)
                {
                    Vector2 knuckle = fist + dir * (-9f + f * 6f);
                    if (!Capsule(p, knuckle - side * 2f, knuckle + side * 12f, 4.6f, 4.2f, out n, out edge, out float along)) continue;
                    Color finger = Lit(Skin * 1.03f, n, p, n.z * 5f, edge * 0.7f, 0.22f, lantern);
                    finger *= 1f - 0.3f * Mathf.Exp(-Mathf.Pow((along - 0.55f) / 0.06f, 2f)); // joint crease
                    colour = finger;
                    part = (int)Layer.Finger1 - f;
                }

                // thumb along the other side of the handle
                if (Capsule(p, fist - dir * 4f - side * 7f, fist + dir * 12f - side * 4f, 5f, 4.4f, out n, out edge, out _))
                {
                    colour = Lit(Skin * 0.98f, n, p, n.z * 6f, edge * 0.8f, 0.22f, lantern);
                    part = (int)Layer.Thumb;
                }
            }

            // lantern light from the left (if carrying it) + glint + teal cave rim + darker edges
            internal static Color Lit(Color baseColour, Vector3 normal, Vector2 p, float depth, float edge, float shine, bool lantern)
            {
                Vector3 toLamp = LampPosition - new Vector3(p.x, p.y, depth);
                float distance = toLamp.magnitude;
                toLamp /= distance;
                float falloff = lantern ? 45000f / (distance * distance + 20000f) : 0f;
                float lamp = Mathf.Max(Vector3.Dot(normal, toLamp), 0) * falloff;
                float glint = Mathf.Pow(Mathf.Max(Vector3.Dot(normal, (toLamp + Vector3.forward).normalized), 0), 14f) * falloff * shine;
                float rim = Mathf.Pow(Mathf.Clamp01(1f - normal.z), 2f) * Mathf.Max(Vector3.Dot(normal, CaveLight), 0);
                var warm = new Color(1f, 0.78f, 0.5f);
                // a bit more ambient without the lantern so it's not pitch black
                float ambient = lantern ? 0.13f : 0.2f;
                Color colour = baseColour * (new Color(ambient, ambient, ambient * 1.05f) + warm * lamp * 1.15f)
                               + warm * glint + new Color(0.25f, 0.42f, 0.42f) * rim * (lantern ? 0.55f : 0.8f);
                colour *= Mathf.Lerp(0.6f, 1f, edge);
                colour.a = 1f;
                return colour;
            }

            private static bool Capsule(Vector2 p, Vector2 a, Vector2 b, float ra, float rb, out Vector3 normal, out float edge, out float t) =>
                LanternHands.HandArt.Capsule(p, a, b, ra, rb, out normal, out edge, out t);
        }
    }
}
