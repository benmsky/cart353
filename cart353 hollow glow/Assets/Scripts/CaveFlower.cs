using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // orange crystal that grows out of a broken crystal when you water it
    // same kind of cluster as all the other crystals (Crystals.Fan), just orange, and bigger + fuller every watering
    // 4 waterings = full size + full glow
    public class CaveFlower : MonoBehaviour
    {
        public const int MaxLevel = 4;
        private const float WaterPerStep = 0.5f; // seconds of pouring per growth step
        private const float GrowTime = 1.2f;

        // size of the biggest crystal + how many crystals, per growth step
        private static readonly float[] Heights = { 0.14f, 0.28f, 0.42f, 0.56f, 0.75f };
        private static readonly int[] Counts = { 4, 7, 11, 15, 20 };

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

        public bool Bloomed => _level >= MaxLevel;
        private float Height => Heights[_level] * _size;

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

        // same cluster growth as every other crystal, in its own local space, same seed every time so it keeps its look
        private void Rebuild()
        {
            List<CrystalPiece> pieces = Crystals.Fan(null, Vector3.zero, Vector3.up, Height, Counts[_level], new System.Random(_seed));
            if (_crystal.sharedMesh != null) Destroy(_crystal.sharedMesh);
            _crystal.sharedMesh = Crystals.CrystalMesh(pieces);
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
