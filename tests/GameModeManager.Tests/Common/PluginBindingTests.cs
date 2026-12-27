using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using GameModeManager.Common;
using Microsoft.Extensions.Logging;

namespace GameModeManager.Tests.Common;

// The binders' shared part: a member found once in another plugin's code, checked for kind, type and signature, and what's
// missing logged once, turning off only the features that need it
public class PluginBindingTests
{
    private static readonly string Fake = typeof(FakePlugin).FullName!;
    private static readonly string Entry = typeof(FakePlugin.Entry).FullName!;
    private static readonly string Mode = typeof(FakePlugin.Mode).FullName!;

    private static readonly PluginMember Name = PluginMember.Field(Fake, "_name", "string", writable: true);
    private static readonly PluginMember Add = PluginMember.Method(Fake, "Add", "int", new[] { "int", "int" });
    private static readonly PluginMember Shout = PluginMember.Method(Fake, "Shout", "string", new[] { "string" }, isStatic: true);
    private static readonly PluginMember Changed = PluginMember.Event(Fake, "Changed", "Action<string, int>");
    private static readonly PluginMember NewEntry = PluginMember.Constructor(Entry, "string");
    private static readonly PluginMember On = PluginMember.EnumValue(Mode, "On");
    private static readonly PluginMember Gone = PluginMember.Field(Fake, "_gone", "string");

    private static readonly PluginFeature Names = new("names", Name, Add, Shout, Changed, NewEntry, On);
    private static readonly PluginFeature GoneThing = new("the gone thing", Gone, Name);
    private static readonly PluginContract Contract = new("Fake", "GameModeManager.Tests", "plugins/Fake/Fake.dll", ContractSource.Server, Names, GoneThing);

    // Every kind a binder can ask for, as the plugin declares it
    public static readonly PluginMember[] Found =
    {
        Name,
        PluginMember.Field(Fake, "_maps", "List<string>", isStatic: true),
        PluginMember.Field(Fake, "_scores", "Dictionary<string, List<int>>"),
        PluginMember.Field(Fake, "_slots", "int[]"),
        PluginMember.Field(Fake, "_grid", "int[,]"),
        PluginMember.Field(Fake, "_round", "int?"),
        PluginMember.Field(Fake, "_mode", Mode),
        PluginMember.Field(Fake, "_entries", $"Dictionary<string, {Entry}>"),
        PluginMember.Property(Fake, "Ready", "bool", writable: true),
        PluginMember.Property(Fake, "Version", "string", isStatic: true),
        PluginMember.Property(Entry, "Count", "int"),
        Add,
        PluginMember.Method(Fake, "Add", "int", new[] { "int" }),
        Shout,
        PluginMember.Method(Fake, "Reset", "void", Array.Empty<string>()),
        Changed,
        NewEntry,
        PluginMember.Constructor(Entry),
        On
    };

    // What changed, as the log and css_gmm_status say it
    public static readonly (PluginMember Member, string Problem)[] Changes =
    {
        (Gone, "is missing"),
        (PluginMember.Field(Fake, "_name", "int"), "is string, not int"),
        (PluginMember.Field(Fake, "_limit", "int", writable: true), "is read-only"),
        (PluginMember.Field(Fake, "_name", "string", isStatic: true), "isn't static any more"),
        (PluginMember.Field(Fake, "_maps", "List<string>"), "is static now"),
        (PluginMember.Property(Entry, "Count", "int", writable: true), "can't be set"),
        (PluginMember.Property(Fake, "Ready", "string"), "is bool, not string"),
        (PluginMember.Method(Fake, "Add", "string", new[] { "int" }), "returns int, not string"),
        (PluginMember.Method(Fake, "Shout", "string", new[] { "string" }), "is static now"),
        (PluginMember.Method(Fake, "Reset", "void", new[] { "bool" }), "takes (), not (bool)"),
        (PluginMember.Event(Fake, "Changed", "Action<string>"), "is Action<string, int>, not Action<string>"),
        (PluginMember.Constructor(Entry, "int"), "has no public constructor taking (int)"),
        (PluginMember.EnumValue(Mode, "Maybe"), "is missing"),
        (PluginMember.EnumValue(Fake, "On"), "isn't an enum value: its type isn't an enum")
    };

    [Fact]
    public void FindsEveryKindOfMember()
    {
        Assert.All(Found, member =>
        {
            MemberInfo? found = member.Find(typeof(FakePlugin).Assembly.GetType(member.Type)!, out string problem);
            Assert.True(found != null, $"{member.Label} ({member.Shape}) {problem}");
            Assert.Equal("", problem);
        });
    }

    [Fact]
    public void SaysWhatChanged()
    {
        Assert.All(Changes, change =>
        {
            Assert.Null(change.Member.Find(typeof(FakePlugin).Assembly.GetType(change.Member.Type)!, out string problem));
            Assert.Equal(change.Problem, problem);
        });
    }

