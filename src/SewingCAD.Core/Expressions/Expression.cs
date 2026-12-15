using SewingCAD.Core.Localization;
using System.Globalization;
using System.Text;

namespace SewingCAD.Core.Expressions;

/// <summary>
/// Thrown when an expression cannot be parsed or evaluated.
/// </summary>
public sealed class ExpressionException(string message) : Exception(message);

/// <summary>
/// Resolves identifiers (measurements, variables, point coordinates such as <c>A.x</c>) during evaluation.
/// </summary>
public interface IIdentifierResolver
{
    bool TryResolve(string identifier, out double value);
}

/// <summary>
/// A parsed arithmetic expression. Supports numbers, + - * / ^ %, parentheses, unary minus,
/// identifiers (letters, digits, '_' and '.', e.g. <c>waist</c>, <c>A.x</c>), and functions:
/// sqrt, abs, min, max, sin, cos, tan, asin, acos, atan, atan2, round, floor, ceil, pow, hypot, clamp.
/// Trigonometric functions work in degrees. Constants: pi.
/// </summary>
public abstract class Expression
{
    public abstract double Evaluate(IIdentifierResolver resolver);

    /// <summary>All identifiers referenced by this expression.</summary>
    public abstract void CollectIdentifiers(ISet<string> into);

    public IReadOnlySet<string> Identifiers
    {
        get
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            CollectIdentifiers(set);
            return set;
        }
    }

    private static readonly Dictionary<string, Expression> Cache = new(StringComparer.Ordinal);
    private static readonly Lock CacheLock = new();

    /// <summary>Parses (with caching) the given text.</summary>
    public static Expression Parse(string text)
    {
        text ??= "";
        lock (CacheLock)
        {
            if (Cache.TryGetValue(text, out var cached)) return cached;
        }
        var parsed = new Parser(text).ParseAll();
        lock (CacheLock)
        {
            if (Cache.Count > 20000) Cache.Clear();
            Cache[text] = parsed;
        }
        return parsed;
    }

    public static bool TryParse(string text, out Expression? expression, out string? error)
    {
        try
        {
            expression = Parse(text);
            error = null;
            return true;
        }
        catch (ExpressionException ex)
        {
            expression = null;
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Evaluates a constant expression (no identifiers).</summary>
    public static double EvaluateConstant(string text) => Parse(text).Evaluate(EmptyResolver.Instance);

    /// <summary>Formats a number the way expressions expect it (invariant culture, trimmed).</summary>
    public static string FormatNumber(double value) =>
        Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);

    private sealed class EmptyResolver : IIdentifierResolver
    {
        public static readonly EmptyResolver Instance = new();
        public bool TryResolve(string identifier, out double value)
        {
            value = 0;
            return false;
        }
    }
}

internal sealed class NumberNode(double value) : Expression
{
    public double Value { get; } = value;
    public override double Evaluate(IIdentifierResolver resolver) => Value;
    public override void CollectIdentifiers(ISet<string> into) { }
}

internal sealed class IdentifierNode(string name) : Expression
{
    public string Name { get; } = name;

    public override double Evaluate(IIdentifierResolver resolver)
    {
        if (resolver.TryResolve(Name, out var v)) return v;
        if (Name.Equals("pi", StringComparison.OrdinalIgnoreCase)) return Math.PI;
        throw new ExpressionException(CoreText.F("Unknown identifier '{0}'", Name));
    }

    public override void CollectIdentifiers(ISet<string> into)
    {
        if (!Name.Equals("pi", StringComparison.OrdinalIgnoreCase)) into.Add(Name);
    }
}

internal sealed class UnaryNode(char op, Expression operand) : Expression
{
    public override double Evaluate(IIdentifierResolver resolver)
    {
        var v = operand.Evaluate(resolver);
        return op == '-' ? -v : v;
    }

    public override void CollectIdentifiers(ISet<string> into) => operand.CollectIdentifiers(into);
}

