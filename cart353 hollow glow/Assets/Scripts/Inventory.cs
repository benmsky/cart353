using UnityEngine;
using UnityEngine.InputSystem;

namespace HollowGlow
{
    // fixed items, squares at the bottom of the screen show what's equipped
    // 1 = pickaxe, 2 = crystals, 4 = watering can (right hand, one at a time), 3 = lantern (always left hand, on/off)
    // same number again = put it away. Q = drop the right hand item, or the lantern if the right hand's empty
    public class Inventory : MonoBehaviour
    {
        private static readonly Vector3 LeftHold = new Vector3(-0.32f, -0.36f, 0.55f);
        private static readonly Item[] Order = { Item.Pickaxe, Item.Shard, Item.Lantern, Item.Can };

        public static Inventory Instance { get; private set; }
        // pickaxe/shard hands are lit by the lantern when it's out
        public static bool LanternInLeftHand => Instance != null && Instance._hasLantern && Instance._lanternOut;
        public static bool Owns(Item item) => Instance != null && Instance.Has(item);

        private bool _hasPickaxe, _hasLantern, _hasCan;
        private float _water; // how full the can is, 0-1
        private int _shards;
        private Item _right;      // pickaxe, shard, can or nothing
        private bool _lanternOut; // lantern in the left hand

        private Camera _view;
        private Item _rightShown;
        private bool _lanternShown;
        private MonoBehaviour _rightHand, _leftHand;
        private Light _heldLight;

        private void Awake()
        {
            Instance = this;
            _view = GetComponentInChildren<Camera>();
            // cave echo on every sound, follows the player around
            var echo = gameObject.AddComponent<AudioReverbZone>();
            echo.reverbPreset = AudioReverbPreset.Cave;
            echo.minDistance = 50f;
            echo.maxDistance = 60f;

            // all the slow drawing + sound making happens now, while the cave's loading anyway,
            // instead of freezing the game the moment you pick something up
            LanternHands.Prewarm();
            PickaxeHands.Prewarm();
            ShardHands.Prewarm();
            CanHands.Prewarm();
            ItemIcons.For(Item.Can);
            Sfx.Warm();
            ItemIcons.For(Item.Lantern);
            ItemIcons.For(Item.Pickaxe);
            ItemIcons.For(Item.Shard);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public int Shards => _shards;
        public float Water => _water;

        public void Fill() => _water = 1f;

        // pouring: takes up to `amount` out of the can, says how much there actually was
        public float UseWater(float amount)
        {
            float used = Mathf.Min(amount, _water);
            _water -= used;
            return used;
        }

        public bool Has(Item item) => item switch
        {
            Item.Pickaxe => _hasPickaxe,
            Item.Lantern => _hasLantern,
            Item.Shard => _shards > 0,
            Item.Can => _hasCan,
            _ => false,
        };

        // picking stuff up. it gets equipped straight away if that hand's free
        public bool Add(Item item, int count = 1)
        {
            switch (item)
            {
                case Item.Pickaxe:
                    _hasPickaxe = true;
                    if (_right == Item.None) _right = Item.Pickaxe;
                    break;
                case Item.Shard:
                    _shards += count;
                    if (_right == Item.None) _right = Item.Shard;
                    break;
                case Item.Lantern:
                    _hasLantern = true;
                    _lanternOut = true;
                    break;
                case Item.Can:
                    _hasCan = true;
                    if (_right == Item.None) _right = Item.Can;
                    break;
                default:
                    return false;
            }
            RefreshHands();
            return true;
        }

        // uses up one of what's in your right hand (throwing a shard)
        public bool TakeOne(Item item)
        {
            if (item != Item.Shard || _shards <= 0) return false;
            if (--_shards == 0 && _right == Item.Shard) _right = Item.None;
            RefreshHands();
            return true;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.digit1Key.wasPressedThisFrame && _hasPickaxe) _right = _right == Item.Pickaxe ? Item.None : Item.Pickaxe;
            if (keyboard.digit2Key.wasPressedThisFrame && _shards > 0) _right = _right == Item.Shard ? Item.None : Item.Shard;
            if (keyboard.digit3Key.wasPressedThisFrame && _hasLantern) _lanternOut = !_lanternOut;
            if (keyboard.digit4Key.wasPressedThisFrame && _hasCan) _right = _right == Item.Can ? Item.None : Item.Can;
            if (keyboard.qKey.wasPressedThisFrame) Drop();
            RefreshHands();
        }

        // drops the right hand item in front of you (one shard at a time), or the lantern if the right hand's empty
        private void Drop()
        {
            Item item = _right != Item.None ? _right : _hasLantern && _lanternOut ? Item.Lantern : Item.None;
            if (item == Item.None) return;
            Vector3 spot = Carry.DropSpot(transform, out Transform ground);
            Pickup.Spawn(item, 1, spot, Carry.DropTurn(transform), ground);
            switch (item)
            {
                case Item.Pickaxe:
                    _hasPickaxe = false;
                    _right = Item.None;
                    break;
                case Item.Shard:
                    if (--_shards == 0) _right = Item.None;
                    break;
                case Item.Can:
                    // the can remembers how full it was
                    _hasCan = false;
                    _right = Item.None;
                    break;
                case Item.Lantern:
                    _hasLantern = false;
                    _lanternOut = false;
                    break;
            }
        }

