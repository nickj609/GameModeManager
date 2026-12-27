// Included libraries
using MapChooserAPI;
using System.Runtime.CompilerServices;
using CounterStrikeSharp.API.Core.Capabilities;

// Declare namespace
namespace GameModeManager.Integrations.GG1MapChooser
{
    // Define class
    // GG1MapChooser's public API (capability ggmc:api), compiled against the bundled ggmcAPI.dll. The only class that names
    // ggmcAPI's types: CounterStrikeSharp loads shared/ggmcAPI/ggmcAPI.dll when one of these methods first runs, and without
    // that file it throws there, which GG1Internals catches (MissingApi). Everything else holds the API as an object.
    internal static class GG1Api
    {
        // Define class methods
        // GG1's API object (the newest copy's, after a reload), or null when GG1MapChooser isn't loaded
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static object? Find() => PluginBinding.Capability(new PluginCapability<MCIAPI>("ggmc:api"));

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool VoteInProgress(object api) => ((MCIAPI)api).GGMC_IsVoteInProgress();

        // ggmcAPI.dll isn't installed, or is a version without what's used here
        public static bool MissingApi(Exception ex) =>
            ex is FileNotFoundException or FileLoadException or TypeLoadException or MissingMemberException or BadImageFormatException;
    }
}
