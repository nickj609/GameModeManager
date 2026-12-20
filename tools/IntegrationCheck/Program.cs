// Checks that every member GameModeManager uses in another plugin's code (src/GameModeManager/Common/PluginContracts.cs) is
// in that plugin's DLL with the same kind, type and signature, so an update that renames or changes one fails here instead
// of on a server. The DLLs are read as metadata (MetadataLoadContext): nothing in them is loaded or run. It's the same
// PluginMember.Find the plugin runs when it binds, so the two always agree.
//
//   dotnet run --project tools/IntegrationCheck -c Release -- [--server <dir>] [--css <file>] [--bundle <dir>]
//
// With no options: the plugins in GameModeManager's bundle and the CounterStrikeSharp package it builds against. Plugins it
// doesn't bundle (CS2-SimpleAdmin, PMM_SimpleAdmin, cs2-store, VIPCore, MatchZy) are skipped.
//   --server <dir>  A server's addons/counterstrikesharp folder, or a copy of it: every plugin there, and its CounterStrikeSharp
//   --css <file>    Another CounterStrikeSharp.API.dll, such as a new release's
//   --bundle <dir>  Another bundle's addons/counterstrikesharp folder
// Exit code 1 when a member is missing or changed (GitHub shows each as an error), 2 for wrong options.

// Included libraries
using System.Reflection;
using System.Runtime.InteropServices;
using GameModeManager.Common;

string? server = null, css = null, bundle = null;
for (int i = 0; i < args.Length; i++)
{
    string option = args[i];
    string? value = i + 1 < args.Length ? args[++i] : null;
    if (value == null || !(option is "--server" or "--css" or "--bundle"))
    {
        Console.Error.WriteLine("Usage: IntegrationCheck [--server <addons/counterstrikesharp>] [--css <CounterStrikeSharp.API.dll>] [--bundle <addons/counterstrikesharp>]");
        return 2;
    }
    string path = Path.GetFullPath(value);
    if (option == "--css" ? !File.Exists(path) : !Directory.Exists(path))
    {
        Console.Error.WriteLine($"{option}: {path} isn't there");
        return 2;
    }
    if (option == "--server")
        server = path;
    else if (option == "--css")
        css = path;
    else
        bundle = path;
}

bundle ??= FindBundle();
if (server == null && bundle == null)
{
    Console.Error.WriteLine("No bundle/csgo/addons/counterstrikesharp above this folder: run from GameModeManager's repo, or pass --bundle or --server");
    return 2;
}

// Plugins come from the server when one is named, else from the bundle; CounterStrikeSharp from --css, else the server's, else
// the package this tool references
string root = server ?? bundle!;
string toolFolder = AppContext.BaseDirectory;
css ??= server != null && File.Exists(Path.Combine(server, CssMembers.Contract.File)) ? Path.Combine(server, CssMembers.Contract.File)
    : Path.Combine(toolFolder, "CounterStrikeSharp.API.dll");

// Every DLL the plugins may name, so their members' types resolve: this tool's (CounterStrikeSharp's own dependencies), the
// plugins', the CounterStrikeSharp checked and the .NET runtime's. One file per name, as two builds of one version can't
// both be read: a later source replaces an earlier one, and the runtime's own always win. A server's own .NET runtime
// (addons/counterstrikesharp/dotnet) isn't read.
var dlls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
void AddDlls(IEnumerable<string> files)
{
    foreach (string file in files.Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains("runtimes")))
        dlls[Path.GetFileName(file)] = file;
}
IEnumerable<string> Dlls(string folder, SearchOption depth) => Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.dll", depth) : Enumerable.Empty<string>();
AddDlls(Dlls(toolFolder, SearchOption.TopDirectoryOnly));
AddDlls(new[] { "plugins", "shared", "api" }.SelectMany(folder => Dlls(Path.Combine(root, folder), SearchOption.AllDirectories)));
AddDlls(new[] { css });
AddDlls(Dlls(RuntimeEnvironment.GetRuntimeDirectory(), SearchOption.TopDirectoryOnly));

