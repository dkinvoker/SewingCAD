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

    [Theory]
    // a decimal comma: in grouping brackets, functions of one argument and calls with ';'
    [InlineData("(2,5 + 3) * 4", 22)]
    [InlineData("sqrt(6,25)", 2.5)]
    [InlineData("max(2,5; 3)", 3)]
    [InlineData("max(1; (2,5))", 2.5)]
    [InlineData("max((2,5 + 3), 4)", 5.5)]
    [InlineData("max(min(2,5); 1)", 2)]
    [InlineData("(max(2,5) + 1,5)", 6.5)]
    [InlineData("round(2,5)", 3)]
    [InlineData("round(-2,5)", -3)]
    [InlineData("round(2,5*3)", 8)]
    [InlineData("round(10/4,1)", 2.5)]
    [InlineData("round(1,25; 1)", 1.3)]
    // without ';' the comma still separates the arguments
    [InlineData("max(2,5)", 5)]
    [InlineData("pow(2,3)", 8)]
    [InlineData("clamp(15,0,10)", 10)]
    [InlineData("atan2(1,1)", 45)]
    [InlineData("max(1,2,3, 4)", 4)]
    [InlineData("clamp(15, 0,10)", 10)]
    // a comma that is not needed as a separator is a decimal comma
    [InlineData("min(20 + 2,5, 30)", 22.5)]
    [InlineData("min(30, 2,5)", 2.5)]
    [InlineData("round(12,5/4,1)", 3.1)]
    [InlineData("round(12,57, 1)", 12.6)]
    [InlineData("pow(1,5,2)", 2.25)]
    [InlineData("pow(1,5, 2)", 2.25)]
    [InlineData("hypot(1,5,2,0)", 2.5)]
    [InlineData("clamp(7,5,0,5)", 5)]
    public void CommaIsDecimalWhereItCannotSeparate(string text, double expected) =>
        Assert.Equal(expected, Expression.EvaluateConstant(text), 6);

    [Theory]
    [InlineData("4 + max(2,5)", "max(2,5)")]
    [InlineData("max(2,5; 3)", null)]
    [InlineData("max(2, 5)", null)]
    [InlineData("max(B1,5)", null)]
    [InlineData("sin(22,5)", null)]
    [InlineData("min(max(1; 2,5), 3)", null)]
    [InlineData("min(20 + 2,5, 30)", null)]
    public void AmbiguousCommaIsPointedOut(string text, string? call) => Assert.Equal(call, Expression.AmbiguousComma(text)?.Call);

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
    [InlineData("max(1,,5)")]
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

    [Theory]
    [InlineData("round(2; 40)")]
    [InlineData("round(2; -1)")]
    [InlineData("round(2; sqrt(asin(2)))")]
    public void ImpossibleRoundingIsAFormulaError(string text) => Assert.Throws<ExpressionException>(() => Expression.EvaluateConstant(text));
}
