using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // makes pools alive: two drifting ripple layers + drips from the ceiling
    public class PoolLife : MonoBehaviour
    {
        public struct Surface
        {
            public Vector3 Centre; // at water level
            public float Radius;
        }

        // spot on the water with rock above it
        private struct DripSpot
        {
            public Vector3 Water;
            public Vector3 Ceiling;
        }

        private class Droplet
        {
            public GameObject Object;
            public DripSpot Spot;
            public bool Busy;
            public float Swell; // 0-1 while forming
            public float Speed; // falling speed
        }

        private const int DropletCount = 4;
        private const float SwellTime = 0.7f;
        private static readonly Vector3 DropletSize = new Vector3(0.035f, 0.06f, 0.035f);
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int DetailMapSt = Shader.PropertyToID("_DetailAlbedoMap_ST");
        private static Mesh _dropletMesh;

        private readonly List<DripSpot> _spots = new List<DripSpot>();
        private readonly List<Droplet> _droplets = new List<Droplet>();
        private MeshRenderer _water;
        private List<Surface> _surfaces;

        // every pool that exists, so the watering can can tell when you're at one
        public static readonly List<PoolLife> All = new List<PoolLife>();

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        // feet in a pool? (inside its edge, below the water line + a bit)
        public static bool InWater(Vector3 feet)
        {
            foreach (PoolLife life in All)
            {
                if (life._surfaces == null) continue;
                foreach (Surface pool in life._surfaces)
                    if (new Vector2(feet.x - pool.Centre.x, feet.z - pool.Centre.z).magnitude < pool.Radius * 0.95f
                        && feet.y < pool.Centre.y + 0.3f)
                        return true;
            }
            return false;
        }

        // looking down at a pool's surface within reach? (where the view hits the water's level, inside the pool)
        public static bool LookingAtWater(Vector3 eye, Vector3 aim, float reach)
        {
            if (aim.y > -0.05f) return false;
            foreach (PoolLife life in All)
            {
                if (life._surfaces == null) continue;
                foreach (Surface pool in life._surfaces)
                {
                    float distance = (pool.Centre.y - eye.y) / aim.y;
                    if (distance <= 0 || distance > reach) continue;
                    Vector3 hit = eye + aim * distance;
                    if (new Vector2(hit.x - pool.Centre.x, hit.z - pool.Centre.z).magnitude < pool.Radius * 0.95f) return true;
                }
            }
            return false;
        }
        private MaterialPropertyBlock _block;
        private System.Random _rng;
        private float _nextDrip;

        // no drips under open sky
        public void Setup(List<Surface> surfaces, Material dropletMaterial, int seed, bool drips)
        {
            _rng = new System.Random(seed);
            _surfaces = surfaces;
            _water = GetComponent<MeshRenderer>();
            _block = new MaterialPropertyBlock();
            _nextDrip = Lerp(0.5f, 2f);
            if (drips) FindDripSpots(surfaces);
            if (_spots.Count == 0) return;

            // drops brighter than white so they bloom a bit
            var dropletColor = new MaterialPropertyBlock();
            dropletColor.SetColor(BaseColor, new Color(1.1f, 1.35f, 1.45f, 0.9f));
            for (int i = 0; i < DropletCount; i++)
            {
                var droplet = new GameObject("Droplet");
                droplet.transform.SetParent(transform, false);
                droplet.AddComponent<MeshFilter>().sharedMesh = DropletMesh();
                var dropletRenderer = droplet.AddComponent<MeshRenderer>();
                dropletRenderer.sharedMaterial = dropletMaterial;
                dropletRenderer.shadowCastingMode = ShadowCastingMode.Off;
                dropletRenderer.SetPropertyBlock(dropletColor);
                droplet.SetActive(false);
                _droplets.Add(new Droplet { Object = droplet });
            }
        }

        private void Update()
        {
            // recompile mid play wipes fields, grab the water again
            if (_water == null) _water = GetComponent<MeshRenderer>();
            if (_block == null) _block = new MaterialPropertyBlock();

            // ripple layers drift different ways and speeds
            float t = Time.time;
            _water.GetPropertyBlock(_block);
            _block.SetVector(BaseMapSt, new Vector4(1f, 1f, t * 0.021f, t * 0.013f));
            _block.SetVector(DetailMapSt, new Vector4(1.7f, 1.7f, -t * 0.016f, t * 0.027f));
            _water.SetPropertyBlock(_block);
            if (_spots.Count == 0) return;

            _nextDrip -= Time.deltaTime;
            if (_nextDrip <= 0)
            {
                StartDroplet();
                _nextDrip = Lerp(1.2f, 3.5f) * 3f / _spots.Count;
            }
            foreach (Droplet droplet in _droplets) UpdateDroplet(droplet);
        }

        // drip spots: rays up from the pool, open sky = nothing
        private void FindDripSpots(List<Surface> surfaces)
        {
            foreach (Surface pool in surfaces)
            {
                for (int i = 0; i < 4; i++)
                {
                    float angle = Lerp(0f, Mathf.PI * 2f);
                    float distance = Mathf.Sqrt(Lerp(0f, 1f)) * pool.Radius * 0.5f;
                    Vector3 water = pool.Centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance;
                    if (!Physics.Raycast(water + Vector3.up * 0.2f, Vector3.up, out RaycastHit rock, 40f)) continue;
                    _spots.Add(new DripSpot { Water = water, Ceiling = rock.point + Vector3.down * DropletSize.y });
                }
            }
        }

        private void StartDroplet()
        {
            foreach (Droplet droplet in _droplets)
            {
                if (droplet.Busy) continue;
                droplet.Spot = _spots[_rng.Next(_spots.Count)];
                droplet.Busy = true;
                droplet.Swell = 0;
                droplet.Speed = 0;
                droplet.Object.transform.position = droplet.Spot.Ceiling;
                droplet.Object.transform.localScale = Vector3.zero;
                droplet.Object.SetActive(true);
                return;
            }
        }

        // swell, then fall till it hits water
        private void UpdateDroplet(Droplet droplet)
        {
            if (!droplet.Busy) return;
            Transform body = droplet.Object.transform;
            if (droplet.Swell < 1f)
            {
                droplet.Swell = Mathf.Min(droplet.Swell + Time.deltaTime / SwellTime, 1f);
                body.localScale = DropletSize * droplet.Swell;
                return;
            }

            droplet.Speed += Physics.gravity.magnitude * Time.deltaTime;
            Vector3 position = body.position + Vector3.down * droplet.Speed * Time.deltaTime;
            if (position.y <= droplet.Spot.Water.y)
            {
                droplet.Busy = false;
                droplet.Object.SetActive(false);
                // plip, right as it touches the water
                Sfx.Drip(droplet.Spot.Water);
                return;
            }
            body.position = position;
            // stretch as it speeds up
            body.localScale = new Vector3(DropletSize.x, DropletSize.y * (1f + droplet.Speed * 0.08f), DropletSize.z);
        }

        // unity sphere scaled down
        private static Mesh DropletMesh()
        {
            if (_dropletMesh != null) return _dropletMesh;
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _dropletMesh = sphere.GetComponent<MeshFilter>().sharedMesh;
            DestroyImmediate(sphere);
            return _dropletMesh;
        }

        private float Lerp(float a, float b) => Mathf.Lerp(a, b, (float)_rng.NextDouble());
    }
}
