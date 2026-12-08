using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Immutable;

namespace BenchmarkDotNet.Analyzers.General;

/// <summary>
/// Suppresses CA1515 ("Consider making public types internal") on benchmark classes. BenchmarkDotNet discovers and
/// runs benchmarks from a generated project, so a class that declares or inherits [Benchmark] methods has to be public.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BenchmarkClassVisibilitySuppressor : DiagnosticSuppressor
{
    internal const string SuppressedDiagnosticId = "CA1515";

    internal static readonly SuppressionDescriptor BenchmarkClassMustBePublicSuppression = new(
        id: "BDNS1000",
        suppressedDiagnosticId: SuppressedDiagnosticId,
        justification: "Benchmark classes must be public so that BenchmarkDotNet can run them.");

    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } = ImmutableArray.Create(BenchmarkClassMustBePublicSuppression);

    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        var benchmarkAttributeTypeSymbol = AnalyzerHelper.GetBenchmarkAttributeTypeSymbol(context.Compilation);
        if (benchmarkAttributeTypeSymbol == null || benchmarkAttributeTypeSymbol.TypeKind == TypeKind.Error)
        {
            return;
        }

        foreach (var diagnostic in context.ReportedDiagnostics)
        {
            var sourceTree = diagnostic.Location.SourceTree;
            if (sourceTree == null)
            {
                continue;
            }

            var node = sourceTree.GetRoot(context.CancellationToken).FindNode(diagnostic.Location.SourceSpan);
            var typeDeclaration = node as BaseTypeDeclarationSyntax ?? node.FirstAncestorOrSelf<BaseTypeDeclarationSyntax>();
            if (typeDeclaration == null)
            {
                continue;
            }

            var semanticModel = context.GetSemanticModel(sourceTree);
            if (semanticModel.GetDeclaredSymbol(typeDeclaration, context.CancellationToken) is INamedTypeSymbol typeSymbol
                && IsBenchmarkClass(typeSymbol, benchmarkAttributeTypeSymbol))
            {
                context.ReportSuppression(Suppression.Create(BenchmarkClassMustBePublicSuppression, diagnostic));
            }
        }
    }

    // A class is a benchmark class when it, or any of its base classes, declares a method annotated with
    // [Benchmark] (or an attribute derived from it), which matches how the runtime discovers benchmark methods.
    private static bool IsBenchmarkClass(INamedTypeSymbol typeSymbol, INamedTypeSymbol benchmarkAttributeTypeSymbol)
    {
        if (typeSymbol.TypeKind != TypeKind.Class)
        {
            return false;
        }

        for (INamedTypeSymbol? current = typeSymbol; current != null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member is IMethodSymbol { MethodKind: MethodKind.Ordinary } method
                    && AnalyzerHelper.AttributeListContainsAttribute(benchmarkAttributeTypeSymbol, method.GetAttributes()))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
