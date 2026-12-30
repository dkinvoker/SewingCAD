using System.Globalization;
using System.Text.RegularExpressions;
using SewingCAD.Core.Expressions;

namespace SewingCAD.Core.Editing;

/// <summary>Helpers to adjust formulas while keeping their parametric structure.</summary>
public static partial class FormulaMath
{
    [GeneratedRegex(@"^(?<head>.*?)\s*(?<op>[+-])\s*(?<num>\d+(?:[.,]\d+)?)\s*$")]
    private static partial Regex TrailingConstant();

    /// <summary>
    /// Returns a formula whose value is the original value + delta.
    /// "12" + 3 → "15"; "waist/4 + 2" + 1 → "waist/4 + 3"; "A.x" + 2 → "A.x + 2".
    /// </summary>
    /// <param name="digits">Decimal places kept of the difference.</param>
    public static string Shift(string formula, double delta, int digits = 2)
    {
        delta = Math.Round(delta, digits);
        if (Math.Abs(delta) < 1e-9) return formula;
        formula = Simplify(formula);
        if (double.TryParse(formula.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return Expression.FormatNumber(number + delta);

        var m = TrailingConstant().Match(formula);
        if (m.Success && m.Groups["head"].Value.Length > 0 && IsSafeHead(m.Groups["head"].Value))
        {
            var c = double.Parse(m.Groups["num"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            if (m.Groups["op"].Value == "-") c = -c;
            var nc = Math.Round(c + delta, 4);
            var head = m.Groups["head"].Value;
            if (Math.Abs(nc) < 1e-9) return head;
            return nc >= 0 ? $"{head} + {Expression.FormatNumber(nc)}" : $"{head} - {Expression.FormatNumber(-nc)}";
        }
        return delta >= 0 ? $"{formula} + {Expression.FormatNumber(delta)}" : $"{formula} - {Expression.FormatNumber(-delta)}";
    }

    /// <summary>The formula is just a number (with a decimal point or comma).</summary>
    public static bool IsNumber(string formula) =>
        double.TryParse(formula.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    [GeneratedRegex(@"(?<=[\p{L}\p{Nd}_)])\s*[+-]\s*0(?:\.0+)?(?=\s*(?:$|[-+);]))")]
    private static partial Regex AddedZero();

    [GeneratedRegex(@"(?<=^|\()\s*0(?:\.0+)?\s*\+\s*(?=[\p{L}\p{Nd}_(])")]
    private static partial Regex LeadingZero();

    /// <summary>Leaves out what adds nothing: "q + 0" → "q", "0 + A.x" → "A.x".</summary>
    public static string Simplify(string formula) => LeadingZero().Replace(AddedZero().Replace(formula.Trim(), ""), "");

    /// <summary>The head must not end inside a higher precedence operation (e.g. "a * 2 + 3" is fine, "a * 2" handled by append).</summary>
    private static bool IsSafeHead(string head)
    {
        // parentheses must be balanced so we don't split "(a + 2)" incorrectly
        var depth = 0;
        foreach (var ch in head)
        {
            if (ch == '(') depth++;
            else if (ch == ')') depth--;
            if (depth < 0) return false;
        }
        return depth == 0 && !head.TrimEnd().EndsWith('^') && !head.TrimEnd().EndsWith('*') && !head.TrimEnd().EndsWith('/');
    }
}