    // Overloads are told apart by their parameters, not their order
    [Fact]
    public void PicksTheOverloadWithThoseParameters()
    {
        var one = (MethodInfo)PluginMember.Method(Fake, "Add", "int", new[] { "int" }).Find(typeof(FakePlugin), out _)!;
        var two = (MethodInfo)Add.Find(typeof(FakePlugin), out _)!;
        Assert.Single(one.GetParameters());
        Assert.Equal(2, two.GetParameters().Length);
        Assert.Null(PluginMember.Method(Fake, "Add", "int", new[] { "string" }).Find(typeof(FakePlugin), out string problem));
        Assert.StartsWith("takes (int", problem);
    }

    [Theory]
    [InlineData(typeof(string), "string")]
    [InlineData(typeof(void), "void")]
    [InlineData(typeof(List<string>), "List<string>")]
    [InlineData(typeof(Dictionary<string, List<int>>), "Dictionary<string, List<int>>")]
    [InlineData(typeof(int[]), "int[]")]
    [InlineData(typeof(int[,]), "int[,]")]
    [InlineData(typeof(int?), "int?")]
    [InlineData(typeof(Action<string, int>), "Action<string, int>")]
    [InlineData(typeof(Func<object>), "Func<object>")]
    [InlineData(typeof(DateTime), "DateTime")]
    [InlineData(typeof(FakePlugin.Entry), "GameModeManager.Tests.Common.FakePlugin+Entry")]
    [InlineData(typeof(Microsoft.Extensions.Logging.ILogger), "Microsoft.Extensions.Logging.ILogger")]
    public void WritesTypesTheWayCSharpShowsThem(Type type, string name) => Assert.Equal(name, TypeNames.Of(type));

    [Fact]
    public void TurnsOffOnlyTheFeaturesThatNeedAMissingMember()
    {
        var binding = new PluginBinding(Contract, typeof(FakePlugin).Assembly, "1.2.3");
        Assert.False(binding.Complete);
        Assert.True(binding.On(Names));
        Assert.False(binding.On(GoneThing));
        Assert.True(binding.Has(Name));
        Assert.False(binding.Has(Gone));
        Assert.Equal(new[] { (Gone, "is missing") }, binding.Problems);
        Assert.Equal("version 1.2.3, but FakePlugin._gone is missing: the gone thing off", binding.Status());
        Assert.Equal("version 1.2.3", new PluginBinding(new PluginContract("Fake", "x", "x.dll", ContractSource.Server, Names), typeof(FakePlugin).Assembly, "1.2.3").Status());
    }

    // One line per problem, naming the plugin, its version, the member and what's off
    [Fact]
    public void LogsOneLinePerProblem()
    {
        var logger = new ListLogger();
        var feature = new PluginFeature("the other thing", Gone);
        var contract = new PluginContract("Fake", "x", "x.dll", ContractSource.Server, GoneThing, feature, Names);
        new PluginBinding(contract, typeof(FakePlugin).Assembly, "1.2.3").Log(logger);
        Assert.Equal(new[] { "Fake 1.2.3: FakePlugin._gone is missing, so the gone thing and the other thing are off. Update GameModeManager, or use the Fake version it was made for." }, logger.Messages);
        Assert.Equal(LogLevel.Warning, Assert.Single(logger.Levels));
    }

    [Fact]
    public void SaysWhenTheTypeIsGone()
    {
        var member = PluginMember.Field("No.Such.Type", "_name", "string");
        var binding = new PluginBinding(new PluginContract("Fake", "x", "x.dll", ContractSource.Server, new PluginFeature("it", member)), typeof(FakePlugin).Assembly, "1");
        Assert.Equal("is missing (no type No.Such.Type)", Assert.Single(binding.Problems).Problem);
    }

    // What a binder does with what it found
    [Fact]
    public void ReadsWritesCallsAndCreates()
    {
        var binding = new PluginBinding(Contract, typeof(FakePlugin).Assembly, "1.2.3");
        var plugin = new FakePlugin();

        binding.Write(Name, plugin, "second");
        Assert.Equal("second", binding.Read<string>(Name, plugin));
        Assert.Equal(5, binding.Call(Add, plugin, 2, 3));
        Assert.Equal("HI", binding.Call(Shout, null, "hi"));

        string? heard = null;
        binding.Event(Changed).AddEventHandler(plugin, new Action<string, int>((name, limit) => heard = $"{name} {limit}"));
        plugin.Raise();
        Assert.Equal("second 3", heard);

        Assert.Equal("made", Assert.IsType<FakePlugin.Entry>(binding.New(NewEntry, "made")).Title);
        Assert.Equal(FakePlugin.Mode.On, binding.EnumValue(On));

        // A member that wasn't found is never used by mistake
        Assert.Throws<InvalidOperationException>(() => binding.Read(Gone, plugin));
    }

