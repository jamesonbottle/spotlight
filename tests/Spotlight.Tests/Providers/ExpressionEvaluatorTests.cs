using Spotlight.Providers.Calculator;

namespace Spotlight.Tests.Providers;

public class ExpressionEvaluatorTests
{
    [Theory]
    [InlineData("1+2", 3)]
    [InlineData("2+3*4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("10/4", 2.5)]
    [InlineData("-5+2", -3)]
    [InlineData("2^3^2", 512)]
    [InlineData("-2^2", -4)]
    [InlineData("2^-1", 0.5)]
    [InlineData("sqrt(16)", 4)]
    [InlineData("abs(-3)", 3)]
    [InlineData("log(100)", 2)]
    [InlineData("  7 *  ( 2 + 1 ) ", 21)]
    public void Evaluates_expressions(string expression, double expected)
    {
        Assert.True(ExpressionEvaluator.TryEvaluate(expression, out var result));
        Assert.Equal(expected, result, precision: 9);
    }

    [Fact]
    public void Supports_constants()
    {
        Assert.True(ExpressionEvaluator.TryEvaluate("2*pi", out var result));
        Assert.Equal(2 * Math.PI, result, precision: 9);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2+")]
    [InlineData("(1+2")]
    [InlineData("1 2")]
    [InlineData("foo")]
    [InlineData("foo(1)")]
    [InlineData("1/0")]
    [InlineData("sqrt(-1)")]
    public void Rejects_invalid_or_non_finite_expressions(string expression)
    {
        Assert.False(ExpressionEvaluator.TryEvaluate(expression, out var result));
        Assert.Equal(0, result);
    }
}
