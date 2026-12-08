using BenchmarkDotNet.Analyzers.General;
using BenchmarkDotNet.Analyzers.Tests.Fixtures;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using System.Collections.Immutable;

namespace BenchmarkDotNet.Analyzers.Tests.SuppressorTests;

public class BenchmarkClassVisibilitySuppressorTests : TestFixtureBase
{
    private static readonly DiagnosticResult Ca1515 = new DiagnosticResult(MakeTypesInternalStubAnalyzer.Rule).WithLocation(0);

    [Fact]
    public async Task Class_with_benchmark_method_is_suppressed()
    {
        await RunAsync(/* lang=c#-test */ """
            using BenchmarkDotNet.Attributes;

            public class {|#0:BenchmarkClass|}
            {
                [Benchmark]
                public void Run() { }
            }
            """,
            Ca1515.WithIsSuppressed(true));
    }

    [Fact]
    public async Task Class_inheriting_benchmark_method_is_suppressed()
    {
        await RunAsync(/* lang=c#-test */ """
            using BenchmarkDotNet.Attributes;

            public class {|#0:DerivedBenchmarkClass|} : BaseBenchmarkClass
            {
            }

            public abstract class {|#1:BaseBenchmarkClass|}
            {
                [Benchmark]
                public void Run() { }
            }
            """,
            Ca1515.WithIsSuppressed(true),
            new DiagnosticResult(MakeTypesInternalStubAnalyzer.Rule).WithLocation(1).WithIsSuppressed(true));
    }

    [Fact]
    public async Task Class_with_derived_benchmark_attribute_is_suppressed()
    {
        await RunAsync(/* lang=c#-test */ """
            using BenchmarkDotNet.Attributes;

            public class {|#0:BenchmarkClass|}
            {
                [MyBenchmark]
                public void Run() { }
            }

            public class {|#1:MyBenchmarkAttribute|} : BenchmarkAttribute
            {
            }
            """,
            Ca1515.WithIsSuppressed(true),
            new DiagnosticResult(MakeTypesInternalStubAnalyzer.Rule).WithLocation(1).WithIsSuppressed(false));
    }

    [Fact]
    public async Task Class_without_benchmark_methods_is_not_suppressed()
    {
        await RunAsync(/* lang=c#-test */ """
            using BenchmarkDotNet.Attributes;

            public class {|#0:NotABenchmarkClass|}
            {
                [GlobalSetup]
                public void Setup() { }

                public void Run() { }
            }
            """,
            Ca1515.WithIsSuppressed(false));
    }

    private static async Task RunAsync(string testCode, params DiagnosticResult[] expected)
    {
        var test = new SuppressorTest
        {
            TestCode = testCode,
            ReferenceAssemblies = GetReferenceAssemblies(),
        };
        AddAdditionalReferences(test.TestState);
        test.ExpectedDiagnostics.AddRange(expected);
        await test.RunAsync();
    }

    private sealed class SuppressorTest : CSharpAnalyzerTest<MakeTypesInternalStubAnalyzer, DefaultVerifier>
    {
        protected override string DefaultTestProjectName => "BenchmarksAssemblyUnderAnalysis";

        protected override IEnumerable<DiagnosticAnalyzer> GetDiagnosticAnalyzers()
            => [new MakeTypesInternalStubAnalyzer(), new BenchmarkClassVisibilitySuppressor()];
    }

    // The stub is a test double, not a shipped analyzer, so the analyzer-authoring rules do not apply to it.
#pragma warning disable RS1036, RS1038, RS1041, RS2008
    /// <summary>
    /// Stands in for CA1515 from Microsoft.CodeAnalysis.NetAnalyzers: reports every public top-level class.
    /// </summary>
    [DiagnosticAnalyzer(Microsoft.CodeAnalysis.LanguageNames.CSharp)]
    internal sealed class MakeTypesInternalStubAnalyzer : DiagnosticAnalyzer
    {
        public static readonly DiagnosticDescriptor Rule = new(
            BenchmarkClassVisibilitySuppressor.SuppressedDiagnosticId,
            "Consider making public types internal",
            "Because an application's API isn't typically referenced from outside the assembly, types can be made internal",
            "Maintainability",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(symbolContext =>
            {
                var type = (INamedTypeSymbol)symbolContext.Symbol;
                if (type.TypeKind == TypeKind.Class && type.DeclaredAccessibility == Accessibility.Public && type.ContainingType == null)
                {
                    symbolContext.ReportDiagnostic(Diagnostic.Create(Rule, type.Locations[0]));
                }
            }, SymbolKind.NamedType);
        }
    }
#pragma warning restore RS1036, RS1038, RS1041, RS2008
}
