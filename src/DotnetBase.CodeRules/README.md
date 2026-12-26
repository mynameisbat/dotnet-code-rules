# DotnetBase.CodeRules

House C# style and architecture rules for ASP.NET Core and EF Core projects, enforced as Roslyn analyzers that fail the build.
One `PackageReference` brings the analyzers, StyleCop, the shared `globalconfig` and the build settings that make every rule an error.

## What it enforces

| Id | Rule |
| --- | --- |
| CR0001 | Read time from TimeProvider |
| CR0002 | Read settings through options |
| CR0003 | Log through ILogger<T> |
| CR0004 | Do not block on async work |
| CR0005 | Do not swallow every error |
| CR0010 | No comments in code |
| CR0011 | Line too long |
| CR0012 | No null-forgiving operator |
| CR0013 | Do not switch rules off |
| CR0014 | Do not use regions |
| CR0015 | Rule severity changed |
| CR0016 | Rule setting changed |
| CR0020 | Type must be named after its file |
| CR0021 | File is in the wrong folder |
| CR0022 | DTO names end with Dto, Request or Query |
| CR0030 | Entities hold ids, not navigations |
| CR0031 | Do not use Include |
| CR0032 | Database call inside a loop |
| CR0033 | Count in the database |
| CR0034 | Paged queries have a unique last sort key |
| CR0035 | Page a projection, not entities |
| CR0036 | No functions or text matching on columns in a query |
| CR0037 | DbContext stays in the data project |
| CR0040 | Actions accept a CancellationToken |
| CR0041 | Lists are paged |
| CR0042 | Lists take a query DTO |
| CR0043 | String filters only search the row's own text |
| CR0044 | Response DTOs derive from BaseDto |
| CR0045 | Services return data, not HTTP envelopes |

Besides the `CR` rules, the package turns a curated set of `IDE`, `SA` (StyleCop), `CA1304`, `CA1311`, `CA2016` and `EF100x` diagnostics into errors
(explicit types, braces, discards for unused values, no unused parameters or private members, culture-independent `ToLower`/`ToUpper`,
file-scoped namespaces, sorted usings, member ordering, naming and others).

## Consume it

Install from [nuget.org](https://www.nuget.org/packages/DotnetBase.CodeRules), no `nuget.config` or token needed:

```sh
dotnet add package DotnetBase.CodeRules
```

Or reference it from every project (or once in `Directory.Build.props`):

```xml
<PackageReference Include="DotnetBase.CodeRules" Version="1.2.0" PrivateAssets="all" />
```

Requires the .NET 10 SDK. StyleCop.Analyzers comes along as a dependency, no second reference is needed.

## What the package sets

- `TreatWarningsAsErrors=true`
- `EnforceCodeStyleInBuild=true`
- `GenerateDocumentationFile=true` with `CS1591` silenced (no XML comments are required)
- the shared `globalconfig` with the severities and style options
- `Nullable` and `ImplicitUsings` are not touched; set them yourself

## Test projects

Projects with `IsTestProject=true` get a relaxed `globalconfig`: `CR0001` (system clock), `CR0002` (environment variables),
`CR0012` (null-forgiving operator), `CR0032` (queries in loops), `CR0037` (DbContext boundary) and `IDE0058` are off there. Everything else stays an error.

## Rules cannot be switched off

The package fails the build instead of letting a rule be silenced:

| Code | Raised when |
| --- | --- |
| CRB001 | `TreatWarningsAsErrors` is not `true` |
| CRB002 | `WarningsNotAsErrors` is not empty |
| CRB003 | `NoWarn` contains a `CR`, `SA`, `IDE`, `EF100x`, `CA1304`, `CA1311` or `CA2016` id |
| CRB004 | `RunAnalyzers` or `RunAnalyzersDuringBuild` is `false` |
| CRB005 | `EnforceCodeStyleInBuild` is not `true` |
| CRB006 | `EnableNETAnalyzers` is `false` |
| CR0015 | an `.editorconfig`, `globalconfig` or ruleset lowers any of the rules above the error level |
| CR0016 | an `.editorconfig` or `globalconfig` changes a style, naming or line length option of the package, or sets `generated_code = true` outside `Migrations/` |

`#pragma warning disable`, `[SuppressMessage]` and `#nullable disable` are reported by `CR0013`.
Fix the code the rule points at.

## Alternative source

Every release is also pushed to GitHub Packages (`https://nuget.pkg.github.com/mynameisbat/index.json`), which needs a token with `read:packages`.
Add that URL as a package source with credentials in `nuget.config` only if you cannot use nuget.org.

## License

[MIT](https://github.com/mynameisbat/dotnet-code-rules/blob/main/LICENSE)
