#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
version="0.0.0-verify.$(date +%s)"
feed="$work/feed"
failures=0

dotnet pack "$root/src/DotnetBase.CodeRules" -c Release -p:Version="$version" -o "$feed" -nologo -v q

write_consumer() {
    local dir="$1" extra="$2"
    mkdir -p "$dir"
    cat > "$dir/nuget.config" <<CONFIG
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
CONFIG
    cat > "$dir/Consumer.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
$extra
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="DotnetBase.CodeRules" Version="$version" PrivateAssets="all" />
  </ItemGroup>
</Project>
PROJECT
}

expect() {
    local name="$1" log="$2"
    shift 2
    for id in "$@"; do
        if grep -qE "error $id" "$log"; then
            echo "  ok   $name: error $id"
        else
            echo "  FAIL $name: expected error $id"
            failures=$((failures + 1))
        fi
    done
}

build() {
    (cd "$1" && dotnet build --no-incremental -nologo -v q > "$2" 2>&1) || true
}

dir="$work/rules"
write_consumer "$dir" ""
cat > "$dir/Program.cs" <<'SOURCE'
#pragma warning disable CS0219
using System;

namespace Consumer;

public sealed class Marker
{
}

public static class Program
{
    public static void Main()
    {
        // a comment
        DateTime now = DateTime.Now;
        Console.WriteLine(now);
    }
}
SOURCE
build "$dir" "$work/rules.log"
expect "rules" "$work/rules.log" CR0010 CR0013 CR0020 CR0001

dir="$work/nowarn"
write_consumer "$dir" "    <NoWarn>\$(NoWarn);CR0010</NoWarn>"
echo 'System.Console.WriteLine(1);' > "$dir/Program.cs"
build "$dir" "$work/nowarn.log"
expect "NoWarn" "$work/nowarn.log" CRB003

dir="$work/warnings"
write_consumer "$dir" "    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>"
echo 'System.Console.WriteLine(1);' > "$dir/Program.cs"
build "$dir" "$work/warnings.log"
expect "TreatWarningsAsErrors" "$work/warnings.log" CRB001

dir="$work/analyzers"
write_consumer "$dir" "    <RunAnalyzersDuringBuild>false</RunAnalyzersDuringBuild>"
echo 'System.Console.WriteLine(1);' > "$dir/Program.cs"
build "$dir" "$work/analyzers.log"
expect "RunAnalyzersDuringBuild" "$work/analyzers.log" CRB004

dir="$work/editorconfig"
write_consumer "$dir" ""
printf 'root = true\n\n[*.cs]\ndotnet_diagnostic.CR0010.severity = none\n' > "$dir/.editorconfig"
printf 'System.Console.WriteLine(1);\n' > "$dir/Program.cs"
build "$dir" "$work/editorconfig.log"
expect "editorconfig" "$work/editorconfig.log" CR0015

dir="$work/styleCop"
write_consumer "$dir" ""
printf 'public sealed class First\n{\n    public void Run()\n    {\n    }\n\n    public int Count;\n}\n' > "$dir/Program.cs"
build "$dir" "$work/styleCop.log"
expect "StyleCop" "$work/styleCop.log" SA1201

dir="$work/tests"
write_consumer "$dir" "    <IsTestProject>true</IsTestProject>"
cat > "$dir/Program.cs" <<'SOURCE'
namespace Consumer;

public static class Program
{
    public static void Main()
    {
        System.DateTime now = System.DateTime.Now;
        string? text = "ok";
        System.Console.WriteLine(now);
        System.Console.WriteLine(text!);
    }
}
SOURCE
build "$dir" "$work/tests.log"
if grep -qE "error CR0001" "$work/tests.log" || grep -qE "error CR0012" "$work/tests.log" || grep -qE " error " "$work/tests.log"; then
    echo "  FAIL tests: CR0001 and CR0012 must be relaxed in test projects"
    failures=$((failures + 1))
else
    echo "  ok   tests: CR0001 and CR0012 relaxed when IsTestProject is true"
fi

dir="$work/clean"
write_consumer "$dir" ""
cat > "$dir/Program.cs" <<'SOURCE'
namespace Consumer;

public static class Program
{
    public static void Main()
    {
        int total = 1 + 1;
        System.Console.WriteLine(total);
    }
}
SOURCE
build "$dir" "$work/clean.log"
if grep -qE " error " "$work/clean.log"; then
    echo "  FAIL clean: expected a clean build"
    grep -E " error " "$work/clean.log" | sort -u | head
    failures=$((failures + 1))
else
    echo "  ok   clean: builds with no errors"
fi

if [ "$failures" -ne 0 ]; then
    echo "$failures package check(s) failed"
    for log in "$work"/*.log; do
        echo "--- $log"
        grep -E " error " "$log" | sort -u | head -20
    done
    exit 1
fi

echo "package consumer checks passed"
