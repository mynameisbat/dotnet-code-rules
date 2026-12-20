using System.Collections.Immutable;

using Microsoft.CodeAnalysis;

namespace DotnetBase.CodeRules;

internal static class SymbolExtensions
{
    public static bool DerivesFrom(this ITypeSymbol? type, string name)
    {
        for (ITypeSymbol? current = type?.BaseType; current is not null; current = current.BaseType)
        {
            if (current.Name == name)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsOrDerivesFrom(this ITypeSymbol? type, string name)
    {
        return type is not null && (type.Name == name || type.DerivesFrom(name));
    }

    public static string FullName(this ITypeSymbol type)
    {
        INamespaceSymbol? space = type.ContainingNamespace;
        return space is null || space.IsGlobalNamespace ? type.MetadataName : space.ToDisplayString() + "." + type.MetadataName;
    }

    public static ITypeSymbol UnwrapTask(this ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named
            && named.Name is "Task" or "ValueTask"
            && named.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks")
        {
            return named.TypeArguments[0];
        }

        return type;
    }

    public static ITypeSymbol UnwrapEnvelope(this ITypeSymbol type)
    {
        ITypeSymbol current = type;
        while (current is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named
            && (named.Name is "Task" or "ValueTask" || named.Name == "ActionResult"))
        {
            current = named.TypeArguments[0];
        }

        return current;
    }

    public static bool IsSequence(this ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String)
        {
            return false;
        }

        if (type is IArrayTypeSymbol || type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
        {
            return true;
        }

        foreach (INamedTypeSymbol contract in type.AllInterfaces)
        {
            if (contract.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsDeclaredInSource(this ITypeSymbol type)
    {
        foreach (Location location in type.Locations)
        {
            if (location.IsInSource)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsQueryable(this ITypeSymbol? type)
    {
        if (type is null)
        {
            return false;
        }

        if (type.OriginalDefinition.FullName() == "System.Linq.IQueryable`1")
        {
            return true;
        }

        foreach (INamedTypeSymbol contract in type.AllInterfaces)
        {
            if (contract.OriginalDefinition.FullName() == "System.Linq.IQueryable`1")
            {
                return true;
            }
        }

        return false;
    }

    public static ITypeSymbol? ElementType(this ITypeSymbol? type)
    {
        if (type is INamedTypeSymbol { TypeArguments.Length: 1 } self
            && self.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
        {
            return self.TypeArguments[0];
        }

        foreach (INamedTypeSymbol contract in type?.AllInterfaces ?? ImmutableArray<INamedTypeSymbol>.Empty)
        {
            if (contract.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            {
                return contract.TypeArguments[0];
            }
        }

        return null;
    }
}
