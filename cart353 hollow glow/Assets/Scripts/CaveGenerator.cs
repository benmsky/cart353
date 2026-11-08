using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // Builds the cave in code, following the pitch:
    // 1. random points for each chamber, joined into one smooth curve
    // 2. a tube wrapped around the curve, roughed up with noise into rock
    // 3. the tube swells where chambers go, and pinches shut at both ends
    // A new seed every play means a new layout. Press R in play mode to regenerate.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
    public class CaveGenerator : MonoBehaviour
    {
        [Header("Layout")]
        [SerializeField] private bool _randomSeed = true;
        [SerializeField] private int _seed = 353;
        [SerializeField, Range(2, 10)] private int _chamberCount = 5;
        [SerializeField] private float _chamberSpacing = 20f;
        [SerializeField, Range(0, 80)] private float _maxTurnAngle = 55f;
        [SerializeField] private float _maxRise = 2f;

        [Header("Shape")]
        [SerializeField] private float _tunnelRadius = 2.4f;
        [SerializeField] private float _chamberRadius = 6.5f;
        [SerializeField, Range(0.05f, 0.5f)] private float _chamberLength = 0.22f;
        [SerializeField, Range(0, 0.9f)] private float _floorLevel = 0.55f;

        [Header("Rock noise")]
        [SerializeField] private float _noiseScale = 0.35f;
        [SerializeField, Range(0, 0.6f)] private float _wallRoughness = 0.3f;
        [SerializeField, Range(0, 0.2f)] private float _floorRoughness = 0.04f;

        [Header("Resolution")]
        [SerializeField] private int _ringsPerSegment = 40;
        [SerializeField] private int _vertsPerRing = 40;

        [Header("Player")]
        [SerializeField] private PlayerController _player;

        private readonly List<Vector3> _points = new List<Vector3>();
        private Vector3 _noiseOffset;

        // World positions of each chamber's centre, for placing cave templates later.
        public IReadOnlyList<Vector3> ChamberCentres { get; private set; } = new List<Vector3>();

        private void Start()
        {
            Generate();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) Generate();
        }

        [ContextMenu("Generate")]
        public void Generate()
        {
            int seed = _randomSeed ? Random.Range(int.MinValue, int.MaxValue) : _seed;
            var rng = new System.Random(seed);
            _noiseOffset = new Vector3((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble()) * 1000f;

            BuildPath(rng);
            Mesh mesh = BuildMesh();
            var filter = GetComponent<MeshFilter>();
            if (filter.sharedMesh != null)
            {
                if (Application.isPlaying) Destroy(filter.sharedMesh);
                else DestroyImmediate(filter.sharedMesh);
            }
            filter.sharedMesh = mesh;
            GetComponent<MeshCollider>().sharedMesh = mesh;

            if (_player != null && Application.isPlaying) SpawnPlayer();
            Debug.Log($"Hollow Glow cave generated with seed {seed}");
        }

        // Control points: a dead end, the chambers, another dead end.
        private void BuildPath(System.Random rng)
        {
            _points.Clear();
            var chambers = new List<Vector3>();
            Vector3 position = transform.position;
            float heading = 0;

            _points.Add(position);
            for (int i = 0; i <= _chamberCount; i++)
            {
                heading += Lerp(-_maxTurnAngle, _maxTurnAngle, rng.NextDouble());
                Vector3 direction = Quaternion.Euler(0, heading, 0) * Vector3.forward;
                float spacing = _chamberSpacing * Lerp(0.8f, 1.2f, rng.NextDouble());
                position += direction * spacing + Vector3.up * Lerp(-_maxRise, _maxRise, rng.NextDouble());
                _points.Add(position);
                if (i < _chamberCount) chambers.Add(position);
            }
            ChamberCentres = chambers;
        }

        private Mesh BuildMesh()
        {
            int segments = _points.Count - 1;
            int rings = segments * _ringsPerSegment + 1;
            var vertices = new Vector3[rings * _vertsPerRing];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[(rings - 1) * _vertsPerRing * 6];

            float distance = 0;
            Vector3 previousCentre = SamplePath(0);
            for (int r = 0; r < rings; r++)
            {
                float u = (float)r / _ringsPerSegment; // 0 .. segments, whole numbers land on control points
                Vector3 centre = SamplePath(u);
                distance += Vector3.Distance(previousCentre, centre);
                previousCentre = centre;

                Vector3 tangent = (SamplePath(Mathf.Min(u + 0.01f, segments)) - SamplePath(Mathf.Max(u - 0.01f, 0))).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;
                Vector3 up = Vector3.Cross(tangent, right);
                float radius = RadiusAt(u, segments);

                for (int v = 0; v < _vertsPerRing; v++)
                {
                    float angle = (float)v / _vertsPerRing * Mathf.PI * 2f;
                    Vector3 direction = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                    bool floor = Mathf.Sin(angle) < -_floorLevel;

                    Vector3 rough = centre + direction * radius;
                    float n = Noise(rough * _noiseScale) - 0.5f;
                    rough = centre + direction * radius * (1f + n * 2f * (floor ? _floorRoughness : _wallRoughness));

                    // Flatten everything below the floor line so the bottom is walkable.
                    Vector3 local = rough - centre;
                    float height = Vector3.Dot(local, up);
                    float floorHeight = -_floorLevel * radius * (1f + n * 2f * _floorRoughness);
                    if (height < floorHeight) rough += up * (floorHeight - height);

                    int index = r * _vertsPerRing + v;
                    vertices[index] = rough - transform.position;
                    uvs[index] = new Vector2((float)v / _vertsPerRing * 6f, distance / 4f);
                }
            }

            // Wound so the faces point inward, toward a player standing inside the tube.
            int t = 0;
            for (int r = 0; r < rings - 1; r++)
            {
                for (int v = 0; v < _vertsPerRing; v++)
                {
                    int a = r * _vertsPerRing + v;
                    int b = r * _vertsPerRing + (v + 1) % _vertsPerRing;
                    int c = a + _vertsPerRing;
                    int d = b + _vertsPerRing;
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            }

            var mesh = new Mesh { name = "Cave", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Tunnel radius, swelling near each chamber and pinching shut at both ends.
        private float RadiusAt(float u, int segments)
        {
            float swell = 0;
            for (int i = 1; i < segments; i++)
            {
                float offset = u - i;
                swell = Mathf.Max(swell, Mathf.Exp(-offset * offset / (2f * _chamberLength * _chamberLength)));
            }
            float radius = Mathf.Lerp(_tunnelRadius, _chamberRadius, swell);
            float ends = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(u, segments - u) / 0.5f));
            return Mathf.Max(radius * ends, 0.05f);
        }

        // Catmull-Rom curve through the control points; u runs from 0 to segment count.
        private Vector3 SamplePath(float u)
        {
            int last = _points.Count - 1;
            int i = Mathf.Clamp(Mathf.FloorToInt(u), 0, last - 1);
            float t = u - i;
            Vector3 p0 = _points[Mathf.Max(i - 1, 0)];
            Vector3 p1 = _points[i];
            Vector3 p2 = _points[i + 1];
            Vector3 p3 = _points[Mathf.Min(i + 2, last)];
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
                + (3f * p1 - p0 - 3f * p2 + p3) * t * t * t);
        }

        // Unity only has 2D Perlin noise, so average it across the three planes for a 3D version.
        private float Noise(Vector3 p)
        {
            p += _noiseOffset;
            float value = 0, amplitude = 1, total = 0;
            for (int octave = 0; octave < 3; octave++)
            {
                value += amplitude * (Mathf.PerlinNoise(p.x, p.y) + Mathf.PerlinNoise(p.y, p.z) + Mathf.PerlinNoise(p.z, p.x)) / 3f;
                total += amplitude;
                amplitude *= 0.5f;
                p *= 2.1f;
            }
            return value / total;
        }

        // Stand the player on the floor of the first chamber, facing down the cave.
        private void SpawnPlayer()
        {
            Vector3 centre = _points[1];
            Vector3 ahead = SamplePath(1.1f) - centre;
            ahead.y = 0;
            Vector3 start = centre + Vector3.up * 2f;
            if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, _chamberRadius * 2f))
                start = hit.point + Vector3.up * 0.1f;
            _player.Teleport(start, Quaternion.LookRotation(ahead.normalized, Vector3.up));
        }

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
