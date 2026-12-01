using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // Tree roots that have pushed down through a hall's roof: thin, tapering strands that kink and wander
    // as they hang, some splitting off a shorter side root. Merged into one mesh.
    public static class Roots
    {
        private const int Sides = 4;
        private const int Segments = 7;

        public static GameObject Build(Transform parent, CaveSection hall, int count, float floorLevel, Material material,
            System.Random rng)
        {
            Physics.SyncTransforms();
            Collider rock = parent.GetComponent<Collider>();
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            for (int i = 0; i < count; i++)
            {
                float t = Lerp(0.2f, 0.75f, rng.NextDouble());
                Vector3 floor = hall.FloorAt(t);
                Vector3 ahead = hall.FloorAt(t + 0.01f) - hall.FloorAt(t - 0.01f);
                Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
                Vector3 start = floor + Vector3.up * 1f + right * Lerp(-0.5f, 0.5f, rng.NextDouble()) * hall.SizeAt(t).x;
                if (!Physics.Raycast(start, Vector3.up, out RaycastHit hit, hall.CeilingAt(t, floorLevel) * 2f) || hit.collider != rock)
                    continue;

                float length = Lerp(0.4f, 1.4f, rng.NextDouble());
                float thickness = Lerp(0.02f, 0.045f, rng.NextDouble());
                List<Vector3> path = Wander(hit.point + Vector3.up * 0.2f, length + 0.2f, rng);
                AddStrand(vertices, triangles, path, thickness);
                // Now and then a thinner side root splits off partway down.
                if (rng.NextDouble() < 0.5)
                    AddStrand(vertices, triangles, Wander(path[rng.Next(2, Segments - 2)], length * 0.5f, rng), thickness * 0.55f);
            }

            var mesh = new Mesh { name = "Roots", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var roots = new GameObject("Roots");
            roots.transform.SetParent(parent, false);
            roots.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = roots.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            return roots;
        }

        // Points hanging down from a start, each step drifting a little sideways.
        private static List<Vector3> Wander(Vector3 start, float length, System.Random rng)
        {
            var path = new List<Vector3> { start };
            Vector3 drift = new Vector3(Lerp(-1f, 1f, rng.NextDouble()), 0, Lerp(-1f, 1f, rng.NextDouble())) * 0.15f;
            Vector3 point = start;
            for (int s = 1; s <= Segments; s++)
            {
                drift += new Vector3(Lerp(-1f, 1f, rng.NextDouble()), 0, Lerp(-1f, 1f, rng.NextDouble())) * 0.08f;
                point += (Vector3.down + drift).normalized * (length / Segments);
                path.Add(point);
            }
            return path;
        }

        // A thin four-sided tube along the path, tapering to a point at the end.
        private static void AddStrand(List<Vector3> vertices, List<int> triangles, List<Vector3> path, float thickness)
        {
            int first = vertices.Count;
            for (int s = 0; s < path.Count; s++)
            {
                Vector3 along = (s < path.Count - 1 ? path[s + 1] - path[s] : path[s] - path[s - 1]).normalized;
                Vector3 side = Vector3.Cross(along, Vector3.forward).normalized;
                if (side.sqrMagnitude < 0.01f) side = Vector3.right;
                Vector3 other = Vector3.Cross(along, side);
                float radius = thickness * (1f - (float)s / (path.Count - 1));
                for (int v = 0; v < Sides; v++)
                {
                    float angle = (float)v / Sides * Mathf.PI * 2f;
                    vertices.Add(path[s] + (side * Mathf.Cos(angle) + other * Mathf.Sin(angle)) * radius);
                }
            }
            for (int s = 0; s < path.Count - 1; s++)
            {
                for (int v = 0; v < Sides; v++)
                {
                    int a = first + s * Sides + v;
                    int b = first + s * Sides + (v + 1) % Sides;
                    int c = a + Sides;
                    int d = b + Sides;
                    // The root material draws both sides, so the winding doesn't need to face out.
                    triangles.AddRange(new[] { a, c, b, b, c, d });
                }
            }
        }

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
