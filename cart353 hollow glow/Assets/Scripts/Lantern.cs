using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // lantern on the floor where the daylight ends, E to pick up, Q to drop
    // carried in the left hand, lights the caves
    public class Lantern : MonoBehaviour
    {
        // left side, where the sprite hand holds it
        private static readonly Vector3 HeldPosition = new Vector3(-0.32f, -0.36f, 0.55f);

        // true = sprite hands, false = 3d lantern
        private const bool SpriteHands = true;

        private PlayerController _player;
        private Transform _home; // the cave piece it goes back into when dropped
        private LanternHands _hands;
        private Light _light;
        private bool _held;
        private bool _inReach;

        // so a regenerated cave doesn't spawn a second one
        public static bool Carried { get; private set; }

        public static Lantern Create(Transform parent, Vector3 position, Material metal, Material flame, PlayerController player)
        {
            var lantern = new GameObject("Lantern").AddComponent<Lantern>();
            lantern.transform.SetParent(parent, false);
            lantern.transform.position = position;
            lantern._player = player;
            lantern._home = parent;
            lantern.BuildBody(metal, flame);
            return lantern;
        }

        private void Update()
        {
            if (_player == null) return;
            if (_held)
            {
                // little sway like it's swinging on the handle
                float time = Time.time;
                transform.localPosition = HeldPosition + new Vector3(Mathf.Sin(time * 1.3f) * 0.01f, Mathf.Sin(time * 2.1f) * 0.008f, 0);
                transform.localRotation = Quaternion.Euler(Mathf.Sin(time * 1.7f) * 2f, 0, Mathf.Sin(time * 1.3f) * 3f);
                // Q drops the pickaxe first, lantern only once the pickaxe is gone
                if (Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame && !Pickaxe.Carried
                    && Pickaxe.DroppedFrame != Time.frameCount)
                    Drop();
                return;
            }

            _inReach = Vector3.Distance(_player.transform.position, transform.position) < Carry.PickupDistance;
            if (_inReach && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) PickUp();
        }

        private void OnDestroy()
        {
            if (_held) Carried = false;
        }

        private void PickUp()
        {
            Camera view = _player.GetComponentInChildren<Camera>();
            if (view == null) return;
            _held = true;
            _inReach = false;
            Carried = true;
            // collider would just bump the player
            Destroy(GetComponent<BoxCollider>());
            transform.SetParent(view.transform, false);
            transform.localPosition = HeldPosition;
            transform.localRotation = Quaternion.identity;
            // brighter + further once picked up
            _light.intensity = 4f;
            _light.range = 20f;
            _light.shadows = LightShadows.Soft;

            if (SpriteHands)
            {
                // sprite hands: hide the 3d lantern, keep its light
                foreach (MeshRenderer part in GetComponentsInChildren<MeshRenderer>()) part.enabled = false;
                _hands = view.gameObject.AddComponent<LanternHands>();
                _hands.Setup(_light, _player.transform);
            }
        }

        // back on the floor in front of you, dim glow again
        private void Drop()
        {
            _held = false;
            Carried = false;
            if (_hands != null) Destroy(_hands);
            transform.SetParent(_home, true);
            transform.SetPositionAndRotation(Carry.DropSpot(_player.transform), Carry.DropTurn(_player.transform));
            foreach (MeshRenderer part in GetComponentsInChildren<MeshRenderer>()) part.enabled = true;
            AddCollider();
            _light.intensity = 1.2f;
            _light.range = 4f;
            _light.shadows = LightShadows.None;
        }

        private void OnGUI()
        {
            if (_inReach) Carry.Prompt("Press E to pick up the lantern", 0);
        }

        // little iron lantern: base, cap, posts, glass, handle
        private void BuildBody(Material metal, Material flame)
        {
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.02f, 0), new Vector3(0.16f, 0.02f, 0.16f), metal);
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.25f, 0), new Vector3(0.14f, 0.015f, 0.14f), metal);
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.29f, 0), new Vector3(0.07f, 0.03f, 0.07f), metal);
            Part(PrimitiveType.Capsule, new Vector3(0, 0.135f, 0), new Vector3(0.1f, 0.1f, 0.1f), flame);
            for (int i = 0; i < 4; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 0.5f;
                Part(PrimitiveType.Cube, new Vector3(Mathf.Cos(angle) * 0.065f, 0.135f, Mathf.Sin(angle) * 0.065f),
                    new Vector3(0.01f, 0.23f, 0.01f), metal);
            }
            Part(PrimitiveType.Cube, new Vector3(-0.045f, 0.34f, 0), new Vector3(0.008f, 0.08f, 0.008f), metal);
            Part(PrimitiveType.Cube, new Vector3(0.045f, 0.34f, 0), new Vector3(0.008f, 0.08f, 0.008f), metal);
            Part(PrimitiveType.Cube, new Vector3(0, 0.38f, 0), new Vector3(0.098f, 0.008f, 0.008f), metal);

            // soft glow while it's on the floor
            _light = new GameObject("Lantern Light").AddComponent<Light>();
            _light.transform.SetParent(transform, false);
            _light.transform.localPosition = new Vector3(0, 0.14f, 0);
            _light.type = LightType.Point;
            _light.color = new Color(1f, 0.78f, 0.5f);
            _light.intensity = 1.2f;
            _light.range = 4f;
            _light.shadows = LightShadows.None;

            AddCollider();
        }

        // one collider so it sits on the floor
        private void AddCollider()
        {
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0, 0.2f, 0);
            box.size = new Vector3(0.18f, 0.4f, 0.18f);
        }

        private void Part(PrimitiveType shape, Vector3 position, Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(transform, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var partRenderer = part.GetComponent<MeshRenderer>();
            partRenderer.sharedMaterial = material;
            partRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
