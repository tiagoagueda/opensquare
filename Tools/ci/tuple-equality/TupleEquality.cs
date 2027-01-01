using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds assertions on tuples that pass in the .NET run and can never pass in Unity. Unity's NUnit compares value tuples
/// with Equals: tuples whose elements are of other types are never equal, (1L, 2) and (1, 2) for one, and a list or an array
/// in a tuple is compared as the object it is, not by what it holds. The newer NUnit of the .NET run compares element by
/// element and does not notice.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TupleEquality : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor s_Rule = new(
        "OSTUPLE", "Tuples that Unity's NUnit never finds equal",
        "Unity's NUnit never finds these equal: {0}. Cast, or compare the elements one by one (docs/CI.md, \"Tuples in tests\").",
        "Tests", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>The constraints that compare what they are given with the value under test.</summary>
    private static readonly HashSet<string> s_Compares =
        ["EqualTo", "EquivalentTo", "Member", "Contain", "Contains", "SubsetOf", "SupersetOf", "AnyOf", "SameAs"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [s_Rule];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(Look, OperationKind.Invocation);
    }

    private static void Look(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        if (call.TargetMethod.ContainingType?.Name is not ("Assert" or "CollectionAssert" or "Assume")) return;
        List<IOperation> args = call.Arguments.Where(a => a.ArgumentKind == ArgumentKind.Explicit && a.Parameter != null)
            .OrderBy(a => a.Parameter.Ordinal).Select(a => a.Value).ToList();
        if (args.Count < 2) return;
        if (call.TargetMethod.Name.StartsWith("Are"))
        {
            Check(context, TypeOf(args[1]), args[0]);
            return;
        }

        if (call.TargetMethod.Name != "That") return;
        ITypeSymbol actual = TypeOf(args[0]);
        foreach (IInvocationOperation constraint in args[1].DescendantsAndSelf().OfType<IInvocationOperation>())
        {
            if (!s_Compares.Contains(constraint.TargetMethod.Name)
                || constraint.TargetMethod.ContainingNamespace?.ToString().StartsWith("NUnit") != true
                || OfSomethingElse(constraint.Instance)) continue;
            foreach (IArgumentOperation a in constraint.Arguments) Check(context, actual, a.Value);
        }
    }

    /// <summary>Has.Count.EqualTo(3), Has.Property("X").EqualTo(...): something else is compared than the value handed in.</summary>
    private static bool OfSomethingElse(IOperation before) => before != null && before.DescendantsAndSelf().Any(o =>
        o is IPropertyReferenceOperation { Property.Name: "Count" or "Length" or "Message" }
            or IInvocationOperation { TargetMethod.Name: "Property" or "Exactly" or "Message" });

    /// <summary>The type as written, before it became an object; of a delegate, what it returns.</summary>
    private static ITypeSymbol TypeOf(IOperation value)
    {
        while (value is IConversionOperation { IsImplicit: true } c) value = c.Operand;
        return value.Type is INamedTypeSymbol { TypeKind: TypeKind.Delegate } d ? d.DelegateInvokeMethod?.ReturnType : value.Type;
    }

    /// <summary>What a list, an array or another sequence holds; null for anything else, text too.</summary>
    private static ITypeSymbol Element(ITypeSymbol type)
    {
        if (type == null || type.SpecialType == SpecialType.System_String) return null;
        if (type is IArrayTypeSymbol array) return array.ElementType;
        IEnumerable<INamedTypeSymbol> all = type is INamedTypeSymbol own ? type.AllInterfaces.Prepend(own) : type.AllInterfaces;
        return all.FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0];
    }

    /// <summary>The tuple in a type: itself, or what a sequence, or a sequence of sequences, holds.</summary>
    private static ITypeSymbol TupleIn(ITypeSymbol type)
    {
        for (int i = 0; i < 4 && type != null; i++)
        {
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n) type = n.TypeArguments[0];
            if (type.IsTupleType) return type;
            type = Element(type);
        }

        return null;
    }

    /// <summary>Whether the type says what the value is: null, an object, an interface or a type parameter may still be a tuple, or null.</summary>
    private static bool Known(ITypeSymbol type)
    {
        while (Element(type) is ITypeSymbol element) type = element;
        return type is { SpecialType: not SpecialType.System_Object, TypeKind: not (TypeKind.Interface or TypeKind.TypeParameter or TypeKind.Dynamic) };
    }

    private static void Check(OperationAnalysisContext context, ITypeSymbol actual, IOperation expected)
    {
        ITypeSymbol other = TypeOf(expected), found = TupleIn(actual), wanted = TupleIn(other);
        if (found == null && wanted == null) return;
        if (found == null && !Known(actual) || wanted == null && !Known(other)) return;
        string why = found == null || wanted == null
            ? $"is {actual}, expected {other}"
            : Difference(found, wanted, Bare(expected) as ITupleOperation);
        if (why != null) context.ReportDiagnostic(Diagnostic.Create(s_Rule, expected.Syntax.GetLocation(), why));
    }

    private static IOperation Bare(IOperation value)
    {
        while (value is IConversionOperation c) value = c.Operand;
        return value;
    }

    /// <summary>Why values of the two types are never equal, or null. <paramref name="written"/>: the expected tuple, where it is written out.</summary>
    private static string Difference(ITypeSymbol found, ITypeSymbol wanted, ITupleOperation written)
    {
        if (!found.IsTupleType || !wanted.IsTupleType)
        {
            if (!SymbolEqualityComparer.Default.Equals(found, wanted)) return $"is {found}, expected {wanted}";
            return Element(found) != null ? $"is {found}, compared as an object" : null;
        }

        ImmutableArray<IFieldSymbol> a = ((INamedTypeSymbol)found).TupleElements, b = ((INamedTypeSymbol)wanted).TupleElements;
        if (a.Length != b.Length) return $"has {a.Length} elements, expected {b.Length}";
        for (int i = 0; i < a.Length; i++)
        {
            IOperation element = written != null && i < written.Elements.Length ? Bare(written.Elements[i]) : null;
            string why = Difference(a[i].Type, b[i].Type, element as ITupleOperation);
            if (why == null) continue;
            // A list that must be null is found to be.
            if (element is { ConstantValue: { HasValue: true, Value: null } } && SymbolEqualityComparer.Default.Equals(a[i].Type, b[i].Type)) continue;
            return $"element {i + 1} {why}";
        }

        return null;
    }
}
