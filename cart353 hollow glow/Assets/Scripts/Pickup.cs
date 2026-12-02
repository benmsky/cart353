using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace HollowGlow
{
    public enum Item { None, Lantern, Pickaxe, Shard, Can }

    // materials for building item models, the cave generator fills these in
    public static class ItemLook
    {
        public static Material Metal, Flame, Wood, Crystal, Stem, Mote;
    }

    // an item lying in the world. E to put it in your inventory
    public class Pickup : MonoBehaviour
    {
        public Item Item;
        public int Count = 1;
        private bool _inReach;

        public static Pickup Spawn(Item item, int count, Vector3 position, Quaternion rotation, Transform parent)
        {
            var pickup = new GameObject(item.ToString()).AddComponent<Pickup>();
            pickup.transform.SetParent(parent, false);
            pickup.transform.SetPositionAndRotation(position, rotation);
            pickup.Item = item;
            pickup.Count = count;
            switch (item)
            {
                case Item.Lantern: pickup.BuildLantern(); break;
                case Item.Pickaxe: pickup.BuildPickaxe(); break;
                case Item.Shard: pickup.BuildShard(); break;
                case Item.Can: pickup.BuildCan(); break;
            }
            return pickup;
        }

        private void Update()
        {
            Inventory inventory = Inventory.Instance;
            if (inventory == null) return;
            _inReach = Vector3.Distance(inventory.transform.position, transform.position) < Carry.PickupDistance;
            if (_inReach && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && inventory.Add(Item, Count))
                Destroy(gameObject);
        }

        private void OnGUI()
        {
            if (!_inReach) return;
            string label = Item == Item.Shard ? (Count > 1 ? $"{Count} crystal shards" : "the crystal shard")
                : Item == Item.Can ? "the watering can" : "the " + Item.ToString().ToLower();
            Carry.Prompt("Press E to pick up " + label, (int)Item - 1);
        }

        // little iron lantern: base, cap, posts, glass, handle + a soft glow
        private void BuildLantern()
        {
            Material metal = ItemLook.Metal, flame = ItemLook.Flame;
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.02f, 0), Quaternion.identity, new Vector3(0.16f, 0.02f, 0.16f), metal);
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.25f, 0), Quaternion.identity, new Vector3(0.14f, 0.015f, 0.14f), metal);
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.29f, 0), Quaternion.identity, new Vector3(0.07f, 0.03f, 0.07f), metal);
            Part(PrimitiveType.Capsule, new Vector3(0, 0.135f, 0), Quaternion.identity, new Vector3(0.1f, 0.1f, 0.1f), flame);
            for (int i = 0; i < 4; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 0.5f;
                Part(PrimitiveType.Cube, new Vector3(Mathf.Cos(angle) * 0.065f, 0.135f, Mathf.Sin(angle) * 0.065f), Quaternion.identity,
                    new Vector3(0.01f, 0.23f, 0.01f), metal);
            }
            Part(PrimitiveType.Cube, new Vector3(-0.045f, 0.34f, 0), Quaternion.identity, new Vector3(0.008f, 0.08f, 0.008f), metal);
            Part(PrimitiveType.Cube, new Vector3(0.045f, 0.34f, 0), Quaternion.identity, new Vector3(0.008f, 0.08f, 0.008f), metal);
            Part(PrimitiveType.Cube, new Vector3(0, 0.38f, 0), Quaternion.identity, new Vector3(0.098f, 0.008f, 0.008f), metal);

            var light = new GameObject("Lantern Light").AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.transform.localPosition = new Vector3(0, 0.14f, 0);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.78f, 0.5f);
            light.intensity = 1.2f;
            light.range = 4f;
            light.shadows = LightShadows.None;

            var box = gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0, 0.2f, 0);
            box.size = new Vector3(0.18f, 0.4f, 0.18f);
        }

        // lying flat: wooden handle along x, curved double pointed head across the end
        private void BuildPickaxe()
        {
            Material metal = ItemLook.Metal;
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.04f, 0), Quaternion.Euler(0, 0, 90), new Vector3(0.045f, 0.38f, 0.045f), ItemLook.Wood);
            Part(PrimitiveType.Cube, new Vector3(0.34f, 0.045f, 0), Quaternion.identity, new Vector3(0.08f, 0.07f, 0.08f), metal);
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

        // watering can: round body, long spout angled up, arched handle on top
        private void BuildCan()
        {
            Material metal = ItemLook.Metal;
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.09f, 0), Quaternion.identity, new Vector3(0.16f, 0.09f, 0.16f), metal);
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.18f, 0), Quaternion.identity, new Vector3(0.168f, 0.006f, 0.168f), metal);
            Part(PrimitiveType.Cylinder, new Vector3(0.14f, 0.14f, 0), Quaternion.Euler(0, 0, -55f), new Vector3(0.022f, 0.1f, 0.022f), metal);
            Part(PrimitiveType.Cylinder, new Vector3(0.22f, 0.2f, 0), Quaternion.Euler(0, 0, -55f), new Vector3(0.05f, 0.012f, 0.05f), metal);
            Part(PrimitiveType.Cube, new Vector3(-0.05f, 0.21f, 0), Quaternion.identity, new Vector3(0.012f, 0.06f, 0.012f), metal);
            Part(PrimitiveType.Cube, new Vector3(0.05f, 0.21f, 0), Quaternion.identity, new Vector3(0.012f, 0.06f, 0.012f), metal);
            Part(PrimitiveType.Cube, new Vector3(0, 0.24f, 0), Quaternion.identity, new Vector3(0.112f, 0.012f, 0.012f), metal);
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0.05f, 0.12f, 0);
            box.size = new Vector3(0.3f, 0.25f, 0.18f);
        }

        // one glowing shard lying on its side
        private void BuildShard()
        {
            var shard = new GameObject("Shard Model");
            shard.transform.SetParent(transform, false);
            shard.transform.localPosition = new Vector3(0, 0.04f, 0);
            shard.transform.localRotation = Quaternion.Euler(0, 0, 80);
            shard.AddComponent<MeshFilter>().sharedMesh = Crystals.ShardMesh(0.2f, 0.035f, new System.Random(GetInstanceID()));
            shard.AddComponent<MeshRenderer>().sharedMaterial = ItemLook.Crystal;
        }

        private void OnDestroy()
        {
            // shard models have their own mesh
            if (Item != Item.Shard) return;
            var filter = GetComponentInChildren<MeshFilter>();
            if (filter != null) Destroy(filter.sharedMesh);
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
            partRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
