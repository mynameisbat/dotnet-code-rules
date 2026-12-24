using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotnetBase.CodeRules;

internal static class LocalFlow
{
    public static List<ExpressionSyntax> ReachingValues(Compilation compilation, ILocalSymbol local, SyntaxNode reference)
    {
        List<ExpressionSyntax> values = [];
        foreach (SyntaxReference declaration in local.DeclaringSyntaxReferences)
        {
            if (declaration.GetSyntax() is not VariableDeclaratorSyntax declarator)
            {
                continue;
            }

            if (declarator.Initializer is { } initializer)
            {
                values.Add(Unwrap(initializer.Value));
            }

            SyntaxNode? scope = declarator.Ancestors().FirstOrDefault(IsDeclaringScope);
            if (scope is null)
            {
                continue;
            }

            AddAssignments(compilation.GetSemanticModel(declarator.SyntaxTree), local, scope, reference, values);
        }

        return values;
    }

    public static ExpressionSyntax Unwrap(ExpressionSyntax expression)
    {
        ExpressionSyntax current = expression;
        while (true)
        {
            if (current is ParenthesizedExpressionSyntax wrapped)
            {
                current = wrapped.Expression;
            }
            else if (current is PostfixUnaryExpressionSyntax forgiven && forgiven.IsKind(SyntaxKind.SuppressNullableWarningExpression))
            {
                current = forgiven.Operand;
            }
            else
            {
                return current;
            }
        }
    }

    public static bool IsWrittenOpaquely(Compilation compilation, ILocalSymbol local)
    {
        return local.DeclaringSyntaxReferences
            .Select(declaration => declaration.GetSyntax())
            .Any(node => node.Ancestors().FirstOrDefault(IsDeclaringScope) is { } scope
                && Mentions(compilation.GetSemanticModel(node.SyntaxTree), scope, local).Any(IsOpaqueWrite));
    }

    public static bool IsReassigned(Compilation compilation, IParameterSymbol parameter)
    {
        foreach (SyntaxReference declaration in parameter.DeclaringSyntaxReferences)
        {
            SyntaxNode node = declaration.GetSyntax();
            SyntaxNode? owner = node.Ancestors().FirstOrDefault(
                ancestor => IsFunction(ancestor) || ancestor is MemberDeclarationSyntax);
            if (owner is not null
                && Mentions(compilation.GetSemanticModel(node.SyntaxTree), owner, parameter)
                    .Any(identifier => IsOpaqueWrite(identifier)
                        || (identifier.Parent is AssignmentExpressionSyntax assignment && assignment.Left == identifier)))
            {
                return true;
            }
        }

        return false;
    }

    public static List<IdentifierNameSyntax> Mentions(SemanticModel model, SyntaxNode root, ISymbol symbol)
    {
        List<IdentifierNameSyntax> found = [];
        foreach (IdentifierNameSyntax identifier in root.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
        {
            if (SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(identifier).Symbol, symbol))
            {
                found.Add(identifier);
            }
        }

        return found;
    }

    private static void AddAssignments(
        SemanticModel model, ILocalSymbol local, SyntaxNode scope, SyntaxNode reference, List<ExpressionSyntax> values)
    {
        bool jumps = scope.DescendantNodes().OfType<GotoStatementSyntax>().Any();
        List<ExpressionSyntax> anyTime = [];
        foreach (AssignmentExpressionSyntax assignment in scope.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (Written(model, assignment, local) is not { } assigned)
            {
                continue;
            }

            ExpressionSyntax written = Unwrap(assigned);

            if (Inside(scope, assignment).Any(node => IsFunction(node) && !node.Span.Contains(reference.Span)))
            {
                anyTime.Add(written);
                continue;
            }

            bool later = assignment.SpanStart >= reference.SpanStart || assignment.Span.Contains(reference.Span);
            if (later && !jumps && !CanRunBefore(scope, assignment, reference))
            {
                continue;
            }

            if (!later && !jumps && assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                && !IsDeferred(scope, reference, assignment) && IsUnconditional(scope, assignment, reference))
            {
                values.Clear();
            }

            values.Add(written);
        }

        values.AddRange(anyTime);
    }

