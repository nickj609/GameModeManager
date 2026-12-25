using System.Reflection;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using CounterStrikeSharp.API.Core;
using GameModeManager.Common;

namespace GameModeManager.Tests.Common;

// The member lists themselves (Common/PluginContracts.cs): complete, well formed, and true of what GameModeManager ships
// with. tools/IntegrationCheck runs the same lookups in CI; these keep a plain test run honest too.
public class PluginContractTests
{
    private static readonly Assembly Plugin = typeof(PluginContracts).Assembly;

    // A contract left out of PluginContracts.All would never be checked by CI
    [Fact]
    public void EveryContractIsListed()
    {
        List<PluginContract> declared = Declared<PluginContract>().Select(field => field.Value).ToList();
        Assert.Equal(declared.Count, PluginContracts.All.Count);
        Assert.All(declared, contract => Assert.Contains(contract, PluginContracts.All));
    }

    // A member declared in a *Members class but in no feature would be used without being checked
    [Fact]
    public void EveryDeclaredMemberIsChecked()
    {
        HashSet<PluginMember> checkedMembers = PluginContracts.All.SelectMany(contract => contract.Members).ToHashSet();
        Assert.All(Declared<PluginMember>(), field => Assert.True(checkedMembers.Contains(field.Value), $"{field.Name} isn't in any feature"));
    }

    [Fact]
    public void ContractsAreWellFormed()
    {
        Assert.All(PluginContracts.All, contract =>
        {
            Assert.Equal(contract.Assembly, Path.GetFileNameWithoutExtension(contract.File));
            Assert.NotEmpty(contract.Features);
            Assert.All(contract.Features, feature =>
            {
                Assert.False(string.IsNullOrWhiteSpace(feature.Name));
                Assert.NotEmpty(feature.Members);
            });
            Assert.Equal(contract.Features.Count, contract.Features.Select(feature => feature.Name).Distinct().Count());

            // The same member twice would be checked, and logged, twice. Types are written as C# shows them, not `1 or Int32,
            // except the type a member is declared in: a generic one is found by its name with `1.
            Assert.Equal(contract.Members.Count, contract.Members.Select(member => $"{member.Kind} {member.Type}.{member.Name}({string.Join(",", member.Parameters)})").Distinct().Count());
            Assert.All(contract.Members, member => Assert.DoesNotMatch(@"`|\bSystem\.(String|Int32|Boolean|Object)\b", Regex.Replace(member.Type, @"`\d$", "") + " " + member.ValueType + " " + string.Join(" ", member.Parameters)));
        });
    }

    // CounterStrikeSharp's private lists, in the version GameModeManager builds against
    [Fact]
    public void CounterStrikeSharpHasWhatGameModeManagerReads()
    {
        var binding = new PluginBinding(CssMembers.Contract, typeof(Application).Assembly, "package");
        Assert.True(binding.Complete, binding.Status());
    }

    // tools/IntegrationCheck reads DLLs as metadata only: the same lookups there give the same answers as on loaded types
    [Fact]
    public void MetadataLookupsAgreeWithLoadedTypes()
    {
        using MetadataLoadContext context = Metadata();
        Assembly tests = context.LoadFromAssemblyPath(typeof(FakePlugin).Assembly.Location);
        Assert.All(PluginBindingTests.Found.Concat(PluginBindingTests.Changes.Select(change => change.Member)), member =>
        {
            MemberInfo? loaded = member.Find(typeof(FakePlugin).Assembly.GetType(member.Type)!, out string loadedProblem);
            MemberInfo? metadata = member.Find(tests.GetType(member.Type)!, out string metadataProblem);
            Assert.Equal(loaded == null, metadata == null);
            Assert.Equal(loadedProblem, metadataProblem);
        });
    }

