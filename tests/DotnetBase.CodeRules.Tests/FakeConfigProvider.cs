using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotnetBase.CodeRules.Tests;

internal sealed class FakeConfigProvider(AnalyzerConfigOptions global, AnalyzerConfigOptions tree) : AnalyzerConfigOptionsProvider
{
    public override AnalyzerConfigOptions GlobalOptions { get; } = global;

    public override AnalyzerConfigOptions GetOptions(SyntaxTree syntaxTree)
    {
        return tree;
    }

    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
    {
        return tree;
    }
}
