using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;

namespace Waypoint
{
    // A hold-to-open wheel with walking distances, where Teammate
    // expands into a second ring of names (and a third ring past NamesPerRing).
    // Drawn with Unity's immediate-mode GUI, so it needs no asset bundle.
    // The mouse moves a virtual pointer from the centre; letting go of the key picks what it points at.
    internal class WheelUI
    {
        public static bool IsOpen { get; private set; }

        public class Choice
        {
            public bool Clear;
            public Destination Destination;
        }

        private class Slot
        {
            public string Label;
            public string Distance;
            public bool Dead;
            public bool Available;
            public bool On;               // this line is on now (shown with a dot in its colour)
            public Destination Destination;
        }

        // Ring 1, clockwise from the top.
        private static readonly DestinationKind[] Ring1 =
        {
            DestinationKind.Ship, DestinationKind.MainEntrance, DestinationKind.ClosestLoot,
            DestinationKind.Teammate, DestinationKind.ClosestExit
        };
        private const int TeammateSlice = 3;
        private const int LootSlice = 2;
        // The loot ring sits in an arc around the loot slice: Nearer, Closest, Further, clockwise.
        private static readonly float[] LootArc = { -40f, 0f, 40f };

        private readonly List<Slot> _ring1 = new List<Slot>();
        private readonly List<Slot> _names = new List<Slot>();
        private Vector2 _pointer;          // screen-space offset from the centre, y down
        private int _hover1 = -1;          // hovered slice on ring 1, -1 = centre
        private int _hoverName = -1;       // hovered teammate, index into _names
        private bool _teammatesOpen;
        private readonly List<Slot> _loot = new List<Slot>();
        private int _hoverLoot = -1;       // index into _loot
        private bool _lootOpen;
        private GrabbableObject _currentLoot;   // the loot item the line points at now, if any
        private bool _lineActive;
        private WaypointController _ctl;
        private float _nextRefresh;
        private PlayerControllerB _me;

        // Ring radii at 1080p; scaled with the screen height.
        private const float Dead = 45f, Ring1Out = 175f, Ring2Out = 305f, MaxR = 420f;
        private const float R1 = 120f, R2 = 240f, R3 = 360f;

        public void Open(PlayerControllerB me, WaypointController ctl)
        {
            IsOpen = true;
            _me = me;
            _ctl = ctl;
            _lineActive = ctl.AnyActive;
            _currentLoot = ctl.ActiveLoot;
            _hoverLoot = -1;
            _lootOpen = false;
            _loot.Clear();
            _pointer = Vector2.zero;
            _hover1 = -1;
            _hoverName = -1;
            _teammatesOpen = false;
            _nextRefresh = 0f;
            Refresh(true);
        }

        public void Cancel() => IsOpen = false;

        public Choice Close()
        {
            IsOpen = false;
            if (_hover1 == -1) return _lineActive ? new Choice { Clear = true } : null;
            if (_hover1 == TeammateSlice)
            {
                if (_hoverName >= 0 && _hoverName < _names.Count) return new Choice { Destination = _names[_hoverName].Destination };
                // Pointing at Teammate itself: with one teammate, that's who you meant.
                if (_names.Count == 1) return new Choice { Destination = _names[0].Destination };
                // With several, the slot itself turns the teammate line off if it's on.
                return _ring1[TeammateSlice].On ? new Choice { Destination = Destination.Of(DestinationKind.Teammate) } : null;
            }
            if (_hover1 == LootSlice && _hoverLoot >= 0 && _hoverLoot < _loot.Count)
            {
                var pick = _loot[_hoverLoot];
                return pick.Available ? new Choice { Destination = pick.Destination } : null;
            }
            var slot = _ring1[_hover1];
            // A line that's on can always be turned off, even when there's no route to it right now.
            return slot.Available || slot.On ? new Choice { Destination = slot.Destination } : null;
        }

