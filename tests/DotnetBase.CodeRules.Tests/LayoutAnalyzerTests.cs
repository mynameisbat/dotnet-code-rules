using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class LayoutAnalyzerTests
{
    private const string Api = "/repo/src/services/Api/";

    [Theory]
    [InlineData(Api + "Services/Orders/OrderService.cs", "public interface IOrderService; public sealed class OrderService;")]
    [InlineData(Api + "Controllers/OrdersController.cs", "public sealed class OrdersController;")]
    [InlineData(Api + "Validators/Orders/OrderValidators.cs",
        "public sealed class CreateOrderValidator; public sealed class EditValidator;")]
    [InlineData(Api + "Dtos/Orders/OrderModels.cs",
        "public sealed class OrderDto; public sealed class CreateOrderRequest; public sealed class OrdersQuery;"
        + " public sealed class OrderResult;")]
    [InlineData("/repo/src/building-blocks/Core/Clock.cs", "public sealed class Clock;")]
    [InlineData("/repo/src/building-blocks/Core/Clock.cs", "public interface IClock; public sealed class Clock;")]
    [InlineData("/repo/src/building-blocks/Core/Repository.cs", "public sealed class Repository<T>;")]
    [InlineData("/repo/src/building-blocks/Core/Repository.cs", "public sealed class Repository; public sealed class Repository<T>;")]
    [InlineData("/repo/src/building-blocks/Core/Clock.Designer.cs", "public sealed partial class Clock; public partial class Clock;")]
    [InlineData("/repo/src/building-blocks/Core/Clock.Part.cs", "public sealed partial class Clock; public partial class Clock;")]
    [InlineData("/home/u/src/services/dotnet-base/src/services/Api/Services/Orders/OrderService.cs", "public sealed class OrderService;")]
    public async Task AllowsTheLayout(string path, string types)
    {
        Assert.Empty(await AnalyzerRunner.RunAsync(new LayoutAnalyzer(), Source(types), path));
    }

    [Theory]
    [InlineData("/repo/src/building-blocks/Core/Clock.cs", "public sealed class Calendar;", "CR0020")]
    [InlineData(Api + "Services/OrderService.cs", "public sealed class OrderService;", "CR0021")]
    [InlineData(Api + "Orders/OrdersController.cs", "public sealed class OrdersController;", "CR0021")]
    [InlineData(Api + "Dtos/OrderModels.cs", "public sealed class OrderDto;", "CR0021")]
    [InlineData(Api + "Dtos/Orders/OrderModels.cs", "public sealed class OrderItem;", "CR0022")]
    public async Task FlagsMisplacedTypes(string path, string types, string id)
    {
        Assert.Equal([id], await AnalyzerRunner.RunAsync(new LayoutAnalyzer(), Source(types), path));
    }

    [Fact]
    public async Task FlagsSeveralTypesInOneFile()
    {
        const string Types = "public sealed class Order; public sealed class OrderLine; public sealed class OrderAudit;";
        IReadOnlyList<string> ids = await AnalyzerRunner.RunAsync(
            new LayoutAnalyzer(), Source(Types), "/repo/src/building-blocks/Core/Order.cs");
        Assert.Equal(["CR0020", "CR0020"], ids);
    }

    [Theory]
    [InlineData("/repo/src/building-blocks/Core/Clock.cs", "public sealed class ClockOptions;")]
    [InlineData("/repo/src/building-blocks/Core/Clock.cs", "public interface IClocks;")]
    [InlineData("/repo/src/building-blocks/Core/Clock.Part.cs", "public sealed class Clock;")]
    [InlineData("/repo/src/building-blocks/Core/Calendar.Part.cs", "public sealed partial class Clock; public partial class Clock;")]
    public async Task FlagsTypesNotNamedAfterTheirFile(string path, string types)
    {
        Assert.NotEmpty(await AnalyzerRunner.RunAsync(new LayoutAnalyzer(), Source(types), path));
    }

    [Fact]
    public async Task AllowsNestedTypesAnywhere()
    {
        const string Source = "namespace Sample.Api;\n\npublic sealed class Clock { public sealed class Options { } }";
        Assert.Empty(await AnalyzerRunner.RunAsync(new LayoutAnalyzer(), Source, "/repo/src/building-blocks/Core/Clock.cs"));
    }

    [Fact]
    public async Task UsesTheLastHostFolderOfThePath()
    {
        const string Path = "/home/u/src/services/dotnet-base/src/services/Api/Services/OrderService.cs";
        Assert.Equal(["CR0021"], await AnalyzerRunner.RunAsync(
            new LayoutAnalyzer(), Source("public sealed class OrderService;"), Path));
    }

    private static string Source(string types)
    {
        return "namespace Sample.Api;\n\n" + types.Replace(";", " { }");
    }
}
