using System.Runtime.CompilerServices;
using LobbyCompatibility.Enums;
using LobbyCompatibility.Features;

namespace Waypoint.Integrations
{
    // Tells LobbyCompatibility that Waypoint is client-only, so lobby lists don't flag a mismatch
    // when some players have it and others don't. Only called when LobbyCompatibility is installed.
    internal static class LobbyCompat
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Register()
        {
            PluginHelper.RegisterPlugin(Plugin.Guid, new System.Version(Plugin.Version),
                CompatibilityLevel.ClientOnly, VersionStrictness.None);
        }
    }
}