    private static ExpressionSyntax? Written(SemanticModel model, AssignmentExpressionSyntax assignment, ILocalSymbol local)
    {
        if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
            && !assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression))
        {
            return null;
        }

        if (assignment.Left is TupleExpressionSyntax targets && assignment.Right is TupleExpressionSyntax sources)
        {
            for (int index = 0; index < targets.Arguments.Count && index < sources.Arguments.Count; index++)
            {
                if (IsLocal(model, targets.Arguments[index].Expression, local))
                {
                    return sources.Arguments[index].Expression;
                }
            }

            return null;
        }

        return IsLocal(model, assignment.Left, local) ? assignment.Right : null;
    }

    private static bool IsLocal(SemanticModel model, ExpressionSyntax target, ILocalSymbol local)
    {
        return target is IdentifierNameSyntax && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(target).Symbol, local);
    }

    private static bool IsOpaqueWrite(IdentifierNameSyntax identifier)
    {
        if (identifier.Parent is RefExpressionSyntax)
        {
            return true;
        }

        if (identifier.Parent is not ArgumentSyntax argument)
        {
            return false;
        }

        if (argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) || argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword))
        {
            return true;
        }

        if (argument.Parent is not TupleExpressionSyntax tuple)
        {
            return false;
        }

        SyntaxNode outer = tuple;
        while (outer.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax parent })
        {
            outer = parent;
        }

        bool written = (outer.Parent is AssignmentExpressionSyntax assignment && assignment.Left == outer)
            || (outer.Parent is ForEachVariableStatementSyntax loop && loop.Variable == outer);
        return written && !(tuple.Parent is AssignmentExpressionSyntax { Right: TupleExpressionSyntax } direct && direct.Left == tuple);
    }

    private static bool IsDeclaringScope(SyntaxNode node)
    {
        return node is BlockSyntax or SwitchStatementSyntax or CompilationUnitSyntax
            || (node is MemberDeclarationSyntax && node is not GlobalStatementSyntax);
    }

    private static bool IsFunction(SyntaxNode node)
    {
        return node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax;
    }

    private static bool IsLoop(SyntaxNode node)
    {
        return node is CommonForEachStatementSyntax or ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax;
    }

    private static bool CanRunBefore(SyntaxNode scope, SyntaxNode assignment, SyntaxNode reference)
    {
        return Inside(scope, assignment).Any(node => IsFunction(node) || (IsLoop(node) && node.Span.Contains(reference.Span)))
            || Inside(scope, reference).Any(IsFunction);
    }

    private static bool IsDeferred(SyntaxNode scope, SyntaxNode reference, SyntaxNode assignment)
    {
        return Inside(scope, reference).Any(node => IsFunction(node) && !node.Span.Contains(assignment.Span));
    }

    private static IEnumerable<SyntaxNode> Inside(SyntaxNode scope, SyntaxNode node)
    {
        return node.Ancestors().TakeWhile(ancestor => ancestor != scope);
    }

    private static bool IsUnconditional(SyntaxNode scope, AssignmentExpressionSyntax assignment, SyntaxNode reference)
    {
        if (assignment.Parent is not ExpressionStatementSyntax)
        {
            return false;
        }

        SyntaxNode? common = assignment.Ancestors().FirstOrDefault(node => node == scope || node.Span.Contains(reference.Span));
        if (common is not (BlockSyntax or SwitchSectionSyntax or CompilationUnitSyntax))
        {
            return false;
        }

        return assignment.Ancestors()
            .TakeWhile(node => node != common)
            .All(node => node is ExpressionStatementSyntax or BlockSyntax or GlobalStatementSyntax);
    }
}
