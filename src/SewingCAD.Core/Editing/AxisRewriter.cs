using System.Globalization;
using SewingCAD.Core.Expressions;

namespace SewingCAD.Core.Editing;

/// <summary>
/// Rewrites formulas for a piece that is turned over or round: some coordinates they use have changed their sign or their axis.
/// Terms are taken one by one, so <c>A.x + (B.x - A.x)*0.4 + 2</c> turned over is <c>A.x + (B.x - A.x)*0.4 - 2</c>.
/// </summary>
/// <param name="map">For a name whose value changes: its new name and the sign (old value = sign × value of the new name).</param>
internal sealed class AxisRewriter(Func<string, (string Name, int Sign)?> map)
{
    private enum Parity { Even, Odd, Mixed }

    /// <summary>A formula with the value of <paramref name="formula"/> before the turn, times <paramref name="sign"/>.</summary>
    public string Rewrite(string formula, int sign = 1)
    {
        var root = Expression.Parse(formula);
        if (sign > 0 && !root.Identifiers.Any(i => map(i) != null)) return formula;
        return Print(Sum(Terms(root, sign)), 0);
    }

    private static Expression Sum(List<(int Sign, Expression Node)> terms)
    {
        if (terms.Count > 1) terms.RemoveAll(t => t.Node is NumberNode { Value: 0 });
        if (terms.Count == 0) return new NumberNode(0);
        // "A.x - 3" reads better than "-3 + A.x"
        if (terms[0].Sign < 0 && terms.FindIndex(t => t.Sign > 0) is > 0 and var first)
        {
            var lead = terms[first];
            terms.RemoveAt(first);
            terms.Insert(0, lead);
        }
        var sum = terms[0] is { Sign: < 0, Node: not NumberNode { Value: 0 } } ? new UnaryNode('-', terms[0].Node) : terms[0].Node;
        foreach (var (sign, node) in terms.Skip(1)) sum = new BinaryNode(sign < 0 ? '-' : '+', sum, node);
        return sum;
    }

    private List<(int Sign, Expression Node)> Terms(Expression node, int sign)
    {
        switch (node)
        {
            case BinaryNode { Op: '+' or '-' } b:
                return [.. Terms(b.Left, sign), .. Terms(b.Right, b.Op == '-' ? -sign : sign)];
            case UnaryNode u:
                return Terms(u.Operand, u.Op == '-' ? -sign : sign);
            default:
                var (s, n) = Factor(node);
                return [(s * sign, n)];
        }
    }

    /// <summary>The value before the turn = sign × the new expression.</summary>
    private (int Sign, Expression Node) Factor(Expression node)
    {
        switch (ParityOf(node))
        {
            case Parity.Even: return (1, Rename(node));
            case Parity.Odd: return (-1, Rename(node));
        }
        switch (node)
        {
            case BinaryNode { Op: '*' or '/' } b:
            {
                var (l, r) = (Factor(b.Left), Factor(b.Right));
                return (l.Sign * r.Sign, new BinaryNode(b.Op, l.Node, r.Node));
            }
            case BinaryNode { Op: '+' or '-' } or UnaryNode:
            {
                var terms = Terms(node, 1);
                if (terms.Any(t => t.Sign > 0)) return (1, Sum(terms));
                return (-1, Sum(terms.Select(t => (-t.Sign, t.Node)).ToList()));
            }
            case BinaryNode b:
                return (1, new BinaryNode(b.Op, Sum(Terms(b.Left, 1)), Sum(Terms(b.Right, 1))));
            case FunctionNode f:
                return (1, new FunctionNode(f.Name, f.Args.Select(a => Sum(Terms(a, 1))).ToList()));
            default:
                return (1, node);
        }
    }

    /// <summary>What happens to the value when the changed names are only renamed: it stays, or it changes its sign.</summary>
    private Parity ParityOf(Expression node)
    {
        switch (node)
        {
            case IdentifierNode i: return map(i.Name) is { Sign: < 0 } ? Parity.Odd : Parity.Even;
            case UnaryNode u: return ParityOf(u.Operand);
            case BinaryNode b:
                var (l, r) = (ParityOf(b.Left), ParityOf(b.Right));
                if (l == Parity.Mixed || r == Parity.Mixed) return Parity.Mixed;
                return b.Op switch
                {
                    '+' or '-' => l == r ? l : Parity.Mixed,
                    '*' or '/' => l == r ? Parity.Even : Parity.Odd,
                    '%' => l, // the remainder has the sign of the dividend
                    _ => l == Parity.Even && r == Parity.Even ? Parity.Even : Parity.Mixed,
                };
            case FunctionNode f:
                var args = f.Args.Select(ParityOf).ToList();
                if (args.All(a => a == Parity.Even)) return Parity.Even;
                if (args.Contains(Parity.Mixed)) return Parity.Mixed;
                return f.Name.ToLowerInvariant() switch
                {
                    "abs" or "cos" or "hypot" => Parity.Even,
                    "sin" or "tan" or "asin" or "atan" => Parity.Odd,
                    "round" when args.Count == 1 || args[1] == Parity.Even => Parity.Odd,
                    "min" or "max" or _ => Parity.Mixed,
                };
            default: return Parity.Even;
        }
    }

    private Expression Rename(Expression node) => node switch
    {
        IdentifierNode i => map(i.Name) is { } to ? new IdentifierNode(to.Name) : i,
        UnaryNode u => new UnaryNode(u.Op, Rename(u.Operand)),
        BinaryNode b => new BinaryNode(b.Op, Rename(b.Left), Rename(b.Right)),
        FunctionNode f => new FunctionNode(f.Name, f.Args.Select(Rename).ToList()),
        _ => node,
    };

    /// <param name="level">0 a sum may stand here, 1 a product, 2 only a power, 3 a single value.</param>
    private static string Print(Expression node, int level)
    {
        var (text, own) = node switch
        {
            NumberNode n => (n.Value.ToString("0.###############", CultureInfo.InvariantCulture), 3),
            IdentifierNode i => (i.Name, 3),
            FunctionNode f => ($"{f.Name}({string.Join("; ", f.Args.Select(a => Print(a, 0)))})", 3),
            UnaryNode u => (u.Op + Print(u.Operand, 1), 0),
            BinaryNode { Op: '+' or '-' } b => ($"{Print(b.Left, 0)} {b.Op} {Print(b.Right, 1)}", 0),
            BinaryNode { Op: '^' } b => ($"{Print(b.Left, 3)}^{Print(b.Right, 3)}", 2),
            BinaryNode b => ($"{Print(b.Left, 1)}{b.Op}{Print(b.Right, 2)}", 1),
            _ => throw new InvalidOperationException(node.GetType().Name),
        };
        return own < level ? $"({text})" : text;
    }
}
