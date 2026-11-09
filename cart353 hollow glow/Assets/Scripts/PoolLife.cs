using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // Keeps a room's pools from looking painted on. Two layers of ripples slide across each other so
    // the glints never sit still. Under a roof, water gathers on the rock above each pool, swells into a
    // droplet, lets go and falls, and a ring spreads out across the water from where it lands.
    public class PoolLife : MonoBehaviour
    {
        public struct Surface
        {
            public Vector3 Centre; // at water level
            public float Radius;
        }

        // A point on the water with rock straight above it for a droplet to fall from.
        private struct DripSpot
        {
            public Vector3 Water;
            public Vector3 Ceiling;
        }

        private class Ring
        {
            public GameObject Object;
            public MeshRenderer Renderer;
            public float Age = float.MaxValue;
            public float Size;
        }

        private class Droplet
        {
            public GameObject Object;
            public DripSpot Spot;
            public bool Busy;
            public float Swell; // 0 to 1 while it forms on the rock
            public float Speed; // downward, once it lets go
        }

        private const int RingCount = 6;
        private const int DropletCount = 4;
        private const float RingLife = 1.8f;
        private const float SwellTime = 0.7f;
        private static readonly Vector3 DropletSize = new Vector3(0.035f, 0.06f, 0.035f);
        private static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int DetailMapSt = Shader.PropertyToID("_DetailAlbedoMap_ST");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static Mesh _ringMesh;
        private static Mesh _dropletMesh;

        private readonly List<DripSpot> _spots = new List<DripSpot>();
        private readonly List<Ring> _rings = new List<Ring>();
        private readonly List<Droplet> _droplets = new List<Droplet>();
        private Color _ringColor;
        private MeshRenderer _water;
        private MaterialPropertyBlock _block;
        private System.Random _rng;
        private float _nextDrip;

        // With drips off (open sky), the pools only get the drifting ripples.
        public void Setup(List<Surface> surfaces, Material ringMaterial, int seed, bool drips)
        {
            _rng = new System.Random(seed);
            _water = GetComponent<MeshRenderer>();
            _block = new MaterialPropertyBlock();
            _ringColor = ringMaterial.GetColor(BaseColor);
            _nextDrip = Lerp(0.5f, 2f);
            if (drips) FindDripSpots(surfaces);
            if (_spots.Count == 0) return;

            for (int i = 0; i < RingCount; i++)
            {
                GameObject ring = MakePiece("Drip Ring", RingMesh(), ringMaterial);
                _rings.Add(new Ring { Object = ring, Renderer = ring.GetComponent<MeshRenderer>() });
            }
            // Droplets are brighter than white, so they catch a little bloom as they fall.
            var dropletColor = new MaterialPropertyBlock();
            dropletColor.SetColor(BaseColor, new Color(1.1f, 1.35f, 1.45f, 0.9f));
            for (int i = 0; i < DropletCount; i++)
            {
                GameObject droplet = MakePiece("Droplet", DropletMesh(), ringMaterial);
                droplet.GetComponent<MeshRenderer>().SetPropertyBlock(dropletColor);
                _droplets.Add(new Droplet { Object = droplet });
            }
        }

        private void Update()
        {
            // The two ripple layers drift in different directions at different speeds.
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
            foreach (Ring ring in _rings) UpdateRing(ring);
        }

        // A few points on each pool with rock overhead. Rays that escape to open sky find nothing,
        // and a spot under a stalactite drips from its tip.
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

        // Swells on the rock, then falls under gravity until it meets the water.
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
                Splash(droplet.Spot.Water);
                return;
            }
            body.position = position;
            // Stretches out a little as it speeds up.
            body.localScale = new Vector3(DropletSize.x, DropletSize.y * (1f + droplet.Speed * 0.08f), DropletSize.z);
        }

        // Starts a ring where a droplet landed, using whichever ring has been quiet longest.
        private void Splash(Vector3 point)
        {
            Ring ring = _rings[0];
            foreach (Ring candidate in _rings)
                if (candidate.Age > ring.Age) ring = candidate;
            ring.Object.transform.position = point + Vector3.up * 0.01f;
            ring.Size = Lerp(0.4f, 0.9f);
            ring.Age = 0;
            ring.Object.SetActive(true);
        }

        private void UpdateRing(Ring ring)
        {
            if (ring.Age > RingLife) return;
            ring.Age += Time.deltaTime;
            float life = Mathf.Clamp01(ring.Age / RingLife);
            if (life >= 1f)
            {
                ring.Object.SetActive(false);
                return;
            }
            // Spreads fast then slows, and fades as it goes.
            float spread = 1f - (1f - life) * (1f - life);
            ring.Object.transform.localScale = Vector3.one * Mathf.Lerp(0.05f, ring.Size, spread);
            Color color = _ringColor;
            color.a *= Mathf.Pow(1f - life, 1.5f);
            ring.Renderer.GetPropertyBlock(_block);
            _block.SetColor(BaseColor, color);
            ring.Renderer.SetPropertyBlock(_block);
        }

        private GameObject MakePiece(string name, Mesh mesh, Material material)
        {
            var piece = new GameObject(name);
            piece.transform.SetParent(transform, false);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            var pieceRenderer = piece.AddComponent<MeshRenderer>();
            pieceRenderer.sharedMaterial = material;
            pieceRenderer.shadowCastingMode = ShadowCastingMode.Off;
            piece.SetActive(false);
            return piece;
        }

        // A thin flat band around a circle of radius 1, facing up.
        private static Mesh RingMesh()
        {
            if (_ringMesh != null) return _ringMesh;
            const int segments = 48;
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float angle = (float)i / segments * Mathf.PI * 2f;
                var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                vertices[i * 2] = direction * 0.88f;
                vertices[i * 2 + 1] = direction;
                int inner = i * 2, outer = i * 2 + 1;
                int nextInner = (i + 1) % segments * 2, nextOuter = nextInner + 1;
                int t = i * 6;
                triangles[t] = inner; triangles[t + 1] = nextInner; triangles[t + 2] = outer;
                triangles[t + 3] = outer; triangles[t + 4] = nextInner; triangles[t + 5] = nextOuter;
            }
            _ringMesh = new Mesh { name = "Drip Ring", vertices = vertices, triangles = triangles };
            _ringMesh.RecalculateNormals();
            _ringMesh.RecalculateBounds();
            return _ringMesh;
        }

        // Unity's built-in sphere, scaled down to a droplet.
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
