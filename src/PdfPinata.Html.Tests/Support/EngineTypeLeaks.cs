using System.Reflection;

namespace PdfPinata.Html.Tests.Support;

/// <summary>
/// Finds every place where a type of the engine shows in what a caller of an assembly can see. A
/// caller can see a public type, a public or protected member of one, and whatever those name.
/// </summary>
internal static class EngineTypeLeaks
{
    private const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static IReadOnlyList<string> In(Assembly assembly) => Of(assembly.GetTypes());

    public static IReadOnlyList<string> Of(IEnumerable<Type> types) => types.Where(IsVisible).SelectMany(LeaksOf).Distinct().ToArray();

    private static bool IsEngine(Type type) => type.Assembly.GetName().Name!.StartsWith("Peach", StringComparison.Ordinal);

    private static bool IsVisible(Type type) =>
        type.IsNested
            ? (type.IsNestedPublic || type.IsNestedFamily || type.IsNestedFamORAssem) && IsVisible(type.DeclaringType!)
            : type.IsPublic;

    private static bool IsVisible(MethodBase? method) => method is not null && (method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly);

    private static IEnumerable<string> LeaksOf(Type type)
    {
        var found = new List<string>();
        void Check(string where, Type? named)
        {
            foreach (var engineType in EngineTypesIn(named))
                found.Add($"{type.FullName}, {where}: {engineType.FullName}");
        }

        void CheckAttributes(string where, IEnumerable<CustomAttributeData> attributes)
        {
            foreach (var attribute in attributes)
            {
                Check($"{where}, attribute", attribute.AttributeType);
                foreach (var argument in attribute.ConstructorArguments.Concat(attribute.NamedArguments.Select(named => named.TypedValue)))
                    foreach (var named in TypesIn(argument))
                        Check($"{where}, attribute argument", named);
            }
        }

        void CheckGenericParameters(string where, IEnumerable<Type> parameters)
        {
            foreach (var constraint in parameters.Where(p => p.IsGenericParameter).SelectMany(p => p.GetGenericParameterConstraints()))
                Check($"{where}, constraint", constraint);
        }

        void CheckMethod(string where, MethodBase method)
        {
            CheckAttributes(where, method.CustomAttributes);
            foreach (var parameter in method.GetParameters())
            {
                Check($"{where}, parameter {parameter.Name}", parameter.ParameterType);
                CheckAttributes($"{where}, parameter {parameter.Name}", parameter.CustomAttributes);
            }
            if (method is MethodInfo withResult)
            {
                Check($"{where}, result", withResult.ReturnType);
                CheckAttributes($"{where}, result", withResult.ReturnParameter.CustomAttributes);
                CheckGenericParameters(where, withResult.GetGenericArguments());
            }
        }

        Check("base type", type.BaseType);
        foreach (var implemented in type.GetInterfaces())
            Check("interface", implemented);
        CheckAttributes("type", type.CustomAttributes);
        CheckGenericParameters("type", type.GetGenericArguments());

        foreach (var field in type.GetFields(Declared).Where(f => f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly))
        {
            Check($"field {field.Name}", field.FieldType);
            CheckAttributes($"field {field.Name}", field.CustomAttributes);
        }
        foreach (var property in type.GetProperties(Declared).Where(p => IsVisible(p.GetMethod) || IsVisible(p.SetMethod)))
        {
            Check($"property {property.Name}", property.PropertyType);
            CheckAttributes($"property {property.Name}", property.CustomAttributes);
        }
        foreach (var raised in type.GetEvents(Declared).Where(e => IsVisible(e.AddMethod)))
        {
            Check($"event {raised.Name}", raised.EventHandlerType);
            CheckAttributes($"event {raised.Name}", raised.CustomAttributes);
        }
        foreach (var method in type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)).Where(IsVisible))
            CheckMethod($"method {method.Name}", method);
        return found;
    }

    /// <summary>A type and the types it is made of: what an array holds, what a generic type is closed over, what a function pointer takes.</summary>
    private static IEnumerable<Type> EngineTypesIn(Type? type)
    {
        if (type is null || type.IsGenericParameter)
            yield break;
        if (type.HasElementType)
        {
            foreach (var inner in EngineTypesIn(type.GetElementType()))
                yield return inner;
            yield break;
        }
        if (type.IsFunctionPointer)
        {
            foreach (var part in type.GetFunctionPointerParameterTypes().Append(type.GetFunctionPointerReturnType()))
                foreach (var inner in EngineTypesIn(part))
                    yield return inner;
            yield break;
        }
        if (IsEngine(type))
            yield return type;
        foreach (var argument in type.GetGenericArguments())
            foreach (var inner in EngineTypesIn(argument))
                yield return inner;
    }

    /// <summary>The types an attribute argument names: its own, a type it holds as a value, and the same for each element of an array.</summary>
    private static IEnumerable<Type> TypesIn(CustomAttributeTypedArgument argument)
    {
        yield return argument.ArgumentType;
        if (argument.Value is Type value)
            yield return value;
        if (argument.Value is IEnumerable<CustomAttributeTypedArgument> elements)
            foreach (var named in elements.SelectMany(TypesIn))
                yield return named;
    }
}