        // makes the hand sprites + lantern light match what's equipped
        private void RefreshHands()
        {
            if (_view == null) return;
            bool lantern = _hasLantern && _lanternOut;

            if (lantern != _lanternShown)
            {
                if (_leftHand != null) Destroy(_leftHand);
                if (_heldLight != null) Destroy(_heldLight.gameObject);
                _leftHand = null;
                if (lantern)
                {
                    _heldLight = new GameObject("Held Lantern Light").AddComponent<Light>();
                    _heldLight.transform.SetParent(_view.transform, false);
                    _heldLight.transform.localPosition = LeftHold;
                    _heldLight.type = LightType.Point;
                    _heldLight.color = new Color(1f, 0.78f, 0.5f);
                    _heldLight.intensity = 4f;
                    _heldLight.range = 20f;
                    _heldLight.shadows = LightShadows.Soft;
                    var hand = _view.gameObject.AddComponent<LanternHands>();
                    hand.Setup(_heldLight, transform, true);
                    _leftHand = hand;
                }
                _lanternShown = lantern;
            }

            if (_right != _rightShown)
            {
                if (_rightHand != null) Destroy(_rightHand);
                _rightHand = null;
                if (_right == Item.Pickaxe)
                {
                    var pickaxe = _view.gameObject.AddComponent<PickaxeHands>();
                    pickaxe.Setup(transform);
                    _rightHand = pickaxe;
                }
                else if (_right == Item.Shard)
                {
                    var shard = _view.gameObject.AddComponent<ShardHands>();
                    shard.Setup(transform);
                    _rightHand = shard;
                }
                else if (_right == Item.Can)
                {
                    var can = _view.gameObject.AddComponent<CanHands>();
                    can.Setup(transform);
                    _rightHand = can;
                }
                _rightShown = _right;
            }
        }

        private bool Equipped(Item item) => item == Item.Lantern ? _hasLantern && _lanternOut : _right == item;

        // roblox style toolbar, bottom middle
        private void OnGUI()
        {
            GUI.depth = -10; // on top of the hand sprites
            if (Event.current.type != EventType.Repaint) return;
            float size = Mathf.Round(Screen.height * 0.09f);
            float gap = Mathf.Round(size * 0.13f);
            float width = Order.Length * size + (Order.Length - 1) * gap;
            float x = Mathf.Round((Screen.width - width) * 0.5f);
            // raised up off the bottom edge
            float y = Mathf.Round(Screen.height - size - Screen.height * 0.08f);
            for (int i = 0; i < Order.Length; i++)
                DrawSlot(new Rect(x + i * (size + gap), y, size, size), Order[i], i + 1);
        }

        // one roblox slot: rounded grey box with a dark outline, white outline when equipped,
        // black number badge poking out the top left, icon in the middle, crystal count bottom right
        private void DrawSlot(Rect rect, Item item, int key)
        {
            bool owned = Has(item);
            bool equipped = owned && Equipped(item);
            float radius = rect.width * 0.13f;
            Texture white = Texture2D.whiteTexture;

            // fill, then outline on top (borderWidth > 0 draws just the outline)
            GUI.DrawTexture(rect, white, ScaleMode.StretchToFill, true, 0, new Color(0.36f, 0.38f, 0.42f, 0.72f), 0, radius);
            Color outline = equipped ? Color.white : new Color(0.07f, 0.07f, 0.09f, 0.9f);
            GUI.DrawTexture(rect, white, ScaleMode.StretchToFill, true, 0, outline, equipped ? 3f : 2f, radius);

            // icon, faded if you don't have it yet
            float pad = rect.width * 0.17f;
            var iconRect = new Rect(rect.x + pad, rect.y + pad, rect.width - pad * 2f, rect.height - pad * 2f);
            GUI.DrawTexture(iconRect, ItemIcons.For(item), ScaleMode.ScaleToFit, true, 0, owned ? Color.white : new Color(1f, 1f, 1f, 0.25f), 0, 0);

            // number badge
            float badge = Mathf.Round(rect.width * 0.27f);
            var badgeRect = new Rect(rect.x - badge * 0.15f, rect.y - badge * 0.35f, badge, badge);
            GUI.DrawTexture(badgeRect, white, ScaleMode.StretchToFill, true, 0, equipped ? Color.white : new Color(0.05f, 0.05f, 0.06f, 0.95f), 0, badge * 0.2f);
            var number = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(badge * 0.75f),
            };
            number.normal.textColor = equipped ? Color.black : Color.white;
            GUI.Label(badgeRect, key.ToString(), number);

            // water level bar along the bottom of the can slot
            if (item == Item.Can && owned)
            {
                var bar = new Rect(rect.x + rect.width * 0.14f, rect.yMax - rect.height * 0.14f, rect.width * 0.72f, Mathf.Max(3f, rect.height * 0.06f));
                GUI.DrawTexture(bar, white, ScaleMode.StretchToFill, true, 0, new Color(0, 0, 0, 0.6f), 0, bar.height * 0.5f);
                if (_water > 0.001f)
                    GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * _water, bar.height), white, ScaleMode.StretchToFill, true, 0,
                        new Color(0.45f, 0.8f, 1f, 0.95f), 0, bar.height * 0.5f);
            }

            if (item == Item.Shard && _shards > 0)
            {
                var count = new GUIStyle(number) { alignment = TextAnchor.LowerRight, fontSize = Mathf.RoundToInt(rect.height * 0.22f) };
                count.normal.textColor = Color.white;
                GUI.Label(new Rect(rect.x, rect.y, rect.width - 6f, rect.height - 3f), _shards.ToString(), count);
            }
        }
    }
}
