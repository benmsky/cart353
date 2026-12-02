using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // anything a thrown shard can do something to when it pierces it (targets later)
    public interface IShardTarget
    {
        void Pierced(ThrownShard shard, Vector3 point);
    }

    // a thrown crystal shard. flies nose first spinning like a football spiral, sticks into whatever it hits
    // glows like a glowstick the whole time, lights up the rock around it
    public class ThrownShard : MonoBehaviour
    {
        private const float Length = 0.24f;
        private const float SpinSpeed = 1500f; // degrees per second around its own length
        private const float StuckLife = 30f;
        private const float FlyingLife = 10f;

        private Rigidbody _body;
        private Vector3 _lastVelocity;
        private float _spin;
        private bool _stuck;
        private float _age;
        private Vector3 _size;
        private Light _glow;
        private float _glowIntensity;

        public static Collider Launch(Vector3 position, Vector3 velocity, Collider thrower)
        {
            var go = new GameObject("Thrown Shard") { layer = 2 }; // ignore raycast, pickaxe swings go through it
            go.transform.SetPositionAndRotation(position, Facing(velocity, 0));
            Mesh mesh = Crystals.ShardMesh(Length, 0.04f, new System.Random());
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = go.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = ItemLook.Crystal;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;
            if (thrower != null) Physics.IgnoreCollision(collider, thrower);

            var shard = go.AddComponent<ThrownShard>();
            shard._body = go.AddComponent<Rigidbody>();
            shard._body.mass = 0.3f;
            shard._body.linearVelocity = velocity;
            shard._body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // fast + small
            shard._body.interpolation = RigidbodyInterpolation.Interpolate;
            shard._body.freezeRotation = true; // we steer the rotation ourselves
            shard._lastVelocity = velocity;
            shard._size = go.transform.localScale;

            // glowstick light, violet like the crystals
            shard._glow = new GameObject("Shard Glow").AddComponent<Light>();
            shard._glow.transform.SetParent(go.transform, false);
            shard._glow.type = LightType.Point;
            shard._glow.color = new Color(0.72f, 0.45f, 1f);
            shard._glowIntensity = 2.5f;
            shard._glow.intensity = shard._glowIntensity;
            shard._glow.range = 3.5f;
            shard._glow.shadows = LightShadows.None;
            return collider;
        }

        // long axis (mesh up) along the flight path, rolled by the spin
        private static Quaternion Facing(Vector3 velocity, float spin) =>
            Quaternion.LookRotation(velocity.normalized) * Quaternion.Euler(0, 0, spin) * Quaternion.Euler(90f, 0, 0);

        private void FixedUpdate()
        {
            if (_stuck || _body == null) return;
            Vector3 velocity = _body.linearVelocity;
            if (velocity.sqrMagnitude < 0.05f) return;
            _lastVelocity = velocity;
            _spin += SpinSpeed * Time.fixedDeltaTime;
            _body.MoveRotation(Facing(velocity, _spin));
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_stuck) return;
            _stuck = true;
            _age = 0;
            Vector3 direction = _lastVelocity.normalized;
            Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            // tip buried a few cm in
            Destroy(_body);
            GetComponent<Collider>().enabled = false;
            transform.SetPositionAndRotation(point - direction * (Length * 0.5f - 0.05f), Facing(direction, _spin));
            transform.SetParent(collision.transform, true);
            _size = transform.localScale; // parent might be scaled, so measure again for the shrink
            Noise.Make(point, 0.35f);
            Sfx.Tink(point);
            collision.collider.GetComponentInParent<IShardTarget>()?.Pierced(this, point);
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float left = (_stuck ? StuckLife : FlyingLife) - _age;
            // shrinks away in its last second
            if (left < 1f)
            {
                transform.localScale = _size * Mathf.Max(left, 0f);
                // glow fades out with it
                if (_glow != null) _glow.intensity = _glowIntensity * Mathf.Max(left, 0f);
            }
            if (left <= 0f) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            var filter = GetComponent<MeshFilter>();
            if (filter != null) Destroy(filter.sharedMesh);
        }
    }
}
