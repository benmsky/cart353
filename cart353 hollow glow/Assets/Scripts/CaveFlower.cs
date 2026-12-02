using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // orange crystal that grows out of a broken crystal when you water it, branching by a stochastic L-system
    // (the violet crystals are DLA, these are the L-system ones)
    //
    // axiom: 2-3 tips splaying out of the stumps
    // each tip picks one rule (fixed per tip, so old parts never change as it grows):
    //   40%  A -> C [ + A ] [ + A ]        fork in two
    //   25%  A -> C [ + A ] A              side shoot, main keeps going
    //   20%  A -> C [ + A ] [ + A ] [ + A ]  three way burst
    //   15%  A -> C                        stops growing (never on the first step)
    // C = crystal (with little ones crusted round its base), A = growing tip, + = lean off, [ ] = branch (random spin)
    // every watering runs it once more, 4 waterings = full size + full glow
    public class CaveFlower : MonoBehaviour
    {
        public const int MaxLevel = 4;
        private const float WaterPerStep = 0.5f; // seconds of pouring per growth step
        private const float GrowTime = 1.2f;

        private const float Shrink = 0.7f; // each generation's crystals are about this much the size of the last

        public static readonly List<CaveFlower> All = new List<CaveFlower>();
        private static Material _orange;

        private int _level;
        private float _wet;
        private int _seed;
        private float _size;
        private MeshFilter _crystal;
        private Light _light;
        private float _growStart = -10f;
        private float _growFrom = 1f;
        private float _height;

        public bool Bloomed => _level >= MaxLevel;
        private float Height => Mathf.Max(_height, 0.05f);

        // on the ground where a crystal was, leaning out the way the old crystal grew but mostly up
        public static CaveFlower Plant(Transform parent, Vector3 position, Vector3 normal, System.Random rng)
        {
            var flower = new GameObject("Orange Crystal").AddComponent<CaveFlower>();
            flower.transform.SetParent(parent, true);
            Vector3 up = Vector3.Slerp(normal.normalized, Vector3.up, 0.5f);
            flower.transform.SetPositionAndRotation(position + normal * 0.01f,
                Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0));
            flower._seed = rng.Next();
            flower._size = Mathf.Lerp(0.9f, 1.25f, (float)rng.NextDouble());
            var part = new GameObject("Crystal");
            part.transform.SetParent(flower.transform, false);
            var meshRenderer = part.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = Orange();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            flower._crystal = part.AddComponent<MeshFilter>();
            flower.Rebuild();
            return flower;
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void OnDestroy()
        {
            if (_crystal != null) Destroy(_crystal.sharedMesh);
        }

        // the closest one you're aiming the can at
        public static CaveFlower Find(Vector3 eye, Vector3 aim, float reach = 3.5f, float cone = 30f)
        {
            CaveFlower best = null;
            float bestAngle = cone;
            foreach (CaveFlower flower in All)
            {
                if (flower.Bloomed) continue;
                Vector3 to = flower.transform.position + Vector3.up * 0.15f - eye;
                if (to.magnitude > reach) continue;
                float angle = Vector3.Angle(aim, to);
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = flower;
                }
            }
            return best;
        }

        // pouring on it. enough water = grows a step
        public void Water(float seconds)
        {
            if (Bloomed) return;
            _wet += seconds;
            if (_wet < WaterPerStep) return;
            _wet = 0;
            float before = Height;
            _level++;
            Rebuild();
            // springs up from its old size to the new one
            _growFrom = before / Height;
            _growStart = Time.time;
            if (_light == null)
                _light = GlowWorms.AddGlow(transform, "Orange Glow", transform.position, new Color(1f, 0.5f, 0.15f), 0.4f, 2.5f);
            // light grows with it, full glow at full size
            _light.transform.position = transform.position + transform.up * Height * 0.6f;
            _light.range = Bloomed ? 4.5f : 2.5f + _level * 0.4f;
            if (Bloomed) Sfx.Bloom(transform.position);
            else Sfx.Grow(transform.position);
        }

        private void Update()
        {
            // growth spurt with a little overshoot
            float t = Mathf.Clamp01((Time.time - _growStart) / GrowTime);
            float spring = t < 1f ? 1f + Mathf.Sin(t * Mathf.PI * 2.5f) * (1f - t) * 0.1f : 1f;
            transform.localScale = Vector3.one * Mathf.Lerp(_growFrom, 1f, 1f - (1f - t) * (1f - t)) * spring;
            if (_light != null)
            {
                float full = Bloomed ? 1.5f : 0.4f + _level * 0.2f;
                _light.intensity = full * (0.88f + 0.12f * Mathf.Sin(Time.time * 1.1f + _seed));
            }
        }

        private struct Symbol
        {
            public char C;
            public int Id; // which tip/branch this came from, so its random bits are always the same
        }

        // rewrites the string _level times, then walks it: every C and A becomes a slim crystal like the clusters have
        private void Rebuild()
        {
            var plant = new List<Symbol>();
            int roots = Random01(1) > 0.5f ? 3 : 2;
            for (int r = 0; r < roots; r++)
            {
                int id = 10 + r;
                plant.Add(new Symbol { C = '[', Id = id });
                plant.Add(new Symbol { C = '+', Id = id });
                plant.Add(new Symbol { C = 'A', Id = id });
                plant.Add(new Symbol { C = ']', Id = id });
            }
            for (int level = 0; level < _level; level++)
            {
                var next = new List<Symbol>();
                foreach (Symbol symbol in plant)
                {
                    if (symbol.C != 'A')
                    {
                        next.Add(symbol);
                        continue;
                    }
                    int id = symbol.Id;
                    float pick = Random01(id * 13);
                    next.Add(new Symbol { C = 'C', Id = id });
                    if (pick < 0.15f && level > 0) continue; // stops here
                    int branches = pick < 0.55f ? 2 : pick < 0.8f ? 1 : 3;
                    for (int b = 0; b < branches; b++)
                    {
                        int child = id * 5 + b + 1;
                        next.Add(new Symbol { C = '[', Id = child });
                        next.Add(new Symbol { C = '+', Id = child });
                        next.Add(new Symbol { C = 'A', Id = child });
                        next.Add(new Symbol { C = ']', Id = child });
                    }
                    // side shoot rule: the main tip carries on straight
                    if (branches == 1) next.Add(new Symbol { C = 'A', Id = id * 5 + 4 });
                }
                plant = next;
            }

            var pieces = new List<CrystalPiece>();
            var stack = new Stack<(Vector3 position, Quaternion rotation, int depth)>();
            Vector3 position = Vector3.zero;
            Quaternion rotation = Quaternion.identity;
            int depth = 0;
            float top = 0;
            foreach (Symbol symbol in plant)
            {
                int id = symbol.Id;
                switch (symbol.C)
                {
                    case 'C':
                    case 'A':
                    {
                        bool tip = symbol.C == 'A';
                        float length = 0.3f * _size * Mathf.Pow(Shrink, depth) * Mathf.Lerp(0.75f, 1.25f, Random01(id * 23)) * (tip ? 0.55f : 1f);
                        // leans a little back toward up so it doesn't sprawl
                        Vector3 grow = Vector3.Slerp(rotation * Vector3.up, Vector3.up, 0.12f).normalized;
                        rotation = Quaternion.FromToRotation(rotation * Vector3.up, grow) * rotation;
                        // starts a bit inside whatever it grows from, so joints look grown together
                        Vector3 root = position - grow * length * 0.15f;
                        pieces.Add(Crystal(root, grow, length, tip ? 0.62f : 0.8f, id * 29));
                        if (!tip) Crust(pieces, root, grow, length, id);
                        position += grow * length * Mathf.Lerp(0.7f, 0.9f, Random01(id * 31));
                        top = Mathf.Max(top, (root + grow * length).y);
                        break;
                    }
                    case '+':
                        // each branch leans off by its own amount (roots lean less)
                        rotation *= Quaternion.Euler(0, 0, depth <= 1 && id < 20 ? Mathf.Lerp(8f, 28f, Random01(id * 19)) : Mathf.Lerp(18f, 42f, Random01(id * 19)));
                        break;
                    case '[':
                        stack.Push((position, rotation, depth));
                        depth++;
                        // random spin round the parent so branches point all different ways
                        rotation *= Quaternion.Euler(0, Random01(id * 17) * 360f, 0);
                        break;
                    case ']':
                        (position, rotation, depth) = stack.Pop();
                        break;
                }
            }
            _height = top;
            if (_crystal.sharedMesh != null) Destroy(_crystal.sharedMesh);
            _crystal.sharedMesh = Crystals.CrystalMesh(pieces);
        }

        private CrystalPiece Crystal(Vector3 root, Vector3 grow, float length, float shoulder, int id) => new CrystalPiece
        {
            Root = root, Grow = grow, Length = length, Radius = length * Mathf.Lerp(0.09f, 0.14f, Random01(id * 3)),
            Shoulder = shoulder, Spin = Random01(id * 7) * 60f, Phase = Random01(id * 11),
        };

        // 1-2 small crystals poking out round the base of a crystal, like they grew together
        private void Crust(List<CrystalPiece> pieces, Vector3 root, Vector3 grow, float length, int id)
        {
            Vector3 side = Vector3.Cross(grow, Mathf.Abs(grow.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 other = Vector3.Cross(grow, side);
            int count = Random01(id * 37) > 0.5f ? 2 : 1;
            for (int k = 0; k < count; k++)
            {
                float angle = Random01(id * 41 + k) * Mathf.PI * 2f;
                Vector3 outward = side * Mathf.Cos(angle) + other * Mathf.Sin(angle);
                Vector3 direction = (grow + outward * Mathf.Lerp(0.6f, 1.2f, Random01(id * 43 + k))).normalized;
                float small = length * Mathf.Lerp(0.2f, 0.35f, Random01(id * 47 + k));
                pieces.Add(Crystal(root + grow * length * 0.12f, direction, small, 0.66f, id * 53 + k));
            }
        }

        // stable random 0-1 per crystal, so it keeps its shape as it grows
        private float Random01(int n)
        {
            n = n * 73856093 ^ _seed;
            n = (n << 13) ^ n;
            return ((n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff) / 2147483647f;
        }

        // the crystal shader in orange: deep ember core, glowing amber toward the tips, pale gold edges
        private static Material Orange()
        {
            if (_orange != null) return _orange;
            _orange = new Material(ItemLook.Crystal) { name = "Orange Crystal" };
            _orange.SetColor("_Core", new Color(0.3f, 0.06f, 0.015f));
            _orange.SetColor("_Tip", new Color(1f, 0.52f, 0.14f));
            _orange.SetColor("_Edge", new Color(1f, 0.84f, 0.55f));
            _orange.SetFloat("_Brightness", 1.35f);
            return _orange;
        }
    }
}