    // What CI checks, in a plain test run: the bundled plugins have every member GameModeManager binds to
    [Fact]
    public void BundledPluginsHaveEveryMember()
    {
        string bundle = Bundle();
        using MetadataLoadContext context = Metadata(new[] { "plugins", "shared" }.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(bundle, folder), "*.dll", SearchOption.AllDirectories)));
        Assert.All(PluginContracts.All.Where(contract => contract.Source == ContractSource.Bundle), contract =>
        {
            var binding = new PluginBinding(contract, context.LoadFromAssemblyPath(Path.Combine(bundle, contract.File)), "bundled");
            Assert.True(binding.Complete, $"{contract.Plugin}: {binding.Status()}");
        });
    }

    // GG1's API is compiled against (ggmcAPI), but only inside GG1Api's method bodies: no field, signature or base type of
    // GameModeManager's names it. So GameModeManager still loads where ggmcAPI.dll is missing (DependencyManager reads every
    // type), and only GG1's features turn off.
    [Fact]
    public void GG1ApiStaysInsideMethodBodies()
    {
        using MetadataLoadContext context = Metadata(new[] { Path.Combine(Bundle(), "shared", "ggmcAPI", "ggmcAPI.dll") });
        Assembly plugin = context.LoadFromAssemblyPath(Plugin.Location);
        Assert.Contains(plugin.GetReferencedAssemblies(), reference => reference.Name == "ggmcAPI");

        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        List<string> named = new();
        foreach (Type type in plugin.GetTypes())
        {
            IEnumerable<(string Where, Type Type)> uses = type.GetInterfaces().Select(face => ("an interface", face))
                .Concat(type.GetFields(Declared).Select(field => ($"field {field.Name}", field.FieldType)))
                .Concat(type.GetProperties(Declared).Select(property => ($"property {property.Name}", property.PropertyType)))
                .Concat(type.GetEvents(Declared).Select(handler => ($"event {handler.Name}", handler.EventHandlerType!)))
                .Concat(type.GetMethods(Declared).SelectMany(method => method.GetParameters().Select(parameter => parameter.ParameterType).Append(method.ReturnType).Select(used => ($"method {method.Name}", used))))
                .Concat(type.GetConstructors(Declared).SelectMany(constructor => constructor.GetParameters().Select(parameter => ("a constructor", parameter.ParameterType))));
            if (type.BaseType != null)
                uses = uses.Append(("its base type", type.BaseType));
            named.AddRange(uses.Where(use => Names(use.Type, "ggmcAPI")).Select(use => $"{type.FullName}: {use.Where}"));
        }
        Assert.Empty(named);
    }

    // The public static fields of that type in GameModeManager's classes (the *Members classes and CssMembers)
    private static IEnumerable<(string Name, T Value)> Declared<T>() =>
        Plugin.GetTypes().SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(T)).Select(field => ($"{type.Name}.{field.Name}", (T)field.GetValue(null)!)));

    // Whether a type is from that assembly, or is built from one that is (an array, a generic's argument)
    private static bool Names(Type type, string assembly)
    {
        if (type.HasElementType)
            return Names(type.GetElementType()!, assembly);
        if (type.IsGenericParameter)
            return false;
        return type.Assembly.GetName().Name == assembly || type.IsGenericType && type.GetGenericArguments().Any(argument => Names(argument, assembly));
    }

    // Reads DLLs as metadata, as tools/IntegrationCheck does: this test run's (GameModeManager, CounterStrikeSharp ...), then
    // the ones given, then the .NET runtime's. One file per name, as two builds of one version can't both be read.
    private static MetadataLoadContext Metadata(IEnumerable<string>? extra = null)
    {
        var dlls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll").Concat(extra ?? Enumerable.Empty<string>())
                     .Concat(Directory.EnumerateFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll")))
            dlls[Path.GetFileName(file)] = file;
        return new MetadataLoadContext(new PathAssemblyResolver(dlls.Values));
    }

    // The bundle's addons/counterstrikesharp, above this test run's folder
    private static string Bundle()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "bundle", "csgo", "addons", "counterstrikesharp");
            if (Directory.Exists(path))
                return path;
        }
        throw new DirectoryNotFoundException("No bundle/csgo/addons/counterstrikesharp above the tests' folder");
    }
}
