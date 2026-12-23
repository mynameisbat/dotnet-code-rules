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
| CR0010 | No comments in code |
| CR0011 | Line too long |
| CR0012 | No null-forgiving operator |
| CR0013 | Do not switch rules off |
| CR0014 | Do not use regions |
| CR0015 | Rule severity changed |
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

Besides the `CR` rules, the package turns a curated set of `IDE`, `SA` (StyleCop), `CA2016` and `EF100x` diagnostics into errors
(explicit types, braces, discards for unused values, file-scoped namespaces, sorted usings, member ordering, naming and others).

## Consume it

The package lives on GitHub Packages, which needs a token with `read:packages` even for private reads.
Create a personal access token (classic) with that scope, or use `GITHUB_TOKEN` with `packages: read` in Actions, and expose it as an
environment variable named `GITHUB_PACKAGES_TOKEN`.

`nuget.config` next to the solution:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="dotnet-code-rules" value="https://nuget.pkg.github.com/mynameisbat/index.json" />
  </packageSources>
  <packageSourceCredentials>
    <dotnet-code-rules>
      <add key="Username" value="mynameisbat" />
      <add key="ClearTextPassword" value="%GITHUB_PACKAGES_TOKEN%" />
    </dotnet-code-rules>
  </packageSourceCredentials>
</configuration>
```

Then reference it from every project (or once in `Directory.Build.props`):

```xml
<PackageReference Include="DotnetBase.CodeRules" Version="1.0.1" PrivateAssets="all" />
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
| CRB003 | `NoWarn` contains a `CR`, `SA`, `IDE`, `EF100x` or `CA2016` id |
| CRB004 | `RunAnalyzers` or `RunAnalyzersDuringBuild` is `false` |
| CRB005 | `EnforceCodeStyleInBuild` is not `true` |
| CR0015 | an `.editorconfig`, `globalconfig` or ruleset lowers any of the rules above the error level |

`#pragma warning disable`, `[SuppressMessage]` and `#nullable disable` are reported by `CR0013`.
Fix the code the rule points at.
