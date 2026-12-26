using Microsoft.CodeAnalysis;

namespace DotnetBase.CodeRules;

public static class Descriptors
{
    public static readonly DiagnosticDescriptor SystemClock = Create(
        "CR0001",
        "Read time from TimeProvider",
        "'{0}' reads the system clock. Inject TimeProvider and call GetUtcNow() so time stays testable and consistent.");

    public static readonly DiagnosticDescriptor EnvironmentVariable = Create(
        "CR0002",
        "Read settings through options",
        "'{0}' reads the environment directly. Bind the setting to an options class validated at startup and inject IOptions<T>.");

    public static readonly DiagnosticDescriptor StaticLogger = Create(
        "CR0003",
        "Log through ILogger<T>",
        "'{0}' uses the static Serilog logger. Inject ILogger<T> so the entry carries its category and can be asserted in tests.");

    public static readonly DiagnosticDescriptor BlockingWait = Create(
        "CR0004",
        "Do not block on async work",
        "'{0}' blocks a thread until async work finishes. Make the caller async and await it.");

    public static readonly DiagnosticDescriptor EmptyCatch = Create(
        "CR0005",
        "Do not swallow every error",
        "An empty catch hides every error. Log it, rethrow it, or catch only the exception you expect.");

    public static readonly DiagnosticDescriptor Comment = Create(
        "CR0010",
        "No comments in code",
        "Comments are not allowed. Say it with a clearer name, a smaller method, a test or a type that makes the wrong case impossible.");

    public static readonly DiagnosticDescriptor LineLength = Create(
        "CR0011",
        "Line too long",
        "Line is {0} characters, the limit is {1}. Break the expression or extract a named variable or method.");

    public static readonly DiagnosticDescriptor NullForgiving = Create(
        "CR0012",
        "No null-forgiving operator",
        "'!' hides a possible null. Check for null, use 'required' or a non-null default, or change the type so null cannot reach here.");

    public static readonly DiagnosticDescriptor FileName = Create(
        "CR0020",
        "Type must be named after its file",
        "'{0}' does not belong in '{1}'. Move it to '{0}.cs'; only <Feature>Models.cs and <Feature>Validators.cs hold several types.");

    public static readonly DiagnosticDescriptor Folder = Create(
        "CR0021",
        "File is in the wrong folder",
        "'{0}' belongs in '{1}'. Move the file there and let the namespace follow the folder.");

    public static readonly DiagnosticDescriptor DtoName = Create(
        "CR0022",
        "DTO names end with Dto, Request or Query",
        "'{0}' is declared under Dtos/. Rename it to end with Dto (entity response), Result (other response), "
            + "Request (input) or Query (list filter).");

    public static readonly DiagnosticDescriptor Navigation = Create(
        "CR0030",
        "Entities hold ids, not navigations",
        "'{0}' points to another entity. Keep only the foreign key id, index it, and join or project in the query.");

    public static readonly DiagnosticDescriptor Include = Create(
        "CR0031",
        "Do not use Include",
        "'{0}' loads whole related rows. Project the columns you need with Select and a join on the id.");

    public static readonly DiagnosticDescriptor QueryInLoop = Create(
        "CR0032",
        "Database call inside a loop",
        "'{0}' runs once per item. Load or update the whole set in one query, or loop over .Chunk(n) when batches are required.");

    public static readonly DiagnosticDescriptor MaterializedCount = Create(
        "CR0033",
        "Count in the database",
        "'{0}' may load every row just to count them. Use CountAsync or AnyAsync on the query, "
            + "or count a collection that is provably in memory already.");

    public static readonly DiagnosticDescriptor PagingOrder = Create(
        "CR0034",
        "Paged queries have a unique last sort key",
        "'{0}' pages a query whose last sort key is not Id or No. End the sort chain with OrderBy or ThenBy on Id or No, "
            + "for example .OrderBy(x => x.Name).ThenBy(x => x.No).");

    public static readonly DiagnosticDescriptor PagedEntities = Create(
        "CR0035",
        "Page a projection, not entities",
        "'{0}' pages and loads whole entities. Select only the columns you need into a DTO first, or call PageAsync with a selector.");

    public static readonly DiagnosticDescriptor ColumnFunction = Create(
        "CR0036",
        "No functions or text matching on columns in a query",
        "'{0}' wraps a column in a function and defeats its index. Compare the raw column with a value computed outside the query "
            + "(for example a date range) and search text through Search(...), which uses EF.Functions.ILike.");

    public static readonly DiagnosticDescriptor ContextBoundary = Create(
        "CR0037",
        "DbContext stays in the data project",
        "'{0}' reaches the DbContext outside the project that declares it. Go through IUnitOfWork or a repository in the data project.");

    public static readonly DiagnosticDescriptor CancellationToken = Create(
        "CR0040",
        "Actions accept a CancellationToken",
        "Action '{0}' has no CancellationToken. Add one as the last parameter and pass it to every async call.");

    public static readonly DiagnosticDescriptor ListEnvelope = Create(
        "CR0041",
        "Lists are paged",
        "Action '{0}' returns a list in ApiResponse<T>. Return ApiResponses<T> built from a paged query.");

    public static readonly DiagnosticDescriptor ListQuery = Create(
        "CR0042",
        "Lists take a query DTO",
        "Action '{0}' returns ApiResponses<T> without a query parameter. Take a [FromQuery] DTO that derives from BaseQueryDto.");

    public static readonly DiagnosticDescriptor StringFilter = Create(
        "CR0043",
        "String filters only search the row's own text",
        "'{0}' is a string filter. Only 'Search' may be text; filter related data by its id, chosen from a combobox endpoint.");

    public static readonly DiagnosticDescriptor ResponseBase = Create(
        "CR0044",
        "Response DTOs derive from BaseDto",
        "'{0}' is returned to clients but does not derive from BaseDto. Declare it as a record deriving from BaseDto.");

    public static readonly DiagnosticDescriptor ServiceEnvelope = Create(
        "CR0045",
        "Services return data, not HTTP envelopes",
        "'{0}' returns ApiResponse from a service. Return the DTO and let the controller wrap it.");

    public static readonly DiagnosticDescriptor SuppressedRule = Create(
        "CR0013",
        "Do not switch rules off",
        "'{0}' silences a rule instead of satisfying it. Fix the code the rule points at; never suppress, disable or exempt it.");

    public static readonly DiagnosticDescriptor Region = Create(
        "CR0014",
        "Do not use regions",
        "#region hides long code instead of fixing it. Split the type or the method so nothing needs folding.");

    public static readonly DiagnosticDescriptor RuleSeverity = new(
        "CR0015",
        "Rule severity changed",
        "'{0}' is configured below error{1}. Remove the severity override from .editorconfig or globalconfig and fix the code instead.",
        "DotnetBase",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: [WellKnownDiagnosticTags.NotConfigurable]);

    public static readonly DiagnosticDescriptor RuleSetting = new(
        "CR0016",
        "Rule setting changed",
        "'{0} = {1}'{2} weakens the rules. Remove it from .editorconfig or globalconfig and fix the code instead.",
        "DotnetBase",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: [WellKnownDiagnosticTags.NotConfigurable]);

    private static DiagnosticDescriptor Create(string id, string title, string message)
    {
        return new DiagnosticDescriptor(id, title, message, "DotnetBase", DiagnosticSeverity.Error, isEnabledByDefault: true);
    }
}
