# dotnet-code-rules

`DotnetBase.CodeRules` is a Roslyn analyzer package: house C# style and architecture rules for ASP.NET Core and EF Core projects, enforced as build errors, with StyleCop and the matching globalconfig included.

To use the package in a project, see [src/DotnetBase.CodeRules/README.md](src/DotnetBase.CodeRules/README.md).

## Develop

```sh
dotnet build
dotnet test                   # analyzer tests, own-source and settings guards
scripts/verify-package.sh     # packs the package and builds throwaway consumer projects against it
```

The test project runs the analyzers from source (see `Directory.Build.props`), so the test code is held to the same rules. The package project itself is not analyzed; `OwnSourceTests` covers it.

## Release

`main` is protected: changes go through pull requests, and the `verify` check must pass before merging.

After the pull request is merged, tag `vX.Y.Z` on `main`. `publish.yml` runs the verify workflow, then packs and pushes the package to nuget.org and to GitHub Packages (`https://nuget.pkg.github.com/mynameisbat/index.json`).

- nuget.org uses Trusted Publishing: a policy for user `mynameisbat`, repository `dotnet-code-rules` and workflow `publish.yml`. No API key is stored.
- Rule changes that can break consumers' builds (new rule, stricter rule): bump the minor version.
- Fixes that do not add new build errors: bump the patch version.

## License

[MIT](LICENSE)
