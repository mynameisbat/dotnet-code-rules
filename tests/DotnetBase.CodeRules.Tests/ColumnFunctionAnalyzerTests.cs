using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class ColumnFunctionAnalyzerTests
{
    private const string Entities = """
        public enum OrderState { Open, Closed }

        public sealed class Customer : BaseEntity
        {
            public string Name { get; set; } = "";
        }

        public sealed class Order : BaseEntity
        {
            public string Name { get; set; } = "";
            public DateTime At { get; set; }
            public DateTime? Due { get; set; }
            public OrderState State { get; set; }
            public List<string> Tags { get; set; } = [];
        }
        """;

    [Theory]
    [InlineData("orders.Where(o => o.Name.ToLower() == term);")]
    [InlineData("orders.Where(o => o.Name.ToUpper() == term);")]
    [InlineData("orders.Where(o => o.Name.ToLowerInvariant() == term);")]
    [InlineData("orders.Where(o => o.Name.ToUpperInvariant() == term);")]
    [InlineData("orders.Where(o => o.Name.Trim() == term);")]
    [InlineData("orders.Where(o => o.Name.TrimStart() == term);")]
    [InlineData("orders.Where(o => o.Name.TrimEnd() == term);")]
    [InlineData("orders.Where(o => o.Name.Substring(1) == term);")]
    [InlineData("orders.Where(o => o.Name.Replace(\"a\", \"b\") == term);")]
    [InlineData("orders.Where(o => o.Name.ToString() == term);")]
    [InlineData("orders.Where(o => o.No.ToString() == term);")]
    [InlineData("orders.Where(o => o.Id.ToString() == term);")]
    [InlineData("orders.Where(o => o.At.ToString() == term);")]
    [InlineData("orders.Where(o => o.State.ToString() == term);")]
    [InlineData("orders.Where(o => o.Name.Contains(term));")]
    [InlineData("orders.Where(o => o.Name.StartsWith(term));")]
    [InlineData("orders.Where(o => o.Name.EndsWith(term));")]
    [InlineData("orders.Where(o => o.Name.IndexOf(term) >= 0);")]
    [InlineData("orders.Where(o => o.Name.Equals(term, StringComparison.OrdinalIgnoreCase));")]
    [InlineData("orders.Where(o => string.Equals(o.Name, term, StringComparison.OrdinalIgnoreCase));")]
    [InlineData("orders.Where(o => string.Equals(term, o.Name, StringComparison.OrdinalIgnoreCase));")]
    [InlineData("orders.Where(o => o.At.Date == from);")]
    [InlineData("orders.Where(o => o.At.Year == 2024);")]
    [InlineData("orders.Where(o => o.At.Month == 1);")]
    [InlineData("orders.Where(o => o.At.Day == 1);")]
    [InlineData("orders.Where(o => o.At.Hour == 1);")]
    [InlineData("orders.Where(o => o.At.DayOfWeek == DayOfWeek.Monday);")]
    [InlineData("orders.Where(o => o.Due.Value.Date == from);")]
    [InlineData("orders.Where(o => o.Due.HasValue && o.Due.Value.Year == 2024);")]
    [InlineData("orders.Where(o => o.At.Date.AddDays(1) == from);")]
    [InlineData("orders.Where(o => (o.No + 1).ToString() == term);")]
    [InlineData("orders.OrderBy(o => o.Name.ToLower());")]
    [InlineData("orders.OrderByDescending(o => o.At.Date);")]
    [InlineData("orders.OrderBy(o => o.No).ThenBy(o => o.Name.Trim());")]
    [InlineData("orders.OrderBy(o => o.No).ThenByDescending(o => o.At.Year);")]
    [InlineData("orders.Join(customers, o => o.Name.ToLower(), c => c.Name, (o, c) => o.Id);")]
    [InlineData("orders.Join(customers, o => o.Name, c => c.Name.ToLower(), (o, c) => o.Id);")]
    [InlineData("orders.GroupBy(o => o.At.Date);")]
    [InlineData("orders.Any(o => o.Name.Trim() == term);")]
    [InlineData("orders.All(o => o.Name.Trim() == term);")]
    [InlineData("orders.Count(o => o.Name.Trim() == term);")]
    [InlineData("orders.First(o => o.Name.Trim() == term);")]
    [InlineData("orders.FirstOrDefault(o => o.Name.Trim() == term);")]
    [InlineData("orders.Single(o => o.Name.Trim() == term);")]
    [InlineData("orders.SingleOrDefault(o => o.Name.Trim() == term);")]
    [InlineData("await orders.AnyAsync(o => o.Name.ToLower() == term, ct);")]
    [InlineData("await orders.CountAsync(o => o.At.Date == from, ct);")]
    [InlineData("await orders.FirstOrDefaultAsync(o => o.Name.ToLower() == term, ct);")]
    [InlineData("await orders.SingleAsync(o => o.Name.ToLower() == term, ct);")]
    [InlineData("var rows = from o in orders where o.Name.ToLower() == term select o;")]
    [InlineData("var rows = from o in orders orderby o.Name.ToLower() select o;")]
    [InlineData("var rows = from o in orders join c in customers on o.Name.ToLower() equals c.Name select o;")]
    [InlineData("orders.Where(o => customers.Any(c => c.Name.ToLower() == o.Name));")]
    [InlineData("orders.Where(o => o.Tags.Any(t => t.ToLower() == term));")]
    [InlineData("orders.Where(o => o.Name != \"\").Where(o => o.Name.Trim() == term);")]
    public async Task FlagsFunctionsOnColumns(string statement)
    {
        Assert.Equal(["CR0036"], await AnalyzerRunner.RunAsync(new ColumnFunctionAnalyzer(), Runner(statement)));
    }

    [Fact]
    public async Task FlagsEveryFunctionInAChain()
    {
        IReadOnlyList<string> ids = await AnalyzerRunner.RunAsync(
            new ColumnFunctionAnalyzer(), Runner("orders.Where(o => o.Name.Trim().ToLower() == term);"));
        Assert.Equal(["CR0036", "CR0036"], ids);
    }

    [Theory]
    [InlineData("orders.Where(o => o.Name == term.Trim());")]
    [InlineData("orders.Where(o => o.Name == term.ToLower());")]
    [InlineData("orders.Where(o => o.Name == term.Substring(1));")]
    [InlineData("orders.Where(o => o.Name == term.ToString());")]
    [InlineData("orders.Where(o => o.Name == from.ToString());")]
    [InlineData("orders.Where(o => o.Name.Equals(term));")]
    [InlineData("orders.Where(o => o.Name == term);")]
    [InlineData("orders.Where(o => o.Name.Length > 3);")]
    [InlineData("orders.Where(o => o.Name == null);")]
    [InlineData("orders.Where(o => ids.Contains(o.Id));")]
    [InlineData("orders.Where(o => !ids.Contains(o.Id));")]
    [InlineData("orders.Where(o => o.Tags.Contains(term));")]
    [InlineData("orders.Where(o => o.At >= from && o.At < from.AddDays(1));")]
    [InlineData("orders.Where(o => o.At >= from.Date);")]
    [InlineData("orders.Where(o => o.Due >= from);")]
    [InlineData("orders.Where(o => o.Due.HasValue);")]
    [InlineData("orders.Where(o => o.Due != null && o.Due.Value > from);")]
    [InlineData("orders.Search(term, o => o.Name);")]
    [InlineData("orders.Where(o => EF.Functions.Like(o.Name, \"%a%\"));")]
    [InlineData("orders.OrderBy(o => o.Name).ThenBy(o => o.No);")]
    [InlineData("orders.OrderBy(o => o.At).ThenByDescending(o => o.Id);")]
    [InlineData("orders.Select(o => o.Name.ToLower());")]
    [InlineData("orders.Select(o => o.At.Date);")]
    [InlineData("orders.ToList().Where(o => o.Name.ToLower() == term);")]
    [InlineData("orders.AsEnumerable().Where(o => o.Name.ToLower() == term);")]
    [InlineData("orders.AsEnumerable().Any(o => o.Name.Contains(term));")]
    [InlineData("List<Order> rows = orders.ToList(); rows.Where(o => o.At.Date == from);")]
    [InlineData("Func<Order, bool> match = o => o.Name.ToLower() == term; match(new Order());")]
    [InlineData("ids.Where(id => id.ToString() == term);")]
    [InlineData("orders.Where(o => customers.Any(c => c.Name == term.Trim()));")]
    public async Task AllowsRawColumnComparisons(string statement)
    {
        Assert.Empty(await AnalyzerRunner.RunAsync(new ColumnFunctionAnalyzer(), Runner(statement)));
    }

    [Fact]
    public async Task DoesNotTrustAutoGeneratedHeaders()
    {
        string source = "// <auto-generated/>\n" + Runner("orders.Where(o => o.Name.ToLower() == term);");
        Assert.Equal(["CR0036"], await AnalyzerRunner.RunAsync(new ColumnFunctionAnalyzer(), source));
    }

    private static string Runner(string statement)
    {
        return $$"""
            namespace Sample.Core;

            {{Entities}}

            public sealed class Runner(IUnitOfWork unitOfWork)
            {
                public async Task Run(List<Guid> ids, string term, DateTime from, CancellationToken ct)
                {
                    IQueryable<Order> orders = unitOfWork.GetQuery<Order>();
                    IQueryable<Customer> customers = unitOfWork.GetQuery<Customer>();
                    {{statement}}
                    await Task.CompletedTask;
                }
            }
            """;
    }
}