        public void Tick(Vector2 mouseDelta)
        {
            float scale = Scale();
            _pointer += new Vector2(mouseDelta.x, -mouseDelta.y) * Plugin.Settings.WheelSensitivity.Value;
            if (_pointer.magnitude > MaxR * scale) _pointer = _pointer.normalized * MaxR * scale;

            float r = _pointer.magnitude / scale;
            float angle = Mathf.Repeat(Mathf.Atan2(_pointer.x, -_pointer.y) * Mathf.Rad2Deg, 360f); // clockwise from top

            bool wasTeammates = _teammatesOpen, wasLoot = _lootOpen;
            if (r < Dead)
            {
                _hover1 = -1;
                _hoverName = -1;
                _hoverLoot = -1;
                _teammatesOpen = _lootOpen = false;
            }
            else if (r < Ring1Out || (!_teammatesOpen && !_lootOpen))
            {
                _hover1 = Sector(angle, Ring1.Length);
                _hoverName = -1;
                _hoverLoot = -1;
                _teammatesOpen = _hover1 == TeammateSlice;
                _lootOpen = _hover1 == LootSlice;
            }
            else if (_lootOpen)
            {
                // Out past ring 1 with the loot ring open: pick whichever of the three is closest in angle.
                _hover1 = LootSlice;
                float centre = LootSlice * (360f / Ring1.Length);
                float best = float.MaxValue;
                for (int i = 0; i < LootArc.Length; i++)
                {
                    float gap = Mathf.Abs(Mathf.DeltaAngle(angle, centre + LootArc[i]));
                    if (gap < best) { best = gap; _hoverLoot = i; }
                }
            }
            else
            {
                // Out past ring 1 with the teammate list open: pick a name.
                _hover1 = TeammateSlice;
                int perRing = Mathf.Max(1, Plugin.Settings.NamesPerRing.Value);
                int inRing2 = Mathf.Min(_names.Count, perRing);
                int inRing3 = _names.Count - inRing2;
                if (r >= Ring2Out && inRing3 > 0) _hoverName = inRing2 + Sector(angle, inRing3);
                else _hoverName = inRing2 > 0 ? Sector(angle, inRing2) : -1;
            }

            // A ring that just opened gets its distances straight away.
            bool justOpened = (_teammatesOpen && !wasTeammates) || (_lootOpen && !wasLoot);
            if (justOpened || Time.unscaledTime >= _nextRefresh) Refresh(false);
        }

        private static int Sector(float angle, int count)
        {
            float size = 360f / count;
            return Mathf.FloorToInt(Mathf.Repeat(angle + size / 2f, 360f) / size) % count;
        }

        // Walking distances are recalculated about once a second while the wheel is open.
        // Teammate distances are only worked out once their ring is showing.
        private void Refresh(bool rebuildNames)
        {
            _nextRefresh = Time.unscaledTime + 1f;
            if (_me == null) return;

            _ring1.Clear();
            // Rank the loot once per refresh; the first ring and the loot ring both use it.
            var ranked = Router.RankLoot(_me);
            foreach (var kind in Ring1)
            {
                var slot = new Slot { Destination = Destination.Of(kind) };
                if (kind == DestinationKind.ClosestLoot)
                {
                    // Uses the ranking shared with the loot ring. The slot's destination keeps no item,
                    // so picking it means "closest" when off and "turn off" when on.
                    var top = ranked.Count > 0 ? ranked[0] : null;
                    slot.Label = "Closest loot";
                    slot.Distance = top != null ? top.Route.DistanceText() : "no loot left inside";
                    slot.Available = top != null;
                    slot.On = _ctl.IsActive(kind);
                }
                else if (kind == DestinationKind.Teammate)
                {
                    slot.Label = "Teammate";
                    slot.Distance = "";
                    slot.Available = true;
                    slot.On = _ctl.IsActive(kind);
                }
                else
                {
                    var route = Router.Resolve(slot.Destination, _me);
                    slot.Label = route.Label;
                    slot.Distance = route.Found ? route.DistanceText() : route.Problem;
                    slot.Available = route.Found;
                    slot.On = _ctl.IsActive(kind);
                }
                _ring1.Add(slot);
            }

            if (_lootOpen) RefreshLoot(ranked);

            if (rebuildNames || _teammatesOpen)
            {
                var previous = _hoverName >= 0 && _hoverName < _names.Count ? _names[_hoverName].Destination.Teammate : null;
                _names.Clear();
                foreach (var p in Router.Teammates(_me))
                {
                    var d = Destination.OfTeammate(p);
                    var slot = new Slot { Label = p.playerUsername, Dead = p.isPlayerDead, Available = true, Destination = d, On = p == _ctl.ActiveTeammate && p.playerUsername == _ctl.ActiveTeammateName };
                    if (_teammatesOpen)
                    {
                        var route = Router.Resolve(d, _me);
                        slot.Distance = route.Found ? route.DistanceText() : route.Problem;
                    }
                    _names.Add(slot);
                }
                if (previous != null) _hoverName = _names.FindIndex(s => s.Destination.Teammate == previous);
            }
        }

        private void RefreshLoot(List<Router.LootPick> ranked)
        {
            Router.LootChoices(_me, _currentLoot, ranked, out var closest, out var nearer, out var further);
            _loot.Clear();
            _loot.Add(LootSlot("Nearer", nearer));
            _loot.Add(LootSlot("Closest", closest));
            _loot.Add(LootSlot("Further", further));
        }

        private Slot LootSlot(string which, Router.LootPick pick)
        {
            if (pick == null) return new Slot { Label = which, Distance = "none", Available = false };
            return new Slot
            {
                Label = $"{which}: {pick.Name}",
                Distance = pick.Route.DistanceText(),
                Available = true,
                On = pick.Item == _currentLoot,
                Destination = new Destination { Kind = DestinationKind.ClosestLoot, LootItem = pick.Item }
            };
        }

