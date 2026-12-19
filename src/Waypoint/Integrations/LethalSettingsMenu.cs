using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using LethalSettings.UI;
using LethalSettings.UI.Components;
using TMPro;

namespace Waypoint.Integrations
{
    // Adds Waypoint to LethalSettings' "Mod Settings" page, when it's installed.
    // Changes are written straight to the BepInEx config file, so both menus and the file stay in step.
    internal static class LethalSettingsMenu
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Register(WaypointConfig s)
        {
            var items = new List<MenuComponent>
            {
                new LabelComponent { Text = $"Wheel key: {s.WheelKey.Value} (change it in the config file or LethalConfig; needs a restart)" },
                new SliderComponent
                {
                    Text = "Wheel sensitivity", MinValue = 0.2f, MaxValue = 3f, Value = s.WheelSensitivity.Value,
                    OnValueChanged = (self, v) => s.WheelSensitivity.Value = v
                },
                new SliderComponent
                {
                    Text = "Names per ring", MinValue = 4, MaxValue = 16, WholeNumbers = true, Value = s.NamesPerRing.Value,
                    OnValueChanged = (self, v) => s.NamesPerRing.Value = (int)v
                },
                new SliderComponent
                {
                    Text = "Wheel opacity (0.1 see-through, 1 solid)", MinValue = 0.1f, MaxValue = 1f, Value = s.WheelOpacity.Value,
                    OnValueChanged = (self, v) => s.WheelOpacity.Value = v
                },
            };

            // A colour for each destination's line.
            foreach (var colour in s.Colours.Values)
            {
                // The current colour is passed as the same object as its entry in the list, so the dropdown
                // shows it selected whether it matches options by object or by text.
                var options = Enum.GetNames(typeof(LineColorPreset)).Select(n => new TMP_Dropdown.OptionData(n)).ToList();
                var current = options.First(o => o.text == colour.Preset.Value.ToString());
                var c = colour;
                items.Add(new DropdownComponent
                {
                    Text = $"{Capital(c.Name)} line colour",
                    Options = options,
                    Value = current,
                    OnValueChanged = (self, option) =>
                    {
                        if (Enum.TryParse(option.text, out LineColorPreset p)) c.Preset.Value = p;
                    }
                });
                items.Add(new InputComponent
                {
                    Placeholder = $"Custom {c.Name} colour, e.g. #3CE6FF (pick Custom above)",
                    Value = c.Custom.Value,
                    OnValueChanged = (self, text) => c.Custom.Value = text
                });
            }

            items.Add(new SliderComponent
            {
                Text = "Line width", MinValue = 0.02f, MaxValue = 0.4f, Value = s.LineWidth.Value,
                OnValueChanged = (self, v) => s.LineWidth.Value = v
            });
            items.Add(new SliderComponent
            {
                Text = "Recalculate lines every (s)", MinValue = 0.1f, MaxValue = 3f, Value = s.RefreshSeconds.Value,
                OnValueChanged = (self, v) => s.RefreshSeconds.Value = v
            });
            items.Add(new SliderComponent
            {
                Text = "Line timeout (s, 0 = stays until turned off)", MinValue = 0, MaxValue = 300, WholeNumbers = true, Value = s.TimeoutSeconds.Value,
                OnValueChanged = (self, v) => s.TimeoutSeconds.Value = v
            });
            items.Add(new SliderComponent
            {
                Text = "Hide a line within (m) of its destination", MinValue = 1, MaxValue = 10, Value = s.ArrivalDistance.Value,
                OnValueChanged = (self, v) => s.ArrivalDistance.Value = v
            });
            items.Add(new SliderComponent
            {
                Text = "Loot items checked (Nearer / Further step through these)", MinValue = 2, MaxValue = 40, WholeNumbers = true, Value = s.LootCandidates.Value,
                OnValueChanged = (self, v) => s.LootCandidates.Value = (int)v
            });
            items.Add(new ToggleComponent
            {
                Text = "Show destinations and distances on screen", Value = s.ShowReadout.Value,
                OnValueChanged = (self, v) => s.ShowReadout.Value = v
            });
            items.Add(new ToggleComponent
            {
                Text = "Arrows at the screen edge when a line is behind you", Value = s.OffScreenArrows.Value,
                OnValueChanged = (self, v) => s.OffScreenArrows.Value = v
            });

            ModMenu.RegisterMod(new ModMenu.ModSettingsConfig
            {
                Name = Plugin.Name,
                Id = Plugin.Guid,
                Version = Plugin.Version,
                Description = "Draws walking paths to the ship, exits, loot or a teammate, each in its own colour. Client-side only.",
                MenuComponents = items.ToArray()
            });
        }

        private static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);
    }
}
