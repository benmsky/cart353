using System.Collections.Generic;
using UnityEngine;

namespace HollowGlow
{
    // footsteps every stride while you're on the ground, + a heavier one when you land from a jump
    // what's underfoot picks the sound: in a pool = water, grassy floor = grass, anything else = rock
    // grass = the 3 recordings as they are, played back to back (not tied to the stride)
    // water + rock = single steps cut out of longer recordings, one per stride
    public class Footsteps : MonoBehaviour
    {
        private enum Ground { Rock, Grass, Water }

        private static AudioClip[] _grass, _water, _rock;

        private CharacterController _body;
        private AudioSource _source;
        private Vector3 _last;
        private float _travelled;
        private bool _wasGrounded = true;
        private float _fallSpeed;
        private float _nextGrass; // grass clips wait for the last one to finish
        // the floor's vertex colours per piece of cave, for telling grass from rock (green channel = grassy ground)
        private readonly Dictionary<Collider, Footings> _floors = new Dictionary<Collider, Footings>();

        private void Start()
        {
            _body = GetComponent<CharacterController>();
            _last = transform.position;
            _source = gameObject.AddComponent<AudioSource>();
            _source.spatialBlend = 0f; // right under you
            LoadClips();
        }

        private static void LoadClips()
        {
            if (_grass == null || _grass.Length == 0 || _grass[0] == null)
            {
                var grass = new List<AudioClip>();
                for (int i = 1; i <= 3; i++)
                {
                    var clip = Resources.Load<AudioClip>("Audio/Footsteps/Grass" + i);
                    if (clip != null) grass.Add(clip);
                }
                _grass = grass.ToArray();
            }
            if (_water == null || _water.Length == 0 || _water[0] == null)
                _water = Sfx.CutSteps(Resources.Load<AudioClip>("Audio/Footsteps/Water"), 0.5f, 12).ToArray();
            if (_rock == null || _rock.Length == 0 || _rock[0] == null)
            {
                _rock = Sfx.CutSteps(Resources.Load<AudioClip>("Audio/Footsteps/Rock"), 0.45f, 14).ToArray();
                if (_rock.Length == 0) _rock = Sfx.RockSteps(); // backup if the recording's missing
            }
        }

        private void Update()
        {
            if (_body == null || Time.deltaTime <= 0) return;
            Vector3 moved = transform.position - _last;
            _last = transform.position;
            float falling = -moved.y / Time.deltaTime;
            moved.y = 0;
            float speed = moved.magnitude / Time.deltaTime;
            bool grounded = _body.isGrounded;

            // landing after a proper fall = one heavier step
            if (grounded && !_wasGrounded && _fallSpeed > 3.5f)
            {
                Step(0.65f);
                _travelled = 0;
            }
            _wasGrounded = grounded;
            _fallSpeed = grounded ? 0f : Mathf.Max(_fallSpeed, falling);
            if (!grounded || speed < 0.3f) return;

            // grass: each clip plays on its own, the next one starts once it's done (+ a tiny random gap)
            Ground ground = Underfoot();
            if (ground == Ground.Grass)
            {
                _travelled = 0;
                if (Time.time < _nextGrass || _grass == null || _grass.Length == 0) return;
                AudioClip clip = _grass[Random.Range(0, _grass.Length)];
                _source.pitch = Random.Range(0.92f, 1.08f);
                _source.PlayOneShot(clip, Mathf.Lerp(0.4f, 0.55f, Mathf.InverseLerp(2f, 6f, speed)));
                _nextGrass = Time.time + clip.length / _source.pitch + Random.Range(0.03f, 0.15f);
                return;
            }

            // rock/water: a step every stride, longer strides when sprinting
            _travelled += moved.magnitude;
            float stride = Mathf.Lerp(0.68f, 0.95f, Mathf.InverseLerp(3.5f, 6f, speed));
            if (ground != Ground.Grass) stride *= 4f; // rock + water: one sound every 4 steps
            if (_travelled < stride) return;
            _travelled = 0;
            Step(Mathf.Lerp(0.32f, 0.5f, Mathf.InverseLerp(2f, 6f, speed)));
        }

        private void Step(float volume)
        {
            Ground ground = Underfoot();
            AudioClip[] set = ground == Ground.Water ? _water : ground == Ground.Grass ? _grass : _rock;
            if (set == null || set.Length == 0) set = _rock;
            if (set == null || set.Length == 0) return;
            AudioClip clip = set[Random.Range(0, set.Length)];
            if (clip == null) return;
            _source.pitch = Random.Range(0.9f, 1.1f);
            _source.PlayOneShot(clip, volume * (ground == Ground.Water ? 1.1f : 1f));
        }

        private Ground Underfoot()
        {
            if (PoolLife.InWater(transform.position)) return Ground.Water;
            if (!Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 2f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
                return Ground.Rock;
            if (!_floors.TryGetValue(hit.collider, out Footings floor))
            {
                floor = new Footings(hit.collider);
                _floors[hit.collider] = floor;
                // forget cave pieces that got deleted
                if (_floors.Count > 20)
                {
                    var gone = new List<Collider>();
                    foreach (Collider key in _floors.Keys) if (key == null) gone.Add(key);
                    foreach (Collider key in gone) _floors.Remove(key);
                }
            }
            return floor.ColourAt(hit).g > 0.35f ? Ground.Grass : Ground.Rock;
        }
    }
}
