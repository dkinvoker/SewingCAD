using SewingCAD.Core.Expressions;

namespace SewingCAD.Core.Tests;

public class ExpressionTests
{
    private sealed class DictResolver(Dictionary<string, double> values) : IIdentifierResolver
    {
        public bool TryResolve(string identifier, out double value) => values.TryGetValue(identifier, out value);
    }

    [Theory]
    [InlineData("1 + 2 * 3", 7)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("-2 ^ 2", -4)]
    [InlineData("2 ^ 3 ^ 2", 512)]
    [InlineData("10 / 4", 2.5)]
    [InlineData("7 % 3", 1)]
    [InlineData("2,5 * 2", 5)]
    [InlineData("sqrt(16) + abs(-3)", 7)]
    [InlineData("max(1, 5, 3)", 5)]
    [InlineData("min(4; 2)", 2)]
    [InlineData("round(2.345, 2)", 2.35)]
    [InlineData("sin(90)", 1)]
    [InlineData("atan2(1, 1)", 45)]
    [InlineData("hypot(3, 4)", 5)]
    [InlineData("clamp(15, 0, 10)", 10)]
    public void EvaluatesConstants(string text, double expected) =>
        Assert.Equal(expected, Expression.EvaluateConstant(text), 6);

    [Fact]
    public void ResolvesIdentifiersAndPointCoordinates()
    {
        var r = new DictResolver(new() { ["waist"] = 80, ["A.x"] = 3 });
        Assert.Equal(88, Expression.Parse("waist + 5 + A.x").Evaluate(r), 6);
    }

    [Fact]
    public void CollectsIdentifiers()
    {
        var ids = Expression.Parse("waist/4 + A.x - pi + max(hip, 2)").Identifiers;
        Assert.Equal(new[] { "A.x", "hip", "waist" }, ids.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1 +")]
    [InlineData("(1 + 2")]
    [InlineData("foo(1)")]
    [InlineData("1 $ 2")]
    public void RejectsInvalidSyntax(string text)
    {
        Assert.False(Expression.TryParse(text, out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void UnknownIdentifierThrows() =>
        Assert.Throws<ExpressionException>(() => Expression.EvaluateConstant("chest + 1"));

    [Fact]
    public void DivisionByZeroThrows() =>
        Assert.Throws<ExpressionException>(() => Expression.EvaluateConstant("1 / 0"));
}
