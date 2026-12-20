// Included libraries
using System.Reflection;
using System.Text.RegularExpressions;

// Declare namespace
namespace GameModeManager.Common
{
    // Define enum
    // What kind of member GameModeManager uses in another plugin
    public enum MemberKind
    {
        Field,
        Property,
        Method,
        Event,
        Constructor,
        EnumValue
    }

    // Define class
    // One member of another plugin's code that GameModeManager uses without a compile-time reference. Its binder looks it up
    // once, when that plugin's code is first found, and tools/IntegrationCheck looks it up in the bundled DLLs: both use Find,
    // so they agree. Types are written as C# shows them ("string", "List<string>", "MapChooser.Player[]"), with "+" before a
    // nested type's name ("MapChooser.MapChooser+MenuMode").
    // No other GameModeManager code is used here: tools/IntegrationCheck compiles this file on its own.
    public sealed class PluginMember
    {
        // Define class properties
        public string Type { get; }              // The full name of the type it's declared in
        public string Name { get; }
        public MemberKind Kind { get; }
        public bool Static { get; private init; }
        public string ValueType { get; private init; } = "";    // A field's, property's or event's type, or what a method returns
        public string[] Parameters { get; private init; } = Array.Empty<string>();
        public bool Writable { get; private init; }            // GameModeManager sets it: a property with a setter, a field that isn't readonly

        // How the log and the check name it: "MapChooser._roundEndMap", "MapEntry()"
        public string Label => Kind == MemberKind.Constructor ? $"{ShortName(Type)}()" : $"{ShortName(Type)}.{Name}";

        // Define class constructor
        private PluginMember(string type, string name, MemberKind kind)
        {
            Type = type;
            Name = name;
            Kind = kind;
        }

        // Define class methods
        public static PluginMember Field(string type, string name, string valueType, bool isStatic = false, bool writable = false) =>
            new(type, name, MemberKind.Field) { ValueType = valueType, Static = isStatic, Writable = writable };

        public static PluginMember Property(string type, string name, string valueType, bool isStatic = false, bool writable = false) =>
            new(type, name, MemberKind.Property) { ValueType = valueType, Static = isStatic, Writable = writable };

        public static PluginMember Method(string type, string name, string returns, string[] parameters, bool isStatic = false) =>
            new(type, name, MemberKind.Method) { ValueType = returns, Parameters = parameters, Static = isStatic };

        public static PluginMember Event(string type, string name, string handler) =>
            new(type, name, MemberKind.Event) { ValueType = handler };

        // A public constructor with these parameters (none: a new empty one)
        public static PluginMember Constructor(string type, params string[] parameters) =>
            new(type, ".ctor", MemberKind.Constructor) { Parameters = parameters };

        public static PluginMember EnumValue(string type, string name) =>
            new(type, name, MemberKind.EnumValue) { ValueType = type, Static = true };

        // How it's declared, for messages: "field string", "method void (int, string)", "static property bool"
        public string Shape => Kind switch
        {
            MemberKind.Method => $"{(Static ? "static " : "")}method {ValueType} ({string.Join(", ", Parameters)})",
            MemberKind.Constructor => $"constructor ({string.Join(", ", Parameters)})",
            MemberKind.EnumValue => "enum value",
            _ => $"{(Static ? "static " : "")}{Kind.ToString().ToLowerInvariant()} {ValueType}"
        };

