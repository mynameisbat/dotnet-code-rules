using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class ContextBoundaryAnalyzerTests
{
    private const string Library = """
        namespace Sample.Data
        {
            public sealed class Row
            {
                public int Id { get; set; }
            }

            public sealed class AppDbContext : Microsoft.EntityFrameworkCore.DbContext
            {
                public Microsoft.EntityFrameworkCore.DbSet<Row> Rows => Set<Row>();
            }

            public static class Registration
            {
                public static AppDbContext Create()
                {
                    return new AppDbContext();
                }
            }
        }
        """;

    [Theory]
    [InlineData("public sealed class Svc(AppDbContext db) { }")]
    [InlineData("public sealed class Svc { private readonly AppDbContext _db = Registration.Create(); }")]
    [InlineData("public sealed class Svc { public AppDbContext Db { get; } = Registration.Create(); }")]
    [InlineData("public sealed class Svc { public DbSet<Row> Rows { get; } = null; }")]
    [InlineData("public sealed class Svc { public DatabaseFacade Facade { get; } = null; }")]
    [InlineData("public sealed class Svc { public DbContext Db { get; } = null; }")]
    [InlineData("public sealed class Svc { public List<AppDbContext> Many { get; } = []; }")]
    [InlineData("public sealed class Svc { public AppDbContext[] Many { get; } = []; }")]
    [InlineData("public sealed class Svc { public Task<AppDbContext> Open() => null; }")]
    [InlineData("public sealed class Svc { public void Use(IDbContextFactory<AppDbContext> factory) { } }")]
    [InlineData("public sealed class Svc { public void Use(Func<AppDbContext, int> work) { } }")]
    [InlineData("public sealed class Svc { public void Use() { AppDbContext? db = null; } }")]
    [InlineData("public sealed class Svc { public void Use() { var db = Registration.Create(); } }")]
    [InlineData("public sealed class Svc { public void Use() { Func<int> make = () => Registration.Create().Rows.Count(); } }")]
    [InlineData("public sealed class Svc { public void Use(IServiceProvider sp) { sp.GetService(typeof(AppDbContext)); } }")]
    [InlineData("public sealed class Svc { public void Use() { Action<AppDbContext> use = (AppDbContext db) => { }; } }")]
    public async Task FlagsDataContextOutsideTheDataProject(string declaration)
    {
        string source = $$"""
            using Microsoft.EntityFrameworkCore.Infrastructure;
            using Sample.Data;

            namespace Sample.Api;

            {{declaration}}
            """;
        IReadOnlyList<string> ids = await AnalyzerRunner.RunWithLibraryAsync(new ContextBoundaryAnalyzer(), Library, source, "Sample.Api");
        Assert.NotEmpty(ids);
        Assert.All(ids, id => Assert.Equal("CR0037", id));
    }

    [Theory]
    [InlineData("public sealed class Svc { public int Use(AppDbContext db) => db.Rows.Count(); }", 2)]
    [InlineData("public sealed class Svc { public void Use(AppDbContext db) { db.SaveChanges(); } }", 2)]
    [InlineData("public sealed class Svc { public int Use() { return new AppDbContext().Rows.Count(); } }", 2)]
    [InlineData("public sealed class Svc { public void Use(AppDbContext db) { _ = db.Database; } }", 2)]
    public async Task CountsEveryReference(string declaration, int expected)
    {
        string source = $$"""
            using Microsoft.EntityFrameworkCore.Infrastructure;
            using Sample.Data;

            namespace Sample.Api;

            {{declaration}}
            """;
        IReadOnlyList<string> ids = await AnalyzerRunner.RunWithLibraryAsync(new ContextBoundaryAnalyzer(), Library, source, "Sample.Api");
        Assert.Equal(expected, ids.Count);
    }

    [Theory]
    [InlineData("public sealed class Svc(IUnitOfWork unitOfWork) { public IQueryable<Item> Rows() => unitOfWork.GetQuery<Item>(); }")]
    [InlineData("public sealed class Svc { public string Use() => nameof(Item); }")]
    [InlineData("public sealed class Svc { public bool Use(string term) => EF.Functions.Like(term, \"%a%\"); }")]
    [InlineData("public sealed class DbSet<T> { }\npublic sealed class Svc { public DbSet<Item> Rows { get; } = new(); }")]
    [InlineData("public sealed class Svc { public Sample.Data.Row Row { get; } = new(); }")]
    public async Task AllowsCodeThatNeverTouchesTheContext(string declaration)
    {
        string source = $$"""
            using Microsoft.EntityFrameworkCore.Infrastructure;
            using Sample.Data;

            namespace Sample.Api;

            public sealed class Item : BaseEntity { }

            {{declaration}}
            """;
        Assert.Empty(await AnalyzerRunner.RunWithLibraryAsync(new ContextBoundaryAnalyzer(), Library, source, "Sample.Api"));
    }

    [Theory]
    [InlineData("Sample.Migrator")]
    [InlineData("DotnetBase.Migrator")]
    public async Task ExemptsMigrators(string assembly)
    {
        const string Source = """
            using Microsoft.EntityFrameworkCore.Infrastructure;
            using Sample.Data;

            namespace Sample.Tool;

            public sealed class Runner(AppDbContext db)
            {
                public void Migrate()
                {
                    db.Database.EnsureCreated();
                }
            }
            """;
        Assert.Empty(await AnalyzerRunner.RunWithLibraryAsync(new ContextBoundaryAnalyzer(), Library, Source, assembly));
    }

    [Fact]
    public async Task FreesTheProjectThatDeclaresTheContext()
    {
        const string Source = """
            using Microsoft.EntityFrameworkCore.Infrastructure;

            namespace Sample.Data;

            public sealed class Row
            {
                public int Id { get; set; }
            }

            public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
            {
                public DbSet<Row> Rows => Set<Row>();
            }

            public sealed class UnitOfWork(AppDbContext db)
            {
                public DatabaseFacade Facade => db.Database;

                public int Count()
                {
                    return db.Rows.Count();
                }
            }
            """;
        Assert.Empty(await AnalyzerRunner.RunAsync(new ContextBoundaryAnalyzer(), Source, assembly: "Sample.Data"));
    }

    [Fact]
    public async Task FlagsPlainFrameworkTypesInProjectsWithoutAContext()
    {
        const string Source = """
            namespace Sample.Api;

            public sealed class Runner
            {
                public DbContext? Db { get; set; }
            }
            """;
        Assert.Equal(["CR0037"], await AnalyzerRunner.RunAsync(new ContextBoundaryAnalyzer(), Source, assembly: "Sample.Api"));
    }

    [Fact]
    public async Task DoesNotTrustAutoGeneratedHeaders()
    {
        const string Source = """
            // <auto-generated/>
            using Microsoft.EntityFrameworkCore.Infrastructure;
            using Sample.Data;

            namespace Sample.Api;

            public sealed class Svc(AppDbContext db) { }
            """;
        Assert.Equal(["CR0037"], await AnalyzerRunner.RunWithLibraryAsync(new ContextBoundaryAnalyzer(), Library, Source, "Sample.Api"));
    }
}
