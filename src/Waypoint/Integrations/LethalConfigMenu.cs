using System.Runtime.CompilerServices;
using LethalConfig;
using LethalConfig.ConfigItems;
using LethalConfig.ConfigItems.Options;

namespace Waypoint.Integrations
{
    // Shows Waypoint's settings in LethalConfig, when it's installed.
    internal static class LethalConfigMenu
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Register(WaypointConfig s)
        {
            LethalConfigManager.SkipAutoGen();
            LethalConfigManager.SetModDescription("Draws walking paths to the ship, exits, loot or a teammate, each in its own colour. Client-side only.");

            LethalConfigManager.AddConfigItem(new TextInputFieldConfigItem(s.WheelKey, new TextInputFieldOptions { RequiresRestart = true }));
            LethalConfigManager.AddConfigItem(new FloatSliderConfigItem(s.WheelSensitivity, new FloatSliderOptions { Min = 0.2f, Max = 3f, RequiresRestart = false }));
            LethalConfigManager.AddConfigItem(new IntSliderConfigItem(s.NamesPerRing, new IntSliderOptions { Min = 4, Max = 16, RequiresRestart = false }));
            LethalConfigManager.AddConfigItem(new FloatSliderConfigItem(s.WheelOpacity, new FloatSliderOptions { Min = 0.1f, Max = 1f, RequiresRestart = false }));

            foreach (var colour in s.Colours.Values)
            {
                LethalConfigManager.AddConfigItem(new EnumDropDownConfigItem<LineColorPreset>(colour.Preset, false));
                LethalConfigManager.AddConfigItem(new TextInputFieldConfigItem(colour.Custom, new TextInputFieldOptions { RequiresRestart = false }));
            }
            LethalConfigManager.AddConfigItem(new FloatSliderConfigItem(s.LineWidth, new FloatSliderOptions { Min = 0.02f, Max = 0.4f, RequiresRestart = false }));
            LethalConfigManager.AddConfigItem(new FloatSliderConfigItem(s.RefreshSeconds, new FloatSliderOptions { Min = 0.1f, Max = 3f, RequiresRestart = false }));
            LethalConfigManager.AddConfigItem(new FloatSliderConfigItem(s.TimeoutSeconds, new FloatSliderOptions { Min = 0f, Max = 300f, RequiresRestart = false }));
            LethalConfigManager.AddConfigItem(new FloatSliderConfigItem(s.ArrivalDistance, new FloatSliderOptions { Min = 1f, Max = 10f, RequiresRestart = false }));
            LethalConfigManager.AddConfigItem(new BoolCheckBoxConfigItem(s.ShowReadout, false));
            LethalConfigManager.AddConfigItem(new BoolCheckBoxConfigItem(s.OffScreenArrows, false));

            LethalConfigManager.AddConfigItem(new IntSliderConfigItem(s.LootCandidates, new IntSliderOptions { Min = 2, Max = 40, RequiresRestart = false }));
        }
    }
}
