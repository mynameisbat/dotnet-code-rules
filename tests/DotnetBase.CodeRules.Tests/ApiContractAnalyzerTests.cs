using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class ApiContractAnalyzerTests
{
    private const string Models = """
        public sealed record OrderDto : BaseDto;

        public sealed class OrdersQuery : BaseQueryDto
        {
            public string? Search { get; set; }
            public Guid? CustomerId { get; set; }
        }

        public sealed record SomeResult(int X);

        public sealed class Summary
        {
        }
        """;

    [Theory]
    [InlineData("public Task<ApiResponse<OrderDto>> Detail(Guid id, CancellationToken ct)")]
    [InlineData("public Task<ApiResponses<OrderDto>> List([FromQuery] OrdersQuery query, CancellationToken ct)")]
    [InlineData("public Task<ActionResult<ApiResponses<OrderDto>>> Page([FromQuery] OrdersQuery query, CancellationToken ct)")]
    [InlineData("public ValueTask<ActionResult<ApiResponse<OrderDto>>> One(Guid id, CancellationToken ct)")]
    [InlineData("public Task<ApiResponse<Guid>> Create(CancellationToken ct)")]
    [InlineData("public Task<ApiResponse<SomeResult>> Total(CancellationToken ct)")]
    public async Task AllowsTheContract(string signature)
    {
        Assert.Empty(await AnalyzerRunner.RunAsync(new ApiContractAnalyzer(), Controller(signature)));
    }

    [Theory]
    [InlineData("public Task<ApiResponse<OrderDto>> Detail(Guid id)", "CR0040")]
    [InlineData("public Task<ApiResponse<List<OrderDto>>> All(CancellationToken ct)", "CR0041")]
    [InlineData("public Task<ApiResponses<OrderDto>> List(CancellationToken ct)", "CR0042")]
    [InlineData("public Task<ActionResult<ApiResponse<List<OrderDto>>>> All(CancellationToken ct)", "CR0041")]
    [InlineData("public Task<ActionResult<ApiResponses<OrderDto>>> List(CancellationToken ct)", "CR0042")]
    [InlineData("public ValueTask<ActionResult<ApiResponse<OrderDto>>> One(Guid id)", "CR0040")]
    [InlineData("public Task<ApiResponse<Summary>> Total(CancellationToken ct)", "CR0044")]
    public async Task FlagsBrokenContracts(string signature, string id)
    {
        Assert.Equal([id], await AnalyzerRunner.RunAsync(new ApiContractAnalyzer(), Controller(signature)));
    }

    [Fact]
    public async Task FlagsTextFiltersOnRelations()
    {
        string source = """
            namespace Sample.Core;

            public sealed class OrdersQuery : BaseQueryDto
            {
                public string? Search { get; set; }
                public string? CustomerName { get; set; }
            }
            """;
        Assert.Equal(["CR0043"], await AnalyzerRunner.RunAsync(new ApiContractAnalyzer(), source));
    }

    [Fact]
    public async Task FlagsDtosWithoutBase()
    {
        string source = """
            namespace Sample.Core;

            public sealed class OrderDto
            {
            }
            """;
        Assert.Equal(["CR0044"], await AnalyzerRunner.RunAsync(new ApiContractAnalyzer(), source));
    }

    [Fact]
    public async Task FlagsServicesReturningEnvelopes()
    {
        string source = """
            namespace Sample.Core;

            public sealed record OrderDto : BaseDto;

            public interface IOrderService
            {
                Task<ApiResponse<OrderDto>> Detail(Guid id, CancellationToken ct);
                Task<OrderDto> Read(Guid id, CancellationToken ct);
            }
            """;
        Assert.Equal(["CR0045"], await AnalyzerRunner.RunAsync(new ApiContractAnalyzer(), source));
    }

    private static string Controller(string signature)
    {
        return $$"""
            namespace Sample.Core;

            {{Models}}

            public sealed class OrdersController : ControllerBase
            {
                [HttpGet]
                {{signature}}
                {
                    throw new NotSupportedException();
                }
            }
            """;
    }
}
