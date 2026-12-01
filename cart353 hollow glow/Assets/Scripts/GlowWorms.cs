using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // glow worms on the ceiling, silk threads with glowing beads, brightest at the tip
    // clusters + loners, all one mesh, shader does sway + twinkle. motes below
    // placeholder until the real agent worms
    public static class GlowWorms
    {
        private const int BeadSides = 6;
        private const float ThreadGlow = 0.18f;
        private const float DropletGlow = 0.55f;

        // rooms get lights + motes, halls just a small patch
        public static GameObject Build(Transform parent, CaveSection chamber, int count, float floorLevel,
            Material material, Material moteMaterial, Color lightColor, System.Random rng,
            float maxLength = 1.8f, bool roomEffects = true)
        {
            Physics.SyncTransforms();
            var strands = new Strands();

            // clusters first, then loners
            int clusters = Mathf.Max(3, count / 30);
            var centres = new List<CeilingSpot>();
            for (int i = 0; i < clusters; i++)
                centres.Add(new CeilingSpot(Lerp(0.25f, 0.75f, rng.NextDouble()), Lerp(-0.55f, 0.55f, rng.NextDouble())));

            for (int i = 0; i < count; i++)
            {
                float t, across;
                if (rng.NextDouble() < 0.8)
                {
                    // spread around the cluster centre, thicker in the middle
                    CeilingSpot centre = centres[rng.Next(centres.Count)];
                    t = centre.Along + Gaussian(rng) * 0.04f;
                    across = centre.Across + Gaussian(rng) * 0.12f;
                }
                else
                {
                    t = Lerp(0.2f, 0.8f, rng.NextDouble());
                    across = Lerp(-0.65f, 0.65f, rng.NextDouble());
                }
                if (!FindRoof(chamber, Mathf.Clamp(t, 0.18f, 0.82f), across, floorLevel, out Vector3 roof)) continue;
                float length = Lerp(0.3f, maxLength, Mathf.Pow((float)rng.NextDouble(), 1.5f));
                strands.AddWorm(roof, length, (float)rng.NextDouble(), rng);
            }

            var worms = new GameObject("Glow Worms");
            worms.transform.SetParent(parent, false);
            worms.AddComponent<MeshFilter>().sharedMesh = strands.ToMesh();
            var meshRenderer = worms.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;

            // bloom can't light the rock so each cluster gets a light under it
            foreach (CeilingSpot centre in centres)
                if (FindRoof(chamber, centre.Along, centre.Across, floorLevel, out Vector3 roof))
                    AddGlow(worms.transform, "Cluster Light", roof + Vector3.down * 1.2f, lightColor,
                        roomEffects ? 7f : 3.5f, roomEffects ? 8f : 4.5f);
            if (!roomEffects) return worms;

            // plus softer room lights. no shadows so keep range inside the room or it leaks
            for (int i = 0; i < 3; i++)
            {
                float t = 0.3f + i * 0.2f;
                float ceiling = chamber.CeilingAt(t, floorLevel);
                AddGlow(worms.transform, "Worm Light", chamber.FloorAt(t) + Vector3.up * ceiling * 0.5f,
                    Color.Lerp(Color.white, lightColor, 0.55f), 4f, Mathf.Max(chamber.SizeAt(t).x, ceiling * 0.5f) * 1.1f);
            }

            if (moteMaterial != null) AddMotes(worms.transform, chamber, floorLevel, moteMaterial, lightColor);
            return worms;
        }

        // shadowless point light helper
        public static Light AddGlow(Transform parent, string name, Vector3 position, Color colour, float intensity, float range)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.position = position;
            light.type = LightType.Point;
            light.color = colour;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }

        // roof above a spot (along, across)
        private static bool FindRoof(CaveSection chamber, float t, float across, float floorLevel, out Vector3 roof)
        {
            Vector3 floor = chamber.FloorAt(t);
            Vector3 ahead = chamber.FloorAt(t + 0.01f) - chamber.FloorAt(t - 0.01f);
            Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
            Vector3 start = floor + Vector3.up * 2f + right * Mathf.Clamp(across, -0.7f, 0.7f) * chamber.SizeAt(t).x;
            bool hit = Physics.Raycast(start, Vector3.up, out RaycastHit ceiling, chamber.CeilingAt(t, floorLevel) * 2f);
            roof = ceiling.point;
            return hit;
        }

        // motes drifting up, a few carry tiny lights
        public static void AddMotes(Transform parent, CaveSection chamber, float floorLevel, Material material, Color colour)
        {
            Vector3 middle = chamber.FloorAt(0.5f);
            Vector3 ahead = chamber.FloorAt(0.8f) - chamber.FloorAt(0.2f);
            float length = ahead.magnitude;
            float ceiling = chamber.CeilingAt(0.5f, floorLevel);

            var motes = new GameObject("Glow Motes");
            motes.transform.SetParent(parent, false);
            motes.transform.SetPositionAndRotation(middle + Vector3.up * ceiling * 0.4f,
                Quaternion.LookRotation(new Vector3(ahead.x, 0, ahead.z).normalized));
            var particles = motes.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = particles.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 11f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.1f);
            main.startColor = Color.Lerp(colour, Color.white, 0.2f);
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 16f;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(chamber.SizeAt(0.5f).x * 1.5f, ceiling * 0.7f, length * 0.9f);

            ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.03f, 0.12f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.15f;

            ParticleSystem.ColorOverLifetimeModule fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            // template light for the lights module, turned off itself
            Light template = AddGlow(motes.transform, "Mote Light", motes.transform.position, colour, 1.6f, 2.8f);
            template.enabled = false;
            ParticleSystem.LightsModule lights = particles.lights;
            lights.enabled = true;
            lights.light = template;
            lights.ratio = 0.12f;
            lights.maxLights = 10;
            lights.useParticleColor = true;
            lights.alphaAffectsIntensity = true;
            lights.sizeAffectsRange = false;

            var particleRenderer = motes.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = material;
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            particles.Play();
        }

        // ceiling point (along, across)
        private struct CeilingSpot
        {
            public float Along, Across;
            public CeilingSpot(float along, float across) { Along = along; Across = across; }
        }

        // all worms into one mesh. uv0.x = glow, uv1.x = phase, uv1.y = how far down
        private class Strands
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector2> _glow = new List<Vector2>();
            private readonly List<Vector2> _worm = new List<Vector2>();
            private readonly List<int> _triangles = new List<int>();

            public void AddWorm(Vector3 anchor, float length, float phase, System.Random rng)
            {
                Vector3 tip = anchor + Vector3.down * length;
                AddThread(anchor, tip, 0.006f, anchor.y, phase);
                // beads down the thread, then the bright tip
                int droplets = rng.Next(2, 6);
                for (int d = 1; d <= droplets; d++)
                {
                    float along = (d - Lerp(0.2f, 0.8f, rng.NextDouble())) / (droplets + 0.5f);
                    AddBead(Vector3.Lerp(anchor, tip, along), Lerp(0.012f, 0.022f, rng.NextDouble()), DropletGlow, anchor.y, phase);
                }
                AddBead(tip, Lerp(0.03f, 0.055f, rng.NextDouble()), 1f, anchor.y, phase);
            }

            // two crossed strips so the thread shows from any side
            private void AddThread(Vector3 top, Vector3 bottom, float width, float anchorY, float phase)
            {
                foreach (Vector3 side in new[] { Vector3.right, Vector3.forward })
                {
                    int first = _vertices.Count;
                    Add(top - side * width, ThreadGlow, anchorY, phase);
                    Add(top + side * width, ThreadGlow, anchorY, phase);
                    Add(bottom - side * width, ThreadGlow, anchorY, phase);
                    Add(bottom + side * width, ThreadGlow, anchorY, phase);
                    // both windings so it shows front and back
                    _triangles.AddRange(new[] { first, first + 2, first + 1, first + 1, first + 2, first + 3 });
                    _triangles.AddRange(new[] { first, first + 1, first + 2, first + 1, first + 3, first + 2 });
                }
            }

            // little low poly ball
            private void AddBead(Vector3 centre, float radius, float glow, float anchorY, float phase)
            {
                int top = _vertices.Count;
                Add(centre + Vector3.up * radius, glow, anchorY, phase);
                Add(centre + Vector3.down * radius, glow, anchorY, phase);
                for (int s = 0; s < BeadSides; s++)
                {
                    float angle = (float)s / BeadSides * Mathf.PI * 2f;
                    Add(centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius, glow, anchorY, phase);
                }
                for (int s = 0; s < BeadSides; s++)
                {
                    int a = top + 2 + s;
                    int b = top + 2 + (s + 1) % BeadSides;
                    _triangles.AddRange(new[] { top, b, a, top + 1, a, b });
                }
            }

            private void Add(Vector3 point, float glow, float anchorY, float phase)
            {
                _vertices.Add(point);
                _glow.Add(new Vector2(glow, 0));
                _worm.Add(new Vector2(phase, Mathf.Max(anchorY - point.y, 0)));
            }

            public Mesh ToMesh()
            {
                var mesh = new Mesh { name = "Glow Worms", indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(_vertices);
                mesh.SetUVs(0, _glow);
                mesh.SetUVs(1, _worm);
                mesh.SetTriangles(_triangles, 0);
                // pad bounds for the sway so it doesn't get culled
                mesh.RecalculateBounds();
                Bounds bounds = mesh.bounds;
                bounds.Expand(0.5f);
                mesh.bounds = bounds;
                return mesh;
            }
        }

        // bell curve random, mostly -2..2
        private static float Gaussian(System.Random rng)
        {
            double u = 1.0 - rng.NextDouble(), v = rng.NextDouble();
            return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u)) * System.Math.Cos(2.0 * System.Math.PI * v));
        }

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
