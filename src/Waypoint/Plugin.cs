using System;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace Waypoint
{
    // Client-side only: Waypoint registers no network objects and sends nothing,
    // so players without it can still join a lobby that has it, and the other way round.
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(LethalConfigGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LethalSettingsGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LobbyCompatibilityGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "Phunkyio.Waypoint";   // also names the config file: BepInEx/config/Phunkyio.Waypoint.cfg
        public const string Name = "Waypoint";
        public const string Version = BuildInfo.Version;   // set once, in Waypoint.csproj <Version>

        // GUIDs of the optional mods. They also order loading: [BepInDependency] makes BepInEx load them first.
        // HasPlugin also matches loosely by name, which only helps detection (not load order) if a GUID is out of date.
        internal const string LethalConfigGuid = "ainavt.lc.lethalconfig";
        internal const string LethalSettingsGuid = "com.willis.lc.lethalsettings";
        internal const string LobbyCompatibilityGuid = "BMX.LobbyCompatibility";

        internal static ManualLogSource Log;
        internal static WaypointConfig Settings;

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            Settings = new WaypointConfig(Config);

            _harmony = new Harmony(Guid);
            PatchLookInput();

            // Lethal Company is known to destroy the BepInEx manager object, so Waypoint
            // keeps its own hidden object alive across scenes.
            var host = new GameObject("Waypoint");
            host.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(host);
            host.AddComponent<WaypointController>();

            TryIntegration("LobbyCompatibility", LobbyCompatibilityGuid, "lobbycompatibility",
                () => Integrations.LobbyCompat.Register());
            TryIntegration("LethalConfig", LethalConfigGuid, "lethalconfig",
                () => Integrations.LethalConfigMenu.Register(Settings));
            TryIntegration("LethalSettings", LethalSettingsGuid, "lethalsettings",
                () => Integrations.LethalSettingsMenu.Register(Settings));

            Log.LogInfo($"{Name} {Version} loaded. Hold {Settings.WheelKey.Value} to open the wheel.");
        }

        // While the wheel is open the mouse picks a slice, so the camera must not turn.
        private void PatchLookInput()
        {
            var look = AccessTools.Method(typeof(PlayerControllerB), "PlayerLookInput");
            if (look == null)
            {
                Log.LogWarning("PlayerControllerB.PlayerLookInput not found: the camera will turn while the wheel is open.");
                return;
            }
            _harmony.Patch(look, prefix: new HarmonyMethod(typeof(Plugin), nameof(LookInputPrefix)));
        }

        private static bool LookInputPrefix() => !WheelUI.IsOpen;

        private static bool HasPlugin(string guid, string nameFragment)
        {
            if (Chainloader.PluginInfos.ContainsKey(guid)) return true;
            return Chainloader.PluginInfos.Keys.Any(k => k.IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                || Chainloader.PluginInfos.Values.Any(p => p.Metadata.Name.IndexOf(nameFragment, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // Each integration lives in its own class, so its DLL is only loaded when the mod is present.
        private static void TryIntegration(string label, string guid, string nameFragment, Action register)
        {
            if (!HasPlugin(guid, nameFragment)) return;
            try
            {
                register();
                Log.LogInfo($"{label} found: Waypoint settings added to it.");
            }
            catch (Exception e)
            {
                Log.LogWarning($"{label} found, but adding Waypoint to it failed: {e.GetType().Name}: {e.Message}");
            }
        }
    }
}
