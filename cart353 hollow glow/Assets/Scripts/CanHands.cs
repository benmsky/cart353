using UnityEngine;
using UnityEngine.InputSystem;

namespace HollowGlow
{
    // right hand holding the watering can, same sprite style as the other hands
    // next to a pool: click = scoop it full. anywhere else: hold click = tip it + pour
    // pouring on a cave flower waters it (CaveFlower does the growing)
    public class CanHands : MonoBehaviour
    {
        private const int Width = 200;
        private const int Height = 176;
        private const float RaiseTime = 0.35f;
        private const float PourSeconds = 5f; // a full can pours for this long
        private const float TipSpeed = 6f;

        // pose = how far the can's tipped (degrees), level or pouring
        private static readonly float[] Tilts = { 0f, 38f };
        private static Texture2D[] _litCache, _darkCache;

        private Transform _player;
        private Vector3 _lastPosition;
        private float _bobPhase, _bobAmount, _raised;
        private float _tip; // 0 level, 1 pouring
        private ParticleSystem _stream;
        private AudioSource _sound;
        private string _hint;

        public static void Prewarm()
        {
            if (_litCache != null && _litCache[0] != null) return;
            _litCache = new Texture2D[Tilts.Length];
            _darkCache = new Texture2D[Tilts.Length];
            for (int f = 0; f < Tilts.Length; f++)
            {
                _litCache[f] = CanArt.Draw(Tilts[f], true);
                _darkCache[f] = CanArt.Draw(Tilts[f], false);
            }
        }

        public void Setup(Transform player)
        {
            Prewarm();
            _player = player;
            _lastPosition = player.position;
            MakeStream();
            _sound = gameObject.AddComponent<AudioSource>();
            _sound.clip = Sfx.PourLoop();
            _sound.loop = true;
            _sound.volume = 0f;
            _sound.spatialBlend = 0f;
            _sound.Play();
        }

        private void OnDestroy()
        {
            if (_stream != null) Destroy(_stream.gameObject);
            if (_sound != null) Destroy(_sound);
        }

        private void Update()
        {
            if (_player == null) return;
            Vector3 moved = _player.position - _lastPosition;
            _lastPosition = _player.position;
            moved.y = 0;
            float speed = Time.deltaTime > 0 ? moved.magnitude / Time.deltaTime : 0;
            _bobPhase += Time.deltaTime * Mathf.Lerp(1.2f, 9f, Mathf.Clamp01(speed / 6f));
            _bobAmount = Mathf.Lerp(_bobAmount, Mathf.Clamp01(speed / 3.5f), 1f - Mathf.Exp(-8f * Time.deltaTime));
            _raised = Mathf.Min(_raised + Time.deltaTime / RaiseTime, 1f);

            Inventory inventory = Inventory.Instance;
            if (inventory == null) return;
            bool locked = Cursor.lockState == CursorLockMode.Locked && Mouse.current != null;
            bool pressed = locked && Mouse.current.leftButton.wasPressedThisFrame;
            bool held = locked && Mouse.current.leftButton.isPressed;
            bool atPool = PoolLife.LookingAtWater(transform.position, transform.forward, 2.5f);

            // scoop: the can dips down out of view and comes back up full
            if (pressed && atPool && inventory.Water < 0.99f)
            {
                inventory.Fill();
                Sfx.Fill(transform.position + transform.forward * 0.5f - transform.up * 0.5f);
                _raised = 0f;
            }

            bool pouring = held && _raised >= 1f && inventory.Water > 0f && !(atPool && inventory.Water < 0.99f);
            _tip = Mathf.MoveTowards(_tip, pouring ? 1f : 0f, Time.deltaTime * TipSpeed);
            bool flowing = pouring && _tip > 0.6f;
            if (flowing)
            {
                float poured = inventory.UseWater(Time.deltaTime / PourSeconds) * PourSeconds;
                CaveFlower flower = CaveFlower.Find(transform.position, transform.forward);
                if (flower != null && poured > 0) flower.Water(poured);
                // spawn cave floor: where the water lands gets wet, moss grows from there
                if (MossGarden.Current != null && poured > 0) WaterGround(poured);
            }

            ParticleSystem.EmissionModule emission = _stream.emission;
            emission.rateOverTime = flowing ? 140f : 0f;
            _sound.volume = Mathf.MoveTowards(_sound.volume, flowing ? 0.45f : 0f, Time.deltaTime * 3f);

            _hint = atPool && inventory.Water < 0.99f ? "Click to fill the watering can"
                : held && inventory.Water <= 0f ? "The can's empty, fill it at a pool" : null;
        }

