using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace HollowGlow
{
    // one room type the cave can pick
    [System.Serializable]
    public class ChamberTemplate
    {
        public string Name = "Chamber";
        public float Length = 30f;
        // half width / half height at the widest
        public Vector2 Size = new Vector2(7f, 6f);
        [Range(0, 80)] public float Turn = 30f;
        // 0 = closed roof, higher = bigger sky hole
        [Range(0, 1)] public float SkyOpening;
        // glow worms on the ceiling
        public int GlowWorms;
        // crystal clusters
        public int Crystals;
        // how often this room shows up
        public float Weight = 1f;
        // glow at the end of the hall that hints what's next
        public Color Hint = new Color(1f, 0.75f, 0.5f);
    }

    // builds the cave one section at a time:
    // random floor points -> smooth curve -> noisy tube around it
    // main cave, then a hall, walking into a hall builds the next room
    // new seed every play, R regenerates
    public class CaveGenerator : MonoBehaviour
    {
        [Header("Layout")]
        [SerializeField] private bool _randomSeed = true;
        [SerializeField] private int _seed = 353;

        [Header("Main cave")]
        [SerializeField] private float _mainLength = 36f;
        [SerializeField] private Vector2 _mainSize = new Vector2(8f, 9f);
        // most rooms alive at once, counting the sunlit cave. older ones get deleted and the sunlit cave moves up behind them
        [SerializeField] private int _maxRooms = 4;
        [SerializeField, Range(0, 80)] private float _mainTurn = 25f;
        // main cave has the sky hole so you know you're just under the surface
        [SerializeField, Range(0, 1)] private float _mainSkyOpening = 0.7f;

        [Header("Halls")]
        [SerializeField] private float _hallLength = 26f;
        [SerializeField] private Vector2 _hallSize = new Vector2(1.7f, 1.9f);
        [SerializeField, Range(0, 80)] private float _hallTurn = 35f;
        [SerializeField] private float _hallSlope = 1f;
        // how close to the hall end before the next room builds
        [SerializeField] private float _hallTriggerDistance = 4f;
        // hall gets dark so you can't see the next room build
        [SerializeField] private float _hallFogDensity = 0.17f;
        // fog fade speed
        [SerializeField] private float _fogResponse = 2.5f;

        [Header("Chambers")]
        [SerializeField] private ChamberTemplate[] _chambers =
        {
            // plain rooms as breathers between the cool ones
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
        // how much rooms can vary in size/length
        [SerializeField, Range(0, 0.6f)] private float _sizeVariation = 0.3f;
        [SerializeField, Range(0, 0.6f)] private float _lengthVariation = 0.3f;
        // rock roughness ranges per room (bumps, crevices, alcoves). halls stay gentler
        [SerializeField] private Vector2 _roughnessRange = new Vector2(0.6f, 1.8f);
        [SerializeField] private Vector2 _creviceRange = new Vector2(0.4f, 2f);
        [SerializeField] private Vector2 _alcoveRange = new Vector2(0f, 2.2f);
        [SerializeField] private Vector2 _hallCreviceRange = new Vector2(0.15f, 0.6f);

        [Header("Rock formations")]
        [SerializeField] private FormationSettings _formations = new FormationSettings();
        // rock pack models, filled in by the rebuild menu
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
        // sun angle, low for that late afternoon look
        [SerializeField, Range(35, 90)] private float _sunElevation = 52f;
        [SerializeField] private Color _skyFillColor = new Color(0.55f, 0.72f, 1f);
        [SerializeField] private float _skyFillIntensity = 900f;
        // fake sky bounce light in the main cave, fades out into the first hall
        [SerializeField] private Color _daylightAmbient = new Color(0.34f, 0.33f, 0.36f);
        // night version of the spawn cave: every time it gets rebuilt it flips between day + night
        [SerializeField] private Color _moonColor = new Color(0.55f, 0.66f, 1f);
        [SerializeField] private float _moonStrength = 0.12f; // share of the sun's brightness
        [SerializeField] private Color _nightFillColor = new Color(0.22f, 0.32f, 0.7f);
        [SerializeField] private Color _nightAmbient = new Color(0.05f, 0.06f, 0.11f);

        [Header("Rock")]
        [SerializeField] private RockSettings _rock = new RockSettings();
        [SerializeField] private Material _rockMaterial;

        [Header("Player")]
        [SerializeField] private PlayerController _player;

        // where the next section starts + its direction
        private System.Random _rng;
        private Vector3 _cursor;
        private Vector3 _direction;
        private float _heading;
        private float _turnSign;
        private float _uvDistance;

        // newest hall (still closed off) and the trigger that opens it
        private CaveSection _hall;
        private GameObject _hallPiece;
        private float _hallUvStart;
        private Vector3 _hallTrigger;
        private bool _waitingAtHall;
        private int _hallCount;
        private int _chamberCount;
        private int _lastTemplate = -1;
        // next room type, picked early so the hall can hint at it
        private int _nextTemplate;

        // points along each hall for checking how deep in you are
        private const int HallSamples = 24;
        private readonly List<Vector3[]> _hallPaths = new List<Vector3[]>();
        private float _roomFogDensity;
        // points along the main cave for the daylight fade
        private Vector3[] _mainPath = new Vector3[0];
        private Vector3 _skyExit; // way out the sky hole, where bats leave

        // every cave piece that exists right now, in order: sunlit cave, hall, room, hall, room, ... newest hall
        private class Link
        {
            public GameObject Piece;
            public CaveSection Section;
            public bool Chamber;
            public Vector3[] Flight;   // line through the middle, halfway up. bats fly it backwards
            public Vector3[] HallPath; // halls only, for the hall darkness
            public bool Special;       // glow-worm hall / crystal grotto, gets the music
        }
        private readonly List<Link> _chain = new List<Link>();

        public static CaveGenerator Instance { get; private set; }
        private Color _caveAmbient;
        private bool _caveAmbientKnown;

        private static readonly int SunDirection = Shader.PropertyToID("_SunDirection");
        private Material _skyAsset;
        private CaveAmbience _ambience;
        private CaveMusic _music, _spawnMusic;
        private bool _night;

        private void Awake()
        {
            Instance = this;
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
                // recompiling mid play wipes fields, just use current fog
                if (_roomFogDensity <= 0) _roomFogDensity = RenderSettings.fogDensity;
                float target = Mathf.Lerp(_roomFogDensity, _hallFogDensity, HallDepth(_player.transform.position));
                float ease = 1f - Mathf.Exp(-_fogResponse * Time.deltaTime);
                RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, target, ease);

                if (!_caveAmbientKnown)
                {
                    _caveAmbient = RenderSettings.ambientLight;
                    _caveAmbientKnown = true;
                }
                float daylight = Daylight(_player.transform.position);
                Color ambient = Color.Lerp(_caveAmbient, _night ? _nightAmbient : _daylightAmbient, daylight);
                RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, ambient, ease);

                // cave sound fades in as the daylight fades out
                if (_ambience == null) _ambience = gameObject.AddComponent<CaveAmbience>();
                _ambience.Depth = 1f - daylight;

                // faint music while you're in a glow-worm or crystal room
                if (_music == null) _music = CaveMusic.Add(transform, "Audio/SpecialMusic", 0.12f);
                _music.Level = InSpecialRoom(_player.transform.position) ? 1f : 0f;
                // faint, softened music in the sunlit cave, fades out with the daylight
                if (_spawnMusic == null) _spawnMusic = CaveMusic.Add(transform, "Audio/SpawnMusic", 0.14f, 5000f);
                _spawnMusic.Level = daylight;
            }
        }

        // inside one of the glow-worm/crystal rooms? close to its middle line, within its width
        private bool InSpecialRoom(Vector3 position)
        {
            foreach (Link link in _chain)
            {
                if (!link.Special) continue;
                float reach = Mathf.Max(link.Section.PeakSize.x, link.Section.PeakSize.y);
                foreach (Vector3 point in link.Flight)
                    if ((point - position).sqrMagnitude < reach * reach) return true;
            }
            return false;
        }

        // 1 in the main cave, fades to 0 about 4-14m out
        private float Daylight(Vector3 position)
        {
            float nearest = float.MaxValue;
            foreach (Vector3 point in _mainPath) nearest = Mathf.Min(nearest, Vector3.Distance(position, point));
            return 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(_mainSize.x * 0.5f + 4f, _mainSize.x * 0.5f + 14f, nearest));
        }

        // 0 in rooms, 1 a few metres into a hall, back to 0 at the end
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

        // setup passes the rock pack in here, easier than filling it field by field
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
            _chain.Clear();
            _night = false; // always starts in the day
            Clear();

            CaveSection main = AddSection(4, _mainLength, _mainTurn, 0);
            GameObject mainPiece = BuildMain(main);

            AddHall();

            if (_player != null && Application.isPlaying)
            {
                SpawnPlayer(main);
                // lantern by the first hall unless you already have it
                PlaceGear(mainPiece.transform, main);
            }
            Debug.Log($"Hollow Glow cave generated with seed {seed}");
        }

        // the sunlit cave: closed off at its back end, sky hole, grass + plants. goes at the front of the chain
        private GameObject BuildMain(CaveSection main)
        {
            main.StartSize = Vector2.one * 0.05f;
            main.PeakSize = _mainSize;
            main.EndSize = _hallSize;
            main.SkyOpening = _mainSkyOpening;
            main.GrassyFloor = true;
            // moss only where the sun hits
            main.MossyWalls = true;
            RollCharacter(main);
            GameObject mainPiece = Spawn("Main Cave", main);
            _mainPath = new Vector3[HallSamples];
            for (int i = 0; i < HallSamples; i++) _mainPath[i] = main.FloorAt((float)i / (HallSamples - 1));
            _skyExit = main.FloorAt(0.5f) + Vector3.up * (main.CeilingAt(0.5f, _rock.FloorLevel) + 30f);
            if (_mainSkyOpening > 0) AddSunlight(mainPiece.transform, main);
            // keep the spawn clear
            // no water out here, you have to bring it from the caves
            DressRoom(mainPiece.transform, main, main.FloorAt(0.5f), _mainCaveGrass, allowPools: false);
            // the floor you can water to grow moss. rebuilt with the cave, so it starts fresh every time
            MossGarden.Create(mainPiece.transform, main, _glowWormMaterial, _glowWormLight);
            // bats only need the back half, they leave out the sky hole in the middle
            _chain.Insert(0, new Link { Piece = mainPiece, Section = main, Flight = FlightLine(main, 0.5f, 1f) });
            return mainPiece;
        }

        // over the room limit: delete the oldest room + the hall into it, then rebuild the sunlit cave
        // so it plugs onto the oldest hall that's left. happens rooms away from the player, in the dark
        private void TrimChain()
        {
            int chambers = 0;
            foreach (Link link in _chain) if (link.Chamber) chambers++;
            if (chambers <= _maxRooms - 1) return;
            while (chambers > _maxRooms - 1 && _chain.Count > 3)
            {
                // [0] sunlit cave, [1] hall into the oldest room, [2] oldest room
                RemoveLink(1);
                RemoveLink(1);
                chambers--;
            }

            // new sunlit cave ending exactly where the next hall starts, heading the same way, so they join up
            CaveSection next = _chain[1].Section;
            Vector3 end = next.Points[0];
            Vector3 direction = (next.Points[1] - next.Points[0]).normalized;
            RemoveLink(0);
            float uv = _uvDistance; // don't mess up the texture run of the halls ahead
            CaveSection main = SectionEndingAt(end, direction, 4, _mainLength, _mainTurn);
            // new spawn cave = day turns to night or night to day
            _night = !_night;
            GameObject mainPiece = BuildMain(main);
            _uvDistance = uv;
            // lantern + pickaxe come back if you lost them in a deleted room
            if (_player != null && Application.isPlaying) PlaceGear(mainPiece.transform, main);
        }

        private void RemoveLink(int index)
        {
            Link link = _chain[index];
            if (link.HallPath != null) _hallPaths.Remove(link.HallPath);
            if (link.Piece != null)
            {
                link.Piece.SetActive(false);
                if (link.Piece.TryGetComponent(out MeshFilter filter)) DestroyNow(filter.sharedMesh);
                DestroyNow(link.Piece);
            }
            _chain.RemoveAt(index);
        }

        // like AddSection but built backwards from where it has to end. last step points along `endDirection`
        // so whatever comes after carries straight on. doesn't touch the forward cursor
        private CaveSection SectionEndingAt(Vector3 end, Vector3 endDirection, int steps, float length, float maxTurn)
        {
            float step = length / steps;
            var points = new List<Vector3> { end };
            Vector3 cursor = end - endDirection * step;
            points.Add(cursor);
            float heading = Mathf.Atan2(endDirection.x, endDirection.z) * Mathf.Rad2Deg;
            int sign = _rng.NextDouble() < 0.5 ? -1 : 1;
            for (int i = 1; i < steps; i++)
            {
                sign = -sign;
                heading += sign * Lerp(0.4f, 1f, _rng.NextDouble()) * maxTurn;
                cursor -= Quaternion.Euler(0, heading, 0) * Vector3.forward * step;
                points.Add(cursor);
            }
            points.Reverse();
            var section = new CaveSection();
            section.Points.AddRange(points);
            return section;
        }

        // narrow hall with a dead end so you never see out. walking in opens it and builds the next room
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
            _chain.Add(new Link { Piece = _hallPiece, Section = _hall, Flight = FlightLine(_hall, 0f, 1f), HallPath = path });
        }

        // points through the middle of a section, halfway up, from t = from to t = to
        private Vector3[] FlightLine(CaveSection section, float from, float to)
        {
            const int samples = 10;
            var line = new Vector3[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = Mathf.Lerp(from, to, (float)i / (samples - 1));
                line[i] = section.FloorAt(t) + Vector3.up * section.CeilingAt(t, _rock.FloorLevel) * 0.5f;
            }
            return line;
        }

        // way home for bats in a room: back through every piece between it and the sunlit cave, then up out the sky hole
        // worked out when they wake, so it follows whatever pieces exist right now
        public Vector3[] BatRoute(Transform room)
        {
            int start = _chain.Count - 1;
            for (int i = 0; i < _chain.Count; i++)
                if (_chain[i].Piece != null && _chain[i].Piece.transform == room) start = i;
            var route = new List<Vector3>();
            for (int i = start; i >= 0; i--)
                for (int j = _chain[i].Flight.Length - 1; j >= 0; j--)
                    route.Add(_chain[i].Flight[j]);
            route.Add(_skyExit);
            return route.ToArray();
        }

        // halls get roots, worms or crystals + a hint light for the next room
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

        // random room by weight, never the same one twice in a row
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

        // builds the room the hall was pointing to
        private void AddChamber()
        {
            _waitingAtHall = false;
            _hall.EndSize = _hallSize;
            _uvDistance = _hallUvStart;
            SetMesh(_hallPiece, _hall.BuildMesh(_rock, ref _uvDistance));
            // hall's open at the far end now, redo its flight line to match
            _chain[_chain.Count - 1].Flight = FlightLine(_hall, 0f, 1f);

            _lastTemplate = _nextTemplate;
            ChamberTemplate template = _chambers[_nextTemplate];

            CaveSection chamber = AddSection(4, template.Length * Vary(_lengthVariation), template.Turn, 0);
            chamber.StartSize = chamber.EndSize = _hallSize;
            chamber.PeakSize = new Vector2(template.Size.x * Vary(_sizeVariation), template.Size.y * Vary(_sizeVariation));
            chamber.SkyOpening = template.SkyOpening;
            RollCharacter(chamber);
            GameObject piece = Spawn($"Chamber {++_chamberCount} - {template.Name}", chamber);
            _chain.Add(new Link
            {
                Piece = piece, Section = chamber, Chamber = true, Flight = FlightLine(chamber, 0f, 1f),
                Special = template.GlowWorms > 0 || template.Crystals > 0,
            });
            if (template.SkyOpening > 0) AddSunlight(piece.transform, chamber);
            // formations first so worms can hang off stalactites
            List<PoolLife.Surface> water = DressRoom(piece.transform, chamber);
            if (template.GlowWorms > 0)
            {
                GlowWorms.Build(piece.transform, chamber, template.GlowWorms, _rock.FloorLevel, _glowWormMaterial, _glowMoteMaterial,
                    _glowWormLight, _rng);
                // moss patch on the floor with worms that react to noise
                GlowMoss.Build(piece.transform, chamber, water, _glowWormMaterial, _glowWormLight, _rng);
            }
            if (template.Crystals > 0)
                Crystals.Build(piece.transform, chamber, template.Crystals, 2.4f, _rock.FloorLevel, _crystalMaterial, _glowMoteMaterial,
                    template.Hint, true, _rng);
            // plain rooms get sleeping bats
            if (template.GlowWorms == 0 && template.Crystals == 0 && template.SkyOpening <= 0)
                Bats.Build(piece.transform, chamber, _rng);
            AddHall();
            TrimChain();
        }

        // pools, then rocks, then grass
        private List<PoolLife.Surface> DressRoom(Transform parent, CaveSection room, Vector3? keepClear = null, int grass = 0,
            bool allowPools = true)
        {
            // pools first, they dig into the floor and would leave stuff floating
            int pools = allowPools ? RockFormations.Roll(_formations.Pools, _rng) : 0;
            Pools.Build(parent, room, pools, _rock.FloorLevel, _waterMaterial, _dropletMaterial, _rng,
                out List<PoolLife.Surface> water, keepClear);
            RockFormations.Build(parent, room, _formations, _rockKit, _rock.FloorLevel, water, _rng, keepClear);
            if (grass > 0)
            {
                Grass.Build(parent, room, grass, _grassMaterial, water, _rng);
                Plants.Build(parent, room, _mainCaveFerns, _mainCaveFlowerPatches, _rock.FloorLevel, _grassMaterial, _petalMaterial,
                    water, _rng);
            }
            return water;
        }

        // sun spotlight angled through the sky hole + soft blue fill from above
        // both cast shadows so the light stays in this room
        private void AddSunlight(Transform parent, CaveSection chamber)
        {
            Vector3 floor = chamber.FloorAt(0.5f);
            float ceiling = chamber.CeilingAt(0.5f, _rock.FloorLevel);
            // sun at one end so the beam runs down the opening
            Vector3 along = chamber.FloorAt(0.7f) - chamber.FloorAt(0.3f);
            along.y = 0;
            along = along.normalized * (_rng.NextDouble() < 0.5 ? -1 : 1);
            float elevation = _sunElevation * Mathf.Deg2Rad;
            Vector3 towardSun = along * Mathf.Cos(elevation) + Vector3.up * Mathf.Sin(elevation);
            float distance = (ceiling + _sunHeight) / Mathf.Sin(_sunElevation * Mathf.Deg2Rad);

            // night: same beam but dim cool moonlight, deep blue fill
            AddSkyLight(parent, _night ? "Moonlight" : "Sunlight", floor + towardSun * distance, -towardSun,
                _night ? _moonColor : _sunColor, _sunIntensity * (_night ? _moonStrength : 1f), 90f, distance * 1.6f);
            AddSkyLight(parent, "Skylight", floor + Vector3.up * (ceiling + _sunHeight), Vector3.down,
                _night ? _nightFillColor : _skyFillColor, _skyFillIntensity * (_night ? 0.15f : 1f), 150f, (ceiling + _sunHeight) * 1.6f);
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

        // sky gets a copy of the material while playing so the asset doesn't change
        private void SetSkySun(Vector3 towardSun)
        {
            Material sky = RenderSettings.skybox;
            if (sky == null || !sky.HasProperty(SunDirection)) return;
            if (Application.isPlaying && sky == _skyAsset)
            {
                sky = new Material(sky) { name = "Sky (playing)" };
                RenderSettings.skybox = sky;
            }
            if (Application.isPlaying && _skyAsset != null && sky != _skyAsset)
            {
                // day = the sky asset's own colours, night = swapped for a dark starry sky with a moon
                sky.CopyPropertiesFromMaterial(_skyAsset);
                if (_night)
                {
                    sky.SetColor("_ZenithColor", new Color(0.01f, 0.02f, 0.07f));
                    sky.SetColor("_HorizonColor", new Color(0.12f, 0.08f, 0.2f));
                    sky.SetColor("_SunColor", new Color(0.78f, 0.84f, 1f));
                    sky.SetFloat("_SunSize", 0.0035f);
                    sky.SetFloat("_SunIntensity", 3f);
                    sky.SetFloat("_SunGlow", 0.25f);
                    sky.SetColor("_CloudColor", new Color(0.22f, 0.24f, 0.33f));
                    sky.SetColor("_CloudShade", new Color(0.07f, 0.07f, 0.12f));
                    sky.SetFloat("_CloudCover", 0.3f);
                }
                sky.SetFloat("_Night", _night ? 1f : 0f);
            }
            sky.SetVector(SunDirection, towardSun);
        }

        // rolls how rough this room's rock is
        private void RollCharacter(CaveSection room)
        {
            room.Roughness = Roll(_roughnessRange);
            room.CreviceDepth = Roll(_creviceRange);
            room.AlcoveDepth = Roll(_alcoveRange);
        }

        private float Roll(Vector2 range) => Lerp(range.x, range.y, _rng.NextDouble());

        // random multiplier around 1
        private float Vary(float share) => Lerp(1f - share, 1f + share, _rng.NextDouble());

        // floor points for a section, turns alternate so halls snake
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
            // meshes are in world space so object stays at origin
            var piece = new GameObject(name);
            piece.transform.SetParent(transform, true);
            piece.AddComponent<MeshFilter>();
            var meshRenderer = piece.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _rockMaterial;
            // faces point inward so both sides need to block light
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
                // turn off first so its collider is gone before probing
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

        // lantern spot, near the end of the main cave, a bit to the side
        // lantern + pickaxe side by side, unless they're already in your inventory
        private void PlaceGear(Transform parent, CaveSection main)
        {
            ItemLook.Metal = _lanternMetal;
            ItemLook.Flame = _lanternFlame;
            ItemLook.Wood = _rootMaterial;
            ItemLook.Crystal = _crystalMaterial;
            ItemLook.Stem = _grassMaterial;
            ItemLook.Mote = _glowMoteMaterial;
            if (_player.GetComponent<Inventory>() == null) _player.gameObject.AddComponent<Inventory>();
            if (_player.GetComponent<Footsteps>() == null) _player.gameObject.AddComponent<Footsteps>();

            Vector3 ahead = main.FloorAt(0.88f) - main.FloorAt(0.84f);
            Vector3 side = Vector3.Cross(Vector3.up, ahead).normalized;
            Physics.SyncTransforms();
            if (!Inventory.Owns(Item.Lantern))
                Pickup.Spawn(Item.Lantern, 1, FloorNear(main.FloorAt(0.86f) + side * 1.2f), Quaternion.identity, parent);
            if (!Inventory.Owns(Item.Pickaxe))
                Pickup.Spawn(Item.Pickaxe, 1, FloorNear(main.FloorAt(0.86f) + side * 1.9f),
                    Quaternion.LookRotation(ahead.normalized) * Quaternion.Euler(0, 70f, 0), parent);
            if (!Inventory.Owns(Item.Can))
                Pickup.Spawn(Item.Can, 1, FloorNear(main.FloorAt(0.86f) + side * 0.4f),
                    Quaternion.LookRotation(ahead.normalized) * Quaternion.Euler(0, 160f, 0), parent);
        }

        // drops a point straight down onto whatever's below it
        private static Vector3 FloorNear(Vector3 spot) =>
            Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out RaycastHit floor, 6f) ? floor.point : spot;

        // put the player in the middle of the main cave facing the hall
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
