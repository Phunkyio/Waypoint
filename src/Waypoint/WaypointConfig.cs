using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace Waypoint
{
    // Line colours to pick from in the menus. Custom uses that destination's own hex code.
    public enum LineColorPreset { Cyan, Green, Yellow, Orange, Red, Pink, Purple, Blue, White, Custom }

    // One destination's colour: a preset, or a custom hex code when the preset is Custom.
    public class LineColourSetting
    {
        public readonly string Name;
        public readonly ConfigEntry<LineColorPreset> Preset;
        public readonly ConfigEntry<string> Custom;

        public LineColourSetting(ConfigFile cfg, string key, string name, LineColorPreset preset)
        {
            Name = name;
            Preset = cfg.Bind("Colours", key, preset,
                $"Colour of the {name} line. Pick Custom to use your own hex code from {key}Custom.");
            Custom = cfg.Bind("Colours", key + "Custom", WaypointConfig.PresetHex(preset),
                $"Custom colour of the {name} line, as a hex code such as #3CE6FF. Used when {key} is Custom.");
        }

        // Read every time the line is redrawn, so a colour change shows straight away.
        public Color Value
        {
            get
            {
                string hex = Preset.Value == LineColorPreset.Custom ? Custom.Value : WaypointConfig.PresetHex(Preset.Value);
                if (!hex.StartsWith("#")) hex = "#" + hex;
                return ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.white;
            }
        }
    }

    // Settings live in a BepInEx config file (BepInEx/config/Phunkyio.Waypoint.cfg)
    // and are also shown in LethalConfig and LethalSettings when either is installed.
    // Every setting and its default is listed in README.md § Settings.
    public class WaypointConfig
    {
        public readonly ConfigEntry<string> WheelKey;
        public readonly ConfigEntry<float> WheelSensitivity;
        public readonly ConfigEntry<int> NamesPerRing;
        public readonly ConfigEntry<float> WheelOpacity;

        // Every destination is its own line, with its own colour.
        public readonly Dictionary<DestinationKind, LineColourSetting> Colours = new Dictionary<DestinationKind, LineColourSetting>();

        public readonly ConfigEntry<float> LineWidth;
        public readonly ConfigEntry<float> RefreshSeconds;
        public readonly ConfigEntry<float> TimeoutSeconds;
        public readonly ConfigEntry<float> ArrivalDistance;
        public readonly ConfigEntry<bool> ShowReadout;
        public readonly ConfigEntry<bool> OffScreenArrows;

        public readonly ConfigEntry<int> LootCandidates;

        public WaypointConfig(ConfigFile cfg)
        {
            WheelKey = cfg.Bind("Controls", "WheelKey", "<Keyboard>/y",
                "Hold this to open the wheel; release to choose. Unity Input System path, e.g. <Keyboard>/y, <Keyboard>/h, <Mouse>/middleButton. Takes effect after a restart.");
            WheelSensitivity = cfg.Bind("Controls", "WheelSensitivity", 1f,
                new ConfigDescription("How far the mouse moves the wheel's pointer.", new AcceptableValueRange<float>(0.2f, 3f)));
            NamesPerRing = cfg.Bind("Wheel", "NamesPerRing", 8,
                new ConfigDescription("Teammate names that fit on the second ring before a third ring starts.", new AcceptableValueRange<int>(4, 16)));
            WheelOpacity = cfg.Bind("Wheel", "Opacity", 0.3f,
                new ConfigDescription("How solid the wheel's slices are: 0.1 is almost see-through, 1 is solid. The card in the middle is always solid.", new AcceptableValueRange<float>(0.1f, 1f)));

            Colours[DestinationKind.Ship] = new LineColourSetting(cfg, "Ship", "ship", LineColorPreset.Cyan);
            Colours[DestinationKind.MainEntrance] = new LineColourSetting(cfg, "MainEntrance", "main entrance", LineColorPreset.Green);
            Colours[DestinationKind.ClosestExit] = new LineColourSetting(cfg, "ClosestExit", "closest exit", LineColorPreset.Yellow);
            Colours[DestinationKind.ClosestLoot] = new LineColourSetting(cfg, "Loot", "loot", LineColorPreset.Orange);
            Colours[DestinationKind.Teammate] = new LineColourSetting(cfg, "Teammate", "teammate", LineColorPreset.Pink);

            LineWidth = cfg.Bind("Line", "Width", 0.08f,
                new ConfigDescription("Width of the path lines in metres.", new AcceptableValueRange<float>(0.02f, 0.4f)));
            RefreshSeconds = cfg.Bind("Line", "RefreshSeconds", 0.5f,
                new ConfigDescription("How often each line is recalculated from where you stand.", new AcceptableValueRange<float>(0.1f, 3f)));
            TimeoutSeconds = cfg.Bind("Line", "TimeoutSeconds", 0f,
                new ConfigDescription("Turn a line off after this many seconds. 0 keeps it until you turn it off.", new AcceptableValueRange<float>(0f, 300f)));
            ArrivalDistance = cfg.Bind("Line", "ArrivalDistance", 3f,
                new ConfigDescription("A line hides while you are this close (metres) to its destination, and comes back when you walk away. Loot lines don't hide.", new AcceptableValueRange<float>(1f, 10f)));
            ShowReadout = cfg.Bind("Line", "ShowReadout", true, "Show each line's destination and walking distance at the bottom of the screen.");
            OffScreenArrows = cfg.Bind("Line", "OffScreenArrows", true, "When a line heads off behind you or out of view, show an arrow at the left or right edge of the screen saying which way to turn.");

            LootCandidates = cfg.Bind("Paths", "LootCandidates", 16,
                new ConfigDescription("Loot: how many of the nearest items (straight line) get a full walking-distance check. Nearer and Further step through these.", new AcceptableValueRange<int>(2, 40)));
        }

        public static string PresetHex(LineColorPreset p)
        {
            switch (p)
            {
                case LineColorPreset.Green: return "#4CFF6A";
                case LineColorPreset.Yellow: return "#FFE14C";
                case LineColorPreset.Orange: return "#FF9A3C";
                case LineColorPreset.Red: return "#FF4C4C";
                case LineColorPreset.Pink: return "#FF6FD8";
                case LineColorPreset.Purple: return "#A97BFF";
                case LineColorPreset.Blue: return "#4C8DFF";
                case LineColorPreset.White: return "#FFFFFF";
                default: return "#3CE6FF";
            }
        }
    }
}
