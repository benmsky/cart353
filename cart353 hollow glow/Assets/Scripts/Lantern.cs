using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // A lantern waiting on the floor where the daylight ends. It glows softly while it sits there; walk up
    // to it and press E to pick it up, and it's carried in your hand from then on, its warm light
    // reaching out ahead and casting shadows through the dark caves.
    public class Lantern : MonoBehaviour
    {
        private const float PickupDistance = 2.2f;
        private static readonly Vector3 HeldPosition = new Vector3(0.32f, -0.36f, 0.55f);

        // Draw the held lantern as retro sprite hands (true) or as the 3D lantern (false).
        private const bool SpriteHands = true;

        private PlayerController _player;
        private Light _light;
        private bool _held;
        private bool _inReach;

        // Whether the player is carrying a lantern, so a regenerated cave doesn't lay out a second one.
        public static bool Carried { get; private set; }

        public static Lantern Create(Transform parent, Vector3 position, Material metal, Material flame, PlayerController player)
        {
            var lantern = new GameObject("Lantern").AddComponent<Lantern>();
            lantern.transform.SetParent(parent, false);
            lantern.transform.position = position;
            lantern._player = player;
            lantern.BuildBody(metal, flame);
            return lantern;
        }

        private void Update()
        {
            if (_player == null) return;
            if (_held)
            {
                // A gentle sway, as if it swings a little on its handle.
                float time = Time.time;
                transform.localPosition = HeldPosition + new Vector3(Mathf.Sin(time * 1.3f) * 0.01f, Mathf.Sin(time * 2.1f) * 0.008f, 0);
                transform.localRotation = Quaternion.Euler(Mathf.Sin(time * 1.7f) * 2f, 0, Mathf.Sin(time * 1.3f) * 3f);
                return;
            }

            _inReach = Vector3.Distance(_player.transform.position, transform.position) < PickupDistance;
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
            // In the hand it would only bump against the player carrying it.
            Destroy(GetComponent<BoxCollider>());
            transform.SetParent(view.transform, false);
            transform.localPosition = HeldPosition;
            transform.localRotation = Quaternion.identity;
            // Brighter and further-reaching once it's lifted and the shutters are open.
            _light.intensity = 4f;
            _light.range = 20f;
            _light.shadows = LightShadows.Soft;

            if (SpriteHands)
            {
                // Retro look: hide the 3D lantern and draw flat sprite hands holding it instead. The light
                // stays where the 3D lantern would be, so the caves are lit the same way.
                foreach (MeshRenderer part in GetComponentsInChildren<MeshRenderer>()) part.enabled = false;
                view.gameObject.AddComponent<LanternHands>().Setup(_light, _player.transform);
            }
        }

        private void OnGUI()
        {
            if (!_inReach) return;
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 22 };
            style.normal.textColor = new Color(1f, 0.92f, 0.78f);
            GUI.Label(new Rect(0, Screen.height * 0.7f, Screen.width, 40), "Press E to pick up the lantern", style);
        }

        // A little iron lantern: a base and a cap, four posts holding a glowing glass chimney, and a handle.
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

            // A small, soft glow while it sits on the floor.
            _light = new GameObject("Lantern Light").AddComponent<Light>();
            _light.transform.SetParent(transform, false);
            _light.transform.localPosition = new Vector3(0, 0.14f, 0);
            _light.type = LightType.Point;
            _light.color = new Color(1f, 0.78f, 0.5f);
            _light.intensity = 1.2f;
            _light.range = 4f;
            _light.shadows = LightShadows.None;

            // One collider around the whole lantern, so it sits solidly on the floor.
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
