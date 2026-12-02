using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // the spawn cave floor as a cellular automaton: a grid of cells, each with how wet it is + how much moss it has
    // pour cave water on it and moss grows + spreads. same look as the glow-worm moss patches (rock shader moss
    // channel, tiny glowing worms in it, soft teal glow). part of the spawn cave, so it starts fresh when that's rebuilt
    //
    // every tick, each cell looks at itself + its 8 neighbours:
    //   water dries a bit and seeps a bit into wetter/drier neighbours
    //   soaked cell (wet > 0.3) starts moss on its own
    //   damp cell next to grown moss can catch it (more mossy neighbours = better odds)
    //   moss keeps growing while its cell is damp, and grown moss stays
    public class MossGarden : MonoBehaviour
    {
        private const int Along = 64, Across = 22; // cells
        private const float Tick = 0.08f;
        private const float WaterRadius = 1.3f; // how wide one pour spreads

        public static MossGarden Current { get; private set; }

        private int _nodesAlong, _nodesAcross;
        private Vector3[] _points;   // grid corners on the floor
        private bool[] _nodeOk;
        private Color[] _floor;      // the floor's own vertex colour at each corner
        private bool[] _cellOk;
        private float[] _wet, _moss; // per cell
        private bool[] _wormed;      // cell already got its worms
        private float[] _shownMoss, _shownWet; // per corner, eased toward the cells so it creeps instead of popping

        private Mesh _mesh;
        private Vector3[] _vertices;
        private Color[] _colours;
        private Mesh _worms;
        private readonly List<Vector3> _wormVertices = new List<Vector3>();
        private readonly List<Vector2> _wormPhases = new List<Vector2>();
        private readonly List<int> _wormTriangles = new List<int>();
        private readonly List<float> _wormGlow = new List<float>();
        private Light _light;
        private Color _glowColour;

        // grass in this cave gets pushed flat where moss grows, or it hides the moss
        private Mesh _grass;
        private Vector3[] _grassOriginal, _grassNow;
        private int[] _bladeCell;     // which cell each blade stands in (-1 = none)
        private float[] _bladeFlat;   // how flat each blade currently is
        private const int BladeVertices = 7; // Grass.cs: 3 pairs + the tip
        private float _nextGrass;
        private System.Random _rng;
        private float _nextTick;

        public static MossGarden Create(Transform parent, CaveSection room, Material wormMaterial, Color glowColour)
        {
            Physics.SyncTransforms();
            Collider rock = parent.GetComponent<Collider>();
            if (rock == null) return null;
            var garden = new GameObject("Moss Garden").AddComponent<MossGarden>();
            garden.transform.SetParent(parent, false);
            garden.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            garden._glowColour = glowColour;
            garden._rng = new System.Random(room.Points.Count * 7919 + (int)(room.Points[0].x * 31f));
            garden.Build(room, rock, parent.GetComponent<MeshRenderer>()?.sharedMaterial, wormMaterial);
            return garden;
        }

        private void OnEnable() => Current = this;

        private void OnDisable()
        {
            if (Current == this) Current = null;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_worms != null) Destroy(_worms);
        }

        // lays the grid over the floor: rows along the cave, columns across it, each corner dropped onto the rock
        private void Build(CaveSection room, Collider rock, Material rockMaterial, Material wormMaterial)
        {
            _nodesAlong = Along + 1;
            _nodesAcross = Across + 1;
            int nodes = _nodesAlong * _nodesAcross;
            _points = new Vector3[nodes];
            _nodeOk = new bool[nodes];
            _floor = new Color[nodes];
            _shownMoss = new float[nodes];
            _shownWet = new float[nodes];
            var floorColour = new Footings(rock);
            for (int i = 0; i < _nodesAlong; i++)
            {
                float t = Mathf.Lerp(0.08f, 0.95f, i / (float)Along);
                Vector3 ahead = room.FloorAt(Mathf.Min(t + 0.01f, 1f)) - room.FloorAt(Mathf.Max(t - 0.01f, 0f));
                Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
                for (int j = 0; j < _nodesAcross; j++)
                {
                    int n = i * _nodesAcross + j;
                    float u = Mathf.Lerp(-0.85f, 0.85f, j / (float)Across);
                    Vector3 spot = room.FloorAt(t) + right * u * room.SizeAt(t).x;
                    if (!rock.Raycast(new Ray(spot + Vector3.up * 3f, Vector3.down), out RaycastHit hit, 8f) || hit.normal.y < 0.55f) continue;
                    _points[n] = hit.point;
                    _nodeOk[n] = true;
                    _floor[n] = floorColour.ColourAt(hit);
                }
            }

            int cells = Along * Across;
            _cellOk = new bool[cells];
            _wet = new float[cells];
            _moss = new float[cells];
            _wormed = new bool[cells];
            var triangles = new List<int>();
            for (int i = 0; i < Along; i++)
                for (int j = 0; j < Across; j++)
                {
                    int a = i * _nodesAcross + j, b = a + 1, c = a + _nodesAcross, d = c + 1;
                    if (!_nodeOk[a] || !_nodeOk[b] || !_nodeOk[c] || !_nodeOk[d]) continue;
                    _cellOk[i * Across + j] = true;
                    // wound to face up
                    triangles.AddRange(Vector3.Cross(_points[c] - _points[a], _points[b] - _points[a]).y > 0
                        ? new[] { a, c, b, b, c, d } : new[] { a, b, c, b, d, c });
                }

            _vertices = new Vector3[nodes];
            _colours = new Color[nodes];
            _mesh = new Mesh { name = "Moss Garden", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            Refresh(true);
            _mesh.SetTriangles(triangles, 0);
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            var moss = new GameObject("Moss");
            moss.transform.SetParent(transform, false);
            moss.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mossRenderer = moss.AddComponent<MeshRenderer>();
            mossRenderer.sharedMaterial = rockMaterial;
            mossRenderer.shadowCastingMode = ShadowCastingMode.Off;

            _worms = new Mesh { name = "Moss Garden Worms", indexFormat = IndexFormat.UInt32 };
            _worms.MarkDynamic();
            FindGrass();

            var worms = new GameObject("Worms");
            worms.transform.SetParent(transform, false);
            worms.AddComponent<MeshFilter>().sharedMesh = _worms;
            var wormRenderer = worms.AddComponent<MeshRenderer>();
            wormRenderer.sharedMaterial = wormMaterial;
            wormRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // works out which cell each grass blade stands in (cell centres bucketed by the metre so it's quick)
        private void FindGrass()
        {
            Transform grass = transform.parent != null ? transform.parent.Find("Grass") : null;
            MeshFilter filter = grass != null ? grass.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null) return;
            _grass = filter.sharedMesh;
            _grass.MarkDynamic();
            _grassOriginal = _grass.vertices;
            _grassNow = (Vector3[])_grassOriginal.Clone();
            int blades = _grassOriginal.Length / BladeVertices;
            _bladeCell = new int[blades];
            _bladeFlat = new float[blades];

            var buckets = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < Along; i++)
                for (int j = 0; j < Across; j++)
                {
                    if (!_cellOk[i * Across + j]) continue;
                    Vector3 centre = CellCentre(i, j);
                    var key = new Vector2Int(Mathf.FloorToInt(centre.x), Mathf.FloorToInt(centre.z));
                    if (!buckets.TryGetValue(key, out List<int> list)) buckets[key] = list = new List<int>();
                    list.Add(i * Across + j);
                }
            for (int b = 0; b < blades; b++)
            {
                Vector3 root = (_grassOriginal[b * BladeVertices] + _grassOriginal[b * BladeVertices + 1]) * 0.5f;
                int best = -1;
                float bestDistance = 0.9f * 0.9f;
                int bx = Mathf.FloorToInt(root.x), bz = Mathf.FloorToInt(root.z);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!buckets.TryGetValue(new Vector2Int(bx + dx, bz + dz), out List<int> list)) continue;
                        foreach (int c in list)
                        {
                            float d = (CellCentre(c / Across, c % Across) - root).sqrMagnitude;
                            if (d < bestDistance)
                            {
                                bestDistance = d;
                                best = c;
                            }
                        }
                    }
                _bladeCell[b] = best;
            }
        }

        // shrinks blades down into their root as the moss in their cell grows (a few times a second, not every frame)
        private void FlattenGrass()
        {
            if (_grass == null || Time.time < _nextGrass) return;
            _nextGrass = Time.time + 0.15f;
            bool changed = false;
            for (int b = 0; b < _bladeCell.Length; b++)
            {
                int c = _bladeCell[b];
                if (c < 0) continue;
                int i = c / Across, j = c % Across;
                int a = i * _nodesAcross + j;
                float moss = (_shownMoss[a] + _shownMoss[a + 1] + _shownMoss[a + _nodesAcross] + _shownMoss[a + _nodesAcross + 1]) * 0.25f;
                float flat = Mathf.Clamp01(moss * 1.6f);
                if (Mathf.Abs(flat - _bladeFlat[b]) < 0.02f) continue;
                _bladeFlat[b] = flat;
                changed = true;
                int first = b * BladeVertices;
                Vector3 root = (_grassOriginal[first] + _grassOriginal[first + 1]) * 0.5f;
                for (int v = 0; v < BladeVertices; v++)
                    _grassNow[first + v] = root + (_grassOriginal[first + v] - root) * (1f - flat);
            }
            if (changed) _grass.vertices = _grassNow;
        }

        // pouring: cells near where the water lands get wetter (more in the middle). false if it's not on the garden
        public bool Water(Vector3 point, float seconds)
        {
            bool any = false;
            for (int i = 0; i < Along; i++)
                for (int j = 0; j < Across; j++)
                {
                    int c = i * Across + j;
                    if (!_cellOk[c]) continue;
                    float distance = Vector3.Distance(CellCentre(i, j), point);
                    if (distance > WaterRadius) continue;
                    _wet[c] = Mathf.Min(1.5f, _wet[c] + seconds * 2.6f * (1f - distance / WaterRadius));
                    any = true;
                }
            return any;
        }

        private void Update()
        {
            if (_cellOk == null) return;
            if (Time.time >= _nextTick)
            {
                _nextTick = Time.time + Tick;
                Step();
            }
            Refresh(false);
            FlattenGrass();
        }

        // one generation of the automaton
        private void Step()
        {
            var wet = new float[_wet.Length];
            var moss = new float[_moss.Length];
            bool newWorms = false;
            for (int i = 0; i < Along; i++)
                for (int j = 0; j < Across; j++)
                {
                    int c = i * Across + j;
                    if (!_cellOk[c]) continue;
                    float neighbourWet = 0;
                    int neighbours = 0, mossy = 0;
                    for (int di = -1; di <= 1; di++)
                        for (int dj = -1; dj <= 1; dj++)
                        {
                            if (di == 0 && dj == 0) continue;
                            int ni = i + di, nj = j + dj;
                            if (ni < 0 || nj < 0 || ni >= Along || nj >= Across) continue;
                            int n = ni * Across + nj;
                            if (!_cellOk[n]) continue;
                            neighbourWet += _wet[n];
                            neighbours++;
                            if (_moss[n] >= 0.6f) mossy++;
                        }

                    // dries a bit, seeps toward the neighbours' average
                    float w = _wet[c] * 0.995f - 0.0005f; // dries slowly so the water (and moss) gets further
                    if (neighbours > 0) w += (neighbourWet / neighbours - _wet[c]) * 0.15f; // seeps further
                    float m = _moss[c];
                    if (m <= 0f)
                    {
                        // soaked = starts on its own, damp next to moss = can catch it
                        if (w >= 0.3f || (w >= 0.04f && mossy > 0 && _rng.NextDouble() < 0.55f + 0.15f * mossy)) m = 0.2f;
                    }
                    else if (m < 1f && w > 0.03f)
                    {
                        // grows while it's damp, drinks a little of the water
                        m = Mathf.Min(1f, m + 0.35f);
                        w -= 0.008f;
                    }
                    wet[c] = Mathf.Max(0f, w);
                    moss[c] = m;

                    // fully grown = a few tiny glowing worms move in
                    if (m >= 1f && !_wormed[c])
                    {
                        _wormed[c] = true;
                        AddWorms(i, j, _rng.Next(1, 4));
                        newWorms = true;
                    }
                }
            _wet = wet;
            _moss = moss;
            if (newWorms) RebuildWorms();
        }

        // eases what's shown toward the cells, and rewrites the mesh if anything moved
        private void Refresh(bool force)
        {
            bool changed = force;
            float dt = Time.deltaTime;
            for (int i = 0; i < _nodesAlong; i++)
                for (int j = 0; j < _nodesAcross; j++)
                {
                    int n = i * _nodesAcross + j;
                    if (!_nodeOk[n]) continue;
                    // a corner shows the average of the cells around it, so edges come out soft
                    float mossTarget = 0, wetTarget = 0;
                    int count = 0;
                    for (int di = -1; di <= 0; di++)
                        for (int dj = -1; dj <= 0; dj++)
                        {
                            int ci = i + di, cj = j + dj;
                            if (ci < 0 || cj < 0 || ci >= Along || cj >= Across || !_cellOk[ci * Across + cj]) continue;
                            mossTarget += _moss[ci * Across + cj];
                            wetTarget += Mathf.Min(_wet[ci * Across + cj], 1f);
                            count++;
                        }
                    if (count > 0)
                    {
                        mossTarget /= count;
                        wetTarget /= count;
                    }
                    float moss = Mathf.MoveTowards(_shownMoss[n], mossTarget, dt * 4f);
                    float wet = Mathf.MoveTowards(_shownWet[n], wetTarget, dt * 2f);
                    if (!force && Mathf.Abs(moss - _shownMoss[n]) < 0.0001f && Mathf.Abs(wet - _shownWet[n]) < 0.0001f) continue;
                    _shownMoss[n] = moss;
                    _shownWet[n] = wet;
                    changed = true;

                    // bare + dry = tucked just under the floor (hidden). wet = a hair above it, darker.
                    // moss = raised in little lumps, moss channel on, floor colouring fading out under it
                    Vector3 p = _points[n];
                    float lumps = Mathf.PerlinNoise(p.x * 4f, p.z * 4f);
                    float lift = moss > 0.01f || wet > 0.03f ? 0.015f + moss * (0.025f + 0.04f * lumps) : -0.035f;
                    _vertices[n] = p + Vector3.up * lift;
                    Color colour = _floor[n];
                    colour.r *= 1f - 0.4f * Mathf.Clamp01(wet); // damp = darker
                    colour.g *= 1f - moss;
                    colour.b = Mathf.Max(colour.b, Mathf.SmoothStep(0f, 1f, moss));
                    _colours[n] = colour;
                }
            if (!changed) return;
            _mesh.vertices = _vertices;
            _mesh.colors = _colours;
            if (!force) _mesh.RecalculateNormals();
        }

        private Vector3 CellCentre(int i, int j)
        {
            int a = i * _nodesAcross + j;
            return (_points[a] + _points[a + 1] + _points[a + _nodesAcross] + _points[a + _nodesAcross + 1]) * 0.25f;
        }

        // tiny 3 bead glowing worms on a grown cell, same as the ones in the glow-worm moss
        private void AddWorms(int i, int j, int count)
        {
            int a = i * _nodesAcross + j;
            for (int w = 0; w < count; w++)
            {
                float u = (float)_rng.NextDouble(), v = (float)_rng.NextDouble();
                Vector3 bottom = Vector3.Lerp(_points[a], _points[a + 1], u);
                Vector3 top = Vector3.Lerp(_points[a + _nodesAcross], _points[a + _nodesAcross + 1], u);
                Vector3 bead = Vector3.Lerp(bottom, top, v) + Vector3.up * 0.05f;
                float phase = (float)_rng.NextDouble();
                float heading = (float)_rng.NextDouble() * Mathf.PI * 2f;
                float curl = Mathf.Lerp(-0.8f, 0.8f, (float)_rng.NextDouble());
                for (int b = 0; b < 3; b++)
                {
                    float size = b == 0 ? 0.016f : 0.013f - b * 0.002f;
                    GlowMoss.AddBead(_wormVertices, _wormPhases, _wormTriangles, _wormGlow, bead, size, phase, b == 0 ? 1f : 0.55f - b * 0.12f);
                    heading += curl;
                    bead += new Vector3(Mathf.Cos(heading), 0, Mathf.Sin(heading)) * 0.022f;
                }
            }
        }

        // worms mesh + the teal glow, which gets brighter + wider the more moss there is
        private void RebuildWorms()
        {
            var glow = new List<Vector2>(_wormGlow.Count);
            foreach (float g in _wormGlow) glow.Add(new Vector2(g, 0));
            _worms.Clear();
            _worms.SetVertices(_wormVertices);
            _worms.SetUVs(0, glow);
            _worms.SetUVs(1, _wormPhases);
            _worms.SetTriangles(_wormTriangles, 0);
            _worms.RecalculateNormals();
            _worms.RecalculateBounds();

            Vector3 middle = Vector3.zero;
            int grown = 0;
            for (int i = 0; i < Along; i++)
                for (int j = 0; j < Across; j++)
                    if (_cellOk[i * Across + j] && _moss[i * Across + j] >= 1f)
                    {
                        middle += CellCentre(i, j);
                        grown++;
                    }
            if (grown == 0) return;
            if (_light == null) _light = GlowWorms.AddGlow(transform, "Moss Glow", Vector3.zero, _glowColour, 0.5f, 3f);
            _light.transform.position = middle / grown + Vector3.up * 0.6f;
            _light.intensity = Mathf.Min(2.4f, 0.4f + grown * 0.04f);
            _light.range = 3f + Mathf.Sqrt(grown) * 0.7f;
        }
    }
}
