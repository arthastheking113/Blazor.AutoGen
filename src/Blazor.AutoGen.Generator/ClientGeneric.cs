using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// What a number type does for generic code (T : INumber&lt;T&gt;: T.Zero, a + b, T.CreateChecked(x)), as C# for each of them:
    /// members .NET has only through its interfaces. A class Number_Int32 and so on, whose methods have the member's name and
    /// parameters (an operator's its name in .NET, op_Addition), found where T is known (see JsTranslator.OfNumber).
    /// </summary>
    internal static class ClientGeneric
    {
        internal const string Prefix = "Number_";

        private sealed class Number
        {
            public Number(string name, string clr, int bits, bool signed, string min, string max) => (Name, Clr, Bits, Signed, Min, Max) = (name, clr, bits, signed, min, max);
            public readonly string Name, Clr, Min, Max; // Bits: 0 for float, double and decimal
            public readonly int Bits;
            public readonly bool Signed;
            public bool Whole => Bits > 0;
            public bool Real => Name is "float" or "double";
        }

        private static readonly Number[] All =
        {
            new("sbyte", "SByte", 8, true, "-128", "127"), new("byte", "Byte", 8, false, "0", "255"),
            new("short", "Int16", 16, true, "-32768", "32767"), new("ushort", "UInt16", 16, false, "0", "65535"),
            new("int", "Int32", 32, true, "-2147483648", "2147483647"), new("uint", "UInt32", 32, false, "0", "4294967295"),
            new("long", "Int64", 64, true, "-9223372036854775808", "9223372036854775807"), new("ulong", "UInt64", 64, false, "0", "18446744073709551615"),
            new("float", "Single", 0, true, "", ""), new("double", "Double", 0, true, "", ""), new("decimal", "Decimal", 0, true, "", ""),
        };

        internal static readonly string Code = string.Concat(All.Select(Of));

        private static string Of(Number x)
        {
            var sb = new StringBuilder("public static class " + Prefix + x.Clr + "\n{\n");
            var n = x.Name;
            var real = n == "float" ? "double" : n; // (whose members are the browser's own)
            void M(string returns, string name, string parameters, string code) => sb.Append("    public static ").Append(returns).Append(' ').Append(name).Append('(').Append(parameters).Append(") => ").Append(code).Append(";\n");
            void One(string returns, string name, string code) => M(returns, name, n + " x", code);
            void Two(string returns, string name, string code) => M(returns, name, n + " x, " + n + " y", code);

            foreach (var (name, op) in new[] { ("Addition", "+"), ("Subtraction", "-"), ("Multiply", "*"), ("Division", "/") })
            {
                Two(n, "op_" + name, x.Whole ? $"unchecked(({n})(x {op} y))" : $"x {op} y");
                Two(n, "op_Checked" + name, x.Whole ? $"checked(({n})(x {op} y))" : $"x {op} y");
            }
            Two(n, "op_Modulus", x.Whole ? $"({n})(x % y)" : "x % y");
            foreach (var way in new[] { "", "Checked" })
            {
                var how = way.Length == 0 ? "unchecked" : "checked";
                One(n, "op_" + way + "UnaryNegation", x.Whole ? x.Signed ? $"{how}(({n})(-x))" : $"{how}(({n})({(x.Bits == 64 ? "0UL" : x.Bits == 32 ? "0u" : "0")} - x))" : "-x");
                One(n, "op_" + way + "Increment", x.Whole ? $"{how}(({n})(x + 1))" : "x + 1");
                One(n, "op_" + way + "Decrement", x.Whole ? $"{how}(({n})(x - 1))" : "x - 1");
            }
            One(n, "op_UnaryPlus", "x");
            foreach (var (name, op) in new[] { ("Equality", "=="), ("Inequality", "!="), ("LessThan", "<"), ("LessThanOrEqual", "<="), ("GreaterThan", ">"), ("GreaterThanOrEqual", ">=") }) Two("bool", "op_" + name, $"x {op} y");
            if (x.Whole)
            {
                foreach (var (name, op) in new[] { ("BitwiseAnd", "&"), ("BitwiseOr", "|"), ("ExclusiveOr", "^") }) Two(n, "op_" + name, $"({n})(x {op} y)");
                One(n, "op_OnesComplement", $"unchecked(({n})(~x))");
                // (By the type's own width, for the small ones too: C#'s own << of a byte is an int's.)
                var by = x.Bits < 32 ? "(y & " + (x.Bits - 1) + ")" : "y";
                M(n, "op_LeftShift", n + " x, int y", $"unchecked(({n})(x << {by}))");
                M(n, "op_RightShift", n + " x, int y", $"({n})(x >> {by})");
                M(n, "op_UnsignedRightShift", n + " x, int y", x.Bits < 32 && x.Signed ? $"unchecked(({n})((({(x.Bits == 8 ? "byte" : "ushort")})x) >> {by}))" : $"unchecked(({n})(x >>> {by}))");
            }

            void Value(string name, string code) => M(n, name, "", code);
            Value("Zero", "0"); Value("AdditiveIdentity", "0"); Value("One", "1"); Value("MultiplicativeIdentity", "1");
            if (x.Signed) Value("NegativeOne", "-1");
            Value("MinValue", n + ".MinValue"); Value("MaxValue", n + ".MaxValue");
            M("int", "Radix", "", n == "decimal" ? "10" : "2");
            if (!x.Whole) { Value("Pi", n == "decimal" ? "3.1415926535897932384626433833m" : $"({n})Math.PI"); Value("E", n == "decimal" ? "2.7182818284590452353602874714m" : $"({n})Math.E"); Value("Tau", n == "decimal" ? "6.2831853071795864769252867666m" : $"({n})Math.Tau"); }
            if (x.Real) foreach (var name in new[] { "Epsilon", "NaN", "PositiveInfinity", "NegativeInfinity" }) Value(name, n + "." + name);
            if (x.Real) Value("NegativeZero", "-0.0" + (n == "float" ? "f" : ""));

            One(n, "Abs", x.Signed ? "Math.Abs(x)" : "x");
            Two(n, "Max", "Math.Max(x, y)"); Two(n, "Min", "Math.Min(x, y)");
            Two(n, "MaxNumber", x.Real ? $"{real}.IsNaN(x) ? y : {real}.IsNaN(y) ? x : Math.Max(x, y)" : "Math.Max(x, y)");
            Two(n, "MinNumber", x.Real ? $"{real}.IsNaN(x) ? y : {real}.IsNaN(y) ? x : Math.Min(x, y)" : "Math.Min(x, y)");
            M(n, "Clamp", $"{n} x, {n} min, {n} max", x.Real ? "min > max ? Math.Clamp(x, min, max) : Math.Min(Math.Max(x, min), max)" : "Math.Clamp(x, min, max)"); // (-0 in 0..1 is 0 here, and -0 from Math.Clamp)
            One("int", "Sign", x.Signed ? "Math.Sign(x)" : "x == 0 ? 0 : 1");
            var negative = !x.Signed ? "false" : x.Whole ? "x < 0" : n == "decimal" ? "x < 0" : "double.IsNegative(x)";
            One("bool", "IsZero", "x == 0"); One("bool", "IsNegative", negative); One("bool", "IsPositive", "!(" + negative + ")");
            One("bool", "IsNaN", x.Real ? real + ".IsNaN(x)" : "false"); One("bool", "IsRealNumber", x.Real ? $"!{real}.IsNaN(x)" : "true");
            One("bool", "IsInfinity", x.Real ? real + ".IsInfinity(x)" : "false"); One("bool", "IsFinite", x.Real ? real + ".IsFinite(x)" : "true");
            One("bool", "IsPositiveInfinity", x.Real ? real + ".IsPositiveInfinity(x)" : "false"); One("bool", "IsNegativeInfinity", x.Real ? real + ".IsNegativeInfinity(x)" : "false");
            One("bool", "IsInteger", x.Whole ? "true" : x.Real ? $"{real}.IsFinite(x) && x == Math.Truncate(x)" : "x == Math.Truncate(x)");
            One("bool", "IsEvenInteger", x.Whole ? "(x & 1) == 0" : "x % 2 == 0"); One("bool", "IsOddInteger", x.Whole ? "(x & 1) != 0" : "Math.Abs(x % 2) == 1");
            if (!x.Whole)
            {
                foreach (var name in new[] { "Floor", "Ceiling", "Truncate" }) One(n, name, $"({n})Math.{name}(x)");
                One(n, "Round", n == "float" ? "MathF.Round(x)" : "Math.Round(x)");
                var math = n == "float" ? "MathF" : "Math";
                M(n, "Round", n + " x, int digits", math + ".Round(x, digits)"); M(n, "Round", n + " x, MidpointRounding mode", math + ".Round(x, mode)"); M(n, "Round", n + " x, int digits, MidpointRounding mode", math + ".Round(x, digits, mode)");
            }
            if (x.Real)
            {
                foreach (var name in new[] { "Sqrt", "Exp", "Log", "Log2", "Log10", "Sin", "Cos", "Tan", "Asin", "Acos", "Atan" }) One(n, name, $"({n})Math.{name}(x)");
                foreach (var name in new[] { "Sinh", "Cosh", "Tanh", "Cbrt" }) One(n, name, $"{(n == "float" ? "MathF" : "Math")}.{name}(x)");
                Two(n, "Pow", $"({n})Math.Pow(x, y)"); Two(n, "Atan2", $"({n})Math.Atan2(x, y)");
            }

            // From each of the others: a cast that's checked, one that stops at the ends, and one that wraps (from a whole number only).
            foreach (var y in All)
            {
                void From(string name, string code) => M(n, name, y.Name + " x", code);
                From("CreateChecked", y == x ? "x" : x.Whole || x.Name == "decimal" ? $"checked(({n})x)" : $"({n})x");
                var ends = y == x ? "x" : Within(x, y);
                From("CreateSaturating", ends);
                From("CreateTruncating", y != x && x.Whole && y.Whole ? $"unchecked(({n})x)" : ends);
            }
            return sb.Append("}\n").ToString();
        }

        // Only what may be out of range is compared.
        private static string Within(Number x, Number y)
        {
            var (n, cast) = (x.Name, $"({x.Name})x");
            if (x.Real || x.Name == "decimal" && y.Whole) return cast;
            if (y.Whole)
                return (y.Signed && (!x.Signed || y.Bits > x.Bits) ? $"x < {x.Min} ? {n}.MinValue : " : "") + (y.Bits > x.Bits || y.Bits == x.Bits && x.Signed && !y.Signed ? $"x > {x.Max} ? {n}.MaxValue : " : "") + cast;
            var end = y.Real ? "(" + y.Name + ")" : "";
            return (y.Real ? "double.IsNaN(x) ? " + (n is "int" or "long" ? "0" : n == "decimal" ? "0.0m" : $"({n})0") + " : " : "") + $"x >= {end}{n}.MaxValue ? {n}.MaxValue : x <= {end}{n}.MinValue ? {n}.MinValue : {cast}";
        }
    }
}
