using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Waypoint
{
    // Ties it together: reads the wheel key, keeps every active line up to date,
    // and draws the wheel and the readout.
    //
    // Each destination kind (ship, main entrance, closest exit, loot, teammate) is its own
    // line with its own colour, and they can all be on at once. Picking one on the wheel turns it on;
    // picking it again turns it off. Picking a different teammate or loot item moves that line.
    internal class WaypointController : MonoBehaviour
    {
        private class ActiveLine
        {
            public Destination Destination;
            public Route Route;
            public readonly PathLine Line = new PathLine();
            public float Since;
            public float NextRefresh;
            public bool Hidden;           // close to the destination: hidden, but still on
        }

        // Fixed order, so the readout doesn't jump around.
        private static readonly DestinationKind[] Order =
        {
            DestinationKind.ClosestExit, DestinationKind.MainEntrance, DestinationKind.Ship,
            DestinationKind.ClosestLoot, DestinationKind.Teammate
        };

        private InputAction _wheelKey;
        private readonly WheelUI _wheel = new WheelUI();
        private readonly OffScreenArrows _arrows = new OffScreenArrows();
        private readonly List<OffScreenArrows.Target> _arrowTargets = new List<OffScreenArrows.Target>();
        private readonly Dictionary<DestinationKind, ActiveLine> _lines = new Dictionary<DestinationKind, ActiveLine>();

        private string _toast;
        private float _toastUntil;

        // ---------- what the wheel asks about ----------

        internal bool AnyActive => _lines.Count > 0;
        internal bool IsActive(DestinationKind kind) => _lines.ContainsKey(kind);
        internal PlayerControllerB ActiveTeammate => _lines.TryGetValue(DestinationKind.Teammate, out var l) ? l.Destination.Teammate : null;
        internal string ActiveTeammateName => _lines.TryGetValue(DestinationKind.Teammate, out var l) ? l.Destination.TeammateName : null;
        internal GrabbableObject ActiveLoot => _lines.TryGetValue(DestinationKind.ClosestLoot, out var l) ? l.Destination.LootItem : null;

        private void Awake()
        {
            string binding = Plugin.Settings.WheelKey.Value;
            _wheelKey = new InputAction("Waypoint wheel", InputActionType.Button, binding);
            _wheelKey.Enable();
            if (_wheelKey.controls.Count == 0)
                Plugin.Log.LogWarning($"WheelKey \"{binding}\" doesn't match any key yet; it may bind once that device is connected.");
        }

        private void OnDestroy()
        {
            _wheelKey?.Disable();
            _wheelKey?.Dispose();
            ClearAll();
            _wheel.Cancel();   // never leave the camera locked by a wheel that can't close any more
        }

        // Turns every line off for good and frees its objects.
        private void ClearAll()
        {
            foreach (var l in _lines.Values) l.Line.Dispose();
            _lines.Clear();
        }

        private void Remove(DestinationKind kind)
        {
            if (!_lines.TryGetValue(kind, out var l)) return;
            l.Line.Dispose();
            _lines.Remove(kind);
        }

        private static PlayerControllerB Me()
        {
            var gnm = GameNetworkManager.Instance;
            return gnm != null ? gnm.localPlayerController : null;
        }

        // On a moon, not in orbit.
        private static bool OnMoon()
        {
            var sor = StartOfRound.Instance;
            return sor != null && !sor.inShipPhase && RoundManager.Instance != null;
        }

        // Don't open the wheel over the terminal, chat or the pause menu.
        private static bool Busy(PlayerControllerB me)
        {
            return me.inTerminalMenu || me.isTypingChat
                   || (me.quickMenuManager != null && me.quickMenuManager.isMenuOpen);
        }

        private void Update()
        {
            var me = Me();
            if (me == null)
            {
                // Not in a game (main menu, or between lobbies): lines from this lobby don't carry over.
                if (WheelUI.IsOpen) _wheel.Cancel();
                if (_lines.Count > 0) ClearAll();
                return;
            }
            bool alive = OnMoon() && !me.isPlayerDead;
            if (!alive)
            {
                // In orbit or dead: hide the lines but keep them on, so an exit line is back next round.
                if (WheelUI.IsOpen) _wheel.Cancel();
                foreach (var l in _lines.Values) { l.Line.Hide(); l.Route = null; }
                return;
            }

            bool held = _wheelKey.IsPressed();
            if (WheelUI.IsOpen)
            {
                if (Busy(me)) _wheel.Cancel();
                else if (held) _wheel.Tick(Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero);
                else Apply(_wheel.Close(), me);
            }
            else if (held && !Busy(me) && _wheelKey.WasPressedThisFrame())
            {
                _wheel.Open(me, this);
            }

            foreach (var kind in Order)
                if (_lines.TryGetValue(kind, out var line)) Follow(kind, line, me);
        }

        private void Apply(WheelUI.Choice choice, PlayerControllerB me)
        {
            if (choice == null) return;
            if (choice.Clear)
            {
                ClearAll();
                Toast("All waypoints off");
                return;
            }

            var d = choice.Destination;
            if (_lines.TryGetValue(d.Kind, out var existing))
            {
                bool sameTarget =
                    // A null teammate or loot item means the first-ring slot itself: that always turns the line off.
                    // Same player object and same name: the game reuses player objects when someone takes a slot.
                    d.Kind == DestinationKind.Teammate ? d.Teammate == null
                        || (existing.Destination.Teammate == d.Teammate && existing.Destination.TeammateName == d.TeammateName) :
                    d.Kind == DestinationKind.ClosestLoot ? d.LootItem == null || existing.Destination.LootItem == d.LootItem :
                    true;
                if (sameTarget)
                {
                    Remove(d.Kind);
                    Toast($"{LabelOf(existing)} off");
                    return;
                }
                // A different teammate or loot item: move this line to it.
                existing.Destination = d;
                existing.Since = Time.time;
                existing.NextRefresh = 0f;
                Follow(d.Kind, existing, me);
                return;
            }

            // The first-ring Teammate slot only ever means "turn off"; if the line already went (timeout), do nothing.
            if (d.Kind == DestinationKind.Teammate && d.Teammate == null) return;

            var line = new ActiveLine { Destination = d, Since = Time.time };
            _lines[d.Kind] = line;
            Follow(d.Kind, line, me);
        }

        private void Follow(DestinationKind kind, ActiveLine l, PlayerControllerB me)
        {
            var timeout = Plugin.Settings.TimeoutSeconds.Value;
            if (timeout > 0f && Time.time - l.Since > timeout)
            {
                Remove(kind);
                return;
            }
            if (Time.time < l.NextRefresh) return;
            l.NextRefresh = Time.time + Plugin.Settings.RefreshSeconds.Value;

            // When the loot this line points at is picked up (by anyone),
            // Router.Resolve moves it on to the next closest loot.
            var before = l.Destination.LootItem;
            l.Route = Router.Resolve(l.Destination, me);
            if (kind == DestinationKind.ClosestLoot && before != null && l.Destination.LootItem != before)
                Toast(l.Destination.LootItem != null ? $"Next loot: {l.Route.Label}" : "No loot left inside");

            if (!l.Route.Found) { l.Line.Hide(); return; }

            l.Hidden = Near(kind, me, l.Route);
            if (l.Hidden) { l.Line.Hide(); return; }
            l.Line.Show(l.Route.Leg, l.Route.GapEnd, Plugin.Settings.Colours[kind].Value, Plugin.Settings.LineWidth.Value);
        }

        // Close enough that the line is in the way. Loot lines never hide: you still have to find the item.
        private static bool Near(DestinationKind kind, PlayerControllerB me, Route r)
        {
            if (kind == DestinationKind.ClosestLoot) return false;
            if (kind == DestinationKind.Ship) return me.isInHangarShipRoom;
            if (r.GoalInside != me.isInsideFactory) return false;
            return Vector3.Distance(me.transform.position, r.Goal) <= Plugin.Settings.ArrivalDistance.Value;
        }

        private static string LabelOf(ActiveLine l)
        {
            if (l.Route != null && !string.IsNullOrEmpty(l.Route.Label)) return l.Route.Label;
            switch (l.Destination.Kind)
            {
                case DestinationKind.Ship: return "Ship";
                case DestinationKind.MainEntrance: return "Main entrance";
                case DestinationKind.ClosestExit: return "Closest exit";
                case DestinationKind.ClosestLoot: return "Loot";
                default: return l.Destination.Teammate != null ? l.Destination.Teammate.playerUsername : "Teammate";
            }
        }

        private void Toast(string message)
        {
            _toast = message;
            _toastUntil = Time.time + 3f;
        }

        // ---------- GUI ----------

        private void DrawArrows()
        {
            if (!Plugin.Settings.OffScreenArrows.Value || WheelUI.IsOpen || _lines.Count == 0) return;
            var me = Me();
            if (me == null || me.isPlayerDead || !OnMoon() || me.gameplayCamera == null) return;

            _arrowTargets.Clear();
            foreach (var kind in Order)
            {
                if (!_lines.TryGetValue(kind, out var l) || l.Hidden || l.Route == null || !l.Route.Found) continue;
                _arrowTargets.Add(new OffScreenArrows.Target
                {
                    Point = OffScreenArrows.AheadPoint(l.Route),
                    Colour = Plugin.Settings.Colours[kind].Value,
                    Label = l.Route.Label
                });
            }
            _arrows.Draw(me.gameplayCamera, _arrowTargets);
        }

        private GUIStyle _readout;

        private void OnGUI()
        {
            // OnGUI runs several times a frame (layout, input, repaint). Everything here only draws.
            if (Event.current.type != EventType.Repaint) return;

            _wheel.Draw();
            DrawArrows();

            var parts = new List<string>();
            if (Plugin.Settings.ShowReadout.Value)
            {
                foreach (var kind in Order)
                {
                    if (!_lines.TryGetValue(kind, out var l) || l.Route == null) continue;
                    string hex = ColorUtility.ToHtmlStringRGB(Plugin.Settings.Colours[kind].Value);
                    string what = l.Route.Found ? (l.Hidden ? "here" : l.Route.DistanceText()) : l.Route.Problem;
                    parts.Add($"<color=#{hex}>●</color> {l.Route.Label} · {what}");
                }
            }
            bool showToast = _toast != null && Time.time < _toastUntil;
            if (parts.Count == 0 && !showToast) return;

            if (_readout == null)
            {
                _readout = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, richText = true };
                _readout.normal.textColor = Color.white;
            }
            float s = Screen.height / 1080f;
            _readout.fontSize = Mathf.RoundToInt(20 * s);
            if (parts.Count > 0)
                GUI.Label(new Rect(0, Screen.height - 120 * s, Screen.width, 30 * s), string.Join("     ", parts), _readout);
            if (showToast)
                GUI.Label(new Rect(0, Screen.height - 155 * s, Screen.width, 30 * s), _toast, _readout);
        }
    }
}
