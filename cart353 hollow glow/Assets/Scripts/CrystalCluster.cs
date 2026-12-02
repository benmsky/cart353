using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HollowGlow
{
    // one crystal in a cluster, kept so the cluster can be rebuilt as stumps
    public struct CrystalPiece
    {
        public Vector3 Root;
        public Vector3 Grow;
        public float Length;
        public float Radius;
        public float Phase;
        public float Spin;     // turn around its own axis
        public float Shoulder; // where the sides end and the point starts
    }

    // one minable crystal cluster. hit it with the pickaxe: chips fly off, last hit shatters it
    public class CrystalCluster : MonoBehaviour
    {
        public Vector3 Root;   // where it grows out of the rock
        public Vector3 Normal; // which way it grows
        public float Size;     // length of the biggest crystal
        public Light Glow;     // its light, if it got one
        public Color Colour;
        public Material DustMaterial; // sparkle dust, null in halls
        public List<CrystalPiece> Pieces;

        private int _hits;
        private bool _broken;

        public bool Broken => _broken;
        private System.Random _rng;

        // small hall ones (under 1m) break in one, grotto ones take 5-8 depending on size
        private int HitsNeeded => Size < 1f ? 1 : Mathf.Clamp(3 + Mathf.RoundToInt(Size * 2f), 3, 8);

        public void Hit(Vector3 point, Vector3 swing)
        {
            _rng ??= new System.Random(GetInstanceID());
            if (_broken)
            {
                // just tapping stumps
                Noise.Make(point, 0.5f);
                Sfx.Tap(point);
                return;
            }
            _hits++;
            if (_hits >= HitsNeeded)
            {
                Shatter(point, swing);
                return;
            }
            Noise.Make(point, 0.8f);
            Sfx.Chip(point);
            // a few chips + a shake
            for (int i = 0; i < 4; i++) SpawnShard(point - swing * 0.1f, -swing, Mathf.Lerp(0.05f, 0.12f, (float)_rng.NextDouble()), 2.5f);
            Dust(point, 15);
            StartCoroutine(Shake());
            if (Glow != null) StartCoroutine(Flare(Glow.intensity, 1.6f, Glow.intensity, 0.3f));
        }

        // bursts into shards, leaves stumps behind
        private void Shatter(Vector3 point, Vector3 swing)
        {
            _broken = true;
            Noise.Make(point, 1f);
            Sfx.Shatter(point);
            // shards go straight into your inventory, bigger clusters give more
            Inventory.Instance?.Add(Item.Shard, Mathf.Clamp(Pieces.Count / 3, 2, 8));
            int count = Mathf.Min(Pieces.Count, 30);
            for (int i = 0; i < count; i++)
            {
                CrystalPiece piece = Pieces[i];
                // a chunk of the crystal from somewhere along it, flying off mostly the way it grew
                Vector3 from = piece.Root + piece.Grow * piece.Length * Mathf.Lerp(0.35f, 0.8f, (float)_rng.NextDouble());
                Vector3 push = (piece.Grow + (from - point).normalized * 0.6f + swing * 0.4f).normalized;
                SpawnShard(from, push, Mathf.Clamp(piece.Length * Mathf.Lerp(0.25f, 0.5f, (float)_rng.NextDouble()), 0.06f, 0.6f), 3.5f,
                    piece.Grow);
            }
            Dust(point, 60);

            Mesh stumps = Crystals.StumpMesh(Pieces, _rng);
            var filter = GetComponent<MeshFilter>();
            Destroy(filter.sharedMesh);
            filter.sharedMesh = stumps;
            GetComponent<MeshCollider>().sharedMesh = stumps;
            // a shoot pokes up out of the stumps, water it to grow a flower (not off ceilings, it'd hang upside down)
            if (Normal.y > -0.2f) CaveFlower.Plant(transform, Surface(), Normal, _rng);
            // flash then settle to a faint glow from the stumps
            if (Glow != null) StartCoroutine(Flare(Glow.intensity, 2.5f, Glow.intensity * 0.2f, 1.2f));
        }

        // the visible ground where the crystal stood: the rock mound/rubble built over the rock, not the rock under it
        private Vector3 Surface()
        {
            Vector3 from = Root + Normal * (Size * 0.6f + 0.6f);
            float best = float.MaxValue;
            Vector3 point = Root;
            Collider own = GetComponent<Collider>();
            foreach (RaycastHit hit in Physics.RaycastAll(from, -Normal, Size * 0.6f + 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                // skip our own stumps, the flower grows from between them
                if (hit.collider == own || hit.distance >= best) continue;
                best = hit.distance;
                point = hit.point;
            }
            return point;
        }

        private void SpawnShard(Vector3 position, Vector3 push, float length, float speed, Vector3? along = null)
        {
            var meshRenderer = GetComponent<MeshRenderer>();
            Vector3 velocity = (push + Random3() * 0.5f + Vector3.up * 0.6f).normalized * speed * Mathf.Lerp(0.6f, 1.2f, (float)_rng.NextDouble());
            Quaternion turn = Quaternion.FromToRotation(Vector3.up, along ?? Random3());
            Shard.Spawn(position, turn, Crystals.ShardMesh(length, length * Mathf.Lerp(0.15f, 0.22f, (float)_rng.NextDouble()), _rng),
                meshRenderer.sharedMaterial, velocity, Random3() * 12f);
        }

        // quick sparkle burst
        private void Dust(Vector3 point, int amount)
        {
            if (DustMaterial == null) return;
            var dust = new GameObject("Crystal Dust").AddComponent<ParticleSystem>();
            dust.transform.position = point;
            dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = dust.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.09f);
            main.startColor = Color.Lerp(Colour, Color.white, 0.4f);
            main.gravityModifier = 0.35f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            ParticleSystem.EmissionModule emission = dust.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)amount) });
            ParticleSystem.ShapeModule shape = dust.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.1f;
            ParticleSystem.ColorOverLifetimeModule fade = dust.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            dust.GetComponent<ParticleSystemRenderer>().sharedMaterial = DustMaterial;
            dust.Play();
        }

        private IEnumerator Shake()
        {
            Vector3 home = transform.position;
            for (float t = 0; t < 0.15f; t += Time.deltaTime)
            {
                transform.position = home + Random3() * 0.02f * (1f - t / 0.15f);
                yield return null;
            }
            transform.position = home;
        }

        // light jumps up, then eases to where it ends up
        private IEnumerator Flare(float from, float boost, float to, float time)
        {
            for (float t = 0; t < time && Glow != null; t += Time.deltaTime)
            {
                float k = t / time;
                Glow.intensity = Mathf.Lerp(from * boost, to, k * k * (3f - 2f * k));
                yield return null;
            }
            if (Glow != null) Glow.intensity = to;
        }

        private Vector3 Random3()
        {
            float z = Mathf.Lerp(-1f, 1f, (float)_rng.NextDouble());
            float angle = (float)_rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(1f - z * z);
            return new Vector3(Mathf.Cos(angle) * r, z, Mathf.Sin(angle) * r);
        }
    }
}
