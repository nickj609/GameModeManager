// Included libraries
using System.Reflection;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // A contract's members, looked up once in the plugin's loaded code. What's missing or different is logged once, a line
    // each, with the plugin's version and the features that turn off; the rest are kept for the integration to use. A binder
    // keeps one of these until that plugin's code changes (a reload), so nothing is looked up again on each use.
    public sealed class PluginBinding
    {
        // Define class properties
        public PluginContract Contract { get; }
        public Assembly Assembly { get; }
        public string Version { get; }
        public IReadOnlyList<(PluginMember Member, string Problem)> Problems => _problems;
        private readonly Dictionary<PluginMember, MemberInfo> _found = new();
        private readonly List<(PluginMember Member, string Problem)> _problems = new();

        // Every feature works
        public bool Complete => _problems.Count == 0;

        // Define class constructor
        public PluginBinding(PluginContract contract, Assembly assembly, string version)
        {
            Contract = contract;
            Assembly = assembly;
            Version = version;
            foreach (PluginMember member in contract.Members)
            {
                string problem;
                MemberInfo? found = null;
                try
                {
                    Type? type = assembly.GetType(member.Type, throwOnError: false);
                    if (type == null)
                        problem = $"is missing (no type {member.Type})";
                    else
                        found = member.Find(type, out problem);
                }
                catch (Exception ex) when (ex is TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException)
                {
                    // A type it uses isn't loaded
                    problem = $"can't be read ({ex.GetType().Name})";
                }

                if (found != null)
                    _found[member] = found;
                else
                    _problems.Add((member, problem));
            }
        }

        // Define class methods
        public bool On(PluginFeature feature) => feature.Members.All(_found.ContainsKey);

        public bool Has(PluginMember member) => _found.ContainsKey(member);

        // One warning per missing or changed member, naming the plugin, its version, the member and what turns off
        public void Log(ILogger? logger)
        {
            foreach ((PluginMember member, string problem) in _problems)
            {
                List<string> off = Contract.FeaturesOf(member).Select(feature => feature.Name).ToList();
                logger?.LogWarning("{Plugin} {Version}: {Member} {Problem}, so {Features} {Verb} off. Update GameModeManager, or use the {Plugin} version it was made for.",
                    Contract.Plugin, Version, member.Label, problem, Join(off), off.Count == 1 ? "is" : "are", Contract.Plugin);
            }
        }

        // For css_gmm_status and the web panel: "version v1.8.1", or what's missing and what's off
        public string Status()
        {
            if (Complete)
                return $"version {Version}";

            var off = Contract.Features.Where(feature => !On(feature)).Select(feature => feature.Name).ToList();
            return $"version {Version}, but {string.Join("; ", _problems.Select(p => $"{p.Member.Label} {p.Problem}"))}: {Join(off)} off";
        }

        // A field's or property's value, on that object (null for a static one)
        public object? Read(PluginMember member, object? target) => Get(member) switch
        {
            FieldInfo field => field.GetValue(target),
            PropertyInfo property => property.GetValue(target),
            _ => throw new InvalidOperationException($"{member.Label} isn't a field or property")
        };

        public T? Read<T>(PluginMember member, object? target) => Read(member, target) is T value ? value : default;

        public void Write(PluginMember member, object? target, object? value)
        {
            switch (Get(member))
            {
                case FieldInfo field:
                    field.SetValue(target, value);
                    break;
                case PropertyInfo property:
                    property.SetValue(target, value);
                    break;
                default:
                    throw new InvalidOperationException($"{member.Label} isn't a field or property");
            }
        }

        public object? Call(PluginMember member, object? target, params object?[] arguments) => Method(member).Invoke(target, arguments);

        public MethodInfo Method(PluginMember member) => Get(member) as MethodInfo ?? throw new InvalidOperationException($"{member.Label} isn't a method");

        public EventInfo Event(PluginMember member) => Get(member) as EventInfo ?? throw new InvalidOperationException($"{member.Label} isn't an event");

        public object New(PluginMember constructor, params object?[] arguments) =>
            (Get(constructor) as ConstructorInfo ?? throw new InvalidOperationException($"{constructor.Label} isn't a constructor")).Invoke(arguments);

        public object? EnumValue(PluginMember value) => (Get(value) as FieldInfo)?.GetValue(null);

        private MemberInfo Get(PluginMember member) =>
            _found.TryGetValue(member, out MemberInfo? found) ? found : throw new InvalidOperationException($"{Contract.Plugin}'s {member.Label} wasn't found");

        // A contract's members in that assembly, with the version the plugin of that name says it is
        public static PluginBinding For(PluginContract contract, Assembly assembly) =>
            new(contract, assembly, VersionOf(LoadedPlugins.Find(contract.Plugin), assembly));

        // What a PluginCapability<T> holds (its public Get()), for a capability whose type GameModeManager doesn't compile against
        public static object? Capability(object? capability) => capability?.GetType().GetMethod("Get", Type.EmptyTypes)?.Invoke(capability, null);

        // The version a log line names: the plugin's own, else its assembly's
        public static string VersionOf(IPlugin? plugin, Assembly assembly)
        {
            if (plugin?.ModuleVersion is { Length: > 0 } version)
                return version;
            return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
                ?? assembly.GetName().Version?.ToString() ?? "(no version)";
        }

        // The last loaded assembly with that name: a hot reload can leave an older copy loaded
        public static Assembly? FindAssembly(string name) => AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(assembly => assembly.GetName().Name == name);

        // "a", "a and b", "a, b and c"
        private static string Join(List<string> names) => names.Count <= 1 ? string.Join("", names) : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
    }
}
