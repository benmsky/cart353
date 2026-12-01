using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // pickaxe lying next to the lantern, E to pick up, Q to drop
    // held in the right hand as a sprite, click to swing (PickaxeHands does that part)
    public class Pickaxe : MonoBehaviour
    {
        private PlayerController _player;
        private Transform _home;
        private PickaxeHands _hands;
        private bool _held;
        private bool _inReach;

        // so a regenerated cave doesn't spawn a second one
        public static bool Carried { get; private set; }
        // frame it got dropped, so the same Q press doesn't drop the lantern too
        public static int DroppedFrame { get; private set; } = -1;

        public static Pickaxe Create(Transform parent, Vector3 position, Quaternion rotation, Material metal, Material wood, PlayerController player)
        {
            var pickaxe = new GameObject("Pickaxe").AddComponent<Pickaxe>();
            pickaxe.transform.SetParent(parent, false);
            pickaxe.transform.SetPositionAndRotation(position, rotation);
            pickaxe._player = player;
            pickaxe._home = parent;
            pickaxe.BuildBody(metal, wood);
            return pickaxe;
        }

        private void Update()
        {
            if (_player == null || Keyboard.current == null) return;
            if (_held)
            {
                if (Keyboard.current.qKey.wasPressedThisFrame) Drop();
                return;
            }
            _inReach = Vector3.Distance(_player.transform.position, transform.position) < Carry.PickupDistance;
            if (_inReach && Keyboard.current.eKey.wasPressedThisFrame) PickUp();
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
            // hide the 3d one and tuck it onto the camera so regenerating the cave doesn't delete it
            Show(false);
            transform.SetParent(view.transform, false);
            transform.localPosition = Vector3.zero;
            _hands = view.gameObject.AddComponent<PickaxeHands>();
            _hands.Setup(_player.transform);
        }

        private void Drop()
        {
            _held = false;
            Carried = false;
            DroppedFrame = Time.frameCount;
            if (_hands != null) Destroy(_hands);
            transform.SetParent(_home, true);
            transform.SetPositionAndRotation(Carry.DropSpot(_player.transform), Carry.DropTurn(_player.transform));
            Show(true);
        }

        private void Show(bool visible)
        {
            foreach (MeshRenderer part in GetComponentsInChildren<MeshRenderer>()) part.enabled = visible;
        }

        private void OnGUI()
        {
            if (_inReach) Carry.Prompt("Press E to pick up the pickaxe", 1);
        }

        // lying flat: wooden handle along x, curved double pointed head across the end
        private void BuildBody(Material metal, Material wood)
        {
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.04f, 0), Quaternion.Euler(0, 0, 90), new Vector3(0.045f, 0.38f, 0.045f), wood);
            // eye block where the handle goes through
            Part(PrimitiveType.Cube, new Vector3(0.34f, 0.045f, 0), Quaternion.identity, new Vector3(0.08f, 0.07f, 0.08f), metal);
            // head as a curved chain of tapering blocks, both ends pointed and bent back toward the handle
            const int segments = 10;
            const float reach = 0.26f, bend = 0.08f;
            for (int s = 0; s < segments; s++)
            {
                float u0 = -1f + 2f * s / segments, u1 = -1f + 2f * (s + 1) / segments;
                var a = new Vector3(0.34f - u0 * u0 * bend, 0.045f, u0 * reach);
                var b = new Vector3(0.34f - u1 * u1 * bend, 0.045f, u1 * reach);
                float thick = Mathf.Lerp(0.055f, 0.012f, Mathf.Pow(Mathf.Abs((u0 + u1) * 0.5f), 1.4f));
                Part(PrimitiveType.Cube, (a + b) * 0.5f, Quaternion.LookRotation(b - a), new Vector3(thick, thick, (b - a).magnitude * 1.15f), metal);
            }
        }

        private void Part(PrimitiveType shape, Vector3 position, Quaternion rotation, Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(transform, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation;
            part.transform.localScale = scale;
            var partRenderer = part.GetComponent<MeshRenderer>();
            partRenderer.sharedMaterial = material;
            partRenderer.shadowCastingMode = ShadowCastingMode.On;
        }
    }
}
