using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Akov.DataGenerator.SourceGenerator;

/// <summary>
/// Emits a reflection-free TypeAccessor for every type marked with [Generatable]
/// and registers it in a module initializer.
/// </summary>
[Generator]
public sealed class AccessorGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Akov.DataGenerator.GeneratableAttribute";

    private static readonly DiagnosticDescriptor CannotGenerate = new(
        "DG001",
        "Type cannot be generated",
        "[Generatable] type '{0}' is skipped: {1}",
        "DataGenerator",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat;

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var types = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (ctx, _) => Analyze((INamedTypeSymbol)ctx.TargetSymbol));

        var hasModuleInitializer = context.CompilationProvider.Select(static (compilation, _) =>
            compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.ModuleInitializerAttribute") is not null);

        context.RegisterSourceOutput(types.Collect().Combine(hasModuleInitializer), static (spc, input) =>
        {
            var (models, moduleInitializer) = input;
            var valid = new List<TypeModel>();

            foreach (var model in models)
            {
                if (model.Error is null) valid.Add(model);
                else spc.ReportDiagnostic(Diagnostic.Create(CannotGenerate, model.Location?.ToLocation(), model.DisplayName, model.Error));
            }

            if (valid.Count == 0) return;
            spc.AddSource("DataGeneratorAccessors.g.cs", SourceText.From(Emit(valid, moduleInitializer), Encoding.UTF8));
        });
    }

    private static TypeModel Analyze(INamedTypeSymbol type)
    {
        string typeName = type.ToDisplayString(TypeFormat);
        string displayName = type.ToDisplayString();
        var location = LocationInfo.From(type.Locations.FirstOrDefault());

        string? error =
            type.IsAbstract ? "the type is abstract"
            : type.IsStatic ? "the type is static"
            : type.IsGenericType ? "generic types are not supported"
            : !IsAccessible(type) ? "the type must be public or internal, and so must the types it is nested in"
            : null;
        if (error is not null) return new TypeModel(typeName, displayName, location, error);

        // Prefer the parameterless constructor; otherwise take the constructor with the most parameters (records).
        IMethodSymbol? constructor = null;
        if (!type.IsValueType || type.InstanceConstructors.Any(c => !c.IsImplicitlyDeclared))
        {
            var candidates = type.InstanceConstructors
                .Where(c => c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal)
                .ToList();
            constructor = candidates.FirstOrDefault(c => c.Parameters.Length == 0)
                          ?? candidates.OrderByDescending(c => c.Parameters.Length).FirstOrDefault();
            if (constructor is null && !type.IsValueType)
                return new TypeModel(typeName, displayName, location, "the type has no public or internal constructor");
        }

        var parameters = constructor?.Parameters ?? ImmutableArray<IParameterSymbol>.Empty;
        var properties = new List<PropertyModel>();
        var seen = new HashSet<string>();
        var parameterSources = new string?[parameters.Length];

        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
        {
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.IsStatic || property.IsIndexer || property.DeclaredAccessibility != Accessibility.Public) continue;
                if (!seen.Add(property.Name)) continue;

                int parameterIndex = -1;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (string.Equals(parameters[i].Name, property.Name, System.StringComparison.OrdinalIgnoreCase) &&
                        SymbolEqualityComparer.Default.Equals(parameters[i].Type, property.Type))
                    {
                        parameterIndex = i;
                        break;
                    }
                }

                var setMethod = property.SetMethod;
                bool hasSetter = setMethod is not null &&
                                 setMethod.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal;
                bool initOnly = hasSetter && setMethod!.IsInitOnly;
                bool inInitializer = hasSetter && (initOnly || property.IsRequired) && parameterIndex < 0;
                bool settable = hasSetter && !initOnly && !type.IsValueType;

                if (parameterIndex < 0 && !hasSetter) continue;

                string propertyType = property.Type.ToDisplayString(TypeFormat);
                bool isNullable = property.NullableAnnotation == NullableAnnotation.Annotated ||
                                  property.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

                var (elementType, helper) = DescribeCollection(property.Type);

                properties.Add(new PropertyModel(
                    property.Name, propertyType, isNullable, parameterIndex, inInitializer, settable, elementType, helper));
            }
        }

        // Structs are boxed in the engine, so every assignable member is set while creating the value.
        if (type.IsValueType)
            properties = properties.Select(p => p.ParameterIndex >= 0 || p.InInitializer ? p : p.AsInitializer()).ToList();

        for (int i = 0; i < parameters.Length; i++)
            parameterSources[i] = parameters[i].Type.ToDisplayString(TypeFormat);

        return new TypeModel(typeName, displayName, location, null, new EquatableArray<PropertyModel>(properties.ToArray()),
            new EquatableArray<string>(parameterSources!));
    }

    private static (string? ElementType, string? Helper) DescribeCollection(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol { Rank: 1 } array)
            return (array.ElementType.ToDisplayString(TypeFormat), "ToArray");

        if (type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named)
        {
            string definition = named.OriginalDefinition.ToDisplayString();
            string element = named.TypeArguments[0].ToDisplayString(TypeFormat);
            switch (definition)
            {
                case "System.Collections.Generic.List<T>":
                case "System.Collections.Generic.IList<T>":
                case "System.Collections.Generic.ICollection<T>":
                case "System.Collections.Generic.IEnumerable<T>":
                case "System.Collections.Generic.IReadOnlyList<T>":
                case "System.Collections.Generic.IReadOnlyCollection<T>":
                    return (element, "ToList");
                case "System.Collections.Generic.HashSet<T>":
                case "System.Collections.Generic.ISet<T>":
                    return (element, "ToHashSet");
            }
        }

        return (null, null);
    }

    private static bool IsAccessible(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
                return false;
        return true;
    }

    private static string Emit(List<TypeModel> types, bool moduleInitializer)
    {
        const string accessorType = "global::Akov.DataGenerator.Metadata.TypeAccessor";
        const string propertyType = "global::Akov.DataGenerator.Metadata.PropertyAccessor";

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("#pragma warning disable");
        sb.AppendLine();
        sb.AppendLine("namespace Akov.DataGenerator.Generated");
        sb.AppendLine("{");
        sb.AppendLine("    /// <summary>Reflection-free accessors for the [Generatable] types of this assembly.</summary>");
        sb.AppendLine("    internal static class DataGeneratorAccessors");
        sb.AppendLine("    {");
        sb.AppendLine("        private static int _registered;");
        sb.AppendLine();
        sb.AppendLine("        /// <summary>Registers the accessors. Called automatically when the assembly is loaded where module initializers are supported.</summary>");
        if (moduleInitializer)
            sb.AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]");
        sb.AppendLine("        internal static void Register()");
        sb.AppendLine("        {");
        sb.AppendLine("            if (global::System.Threading.Interlocked.Exchange(ref _registered, 1) == 1) return;");
        for (int t = 0; t < types.Count; t++)
            sb.AppendLine($"            global::Akov.DataGenerator.Metadata.TypeAccessors.Register(Create{t}());");
        sb.AppendLine("        }");

        for (int t = 0; t < types.Count; t++)
        {
            var type = types[t];
            var properties = type.Properties.Items;

            sb.AppendLine();
            sb.AppendLine($"        private static {accessorType} Create{t}()");
            sb.AppendLine("        {");
            sb.AppendLine($"            return new {accessorType}(");
            sb.AppendLine($"                typeof({type.TypeName}),");
            sb.AppendLine($"                new {propertyType}[]");
            sb.AppendLine("                {");

            foreach (var property in properties)
            {
                string setter = property.Settable
                    ? $"(target, value) => (({type.TypeName})target).{property.Name} = {accessorType}.Arg<{property.TypeName}>(value)"
                    : "null";
                string setInCreate = property.ParameterIndex >= 0 || property.InInitializer ? "true" : "false";
                string collection = property.ElementType is null
                    ? ""
                    : $", typeof({property.ElementType}), items => {accessorType}.{property.CollectionHelper}<{property.ElementType}>(items)";

                sb.AppendLine(
                    $"                    new {propertyType}(\"{property.Name}\", typeof({property.TypeName}), " +
                    $"{(property.IsNullable ? "true" : "false")}, {setInCreate}, {setter}{collection}),");
            }

            sb.AppendLine("                },");

            var arguments = new List<string>();
            for (int p = 0; p < type.ParameterTypes.Items.Length; p++)
            {
                int index = IndexOf(properties, x => x.ParameterIndex == p);
                arguments.Add(index >= 0
                    ? $"{accessorType}.Arg<{type.ParameterTypes.Items[p]}>(values[{index}])"
                    : $"default({type.ParameterTypes.Items[p]})!");
            }

            var initializers = new List<string>();
            for (int i = 0; i < properties.Length; i++)
                if (properties[i].InInitializer)
                    initializers.Add($"{properties[i].Name} = {accessorType}.Arg<{properties[i].TypeName}>(values[{i}])");

            string creation = $"new {type.TypeName}({string.Join(", ", arguments)})";
            if (initializers.Count > 0) creation += " { " + string.Join(", ", initializers) + " }";

            sb.AppendLine($"                values => {creation});");
            sb.AppendLine("        }");
        }

        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static int IndexOf(PropertyModel[] items, System.Func<PropertyModel, bool> predicate)
    {
        for (int i = 0; i < items.Length; i++)
            if (predicate(items[i]))
                return i;
        return -1;
    }
}
