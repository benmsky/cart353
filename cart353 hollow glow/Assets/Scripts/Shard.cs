using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // a broken off bit of crystal: real physics, bounces around, glows, then shrinks away after a while
    public class Shard : MonoBehaviour
    {
        private const int IgnoreRaycastLayer = 2; // so the pickaxe and drop rays don't hit shards
        private float _life;
        private float _age;
        private Vector3 _size;

        public static void Spawn(Vector3 position, Quaternion rotation, Mesh mesh, Material material, Vector3 velocity, Vector3 spin)
        {
            var shard = new GameObject("Crystal Shard") { layer = IgnoreRaycastLayer };
            shard.transform.SetPositionAndRotation(position, rotation);
            shard.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = shard.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            var collider = shard.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;
            var body = shard.AddComponent<Rigidbody>();
            body.mass = 0.2f;
            body.linearVelocity = velocity;
            body.angularVelocity = spin;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // small + fast, don't fall through the floor
            var component = shard.AddComponent<Shard>();
            component._life = Random.Range(7f, 11f);
            component._size = shard.transform.localScale;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            // last second it shrinks to nothing
            float left = _life - _age;
            if (left < 1f) transform.localScale = _size * Mathf.Max(left, 0f);
            if (left <= 0f) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            // each shard has its own mesh
            var filter = GetComponent<MeshFilter>();
            if (filter != null) Destroy(filter.sharedMesh);
        }
    }
}