internal sealed class BinaryNode(char op, Expression left, Expression right) : Expression
{
    public override double Evaluate(IIdentifierResolver resolver)
    {
        var a = left.Evaluate(resolver);
        var b = right.Evaluate(resolver);
        return op switch
        {
            '+' => a + b,
            '-' => a - b,
            '*' => a * b,
            '/' => b == 0 ? throw new ExpressionException(CoreText.T("Division by zero")) : a / b,
            '%' => b == 0 ? throw new ExpressionException(CoreText.T("Division by zero")) : a % b,
            '^' => Math.Pow(a, b),
            _ => throw new ExpressionException(CoreText.F("Unknown operator '{0}'", op)),
        };
    }

    public override void CollectIdentifiers(ISet<string> into)
    {
        left.CollectIdentifiers(into);
        right.CollectIdentifiers(into);
    }
}

internal sealed class FunctionNode(string name, IReadOnlyList<Expression> args) : Expression
{
    private const double Deg = Math.PI / 180.0;

    public override double Evaluate(IIdentifierResolver resolver)
    {
        var v = new double[args.Count];
        for (var i = 0; i < v.Length; i++) v[i] = args[i].Evaluate(resolver);
        return name.ToLowerInvariant() switch
        {
            "sqrt" => Need(1, v)[0] < 0 ? throw new ExpressionException(CoreText.T("sqrt of negative number")) : Math.Sqrt(v[0]),
            "abs" => Math.Abs(Need(1, v)[0]),
            "min" => v.Length == 0 ? throw Arity() : v.Min(),
            "max" => v.Length == 0 ? throw Arity() : v.Max(),
            "sin" => Math.Sin(Need(1, v)[0] * Deg),
            "cos" => Math.Cos(Need(1, v)[0] * Deg),
            "tan" => Math.Tan(Need(1, v)[0] * Deg),
            "asin" => Math.Asin(Need(1, v)[0]) / Deg,
            "acos" => Math.Acos(Need(1, v)[0]) / Deg,
            "atan" => Math.Atan(Need(1, v)[0]) / Deg,
            "atan2" => Math.Atan2(Need(2, v)[0], v[1]) / Deg,
            "round" => v.Length == 2 ? Math.Round(v[0], (int)v[1], MidpointRounding.AwayFromZero) : Math.Round(Need(1, v)[0], MidpointRounding.AwayFromZero),
            "floor" => Math.Floor(Need(1, v)[0]),
            "ceil" => Math.Ceiling(Need(1, v)[0]),
            "pow" => Math.Pow(Need(2, v)[0], v[1]),
            "hypot" => Math.Sqrt(Need(2, v)[0] * v[0] + v[1] * v[1]),
            "clamp" => Math.Clamp(Need(3, v)[0], v[1], Math.Max(v[1], v[2])),
            _ => throw new ExpressionException(CoreText.F("Unknown function '{0}'", name)),
        };

        double[] Need(int n, double[] values) => values.Length == n ? values : throw Arity();
        ExpressionException Arity() => new(CoreText.F("Wrong number of arguments for '{0}'", name));
    }

    public override void CollectIdentifiers(ISet<string> into)
    {
        foreach (var a in args) a.CollectIdentifiers(into);
    }

    public static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        "sqrt", "abs", "min", "max", "sin", "cos", "tan", "asin", "acos", "atan", "atan2",
        "round", "floor", "ceil", "pow", "hypot", "clamp",
    };
}

internal sealed class Parser(string text)
{
    private int _pos;