using var context = new MetadataLoadContext(new PathAssemblyResolver(dlls.Values));
int failures = 0;

// CounterStrikeSharp first: the plugins' references to it then resolve to the copy checked
foreach (PluginContract contract in PluginContracts.All.OrderBy(contract => contract.Source != ContractSource.CounterStrikeSharp))
{
    string? file = contract.Source switch
    {
        ContractSource.CounterStrikeSharp => css,
        ContractSource.Bundle => Path.Combine(root, contract.File),
        _ => server != null ? Path.Combine(server, contract.File) : null
    };
    if (file == null)
    {
        Console.WriteLine($"skipped: {contract.Plugin} isn't bundled ({contract.File}); check a server's copy with --server");
        continue;
    }
    // Kus's mode cfgs load some plugins, such as MatchZy, from plugins/disabled (css_plugins load)
    if (!File.Exists(file) && server != null && contract.File.StartsWith("plugins/", StringComparison.Ordinal)
        && Path.Combine(server, "plugins", "disabled", contract.File["plugins/".Length..]) is var disabled && File.Exists(disabled))
        file = disabled;
    if (!File.Exists(file))
    {
        // A server needn't have every plugin; the bundle and CounterStrikeSharp must be there
        if (server != null && contract.Source != ContractSource.CounterStrikeSharp)
            Console.WriteLine($"not installed: {contract.Plugin} ({contract.File})");
        else
            Fail($"{contract.Plugin}: {file} isn't there");
        continue;
    }

    Assembly assembly;
    try
    {
        assembly = context.LoadFromAssemblyPath(file);
    }
    catch (Exception ex) when (ex is BadImageFormatException or FileLoadException or IOException)
    {
        Fail($"{contract.Plugin}: {file} can't be read ({ex.Message})");
        continue;
    }

    string version = VersionOf(assembly);
    List<string> problems = new();
    foreach (PluginMember member in contract.Members)
    {
        string problem;
        try
        {
            Type? type = assembly.GetType(member.Type, throwOnError: false);
            if (type == null)
                problem = $"is missing (no type {member.Type})";
            else if (member.Find(type, out problem) != null)
                continue;
        }
        catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or TypeLoadException or BadImageFormatException)
        {
            problem = $"can't be read ({ex.GetType().Name}: {ex.Message})";
        }
        problems.Add($"{member.Label} ({member.Shape}) {problem}: needed for {string.Join("; ", contract.FeaturesOf(member).Select(feature => feature.Name))}");
    }

    string where = file.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? Path.GetRelativePath(root, file).Replace('\\', '/') : Path.GetFileName(file);
    if (problems.Count == 0)
        Console.WriteLine($"ok: {contract.Plugin} {version}, {contract.Members.Count} members ({where})");
    foreach (string problem in problems)
        Fail($"{contract.Plugin} {version}: {problem}");
}

if (failures > 0)
    Console.WriteLine($"{failures} problem(s): update the member lists in src/GameModeManager (see Common/PluginContracts.cs) and the code that uses them, or keep the plugin's older version.");
return failures > 0 ? 1 : 0;

// One problem, shown by GitHub as an error
void Fail(string message)
{
    Console.WriteLine($"::error::{message}");
    failures++;
}

// The bundle's addons/counterstrikesharp in this folder or one above it
static string? FindBundle()
{
    for (DirectoryInfo? folder = new(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
    {
        string path = Path.Combine(folder.FullName, "bundle", "csgo", "addons", "counterstrikesharp");
        if (Directory.Exists(path))
            return path;
    }
    return null;
}

// Its informational version (a release's own), else its assembly version
static string VersionOf(Assembly assembly)
{
    CustomAttributeData? informational = assembly.GetCustomAttributesData()
        .FirstOrDefault(attribute => attribute.AttributeType.FullName == "System.Reflection.AssemblyInformationalVersionAttribute");
    if (informational?.ConstructorArguments.FirstOrDefault().Value is string { Length: > 0 } text)
        return text.Split('+')[0];
    return assembly.GetName().Version?.ToString() ?? "(no version)";
}
