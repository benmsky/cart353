using UnityEngine;
using UnityEngine.InputSystem;

namespace HollowGlow
{
    // right hand holding a crystal shard, click to throw it
    // wind back -> release (shard flies) -> hand drops and comes back up with the next one
    public class ShardHands : MonoBehaviour
    {
        private const int Width = 200;
        private const int Height = 176;
        private const float RaiseTime = 0.3f;
        private const float ThrowSpeed = 17f;
        private const int ShotgunCount = 3;

        // (fist, which way the shard points, is the shard still in the hand)
        private static readonly (Vector2 fist, float angle, bool holding)[] Poses =
        {
            (new Vector2(122, 50), 118f, true),  // idle
            (new Vector2(150, 64), 100f, true),  // wound back by the ear
            (new Vector2(98, 94), 130f, false),  // arm out toward the middle, shard gone
        };
        private static readonly (int frame, float time)[] Throw = { (1, 0.16f), (2, 0.14f) };

        private Texture2D[] _litFrames, _darkFrames;
        // drawn once and reused, drawing them is slow
        private static Texture2D[] _litCache, _darkCache;
        private Transform _player;
        private Vector3 _lastPosition;
        private float _bobPhase, _bobAmount, _raised;
        private int _step = -1;
        private float _stepTime;

        // draws all the frames up front (called while the cave loads so picking it up doesn't freeze)
        public static void Prewarm()
        {
            if (_litCache != null && _litCache[0] != null) return;
            _litCache = new Texture2D[Poses.Length];
            _darkCache = new Texture2D[Poses.Length];
            for (int f = 0; f < Poses.Length; f++)
            {
                _litCache[f] = ShardArt.Draw(Poses[f].fist, Poses[f].angle, Poses[f].holding, true);
                _darkCache[f] = ShardArt.Draw(Poses[f].fist, Poses[f].angle, Poses[f].holding, false);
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
            // same bob as the other hands
            Vector3 moved = _player.position - _lastPosition;
            _lastPosition = _player.position;
            moved.y = 0;
            float speed = Time.deltaTime > 0 ? moved.magnitude / Time.deltaTime : 0;
            _bobPhase += Time.deltaTime * Mathf.Lerp(1.2f, 9f, Mathf.Clamp01(speed / 6f));
            _bobAmount = Mathf.Lerp(_bobAmount, Mathf.Clamp01(speed / 3.5f), 1f - Mathf.Exp(-8f * Time.deltaTime));
            _raised = Mathf.Min(_raised + Time.deltaTime / RaiseTime, 1f);

            bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked;
            if (click && _step < 0 && _raised >= 1f)
            {
                _step = 0;
                _stepTime = 0;
            }
            if (_step < 0) return;
            _stepTime += Time.deltaTime;
            if (_stepTime < Throw[_step].time) return;
            _stepTime = 0;
            _step++;
            if (_step == 1) Release();
            if (_step >= Throw.Length)
            {
                // next shard comes up from below
                _step = -1;
                _raised = 0;
            }
        }

        // shotgun: up to 3 shards leave the hand at once in a spread
        // if those were the last ones the inventory empties the slot and this hand goes away
        private void Release()
        {
            Inventory inventory = Inventory.Instance;
            if (inventory == null) return;
            int count = Mathf.Min(ShotgunCount, inventory.Shards);
            Transform view = transform;
            Collider player = _player.GetComponent<Collider>();
            var thrown = new Collider[count];
            for (int i = 0; i < count; i++)
            {
                // fanned out left to right, each a little random
                float yaw = (i - (count - 1) * 0.5f) * 5f + Random.Range(-1.5f, 1.5f);
                float pitch = Random.Range(-2f, 2f);
                Vector3 aim = Quaternion.AngleAxis(yaw, view.up) * Quaternion.AngleAxis(pitch, view.right) * view.forward;
                Vector3 start = view.position + view.forward * 0.5f + view.right * (0.2f + (i - 1) * 0.06f) - view.up * 0.12f;
                thrown[i] = ThrownShard.Launch(start, aim * ThrowSpeed * Random.Range(0.92f, 1.05f) + Vector3.up * 1.5f, player);
                // they start right next to each other, don't let them hit each other
                for (int j = 0; j < i; j++) Physics.IgnoreCollision(thrown[i], thrown[j]);
                inventory.TakeOne(Item.Shard);
            }
        }

        private int Frame() => _step < 0 ? 0 : Throw[_step].frame;

        private void OnGUI()
        {
            if (_litFrames == null || Event.current.type != EventType.Repaint) return;
            float pixel = Screen.height * 0.62f / 128f;
            float swing = 0.55f + 0.45f * _bobAmount;
            float bobX = Mathf.Sin(_bobPhase) * 9f * pixel * swing;
            float bobY = Mathf.Abs(Mathf.Cos(_bobPhase)) * 6f * pixel * swing;
            float raise = 1f - Mathf.SmoothStep(0, 1, _raised);
            float x = Mathf.Round((Screen.width * 0.66f - Poses[0].fist.x * pixel + bobX) / pixel) * pixel;
            float y = Mathf.Round((Screen.height - Height * pixel + 3f * pixel + bobY + raise * Height * pixel * 0.6f) / pixel) * pixel;
            Texture2D[] frames = Inventory.LanternInLeftHand ? _litFrames : _darkFrames;
            GUI.DrawTexture(new Rect(x, y, Width * pixel, Height * pixel), frames[Frame()]);
        }

        // same hand as the pickaxe, holding a glowing crystal instead
        private static class ShardArt
        {
            private static readonly Color Deep = new Color(0.32f, 0.14f, 0.6f);
            private static readonly Color Bright = new Color(0.9f, 0.7f, 1f);

            public static Texture2D Draw(Vector2 fist, float angle, bool holding, bool lantern)
            {
                var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "Shard Hands",
                };
                var colours = new Color[Width * Height];
                var parts = new int[Width * Height];
                float radians = angle * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                var side = new Vector2(-dir.y, dir.x);
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    Color colour = Color.clear;
                    int part = 0;
                    if (holding) Crystal(p, fist, dir, side, ref colour, ref part);
                    PickaxeHands.PickaxeArt.DrawHand(p, fist, dir, side, lantern, ref colour, ref part);
                    colours[y * Width + x] = colour;
                    parts[y * Width + x] = part;
                }
                texture.SetPixels(LanternHands.HandArt.Ink(colours, parts, Width, Height, (int)PickaxeHands.PickaxeArt.Layer.Handle));
                texture.Apply();
                return texture;
            }

