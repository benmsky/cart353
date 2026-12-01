using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // small pools: dig a basin, fill it below the rim so the shore follows the rock
    // PoolLife does the ripples and drips
    public static class Pools
    {
        private const int Edge = 28;
        private const int Probes = 12;
        private const int TriesPerPool = 8;

        public static GameObject Build(Transform parent, CaveSection room, int count, float floorLevel,
            Material material, Material dropletMaterial, System.Random rng, out List<PoolLife.Surface> surfaces,
            Vector3? keepClear = null)
        {
            var vertices = new List<Vector3>();
            surfaces = new List<PoolLife.Surface>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            Mesh floorMesh = parent.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] floor = floorMesh.vertices;
            Vector3[] floorNormals = floorMesh.normals;
            bool carved = false;

            for (int i = 0; i < count; i++)
            {
                for (int attempt = 0; attempt < TriesPerPool; attempt++)
                {
                    if (!RockFormations.FindSpot(room, floorLevel, rng, keepClear, out Vector3 centre, out _, out _)) continue;
                    float radius = Lerp(1.5f, 3.5f, rng.NextDouble());
                    if (!FindRim(centre, radius, out float rim)) continue;
                    Carve(floor, floorNormals, centre, radius, Lerp(0.55f, 0.85f, rng.NextDouble()), (float)rng.NextDouble() * 100f);
                    float level = rim - Lerp(0.15f, 0.3f, rng.NextDouble());
                    AddDisc(vertices, uvs, triangles, centre, radius, level);
                    surfaces.Add(new PoolLife.Surface { Centre = new Vector3(centre.x, level, centre.z), Radius = radius });
                    carved = true;
                    break;
                }
            }

            if (carved)
            {
                floorMesh.vertices = floor;
                floorMesh.RecalculateNormals();
                floorMesh.RecalculateBounds();
                // redo the collider so you can walk into the basin
                var collider = parent.GetComponent<MeshCollider>();
                collider.sharedMesh = null;
                collider.sharedMesh = floorMesh;
            }

            var mesh = new Mesh { name = "Pools" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            var pools = new GameObject("Pools");
            pools.transform.SetParent(parent, false);
            pools.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = pools.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            // no drips with an open roof
            if (surfaces.Count > 0) pools.AddComponent<PoolLife>().Setup(surfaces, dropletMaterial, rng.Next(), room.SkyOpening <= 0);
            return pools;
        }

        // lowest floor around the centre = max water level. fails near walls/slopes
        private static bool FindRim(Vector3 centre, float radius, out float rim)
        {
            rim = float.MaxValue;
            float highest = float.MinValue;
            for (int p = 0; p < Probes; p++)
            {
                float angle = (float)p / Probes * Mathf.PI * 2f;
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                if (!FloorHeight(centre + offset, out float height)) return false;
                rim = Mathf.Min(rim, height);
                highest = Mathf.Max(highest, height);
            }
            return highest - rim < 0.9f;
        }

        // push the floor into a lopsided basin, steep at the edge, noise for variety
        // only floor points move
        private static void Carve(Vector3[] floor, Vector3[] normals, Vector3 centre, float radius, float depth, float seed)
        {
            for (int v = 0; v < floor.Length; v++)
            {
                Vector3 point = floor[v];
                if (normals[v].y < 0.6f || Mathf.Abs(point.y - centre.y) > 0.6f) continue;
                float distance = new Vector2(point.x - centre.x, point.z - centre.z).magnitude;
                if (distance >= radius) continue;
                float f = 1f - distance / radius;
                float uneven = 0.6f + 0.8f * Mathf.PerlinNoise(seed + point.x * 0.7f, seed + point.z * 0.7f);
                float bank = 1f - Mathf.Pow(1f - f, 3f);
                floor[v].y -= depth * uneven * bank;
            }
        }

        private static bool FloorHeight(Vector3 point, out float height)
        {
            bool hit = Physics.Raycast(point + Vector3.up * 1.5f, Vector3.down, out RaycastHit floor, 3f);
            height = floor.point.y;
            return hit;
        }

        // flat water disc, world uvs so ripples match between pools
        private static void AddDisc(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
            Vector3 centre, float radius, float level)
        {
            int first = vertices.Count;
            Add(vertices, uvs, new Vector3(centre.x, level, centre.z));
            for (int e = 0; e < Edge; e++)
            {
                float angle = (float)e / Edge * Mathf.PI * 2f;
                Add(vertices, uvs, new Vector3(centre.x + Mathf.Cos(angle) * radius, level, centre.z + Mathf.Sin(angle) * radius));
            }
            for (int e = 0; e < Edge; e++)
            {
                triangles.Add(first);
                triangles.Add(first + 1 + (e + 1) % Edge);
                triangles.Add(first + 1 + e);
            }
        }

        private static void Add(List<Vector3> vertices, List<Vector2> uvs, Vector3 point)
        {
            vertices.Add(point);
            uvs.Add(new Vector2(point.x, point.z) * 0.35f);
        }

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
