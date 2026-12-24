using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class PagingAnalyzerTests
{
    private const string Entities = """
        public sealed class Customer : BaseEntity
        {
            public string Name { get; set; } = "";
        }

        public sealed class Order : BaseEntity
        {
            public string Name { get; set; } = "";
            public Customer Customer { get; set; } = new();
        }

        public sealed record OrderRow(Guid Id, string Name);
        """;

    [Theory]
    [InlineData("await orders.OrderBy(o => o.Name).PageAsync(o => o.Name, query, ct);")]
    [InlineData("await orders.OrderBy(o => o.No).ThenBy(o => o.Name).PageAsync(o => o.Name, query, ct);")]
    [InlineData("await orders.OrderBy(o => o.Name).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.OrderBy(o => o.Customer.Name).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.Search(\"a\", o => o.Name).OrderBy(o => o.Name).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.OrderBy(\"Name\", false).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.OrderBy(\"Name\", false).ThenBy(o => o.Name).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await (from o in orders orderby o.Name select o).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await ByName(orders).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await ByNameProperty.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("orders.OrderBy(o => o.Name).Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("orders.Take(5).Select(o => o.Name).ToList();")]
    [InlineData("orders.Skip(5).Select(o => o.Name).ToList();")]
    [InlineData("orders.Skip(5).Take(5).Select(o => o.Name).ToList();")]
    [InlineData("orders.OrderBy(o => o.No).Select(o => o.Name).Distinct().Take(5).ToList();")]
    [InlineData("orders.OrderBy(o => o.No).GroupBy(o => o.Name).Select(g => g.Key).Take(5).ToList();")]
    [InlineData("unitOfWork.GetQuery<Order>().Take(1).Select(o => o.Name).ToList();")]
    public async Task FlagsPagingWithoutUniqueLastKey(string statement)
    {
        Assert.Equal(["CR0034"], await AnalyzerRunner.RunAsync(new PagingAnalyzer(), Runner(statement)));
    }

    [Theory]
    [InlineData("IOrderedQueryable<Order> sorted = sort switch { \"a\" => orders.OrderBy(o => o.Name), _ => orders.OrderBy(o => o.No) };"
        + " await sorted.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("IOrderedQueryable<Order> sorted = orders.OrderBy(o => o.No); if (sort == \"a\") { sorted = orders.OrderBy(o => o.Name); }"
        + " await sorted.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("IOrderedQueryable<Order> sorted = sort == \"a\" ? orders.OrderBy(o => o.No) : orders.OrderBy(o => o.Name);"
        + " await sorted.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("IOrderedQueryable<Order> sorted = sort switch { \"a\" => orders.OrderBy(o => o.No),"
        + " _ => throw new InvalidOperationException() };"
        + " sorted = sorted.ThenBy(o => o.Name); await sorted.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("var sorted = orders.OrderBy(o => o.Name); await sorted.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("IOrderedQueryable<Order> sorted = orders.OrderBy(o => o.No); sorted = orders.OrderBy(o => o.Name);"
        + " await sorted.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("IQueryable<Order> sorted = orders.OrderBy(o => o.No); if (sort == \"a\") { sorted = orders.OrderBy(o => o.Name); }"
        + " sorted = sorted.Where(o => o.Name != \"\"); sorted.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.Name); IQueryable<Order> f = q.Where(o => o.Name != \"\"); q = f; "
        + "q.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.Name); IQueryable<Order> f = q.Where(o => o.Name != \"\"); q = "
        + "orders.OrderBy(o => o.No); q = f; q.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IOrderedQueryable<Order> q = orders.OrderBy(o => o.Name); q = sort == \"a\" ? q : orders.OrderBy(o => o.No); "
        + "await q.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); Reorder(); q.Skip(1).Take(2).Select(o => o.Name).ToList(); void "
        + "Reorder() { q = orders.OrderBy(o => o.Name); }")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); Action page = () => q.Skip(1).Take(2).Select(o => "
        + "o.Name).ToList(); q = orders.OrderBy(o => o.Name); page();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); foreach (Guid id in ids) { q.Skip(1).Take(2).Select(o => "
        + "o.Name).ToList(); q = orders.OrderBy(o => o.Name); }")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); while (ids.Count > 0) { q.Skip(1).Take(2).Select(o => "
        + "o.Name).ToList(); q = orders.OrderBy(o => o.Name); }")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.Name); Page(); q = orders.OrderBy(o => o.No); void Page() { "
        + "q.Skip(1).Take(2).Select(o => o.Name).ToList(); }")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); Action reorder = () => q = orders.OrderBy(o => o.Name); "
        + "reorder(); q.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); Action twice = () => { q.Skip(1).Take(2).Select(o => "
        + "o.Name).ToList(); q = orders.OrderBy(o => o.Name); }; twice(); twice();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); again: q.Skip(1).Take(2).Select(o => o.Name).ToList(); q = "
        + "orders.OrderBy(o => o.Name); if (ids.Count > 0) { goto again; }")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); void Reorder() { q = orders.OrderBy(o => o.Name); }"
        + " q = orders.OrderBy(o => o.No); Reorder(); q.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); Action reorder = () => q = orders.OrderBy(o => o.Name);"
        + " q = orders.OrderBy(o => o.No); reorder(); q.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IQueryable<Order>? q = null; q ??= orders.OrderBy(o => o.Name); q.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); (q, int n) = (orders.OrderBy(o => o.Name), 1);"
        + " q.Skip(n).Take(2).Select(o => o.Name).ToList();")]
    public async Task FollowsLocalVariables(string statement)
    {
        Assert.Equal(["CR0034"], await AnalyzerRunner.RunAsync(new PagingAnalyzer(), Runner(statement)));
    }

    [Theory]
    [InlineData("await orders.OrderBy(o => o.No).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.OrderByDescending(o => o.Id).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.OrderBy(o => o.Name).ThenBy(o => o.No).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.OrderBy(o => o.Name).ThenByDescending(o => o.Id).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.OrderBy(o => o.Name).ThenBy(o => o.Customer.No).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.Search(\"a\", o => o.Name).OrderBy(o => o.Name).ThenBy(o => o.No)"
        + ".PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.OrderBy(\"Name\", false).ThenBy(o => o.No).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.OrderBy(\"No\", false).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.AsNoTracking().Where(o => o.Name != \"\").OrderBy(o => o.Name).ThenBy(o => o.No)"
        + ".PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await (from o in orders orderby o.Name, o.No select o).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await ByNo(orders).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await ByNoProperty.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await Page(ByNo(orders), query, ct);")]
    [InlineData("IOrderedQueryable<Order> sorted = sort switch { \"a\" => orders.OrderBy(o => o.Name).ThenBy(o => o.No),"
        + " \"b\" => throw new InvalidOperationException(), _ => orders.OrderBy(o => o.No) };"
        + " await sorted.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("IOrderedQueryable<Order> sorted = orders.OrderBy(o => o.No); if (sort == \"a\") { sorted = orders.OrderBy(o => o.Id); }"
        + " await sorted.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("IQueryable<Order> sorted = unitOfWork.GetQuery<Order>(); sorted = sorted.OrderBy(o => o.No);"
        + " sorted.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IQueryable<Order> sorted = orders.OrderBy(o => o.No); sorted = sorted.Where(o => o.Name != \"\");"
        + " sorted.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IOrderedQueryable<Order> sorted = orders.OrderBy(o => o.No);"
        + " await sorted.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct); sorted = orders.OrderBy(o => o.Name);")]
    [InlineData("orders.OrderBy(o => o.No).Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("orders.OrderBy(o => o.Name).ThenBy(o => o.Id).Where(o => o.Name != \"\").Select(o => o.Name)"
        + ".Skip(1).Take(2).ToList();")]
    [InlineData("orders.Select(o => new { o.Name, o.No }).OrderBy(x => x.Name).ThenBy(x => x.No).Take(3).ToList();")]
    [InlineData("ids.Skip(1).Take(2).ToList();")]
    [InlineData("List<Order> memory = orders.ToList(); memory.Skip(1).Take(2).ToList();")]
    [InlineData("orders.AsEnumerable().Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.Name); q = q.OrderBy(o => o.No); q.Skip(1).Take(2).Select(o => "
        + "o.Name).ToList();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.Name); q = orders.OrderBy(o => o.No); q.Skip(1).Take(2).Select(o => "
        + "o.Name).ToList();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); IQueryable<Order> f = q.Where(o => o.Name != \"\"); q = f; "
        + "q.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); q.Skip(1).Take(2).Select(o => o.Name).ToList(); q = "
        + "orders.OrderBy(o => o.Name);")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); foreach (Guid id in ids) { q = q.Where(o => o.Name != \"\"); } "
        + "q.Skip(1).Take(2).Select(o => o.Name).ToList();")]
    [InlineData("foreach (Guid id in ids) { IQueryable<Order> q = orders.OrderBy(o => o.No); q.Skip(1).Take(2).Select(o => "
        + "o.Name).ToList(); q = orders.OrderBy(o => o.Name); }")]
    public async Task AllowsDeterministicPaging(string statement)
    {
        Assert.Empty(await AnalyzerRunner.RunAsync(new PagingAnalyzer(), Runner(statement)));
    }

    [Fact]
    public async Task SkipsParameterReceivers()
    {
        string source = $$"""
            namespace Sample.Core;

            {{Entities}}

            public static class Paging
            {
                public static async Task<List<string>> Page(IQueryable<Order> source, int skip, CancellationToken ct)
                {
                    return await source.Skip(skip).Take(10).Select(o => o.Name).ToListAsync(ct);
                }

                public static async Task<PagedResult<string>> Sorted(
                    IOrderedQueryable<Order> source, BaseQueryDto query, CancellationToken ct)
                {
                    return await source.PageAsync(o => o.Name, query, ct);
                }
            }
            """;
        Assert.Empty(await AnalyzerRunner.RunAsync(new PagingAnalyzer(), source));
    }

    [Theory]
    [InlineData("await orders.OrderBy(o => o.No).Skip(1).Take(2).ToListAsync(ct);")]
    [InlineData("orders.OrderBy(o => o.No).Skip(1).Take(2).ToList();")]
    [InlineData("orders.OrderBy(o => o.No).Skip(1).Take(2).ToArray();")]
    [InlineData("await orders.OrderBy(o => o.No).Skip(1).Take(2).ToArrayAsync(ct);")]
    [InlineData("await foreach (Order o in orders.OrderBy(o => o.No).Take(2).AsAsyncEnumerable()) { }")]
    [InlineData("await orders.OrderBy(o => o.No).PageAsync(query, ct);")]
    [InlineData("IQueryable<Order> page = orders.OrderBy(o => o.No).Take(5); await page.ToListAsync(ct);")]
    [InlineData("IQueryable<Order> page = orders.OrderBy(o => o.No); page = page.Take(5); await page.ToListAsync(ct);")]
    [InlineData("await orders.OrderBy(o => o.No).Take(5).Where(o => o.Name != \"\").ToListAsync(ct);")]
    [InlineData("await orders.OrderBy(o => o.No).PageAsync(o => o, query, ct);")]
    [InlineData("await orders.AsTracking().OrderBy(o => o.No).Take(5).ToListAsync(ct);")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No).Take(5); q = q.AsTracking(); var r = await q.ToListAsync(ct);")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No).Take(5); IQueryable<Order> f = q.Where(o => o.Name != \"\"); q = "
        + "f; var r = await q.ToListAsync(ct);")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No).Take(5); q = await Task.FromResult(q); var r = await "
        + "q.ToListAsync(ct);")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No).Take(5); q = q.Where(o => o.Name != \"\"); q = q.Where(o => "
        + "o.Name != \"\"); q = q.Where(o => o.Name != \"\"); q = q.Where(o => o.Name != \"\"); q = q.Where(o => o.Name != "
        + "\"\"); q = q.Where(o => o.Name != \"\"); q = q.Where(o => o.Name != \"\"); q = q.Where(o => o.Name != \"\"); q = "
        + "q.Where(o => o.Name != \"\"); q = q.Where(o => o.Name != \"\"); q = q.Where(o => o.Name != \"\"); q = q.Where(o "
        + "=> o.Name != \"\"); q = q.Where(o => o.Name != \"\"); q = q.Where(o => o.Name != \"\"); q = q.Where(o => o.Name "
        + "!= \"\"); q = q.Where(o => o.Name != \"\"); var r = await q.ToListAsync(ct);")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No).Take(5); if (sort == \"a\") { q = q.Where(o => o.Name != \"\"); "
        + "} if (sort == \"a\") { q = q.Where(o => o.Name != \"\"); } if (sort == \"a\") { q = q.Where(o => o.Name != "
        + "\"\"); } if (sort == \"a\") { q = q.Where(o => o.Name != \"\"); } if (sort == \"a\") { q = q.Where(o => o.Name "
        + "!= \"\"); } if (sort == \"a\") { q = q.Where(o => o.Name != \"\"); } if (sort == \"a\") { q = q.Where(o => "
        + "o.Name != \"\"); } if (sort == \"a\") { q = q.Where(o => o.Name != \"\"); } if (sort == \"a\") { q = q.Where(o "
        + "=> o.Name != \"\"); } if (sort == \"a\") { q = q.Where(o => o.Name != \"\"); } if (sort == \"a\") { q = "
        + "q.Where(o => o.Name != \"\"); } if (sort == \"a\") { q = q.Where(o => o.Name != \"\"); } if (sort == \"a\") { q "
        + "= q.Where(o => o.Name != \"\"); } if (sort == \"a\") { q = q.Where(o => o.Name != \"\"); } var r = await "
        + "q.ToListAsync(ct);")]
    [InlineData("IQueryable<Order> q = orders.OrderBy(o => o.No); foreach (Guid id in ids) { var r = await q.ToListAsync(ct); q = "
        + "q.Take(5); }")]
    public async Task FlagsPagedEntities(string statement)
    {
        Assert.Equal(["CR0035"], await AnalyzerRunner.RunAsync(new PagingAnalyzer(), Runner(statement)));
    }

    [Fact]
    public async Task FlagsBothRulesWhenUnorderedEntitiesArePaged()
    {
        IReadOnlyList<string> ids = await AnalyzerRunner.RunAsync(
            new PagingAnalyzer(), Runner("await orders.Take(5).ToListAsync(ct);"));
        Assert.Equal(["CR0034", "CR0035"], ids);
    }

    [Theory]
    [InlineData("await orders.OrderBy(o => o.No).Skip(1).Take(2).Select(o => o.Name).ToListAsync(ct);")]
    [InlineData("await orders.OrderBy(o => o.No).Select(o => new OrderRow(o.Id, o.Name)).Skip(1).Take(2).ToListAsync(ct);")]
    [InlineData("await orders.OrderBy(o => o.No).PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);")]
    [InlineData("await orders.ToListAsync(ct);")]
    [InlineData("await orders.Where(o => o.Name != \"\").ToListAsync(ct);")]
    [InlineData("Order? one = await orders.FirstOrDefaultAsync(o => o.Id == ids[0], ct);")]
    [InlineData("Order one = await orders.SingleAsync(o => o.Id == ids[0], ct);")]
    [InlineData("orders.AsEnumerable().Take(5).ToList();")]
    public async Task AllowsProjectionsAndLoadModifySave(string statement)
    {
        Assert.Empty(await AnalyzerRunner.RunAsync(new PagingAnalyzer(), Runner(statement)));
    }

    [Theory]
    [InlineData("await orders.AsTracking().OrderBy(o => o.No).Take(5).ToListAsync(ct); await unitOfWork.SaveAsync(ct);", "", true)]
    [InlineData("IQueryable<Order> q = unitOfWork.GetQuery<Order>().AsTracking().OrderBy(o => o.No); q = q.Take(5);"
        + " var r = await q.ToListAsync(ct); await unitOfWork.SaveAsync(ct);", "", true)]
    [InlineData("await orders.AsTracking().OrderBy(o => o.No).Take(5).ToListAsync(ct);", "", false)]
    [InlineData("await orders.AsTracking().OrderBy(o => o.No).Take(5).ToListAsync(ct);",
        "private async Task Other(CancellationToken ct) { await unitOfWork.SaveAsync(ct); }", false)]
    [InlineData("await orders.AsTracking().OrderBy(o => o.No).Take(5).ToListAsync(ct);"
        + " Func<Task> save = async () => await unitOfWork.SaveAsync(ct);", "", true)]
    public async Task ExemptsTrackedPagesOnlyWhenTheSameMemberSaves(string statement, string members, bool clean)
    {
        IReadOnlyList<string> ids = await AnalyzerRunner.RunAsync(new PagingAnalyzer(), Runner(statement, members));
        Assert.Equal(clean ? [] : ["CR0035"], ids);
    }

    [Fact]
    public async Task DoesNotTrustAutoGeneratedHeaders()
    {
        string source = "// <auto-generated/>\n" + Runner("await orders.OrderBy(o => o.Name).PageAsync(o => o.Name, query, ct);");
        Assert.Equal(["CR0034"], await AnalyzerRunner.RunAsync(new PagingAnalyzer(), source));
    }

    private static string Runner(string statement, string members = "")
    {
        return $$"""
            namespace Sample.Core;

            {{Entities}}

            public sealed class Runner(IUnitOfWork unitOfWork)
            {
                private IOrderedQueryable<Order> ByNameProperty => unitOfWork.GetQuery<Order>().OrderBy(o => o.Name);

                private IOrderedQueryable<Order> ByNoProperty
                {
                    get
                    {
                        return unitOfWork.GetQuery<Order>().OrderBy(o => o.No);
                    }
                }

                public async Task Run(List<Guid> ids, string sort, BaseQueryDto query, CancellationToken ct)
                {
                    IQueryable<Order> orders = unitOfWork.GetQuery<Order>();
                    {{statement}}
                }

                {{members}}

                private static IOrderedQueryable<Order> ByName(IQueryable<Order> source)
                {
                    return source.OrderBy(o => o.Name);
                }

                private static IOrderedQueryable<Order> ByNo(IQueryable<Order> source)
                {
                    return source.OrderBy(o => o.Name).ThenBy(o => o.No);
                }

                private static Task<PagedResult<OrderRow>> Page(IOrderedQueryable<Order> source, BaseQueryDto query, CancellationToken ct)
                {
                    return source.PageAsync(o => new OrderRow(o.Id, o.Name), query, ct);
                }
            }
            """;
    }
}
