using System.Collections.Generic;
using System.Text;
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
            public bool Routed;           // Distance is a real distance, not a reason there's no route
            public bool On;               // this line is on now (shown with a dot in its colour)
            public string Which;          // loot ring only: Nearer, Closest or Further
            public string Item;           // loot ring only: the item's name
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

        // Hit radii in pointer units at 1080p, scaled with the screen height. The pointer is drawn
        // 1.25 times further out, so on screen these are 56, 231, 381 and 525 px: the edges of the drawn rings.
        private const float Dead = 45f, Ring1Out = 185f, Ring2Out = 305f, MaxR = 420f;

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
            _fitted.Clear();
            _titleSizes.Clear();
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
                    slot.Available = slot.Routed = top != null;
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
                    slot.Available = slot.Routed = route.Found;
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
                        slot.Routed = route.Found;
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
            if (pick == null) return new Slot { Label = which, Which = which, Distance = "none", Available = false };
            return new Slot
            {
                Label = $"{which}: {pick.Name}",
                Which = which,
                Item = pick.Name,
                Distance = pick.Route.DistanceText(),
                Available = true,
                Routed = true,
                On = pick.Item == _currentLoot,
                Destination = new Destination { Kind = DestinationKind.ClosestLoot, LootItem = pick.Item }
            };
        }

        // ---------- drawing ----------
        // A see-through ring of slices around a solid card in the middle. The card spells out whatever the
        // pointer is on. Sizes are pixels at 1080p and scale with the screen height. Slice shapes, the card
        // and the icons are white masks made in code (one per shape and screen size), tinted as they're drawn
        // and rotated into place, so the wheel still needs no asset bundle.

        // Inner and outer radius of each ring, and the card's radius.
        private static readonly Vector2 Band1 = new Vector2(106f, 224f), Band2 = new Vector2(238f, 374f), Band3 = new Vector2(390f, 500f);
        private const float CardR = 96f, Gap = 5f, Lift = 10f, LootWidth = 40f;
        private static readonly Color DeadRed = new Color(1f, 0.333f, 0.333f);
        private static readonly Color DeadText = new Color(1f, 0.54f, 0.54f);
        private static readonly Color CardFill = new Color(0.024f, 0.031f, 0.04f, 0.93f);
        private static readonly Color SubText = new Color(1f, 1f, 1f, 0.76f);
        private static readonly Color DimText = new Color(1f, 1f, 1f, 0.45f);

        private static float Scale() => Screen.height / 1080f;
        private static Color Line(DestinationKind kind) => Plugin.Settings.Colours[kind].Value;
        private static Color Alpha(Color c, float a) => new Color(c.r, c.g, c.b, a);
        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        // A dot in the line's own colour in front of anything that's on.
        private static string Mark(Slot slot, DestinationKind kind, string label) =>
            slot.On ? $"<color=#{Hex(Line(kind))}>●</color> {label}" : label;

        public void Draw()
        {
            if (!IsOpen) return;
            float s = Scale();
            Styles(s);
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            float opacity = Mathf.Clamp(Plugin.Settings.WheelOpacity.Value, 0.1f, 1f);
            bool childHot = _hoverName >= 0 || _hoverLoot >= 0;

            // Ring 1: icon, name and distance in each slice.
            for (int i = 0; i < _ring1.Count; i++)
            {
                var slot = _ring1[i];
                var kind = Ring1[i];
                var col = Line(kind);
                bool hot = i == _hover1 && !childHot, trail = i == _hover1 && childHot;
                bool usable = slot.Available || slot.On;
                float angle = i * 72f;
                DrawSlice(c, s, angle, 72f, Band1, col, opacity, hot, trail, usable, slot.On, false);
                var mid = Middle(c, s, angle, Band1, hot);
                DrawIcon(kind, mid + new Vector2(0f, -26f * s), 27f * s, usable ? (hot ? Color.white : col) : Alpha(col, 0.35f));
                string sub = kind == DestinationKind.Teammate ? $"{Players(_names.Count)} ›"
                    : kind == DestinationKind.ClosestLoot && slot.Available ? $"{slot.Distance} ›" : slot.Distance;
                Text(mid + new Vector2(0f, 3f * s), 210f * s, Mark(slot, kind, slot.Label), _label, usable ? Color.white : DimText);
                Text(mid + new Vector2(0f, 23f * s), 210f * s, sub, usable ? _sub : _subOff, usable ? SubText : DimText);
            }

            if (_lootOpen)
            {
                var col = Line(DestinationKind.ClosestLoot);
                for (int i = 0; i < _loot.Count; i++)
                {
                    var slot = _loot[i];
                    float angle = LootSlice * 72f + LootArc[i];
                    bool hot = i == _hoverLoot;
                    DrawSlice(c, s, angle, LootWidth, Band2, col, opacity, hot, false, slot.Available, slot.On, false);
                    var mid = Middle(c, s, angle, Band2, hot);
                    Text(mid + new Vector2(0f, -22f * s), 160f * s, slot.Which.ToUpperInvariant(), _tag, col);
                    Text(mid + new Vector2(0f, -1f * s), 160f * s, Mark(slot, DestinationKind.ClosestLoot, Fit(slot.Item ?? "—", _label, 150f * s)), _label, slot.Available ? Color.white : DimText);
                    Text(mid + new Vector2(0f, 20f * s), 160f * s, slot.Distance, slot.Available ? _sub : _subOff, slot.Available ? SubText : DimText);
                }
            }

            if (_teammatesOpen)
            {
                var col = Line(DestinationKind.Teammate);
                int perRing = Mathf.Max(1, Plugin.Settings.NamesPerRing.Value);
                int inRing2 = Mathf.Min(_names.Count, perRing);
                int inRing3 = _names.Count - inRing2;
                if (_names.Count == 0)
                {
                    float angle = TeammateSlice * 72f;
                    DrawSlice(c, s, angle, 72f, Band2, col, opacity, false, false, false, false, false);
                    Text(Middle(c, s, angle, Band2, false), 200f * s, "No teammates", _subOff, DimText);
                }
                for (int i = 0; i < _names.Count; i++)
                {
                    bool third = i >= inRing2;
                    int idx = third ? i - inRing2 : i;
                    int count = third ? inRing3 : inRing2;
                    var band = third ? Band3 : Band2;
                    float step = 360f / count, angle = idx * step;
                    var slot = _names[i];
                    bool hot = i == _hoverName;
                    DrawSlice(c, s, angle, step, band, slot.Dead ? DeadRed : col, opacity, hot, false, true, slot.On, slot.Dead);
                    var mid = Middle(c, s, angle, band, hot);
                    // Long names are cut to fit the slice; the card shows them in full.
                    float room = Mathf.Min(200f, step * Mathf.Deg2Rad * (band.x + band.y) / 2f * 0.8f) * s;
                    string name = Mark(slot, DestinationKind.Teammate, Fit(slot.Label, _name, room));
                    string dist = slot.Distance ?? "";
                    if (slot.Dead) dist = $"<color=#FF6B6B><b>DEAD</b></color>{(dist.Length > 0 ? " · " + dist : "")}";
                    Text(mid + new Vector2(0f, -9f * s), room + 20f * s, name, _name, slot.Dead ? DeadText : Color.white);
                    Text(mid + new Vector2(0f, 12f * s), room + 20f * s, dist, _sub, SubText);
                }
            }

            DrawCard(c, s);

            // The pointer.
            var p = c + _pointer * 1.25f;
            Paint(p, 0f, Disc(7.5f, s), Color.black);
            Paint(p, 0f, Disc(5.5f, s), Color.white);
        }

        private static string Players(int n) => n == 0 ? "No teammates" : n == 1 ? "1 player" : $"{n} players";

        // The middle of a slice, where its text goes.
        private static Vector2 Middle(Vector2 c, float s, float angle, Vector2 band, bool hot)
        {
            float r = (band.x + band.y + (hot ? Lift : 0f)) / 2f * s;
            float a = angle * Mathf.Deg2Rad;
            return c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r;
        }

        // One slice: a see-through fill, a light outline, a tint while hovered, and an edge in the line's colour
        // along the outside (dim when off, solid when on). The hovered slice lifts out a little.
        private void DrawSlice(Vector2 c, float s, float angle, float width, Vector2 band, Color col, float opacity,
            bool hot, bool trail, bool usable, bool on, bool dead)
        {
            float r0 = band.x, r1 = band.y + (hot ? Lift : 0f), half = width / 2f;
            var fill = Sector(r0, r1, half, Gap, 0f, s);
            var baseCol = dead ? new Color(0.36f, 0.03f, 0.05f, Mathf.Max(opacity, 0.38f))
                               : new Color(0.04f, 0.047f, 0.06f, usable ? opacity : opacity * 0.7f);
            Paint(c, angle, fill, baseCol);
            if (hot || trail) Paint(c, angle, fill, Alpha(col, hot ? 0.5f : 0.18f));
            Paint(c, angle, Sector(r0, r1, half, Gap, 1.5f, s), new Color(1f, 1f, 1f, Mathf.Lerp(0.3f, 0.1f, opacity)));
            float edge = hot ? 8f : on ? 6f : 4f;
            Paint(c, angle, Sector(r1 - edge, r1, half, Gap, 0f, s), Alpha(col, on || hot || trail ? 1f : usable ? 0.45f : 0.2f));
        }

        // ---------- the card in the middle ----------

        private struct Focus
        {
            public string Kind, Title, Big, Reason, Status;
            public Color Colour;
            public bool HasIcon;
            public DestinationKind Icon;
        }

        // What the card says about whatever the pointer is on.
        private Focus CurrentFocus()
        {
            if (_hover1 == -1)
            {
                int on = 0;
                foreach (var slot in _ring1) if (slot.On) on++;
                return new Focus
                {
                    Kind = "CENTRE", Colour = Color.white, Title = _lineActive ? "All off" : "Cancel",
                    Status = !_lineActive ? "Closes the wheel" : on == 1 ? "Turns off 1 line" : on > 1 ? $"Turns off {on} lines" : "Turns off every line"
                };
            }
            if (_hoverName >= 0 && _hoverName < _names.Count)
            {
                var n = _names[_hoverName];
                return new Focus
                {
                    Kind = n.Dead ? "TEAMMATE · DEAD" : "TEAMMATE", Colour = n.Dead ? DeadRed : Line(DestinationKind.Teammate),
                    Title = n.Label, Big = n.Routed ? n.Distance : null, Reason = n.Routed ? null : n.Distance,
                    Status = n.On ? "On · pick to turn off"
                        : n.Dead ? (n.Routed ? "Line leads to the body" : "No body to lead to")
                        : "Pick to follow"
                };
            }
            if (_hoverLoot >= 0 && _hoverLoot < _loot.Count)
            {
                var l = _loot[_hoverLoot];
                return new Focus
                {
                    Kind = "LOOT · " + l.Which.ToUpperInvariant(), Colour = Line(DestinationKind.ClosestLoot),
                    Title = l.Item ?? l.Which, Big = l.Available ? l.Distance : null, Reason = l.Available ? null : "nothing " + l.Which.ToLowerInvariant(),
                    Status = !l.Available ? "Nothing to pick" : l.On ? "On · pick to turn off" : "Pick to go to it"
                };
            }
            var slot1 = _ring1[_hover1];
            var kind = Ring1[_hover1];
            var f = new Focus { Kind = slot1.Label.ToUpperInvariant(), Colour = Line(kind), HasIcon = true, Icon = kind };
            if (kind == DestinationKind.Teammate)
            {
                f.Kind = "TEAMMATE";
                f.Title = Players(_names.Count);
                f.HasIcon = false;
                f.Status = _names.Count == 1 ? "Pick to follow them" : slot1.On ? "Pick to turn off · push out" : "Push out for names";
            }
            else if (!slot1.Available)
            {
                f.Reason = slot1.Distance;
                f.Status = slot1.On ? "Pick to turn off" : "No route right now";
            }
            else
            {
                f.Big = slot1.Distance;
                f.Status = slot1.On ? "On · pick to turn off" : kind == DestinationKind.ClosestLoot ? "Push out for more" : "Pick to show the line";
            }
            return f;
        }

        private void DrawCard(Vector2 c, float s)
        {
            var f = CurrentFocus();
            Paint(c, 0f, Disc(CardR, s), CardFill);
            Paint(c, 0f, Sector(CardR - 3f, CardR, 180f, 0f, 0f, s), Alpha(f.Colour, 0.85f));
            // A short white arc on the rim shows which way the pointer aims.
            if (_pointer.magnitude / s >= Dead)
            {
                float aim = Mathf.Atan2(_pointer.x, -_pointer.y) * Mathf.Rad2Deg;
                Paint(c, aim, Sector(CardR + 5.5f, CardR + 10.5f, 14f, 0f, 0f, s), Color.white);
            }

            Text(c + new Vector2(0f, -52f * s), 170f * s, f.Kind, _kind, f.Colour, false);
            float yBig = 16f;
            if (!string.IsNullOrEmpty(f.Title))
            {
                // The title shrinks until it fits inside the card.
                float room = (2f * CardR - 34f) * s;
                _title.fontSize = TitleSize(f.Title, room, s);
                Text(c + new Vector2(0f, -24f * s), room + 10f * s, f.Title, _title, Color.white, false);
                yBig = 15f;
            }
            else if (f.HasIcon) DrawIcon(f.Icon, c + new Vector2(0f, -22f * s), 22f * s, f.Colour);
            if (!string.IsNullOrEmpty(f.Big)) Text(c + new Vector2(0f, yBig * s), 180f * s, f.Big, _big, Color.white, false);
            else if (!string.IsNullOrEmpty(f.Reason)) Text(c + new Vector2(0f, 10f * s), 170f * s, f.Reason, _reason, SubText, false);
            Text(c + new Vector2(0f, 51f * s), 170f * s, f.Status, _status, new Color(1f, 1f, 1f, 0.62f), false);
        }

        // ---------- text ----------

        private GUIStyle _label, _sub, _subOff, _name, _tag, _kind, _title, _big, _reason, _status;

        private void Styles(float s)
        {
            if (_label == null)
            {
                GUIStyle Make(FontStyle style)
                {
                    var st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false, richText = true, clipping = TextClipping.Overflow, fontStyle = style };
                    st.padding = new RectOffset(0, 0, 0, 0);
                    return st;
                }
                _label = Make(FontStyle.Bold); _name = Make(FontStyle.Bold); _tag = Make(FontStyle.Bold);
                _sub = Make(FontStyle.Normal); _subOff = Make(FontStyle.Italic);
                _kind = Make(FontStyle.Bold); _title = Make(FontStyle.Bold); _big = Make(FontStyle.Bold);
                _reason = Make(FontStyle.Italic); _status = Make(FontStyle.Normal);
            }
            _label.fontSize = Mathf.RoundToInt(19 * s);
            _name.fontSize = Mathf.RoundToInt(18 * s);
            _sub.fontSize = _subOff.fontSize = Mathf.RoundToInt(15 * s);
            _tag.fontSize = _kind.fontSize = _status.fontSize = Mathf.RoundToInt(13 * s);
            _big.fontSize = Mathf.RoundToInt(38 * s);
            _reason.fontSize = Mathf.RoundToInt(18 * s);
            if (Mathf.Abs(s - _maskScale) > 0.001f) ClearMasks(s);
        }

        // Text centred on a point. Ring text gets a black outline, drawn first by offsetting it in eight
        // directions (IMGUI has no outline), so it stays readable over see-through slices.
        private static void Text(Vector2 centre, float width, string text, GUIStyle style, Color colour, bool outline = true)
        {
            if (string.IsNullOrEmpty(text)) return;
            float h = style.fontSize * 1.6f;
            var r = new Rect(centre.x - width / 2f, centre.y - h / 2f, width, h);
            if (outline)
            {
                string plain = StripTags(text);
                float o = Mathf.Max(1f, Mathf.Round(1.5f * Scale()));
                style.normal.textColor = new Color(0f, 0f, 0f, 0.88f);
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0) GUI.Label(new Rect(r.x + dx * o, r.y + dy * o, r.width, r.height), plain, style);
            }
            style.normal.textColor = colour;
            GUI.Label(r, text, style);
        }

        private static string StripTags(string s)
        {
            if (s.IndexOf('<') < 0) return s;
            var sb = new StringBuilder(s.Length);
            bool inTag = false;
            foreach (char ch in s)
            {
                if (ch == '<') inTag = true;
                else if (ch == '>') inTag = false;
                else if (!inTag) sb.Append(ch);
            }
            return sb.ToString();
        }

        // Measured text is remembered, so the wheel doesn't re-measure every name every frame.
        // Both caches are emptied each time the wheel opens and when the screen size changes.
        private readonly Dictionary<(string, int, int), string> _fitted = new Dictionary<(string, int, int), string>();
        private readonly Dictionary<(string, int), int> _titleSizes = new Dictionary<(string, int), int>();

        // Cuts a name short with "…" until it fits the width.
        private string Fit(string s, GUIStyle style, float width)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var key = (s, style.fontSize, Mathf.RoundToInt(width));
            if (_fitted.TryGetValue(key, out var done)) return done;
            string result = s.Substring(0, 1) + "…";
            if (style.CalcSize(new GUIContent(s)).x <= width) result = s;
            else
            {
                for (int n = s.Length - 1; n > 1; n--)
                {
                    string t = s.Substring(0, n).TrimEnd() + "…";
                    if (style.CalcSize(new GUIContent(t)).x <= width) { result = t; break; }
                }
            }
            _fitted[key] = result;
            return result;
        }

        // The biggest title size, up to 26 px at 1080p, at which the title fits the card.
        private int TitleSize(string title, float room, float s)
        {
            var key = (title, Mathf.RoundToInt(room));
            if (_titleSizes.TryGetValue(key, out var size)) return size;
            _title.fontSize = Mathf.RoundToInt(26 * s);
            while (_title.fontSize > Mathf.RoundToInt(12 * s) && _title.CalcSize(new GUIContent(title)).x > room) _title.fontSize--;
            _titleSizes[key] = _title.fontSize;
            return _title.fontSize;
        }

        // ---------- masks: white shapes made in code, tinted when drawn ----------

        private class Mask
        {
            public Texture2D Tex;
            public Rect Box;   // where the texture sits relative to the wheel's centre, for a shape pointing up
        }

        private readonly Dictionary<string, Mask> _masks = new Dictionary<string, Mask>();
        private float _maskScale = -1f;

        private void ClearMasks(float s)
        {
            foreach (var m in _masks.Values) if (m.Tex != null) Object.Destroy(m.Tex);
            _masks.Clear();
            _fitted.Clear();
            _titleSizes.Clear();
            _maskScale = s;
        }

        // Draws a mask with its centre point at c, rotated clockwise by angle degrees, in the given colour.
        private static void Paint(Vector2 c, float angle, Mask m, Color colour)
        {
            var matrix = GUI.matrix;
            var old = GUI.color;
            if (angle != 0f) GUIUtility.RotateAroundPivot(angle, c);
            GUI.color = colour;
            GUI.DrawTexture(new Rect(c.x + m.Box.x, c.y + m.Box.y, m.Box.width, m.Box.height), m.Tex);
            GUI.color = old;
            GUI.matrix = matrix;
        }

        private Mask Disc(float r, float s) => Sector(0f, r, 180f, 0f, 0f, s);

        // A ring slice pointing up: radii r0..r1 (pixels at 1080p), halfDeg either side of straight up,
        // a gap of constant width between neighbours, and optionally only an outline of the given width.
        // r0 = 0 and halfDeg = 180 make a disc; halfDeg = 180 alone makes a full ring.
        private Mask Sector(float r0, float r1, float halfDeg, float gap, float outline, float s)
        {
            string key = $"s|{r0}|{r1}|{halfDeg}|{gap}|{outline}";
            if (_masks.TryGetValue(key, out var mask)) return mask;
            // Masks are built at no more than 1080p size and stretched to the screen; smooth curves
            // survive that well. Big shapes (half rings and full rings, up to 1000 px across) are built
            // at half that again, to keep their memory and the time to make them small.
            float b = Mathf.Min(s, 1f) * (halfDeg >= 90f && r1 > 200f ? 0.5f : 1f);
            r0 *= b; r1 *= b; gap *= b; outline = outline > 0f ? Mathf.Max(outline * b, 1f) : 0f;

            const float pad = 2f;
            float half = halfDeg * Mathf.Deg2Rad;
            float xMax = halfDeg >= 90f ? r1 : r1 * Mathf.Sin(half);
            float yMin = halfDeg >= 180f ? -r1 : Mathf.Min(r0 * Mathf.Cos(half), r1 * Mathf.Cos(half));
            int w = Mathf.CeilToInt(2f * (xMax + pad)), h = Mathf.CeilToInt(r1 - yMin + 2f * pad);
            var box = new Rect(-w / 2f, -(r1 + pad), w, h);   // in build pixels; scaled to the screen below

            var px = new Color32[w * h];
            for (int j = 0; j < h; j++)
            {
                float y = -(box.y + h - (j + 0.5f));   // texture rows run bottom to top; y here points up
                for (int i = 0; i < w; i++)
                {
                    float x = box.x + i + 0.5f;
                    float r = Mathf.Sqrt(x * x + y * y);
                    float d = r0 > 0f ? Mathf.Min(r - r0, r1 - r) : r1 - r;   // distance inside the shape, in pixels
                    if (halfDeg < 180f)
                    {
                        float delta = half - Mathf.Abs(Mathf.Atan2(x, y));
                        float side = delta >= Mathf.PI / 2f ? r : r * Mathf.Sin(delta);
                        d = Mathf.Min(d, side - gap / 2f);
                    }
                    float a = Mathf.Clamp01(d + 0.5f);
                    if (outline > 0f) a -= Mathf.Clamp01(d - outline + 0.5f);
                    px[j * w + i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                }
            }
            float k = s / b;   // build pixels to screen pixels
            mask = new Mask { Tex = MakeTexture(w, h, px), Box = new Rect(box.x * k, box.y * k, box.width * k, box.height * k) };
            _masks[key] = mask;
            return mask;
        }

        private static Texture2D MakeTexture(int w, int h, Color32[] px)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        // ---------- icons: line drawings in a 28-unit box, y down ----------

        private static readonly Dictionary<DestinationKind, Vector2[][]> IconLines = new Dictionary<DestinationKind, Vector2[][]>
        {
            // Ship: hull, cabin, mast and flag.
            [DestinationKind.Ship] = new[]
            {
                Pts(-13, 2, 13, 2, 8, 10, -8, 10, -13, 2), Pts(-7, 2, -7, -5, 5, -5, 5, 2), Pts(0, -5, 0, -12, 7, -8, 0, -8)
            },
            // Main entrance: a door with a knob, on the ground.
            [DestinationKind.MainEntrance] = new[] { Pts(-8, 12, -8, -11, 8, -11, 8, 12), Pts(-13, 12, 13, 12), Pts(4, 1, 4, 1.5f) },
            // Loot: a box.
            [DestinationKind.ClosestLoot] = new[]
            {
                Pts(-11, -4, 0, -10, 11, -4, 11, 7, 0, 13, -11, 7, -11, -4), Pts(-11, -4, 0, 2, 11, -4), Pts(0, 2, 0, 13)
            },
            // Teammate: a head and shoulders.
            [DestinationKind.Teammate] = new[] { Circle(0, -6.5f, 5.5f, 20), Curve(-11, 12, -11, 3, 11, 3, 11, 12, 16) },
            // Closest exit: a door frame with an arrow leaving it.
            [DestinationKind.ClosestExit] = new[] { Pts(3, -6, 3, -11, -10, -11, -10, 12, 3, 12, 3, 7), Pts(-1, 0, 13, 0), Pts(9, -4, 13, 0, 9, 4) },
        };

        private static Vector2[] Pts(params float[] xy)
        {
            var p = new Vector2[xy.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return p;
        }

        private static Vector2[] Circle(float cx, float cy, float r, int n)
        {
            var p = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float a = i * 2f * Mathf.PI / n;
                p[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }
            return p;
        }

        private static Vector2[] Curve(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3, int n)
        {
            var p = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = (float)i / n, u = 1f - t;
                p[i] = new Vector2(u * u * u * x0 + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x3,
                                   u * u * u * y0 + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t * t * t * y3);
            }
            return p;
        }

        private void DrawIcon(DestinationKind kind, Vector2 centre, float size, Color colour)
        {
            if (!IconLines.ContainsKey(kind)) return;
            Paint(centre, 0f, Icon(kind, size), colour);
        }

        private Mask Icon(DestinationKind kind, float size)
        {
            int px = Mathf.CeilToInt(size) + 2;
            string key = $"i|{kind}|{px}";
            if (_masks.TryGetValue(key, out var mask)) return mask;

            const float halfStroke = 1.3f;   // in icon units
            float k = size / 28f;            // pixels per icon unit
            var lines = IconLines[kind];
            var pixels = new Color32[px * px];
            for (int j = 0; j < px; j++)
            for (int i = 0; i < px; i++)
            {
                var u = new Vector2((i + 0.5f - px / 2f) / k, (px / 2f - j - 0.5f) / k);   // icon units, y down
                float d = float.MaxValue;
                foreach (var line in lines)
                    for (int n = 1; n < line.Length; n++) d = Mathf.Min(d, SegmentDistance(u, line[n - 1], line[n]));
                float a = Mathf.Clamp01((halfStroke - d) * k + 0.5f);
                pixels[j * px + i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            mask = new Mask { Tex = MakeTexture(px, px, pixels), Box = new Rect(-px / 2f, -px / 2f, px, px) };
            _masks[key] = mask;
            return mask;
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float len = ab.sqrMagnitude;
            float t = len > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
