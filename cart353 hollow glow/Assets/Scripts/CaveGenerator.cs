using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // One kind of chamber the cave can pick when it grows.
    [System.Serializable]
    public class ChamberTemplate
    {
        public string Name = "Chamber";
        public float Length = 30f;
        // Half-width and half-height of the rock at its widest.
        public Vector2 Size = new Vector2(7f, 6f);
        [Range(0, 80)] public float Turn = 30f;
        // 0 keeps the roof closed; higher opens it further down the walls to the sky.
        [Range(0, 1)] public float SkyOpening;
        // How many glow-worms hang from the ceiling.
        public int GlowWorms;
        // How many crystal clusters grow from the rock.
        public int Crystals;
        // How often this room comes up, compared with the others.
        public float Weight = 1f;
        // The faint glow near the end of the hall leading here, hinting at what's coming.
        public Color Hint = new Color(1f, 0.75f, 0.5f);
    }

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
        [SerializeField] private Vector2 _mainSize = new Vector2(8f, 9f);
        [SerializeField, Range(0, 80)] private float _mainTurn = 25f;
        // The main cave opens to the sky, so the player starts out knowing they're just below the surface.
        [SerializeField, Range(0, 1)] private float _mainSkyOpening = 0.7f;

        [Header("Halls")]
        [SerializeField] private float _hallLength = 26f;
        [SerializeField] private Vector2 _hallSize = new Vector2(1.7f, 1.9f);
        [SerializeField, Range(0, 80)] private float _hallTurn = 35f;
        [SerializeField] private float _hallSlope = 1f;
        // How close to a hall's entrance the player gets before the next chamber is built.
        [SerializeField] private float _hallTriggerDistance = 4f;
        // Inside a hall the darkness closes in, so the next room is built where nobody can see it.
        [SerializeField] private float _hallFogDensity = 0.17f;
        // How quickly the darkness closes in and lifts again, per second.
        [SerializeField] private float _fogResponse = 2.5f;

        [Header("Chambers")]
        [SerializeField] private ChamberTemplate[] _chambers =
        {
            // Plain rooms turn up now and then, as breathers between the showpieces.
            new ChamberTemplate { Weight = 0.5f },
            new ChamberTemplate { Name = "Glow-worm Hall", Length = 34f, Size = new Vector2(6f, 9f), GlowWorms = 320,
                Hint = new Color(0.3f, 1f, 0.85f) },
            new ChamberTemplate { Name = "Crystal Grotto", Length = 32f, Size = new Vector2(7f, 8f), Crystals = 40,
                Hint = new Color(0.7f, 0.4f, 1f) },
        };

        [Header("Crystals and roots")]
        [SerializeField] private Material _crystalMaterial;
        [SerializeField] private Material _rootMaterial;

        [Header("Variety")]
        // Each chamber stretches its template's size and length by up to this share either way.
        [SerializeField, Range(0, 0.6f)] private float _sizeVariation = 0.3f;
        [SerializeField, Range(0, 0.6f)] private float _lengthVariation = 0.3f;
        // Each room rolls its rock character from these ranges: wall bump strength, crevice depth
        // and alcove depth in metres. Halls get gentler crevices and no alcoves.
        [SerializeField] private Vector2 _roughnessRange = new Vector2(0.6f, 1.8f);
        [SerializeField] private Vector2 _creviceRange = new Vector2(0.4f, 2f);
        [SerializeField] private Vector2 _alcoveRange = new Vector2(0f, 2.2f);
        [SerializeField] private Vector2 _hallCreviceRange = new Vector2(0.15f, 0.6f);

        [Header("Rock formations")]
        [SerializeField] private FormationSettings _formations = new FormationSettings();
        // Models from the Cave Rocks pack, filled in by Hollow Glow > Rebuild Cave Scene.
        [SerializeField] private RockKit _rockKit = new RockKit();
        [SerializeField] private Material _waterMaterial;
        [SerializeField] private Material _dropletMaterial;

        [Header("Grass")]
        [SerializeField] private Material _grassMaterial;
        [SerializeField] private int _mainCaveGrass = 7000;
        [SerializeField] private Material _petalMaterial;
        [SerializeField] private int _mainCaveFerns = 22;
        [SerializeField] private int _mainCaveFlowerPatches = 12;

        [Header("Lantern")]
        [SerializeField] private Material _lanternMetal;
        [SerializeField] private Material _lanternFlame;

        [Header("Glow-worms")]
        [SerializeField] private Material _glowWormMaterial;
        [SerializeField] private Material _glowMoteMaterial;
        [SerializeField] private Color _glowWormLight = new Color(0.3f, 1f, 0.85f);

        [Header("Sunlight")]
        [SerializeField] private Color _sunColor = new Color(1f, 0.62f, 0.3f);
        [SerializeField] private float _sunIntensity = 3000f;
        [SerializeField] private float _sunHeight = 15f;
        // Degrees above the horizon: low for a late-afternoon slant, high enough to reach the floor.
        [SerializeField, Range(35, 90)] private float _sunElevation = 52f;
        [SerializeField] private Color _skyFillColor = new Color(0.55f, 0.72f, 1f);
        [SerializeField] private float _skyFillIntensity = 900f;
        // Soft light from all around while the player is in the sunlit main cave, as if the open sky were
        // bouncing off every wall. It fades out a few metres into the first hall, back to the caves' darkness.
        [SerializeField] private Color _daylightAmbient = new Color(0.34f, 0.33f, 0.36f);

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

        // The newest hall, still pinched shut at its far end, and the spot inside it that opens it up.
        private CaveSection _hall;
        private GameObject _hallPiece;
        private float _hallUvStart;
        private Vector3 _hallTrigger;
        private bool _waitingAtHall;
        private int _hallCount;
        private int _chamberCount;
        private int _lastTemplate = -1;
        // The room the newest hall leads to, chosen when the hall is built so the hall can hint at it.
        private int _nextTemplate;

        // Points along every hall, for working out how deep inside one the player is.
        private const int HallSamples = 24;
        private readonly List<Vector3[]> _hallPaths = new List<Vector3[]>();
        private float _roomFogDensity;
        // Points along the main cave, for working out how close to the daylight the player is.
        private Vector3[] _mainPath = new Vector3[0];
        private Color _caveAmbient;
        private bool _caveAmbientKnown;

        private static readonly int SunDirection = Shader.PropertyToID("_SunDirection");
        private Material _skyAsset;

        private void Awake()
        {
            _skyAsset = RenderSettings.skybox;
            _roomFogDensity = RenderSettings.fogDensity;
            _caveAmbient = RenderSettings.ambientLight;
            _caveAmbientKnown = true;
        }

        private void OnDestroy()
        {
            RenderSettings.fogDensity = _roomFogDensity;
            if (_caveAmbientKnown) RenderSettings.ambientLight = _caveAmbient;
        }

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

            if (_player != null)
            {
                // Unity recompiling mid-play wipes private fields; fall back to whatever the fog is now.
                if (_roomFogDensity <= 0) _roomFogDensity = RenderSettings.fogDensity;
                float target = Mathf.Lerp(_roomFogDensity, _hallFogDensity, HallDepth(_player.transform.position));
                float ease = 1f - Mathf.Exp(-_fogResponse * Time.deltaTime);
                RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, target, ease);

                if (!_caveAmbientKnown)
                {
                    _caveAmbient = RenderSettings.ambientLight;
                    _caveAmbientKnown = true;
                }
                Color ambient = Color.Lerp(_caveAmbient, _daylightAmbient, Daylight(_player.transform.position));
                RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, ambient, ease);
            }
        }

        // 1 anywhere in the main cave, fading to 0 between about 4 and 14 metres past its edge.
        private float Daylight(Vector3 position)
        {
            float nearest = float.MaxValue;
            foreach (Vector3 point in _mainPath) nearest = Mathf.Min(nearest, Vector3.Distance(position, point));
            return 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(_mainSize.x * 0.5f + 4f, _mainSize.x * 0.5f + 14f, nearest));
        }

        // 0 out in a room, rising to 1 a few metres into a hall and falling back to 0 at its far end,
        // so the darkness thickens as you go in and lifts as you come out.
        private float HallDepth(Vector3 position)
        {
            float nearest = Mathf.Max(_hallSize.x, _hallSize.y) * 2.5f;
            float depth = 0;
            foreach (Vector3[] path in _hallPaths)
            {
                for (int i = 0; i < path.Length; i++)
                {
                    float distance = Vector3.Distance(position, path[i]);
                    if (distance >= nearest) continue;
                    nearest = distance;
                    float t = (float)i / (path.Length - 1);
                    depth = Mathf.SmoothStep(0, 1, Mathf.Min(t, 1 - t) / 0.2f);
                }
            }
            return depth;
        }

        // The scene setup hands over the rock pack this way, since a nested list is fiddly to fill field by field.
        public void UseRockKit(RockKit kit)
        {
            _rockKit = kit;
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
            _lastTemplate = -1;
            _hallPaths.Clear();
            Clear();

            // The main cave pinches shut behind you for now; the valley opening comes later.
            CaveSection main = AddSection(4, _mainLength, _mainTurn, 0);
            main.StartSize = Vector2.one * 0.05f;
            main.PeakSize = _mainSize;
            main.EndSize = _hallSize;
            main.SkyOpening = _mainSkyOpening;
            main.GrassyFloor = true;
            // Moss grows only where the sun reaches.
            main.MossyWalls = true;
            RollCharacter(main);
            GameObject mainPiece = Spawn("Main Cave", main);
            _mainPath = new Vector3[HallSamples];
            for (int i = 0; i < HallSamples; i++) _mainPath[i] = main.FloorAt((float)i / (HallSamples - 1));
            if (_mainSkyOpening > 0) AddSunlight(mainPiece.transform, main);
            // Nothing grows where the player appears.
            DressRoom(mainPiece.transform, main, main.FloorAt(0.5f), _mainCaveGrass);

            AddHall();

            if (_player != null && Application.isPlaying)
            {
                SpawnPlayer(main);
                // A lantern waits where the daylight ends, unless the player is already carrying one.
                if (!Lantern.Carried) PlaceLantern(mainPiece.transform, main);
            }
            Debug.Log($"Hollow Glow cave generated with seed {seed}");
        }

        // A narrow hall that narrows to a dead end, so there's never an open end to see out of.
        // Walking into it opens the end and builds the chamber it leads to.
        private void AddHall()
        {
            _hall = AddSection(4, _hallLength, _hallTurn, _hallSlope);
            _hall.StartSize = _hall.PeakSize = _hallSize;
            _hall.EndSize = Vector2.one * 0.05f;
            _hall.Blend = 0.2f;
            _hall.CreviceDepth = Roll(_hallCreviceRange);
            _hallUvStart = _uvDistance;
            _hallPiece = Spawn($"Hall {++_hallCount}", _hall);
            _hallTrigger = _hall.FloorAt(0.25f);
            _waitingAtHall = true;
            _nextTemplate = PickTemplate(_lastTemplate);
            DressHall(_hallPiece.transform, _hall, _chambers[_nextTemplate]);

            var path = new Vector3[HallSamples];
            for (int i = 0; i < HallSamples; i++) path[i] = _hall.FloorAt((float)i / (HallSamples - 1));
            _hallPaths.Add(path);
        }

        // Halls get a little character of their own: roots, a few glow-worms or crystals breaking through.
        // A faint glow near the far end, in the colour of the room it leads to, hints at what's coming.
        private void DressHall(Transform parent, CaveSection hall, ChamberTemplate next)
        {
            double roll = _rng.NextDouble();
            if (roll < 0.3)
                Roots.Build(parent, hall, _rng.Next(6, 16), _rock.FloorLevel, _rootMaterial, _rng);
            else if (roll < 0.55)
                GlowWorms.Build(parent, hall, _rng.Next(15, 35), _rock.FloorLevel, _glowWormMaterial, null, _glowWormLight, _rng,
                    maxLength: 0.6f, roomEffects: false);
            else if (roll < 0.75)
                Crystals.Build(parent, hall, _rng.Next(2, 5), 0.7f, _rock.FloorLevel, _crystalMaterial, null, next.Hint, false, _rng);

            var hint = new GameObject("Hint Light").AddComponent<Light>();
            hint.transform.SetParent(parent, false);
            hint.transform.position = hall.FloorAt(0.75f) + Vector3.up * 1.6f;
            hint.type = LightType.Point;
            hint.color = next.Hint;
            hint.intensity = 1.2f;
            hint.range = 4f;
            hint.shadows = LightShadows.None;
        }

        // A random room type by weight, never the same one as the room just before.
        private int PickTemplate(int avoid)
        {
            float total = 0;
            for (int i = 0; i < _chambers.Length; i++)
                if (i != avoid || _chambers.Length == 1) total += _chambers[i].Weight;
            float roll = (float)_rng.NextDouble() * total;
            int pick = 0;
            for (int i = 0; i < _chambers.Length; i++)
            {
                if (i == avoid && _chambers.Length > 1) continue;
                pick = i;
                roll -= _chambers[i].Weight;
                if (roll <= 0) break;
            }
            return pick;
        }

        // Builds the room the newest hall was already pointing to.
        private void AddChamber()
        {
            _waitingAtHall = false;
            _hall.EndSize = _hallSize;
            _uvDistance = _hallUvStart;
            SetMesh(_hallPiece, _hall.BuildMesh(_rock, ref _uvDistance));

            _lastTemplate = _nextTemplate;
            ChamberTemplate template = _chambers[_nextTemplate];

            CaveSection chamber = AddSection(4, template.Length * Vary(_lengthVariation), template.Turn, 0);
            chamber.StartSize = chamber.EndSize = _hallSize;
            chamber.PeakSize = new Vector2(template.Size.x * Vary(_sizeVariation), template.Size.y * Vary(_sizeVariation));
            chamber.SkyOpening = template.SkyOpening;
            RollCharacter(chamber);
            GameObject piece = Spawn($"Chamber {++_chamberCount} - {template.Name}", chamber);
            if (template.SkyOpening > 0) AddSunlight(piece.transform, chamber);
            // Formations first, so glow-worms can hang from the tips of stalactites too.
            DressRoom(piece.transform, chamber);
            if (template.GlowWorms > 0)
                GlowWorms.Build(piece.transform, chamber, template.GlowWorms, _rock.FloorLevel, _glowWormMaterial, _glowMoteMaterial,
                    _glowWormLight, _rng);
            if (template.Crystals > 0)
                Crystals.Build(piece.transform, chamber, template.Crystals, 2.4f, _rock.FloorLevel, _crystalMaterial, _glowMoteMaterial,
                    template.Hint, true, _rng);
            AddHall();
        }

        // Pools of water, then rocks on the floor that's left, then grass around both.
        private void DressRoom(Transform parent, CaveSection room, Vector3? keepClear = null, int grass = 0)
        {
            // Pools first: they dig into the floor, and anything already standing there would be left floating.
            int pools = RockFormations.Roll(_formations.Pools, _rng);
            Pools.Build(parent, room, pools, _rock.FloorLevel, _waterMaterial, _dropletMaterial, _rng,
                out List<PoolLife.Surface> water, keepClear);
            RockFormations.Build(parent, room, _formations, _rockKit, _rock.FloorLevel, water, _rng, keepClear);
            if (grass > 0)
            {
                Grass.Build(parent, room, grass, _grassMaterial, water, _rng);
                Plants.Build(parent, room, _mainCaveFerns, _mainCaveFlowerPatches, _rock.FloorLevel, _grassMaterial, _petalMaterial,
                    water, _rng);
            }
        }

        // Warm late-day sun pours in through the roof opening at an angle, from a spotlight far off along the sun's
        // direction and aimed at the middle of the floor, and the sky's sun is moved to match. A wide,
        // soft blue light from straight above fills the shadows the way open sky does. Both cast shadows,
        // so the rock around the opening keeps the light out of everything else.
        private void AddSunlight(Transform parent, CaveSection chamber)
        {
            Vector3 floor = chamber.FloorAt(0.5f);
            float ceiling = chamber.CeilingAt(0.5f, _rock.FloorLevel);
            // The sun sits off one end of the room, so a low beam runs down the length of the roof opening
            // instead of hitting its sides.
            Vector3 along = chamber.FloorAt(0.7f) - chamber.FloorAt(0.3f);
            along.y = 0;
            along = along.normalized * (_rng.NextDouble() < 0.5 ? -1 : 1);
            float elevation = _sunElevation * Mathf.Deg2Rad;
            Vector3 towardSun = along * Mathf.Cos(elevation) + Vector3.up * Mathf.Sin(elevation);
            float distance = (ceiling + _sunHeight) / Mathf.Sin(_sunElevation * Mathf.Deg2Rad);

            AddSkyLight(parent, "Sunlight", floor + towardSun * distance, -towardSun,
                _sunColor, _sunIntensity, 90f, distance * 1.6f);
            AddSkyLight(parent, "Skylight", floor + Vector3.up * (ceiling + _sunHeight), Vector3.down,
                _skyFillColor, _skyFillIntensity, 150f, (ceiling + _sunHeight) * 1.6f);
            SetSkySun(towardSun);
        }

        private static void AddSkyLight(Transform parent, string name, Vector3 position, Vector3 direction,
            Color color, float intensity, float angle, float range)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            light.type = LightType.Spot;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = angle;
            light.shadows = LightShadows.Soft;
        }

        // While playing, the sky gets its own copy of the material, so moving its sun never touches the asset.
        private void SetSkySun(Vector3 towardSun)
        {
            Material sky = RenderSettings.skybox;
            if (sky == null || !sky.HasProperty(SunDirection)) return;
            if (Application.isPlaying && sky == _skyAsset)
            {
                sky = new Material(sky) { name = "Sky (playing)" };
                RenderSettings.skybox = sky;
            }
            sky.SetVector(SunDirection, towardSun);
        }

        // How this room's rock looks: smooth or jagged, cracked or not, with or without pockets.
        private void RollCharacter(CaveSection room)
        {
            room.Roughness = Roll(_roughnessRange);
            room.CreviceDepth = Roll(_creviceRange);
            room.AlcoveDepth = Roll(_alcoveRange);
        }

        private float Roll(Vector2 range) => Lerp(range.x, range.y, _rng.NextDouble());

        // A multiplier within the given share either side of 1.
        private float Vary(float share) => Lerp(1f - share, 1f + share, _rng.NextDouble());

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
            piece.AddComponent<MeshFilter>();
            var meshRenderer = piece.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _rockMaterial;
            // The faces point inward, so both sides must block light for the rock to stop the sun.
            meshRenderer.shadowCastingMode = ShadowCastingMode.TwoSided;
            piece.AddComponent<MeshCollider>();
            SetMesh(piece, section.BuildMesh(_rock, ref _uvDistance));
            return piece;
        }

        private static void SetMesh(GameObject piece, Mesh mesh)
        {
            var filter = piece.GetComponent<MeshFilter>();
            if (filter.sharedMesh != null) DestroyNow(filter.sharedMesh);
            filter.sharedMesh = mesh;
            piece.GetComponent<MeshCollider>().sharedMesh = mesh;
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

        // On the floor near the far end of the main cave, just before the first hall, a little to one side.
        private void PlaceLantern(Transform parent, CaveSection main)
        {
            Vector3 spot = main.FloorAt(0.86f);
            Vector3 ahead = main.FloorAt(0.88f) - main.FloorAt(0.84f);
            spot += Vector3.Cross(Vector3.up, ahead).normalized * 1.2f + Vector3.up * 2f;
            Physics.SyncTransforms();
            if (Physics.Raycast(spot, Vector3.down, out RaycastHit floor, 6f)) spot = floor.point;
            Lantern.Create(parent, spot, _lanternMetal, _lanternFlame, _player);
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