    // A copy of a plugin is checked and logged once; another copy (a reload) is checked again
    [Fact]
    public void BindsEachCopyOnce()
    {
        var logger = new ListLogger();
        Assembly? loaded = typeof(FakePlugin).Assembly;
        var binder = new PluginBinder(Contract, () => loaded, () => logger);

        PluginBinding first = binder.Binding()!;
        Assert.Same(first, binder.Binding());
        Assert.Single(logger.Messages);
        Assert.Same(first, binder.For(Names));
        Assert.Null(binder.For(GoneThing));

        loaded = null; // Unloaded
        Assert.Null(binder.Binding());
        Assert.Null(binder.For(Names));

        loaded = typeof(FakePlugin).Assembly; // The same copy again
        Assert.Same(first, binder.Binding());
        Assert.Single(logger.Messages);

        loaded = typeof(PluginBinding).Assembly; // Another copy, without the fake plugin's types
        Assert.NotSame(first, binder.Binding());
        Assert.Equal(1 + Contract.Members.Count, logger.Messages.Count);
    }

    // A binder that finds its plugin by name keeps what it found, yet binds again as soon as a newer copy loads (a hot reload
    // of that plugin), without being told
    [Fact]
    public void BindsANewCopyOnceItLoads()
    {
        PluginBinding.ForgetAssemblies();
        var logger = new ListLogger();
        var binder = new PluginBinder(Contract, logger: () => logger);
        PluginBinding first = binder.Binding()!;
        Assert.Same(typeof(FakePlugin).Assembly, first.Assembly);
        Assert.Same(first, binder.Binding());

        var reload = new AssemblyLoadContext("reload", isCollectible: true);
        try
        {
            Assembly copy;
            using (FileStream file = File.OpenRead(typeof(FakePlugin).Assembly.Location))
                copy = reload.LoadFromStream(file);

            Assert.Same(copy, PluginBinding.FindAssembly(Contract.Assembly));
            PluginBinding second = binder.Binding()!;
            Assert.Same(copy, second.Assembly);
            Assert.NotSame(first, second);
            Assert.True(second.On(Names));
            Assert.Same(second, binder.Binding());
        }
        finally
        {
            reload.Unload();
        }
    }

    // A plugin that isn't there is kept as not there too, until an assembly loads: it may be that plugin, put on the server since
    [Fact]
    public void FindsAPluginLoadedAfterItWasMissing()
    {
        string name = $"GameModeManager.Tests.Later{Guid.NewGuid():N}";
        Assert.Null(PluginBinding.FindAssembly(name));
        Assert.Null(PluginBinding.FindAssembly(name));

        // A small assembly of that name, loaded as a plugin's would be
        var builder = new PersistedAssemblyBuilder(new AssemblyName(name), typeof(object).Assembly);
        builder.DefineDynamicModule(name).DefineType("Later.Plugin", TypeAttributes.Public).CreateType();
        using var image = new MemoryStream();
        builder.Save(image);
        image.Position = 0;
        var context = new AssemblyLoadContext("later", isCollectible: true);
        try
        {
            Assert.Same(context.LoadFromStream(image), PluginBinding.FindAssembly(name));
        }
        finally
        {
            context.Unload();
        }
    }

    // Keeps each message logged, formatted
    private sealed class ListLogger : ILogger
    {
        public List<string> Messages { get; } = new();
        public List<LogLevel> Levels { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Levels.Add(logLevel);
            Messages.Add(formatter(state, exception));
        }
    }
}

// Another plugin's code as a binder sees it: one member of each kind, public and private
public class FakePlugin
{
    public enum Mode { Off, On }

    public class Entry
    {
        public string Title { get; set; } = "";
        public int Count { get; } = 2;

        public Entry() { }

        public Entry(string title) => Title = title;
    }

    private string _name = "first";
    private readonly int _limit = 3;
    private static List<string> _maps = new() { "de_dust2" };
    private Dictionary<string, List<int>> _scores = new();
    private int[] _slots = new int[4];
    private int[,] _grid = new int[2, 2];
    private int? _round = 1;
    private Mode _mode = Mode.On;
    private Dictionary<string, Entry> _entries = new();

    public bool Ready { get; set; }
    public static string Version => "1.2.3";

    public event Action<string, int>? Changed;

    private int Add(int a) => a;
    private int Add(int a, int b) => a + b;
    private static string Shout(string text) => text.ToUpperInvariant();

    public void Reset()
    {
        _maps = new();
        _scores = new();
        _slots = new int[4];
        _grid = new int[2, 2];
        _round = null;
        _mode = Mode.Off;
        _entries = new();
    }

    public void Raise() => Changed?.Invoke(_name, _limit);

    // Reads what only reflection uses otherwise
    public override string ToString() => $"{_name} {_limit} {_maps.Count} {_scores.Count} {_slots.Length} {_grid.Length} {_round} {_mode} {_entries.Count} {Add(1)} {Add(1, 2)} {Shout("x")}";
}
