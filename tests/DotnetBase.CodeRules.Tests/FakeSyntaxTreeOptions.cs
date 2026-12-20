using Microsoft.CodeAnalysis;

namespace DotnetBase.CodeRules.Tests;

internal sealed class FakeSyntaxTreeOptions(
    IReadOnlyDictionary<string, ReportDiagnostic> perTree, IReadOnlyDictionary<string, ReportDiagnostic> global)
    : SyntaxTreeOptionsProvider
{
    public override GeneratedKind IsGenerated(SyntaxTree tree, CancellationToken cancellationToken)
    {
        return GeneratedKind.Unknown;
    }

    public override bool TryGetDiagnosticValue(
        SyntaxTree tree, string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
    {
        return perTree.TryGetValue(diagnosticId, out severity);
    }

    public override bool TryGetGlobalDiagnosticValue(
        string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
    {
        return global.TryGetValue(diagnosticId, out severity);
    }

    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj);
    }

    public override int GetHashCode()
    {
        return 1;
    }
}
