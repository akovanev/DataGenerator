using System.Reflection;
using Akov.DataGenerator.Utilities;

namespace Akov.DataGenerator.Metadata;

internal static class ReflectionAccessorFactory
{
    public static TypeAccessor Create(Type type)
    {
        if (type.IsAbstract || type.IsInterface)
            throw new InvalidOperationException($"Type {type.Name} is abstract and cannot be generated.");

        var constructor = SelectConstructor(type);
        var parameters = constructor?.GetParameters() ?? [];

        var propertyInfos = type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0)
            .ToArray();

        var accessors = new List<PropertyAccessor>();
        var parameterIndexes = new int[parameters.Length];
        for (int i = 0; i < parameterIndexes.Length; i++) parameterIndexes[i] = -1;

        foreach (var info in propertyInfos)
        {
            int parameterIndex = Array.FindIndex(parameters, p =>
                string.Equals(p.Name, info.Name, StringComparison.OrdinalIgnoreCase) && p.ParameterType == info.PropertyType);

            if (!info.CanWrite && parameterIndex < 0) continue;

            if (parameterIndex >= 0) parameterIndexes[parameterIndex] = accessors.Count;

            bool isNullable = info.PropertyType.IsValueType
                ? Nullable.GetUnderlyingType(info.PropertyType) is not null
                : NullableTypeChecker.IsNullableReferenceType(info);

            var propertyType = info.PropertyType;
            Action<object, object?>? setter = info.CanWrite
                ? (target, value) => info.SetValue(target, TypeAccessor.Coerce(value, propertyType))
                : null;

            accessors.Add(new PropertyAccessor(info.Name, info.PropertyType, isNullable, parameterIndex >= 0, setter));
        }

        Func<object?[], object> create;
        if (constructor is null)
        {
            create = _ => Activator.CreateInstance(type)!;
        }
        else if (parameters.Length == 0)
        {
            create = _ => constructor.Invoke(null);
        }
        else
        {
            create = values =>
            {
                var args = new object?[parameters.Length];
                for (int i = 0; i < args.Length; i++)
                {
                    var parameter = parameters[i];
                    object? value = parameterIndexes[i] >= 0 ? values[parameterIndexes[i]] : TypeAccessor.Skipped;
                    if (value is null || ReferenceEquals(value, TypeAccessor.Skipped))
                        args[i] = parameter.HasDefaultValue
                            ? parameter.DefaultValue
                            : parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
                    else
                        args[i] = TypeAccessor.Coerce(value, parameter.ParameterType);
                }

                return constructor.Invoke(args);
            };
        }

        return new TypeAccessor(type, accessors, create, isGenerated: false);
    }

    private static ConstructorInfo? SelectConstructor(Type type)
    {
        var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        var parameterless = constructors.FirstOrDefault(c => c.GetParameters().Length == 0);
        if (parameterless is not null) return parameterless;

        if (constructors.Length == 0)
            return type.IsValueType
                ? null
                : throw new InvalidOperationException($"Type {type.Name} does not have a public constructor.");

        return constructors.OrderByDescending(c => c.GetParameters().Length).First();
    }
}