        // ---------- drawing ----------

        // A dot in the line's own colour in front of anything that's on.
        private static string Mark(Slot slot, DestinationKind kind, string label)
        {
            if (!slot.On) return label;
            string hex = ColorUtility.ToHtmlStringRGB(Plugin.Settings.Colours[kind].Value);
            return $"<color=#{hex}>●</color> {label}";
        }

        private GUIStyle _box, _boxHot, _boxOff, _centre;
        private Texture2D _dot;

        private static float Scale() => Screen.height / 1080f;

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private void Styles()
        {
            if (_box != null) return;
            _box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, wordWrap = true, richText = true };
            _box.normal.background = Solid(new Color(0f, 0f, 0f, 0.6f));
            _box.normal.textColor = Color.white;
            _boxHot = new GUIStyle(_box);
            _boxHot.normal.background = Solid(new Color(0.12f, 0.55f, 0.65f, 0.85f));
            _boxOff = new GUIStyle(_box);
            _boxOff.normal.textColor = new Color(1f, 1f, 1f, 0.4f);
            _centre = new GUIStyle(_box);
            _dot = Solid(Color.white);
        }

        public void Draw()
        {
            if (!IsOpen) return;
            Styles();
            float s = Scale();
            int font = Mathf.RoundToInt(18 * s);
            _box.fontSize = _boxHot.fontSize = _boxOff.fontSize = _centre.fontSize = font;
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            var size = new Vector2(170 * s, 60 * s);

            // Centre: clear the line, or cancel.
            var centreStyle = _hover1 == -1 ? _boxHot : _centre;
            GUI.Box(Rect(c, new Vector2(110 * s, 44 * s)), _lineActive ? "All off" : "Cancel", centreStyle);

            for (int i = 0; i < _ring1.Count; i++)
            {
                var slot = _ring1[i];
                var pos = c + Dir(i, _ring1.Count) * R1 * s * 1.25f;
                var style = i == _hover1 ? _boxHot : slot.Available ? _box : _boxOff;
                string label = Mark(slot, Ring1[i], slot.Label);
                string text = string.IsNullOrEmpty(slot.Distance) ? label : $"{label}\n<size={font - 3}>{slot.Distance}</size>";
                GUI.Box(Rect(pos, size), text, style);
            }

            if (_teammatesOpen)
            {
                int perRing = Mathf.Max(1, Plugin.Settings.NamesPerRing.Value);
                int inRing2 = Mathf.Min(_names.Count, perRing);
                int inRing3 = _names.Count - inRing2;
                if (_names.Count == 0)
                {
                    GUI.Box(Rect(c + Dir(TeammateSlice, Ring1.Length) * R2 * s * 1.25f, size), "No teammates", _boxOff);
                }
                for (int i = 0; i < _names.Count; i++)
                {
                    bool third = i >= inRing2;
                    int idx = third ? i - inRing2 : i;
                    int count = third ? inRing3 : inRing2;
                    var pos = c + Dir(idx, count) * (third ? R3 : R2) * s * 1.25f;
                    var slot = _names[i];
                    var style = i == _hoverName ? _boxHot : _box;
                    // Dead teammates in red.
                    string name = Mark(slot, DestinationKind.Teammate, slot.Dead ? $"<color=#FF5555>{slot.Label}</color>" : slot.Label);
                    string text = string.IsNullOrEmpty(slot.Distance) ? name : $"{name}\n<size={font - 3}>{slot.Distance}</size>";
                    GUI.Box(Rect(pos, size), text, style);
                }
            }

            if (_lootOpen)
            {
                float centre = LootSlice * (360f / Ring1.Length);
                for (int i = 0; i < _loot.Count; i++)
                {
                    float a = (centre + LootArc[i]) * Mathf.Deg2Rad;
                    var pos = c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * R2 * s * 1.25f;
                    var slot = _loot[i];
                    var style = i == _hoverLoot ? _boxHot : slot.Available ? _box : _boxOff;
                    GUI.Box(Rect(pos, size), $"{Mark(slot, DestinationKind.ClosestLoot, slot.Label)}\n<size={font - 3}>{slot.Distance}</size>", style);
                }
            }

            // The pointer.
            var p = c + _pointer * 1.25f;
            float d = 8 * s;
            GUI.DrawTexture(new Rect(p.x - d / 2, p.y - d / 2, d, d), _dot);
        }

        private static Vector2 Dir(int index, int count)
        {
            float a = index * (360f / count) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
        }

        private static Rect Rect(Vector2 centre, Vector2 size) =>
            new Rect(centre.x - size.x / 2, centre.y - size.y / 2, size.x, size.y);
    }
}
