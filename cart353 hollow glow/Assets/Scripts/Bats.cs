using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // sleeping bats hanging upside down in clusters on a plain room's ceiling, chirping now and then
    // a crystal hitting near them (or hitting one) wakes the lot, they swarm out (boids) along the way you came
    // back to the sunlit cave and out the sky hole
    public static class Bats
    {
        private static Mesh _hanging, _body, _wingLeft, _wingRight;
        private static Material _material;

        public static BatColony Build(Transform parent, CaveSection room, System.Random rng)
        {
            Physics.SyncTransforms();
            Collider rock = parent.GetComponent<Collider>();
            if (rock == null) return null;

            var colony = new GameObject("Bats").AddComponent<BatColony>();
            colony.transform.SetParent(parent, false);
            var anchors = new List<Vector3>();
            int clusters = rng.Next(3, 7);
            for (int c = 0; c < clusters; c++)
            {
                // a spot on the ceiling: straight up from somewhere on the floor
                float t = Mathf.Lerp(0.25f, 0.75f, (float)rng.NextDouble());
                Vector3 ahead = room.FloorAt(t + 0.01f) - room.FloorAt(t - 0.01f);
                Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized;
                Vector3 centre = room.FloorAt(t) + right * Mathf.Lerp(-0.4f, 0.4f, (float)rng.NextDouble()) * room.SizeAt(t).x;
                int count = rng.Next(8, 17);
                for (int b = 0; b < count; b++)
                {
                    float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                    Vector3 spot = centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * Mathf.Sqrt((float)rng.NextDouble()) * 1.6f;
                    if (!rock.Raycast(new Ray(spot + Vector3.up, Vector3.up), out RaycastHit hit, 40f)) continue;
                    if (hit.normal.y > -0.4f) continue; // too steep to hang from
                    bool crowded = false;
                    foreach (Vector3 other in anchors) if ((other - hit.point).sqrMagnitude < 0.16f * 0.16f) crowded = true;
                    if (crowded) continue;
                    anchors.Add(hit.point);
                }
            }
            if (anchors.Count == 0)
            {
                Object.Destroy(colony.gameObject);
                return null;
            }
            colony.Setup(anchors, rng);
            return colony;
        }

        // see-through version of the bat material, alpha gets turned down to fade them out
        internal static Material FadeMaterial()
        {
            MakeMeshes();
            var fade = new Material(_material) { name = "Bat Fade" };
            fade.SetFloat("_Surface", 1f);
            fade.SetFloat("_Blend", 0f);
            fade.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            fade.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            fade.SetFloat("_ZWrite", 0f);
            fade.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            fade.renderQueue = (int)RenderQueue.Transparent;
            return fade;
        }

        // one bat: hanging version + flying version (body + 2 flapping wings), swaps on wake
        internal static Transform MakeBat(Transform parent, Vector3 anchor, float size, out Transform hanging, out Transform flying,
            out Transform wingLeft, out Transform wingRight)
        {
            MakeMeshes();
            var root = new GameObject("Bat").transform;
            root.SetParent(parent, false);
            root.position = anchor;
            root.localScale = Vector3.one * size;
            hanging = Part("Hanging", root, _hanging, Vector3.zero);
            flying = new GameObject("Flying").transform;
            flying.SetParent(root, false);
            Part("Body", flying, _body, Vector3.zero);
            wingLeft = Part("Wing L", flying, _wingLeft, new Vector3(0.015f, 0, 0.01f));
            wingRight = Part("Wing R", flying, _wingRight, new Vector3(-0.015f, 0, 0.01f));
            flying.gameObject.SetActive(false);
            // so thrown shards can hit them
            var collider = root.gameObject.AddComponent<SphereCollider>();
            collider.center = new Vector3(0, -0.1f, 0);
            collider.radius = 0.09f;
            return root;
        }

        private static Transform Part(string name, Transform parent, Mesh mesh, Vector3 position)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = part.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            return part.transform;
        }

        private static void MakeMeshes()
        {
            if (_hanging != null) return;

            // dark matte, both sides (wings are single sheets)
            _material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Bat" };
            _material.SetColor("_BaseColor", new Color(0.085f, 0.065f, 0.06f));
            _material.SetFloat("_Smoothness", 0.05f);
            _material.SetFloat("_Cull", (float)CullMode.Off);
            _material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            _material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");

            // hanging: wrapped up in its wings, wide at the shoulders, head + ears at the bottom, feet up to the rock
            _hanging = Lathe(new[]
            {
                new Vector2(-0.04f, 0.006f), new Vector2(-0.06f, 0.03f), new Vector2(-0.09f, 0.042f), new Vector2(-0.125f, 0.038f),
                new Vector2(-0.15f, 0.026f), new Vector2(-0.165f, 0.028f), new Vector2(-0.185f, 0.018f), new Vector2(-0.195f, 0f),
            }, true, extra: (v, t) =>
            {
                // feet: thin strip up to the ceiling
                Quad(v, t, new Vector3(-0.004f, 0f, 0), new Vector3(0.004f, 0f, 0), new Vector3(0.004f, -0.045f, 0), new Vector3(-0.004f, -0.045f, 0));
                // ears pointing down (it's upside down)
                Tri(v, t, new Vector3(-0.016f, -0.178f, 0), new Vector3(-0.004f, -0.182f, 0), new Vector3(-0.02f, -0.215f, 0.004f));
                Tri(v, t, new Vector3(0.016f, -0.178f, 0), new Vector3(0.004f, -0.182f, 0), new Vector3(0.02f, -0.215f, 0.004f));
            });

            // flying body along +z, head + ears at the front
            _body = Lathe(new[]
            {
                new Vector2(-0.07f, 0f), new Vector2(-0.05f, 0.018f), new Vector2(-0.01f, 0.028f), new Vector2(0.03f, 0.024f),
                new Vector2(0.05f, 0.02f), new Vector2(0.065f, 0.014f), new Vector2(0.08f, 0f),
            }, false, extra: (v, t) =>
            {
                Tri(v, t, new Vector3(-0.012f, 0.012f, 0.05f), new Vector3(-0.002f, 0.014f, 0.055f), new Vector3(-0.015f, 0.04f, 0.045f));
                Tri(v, t, new Vector3(0.012f, 0.012f, 0.05f), new Vector3(0.002f, 0.014f, 0.055f), new Vector3(0.015f, 0.04f, 0.045f));
            });

            // wing: membrane from the shoulder out to the tip, scalloped trailing edge
            Vector3[] wing =
            {
                new Vector3(0, 0, 0.02f), new Vector3(0.1f, 0.012f, 0.035f), new Vector3(0.21f, 0f, 0.005f), new Vector3(0.17f, 0, -0.05f),
                new Vector3(0.13f, 0, -0.035f), new Vector3(0.09f, 0, -0.06f), new Vector3(0.05f, 0, -0.045f), new Vector3(0.01f, 0, -0.05f),
            };
            _wingLeft = Fan(wing, 1f);
            _wingRight = Fan(wing, -1f);
        }

        // spins a side profile (x = along the axis, y = radius) around an axis. down = hanging along -y, else along +z
        private static Mesh Lathe(Vector2[] profile, bool down, System.Action<List<Vector3>, List<int>> extra)
        {
            const int sides = 8;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (Vector2 ring in profile)
                for (int s = 0; s < sides; s++)
                {
                    float a = (float)s / sides * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * ring.y, z = Mathf.Sin(a) * ring.y;
                    // a bit flatter front to back, bats aren't round
                    vertices.Add(down ? new Vector3(x, ring.x, z * 0.8f) : new Vector3(x, z * 0.8f, ring.x));
                }
            for (int r = 0; r < profile.Length - 1; r++)
                for (int s = 0; s < sides; s++)
                {
                    int a = r * sides + s, b = r * sides + (s + 1) % sides;
                    triangles.AddRange(new[] { a, b, a + sides, b, b + sides, a + sides });
                }
            extra?.Invoke(vertices, triangles);
            var mesh = new Mesh { name = "Bat Part" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh Fan(Vector3[] outline, float side)
        {
            var vertices = new List<Vector3>();
            foreach (Vector3 p in outline) vertices.Add(new Vector3(p.x * side, p.y, p.z));
            var triangles = new List<int>();
            for (int i = 1; i < outline.Length - 1; i++) triangles.AddRange(new[] { 0, i, i + 1 });
            var mesh = new Mesh { name = "Bat Wing" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Tri(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c)
        {
            int first = v.Count;
            v.Add(a);
            v.Add(b);
            v.Add(c);
            t.AddRange(new[] { first, first + 1, first + 2 });
        }

        private static void Quad(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Tri(v, t, a, b, c);
            Tri(v, t, a, c, d);
        }
    }

    // a shard landing in a bat wakes the colony
    public class BatTarget : MonoBehaviour, IShardTarget
    {
        public BatColony Colony;
        public void Pierced(ThrownShard shard, Vector3 point) => Colony.Wake(point);
    }

    // one roost of bats. asleep: sway + the odd chirp. awake: boids swarm along the route home
    public class BatColony : MonoBehaviour
    {
        private const float WakeRadius = 6f;   // how close a loud thing has to be to wake them
        private const float Speed = 7f;
        private const float Lifetime = 10f; // seconds after waking before they're gone for good
        private const float FadeTime = 1.5f;

        private enum State { Asleep, Flying, Gone }

        private class Bat
        {
            public Transform Root, Hanging, Flying, WingLeft, WingRight;
            public Vector3 Anchor, Position, Velocity;
            public State State;
            public float WakeAt = float.MaxValue;
            public float Phase, Flap;
            public int Waypoint;
        }

        private readonly List<Bat> _bats = new List<Bat>();
        private Vector3[] _route;
        private bool _awake;
        private float _nextChirp;
        private float _awakeTime;
        private AudioSource _swarm;
        private Material _fade;

        public void Setup(List<Vector3> anchors, System.Random rng)
        {
            foreach (Vector3 anchor in anchors)
            {
                var bat = new Bat { Anchor = anchor, Phase = (float)rng.NextDouble() * 100f, Flap = Mathf.Lerp(9f, 12f, (float)rng.NextDouble()) };
                float size = Mathf.Lerp(1.1f, 1.5f, (float)rng.NextDouble());
                bat.Root = Bats.MakeBat(transform, anchor, size, out bat.Hanging, out bat.Flying, out bat.WingLeft, out bat.WingRight);
                bat.Root.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
                bat.Root.gameObject.AddComponent<BatTarget>().Colony = this;
                _bats.Add(bat);
            }
            _nextChirp = Time.time + Random.Range(1f, 4f);
        }

        private void OnEnable() => Noise.Made += Heard;
        private void OnDisable() => Noise.Made -= Heard;

        // shards/pickaxe hitting near the roost
        private void Heard(Vector3 position, float loudness)
        {
            if (_awake || loudness < 0.3f) return;
            foreach (Bat bat in _bats)
                if ((bat.Anchor - position).sqrMagnitude < WakeRadius * WakeRadius)
                {
                    Wake(position);
                    return;
                }
        }

        // wake spreads out from where it hit, closest bats drop first
        public void Wake(Vector3 from)
        {
            if (_awake) return;
            _awake = true;
            _awakeTime = Time.time;
            // way home, worked out now so it follows whichever rooms still exist
            _route = CaveGenerator.Instance != null ? CaveGenerator.Instance.BatRoute(transform.parent) : null;
            if (_route == null || _route.Length == 0) _route = new[] { transform.position + Vector3.up * 30f };
            foreach (Bat bat in _bats)
                bat.WakeAt = Time.time + Vector3.Distance(bat.Anchor, from) * 0.08f + Random.Range(0f, 0.4f);
            StartCoroutine(ChirpBurst());

            // the swarm recording, from a random spot in it, following the flock
            var clip = Resources.Load<AudioClip>("Audio/BatSwarm");
            if (clip == null) return;
            _swarm = gameObject.AddComponent<AudioSource>();
            _swarm.clip = clip;
            _swarm.loop = true;
            _swarm.spatialBlend = 0.85f;
            _swarm.minDistance = 3f;
            _swarm.maxDistance = 40f;
            _swarm.rolloffMode = AudioRolloffMode.Linear;
            _swarm.volume = 0f;
            _swarm.time = Random.Range(0f, Mathf.Max(0f, clip.length - 30f));
            _swarm.Play();
        }

        private System.Collections.IEnumerator ChirpBurst()
        {
            for (int i = 0; i < 8; i++)
            {
                Bat bat = _bats[Random.Range(0, _bats.Count)];
                Sfx.Chirp(bat.State == State.Flying ? bat.Position : bat.Anchor, 0.5f);
                yield return new WaitForSeconds(Random.Range(0.05f, 0.18f));
            }
        }

        private void Update()
        {
            float now = Time.time;
            float dt = Time.deltaTime;
            if (dt <= 0) return;

            // asleep: the odd chirp from someone in the roost
            if (!_awake && now >= _nextChirp)
            {
                Bat bat = _bats[Random.Range(0, _bats.Count)];
                Sfx.Chirp(bat.Anchor, 0.22f);
                _nextChirp = now + Random.Range(2.5f, 7f);
            }

            // 10s after waking: fade the whole swarm + its sound out, then remove it all
            float fade = 1f;
            if (_awake)
            {
                fade = Mathf.Clamp01((_awakeTime + Lifetime - now) / FadeTime);
                if (fade < 1f) FadeOut(fade);
                if (fade <= 0f)
                {
                    Destroy(gameObject);
                    return;
                }
            }

            int flying = 0;
            Vector3 centre = Vector3.zero;
            foreach (Bat bat in _bats)
            {
                switch (bat.State)
                {
                    case State.Asleep:
                        // slow sway on its feet
                        bat.Root.rotation = Quaternion.Euler(Mathf.Sin(now * 0.7f + bat.Phase) * 4f, bat.Root.eulerAngles.y,
                            Mathf.Cos(now * 0.5f + bat.Phase) * 3f);
                        if (now >= bat.WakeAt) TakeOff(bat);
                        break;
                    case State.Flying:
                        Fly(bat, now, dt);
                        flying++;
                        centre += bat.Position;
                        break;
                }
            }

            // swarm sound sits in the middle of the flock, louder the more of them there are, fades as they leave
            if (_swarm != null)
            {
                float target = flying > 0 ? Mathf.Clamp01(flying / 10f) * 0.8f : 0f;
                _swarm.volume = Mathf.MoveTowards(_swarm.volume, target, dt * 0.8f);
                if (fade < 1f) _swarm.volume = Mathf.Min(_swarm.volume, target * fade);
                if (flying > 0) _swarm.transform.position = centre / flying;
                if (_awake && flying == 0 && now - _awakeTime > 3f && _swarm.volume <= 0f) Destroy(_swarm);
            }
        }

        // switches every bat to the see-through material (first time) and turns it down
        private void FadeOut(float fade)
        {
            if (_fade == null)
            {
                _fade = Bats.FadeMaterial();
                foreach (MeshRenderer part in GetComponentsInChildren<MeshRenderer>(true)) part.sharedMaterial = _fade;
            }
            Color colour = _fade.GetColor("_BaseColor");
            colour.a = fade;
            _fade.SetColor("_BaseColor", colour);
        }

        private void OnDestroy()
        {
            if (_fade != null) Destroy(_fade);
        }

        // drops off the ceiling and switches to the flying model
        private void TakeOff(Bat bat)
        {
            bat.State = State.Flying;
            // flying bats pass through everything (you, shards, each other)
            var collider = bat.Root.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            bat.Hanging.gameObject.SetActive(false);
            bat.Flying.gameObject.SetActive(true);
            bat.Position = bat.Anchor + Vector3.down * 0.2f;
            bat.Velocity = Vector3.down * 1.5f + Random.insideUnitSphere * 1.5f;
            // start at the nearest route point in this room so they don't fly to the far end first
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Mathf.Min(10, _route.Length); i++)
            {
                float d = (_route[i] - bat.Position).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            bat.Waypoint = Mathf.Min(best + 1, _route.Length - 1);
        }

        // boids: head for the next point on the route, keep apart, match neighbours, stick together, dodge walls, be a bit erratic
        private void Fly(Bat bat, float now, float dt)
        {
            Vector3 target = _route[bat.Waypoint];
            if ((target - bat.Position).sqrMagnitude < 2.5f * 2.5f)
            {
                bat.Waypoint++;
                if (bat.Waypoint >= _route.Length || now - _awakeTime > 90f)
                {
                    // out the sky hole
                    bat.State = State.Gone;
                    Destroy(bat.Root.gameObject);
                    return;
                }
                target = _route[bat.Waypoint];
            }

            Vector3 steer = ((target - bat.Position).normalized * Speed - bat.Velocity) * 2.2f;

            Vector3 away = Vector3.zero, heading = Vector3.zero, middle = Vector3.zero;
            int near = 0;
            foreach (Bat other in _bats)
            {
                if (other == bat || other.State != State.Flying) continue;
                Vector3 offset = bat.Position - other.Position;
                float d = offset.magnitude;
                if (d > 2.5f) continue;
                if (d < 0.7f && d > 0.001f) away += offset / (d * d);
                heading += other.Velocity;
                middle += other.Position;
                near++;
            }
            steer += away * 0.6f;
            if (near > 0) steer += (heading / near - bat.Velocity) * 0.6f + (middle / near - bat.Position) * 0.4f;

            // erratic bat flutter
            steer += new Vector3(Mathf.PerlinNoise(now * 2f, bat.Phase) - 0.5f, Mathf.PerlinNoise(bat.Phase, now * 2f) - 0.5f,
                Mathf.PerlinNoise(now * 2f + 7f, bat.Phase) - 0.5f) * 8f;

            // dodge walls ahead
            if (Physics.Raycast(bat.Position, bat.Velocity.normalized, out RaycastHit wall, 1.3f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && wall.collider.GetComponent<BatTarget>() == null)
                steer += wall.normal * 14f * (1f - wall.distance / 1.3f);

            bat.Velocity += steer * dt;
            float speed = Mathf.Clamp(bat.Velocity.magnitude, Speed * 0.5f, Speed * 1.3f);
            bat.Velocity = bat.Velocity.normalized * speed;
            bat.Position += bat.Velocity * dt;

            bat.Root.position = bat.Position;
            bat.Root.rotation = Quaternion.LookRotation(bat.Velocity, Vector3.up);
            float flap = Mathf.Sin(now * bat.Flap * Mathf.PI * 2f + bat.Phase) * 55f;
            bat.WingLeft.localRotation = Quaternion.Euler(0, 0, flap);
            bat.WingRight.localRotation = Quaternion.Euler(0, 0, -flap);
        }
    }
}
