using System.Globalization;
using System.Text.RegularExpressions;

namespace Unitoy.Core.Services;

public static partial class CalculatorService
{
    [GeneratedRegex(@"^\s*(-?\d+(?:\.\d+)?)\s*([a-zA-Z]+)\s+(?:to|in)\s+([a-zA-Z]+)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex UnitConversionRegex();

    public static bool TryEvaluate(string input, out string formattedResult, out string explanation)
    {
        formattedResult = string.Empty;
        explanation = string.Empty;

        if (string.IsNullOrWhiteSpace(input)) return false;

        // 1. Check unit conversion first
        var match = UnitConversionRegex().Match(input);
        if (match.Success &&
            double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
        {
            var from = match.Groups[2].Value.ToLowerInvariant();
            var to = match.Groups[3].Value.ToLowerInvariant();
            if (TryConvertUnit(val, from, to, out var converted))
            {
                formattedResult = $"{Math.Round(converted, 4).ToString(CultureInfo.InvariantCulture)} {to}";
                explanation = $"{val.ToString(CultureInfo.InvariantCulture)} {from} = {formattedResult}";
                return true;
            }
        }

        // 2. Check arithmetic expression
        var expr = input.Trim();
        if (!expr.Any(char.IsDigit)) return false;
        // Require at least one operator or parentheses so bare numbers don't hijack app search
        if (!expr.Any(c => c is '+' or '-' or '*' or '/' or '%' or '^' or '(')) return false;

        try
        {
            var parser = new ExprParser(expr);
            var result = parser.Parse();
            if (double.IsNaN(result) || double.IsInfinity(result)) return false;
            formattedResult = Math.Abs(result - Math.Round(result)) < 1e-10
                ? Math.Round(result).ToString(CultureInfo.InvariantCulture)
                : Math.Round(result, 6).ToString(CultureInfo.InvariantCulture);
            explanation = $"{expr} = {formattedResult}";
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static readonly Dictionary<string, double> LengthUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mm"] = 0.001, ["cm"] = 0.01, ["m"] = 1.0, ["km"] = 1000.0,
        ["in"] = 0.0254, ["ft"] = 0.3048, ["yd"] = 0.9144, ["mi"] = 1609.344
    };

    private static readonly Dictionary<string, double> WeightUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mg"] = 0.001, ["g"] = 1.0, ["kg"] = 1000.0, ["oz"] = 28.349523125, ["lb"] = 453.59237
    };

    private static readonly Dictionary<string, double> DataUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["b"] = 1.0, ["kb"] = 1024.0, ["mb"] = 1024.0 * 1024.0,
        ["gb"] = 1024.0 * 1024.0 * 1024.0, ["tb"] = 1024.0 * 1024.0 * 1024.0 * 1024.0
    };

    private static bool TryConvertUnit(double val, string from, string to, out double result)
    {
        result = 0;
        // Temperature (including identity and f <-> k)
        if ((from is "c" or "f" or "k") && from == to) { result = val; return true; }
        if (from == "c" && to == "f") { result = (val * 9.0 / 5.0) + 32.0; return true; }
        if (from == "f" && to == "c") { result = (val - 32.0) * 5.0 / 9.0; return true; }
        if (from == "c" && to == "k") { result = val + 273.15; return true; }
        if (from == "k" && to == "c") { result = val - 273.15; return true; }
        if (from == "f" && to == "k") { result = (val - 32.0) * 5.0 / 9.0 + 273.15; return true; }
        if (from == "k" && to == "f") { result = (val - 273.15) * 9.0 / 5.0 + 32.0; return true; }

        if (LengthUnits.TryGetValue(from, out var lf) && LengthUnits.TryGetValue(to, out var lt))
        {
            result = val * lf / lt;
            return true;
        }

        if (WeightUnits.TryGetValue(from, out var wf) && WeightUnits.TryGetValue(to, out var wt))
        {
            result = val * wf / wt;
            return true;
        }

        if (DataUnits.TryGetValue(from, out var df) && DataUnits.TryGetValue(to, out var dt))
        {
            result = val * df / dt;
            return true;
        }

        return false;
    }

    private sealed class ExprParser(string text)
    {
        private const int MaxDepth = 64;
        private int _pos;
        private int _depth;

        private void EnterRecursion()
        {
            if (++_depth > MaxDepth) throw new FormatException("Expression too deeply nested");
        }

        private void ExitRecursion() => _depth--;

        public double Parse()
        {
            var val = ParseAddSub();
            SkipWs();
            if (_pos < text.Length) throw new FormatException("Unexpected token");
            return val;
        }

        private double ParseAddSub()
        {
            EnterRecursion();
            try
            {
                var left = ParseMulDiv();
                while (true)
                {
                    SkipWs();
                    if (Match('+')) left += ParseMulDiv();
                    else if (Match('-')) left -= ParseMulDiv();
                    else break;
                }
                return left;
            }
            finally { ExitRecursion(); }
        }

        private double ParseMulDiv()
        {
            var left = ParsePower();
            while (true)
            {
                SkipWs();
                if (Match('*')) left *= ParsePower();
                else if (Match('/')) left /= ParsePower();
                else if (Match('%')) left %= ParsePower();
                else break;
            }
            return left;
        }

        private double ParsePower()
        {
            var left = ParseUnary();
            SkipWs();
            if (Match('^'))
            {
                EnterRecursion();
                try
                {
                    var right = ParsePower();
                    return Math.Pow(left, right);
                }
                finally { ExitRecursion(); }
            }
            return left;
        }

        private double ParseUnary()
        {
            SkipWs();
            if (Match('+'))
            {
                EnterRecursion();
                try { return ParseUnary(); }
                finally { ExitRecursion(); }
            }
            if (Match('-'))
            {
                EnterRecursion();
                try { return -ParseUnary(); }
                finally { ExitRecursion(); }
            }
            return ParsePrimary();
        }

        private double ParsePrimary()
        {
            SkipWs();
            if (Match('('))
            {
                var val = ParseAddSub();
                SkipWs();
                if (!Match(')')) throw new FormatException("Missing )");
                return val;
            }

            int start = _pos;
            while (_pos < text.Length && (char.IsDigit(text[_pos]) || text[_pos] == '.'))
            {
                _pos++;
            }

            if (start == _pos) throw new FormatException("Expected number");
            return double.Parse(text[start.._pos], CultureInfo.InvariantCulture);
        }

        private void SkipWs()
        {
            while (_pos < text.Length && char.IsWhiteSpace(text[_pos])) _pos++;
        }

        private bool Match(char c)
        {
            if (_pos < text.Length && text[_pos] == c)
            {
                _pos++;
                return true;
            }
            return false;
        }
    }
}
