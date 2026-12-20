using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotnetBase.CodeRules.Tests;

internal sealed class FakeConfigProvider(AnalyzerConfigOptions global) : AnalyzerConfigOptionsProvider
{
    private static readonly FakeConfigOptions Empty = new(new Dictionary<string, string>());

    public override AnalyzerConfigOptions GlobalOptions { get; } = global;

    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree)
    {
        return Empty;
    }

    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
    {
        return Empty;
    }
}
