using System.Reflection;
using System.Runtime.ExceptionServices;

namespace GameModeManager.Tests.Support;

// Pure logic that GameModeManager keeps private (the cfg parser, ConfigUpgrade's merge, the panel's field checks), reached by
// name. When one is renamed or its parameters change, the test fails here and says which, rather than testing nothing.
internal static class Hidden
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    // A static method
    public static T Call<T>(Type type, string name, params object?[] args) => (T)Invoke(type, null, name, args)!;

    public static void Call(Type type, string name, params object?[] args) => Invoke(type, null, name, args);

    // An instance method
    public static T Call<T>(object target, string name, params object?[] args) => (T)Invoke(target.GetType(), target, name, args)!;

    public static void Call(object target, string name, params object?[] args) => Invoke(target.GetType(), target, name, args);

    // A nested class, made with its parameterless constructor
    public static object New(Type outer, string name)
    {
        Type type = outer.GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"{outer.Name}.{name} is gone: update this test.");
        return Activator.CreateInstance(type, nonPublic: true)!;
    }

    public static T Field<T>(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, Any)
            ?? throw new InvalidOperationException($"{target.GetType().Name}.{name} is gone: update this test.");
        return (T)field.GetValue(target)!;
    }

    public static void SetField(object target, string name, object? value)
    {
        FieldInfo field = target.GetType().GetField(name, Any)
            ?? throw new InvalidOperationException($"{target.GetType().Name}.{name} is gone: update this test.");
        field.SetValue(target, value);
    }

    // A property of a private type, like a record's
    public static T Property<T>(object target, string name)
    {
        PropertyInfo property = target.GetType().GetProperty(name, Any)
            ?? throw new InvalidOperationException($"{target.GetType().Name}.{name} is gone: update this test.");
        return (T)property.GetValue(target)!;
    }

    private static object? Invoke(Type type, object? target, string name, object?[] args)
    {
        MethodInfo[] methods = type.GetMethods(Any).Where(m => m.Name == name && m.GetParameters().Length == args.Length).ToArray();
        if (methods.Length != 1)
            throw new InvalidOperationException($"{type.Name}.{name} with {args.Length} parameter(s) is {(methods.Length == 0 ? "gone" : "ambiguous")}: update this test.");
        try
        {
            return methods[0].Invoke(target, args);
        }
        catch (TargetInvocationException error) when (error.InnerException != null)
        {
            // The method's own exception, as a direct call would throw it
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }
}
