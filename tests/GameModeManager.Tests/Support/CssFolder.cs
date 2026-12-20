using System.Globalization;
using GameModeManager.Common;

namespace GameModeManager.Tests.Support;

// Other plugins' files where GameModeManager looks for them: under PluginDatabase.CssRoot, the folder above the one
// CounterStrikeSharp.API.dll is loaded from. In tests that's this project's bin/<Configuration>, so they stay in the build
// output. Each test class writes only its own plugin's folder (classes run in parallel), and the files go when it's disposed.
public sealed class CssFolder : IDisposable
{
    private readonly List<string> _written = new();

    public CssFolder()
    {
        // Never anywhere but beside the tests (were CounterStrikeSharp loaded from the NuGet cache, say)
        string tests = Path.GetDirectoryName(typeof(CssFolder).Assembly.Location)!;
        string expected = Path.GetFullPath(Path.Combine(tests, ".."));
        if (!Path.TrimEndingDirectorySeparator(PluginDatabase.CssRoot).Equals(Path.TrimEndingDirectorySeparator(expected), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"PluginDatabase.CssRoot is {PluginDatabase.CssRoot}, not {expected}: the tests won't write there.");
    }

    // A file at a path relative to the counterstrikesharp folder, like "configs/plugins/K4-System/k4-system.jsonc"
    public string Write(string relativePath, string content)
    {
        string path = Path.Combine(PluginDatabase.CssRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        if (!_written.Contains(path))
            _written.Add(path);
        return path;
    }

    public void Dispose()
    {
        foreach (string path in _written)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // Left in bin/: the next run writes it again
            }
        }
    }
}

// Runs a test in one culture and puts the old one back: number and date formats shouldn't depend on the machine
public sealed class CultureScope : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture, _uiCulture = CultureInfo.CurrentUICulture;

    public CultureScope(string name)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = name.Length == 0 ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(name);
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
    }
}
