using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class ExceptionHandlingAnalyzerTests
{
    [Theory]
    [InlineData("catch { }")]
    [InlineData("catch { ; }")]
    [InlineData("catch { { } }")]
    [InlineData("catch (Exception) { }")]
    [InlineData("catch (System.Exception error) { }")]
    [InlineData("catch (Exception) when (true) { }")]
    [InlineData("catch (InvalidOperationException) { } catch { }")]
    [InlineData("catch { } finally { Work(); }")]
    public async Task FlagsEmptyCatchOfEverything(string handler)
    {
        Assert.Equal(["CR0005"], await AnalyzerRunner.RunAsync(new ExceptionHandlingAnalyzer(), Body(handler)));
    }

    [Theory]
    [InlineData("catch (OperationCanceledException) { }")]
    [InlineData("catch (Exception error) when (error is TimeoutException) { }")]
    [InlineData("catch { Work(); }")]
    [InlineData("catch (Exception) { throw; }")]
    [InlineData("catch { return; }")]
    [InlineData("finally { }")]
    public async Task AllowsExpectedOrHandledExceptions(string handler)
    {
        Assert.Empty(await AnalyzerRunner.RunAsync(new ExceptionHandlingAnalyzer(), Body(handler)));
    }

    [Fact]
    public async Task SkipsGeneratedLocations()
    {
        const string Path = "/repo/src/Core/obj/Debug/net10.0/Sample.g.cs";
        Assert.Empty(await AnalyzerRunner.RunAsync(new ExceptionHandlingAnalyzer(), Body("catch { }"), Path));
    }

    private static string Body(string handler)
    {
        return $$"""
            namespace Sample.App;

            public static class Runner
            {
                public static void Run()
                {
                    try { Work(); } {{handler}}
                }

                private static void Work()
                {
                }
            }
            """;
    }
}
