using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BannedApiAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.SystemClock,
        Descriptors.EnvironmentVariable,
        Descriptors.StaticLogger,
        Descriptors.BlockingWait);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(Analyze, OperationKind.PropertyReference, OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        ISymbol? member = context.Operation switch
        {
            IPropertyReferenceOperation reference => reference.Property,
            IInvocationOperation invocation => invocation.TargetMethod,
            _ => null,
        };
        if (member?.ContainingType is not INamedTypeSymbol owner)
        {
            return;
        }

        string path = context.Operation.Syntax.SyntaxTree.FilePath;
        if (SourcePath.IsGenerated(path))
        {
            return;
        }

        bool assigned = context.Operation.Parent is IAssignmentOperation assignment && assignment.Target == context.Operation;
        DiagnosticDescriptor? descriptor = Find(owner.OriginalDefinition.FullName(), member.Name, context.ContainingSymbol, path, assigned);
        if (descriptor is not null)
        {
            string name = owner.Name + "." + member.Name;
            context.ReportDiagnostic(Diagnostic.Create(descriptor, context.Operation.Syntax.GetLocation(), name));
        }
    }

    private static DiagnosticDescriptor? Find(string owner, string member, ISymbol caller, string path, bool assigned)
    {
        return (owner, member) switch
        {
            ("System.DateTime", "Now" or "UtcNow" or "Today") => Descriptors.SystemClock,
            ("System.DateTimeOffset", "Now" or "UtcNow") => Descriptors.SystemClock,
            ("System.Environment", "GetEnvironmentVariable" or "GetEnvironmentVariables") when !SourcePath.IsConfiguration(path)
                => Descriptors.EnvironmentVariable,
            ("Serilog.Log", "Logger") when assigned => null,
            ("Serilog.Log", _) => Descriptors.StaticLogger,
            ("System.Threading.Thread", "Sleep") => Descriptors.BlockingWait,
            ("System.Threading.Tasks.Task", "Wait" or "WaitAll" or "WaitAny") => Descriptors.BlockingWait,
            ("System.Threading.Tasks.Task`1", "Result") => Descriptors.BlockingWait,
            ("System.Runtime.CompilerServices.TaskAwaiter" or "System.Runtime.CompilerServices.TaskAwaiter`1", "GetResult")
                when !IsConfigurationLoad(caller) => Descriptors.BlockingWait,
            _ => null,
        };
    }

    private static bool IsConfigurationLoad(ISymbol caller)
    {
        for (IMethodSymbol? method = caller as IMethodSymbol; method is not null; method = method.OverriddenMethod)
        {
            if (method.Name == "Load" && method.ContainingType.FullName() == "Microsoft.Extensions.Configuration.ConfigurationProvider")
            {
                return true;
            }
        }

        return false;
    }
}
