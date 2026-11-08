using UnityEngine;
using UnityEngine.InputSystem;

namespace HollowGlow
{
    // Builds the cave in code, one section at a time, following the pitch:
    // 1. random points trace the floor of each section, joined into one smooth curve
    // 2. a tube wrapped around the curve, roughed up with noise into rock
    // 3. the tube swells into the main cave, then narrows into a hall leading out of it
    // 4. stepping into a hall builds the next chamber at its far end, with a new hall out of that
    // A new seed every play means a new layout. Press R in play mode to regenerate.
    public class CaveGenerator : MonoBehaviour
    {
        [Header("Layout")]
        [SerializeField] private bool _randomSeed = true;
        [SerializeField] private int _seed = 353;

        [Header("Main cave")]
        [SerializeField] private float _mainLength = 36f;
        [SerializeField] private Vector2 _mainSize = new Vector2(8f, 6f);
        [SerializeField, Range(0, 80)] private float _mainTurn = 25f;

        [Header("Halls")]
        [SerializeField] private float _hallLength = 26f;
        [SerializeField] private Vector2 _hallSize = new Vector2(1.7f, 1.9f);
        [SerializeField, Range(0, 80)] private float _hallTurn = 35f;
        [SerializeField] private float _hallSlope = 1f;
        // How close to a hall's entrance the player gets before the next chamber is built.
        [SerializeField] private float _hallTriggerDistance = 4f;

        [Header("Chambers")]
        [SerializeField] private float _chamberLength = 30f;
        [SerializeField] private Vector2 _chamberSize = new Vector2(7f, 6f);
        [SerializeField, Range(0, 80)] private float _chamberTurn = 30f;

        [Header("Rock")]
        [SerializeField] private RockSettings _rock = new RockSettings();
        [SerializeField] private Material _rockMaterial;

        [Header("Player")]
        [SerializeField] private PlayerController _player;

        // Where the next section starts, and which way it heads.
        private System.Random _rng;
        private Vector3 _cursor;
        private Vector3 _direction;
        private float _heading;
        private float _turnSign;
        private float _uvDistance;

        // The newest hall, whose far end is still open, and the spot inside it that builds what's next.
        private Vector3 _hallTrigger;
        private bool _waitingAtHall;
        private int _hallCount;
        private int _chamberCount;

        private void Start()
        {
            Generate();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) Generate();

            if (_waitingAtHall && _player != null
                && Vector3.Distance(_player.transform.position, _hallTrigger) < _hallTriggerDistance)
                AddChamber();
        }

        [ContextMenu("Generate")]
        public void Generate()
        {
            int seed = _randomSeed ? Random.Range(int.MinValue, int.MaxValue) : _seed;
            _rng = new System.Random(seed);
            _rock.NoiseOffset = new Vector3((float)_rng.NextDouble(), (float)_rng.NextDouble(), (float)_rng.NextDouble()) * 1000f;
            _cursor = transform.position;
            _direction = Vector3.forward;
            _heading = 0;
            _turnSign = _rng.NextDouble() < 0.5 ? -1 : 1;
            _uvDistance = 0;
            _hallCount = 0;
            _chamberCount = 0;
            Clear();

            // The main cave pinches shut behind you for now; the valley opening comes later.
            CaveSection main = AddSection(4, _mainLength, _mainTurn, 0);
            main.StartSize = Vector2.one * 0.05f;
            main.PeakSize = _mainSize;
            main.EndSize = _hallSize;
            Spawn("Main Cave", main);

            AddHall();

            if (_player != null && Application.isPlaying) SpawnPlayer(main);
            Debug.Log($"Hollow Glow cave generated with seed {seed}");
        }

        // A narrow hall, open at the far end. Walking into it builds the chamber that end leads to.
        private void AddHall()
        {
            CaveSection hall = AddSection(4, _hallLength, _hallTurn, _hallSlope);
            hall.StartSize = hall.PeakSize = hall.EndSize = _hallSize;
            Spawn($"Hall {++_hallCount}", hall);
            _hallTrigger = hall.FloorAt(0.25f);
            _waitingAtHall = true;
        }

        private void AddChamber()
        {
            _waitingAtHall = false;
            CaveSection chamber = AddSection(4, _chamberLength, _chamberTurn, 0);
            chamber.StartSize = chamber.EndSize = _hallSize;
            chamber.PeakSize = _chamberSize;
            Spawn($"Chamber {++_chamberCount}", chamber);
            AddHall();
        }

        // Lays down the floor points for a section, starting where the last one ended.
        // Turns alternate left and right, so halls snake and you can't see far down them.
        private CaveSection AddSection(int steps, float length, float maxTurn, float maxSlope)
        {
            var section = new CaveSection();
            float step = length / steps;
            section.Points.Add(_cursor);
            _cursor += _direction * step;
            section.Points.Add(_cursor);
            for (int i = 1; i < steps; i++)
            {
                _turnSign = -_turnSign;
                _heading += _turnSign * Lerp(0.4f, 1f, _rng.NextDouble()) * maxTurn;
                Vector3 direction = Quaternion.Euler(0, _heading, 0) * Vector3.forward;
                _cursor += direction * step + Vector3.up * Lerp(-maxSlope, maxSlope, _rng.NextDouble());
                section.Points.Add(_cursor);
            }
            _direction = section.EndDirection;
            return section;
        }

        private GameObject Spawn(string name, CaveSection section)
        {
            // Section meshes are built in world space, so the object sits at the world origin.
            var piece = new GameObject(name);
            piece.transform.SetParent(transform, true);
            Mesh mesh = section.BuildMesh(_rock, ref _uvDistance);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            piece.AddComponent<MeshRenderer>().sharedMaterial = _rockMaterial;
            piece.AddComponent<MeshCollider>().sharedMesh = mesh;
            return piece;
        }

        private void Clear()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                GameObject child = transform.GetChild(i).gameObject;
                // Switched off first so its collider is gone before the new cave is probed.
                child.SetActive(false);
                if (child.TryGetComponent(out MeshFilter filter)) DestroyNow(filter.sharedMesh);
                DestroyNow(child);
            }
        }

        private static void DestroyNow(Object target)
        {
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        // Stand the player on the floor in the middle of the main cave, facing toward the hall.
        private void SpawnPlayer(CaveSection main)
        {
            Physics.SyncTransforms();
            Vector3 centre = main.FloorAt(0.5f);
            Vector3 ahead = main.FloorAt(0.7f) - centre;
            ahead.y = 0;
            Vector3 start = centre + Vector3.up * 2f;
            if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, 5f))
                start = hit.point + Vector3.up * 0.1f;
            _player.Teleport(start, Quaternion.LookRotation(ahead.normalized, Vector3.up));
        }

        private static float Lerp(float a, float b, double t) => Mathf.Lerp(a, b, (float)t);
    }
}
