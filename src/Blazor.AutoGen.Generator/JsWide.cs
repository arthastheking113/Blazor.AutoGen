using System;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Blazor.AutoGen.Generator
{
    // long, ulong (BigInt) and decimal ($Dec): what JavaScript numbers can't hold. See ClientWide for the runtime.
    internal sealed partial class JsTranslator
    {
        private bool _wide; // the JSON being read or written has a long or a decimal, whose digits JSON.parse and JSON.stringify would lose

        private static bool IsDecimalType(ITypeSymbol? t) => Underlying(t)?.SpecialType == SpecialType.System_Decimal;

        private static string Zero(ITypeSymbol t) => t.SpecialType == SpecialType.System_Decimal ? "$d(\"0\")" : "0n";
        private static string One(ITypeSymbol? t) => IsDecimalType(t) ? "$d(\"1\")" : IsWide(Underlying(t)) ? "1n" : "1";

        private static string WideText(object value) => value is decimal d ? "$d(" + Str((d == 0 && decimal.GetBits(d)[3] is < 0 and not int.MinValue ? "-" : "") + d.ToString(CultureInfo.InvariantCulture)) + ")" : ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture) + "n";

        // A constant converted to a type (long l = 5, decimal m = 'a', double d = 5L), as its literal; null when C# has no such constant.
        private string? WideLiteral(object constant, ITypeSymbol to)
        {
            try
            {
                if (constant is char c) constant = (int)c;
                if (constant is not (sbyte or byte or short or ushort or int or uint or long or ulong or decimal or double or float)) return null;
                return to.SpecialType switch
                {
                    SpecialType.System_Int64 => WideText(Convert.ToInt64(constant, CultureInfo.InvariantCulture)),
                    SpecialType.System_UInt64 => WideText(Convert.ToUInt64(constant, CultureInfo.InvariantCulture)),
                    SpecialType.System_Decimal => WideText(Convert.ToDecimal(constant, CultureInfo.InvariantCulture)),
                    SpecialType.System_Double => Number(constant is long l ? l : constant is ulong u ? u : Convert.ToDouble(constant, CultureInfo.InvariantCulture)),
                    SpecialType.System_Single => Number(constant is long l ? (float)l : constant is ulong u ? (float)u : Convert.ToSingle(constant, CultureInfo.InvariantCulture)),
                    _ => IntRange(to) is not null && to.TypeKind != TypeKind.Enum ? Convert.ToInt64(constant, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) : null,
                };
            }
            catch (OverflowException) { return null; }
        }

        // An implicit conversion to or from one of these; null when neither is one.
        private static string? WideConversion(string code, ITypeSymbol from, ITypeSymbol to)
        {
            var (f, t) = (Underlying(from)!, Underlying(to)!);
            if (!IsWide(f) && !IsWide(t) || SymbolEqualityComparer.Default.Equals(f, t)) return null;
            if (IsWide(t))
            {
                if (IsChar(f)) code = IsNullable(from) ? "$code(" + code + ")" : Wrap(code) + ".charCodeAt(0)";
                else if (IntRange(f) is null && !IsWide(f) || f.SpecialType == SpecialType.System_Decimal) return null;
                return (t.SpecialType == SpecialType.System_Decimal ? "$d(" : f.SpecialType == SpecialType.System_Int64 ? "$l64(" : "$big(") + code + ")";
            }
            return t.SpecialType == SpecialType.System_Double ? "$ldbl(" + code + ")" : t.SpecialType == SpecialType.System_Single ? "$lflt(" + code + ")" : null;
        }

        // An explicit cast between numbers, one of them one of these. value: already tested where a null can't go on. Null: not a cast C# has here.
        private string? WideCast(string value, ITypeSymbol from, ITypeSymbol to)
        {
            var (f, t) = (WideEnum(from) ?? Underlying(from)!, WideEnum(to) ?? Underlying(to)!);
            if (SymbolEqualityComparer.Default.Equals(f, t)) return value;
            if (f is INamedTypeSymbol { EnumUnderlyingType: { } fe }) f = fe;
            if (IsChar(f)) { value = "$code(" + value + ")"; f = _compilation.GetSpecialType(SpecialType.System_Int32); }
            var u = t.SpecialType == SpecialType.System_UInt64;
            if (f.SpecialType == SpecialType.System_Decimal)
            {
                if (t.SpecialType == SpecialType.System_Double) return "$d2dbl(" + value + ")";
                if (t.SpecialType == SpecialType.System_Single) return "$fround($d2dbl(" + value + "))";
                if (IsWide(t)) return "$d2int(" + value + ", " + (u ? "\"UInt64\", 64, true, true)" : "\"Int64\", 64, false, true)");
                var target = IsChar(t) ? "Char" : (t as INamedTypeSymbol)?.EnumUnderlyingType?.Name ?? t.Name;
                var size = target switch { "SByte" => "8", "Byte" => "8, true", "Int16" => "16", "UInt16" or "Char" => "16, true", "Int32" => "32", "UInt32" => "32, true", _ => null };
                if (size is null) return null;
                var whole = "$d2int(" + value + ", \"" + target + "\", " + size + ")";
                return IsChar(t) ? "(($a) => $a == null ? $a : String.fromCharCode($a))(" + whole + ")" : whole;
            }
            if (IsWide(f))
            {
                if (t.SpecialType == SpecialType.System_Decimal) return "$d(" + value + ")";
                if (IsWide(t)) return IsNullable(to) ? "(($a) => $a == null ? $a : " + (u ? "$u64" : "$l64") + "($a))(" + value + ")" : (u ? "$u64(" : "$l64(") + value + ")";
                if (t.SpecialType is SpecialType.System_Double or SpecialType.System_Single) return WideConversion(value, f, t);
                if (IsChar(t)) return "(($a) => $a == null ? $a : String.fromCharCode($lnum($a, 16, true)))(" + value + ")";
                var bits = IntRange(t) switch
                {
                    (sbyte.MinValue, _) => "8", (0, byte.MaxValue) => "8, true", (short.MinValue, _) => "16", (0, ushort.MaxValue) => "16, true", (int.MinValue, _) => "32", (0, uint.MaxValue) => "32, true", _ => null,
                };
                return bits is null ? null : "$lnum(" + value + ", " + bits + ")";
            }
            if (f.SpecialType is SpecialType.System_Double or SpecialType.System_Single)
                return t.SpecialType == SpecialType.System_Decimal ? "$dbl2d(" + value + (IsFloat(f) ? ", true)" : ")") : "$dblL(" + value + (u ? ", true)" : ")");
            if (IntRange(f) is null) return null;
            // (A negative int as a ulong wraps.)
            return t.SpecialType == SpecialType.System_Decimal ? "$d(" + value + ")" : u && IntRange(f)!.Value.Min < 0 ? "(($a) => $a == null ? $a : $u64(BigInt($a)))(" + value + ")" : "$big(" + value + ")";
        }

        private string Wrap64(ITypeSymbol t, string code) => _over ? "$chkTo(" + code + ", " + Bounds(t)!.Value.Low + ", " + Bounds(t)!.Value.High + ", true)" : (t.SpecialType == SpecialType.System_UInt64 ? "$u64(" : "$l64(") + code + ")";

        private string WideArithmetic(SyntaxKind kind, ITypeSymbol t, string x, string y)
        {
            if (t.SpecialType == SpecialType.System_Decimal)
                return kind switch
                {
                    SyntaxKind.AddExpression => "$dadd(", SyntaxKind.SubtractExpression => "$dsub(", SyntaxKind.MultiplyExpression => "$dmul(", SyntaxKind.DivideExpression => "$ddiv(", _ => "$drem(",
                } + x + ", " + y + ")";
            var u = t.SpecialType == SpecialType.System_UInt64 ? ", true)" : ")";
            return kind switch
            {
                SyntaxKind.DivideExpression => "$ldiv(" + x + ", " + y + ")",
                SyntaxKind.ModuloExpression => "$lmod(" + x + ", " + y + ")",
                SyntaxKind.LeftShiftExpression => "$lsh(" + x + ", " + y + ", 0" + u,
                SyntaxKind.RightShiftExpression => "$lsh(" + x + ", " + y + ", 1" + u,
                SyntaxKind.UnsignedRightShiftExpression => "$lsh(" + x + ", " + y + ", 2" + u,
                SyntaxKind.BitwiseAndExpression or SyntaxKind.BitwiseOrExpression or SyntaxKind.ExclusiveOrExpression => "(" + Wrap(x) + " " + Operators[kind] + " " + Wrap(y) + ")",
                _ => Wrap64(t, Wrap(x) + " " + Operators[kind] + " " + Wrap(y)),
            };
        }

        private bool IsDecimalPattern(Microsoft.CodeAnalysis.CSharp.Syntax.PatternSyntax p) =>
            IsDecimalType((_model.GetOperation(p, _ct) as Microsoft.CodeAnalysis.Operations.IPatternOperation)?.InputType ?? InputOf(p));

        private static string Parser(ITypeSymbol t) => t.SpecialType switch
        {
            SpecialType.System_Int32 => "$parseInt", SpecialType.System_Int64 => "$parseLong", SpecialType.System_UInt64 => "$parseULong", SpecialType.System_Decimal => "$parseDec", _ => "$parseDouble",
        };

        // Math's and decimal's own functions of these; null for one there isn't.
        private static string? WideMath(IMethodSymbol m, ITypeSymbol t)
        {
            var n = m.Parameters.Length;
            if (!m.Parameters.Take(1).All(p => SymbolEqualityComparer.Default.Equals(p.Type, t))) return null;
            if (t.SpecialType != SpecialType.System_Decimal)
                return (m.Name, n) switch
                {
                    ("Abs", 1) => "$labs({0})", ("Sign", 1) => "$compare({0}, 0n)", ("Min", 2) => "(($a, $b) => $a < $b ? $a : $b)({0}, {1})", ("Max", 2) => "(($a, $b) => $a > $b ? $a : $b)({0}, {1})",
                    ("Clamp", 3) => "$clampW({0}, {1}, {2}, $compare, $numI)", _ => null,
                };
            return (m.Name, n) switch
            {
                ("Abs", 1) => "$dabs({0})", ("Sign", 1) => "$dcmp({0}, $d(\"0\"))", ("Floor", 1) => "$dround({0}, 0, 3)", ("Ceiling", 1) => "$dround({0}, 0, 4)", ("Truncate", 1) => "$dround({0}, 0, 2)",
                ("Round", 1) => "$dround({0})", ("Round", 2) => m.Parameters[1].Type.TypeKind == TypeKind.Enum ? "$dround({0}, 0, {1})" : "$dround({0}, {1})", ("Round", 3) => "$dround({0}, {1}, {2})",
                ("Min", 2) => "(($a, $b) => $dcmp($a, $b) < 0 ? $a : $b)({0}, {1})", ("Max", 2) => "(($a, $b) => $dcmp($a, $b) >= 0 ? $a : $b)({0}, {1})", ("Clamp", 3) => "$clampW({0}, {1}, {2}, $dcmp, $numD)",
                ("Add", 2) => "$dadd({0}, {1})", ("Subtract", 2) => "$dsub({0}, {1})", ("Multiply", 2) => "$dmul({0}, {1})", ("Divide", 2) => "$ddiv({0}, {1})", ("Remainder", 2) => "$drem({0}, {1})", ("Negate", 1) => "$dneg({0})",
                ("Compare", 2) => "$dcmp({0}, {1})", _ => null,
            };
        }
    }
}