        // finds where the stream is landing: along the stream first, then where you're looking,
        // then just the floor in front of you, so pouring anywhere near the ground counts
        private void WaterGround(float poured)
        {
            Transform spout = _stream.transform;
            if (Hit(spout.position, spout.forward, 4f, out Vector3 point) && MossGarden.Current.Water(point, poured)) return;
            if (Hit(transform.position, transform.forward, 5f, out point) && MossGarden.Current.Water(point, poured)) return;
            Vector3 ahead = transform.forward;
            ahead.y = 0;
            ahead = ahead.sqrMagnitude > 0.001f ? ahead.normalized : Vector3.forward;
            if (Hit(_player.position + ahead * 1.4f + Vector3.up * 1.5f, Vector3.down, 4f, out point)) MossGarden.Current.Water(point, poured);
        }

        private static bool Hit(Vector3 from, Vector3 direction, float reach, out Vector3 point)
        {
            bool hit = Physics.Raycast(from, direction, out RaycastHit info, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            point = info.point;
            return hit;
        }

        // the stream of water: droplets stretched into streaks by their speed, shimmering pale cyan/white,
        // wobbling a little, fading as they land and splashing into tiny sprays wherever they hit
        private void MakeStream()
        {
            var go = new GameObject("Water Stream");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0.12f, -0.12f, 0.55f);
            go.transform.localRotation = Quaternion.Euler(25f, -8f, 0);
            _stream = go.AddComponent<ParticleSystem>();
            _stream.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = _stream.main;
            main.loop = true;
            main.startLifetime = 1.4f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 3.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.03f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.5f, 0.85f, 1f, 0.8f), new Color(0.9f, 0.97f, 1f, 0.95f));
            main.gravityModifier = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 500;
            ParticleSystem.ShapeModule shape = _stream.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 5f;
            shape.radius = 0.012f;
            ParticleSystem.EmissionModule emission = _stream.emission;
            emission.rateOverTime = 0f;

            // little wobble so it's not a perfect arc
            ParticleSystem.NoiseModule wobble = _stream.noise;
            wobble.enabled = true;
            wobble.strength = 0.12f;
            wobble.frequency = 2.5f;
            wobble.scrollSpeed = 1f;

            // twinkle + fade out at the end
            ParticleSystem.ColorOverLifetimeModule fade = _stream.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.75f, 0.9f, 1f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            // bounces off whatever it hits, losing most of its life
            ParticleSystem.CollisionModule collision = _stream.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.bounce = 0.1f;
            collision.dampen = 0.7f;
            collision.lifetimeLoss = 0.7f;
            collision.quality = ParticleSystemCollisionQuality.Medium;

            // stretched into streaks along their speed
            ParticleSystemRenderer particles = _stream.GetComponent<ParticleSystemRenderer>();
            particles.renderMode = ParticleSystemRenderMode.Stretch;
            particles.velocityScale = 0.05f;
            particles.lengthScale = 1.4f;
            particles.sharedMaterial = ItemLook.Mote;

