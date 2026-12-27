// Checks that a GameModeManager.json loads, with the same rules as the plugin. Run by the release workflow on Kus's config,
// because that's the file most people upgrade with: dotnet run --project tools/ConfigCheck -- <path to GameModeManager.json>
using System.Text.Json;
using GameModeManager;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using GameModeManager.Configuration;

if (args.Length != 1 || !File.Exists(args[0]))
{
    Console.Error.WriteLine(args.Length == 1 ? $"There's no file {args[0]}" : "Usage: dotnet run --project tools/ConfigCheck -- <path to GameModeManager.json>");
    return 2;
}

// As CounterStrikeSharp reads it (ConfigManager): a trailing comma stops the plugin loading, and a name in the wrong case is ignored
var options = new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip };

try
{
    string text = File.ReadAllText(args[0]);
    Config config = JsonSerializer.Deserialize<Config>(text, options) ?? throw new Exception("The file is empty");
    foreach (string name in ConfigUpgrade.Unknown(JsonNode.Parse(text, documentOptions: new() { CommentHandling = JsonCommentHandling.Skip }), JsonSerializer.SerializeToNode(config)))
        Console.WriteLine($"::warning::Not a setting, so it does nothing: {name}");
    config.Validate(new WarningLogger());
    Console.WriteLine($"OK: {config.GameModes.List.Count} modes, version {config.Version}, vote style {config.Votes.Style}");
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"This config would stop GameModeManager loading: {e.Message}");
    return 1;
}

// Shows warnings without failing the check. Errors stop the load, so the catch above reports those.
class WarningLogger : ILogger
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
            Console.WriteLine($"::warning::{formatter(state, exception)}");
    }
}
