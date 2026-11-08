using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // How the rock is roughed up. Shared by every section so the walls match where they meet.
    [System.Serializable]
    public class RockSettings
    {
        public float NoiseScale = 0.35f;
        [Range(0, 0.6f)] public float WallRoughness = 0.3f;
        [Range(0, 0.2f)] public float FloorRoughness = 0.04f;
        [Range(0, 0.9f)] public float FloorLevel = 0.55f;
        public float RingSpacing = 0.5f;
        public int VertsPerRing = 56;
        [System.NonSerialized] public Vector3 NoiseOffset;
    }

    // One length of cave: a hall, a chamber, or the main cave. The points trace the floor,
    // and the rock is a noisy tube wrapped around them. Sections join seamlessly because each
    // starts on the same point, direction and size that the one before it ended on.
    public class CaveSection
    {
        public readonly List<Vector3> Points = new List<Vector3>();

        // Half-width and half-height of the rock at the start, the widest part, and the end.
        public Vector2 StartSize, PeakSize, EndSize;
        // Share of the length spent growing from the start size to the peak (and back down to the end).
        public float Blend = 0.3f;
        // 0 keeps the roof closed; higher cuts the opening further down the walls.
        public float SkyOpening;

        private int Segments => Points.Count - 1;

        public Vector3 EndPoint => Points[Points.Count - 1];
        public Vector3 EndDirection => (Points[Points.Count - 1] - Points[Points.Count - 2]).normalized;

        // Floor point at t (0 to 1) along the section.
        public Vector3 FloorAt(float t) => Sample(t * Segments);

        public Vector2 SizeAt(float t)
        {
            float grow = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / Blend));
            float shrink = Mathf.SmoothStep(0, 1, Mathf.Clamp01((1 - t) / Blend));
            Vector2 size = Vector2.Lerp(StartSize, PeakSize, grow);
            return Vector2.Lerp(EndSize, size, shrink);
        }

        // Height of the rock above the floor at t, ignoring noise.
        public float CeilingAt(float t, float floorLevel) => SizeAt(t).y * (1 + floorLevel);

        // How open the roof is at t: only through the middle, never near the joins.
        private float OpenAt(float t)
        {
            if (SkyOpening <= 0) return 0;
            float edge = Blend + 0.1f;
            return Mathf.SmoothStep(0, 1, Mathf.Clamp01((Mathf.Min(t, 1 - t) - edge) / 0.15f));
        }

        public Mesh BuildMesh(RockSettings rock, ref float uvDistance)
        {
            float length = 0;
            for (int i = 1; i < Points.Count; i++) length += Vector3.Distance(Points[i - 1], Points[i]);
            int rings = Mathf.Max(2, Mathf.CeilToInt(length / rock.RingSpacing) + 1);
            int ringVerts = rock.VertsPerRing;

            var vertices = new Vector3[rings * ringVerts];
            var uvs = new Vector2[vertices.Length];
            var open = new bool[vertices.Length];
            var triangles = new List<int>((rings - 1) * ringVerts * 6);

            Vector3 previousFloor = Sample(0);
            for (int r = 0; r < rings; r++)
            {
                float t = (float)r / (rings - 1);
                float u = t * Segments;
                Vector3 floor = Sample(u);
                uvDistance += Vector3.Distance(previousFloor, floor);
                previousFloor = floor;

                Vector3 tangent = Tangent(u).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;
                Vector3 up = Vector3.Cross(tangent, right);
                Vector2 size = SizeAt(t);
                float openness = OpenAt(t);
                // Lift the tube so its flattened floor sits on the path, letting tall rooms grow upward.
                Vector3 centre = floor + up * rock.FloorLevel * size.y;

                for (int v = 0; v < ringVerts; v++)
                {
                    float angle = (float)v / ringVerts * Mathf.PI * 2f;
                    float sin = Mathf.Sin(angle);
                    Vector3 offset = right * Mathf.Cos(angle) * size.x + up * sin * size.y;
                    bool isFloor = sin < -rock.FloorLevel;

                    float n = Noise(centre + offset, rock) - 0.5f;
                    Vector3 point = centre + offset * (1f + n * 2f * (isFloor ? rock.FloorRoughness : rock.WallRoughness));

                    // Flatten everything below the floor line so the bottom is walkable.
                    float height = Vector3.Dot(point - centre, up);
                    float floorHeight = -rock.FloorLevel * size.y * (1f + n * 2f * rock.FloorRoughness);
                    if (height < floorHeight) point += up * (floorHeight - height);

                    int index = r * ringVerts + v;
                    vertices[index] = point;
                    uvs[index] = new Vector2((float)v / ringVerts * 6f, uvDistance / 4f);
                    // Noise on the cut line gives the roof opening a ragged edge.
                    open[index] = openness > 0 && sin + n * 0.5f > 1f - SkyOpening * openness;
                }
            }

            // Wound so the faces point inward, toward a player standing inside the tube.
            for (int r = 0; r < rings - 1; r++)
            {
                for (int v = 0; v < ringVerts; v++)
                {
                    int a = r * ringVerts + v;
                    int b = r * ringVerts + (v + 1) % ringVerts;
                    int c = a + ringVerts;
                    int d = b + ringVerts;
                    if (open[a] || open[b] || open[c] || open[d]) continue;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }

            var mesh = new Mesh { name = "Cave Section", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Past either end the curve continues straight, so a section's end direction is exactly
        // the direction of its last step, and the next section's first step carries it on.
        private Vector3 Point(int i)
        {
            int last = Points.Count - 1;
            if (i < 0) return 2f * Points[0] - Points[1];
            if (i > last) return 2f * Points[last] - Points[last - 1];
            return Points[i];
        }

        // Catmull-Rom curve through the points; u runs from 0 to the segment count.
        private Vector3 Sample(float u)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt(u), 0, Segments - 1);
            float t = u - i;
            Vector3 p0 = Point(i - 1), p1 = Point(i), p2 = Point(i + 1), p3 = Point(i + 2);
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
                + (3f * p1 - p0 - 3f * p2 + p3) * t * t * t);
        }

        private Vector3 Tangent(float u)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt(u), 0, Segments - 1);
            float t = u - i;
            Vector3 p0 = Point(i - 1), p1 = Point(i), p2 = Point(i + 1), p3 = Point(i + 2);
            return 0.5f * ((p2 - p0) + 2f * (2f * p0 - 5f * p1 + 4f * p2 - p3) * t
                + 3f * (3f * p1 - p0 - 3f * p2 + p3) * t * t);
        }

        // Unity only has 2D Perlin noise, so average it across the three planes for a 3D version.
        // Sampled in world space, so two sections touching at the same spot get the same bumps.
        private static float Noise(Vector3 p, RockSettings rock)
        {
            p = p * rock.NoiseScale + rock.NoiseOffset;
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
    }
}
