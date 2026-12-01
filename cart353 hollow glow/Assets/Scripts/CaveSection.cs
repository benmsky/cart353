using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // rock roughness, shared so walls match where sections meet
    [System.Serializable]
    public class RockSettings
    {
        public float NoiseScale = 0.35f;
        [Range(0, 0.6f)] public float WallRoughness = 0.38f;
        [Range(0, 0.2f)] public float FloorRoughness = 0.04f;
        // floor bumps in metres, same everywhere so joins line up
        public float FloorBump = 0.35f;
        // smaller lumps on walls and roof
        public float WallDetail = 0.18f;
        [Range(0, 0.9f)] public float FloorLevel = 0.55f;
        // fine bumps only this close, past it big slow bulges
        public float BumpReach = 2.5f;
        public float RingSpacing = 0.35f;
        public int VertsPerRing = 96;
        [System.NonSerialized] public Vector3 NoiseOffset;
    }

    // one piece of cave (hall, room, main cave). noisy tube around the floor points
    // each starts where the last one ended so they join up
    public class CaveSection
    {
        public readonly List<Vector3> Points = new List<Vector3>();

        // half width / height at start, peak, end
        public Vector2 StartSize, PeakSize, EndSize;
        // how much of the length it takes to grow to peak size
        public float Blend = 0.3f;
        // 0 = closed roof, higher = bigger opening
        public float SkyOpening;

        // this section's own rock character, fades out at the ends so joins stay plain
        // crevices = vertical cracks, alcoves = pockets (metres)
        public float Roughness = 1f;
        public float CreviceDepth;
        public float AlcoveDepth;
        // sand + moss floor
        public bool GrassyFloor;
        // wall moss, only for sunlit rooms
        public bool MossyWalls;

        private int Segments => Points.Count - 1;

        public Vector3 EndPoint => Points[Points.Count - 1];
        public Vector3 EndDirection => (Points[Points.Count - 1] - Points[Points.Count - 2]).normalized;

        // floor point at t (0-1)
        public Vector3 FloorAt(float t) => Sample(t * Segments);

        public Vector2 SizeAt(float t)
        {
            float grow = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / Blend));
            float shrink = Mathf.SmoothStep(0, 1, Mathf.Clamp01((1 - t) / Blend));
            Vector2 size = Vector2.Lerp(StartSize, PeakSize, grow);
            return Vector2.Lerp(EndSize, size, shrink);
        }

        // 0 at the ends, 1 in the middle
        private float CharacterAt(float t)
        {
            return Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / Blend)) * Mathf.SmoothStep(0, 1, Mathf.Clamp01((1 - t) / Blend));
        }

        // rock height above the floor at t, no noise
        public float CeilingAt(float t, float floorLevel) => SizeAt(t).y * (1 + floorLevel);

        // how open the roof is at t
        private float OpenAt(float t)
        {
            if (SkyOpening <= 0) return 0;
            float edge = Blend * 0.6f;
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
            // vertex colours: r = how open (low in cracks), g = ground, b = wall moss
            var colors = new Color[vertices.Length];
            var cut = new float[vertices.Length]; // > 0 means past the roof opening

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
                float character = CharacterAt(t);
                float roughnessScale = Mathf.Lerp(1f, Roughness, character);
                // lift the tube so the floor sits on the path
                Vector3 centre = floor + up * rock.FloorLevel * size.y;

                for (int v = 0; v < ringVerts; v++)
                {
                    float angle = (float)v / ringVerts * Mathf.PI * 2f;
                    float sin = Mathf.Sin(angle);
                    Vector3 offset = right * Mathf.Cos(angle) * size.x + up * sin * size.y;
                    bool isFloor = sin < -rock.FloorLevel;

                    // fine bumps stay rock sized, bigger rooms get slow bulges instead (else they look ribbed)
                    float n = Noise(centre + offset, rock) - 0.5f;
                    float broad = Noise((centre + offset) * 0.3f, rock) - 0.5f;
                    float roughness = isFloor ? rock.FloorRoughness : rock.WallRoughness * roughnessScale;
                    float reach = offset.magnitude;
                    float bump = 2f * roughness * (n * Mathf.Min(reach, rock.BumpReach) + broad * Mathf.Max(reach - rock.BumpReach, 0));
                    if (!isFloor) bump += Lumps(centre + offset, 2.2f, 41f, rock) * rock.WallDetail * roughnessScale;
                    float crack = 0, pocket = 0;
                    if (!isFloor && character > 0)
                    {
                        crack = Crevice(centre + offset, rock) * character;
                        pocket = Alcove(centre + offset, sin, rock) * character;
                        bump += crack * CreviceDepth + pocket * AlcoveDepth;
                    }
                    Vector3 point = centre + offset + offset / reach * bump;
                    float cavity = crack * Mathf.Clamp01(CreviceDepth / 0.8f) + pocket * Mathf.Clamp01(AlcoveDepth / 1.5f) * 0.45f
                        + Mathf.Max(-n, 0) * 0.5f;

                    // squash everything below the floor line flat so it's walkable, then bump it a bit
                    float height = Vector3.Dot(point - centre, up);
                    float floorBump = (Lumps(centre + offset, 0.55f, 0f, rock) + Lumps(centre + offset, 1.7f, 17f, rock) * 0.35f) * rock.FloorBump;
                    float floorHeight = -rock.FloorLevel * size.y + floorBump;
                    if (height < floorHeight) point += up * (floorHeight - height);

                    int index = r * ringVerts + v;
                    vertices[index] = point;
                    uvs[index] = new Vector2((float)v / ringVerts * 6f, uvDistance / 4f);
                    float grass = GrassyFloor ? character * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(-rock.FloorLevel - 0.05f, -rock.FloorLevel + 0.25f, sin)) : 0f;
                    // moss patches, thickest at the bottom of the walls
                    float wallBase = 1f - Mathf.Clamp01(Mathf.Abs(sin + rock.FloorLevel - 0.2f) / 0.45f);
                    float patches = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.56f, 0.64f, Noise((centre + offset) * 0.6f + Vector3.one * 90f, rock)));
                    float moss = MossyWalls ? patches * (0.15f + 0.85f * wallBase) * character : 0f;
                    colors[index] = new Color(1f - Mathf.Clamp01(cavity), grass, moss, 1f);
                    // noise on the cut line so the sky hole edge is ragged
                    cut[index] = openness > 0 ? sin + broad * 0.8f - (1f - SkyOpening * openness) : -1f;
                }
            }

            // faces point inward. triangles get trimmed at the roof opening edge
            var clipper = new RoofClipper(vertices, uvs, colors, cut);
            for (int r = 0; r < rings - 1; r++)
            {
                for (int v = 0; v < ringVerts; v++)
                {
                    int a = r * ringVerts + v;
                    int b = r * ringVerts + (v + 1) % ringVerts;
                    int c = a + ringVerts;
                    int d = b + ringVerts;
                    clipper.Add(a, c, b);
                    clipper.Add(b, c, d);
                }
            }

            var mesh = new Mesh { name = "Cave Section", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(clipper.Vertices);
            mesh.SetUVs(0, clipper.Uvs);
            mesh.SetColors(clipper.Colors);
            mesh.SetTriangles(clipper.Triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // curve keeps going straight past the ends so the next section lines up
        private Vector3 Point(int i)
        {
            int last = Points.Count - 1;
            if (i < 0) return 2f * Points[0] - Points[1];
            if (i > last) return 2f * Points[last] - Points[last - 1];
            return Points[i];
        }

        // catmull-rom through the points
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

        // perlin stretched to about -1..1, offset per layer
        private static float Lumps(Vector3 p, float frequency, float offset, RockSettings rock)
        {
            return Mathf.Clamp((Noise(p * frequency + Vector3.one * offset, rock) - 0.5f) * 5f, -1f, 1f);
        }

        // thin vertical cracks: tall noise folded around its middle
        private static float Crevice(Vector3 p, RockSettings rock)
        {
            // stretch first or every wall is one big groove
            float n = Noise(new Vector3(p.x * 1.3f, p.y * 0.25f, p.z * 1.3f), rock);
            float ridge = 1f - Mathf.Clamp01(Mathf.Abs(n - 0.5f) * 5f);
            return Mathf.Pow(ridge, 3f);
        }

        // pockets where slow noise goes past a threshold, mostly at standing height
        private static float Alcove(Vector3 p, float sin, RockSettings rock)
        {
            float pocket = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 0.65f, Noise(p * 0.18f + Vector3.one * 50f, rock)));
            float side = 1f - Mathf.Abs(sin);
            return pocket * side * side;
        }

        // fake 3d perlin from three 2d planes, world space so sections match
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

    // keeps the rock side of each triangle at the roof edge, adds verts on the cut
    public class RoofClipper
    {
        public readonly List<Vector3> Vertices;
        public readonly List<Vector2> Uvs;
        public readonly List<Color> Colors;
        public readonly List<int> Triangles = new List<int>();
        private readonly float[] _cut;
        private readonly Dictionary<long, int> _crossings = new Dictionary<long, int>();

        public RoofClipper(Vector3[] vertices, Vector2[] uvs, Color[] colors, float[] cut)
        {
            Vertices = new List<Vector3>(vertices);
            Uvs = new List<Vector2>(uvs);
            Colors = new List<Color>(colors);
            _cut = cut;
        }

        public void Add(int a, int b, int c)
        {
            bool keepA = _cut[a] <= 0, keepB = _cut[b] <= 0, keepC = _cut[c] <= 0;
            int kept = (keepA ? 1 : 0) + (keepB ? 1 : 0) + (keepC ? 1 : 0);
            if (kept == 3) Emit(a, b, c);
            else if (kept == 1)
            {
                // kept corner first
                if (keepB) (a, b, c) = (b, c, a);
                else if (keepC) (a, b, c) = (c, a, b);
                Emit(a, Crossing(a, b), Crossing(a, c));
            }
            else if (kept == 2)
            {
                // cut corner last
                if (!keepA) (a, b, c) = (b, c, a);
                else if (!keepB) (a, b, c) = (c, a, b);
                int bc = Crossing(b, c), ca = Crossing(c, a);
                Emit(a, b, bc);
                Emit(a, bc, ca);
            }
        }

        private void Emit(int a, int b, int c)
        {
            Triangles.Add(a); Triangles.Add(b); Triangles.Add(c);
        }

        private int Crossing(int i, int j)
        {
            long key = i < j ? (long)i << 32 | (uint)j : (long)j << 32 | (uint)i;
            if (_crossings.TryGetValue(key, out int index)) return index;
            float f = _cut[i] / (_cut[i] - _cut[j]);
            index = Vertices.Count;
            Vertices.Add(Vector3.Lerp(Vertices[i], Vertices[j], f));
            Uvs.Add(Vector2.Lerp(Uvs[i], Uvs[j], f));
            Colors.Add(Color.Lerp(Colors[i], Colors[j], f));
            _crossings.Add(key, index);
            return index;
        }
    }
}