            // six sided crystal sticking out of the fist: flat facets, darker at the base, glowing to the tip
            // lights itself, so it doesn't need the lantern
            private static void Crystal(Vector2 p, Vector2 fist, Vector2 dir, Vector2 side, ref Color colour, ref int part)
            {
                Vector2 root = fist - dir * 8f;
                const float length = 46f, halfWidth = 7f;
                float along = Vector2.Dot(p - root, dir) / length;
                if (along < 0 || along > 1) return;
                // straight sides, then a point over the last quarter
                float half = along < 0.72f ? halfWidth : Mathf.Lerp(halfWidth, 0.4f, (along - 0.72f) / 0.28f);
                float across = Vector2.Dot(p - root, side) / half;
                if (Mathf.Abs(across) > 1f) return;
                Color c = Color.Lerp(Deep, Bright, Mathf.Pow(along, 0.8f));
                // three visible facets: lit one, middle ridge, shadow one
                c *= across > 0.33f ? 1.2f : across < -0.33f ? 0.7f : 1f;
                if (Mathf.Abs(Mathf.Abs(across) - 0.33f) < 0.08f) c *= 1.25f; // facet edges catch light
                c.a = 1f;
                colour = c;
                part = (int)PickaxeHands.PickaxeArt.Layer.Handle;
            }
        }
    }
}
