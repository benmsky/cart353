using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // Rock that has built up around things growing out of a room's floor, walls or roof, so they look like
    // they grew out of the cave rather than being stuck onto it. A mound swells up from the surface around
    // the base, following every bump of the rock under it, its edge sunk just below the surface so there's
    // no seam; low down it keeps the floor's own colouring and toward the top it turns to bare rock. Broken
    // stones lie scattered around it, half buried. Everything is drawn in the room's rock material, which is
    // mapped in world space, so the texture runs straight from the floor up over the mound.
    public class Footings
    {
        private const int Rings = 7;
        private const int Segments = 26;

        private readonly Collider _rock;
        private readonly Color[] _rockColours;
        private readonly int[] _rockTriangles;
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Color> _colours = new List<Color>();
        private readonly List<int> _triangles = new List<int>();

        public Footings(Collider rock)
        {
            _rock = rock;
            Mesh mesh = (rock as MeshCollider)?.sharedMesh;
            if (mesh == null || !mesh.isReadable) return;
            _rockColours = mesh.colors;
            _rockTriangles = mesh.triangles;
        }

        // A lumpy mound of rock around a point on the surface, rising along `up`.
        public void Mound(Vector3 centre, Vector3 up, float radius, float height, System.Random rng)
        {
            if (_rock == null) return;
            up.Normalize();
            Vector3 side = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.forward).normalized;
            Vector3 other = Vector3.Cross(up, side);
            float seed = Lerp(0f, 100f, rng.NextDouble());
            // An irregular outline: some directions reach further out than others.
            float wobble2 = Lerp(0f, 6.3f, rng.NextDouble()), wobble3 = Lerp(0f, 6.3f, rng.NextDouble());

            int first = _vertices.Count;
            AddMoundPoint(centre, up, Vector3.zero, 0, height, seed);
            for (int ring = 1; ring <= Rings; ring++)
            {
                float r = (float)ring / Rings;
                for (int s = 0; s < Segments; s++)
                {
                    float angle = (float)s / Segments * Mathf.PI * 2f;
                    float reach = 1f + 0.2f * Mathf.Sin(angle * 2f + wobble2) + 0.12f * Mathf.Sin(angle * 3f + wobble3);
                    Vector3 offset = (Mathf.Cos(angle) * side + Mathf.Sin(angle) * other) * radius * r * reach;
                    AddMoundPoint(centre, up, offset, r, height, seed);
                }
            }

            for (int s = 0; s < Segments; s++)
            {
                int n = (s + 1) % Segments;
                Triangle(first, first + 1 + s, first + 1 + n, up);
                for (int ring = 1; ring < Rings; ring++)
                {
                    int inner = first + 1 + (ring - 1) * Segments, outer = inner + Segments;
                    Triangle(inner + s, outer + s, outer + n, up);
                    Triangle(inner + s, outer + n, inner + n, up);
                }
            }
        }

        // One point of a mound: dropped onto the rock below it, then lifted by a bell-shaped profile with
        // lumps in it. The outer edge dips just under the surface so the mound melts into it.
        private void AddMoundPoint(Vector3 centre, Vector3 up, Vector3 offset, float r, float height, float seed)
        {
            float lift = height * 2f + 1.5f;
            Vector3 ground = centre + offset;
            Color colour = new Color(1f, 0f, 0f, 1f);
            if (_rock.Raycast(new Ray(ground + up * lift, -up), out RaycastHit hit, lift * 2f + 2f))
            {
                ground = hit.point;
                colour = ColourAt(hit);
            }
            float bell = 1f - r * r;
            bell *= bell;
            float lumps = Mathf.PerlinNoise((ground.x + ground.y * 0.7f) * 1.7f + seed, (ground.z - ground.y * 0.7f) * 1.7f + seed);
            float rise = height * bell * (0.6f + 0.8f * lumps) - 0.08f * Mathf.Pow(r, 4f);
            // Floor colouring at the foot, bare rock toward the top.
            colour.g *= 1f - 0.85f * bell;
            colour.b *= 1f - 0.6f * bell;
            _vertices.Add(ground + up * rise);
            _colours.Add(colour);
        }

        // A scatter of broken stones around a point, lying on whatever surface is under each one.
        public void Rubble(Vector3 centre, Vector3 up, float spread, float size, int count, System.Random rng)
        {
            if (_rock == null) return;
            up.Normalize();
            Vector3 side = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.forward).normalized;
            Vector3 other = Vector3.Cross(up, side);
            for (int i = 0; i < count; i++)
            {
                float angle = Lerp(0f, Mathf.PI * 2f, rng.NextDouble());
                // Most lie close in, a few have rolled further away.
                float distance = spread * Mathf.Lerp(0.45f, 1.25f, Mathf.Pow((float)rng.NextDouble(), 1.5f));
                Vector3 spot = centre + (Mathf.Cos(angle) * side + Mathf.Sin(angle) * other) * distance;
                float lift = spread + 1.5f;
                if (!_rock.Raycast(new Ray(spot + up * lift, -up), out RaycastHit hit, lift * 2f + 2f)) continue;
                float stone = size * Lerp(0.35f, 1.2f, rng.NextDouble());
                Color colour = ColourAt(hit);
                colour.g *= 0.3f;
                // Sunk about a third of the way into the ground.
                AddStone(hit.point + hit.normal * stone * 0.2f, stone, colour, rng);
            }
        }

        // A chunky, irregular stone: a twelve-cornered ball with every corner pushed in or out and the whole
        // thing squashed flat-ish, every face cut flat so it reads as broken rock.
        private void AddStone(Vector3 centre, float size, Color colour, System.Random rng)
        {
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] corners =
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            };
            int[] faces =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            Quaternion turn = Quaternion.Euler(Lerp(0f, 360f, rng.NextDouble()), Lerp(0f, 360f, rng.NextDouble()), Lerp(0f, 360f, rng.NextDouble()));
            var squash = new Vector3(Lerp(0.8f, 1.2f, rng.NextDouble()), Lerp(0.5f, 0.8f, rng.NextDouble()), Lerp(0.8f, 1.2f, rng.NextDouble()));
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 corner = corners[i].normalized * Lerp(0.7f, 1.15f, rng.NextDouble());
                corners[i] = centre + turn * Vector3.Scale(corner, squash) * size * 0.5f;
            }
            for (int f = 0; f < faces.Length; f += 3)
            {
                Vector3 a = corners[faces[f]], b = corners[faces[f + 1]], c = corners[faces[f + 2]];
                int first = _vertices.Count;
                _vertices.Add(a);
                _vertices.Add(b);
                _vertices.Add(c);
                _colours.Add(colour);
                _colours.Add(colour);
                _colours.Add(colour);
                Triangle(first, first + 1, first + 2, (a + b + c) / 3f - centre);
            }
        }

        // Turns everything added so far into one solid mesh in the room's rock material.
        public GameObject Build(Transform parent, string name)
        {
            if (_vertices.Count == 0) return null;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(_vertices);
            mesh.SetColors(_colours);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var footings = new GameObject(name);
            footings.transform.SetParent(parent, false);
            footings.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            footings.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = footings.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = parent.GetComponent<MeshRenderer>()?.sharedMaterial;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            footings.AddComponent<MeshCollider>().sharedMesh = mesh;
            return footings;
        }

        // The room rock's own vertex colouring where a ray hit it, blended across the triangle.
        private Color ColourAt(RaycastHit hit)
        {
            int t = hit.triangleIndex * 3;
            if (_rockColours == null || _rockColours.Length == 0 || t < 0 || t + 2 >= _rockTriangles.Length)
                return new Color(1f, 0f, 0f, 1f);
            Vector3 b = hit.barycentricCoordinate;
            return _rockColours[_rockTriangles[t]] * b.x + _rockColours[_rockTriangles[t + 1]] * b.y
                   + _rockColours[_rockTriangles[t + 2]] * b.z;
        }

        // Adds a triangle wound so its face points the given way.
        private void Triangle(int a, int b, int c, Vector3 facing)
        {
            Vector3 normal = Vector3.Cross(_vertices[b] - _vertices[a], _vertices[c] - _vertices[a]);
            if (Vector3.Dot(normal, facing) < 0) (b, c) = (c, b);
            _triangles.Add(a);
            _triangles.Add(b);
            _triangles.Add(c);
        }

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