    public Expression ParseAll()
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ExpressionException(CoreText.T("Empty expression"));
        var e = ParseAdditive();
        SkipWs();
        if (_pos < text.Length) throw new ExpressionException(CoreText.F("Unexpected '{0}' at position {1}", text[_pos], _pos + 1));
        return e;
    }

    private Expression ParseAdditive()
    {
        var left = ParseMultiplicative();
        while (true)
        {
            SkipWs();
            if (Peek('+') || Peek('-'))
            {
                var op = text[_pos++];
                left = new BinaryNode(op, left, ParseMultiplicative());
            }
            else return left;
        }
    }

    private Expression ParseMultiplicative()
    {
        var left = ParseUnary();
        while (true)
        {
            SkipWs();
            if (Peek('*') || Peek('/') || Peek('%'))
            {
                var op = text[_pos++];
                left = new BinaryNode(op, left, ParseUnary());
            }
            else return left;
        }
    }

    private Expression ParseUnary()
    {
        SkipWs();
        if (Peek('-') || Peek('+'))
        {
            var op = text[_pos++];
            return new UnaryNode(op, ParseUnary());
        }
        return ParsePower();
    }

    private Expression ParsePower()
    {
        var b = ParsePrimary();
        SkipWs();
        if (Peek('^'))
        {
            _pos++;
            return new BinaryNode('^', b, ParseUnary()); // right associative
        }
        return b;
    }

    private Expression ParsePrimary()
    {
        SkipWs();
        if (_pos >= text.Length) throw new ExpressionException(CoreText.T("Unexpected end of expression"));
        var c = text[_pos];
        if (c == '(')
        {
            _pos++;
            var inner = ParseAdditive();
            Expect(')');
            return inner;
        }
        if (char.IsDigit(c) || (c is '.' or ',' && _pos + 1 < text.Length && char.IsDigit(text[_pos + 1])))
            return ParseNumber();
        if (char.IsLetter(c) || c == '_')
        {
            var name = ParseIdentifier();
            SkipWs();
            if (Peek('('))
            {
                if (!FunctionNode.Known.Contains(name)) throw new ExpressionException(CoreText.F("Unknown function '{0}'", name));
                _pos++;
                var args = new List<Expression>();
                SkipWs();
                if (!Peek(')'))
                {
                    while (true)
                    {
                        args.Add(ParseAdditive());
                        SkipWs();
                        if (Peek(';') || Peek(','))
                        {
                            _pos++;
                            continue;
                        }
                        break;
                    }
                }
                Expect(')');
                return new FunctionNode(name, args);
            }
            return new IdentifierNode(name);
        }
        throw new ExpressionException(CoreText.F("Unexpected '{0}' at position {1}", c, _pos + 1));
    }

    private Expression ParseNumber()
    {
        var sb = new StringBuilder();
        var seenDot = false;
        while (_pos < text.Length)
        {
            var c = text[_pos];
            if (char.IsDigit(c)) sb.Append(c);
            else if (c == '.' && !seenDot)
            {
                seenDot = true;
                sb.Append('.');
            }
            // A comma directly followed by a digit inside a number is treated as a decimal separator
            // (Polish users type 2,5) unless it is used as a function argument separator.
            else if (c == ',' && !seenDot && _pos + 1 < text.Length && char.IsDigit(text[_pos + 1]) && !InsideFunctionArgs())
            {
                seenDot = true;
                sb.Append('.');
            }
            else break;
            _pos++;
        }
        return new NumberNode(double.Parse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture));
    }

    private bool InsideFunctionArgs()
    {
        var depth = 0;
        for (var i = _pos - 1; i >= 0; i--)
        {
            if (text[i] == ')') depth++;
            else if (text[i] == '(')
            {
                if (depth == 0) return true;
                depth--;
            }
        }
        return false;
    }

    private string ParseIdentifier()
    {
        var start = _pos;
        while (_pos < text.Length && (char.IsLetterOrDigit(text[_pos]) || text[_pos] == '_' || text[_pos] == '.'))
            _pos++;
        return text[start.._pos].TrimEnd('.');
    }

    private void Expect(char c)
    {
        SkipWs();
        if (!Peek(c)) throw new ExpressionException(CoreText.F("Expected '{0}'", c));
        _pos++;
    }

    private bool Peek(char c) => _pos < text.Length && text[_pos] == c;

    private void SkipWs()
    {
        while (_pos < text.Length && char.IsWhiteSpace(text[_pos])) _pos++;
    }
}
