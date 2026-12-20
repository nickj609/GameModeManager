// Included libraries
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Configuration
{
    // Define class
    // The folders GameModeManager.json points at, checked when it loads, so a server that's missing one still starts
    public static class ConfigFiles
    {
        // Define class methods
        // The settings folder, made empty when it isn't there: the !settings menu stays empty until it has cfgs. False, with a
        // warning, when it isn't there and can't be made (no settings then, as without the folder).
        public static bool EnsureSettingsFolder(string folder, ILogger logger)
        {
            if (Directory.Exists(folder))
                return true;

            try
            {
                Directory.CreateDirectory(folder);
                logger.LogWarning("The settings folder {Folder} wasn't there, so it was made, empty. Put your settings' cfgs in it (enable_<name>.cfg and disable_<name>.cfg), or set Settings.Folder in GameModeManager.json to the folder they're in.", folder);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                logger.LogWarning("The settings folder {Folder} isn't there and couldn't be made ({Error}): there are no settings until it is.", folder, error.Message);
                return false;
            }
        }
    }
}
