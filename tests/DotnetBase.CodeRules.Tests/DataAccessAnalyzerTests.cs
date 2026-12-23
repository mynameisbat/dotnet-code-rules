using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class DataAccessAnalyzerTests
{
    private const string Entities = """
        public sealed class Customer : BaseEntity
        {
            public string Name { get; set; } = "";
        }

        public sealed class Order : BaseEntity
        {
            public Guid CustomerId { get; set; }
        }
        """;

    [Fact]
    public async Task FlagsNavigationProperties()
    {
        string source = """
            namespace Sample.Core;

            public sealed class Customer : BaseEntity
            {
                public List<Order> Orders { get; set; } = [];
            }

            public sealed class Order : BaseEntity
            {
                public Customer? Customer { get; set; }
                public Guid CustomerId { get; set; }
            }
            """;
        Assert.Equal(["CR0030", "CR0030"], await AnalyzerRunner.RunAsync(new DataAccessAnalyzer(), source));
    }

    [Theory]
    [InlineData("foreach (Guid id in ids) { await unitOfWork.SaveAsync(ct); }", "CR0032")]
    [InlineData("for (int i = 0; i < ids.Count; i++) { await unitOfWork.GetQuery<Order>().ToListAsync(ct); }", "CR0032")]
    [InlineData("while (ids.Count > 0) { await unitOfWork.SaveAsync(ct); ids.Clear(); }", "CR0032")]
    [InlineData("do { await unitOfWork.SaveAsync(ct); } while (ids.Count > 0);", "CR0032")]
    [InlineData("await Task.WhenAll(ids.Select(id => unitOfWork.GetQuery<Order>().FirstAsync(x => x.Id == id, ct)));", "CR0032")]
    [InlineData("await Task.WhenAll(ids.Select(id => unitOfWork.GetQuery<Order>().FirstAsync(x => x.Id == id, ct)).ToList());",
        "CR0032")]
    [InlineData("Task<Order>[] tasks = ids.Select(id => unitOfWork.GetQuery<Order>().FirstAsync(x => x.Id == id, ct)).ToArray();"
        + " await Task.WhenAll(tasks);", "CR0032")]
    [InlineData("foreach (Guid id in ids) { unitOfWork.SaveChanges(); }", "CR0032")]
    [InlineData("foreach (Guid id in ids) { unitOfWork.GetQuery<Order>().ToList(); }", "CR0032")]
    [InlineData("foreach (Guid id in ids) { Order? o = unitOfWork.GetQuery<Order>().FirstOrDefault(x => x.Id == id); }", "CR0032")]
    [InlineData("foreach (Guid id in ids) { int n = unitOfWork.GetQuery<Order>().Count(); }", "CR0032")]
    [InlineData("for (int i = 0; i < 3; i++) { try { await unitOfWork.SaveAsync(ct); break; } catch (InvalidOperationException) { } }",
        "CR0032")]
    [InlineData("while (true) { try { await unitOfWork.SaveAsync(ct); break; } catch (InvalidOperationException) { } }", "CR0032")]
    [InlineData("foreach (Guid id in ids.Where(x => ids.Chunk(1).Any())) { await unitOfWork.SaveAsync(ct); }", "CR0032")]
    [InlineData("foreach (Guid id in ids.Chunk(100).SelectMany(c => c)) { await unitOfWork.SaveAsync(ct); }", "CR0032")]
    [InlineData("int count = (await unitOfWork.GetQuery<Order>().ToListAsync(ct)).Count;", "CR0033")]
    [InlineData("int count = unitOfWork.GetQuery<Order>().ToList().Count;", "CR0033")]
    [InlineData("int count = unitOfWork.GetQuery<Order>().Select(o => o.CustomerId).ToList().Count;", "CR0033")]
    [InlineData("int count = (await unitOfWork.GetQuery<Order>().ToArrayAsync(ct)).Length;", "CR0033")]
    public async Task FlagsWastefulQueries(string statement, string id)
    {
        Assert.Equal([id], await AnalyzerRunner.RunAsync(new DataAccessAnalyzer(), Runner(statement)));
    }

    [Theory]
    [InlineData("foreach (Guid[] batch in ids.Chunk(100)) { await unitOfWork.SaveAsync(ct); }")]
    [InlineData("foreach (Guid id in ids) { List<Guid> copy = ids.ToList(); int n = ids.Count(); Guid first = ids.First(); }")]
    [InlineData("foreach (Guid id in ids) { await unitOfWork.AddAsync(new Order(), ct); }")]
    [InlineData("foreach (Guid id in ids) { await unitOfWork.AddRangeAsync([new Order()], ct); }")]
    [InlineData("DbContext db = new(new DbContextOptions<DbContext>()); foreach (Guid id in ids) { await db.AddAsync(new Order(), ct); }")]
    [InlineData("await Task.WhenAll(ids.Select(id => Task.Delay(1, ct)));")]
    [InlineData("int count = await unitOfWork.GetQuery<Order>().CountAsync(ct);")]
    [InlineData("List<Order> rows = await unitOfWork.GetQuery<Order>().Where(o => ids.Contains(o.Id)).ToListAsync(ct);")]
    [InlineData("int count = ids.Where(id => id != Guid.Empty).ToList().Count;")]
    [InlineData("int count = ids.ToArray().Length;")]
    public async Task AllowsSetBasedQueries(string statement)
    {
        Assert.Empty(await AnalyzerRunner.RunAsync(new DataAccessAnalyzer(), Runner(statement)));
    }

    [Fact]
    public async Task FlagsInclude()
    {
        string source = """
            namespace Sample.Core;

            public sealed class Customer : BaseEntity
            {
            }

            public sealed class Order : BaseEntity
            {
                public Customer? Customer { get; set; }
            }

            public static class Queries
            {
                public static IQueryable<Order> WithCustomer(IQueryable<Order> orders)
                {
                    return orders.Include(o => o.Customer);
                }
            }
            """;
        Assert.Equal(["CR0030", "CR0031"], await AnalyzerRunner.RunAsync(new DataAccessAnalyzer(), source));
    }

    private static string Runner(string statement)
    {
        return $$"""
            namespace Sample.Core;

            {{Entities}}

            public sealed class Runner(IUnitOfWork unitOfWork)
            {
                public async Task Run(List<Guid> ids, CancellationToken ct)
                {
                    {{statement}}
                }
            }
            """;
    }
}
