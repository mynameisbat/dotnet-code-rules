using System.Collections.Immutable;
using System.Reflection;

using Microsoft.CodeAnalysis;

namespace DotnetBase.CodeRules;

public static class RuleCatalog
{
    public static readonly ImmutableArray<string> CodeRuleIds = ImmutableArray.CreateRange(
        typeof(Descriptors)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(DiagnosticDescriptor))
            .Select(field => field.GetValue(null))
            .OfType<DiagnosticDescriptor>()
            .Select(descriptor => descriptor.Id)
            .Where(id => id.StartsWith("CR", StringComparison.Ordinal))
            .OrderBy(id => id, StringComparer.Ordinal));

    public static readonly ImmutableArray<string> ProtectedIds = ImmutableArray.Create(
        "CA1304",
        "CA1311",
        "CA2016",
        "EF1001",
        "EF1002",
        "EF1003",
        "IDE0003",
        "IDE0005",
        "IDE0008",
        "IDE0011",
        "IDE0021",
        "IDE0022",
        "IDE0040",
        "IDE0051",
        "IDE0052",
        "IDE0055",
        "IDE0058",
        "IDE0060",
        "IDE0130",
        "IDE0161",
        "IDE1006",
        "SA1201",
        "SA1202",
        "SA1203",
        "SA1204",
        "SA1208",
        "SA1210",
        "SA1214");

    public static readonly ImmutableArray<string> RelaxedInTests = ImmutableArray.Create(
        "CR0001",
        "CR0002",
        "CR0012",
        "CR0032",
        "CR0037",
        "IDE0058");
}
