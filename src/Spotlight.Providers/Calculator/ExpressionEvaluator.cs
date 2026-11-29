using System.Globalization;

namespace Spotlight.Providers.Calculator;

/// <summary>
/// Small recursive-descent evaluator: <c>+ - * / ^</c>, parentheses, unary minus,
/// constants (<c>pi</c>, <c>e</c>) and functions (<c>sqrt sin cos tan ln log abs</c>).
/// Returns false instead of throwing for anything it cannot evaluate.
/// </summary>
public static class ExpressionEvaluator
{
    public static bool TryEvaluate(string expression, out double result)
    {
        ArgumentNullException.ThrowIfNull(expression);

        var parser = new Parser(expression);
        var ok = parser.TryParse(out result) && double.IsFinite(result);
        if (!ok)
        {
            result = 0;
        }

        return ok;
    }

    private sealed class Parser(string text)
    {
        private int _position;

        public bool TryParse(out double value)
        {
            value = 0;
            if (!TryExpression(out value))
            {
                return false;
            }

            SkipWhitespace();
            return _position == text.Length;
        }

        private bool TryExpression(out double value)
        {
            if (!TryTerm(out value))
            {
                return false;
            }

            while (true)
            {
                SkipWhitespace();
                var op = Peek();
                if (op is not ('+' or '-'))
                {
                    return true;
                }

                _position++;
                if (!TryTerm(out var right))
                {
                    return false;
                }

                value = op == '+' ? value + right : value - right;
            }
        }

        private bool TryTerm(out double value)
        {
            if (!TryUnary(out value))
            {
                return false;
            }

            while (true)
            {
                SkipWhitespace();
                var op = Peek();
                if (op is not ('*' or '/'))
                {
                    return true;
                }

                _position++;
                if (!TryUnary(out var right))
                {
                    return false;
                }

                value = op == '*' ? value * right : value / right;
            }
        }

        // Unary minus binds looser than '^', as in standard math: -2^2 == -(2^2) == -4.
        private bool TryUnary(out double value)
        {
            SkipWhitespace();
            var c = Peek();
            if (c is '-' or '+')
            {
                _position++;
                if (!TryUnary(out value))
                {
                    return false;
                }

                value = c == '-' ? -value : value;
                return true;
            }

            return TryPower(out value);
        }

        // Right-associative: 2^3^2 == 2^(3^2). The exponent may itself be signed: 2^-1 == 0.5.
        private bool TryPower(out double value)
        {
            if (!TryPrimary(out value))
            {
                return false;
            }

            SkipWhitespace();
            if (Peek() != '^')
            {
                return true;
            }

            _position++;
            if (!TryUnary(out var exponent))
            {
                return false;
            }

            value = Math.Pow(value, exponent);
            return true;
        }

        private bool TryPrimary(out double value)
        {
            value = 0;
            SkipWhitespace();
            var c = Peek();

            if (c == '(')
            {
                _position++;
                if (!TryExpression(out value))
                {
                    return false;
                }

                SkipWhitespace();
                if (Peek() != ')')
                {
                    return false;
                }

                _position++;
                return true;
            }

            if (char.IsAsciiDigit(c) || c == '.')
            {
                return TryNumber(out value);
            }

            if (char.IsAsciiLetter(c))
            {
                return TryNamed(out value);
            }

            return false;
        }

        private bool TryNumber(out double value)
        {
            var start = _position;
            while (_position < text.Length && (char.IsAsciiDigit(text[_position]) || text[_position] == '.'))
            {
                _position++;
            }

            return double.TryParse(
                text.AsSpan(start, _position - start),
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out value);
        }

        private bool TryNamed(out double value)
        {
            value = 0;
            var start = _position;
            while (_position < text.Length && char.IsAsciiLetter(text[_position]))
            {
                _position++;
            }

            var name = text.AsSpan(start, _position - start).ToString().ToLowerInvariant();

            switch (name)
            {
                case "pi":
                    value = Math.PI;
                    return true;
                case "e":
                    value = Math.E;
                    return true;
            }

            SkipWhitespace();
            if (Peek() != '(')
            {
                return false;
            }

            _position++;
            if (!TryExpression(out var argument))
            {
                return false;
            }

            SkipWhitespace();
            if (Peek() != ')')
            {
                return false;
            }

            _position++;

            switch (name)
            {
                case "sqrt":
                    value = Math.Sqrt(argument);
                    return true;
                case "sin":
                    value = Math.Sin(argument);
                    return true;
                case "cos":
                    value = Math.Cos(argument);
                    return true;
                case "tan":
                    value = Math.Tan(argument);
                    return true;
                case "ln":
                    value = Math.Log(argument);
                    return true;
                case "log":
                    value = Math.Log10(argument);
                    return true;
                case "abs":
                    value = Math.Abs(argument);
                    return true;
                default:
                    return false;
            }
        }

        private char Peek() => _position < text.Length ? text[_position] : '\0';

        private void SkipWhitespace()
        {
            while (_position < text.Length && char.IsWhiteSpace(text[_position]))
            {
                _position++;
            }
        }
    }
}
