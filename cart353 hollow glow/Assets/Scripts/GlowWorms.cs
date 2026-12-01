using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // Placeholder glow-worms: glowing threads hanging from a chamber's ceiling, each with a bright
    // bead at the tip. All of them are merged into one mesh, so a whole hall is a single draw.
    // These stand in for the real worms (autonomous agents) that come later.
    public static class GlowWorms
    {
        private static Mesh _thread;
        private static Mesh _bead;

        public static GameObject Build(Transform parent, CaveSection chamber, int count, float floorLevel,
            Material material, Color lightColor, System.Random rng)
        {
            LoadShapes();
            Physics.SyncTransforms();
            var parts = new List<CombineInstance>();

            for (int i = 0; i < count; i++)
            {
                // Probe straight up from somewhere in the middle of the chamber to find the ceiling.
                float t = Lerp(0.25f, 0.75f, rng.NextDouble());
                Vector3 floor = chamber.FloorAt(t);
                Vector3 ahead = chamber.FloorAt(t + 0.01f) - chamber.FloorAt(t - 0.01f);
                Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
                float halfWidth = chamber.SizeAt(t).x;
                Vector3 start = floor + Vector3.up * 2f + right * Lerp(-0.6f, 0.6f, rng.NextDouble()) * halfWidth;
                float reach = chamber.CeilingAt(t, floorLevel) * 2f;
                if (!Physics.Raycast(start, Vector3.up, out RaycastHit hit, reach)) continue;

                float length = Lerp(0.3f, 1.6f, rng.NextDouble());
                float beadSize = Lerp(0.05f, 0.1f, rng.NextDouble());
                parts.Add(new CombineInstance
                {
                    mesh = _thread,
                    transform = Matrix4x4.TRS(hit.point + Vector3.down * length * 0.5f, Quaternion.identity,
                        new Vector3(0.012f, length * 0.5f, 0.012f)),
                });
                parts.Add(new CombineInstance
                {
                    mesh = _bead,
                    transform = Matrix4x4.TRS(hit.point + Vector3.down * length, Quaternion.identity, Vector3.one * beadSize),
                });
            }

            var mesh = new Mesh { name = "Glow Worms", indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            var worms = new GameObject("Glow Worms");
            worms.transform.SetParent(parent, false);
            worms.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = worms.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;

            // Bloom makes the worms look like they glow, but can't light the rock around them, so a few
            // soft lights wash the walls in a hint of their colour. They cast no shadows, so their reach
            // is kept inside the hall, or the teal shines through the rock and floods the rooms beside it.
            for (int i = 0; i < 3; i++)
            {
                float t = 0.3f + i * 0.2f;
                float ceiling = chamber.CeilingAt(t, floorLevel);
                var light = new GameObject("Worm Light").AddComponent<Light>();
                light.transform.SetParent(worms.transform, false);
                light.transform.position = chamber.FloorAt(t) + Vector3.up * ceiling * 0.5f;
                light.type = LightType.Point;
                light.color = Color.Lerp(Color.white, lightColor, 0.55f);
                light.intensity = 4f;
                light.range = Mathf.Max(chamber.SizeAt(t).x, ceiling * 0.5f) * 1.1f;
                light.shadows = LightShadows.None;
            }
            return worms;
        }

        // Borrow Unity's built-in cylinder and sphere meshes.
        private static void LoadShapes()
        {
            if (_thread != null) return;
            _thread = Borrow(PrimitiveType.Cylinder);
            _bead = Borrow(PrimitiveType.Sphere);
        }

        private static Mesh Borrow(PrimitiveType type)
        {
            GameObject primitive = GameObject.CreatePrimitive(type);
            Mesh mesh = primitive.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(primitive);
            return mesh;
        }

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