            // splash: a tiny spray every time a droplet lands
            var splashObject = new GameObject("Splash");
            splashObject.transform.SetParent(go.transform, false);
            ParticleSystem splash = splashObject.AddComponent<ParticleSystem>();
            splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule splashMain = splash.main;
            splashMain.loop = false;
            splashMain.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
            splashMain.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
            splashMain.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.016f);
            splashMain.startColor = new Color(0.8f, 0.95f, 1f, 0.85f);
            splashMain.gravityModifier = 1.2f;
            splashMain.simulationSpace = ParticleSystemSimulationSpace.World;
            splashMain.maxParticles = 400;
            ParticleSystem.EmissionModule splashEmission = splash.emission;
            splashEmission.rateOverTime = 0f;
            splashEmission.SetBursts(new[] { new ParticleSystem.Burst(0f, 3, 5) });
            ParticleSystem.ShapeModule splashShape = splash.shape;
            splashShape.shapeType = ParticleSystemShapeType.Hemisphere;
            splashShape.radius = 0.01f;
            splashShape.rotation = new Vector3(-90f, 0, 0); // spray upward
            splashShape.alignToDirection = false;
            ParticleSystem.ColorOverLifetimeModule splashFade = splash.colorOverLifetime;
            splashFade.enabled = true;
            var splashGradient = new Gradient();
            splashGradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            splashFade.color = splashGradient;
            splash.GetComponent<ParticleSystemRenderer>().sharedMaterial = ItemLook.Mote;

            ParticleSystem.SubEmittersModule subEmitters = _stream.subEmitters;
            subEmitters.enabled = true;
            subEmitters.AddSubEmitter(splash, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing);
            _stream.Play();
        }

        private void OnGUI()
        {
            if (_litCache == null || Event.current.type != EventType.Repaint) return;
            float pixel = Screen.height * 0.62f / 128f;
            float swing = 0.55f + 0.45f * _bobAmount;
            float bobX = Mathf.Sin(_bobPhase) * 9f * pixel * swing;
            float bobY = Mathf.Abs(Mathf.Cos(_bobPhase)) * 6f * pixel * swing;
            float raise = 1f - Mathf.SmoothStep(0, 1, _raised);
            float x = Mathf.Round((Screen.width * 0.66f - CanArt.Fist.x * pixel + bobX) / pixel) * pixel;
            float y = Mathf.Round((Screen.height - Height * pixel + 3f * pixel + bobY + raise * Height * pixel) / pixel) * pixel;
            Texture2D[] frames = Inventory.LanternInLeftHand ? _litCache : _darkCache;
            GUI.DrawTexture(new Rect(x, y, Width * pixel, Height * pixel), frames[_tip > 0.5f ? 1 : 0]);
            if (_hint != null) Carry.Prompt(_hint, 0);
        }

        // green watering can hanging from the fist by its top handle, spout out to the left toward the middle of the screen
        private static class CanArt
        {
            public static readonly Vector2 Fist = new Vector2(124, 96);
            private static readonly Color Paint = new Color(0.3f, 0.48f, 0.33f);
            private static readonly Color Skin = new Color(0.78f, 0.52f, 0.34f);
            private static readonly Color Cloth = new Color(0.3f, 0.26f, 0.32f);

            public static Texture2D Draw(float tilt, bool lantern)
            {
                var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "Can Hands",
                };
                var colours = new Color[Width * Height];
                var parts = new int[Width * Height];
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    Color colour = Color.clear;
                    int part = 0;
                    Can(p, tilt, lantern, ref colour, ref part);
                    Arm(p, lantern, ref colour, ref part);
                    colours[y * Width + x] = colour;
                    parts[y * Width + x] = part;
                }
                texture.SetPixels(LanternHands.HandArt.Ink(colours, parts, Width, Height, (int)PickaxeHands.PickaxeArt.Layer.Handle));
                texture.Apply();
                return texture;
            }

            // just an arm with a round knob on the end holding the handle, no fingers
            private static void Arm(Vector2 p, bool lantern, ref Color colour, ref int part)
            {
                var corner = new Vector2(250, -60);
                if (LanternHands.HandArt.Capsule(p, corner, Fist + new Vector2(6, -4), 20f, 12f, out Vector3 n, out float edge, out _))
                {
                    colour = PickaxeHands.PickaxeArt.Lit(Skin * 0.92f, n, p, n.z * 15f, edge, 0.22f, lantern);
                    part = (int)PickaxeHands.PickaxeArt.Layer.Arm;
                }
                if (LanternHands.HandArt.Capsule(p, corner + new Vector2(14, -18), Vector2.Lerp(corner, Fist, 0.45f), 24f, 21f, out n, out edge,
                        out float t))
                {
                    float folds = 0.82f + 0.18f * Mathf.Sin(t * 34f + n.x * 2f);
                    colour = PickaxeHands.PickaxeArt.Lit(Cloth * folds, n, p, n.z * 20f, edge, 0.05f, lantern);
                    part = (int)PickaxeHands.PickaxeArt.Layer.Sleeve;
                }
                // the knob
                if (LanternHands.HandArt.Capsule(p, Fist, Fist + new Vector2(2, 1), 13f, 13f, out n, out edge, out _))
                {
                    colour = PickaxeHands.PickaxeArt.Lit(Skin, n, p, n.z * 13f, edge, 0.25f, lantern);
                    part = (int)PickaxeHands.PickaxeArt.Layer.Fist;
                }
            }

            // everything in the can's own tilted space: x along the can, y up through it, origin at the fist
            private static void Can(Vector2 p, float tilt, bool lantern, ref Color colour, ref int part)
            {
                Quaternion undo = Quaternion.Euler(0, 0, -tilt);
                Vector2 local = undo * (Vector3)(p - Fist);

                // body: rounded box hanging under the handle
                var bodyCentre = new Vector2(2, -38);
                Vector2 b = local - bodyCentre;
                float rx = b.x / 30f, ry = b.y / 24f;
                float round = Mathf.Pow(Mathf.Pow(Mathf.Abs(rx), 4f) + Mathf.Pow(Mathf.Abs(ry), 4f), 0.25f);
                if (round <= 1f)
                {
                    Vector3 n = new Vector3(rx * 0.9f, ry * 0.5f, Mathf.Sqrt(Mathf.Max(1f - rx * rx, 0.05f)));
                    n = Quaternion.Euler(0, 0, tilt) * n.normalized;
                    Color c = PickaxeHands.PickaxeArt.Lit(Paint, n, p, n.z * 16f, Mathf.Clamp01((1f - round) * 8f), 0.35f, lantern);
                    // painted rim bands top + bottom
                    if (Mathf.Abs(b.y - 18f) < 2f || Mathf.Abs(b.y + 19f) < 2f) c *= 0.75f;
                    colour = c;
                    part = (int)PickaxeHands.PickaxeArt.Layer.Handle;
                }

                // spout from the top-left of the body out + up to the left, rose (sprinkler head) on the end
                var spoutStart = new Vector2(-24, -32);
                var spoutEnd = new Vector2(-66, -4);
                // rose = a cone flaring out along the end of the spout (sideways it read as a hammer)
                Vector2 spoutDir = (spoutEnd - spoutStart).normalized;
                if (Tube(local, spoutStart, spoutEnd, 4.2f, 3f, out Vector3 sn, out float se)
                    || Tube(local, spoutEnd - spoutDir * 2f, spoutEnd + spoutDir * 6f, 3.2f, 7f, out sn, out se))
                {
                    sn = Quaternion.Euler(0, 0, tilt) * sn;
                    colour = PickaxeHands.PickaxeArt.Lit(Paint * 1.05f, sn, p, sn.z * 5f, se, 0.35f, lantern);
                    part = (int)PickaxeHands.PickaxeArt.Layer.Handle;
                }

                // handle arch over the top that the fist holds, behind the hand
                if (Tube(local, new Vector2(-20, -16), new Vector2(-14, 2), 3f, 3f, out Vector3 hn, out float he)
                    || Tube(local, new Vector2(-14, 2), new Vector2(18, 2), 3f, 3f, out hn, out he)
                    || Tube(local, new Vector2(18, 2), new Vector2(24, -16), 3f, 3f, out hn, out he))
                {
                    hn = Quaternion.Euler(0, 0, tilt) * hn;
                    colour = PickaxeHands.PickaxeArt.Lit(Paint * 0.85f, hn, p, hn.z * 3f, he, 0.3f, lantern);
                    part = (int)PickaxeHands.PickaxeArt.Layer.Head;
                }
            }

            private static bool Tube(Vector2 p, Vector2 a, Vector2 b, float ra, float rb, out Vector3 normal, out float edge) =>
                LanternHands.HandArt.Capsule(p, a, b, ra, rb, out normal, out edge, out _);
        }
    }
}
