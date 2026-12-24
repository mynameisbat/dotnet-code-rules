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
    [InlineData("int c = unitOfWork.GetQuery<Order>().AsEnumerable().ToList().Count;", "CR0033")]
    [InlineData("IEnumerable<Order> rows = unitOfWork.GetQuery<Order>(); int c = rows.ToList().Count;", "CR0033")]
    [InlineData("int c = unitOfWork.GetQuery<Order>().AsEnumerable().Where(o => o.CustomerId != Guid.Empty).ToArray().Length;", "CR0033")]
    [InlineData("IEnumerable<Order> rows = []; rows = unitOfWork.GetQuery<Order>(); int c = rows.ToList().Count;", "CR0033")]
    [InlineData("IEnumerable<Order> rows = unitOfWork.GetQuery<Order>(); rows = rows.Where(o => o.CustomerId != Guid.Empty); int "
        + "c = rows.ToList().Count;", "CR0033")]
    [InlineData("IEnumerable<Order> rows = []; if (ids.Count > 0) { rows = unitOfWork.GetQuery<Order>(); } int c = "
        + "rows.ToList().Count;", "CR0033")]
    [InlineData("IEnumerable<Order> rows = ids.Count > 0 ? unitOfWork.GetQuery<Order>() : []; int c = rows.ToList().Count;", "CR0033")]
    [InlineData("int c = (await unitOfWork.GetQuery<Order>().AsAsyncEnumerable().ToListAsync(ct)).Count;", "CR0033")]
    [InlineData("int c = ids.SelectMany(id => unitOfWork.GetQuery<Order>().AsEnumerable()).ToList().Count;", "CR0033")]
    [InlineData("IEnumerable<Order> Load() => unitOfWork.GetQuery<Order>(); int c = Load().ToList().Count;", "CR0033")]
    [InlineData("IEnumerable<Order>? rows = null; rows ??= unitOfWork.GetQuery<Order>(); int c = rows.ToList().Count;", "CR0033")]
    [InlineData("IEnumerable<Order> rows; (rows, int n) = (unitOfWork.GetQuery<Order>(), 1); int c = rows.ToList().Count;", "CR0033")]
    [InlineData("IQueryable<Order> orders = unitOfWork.GetQuery<Order>(); if (orders is IEnumerable<Order> rows) { int c = "
        + "rows.ToList().Count; }", "CR0033")]
    [InlineData("IEnumerable<Order> rows = []; rows = (unitOfWork.GetQuery<Order>()); int c = rows.ToList().Count;", "CR0033")]
    [InlineData("foreach (IEnumerable<Order> rows in new[] { unitOfWork.GetQuery<Order>().AsEnumerable() }) { int c = "
        + "rows.ToList().Count; }", "CR0033")]
    [InlineData("IEnumerable<Guid> rows = ids; Func<IEnumerable<Guid>> load = () => ids; rows = load(); int c = "
        + "rows.ToList().Count;", "CR0033")]
    [InlineData("int c = ids.AsQueryable().ToList().Count;", "CR0033")]
    [InlineData("int c = ids.Concat(unitOfWork.GetQuery<Order>().Select(o => o.Id)).ToList().Count;", "CR0033")]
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
    [InlineData("List<Order> rows = await unitOfWork.GetQuery<Order>().ToListAsync(ct); int c = rows.Where(o => o.CustomerId != "
        + "Guid.Empty).ToList().Count;")]
    [InlineData("IEnumerable<Order> rows = await unitOfWork.GetQuery<Order>().ToListAsync(ct); int c = rows.ToArray().Length;")]
    [InlineData("IEnumerable<Order> rows = unitOfWork.GetQuery<Order>(); rows = rows.ToList(); int c = rows.ToList().Count;")]
    [InlineData("Dictionary<Guid, int> map = []; int c = map.Keys.Where(k => k != Guid.Empty).ToList().Count;")]
    [InlineData("int c = \"a,b\".Split(',').Where(x => x.Length > 0).ToList().Count;")]
    [InlineData("int c = \"ab\".Where(char.IsDigit).ToArray().Length;")]
    [InlineData("IEnumerable<Guid> rows = ids; int c = rows.ToList().Count;")]
    [InlineData("IEnumerable<Guid> rows = ids.Count > 0 ? ids.Where(x => x != Guid.Empty) : Enumerable.Empty<Guid>(); int c = "
        + "rows.ToList().Count;")]
    [InlineData("int c = ids.Concat(ids.ToArray()).ToList().Count;")]
    [InlineData("int c = Enumerable.Range(0, 3).Select(x => x + 1).ToList().Count;")]
    [InlineData("int c = ids.SelectMany(id => new[] { id }.Where(x => x != id)).ToList().Count;")]
    [InlineData("IEnumerable<Guid> rows = ids; foreach (Guid id in ids) { rows = rows.Where(x => x != id); } int c = "
        + "rows.ToList().Count;")]
    [InlineData("IEnumerable<Guid>? rows = null; rows ??= ids.Where(x => x != Guid.Empty); int c = rows.ToList().Count;")]
    [InlineData("int c = ids.ToLookup(x => x).ToList().Count + ids.ToHashSet().Where(x => x != "
        + "Guid.Empty).ToArray().Length;")]
    [InlineData("IEnumerable<Guid> rows = (ids.Where(x => x != Guid.Empty)); int c = rows.ToList().Count;")]
    [InlineData("int c = new System.IO.MemoryStream().ToArray().Length;")]
    public async Task AllowsSetBasedQueries(string statement)
    {
        Assert.Empty(await AnalyzerRunner.RunAsync(new DataAccessAnalyzer(), Runner(statement)));
    }

    [Theory]
    [InlineData("Rows.ToList().Count", "private IEnumerable<Order> Rows => unitOfWork.GetQuery<Order>();", true)]
    [InlineData("Load().ToList().Count", "private IEnumerable<Order> Load() { return unitOfWork.GetQuery<Order>(); }", true)]
    [InlineData("Keep(unitOfWork.GetQuery<Order>()).ToList().Count",
        "private static IEnumerable<T> Keep<T>(IEnumerable<T> source) => source;", true)]
    [InlineData("Keep(Keep(unitOfWork.GetQuery<Order>())).ToList().Count",
        "private static IEnumerable<T> Keep<T>(IEnumerable<T> source) => source.Where(x => x is not null);", true)]
    [InlineData("Keep(ids).ToList().Count", "private static IEnumerable<T> Keep<T>(IEnumerable<T> source) => source;", false)]
    [InlineData("Load().ToList().Count",
        "private IEnumerable<Order> Load() { return unitOfWork.GetQuery<Order>().ToList(); }", false)]
    [InlineData("Load().ToList().Count", "private IEnumerable<Order> Load() => Load();", true)]
    public async Task FollowsSequencesThroughMembers(string count, string members, bool flagged)
    {
        IReadOnlyList<string> found = await AnalyzerRunner.RunAsync(
            new DataAccessAnalyzer(), Runner("int c = " + count + ";", members));
        Assert.Equal(flagged ? ["CR0033"] : [], found);
    }

    [Theory]
    [InlineData("private IEnumerable<Order> Each() { foreach (Order o in unitOfWork.GetQuery<Order>()) { yield return o; } } "
        + "private int Size() => Each().ToList().Count;", "CR0033")]
    [InlineData("private static int Size(IEnumerable<Order> rows) => rows.ToList().Count; private int Call() => "
        + "Size(unitOfWork.GetQuery<Order>());", "CR0033")]
    [InlineData("private static int Size(IEnumerable<Order> rows) => rows.ToList().Count;", "CR0033")]
    [InlineData("private interface ISource { IEnumerable<Order> All(); } private static int Size(ISource s) => "
        + "s.All().ToList().Count;", "CR0033")]
    [InlineData("private readonly IEnumerable<Order> _rows = unitOfWork.GetQuery<Order>(); private int Size() => "
        + "_rows.ToList().Count;", "CR0033")]
    [InlineData("private IEnumerable<Order> Rows { get; } = unitOfWork.GetQuery<Order>(); private int Size() => "
        + "Rows.ToList().Count;", "CR0033")]
    [InlineData("private static int Size() { IEnumerable<Order> rows = []; Fill(out rows); return rows.ToList().Count; } "
        + "private static void Fill(out IEnumerable<Order> rows) { rows = []; }", "CR0033")]
    [InlineData("private int Size() { IEnumerable<Order> rows = []; (rows, int n) = Pair(); return rows.ToList().Count + n; } "
        + "private (IEnumerable<Order>, int) Pair() => (unitOfWork.GetQuery<Order>(), 1);", "CR0033")]
    [InlineData("private IEnumerable<Order> Swap(IEnumerable<Order> source) { source = unitOfWork.GetQuery<Order>(); return "
        + "source; } private int Size() => Swap([]).ToList().Count;", "CR0033")]
    [InlineData("private class Base { public virtual IEnumerable<Order> Load() => []; } "
        + "private static int Size(Base source) => source.Load().ToList().Count;", "CR0033")]
    [InlineData("private static IEnumerable<Guid> Keep(IEnumerable<Guid> source) { foreach (Guid x in source) { } return "
        + "source; } private static int Size(List<Guid> ids) => Keep(ids).ToList().Count;", null)]
    [InlineData("private async Task<IEnumerable<Order>> Load(CancellationToken ct) => await "
        + "unitOfWork.GetQuery<Order>().ToListAsync(ct); private async Task<int> Size(CancellationToken ct) => (await "
        + "Load(ct)).ToList().Count;", null)]
    [InlineData("private static int Size(List<List<Guid>> groups) => groups.SelectMany(g => g).ToList().Count;", null)]
    [InlineData("private static IEnumerable<Guid> Odd(IEnumerable<Guid> source) => source.Where(x => x != Guid.Empty); private "
        + "static int Size(Guid[] ids) => Odd(Odd(ids)).ToList().Count;", null)]
    public async Task FlagsSequencesNotProvenInMemory(string members, string? id)
    {
        IReadOnlyList<string> found = await AnalyzerRunner.RunAsync(new DataAccessAnalyzer(), Runner("", members));
        Assert.Equal(id is null ? [] : [id], found);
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

    private static string Runner(string statement, string members = "")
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

                {{members}}
            }
            """;
    }
}