        // This member in that type, checked: kind, static or instance, its type or signature, a setter where it's written, an
        // enum's value. Null when it's missing or different, with how: "is missing", "is int, not string", "can't be set".
        // Works on the plugin's loaded types and on tools/IntegrationCheck's metadata-only ones alike.
        public MemberInfo? Find(Type type, out string problem)
        {
            BindingFlags scope = BindingFlags.Public | BindingFlags.NonPublic | (Static ? BindingFlags.Static : BindingFlags.Instance);
            BindingFlags otherScope = BindingFlags.Public | BindingFlags.NonPublic | (Static ? BindingFlags.Instance : BindingFlags.Static);
            problem = "";
            switch (Kind)
            {
                case MemberKind.Field:
                {
                    FieldInfo? field = type.GetField(Name, scope);
                    if (field == null)
                        problem = Absent(type.GetField(Name, otherScope) != null);
                    else if (TypeNames.Of(field.FieldType) != ValueType)
                        problem = $"is {TypeNames.Of(field.FieldType)}, not {ValueType}";
                    else if (Writable && (field.IsInitOnly || field.IsLiteral))
                        problem = "is read-only";
                    return problem.Length == 0 ? field : null;
                }
                case MemberKind.Property:
                {
                    PropertyInfo? property = type.GetProperties(scope).FirstOrDefault(p => p.Name == Name && p.GetIndexParameters().Length == 0);
                    if (property == null)
                        problem = Absent(type.GetProperties(otherScope).Any(p => p.Name == Name));
                    else if (TypeNames.Of(property.PropertyType) != ValueType)
                        problem = $"is {TypeNames.Of(property.PropertyType)}, not {ValueType}";
                    else if (property.GetMethod == null)
                        problem = "can't be read";
                    else if (Writable && property.SetMethod == null)
                        problem = "can't be set";
                    return problem.Length == 0 ? property : null;
                }
                case MemberKind.Method:
                {
                    List<MethodInfo> named = type.GetMethods(scope).Where(m => m.Name == Name && !m.IsGenericMethodDefinition).ToList();
                    MethodInfo? method = named.FirstOrDefault(m => Signature(m.GetParameters()).SequenceEqual(Parameters));
                    if (method == null)
                        problem = named.Count > 0 ? $"takes ({string.Join(", ", Signature(named[0].GetParameters()))}), not ({string.Join(", ", Parameters)})"
                            : Absent(type.GetMethods(otherScope).Any(m => m.Name == Name));
                    else if (TypeNames.Of(method.ReturnType) != ValueType)
                        problem = $"returns {TypeNames.Of(method.ReturnType)}, not {ValueType}";
                    return problem.Length == 0 ? method : null;
                }
                case MemberKind.Event:
                {
                    EventInfo? handler = type.GetEvent(Name, scope);
                    if (handler == null)
                        problem = Absent(type.GetEvent(Name, otherScope) != null);
                    else if (handler.EventHandlerType == null || TypeNames.Of(handler.EventHandlerType) != ValueType)
                        problem = $"is {(handler.EventHandlerType == null ? "untyped" : TypeNames.Of(handler.EventHandlerType))}, not {ValueType}";
                    return problem.Length == 0 ? handler : null;
                }
                case MemberKind.Constructor:
                {
                    ConstructorInfo? constructor = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                        .FirstOrDefault(c => Signature(c.GetParameters()).SequenceEqual(Parameters));
                    if (constructor == null)
                        problem = type.IsAbstract ? "can't be created" : $"has no public constructor taking ({string.Join(", ", Parameters)})";
                    return constructor;
                }
                case MemberKind.EnumValue:
                {
                    FieldInfo? value = type.IsEnum ? type.GetField(Name, BindingFlags.Public | BindingFlags.Static) : null;
                    if (!type.IsEnum)
                        problem = "isn't an enum value: its type isn't an enum";
                    else if (value == null || !value.IsLiteral)
                        problem = "is missing";
                    return problem.Length == 0 ? value : null;
                }
                default:
                    problem = "can't be checked";
                    return null;
            }
        }

        private string Absent(bool otherScope)
        {
            if (!otherScope)
                return "is missing";
            return Static ? "isn't static any more" : "is static now";
        }

        private static IEnumerable<string> Signature(ParameterInfo[] parameters) => parameters.Select(p => TypeNames.Of(p.ParameterType));

        // "MapChooser.MapChooser+MenuMode" -> "MenuMode"
        private static string ShortName(string type)
        {
            int cut = type.LastIndexOfAny(new[] { '.', '+' });
            return cut < 0 ? type : type[(cut + 1)..];
        }
    }

    // Define class
    // A type's name as PluginMember writes it, the same for loaded types and metadata-only ones
    public static class TypeNames
    {
        // Define class properties
        private static readonly Regex Arity = new(@"`\d+", RegexOptions.Compiled);
        private static readonly Dictionary<string, string> Keywords = new()
        {
            ["String"] = "string", ["Int32"] = "int", ["Boolean"] = "bool", ["Void"] = "void", ["Object"] = "object", ["Int64"] = "long",
            ["Single"] = "float", ["Double"] = "double", ["Byte"] = "byte", ["Char"] = "char", ["UInt32"] = "uint", ["UInt64"] = "ulong",
            ["Int16"] = "short", ["Decimal"] = "decimal"
        };

        // Define class methods
        public static string Of(Type type)
        {
            if (type.IsByRef)
                return "ref " + Of(type.GetElementType()!);
            if (type.IsArray)
                return Of(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
            if (type.IsGenericParameter)
                return type.Name;
            if (type.IsGenericType && !type.IsGenericTypeDefinition)
            {
                Type[] arguments = type.GetGenericArguments();
                string definition = Name(type.GetGenericTypeDefinition());
                return definition == "Nullable" ? Of(arguments[0]) + "?" : $"{definition}<{string.Join(", ", arguments.Select(Of))}>";
            }
            return Name(type);
        }

        // System and System.Collections.Generic types without their namespace, and C#'s keywords for the simple ones
        private static string Name(Type type)
        {
            string name = Arity.Replace(type.FullName ?? type.Name, "");
            if (type.Namespace is "System" or "System.Collections.Generic" && name.StartsWith(type.Namespace + ".", StringComparison.Ordinal))
                name = name[(type.Namespace.Length + 1)..];
            return type.Namespace == "System" && Keywords.TryGetValue(name, out string? keyword) ? keyword : name;
        }
    }
}
