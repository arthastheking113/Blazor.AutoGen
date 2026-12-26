using System.Collections.Generic;

namespace Blazor.AutoGen.Generator
{
    /// <summary>.NET's numbers that JavaScript has none of, written again in C# (see ClientFramework). Their digits are in a long, which is a BigInt in the script: of any size there.</summary>
    internal static class ClientNumbers
    {
        internal static readonly Dictionary<string, (string[] Asked, string Code)> Types = new(System.StringComparer.Ordinal)
        {
            ["BigInteger"] = (new[] { "System.Numerics.BigInteger" }, """
                namespace System.Numerics
                {
                    public readonly struct BigInteger : IComparable, IComparable<BigInteger>, IEquatable<BigInteger>, IFormattable
                    {
                        private readonly long _v; // (a BigInt of JavaScript's, of any size)
                        private BigInteger(long raw, bool made) { _v = raw; }
                        private static BigInteger Of(long raw) => new BigInteger(raw, true);
                        public BigInteger(int value) { _v = value; }
                        public BigInteger(uint value) { _v = value; }
                        public BigInteger(long value) { _v = value; }
                        public BigInteger(ulong value) { _v = Raw(value); }
                        public BigInteger(double value) { if (double.IsInfinity(value)) throw new OverflowException("BigInteger cannot represent infinity."); if (double.IsNaN(value)) throw new OverflowException("The value is not a number."); _v = Whole(Math.Truncate(value)); }
                        public BigInteger(float value) : this((double)value) { }
                        public BigInteger(decimal value) { _v = Digits(decimal.Truncate(value).ToString("F0", System.Globalization.CultureInfo.InvariantCulture)); }
                        public BigInteger(byte[] value)
                        {
                            ArgumentNullException.ThrowIfNull(value);
                            var made = 0L;
                            for (var i = value.Length - 1; i >= 0; i--) made = Or(Left(made, 8), value[i]);
                            if (value.Length > 0 && value[value.Length - 1] >= 128) made = Minus(made, Left(1L, 8 * value.Length));
                            _v = made;
                        }

                        [JsTemplate("({0} + {1})")] private static long Plus(long a, long b) => throw null!;
                        [JsTemplate("({0} - {1})")] private static long Minus(long a, long b) => throw null!;
                        [JsTemplate("({0} * {1})")] private static long Times(long a, long b) => throw null!;
                        [JsTemplate("({0} / {1})")] private static long Over(long a, long b) => throw null!;
                        [JsTemplate("({0} % {1})")] private static long Rest(long a, long b) => throw null!;
                        [JsTemplate("({0} & {1})")] private static long And(long a, long b) => throw null!;
                        [JsTemplate("({0} | {1})")] private static long Or(long a, long b) => throw null!;
                        [JsTemplate("({0} ^ {1})")] private static long Xor(long a, long b) => throw null!;
                        [JsTemplate("(~{0})")] private static long Not(long a) => throw null!;
                        [JsTemplate("(-{0})")] private static long Neg(long a) => throw null!;
                        [JsTemplate("({0} << BigInt({1}))")] private static long Left(long a, int by) => throw null!;
                        [JsTemplate("({0} >> BigInt({1}))")] private static long Right(long a, int by) => throw null!;
                        [JsTemplate("({0} < {1})")] private static bool Less(long a, long b) => throw null!;
                        [JsTemplate("({0} === {1})")] private static bool Same(long a, long b) => throw null!;
                        [JsTemplate("BigInt({0})")] private static long Whole(double a) => throw null!;
                        [JsTemplate("BigInt({0})")] private static long Digits(string a) => throw null!;
                        [JsTemplate("Number({0})")] private static double Real(long a) => throw null!;
                        [JsTemplate("{0}")] private static long Raw(ulong a) => throw null!;
                        [JsTemplate("{0}.toString({1})")] private static string Written(long a, int radix) => throw null!;
                        private static string? Clean(string value)
                        {
                            int i = 0, end = value.Length;
                            while (end > 0 && value[end - 1] == '\0') end--;
                            while (i < end && (value[i] == ' ' || value[i] >= '\t' && value[i] <= '\r')) i++;
                            while (end > i && (value[end - 1] == ' ' || value[end - 1] >= '\t' && value[end - 1] <= '\r')) end--;
                            var sign = "";
                            if (i < end && (value[i] == '-' || value[i] == '\u2212')) { sign = "-"; i++; } else if (i < end && value[i] == '+') i++;
                            if (i == end) return null;
                            for (var k = i; k < end; k++) if (value[k] < '0' || value[k] > '9') return null;
                            return sign + value.Substring(i, end - i);
                        }
                        [JsTemplate("$numI({0}, {1} ?? false)")] private static string Plain(long value, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$ldec({0}, {1}, {2} ?? false)")] private static string Padded(long value, int digits, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$nf({0}, {1}, {2}, {3} ?? false, \"\")")] private static string Standard(long value, string kind, int digits, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$ng({0}, {1}, {2}, {3} ?? false, \"\")")] private static string General(long value, int digits, string e, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$custom({0}, {1}, {2} ?? false, \"\")")] private static string Custom(long value, string format, IFormatProvider? provider) => throw null!;
                        private static string Formatted(long value, string? format, IFormatProvider? provider, bool round)
                        {
                            if (string.IsNullOrEmpty(format)) return Plain(value, provider);
                            var kind = char.ToUpperInvariant(format[0]); var size = 0;
                            if (!(kind >= 'A' && kind <= 'Z')) return Custom(value, format, provider);
                            for (var i = 1; i < format.Length; i++) { if (format[i] < '0' || format[i] > '9') return Custom(value, format, provider); size = size * 10 + (format[i] - '0'); }
                            if (kind == 'D' || round && (kind == 'G' || kind == 'R')) return Padded(value, size, provider);
                            if (kind == 'R' || kind == 'G' && size == 0) return Plain(value, provider);
                            if (kind == 'G') return General(value, size, format[0] == 'g' ? "e" : "E", provider);
                            if (kind == 'N' || kind == 'F' || kind == 'P') return Standard(value, kind.ToString(), format.Length > 1 ? size : -1, provider);
                            if (kind == 'E') return Standard(value, format[0].ToString(), format.Length > 1 ? size : -1, provider);
                            if (kind == 'C') throw new NotSupportedException("A browser's language doesn't say its currency, which .NET's C writes; write the symbol yourself.");
                            throw new FormatException("Format specifier was invalid.");
                        }

                        public static BigInteger Zero => Of(0L);
                        public static BigInteger One => Of(1L);
                        public static BigInteger MinusOne => Of(-1L);
                        public bool IsZero => Same(_v, 0L);
                        public bool IsOne => Same(_v, 1L);
                        public bool IsEven => Same(And(_v, 1L), 0L);
                        public bool IsPowerOfTwo => Less(0L, _v) && Same(And(_v, Minus(_v, 1L)), 0L);
                        public int Sign => Less(_v, 0L) ? -1 : Same(_v, 0L) ? 0 : 1;
                        public static BigInteger Parse(string value) { ArgumentNullException.ThrowIfNull(value); return Clean(value) is { } text ? Of(Digits(text)) : throw new FormatException("The value could not be parsed."); }
                        public static BigInteger Parse(string value, IFormatProvider? provider) => Parse(value);
                        public static bool TryParse(string? value, out BigInteger result) { if (value != null && Clean(value) is { } text) { result = Of(Digits(text)); return true; } result = Of(0L); return false; }
                        public static BigInteger operator +(BigInteger left, BigInteger right) => Of(Plus(left._v, right._v));
                        public static BigInteger operator -(BigInteger left, BigInteger right) => Of(Minus(left._v, right._v));
                        public static BigInteger operator *(BigInteger left, BigInteger right) => Of(Times(left._v, right._v));
                        public static BigInteger operator /(BigInteger dividend, BigInteger divisor) { if (divisor.IsZero) throw new DivideByZeroException(); return Of(Over(dividend._v, divisor._v)); }
                        public static BigInteger operator %(BigInteger dividend, BigInteger divisor) { if (divisor.IsZero) throw new DivideByZeroException(); return Of(Rest(dividend._v, divisor._v)); }
                        public static BigInteger operator &(BigInteger left, BigInteger right) => Of(And(left._v, right._v));
                        public static BigInteger operator |(BigInteger left, BigInteger right) => Of(Or(left._v, right._v));
                        public static BigInteger operator ^(BigInteger left, BigInteger right) => Of(Xor(left._v, right._v));
                        public static BigInteger operator <<(BigInteger value, int shift) => Of(Left(value._v, shift));
                        public static BigInteger operator >>(BigInteger value, int shift) => Of(Right(value._v, shift));
                        public static BigInteger operator ~(BigInteger value) => Of(Not(value._v));
                        public static BigInteger operator -(BigInteger value) => Of(Neg(value._v));
                        public static BigInteger operator +(BigInteger value) => value;
                        public static BigInteger operator ++(BigInteger value) => Of(Plus(value._v, 1L));
                        public static BigInteger operator --(BigInteger value) => Of(Minus(value._v, 1L));
                        public static bool operator ==(BigInteger left, BigInteger right) => Same(left._v, right._v);
                        public static bool operator !=(BigInteger left, BigInteger right) => !Same(left._v, right._v);
                        public static bool operator <(BigInteger left, BigInteger right) => Less(left._v, right._v);
                        public static bool operator >(BigInteger left, BigInteger right) => Less(right._v, left._v);
                        public static bool operator <=(BigInteger left, BigInteger right) => !Less(right._v, left._v);
                        public static bool operator >=(BigInteger left, BigInteger right) => !Less(left._v, right._v);
                        public static BigInteger Add(BigInteger left, BigInteger right) => left + right;
                        public static BigInteger Subtract(BigInteger left, BigInteger right) => left - right;
                        public static BigInteger Multiply(BigInteger left, BigInteger right) => left * right;
                        public static BigInteger Divide(BigInteger dividend, BigInteger divisor) => dividend / divisor;
                        public static BigInteger Remainder(BigInteger dividend, BigInteger divisor) => dividend % divisor;
                        public static BigInteger DivRem(BigInteger dividend, BigInteger divisor, out BigInteger remainder) { remainder = dividend % divisor; return dividend / divisor; }
                        public static (BigInteger Quotient, BigInteger Remainder) DivRem(BigInteger left, BigInteger right) => (left / right, left % right);
                        public static BigInteger Negate(BigInteger value) => -value;
                        public static BigInteger Abs(BigInteger value) => value.Sign < 0 ? -value : value;
                        public static BigInteger Max(BigInteger left, BigInteger right) => left < right ? right : left;
                        public static BigInteger Min(BigInteger left, BigInteger right) => left <= right ? left : right;
                        public static int Compare(BigInteger left, BigInteger right) => left.CompareTo(right);
                        public int CompareTo(BigInteger other) => Less(_v, other._v) ? -1 : Same(_v, other._v) ? 0 : 1;
                        int IComparable.CompareTo(object? obj) => throw new NotSupportedException();
                        public override int GetHashCode() => _v.GetHashCode();
                        public bool Equals(BigInteger other) => Same(_v, other._v);
                        public static bool IsNegative(BigInteger value) => value.Sign < 0;
                        public static bool IsPositive(BigInteger value) => value.Sign >= 0;
                        public static bool IsEvenInteger(BigInteger value) => value.IsEven;
                        public static bool IsOddInteger(BigInteger value) => !value.IsEven;
                        public static BigInteger Pow(BigInteger value, int exponent)
                        {
                            if (exponent < 0) throw new ArgumentOutOfRangeException(nameof(exponent), "The number must be greater than or equal to zero.");
                            return Of(Power(value._v, exponent));
                        }
                        [JsTemplate("({0} ** BigInt({1}))")] private static long Power(long value, int exponent) => throw null!;
                        public static BigInteger ModPow(BigInteger value, BigInteger exponent, BigInteger modulus)
                        {
                            if (exponent.Sign < 0) throw new ArgumentOutOfRangeException(nameof(exponent), "The number must be greater than or equal to zero.");
                            if (modulus.IsZero) throw new DivideByZeroException();
                            var made = One % modulus; value %= modulus;
                            while (!exponent.IsZero) { if (!exponent.IsEven) made = made * value % modulus; value = value * value % modulus; exponent >>= 1; }
                            return made;
                        }
                        public static BigInteger GreatestCommonDivisor(BigInteger left, BigInteger right) { left = Abs(left); right = Abs(right); while (!right.IsZero) { var rest = left % right; left = right; right = rest; } return left; }
                        public long GetBitLength() { var v = _v; if (Less(v, 0L)) v = Not(v); return Same(v, 0L) ? 0 : Written(v, 2).Length; }
                        public static BigInteger Log2(BigInteger value) { if (value.Sign < 0) throw new ArgumentOutOfRangeException(nameof(value), "Non-negative number required."); return value.IsZero ? value : (BigInteger)(value.GetBitLength() - 1); }
                        public static double Log(BigInteger value) => Log(value, Math.E);
                        public static double Log10(BigInteger value) => Log(value, 10);
                        private static double By(double a, double newBase) => double.IsNaN(a) ? a : double.IsNaN(newBase) ? newBase : newBase == 1 || a != 1 && (newBase == 0 || double.IsPositiveInfinity(newBase)) ? double.NaN : Math.Log(a) / Math.Log(newBase);
                        public static double Log(BigInteger value, double baseValue)
                        {
                            if (value.Sign < 0 || baseValue == 1.0) return double.NaN;
                            if (baseValue == double.PositiveInfinity) return value.IsOne ? 0.0 : double.NaN;
                            if (baseValue == 0.0 && !value.IsOne) return double.NaN;
                            if (value <= int.MaxValue) return By((double)value, baseValue);
                            var bits = value.GetBitLength();
                            var top = bits > 64 ? value >> (int)(bits - 64) : value << (int)(64 - bits);
                            return By((double)(ulong)top, baseValue) + (bits - 64) / By(baseValue, 2);
                        }
                        public byte[] ToByteArray()
                        {
                            var made = new List<byte>(); var rest = _v;
                            while (true)
                            {
                                var low = (byte)(int)Real(And(rest, 255L)); made.Add(low); rest = Right(rest, 8);
                                if (Same(rest, 0L) && low < 128 || Same(rest, -1L) && low >= 128) return made.ToArray();
                            }
                        }
                        private static long Within(BigInteger value, long low, ulong high, string what) { if (Less(value._v, low) || Less(Raw(high), value._v)) throw new OverflowException("Value was either too large or too small for " + what + "."); return value._v; }
                        public static implicit operator BigInteger(sbyte value) => Of((long)value);
                        public static explicit operator sbyte(BigInteger value) => checked((sbyte)(int)value);
                        public static implicit operator BigInteger(byte value) => Of((long)value);
                        public static explicit operator byte(BigInteger value) => checked((byte)(int)value);
                        public static implicit operator BigInteger(short value) => Of((long)value);
                        public static explicit operator short(BigInteger value) => checked((short)(int)value);
                        public static implicit operator BigInteger(ushort value) => Of((long)value);
                        public static explicit operator ushort(BigInteger value) => checked((ushort)(int)value);
                        public static implicit operator BigInteger(int value) => Of((long)value);
                        public static explicit operator int(BigInteger value) => (int)Within(value, -2147483648L, 2147483647UL, "an Int32");
                        public static implicit operator BigInteger(uint value) => Of((long)value);
                        public static explicit operator uint(BigInteger value) => !Less(value._v, -2147483648L) && Less(value._v, 0L) ? checked((uint)(int)value) : (uint)Within(value, 0L, 4294967295UL, "a UInt32");
                        public static implicit operator BigInteger(long value) => Of((long)value);
                        public static explicit operator long(BigInteger value) => (long)Within(value, long.MinValue, (ulong)long.MaxValue, "an Int64");
                        public static implicit operator BigInteger(ulong value) => Of(Raw(value));
                        public static explicit operator ulong(BigInteger value) { if (!Less(value._v, -2147483648L) && Less(value._v, 0L)) return checked((ulong)(int)value); Within(value, 0L, ulong.MaxValue, "a UInt64"); return Unsigned(value._v); }
                        [JsTemplate("{0}")] private static ulong Unsigned(long value) => throw null!;
                        public static implicit operator BigInteger(char value) => Of((long)value);
                        public static explicit operator BigInteger(double value) => new BigInteger(value);
                        public static explicit operator BigInteger(float value) => new BigInteger(value);
                        public static explicit operator BigInteger(decimal value) => new BigInteger(value);
                        // (Cut to a double's 53 bits, as .NET does, where JavaScript rounds.)
                        public static explicit operator double(BigInteger value)
                        {
                            var bits = Abs(value).GetBitLength();
                            if (bits <= 53) return Real(value._v);
                            var by = (int)(bits - 53); var top = Abs(value) >> by;
                            var made = Math.ScaleB(Real(top._v), by);
                            return value.Sign < 0 ? -made : made;
                        }
                        public static explicit operator float(BigInteger value) => (float)(double)value;
                        public static explicit operator decimal(BigInteger value) { if (Abs(value) > Parse("79228162514264337593543950335")) throw new OverflowException("Value was either too large or too small for a Decimal."); return decimal.Parse(Written(value._v, 10), System.Globalization.CultureInfo.InvariantCulture); }
                        public override string ToString() => ToString(null, null);
                        public string ToString(IFormatProvider? provider) => ToString(null, provider);
                        public string ToString(string? format) => ToString(format, null);
                        public string ToString(string? format, IFormatProvider? provider)
                        {
                            if (format is { Length: > 0 } && (format[0] == 'X' || format[0] == 'x'))
                            {
                                var bytes = ToByteArray(); var made = "";
                                for (var i = bytes.Length - 1; i >= 0; i--) made += bytes[i].ToString("x2");
                                if (made.Length > 1 && (made[0] == '0' && made[1] < '8' || made[0] == 'f' && made[1] >= '8')) made = made.Substring(1);
                                if (format.Length > 1) made = made.PadLeft(int.Parse(format.Substring(1)), Less(_v, 0L) ? 'f' : '0');
                                return format[0] == 'X' ? made.ToUpperInvariant() : made;
                            }
                            return Formatted(_v, format, provider, true);
                        }
                    }
                }
                """),
            ["Int128"] = (new[] { "System.Int128", "System.UInt128" }, """
                namespace System
                {
                    public readonly struct Int128 : IComparable, IComparable<Int128>, IEquatable<Int128>, IFormattable
                    {
                        internal readonly long _v; // (a BigInt of JavaScript's)
                        private Int128(long raw, bool made) { _v = raw; }
                        internal static Int128 Of(long raw) => new Int128(Cut(raw), true);
                        internal static Int128 Sure(long raw) { if (!Same(Cut(raw), raw)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return new Int128(raw, true); }
                        [JsTemplate("BigInt.asIntN(128, {0})")] private static long Cut(long raw) => throw null!;
                        public Int128(ulong upper, ulong lower) { _v = Cut(Or(Left(Raw(upper), 64), Raw(lower))); }

                        [JsTemplate("({0} + {1})")] private static long Plus(long a, long b) => throw null!;
                        [JsTemplate("({0} - {1})")] private static long Minus(long a, long b) => throw null!;
                        [JsTemplate("({0} * {1})")] private static long Times(long a, long b) => throw null!;
                        [JsTemplate("({0} / {1})")] private static long Over(long a, long b) => throw null!;
                        [JsTemplate("({0} % {1})")] private static long Rest(long a, long b) => throw null!;
                        [JsTemplate("({0} & {1})")] private static long And(long a, long b) => throw null!;
                        [JsTemplate("({0} | {1})")] private static long Or(long a, long b) => throw null!;
                        [JsTemplate("({0} ^ {1})")] private static long Xor(long a, long b) => throw null!;
                        [JsTemplate("(~{0})")] private static long Not(long a) => throw null!;
                        [JsTemplate("(-{0})")] private static long Neg(long a) => throw null!;
                        [JsTemplate("({0} << BigInt({1}))")] private static long Left(long a, int by) => throw null!;
                        [JsTemplate("({0} >> BigInt({1}))")] private static long Right(long a, int by) => throw null!;
                        [JsTemplate("({0} < {1})")] private static bool Less(long a, long b) => throw null!;
                        [JsTemplate("({0} === {1})")] private static bool Same(long a, long b) => throw null!;
                        [JsTemplate("BigInt({0})")] private static long Whole(double a) => throw null!;
                        [JsTemplate("BigInt({0})")] private static long Digits(string a) => throw null!;
                        [JsTemplate("Number({0})")] private static double Real(long a) => throw null!;
                        [JsTemplate("{0}")] private static long Raw(ulong a) => throw null!;
                        [JsTemplate("{0}.toString({1})")] private static string Written(long a, int radix) => throw null!;
                        private static string? Clean(string value)
                        {
                            int i = 0, end = value.Length;
                            while (end > 0 && value[end - 1] == '\0') end--;
                            while (i < end && (value[i] == ' ' || value[i] >= '\t' && value[i] <= '\r')) i++;
                            while (end > i && (value[end - 1] == ' ' || value[end - 1] >= '\t' && value[end - 1] <= '\r')) end--;
                            var sign = "";
                            if (i < end && (value[i] == '-' || value[i] == '\u2212')) { sign = "-"; i++; } else if (i < end && value[i] == '+') i++;
                            if (i == end) return null;
                            for (var k = i; k < end; k++) if (value[k] < '0' || value[k] > '9') return null;
                            return sign + value.Substring(i, end - i);
                        }
                        [JsTemplate("$numI({0}, {1} ?? false)")] private static string Plain(long value, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$ldec({0}, {1}, {2} ?? false)")] private static string Padded(long value, int digits, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$nf({0}, {1}, {2}, {3} ?? false, \"\")")] private static string Standard(long value, string kind, int digits, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$ng({0}, {1}, {2}, {3} ?? false, \"\")")] private static string General(long value, int digits, string e, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$custom({0}, {1}, {2} ?? false, \"\")")] private static string Custom(long value, string format, IFormatProvider? provider) => throw null!;
                        private static string Formatted(long value, string? format, IFormatProvider? provider, bool round)
                        {
                            if (string.IsNullOrEmpty(format)) return Plain(value, provider);
                            var kind = char.ToUpperInvariant(format[0]); var size = 0;
                            if (!(kind >= 'A' && kind <= 'Z')) return Custom(value, format, provider);
                            for (var i = 1; i < format.Length; i++) { if (format[i] < '0' || format[i] > '9') return Custom(value, format, provider); size = size * 10 + (format[i] - '0'); }
                            if (kind == 'D' || round && (kind == 'G' || kind == 'R')) return Padded(value, size, provider);
                            if (kind == 'R' || kind == 'G' && size == 0) return Plain(value, provider);
                            if (kind == 'G') return General(value, size, format[0] == 'g' ? "e" : "E", provider);
                            if (kind == 'N' || kind == 'F' || kind == 'P') return Standard(value, kind.ToString(), format.Length > 1 ? size : -1, provider);
                            if (kind == 'E') return Standard(value, format[0].ToString(), format.Length > 1 ? size : -1, provider);
                            if (kind == 'C') throw new NotSupportedException("A browser's language doesn't say its currency, which .NET's C writes; write the symbol yourself.");
                            throw new FormatException("Format specifier was invalid.");
                        }

                        [JsTemplate("{0}")] private static ulong Unsigned(long value) => throw null!;
                        [JsTemplate("BigInt.asUintN(64, {0})")] private static ulong Low64(long value) => throw null!;
                        [JsTemplate("BigInt.asIntN(64, {0})")] private static long Low(long value) => throw null!;
                        public static Int128 MaxValue => new Int128(Digits("170141183460469231731687303715884105727"), true);
                        public static Int128 MinValue => new Int128(Digits("-170141183460469231731687303715884105728"), true);
                        public static Int128 Zero => Of(0L);
                        public static Int128 One => Of(1L);
                        public static Int128 NegativeOne => Of(-1L);
                        public static Int128 Parse(string s) { ArgumentNullException.ThrowIfNull(s); if (Clean(s) is not { } text) throw new FormatException($"The input string '{s}' was not in a correct format."); var made = Digits(text); if (!Same(Cut(made), made)) throw new OverflowException("Value was either too large or too small for an Int128."); return Of(made); }
                        public static Int128 Parse(string s, IFormatProvider? provider) => Parse(s);
                        public static bool TryParse(string? s, out Int128 result) { if (s != null && Clean(s) is { } text && Same(Cut(Digits(text)), Digits(text))) { result = Of(Digits(text)); return true; } result = Of(0L); return false; }
                        public static Int128 operator /(Int128 left, Int128 right) { if (Same(right._v, 0L)) throw new DivideByZeroException(); return Sure(Over(left._v, right._v)); }
                        public static Int128 operator %(Int128 left, Int128 right) { if (Same(right._v, 0L)) throw new DivideByZeroException(); if (Same(right._v, -1L)) Sure(Over(left._v, right._v)); return Of(Rest(left._v, right._v)); }
                        public static Int128 operator &(Int128 left, Int128 right) => Of(And(left._v, right._v));
                        public static Int128 operator |(Int128 left, Int128 right) => Of(Or(left._v, right._v));
                        public static Int128 operator ^(Int128 left, Int128 right) => Of(Xor(left._v, right._v));
                        public static Int128 operator <<(Int128 value, int shiftAmount) => Of(Left(value._v, shiftAmount & 127));
                        public static Int128 operator >>(Int128 value, int shiftAmount) => Of(Right(value._v, shiftAmount & 127));
                        [JsTemplate("BigInt.asUintN(128, {0})")] private static long Bits(long raw) => throw null!;
                        public static Int128 operator >>>(Int128 value, int shiftAmount) => Of(Right(Bits(value._v), shiftAmount & 127));
                        public static Int128 operator ~(Int128 value) => Of(Not(value._v));
                        public static Int128 operator +(Int128 value) => value;
                        public static bool operator ==(Int128 left, Int128 right) => Same(left._v, right._v);
                        public static bool operator !=(Int128 left, Int128 right) => !Same(left._v, right._v);
                        public static bool operator <(Int128 left, Int128 right) => Less(left._v, right._v);
                        public static bool operator >(Int128 left, Int128 right) => Less(right._v, left._v);
                        public static bool operator <=(Int128 left, Int128 right) => !Less(right._v, left._v);
                        public static bool operator >=(Int128 left, Int128 right) => !Less(left._v, right._v);
                        public int CompareTo(Int128 value) => Less(_v, value._v) ? -1 : Same(_v, value._v) ? 0 : 1;
                        int IComparable.CompareTo(object? value) => throw new NotSupportedException();
                        public override int GetHashCode() => _v.GetHashCode();
                        public bool Equals(Int128 other) => Same(_v, other._v);
                        public static Int128 Max(Int128 x, Int128 y) => x >= y ? x : y;
                        public static Int128 Min(Int128 x, Int128 y) => x <= y ? x : y;
                        public static bool IsEvenInteger(Int128 value) => Same(And(value._v, 1L), 0L);
                        public static bool IsOddInteger(Int128 value) => !Same(And(value._v, 1L), 0L);
                        public static (Int128 Quotient, Int128 Remainder) DivRem(Int128 left, Int128 right) => (left / right, left % right);
                        public static Int128 LeadingZeroCount(Int128 value) => Of(Same(value._v, 0L) ? 128L : 128 - Written(Bits(value._v), 2).Length);
                        public static Int128 PopCount(Int128 value) => Of(Written(Bits(value._v), 2).Replace("0", "").Length);
                        public override string ToString() => ToString(null, null);
                        public string ToString(IFormatProvider? provider) => ToString(null, provider);
                        public string ToString(string? format) => ToString(format, null);
                        public string ToString(string? format, IFormatProvider? provider)
                        {
                            if (format is { Length: > 0 } && (format[0] is 'X' or 'x' or 'B' or 'b'))
                            {
                                var made = Written(Bits(_v), format[0] is 'X' or 'x' ? 16 : 2);
                                if (format.Length > 1) made = made.PadLeft(int.Parse(format.Substring(1)), '0');
                                return format[0] == 'X' ? made.ToUpperInvariant() : made;
                            }
                            return Formatted(_v, format, provider, false);
                        }
                        public static int Sign(Int128 value) => Less(value._v, 0L) ? -1 : Same(value._v, 0L) ? 0 : 1;
                        public static bool IsNegative(Int128 value) => Less(value._v, 0L);
                        public static bool IsPositive(Int128 value) => !Less(value._v, 0L);
                        public static Int128 Abs(Int128 value) { if (Less(value._v, 0L)) { var made = Neg(value._v); if (!Same(Cut(made), made)) throw new OverflowException("Negating the minimum value of a twos complement number is invalid."); return Of(made); } return value; }
                        public static Int128 operator +(Int128 left, Int128 right) => Of(Plus(left._v, right._v));
                        public static Int128 operator checked +(Int128 left, Int128 right) => Sure(Plus(left._v, right._v));
                        public static Int128 operator -(Int128 left, Int128 right) => Of(Minus(left._v, right._v));
                        public static Int128 operator checked -(Int128 left, Int128 right) => Sure(Minus(left._v, right._v));
                        public static Int128 operator *(Int128 left, Int128 right) => Of(Times(left._v, right._v));
                        public static Int128 operator checked *(Int128 left, Int128 right) => Sure(Times(left._v, right._v));
                        public static Int128 operator checked /(Int128 left, Int128 right) => left / right;
                        public static Int128 operator -(Int128 value) => Of(Neg(value._v));
                        public static Int128 operator checked -(Int128 value) => Sure(Neg(value._v));
                        public static Int128 operator ++(Int128 value) => Of(Plus(value._v, 1L));
                        public static Int128 operator checked ++(Int128 value) => Sure(Plus(value._v, 1L));
                        public static Int128 operator --(Int128 value) => Of(Minus(value._v, 1L));
                        public static Int128 operator checked --(Int128 value) => Sure(Minus(value._v, 1L));
                        public static implicit operator Int128(sbyte value) => Of((long)value);
                        public static explicit operator sbyte(Int128 value) => unchecked((sbyte)Low(value._v));
                        public static explicit operator checked sbyte(Int128 value) { if (Less(value._v, -128L) || Less(127L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((sbyte)Low(value._v)); }
                        public static implicit operator Int128(byte value) => Of((long)value);
                        public static explicit operator byte(Int128 value) => unchecked((byte)Low(value._v));
                        public static explicit operator checked byte(Int128 value) { if (Less(value._v, 0L) || Less(255L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((byte)Low(value._v)); }
                        public static implicit operator Int128(short value) => Of((long)value);
                        public static explicit operator short(Int128 value) => unchecked((short)Low(value._v));
                        public static explicit operator checked short(Int128 value) { if (Less(value._v, -32768L) || Less(32767L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((short)Low(value._v)); }
                        public static implicit operator Int128(ushort value) => Of((long)value);
                        public static explicit operator ushort(Int128 value) => unchecked((ushort)Low(value._v));
                        public static explicit operator checked ushort(Int128 value) { if (Less(value._v, 0L) || Less(65535L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((ushort)Low(value._v)); }
                        public static implicit operator Int128(int value) => Of((long)value);
                        public static explicit operator int(Int128 value) => unchecked((int)Low(value._v));
                        public static explicit operator checked int(Int128 value) { if (Less(value._v, -2147483648L) || Less(2147483647L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((int)Low(value._v)); }
                        public static implicit operator Int128(uint value) => Of((long)value);
                        public static explicit operator uint(Int128 value) => unchecked((uint)Low(value._v));
                        public static explicit operator checked uint(Int128 value) { if (Less(value._v, 0L) || Less(4294967295L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((uint)Low(value._v)); }
                        public static implicit operator Int128(long value) => Of((long)value);
                        public static explicit operator long(Int128 value) => Low(value._v);
                        public static explicit operator checked long(Int128 value) { if (Less(value._v, long.MinValue) || Less(long.MaxValue, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return Low(value._v); }
                        public static implicit operator Int128(ulong value) => Of(Raw(value));
                        public static explicit operator ulong(Int128 value) => Low64(value._v);
                        public static explicit operator checked ulong(Int128 value) { if (Less(value._v, 0L) || Less(Raw(ulong.MaxValue), value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return Low64(value._v); }
                        public static implicit operator Int128(char value) => Of((long)value);
                        public static explicit operator char(Int128 value) => unchecked((char)Low(value._v));
                        public static explicit operator checked char(Int128 value) { if (Less(value._v, 0L) || Less(65535L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((char)Low(value._v)); }
                        public static explicit operator Int128(double value)
                        {
                            if (double.IsNaN(value)) return Zero;
                            if (value >= 1.7014118346046923e+38) return MaxValue;
                            if (value <= -1.7014118346046923e+38) return MinValue;
                            return Of(Whole(Math.Truncate(value)));
                        }
                        public static explicit operator checked Int128(double value)
                        {
                            if (!(value > -1.7014118346046923e38 || value == -1.7014118346046923e38) || value >= 1.7014118346046923e+38) throw new OverflowException("Arithmetic operation resulted in an overflow.");
                            return Of(Whole(Math.Truncate(value)));
                        }
                        public static explicit operator Int128(float value) => (Int128)(double)value;
                        public static explicit operator checked Int128(float value) => checked((Int128)(double)value);
                        public static explicit operator Int128(decimal value) => Of(Digits(decimal.Truncate(value).ToString("F0", System.Globalization.CultureInfo.InvariantCulture)));
                        public static explicit operator double(Int128 value) => Real(value._v);
                        [JsTemplate("Math.fround(Number({0}))")] private static float Single(long value) => throw null!;
                        public static explicit operator float(Int128 value) => Single(value._v);
                        public static explicit operator decimal(Int128 value) { var size = Less(value._v, 0L) ? Neg(value._v) : value._v; if (Less(Digits("79228162514264337593543950335"), size)) throw new OverflowException("Value was either too large or too small for a Decimal."); return decimal.Parse(Written(value._v, 10), System.Globalization.CultureInfo.InvariantCulture); }
                        public static explicit operator UInt128(Int128 value) => UInt128.Of(value._v);
                        public static explicit operator checked UInt128(Int128 value) => UInt128.Sure(value._v);
                    }

                    public readonly struct UInt128 : IComparable, IComparable<UInt128>, IEquatable<UInt128>, IFormattable
                    {
                        internal readonly long _v; // (a BigInt of JavaScript's)
                        private UInt128(long raw, bool made) { _v = raw; }
                        internal static UInt128 Of(long raw) => new UInt128(Cut(raw), true);
                        internal static UInt128 Sure(long raw) { if (!Same(Cut(raw), raw)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return new UInt128(raw, true); }
                        [JsTemplate("BigInt.asUintN(128, {0})")] private static long Cut(long raw) => throw null!;
                        public UInt128(ulong upper, ulong lower) { _v = Cut(Or(Left(Raw(upper), 64), Raw(lower))); }

                        [JsTemplate("({0} + {1})")] private static long Plus(long a, long b) => throw null!;
                        [JsTemplate("({0} - {1})")] private static long Minus(long a, long b) => throw null!;
                        [JsTemplate("({0} * {1})")] private static long Times(long a, long b) => throw null!;
                        [JsTemplate("({0} / {1})")] private static long Over(long a, long b) => throw null!;
                        [JsTemplate("({0} % {1})")] private static long Rest(long a, long b) => throw null!;
                        [JsTemplate("({0} & {1})")] private static long And(long a, long b) => throw null!;
                        [JsTemplate("({0} | {1})")] private static long Or(long a, long b) => throw null!;
                        [JsTemplate("({0} ^ {1})")] private static long Xor(long a, long b) => throw null!;
                        [JsTemplate("(~{0})")] private static long Not(long a) => throw null!;
                        [JsTemplate("(-{0})")] private static long Neg(long a) => throw null!;
                        [JsTemplate("({0} << BigInt({1}))")] private static long Left(long a, int by) => throw null!;
                        [JsTemplate("({0} >> BigInt({1}))")] private static long Right(long a, int by) => throw null!;
                        [JsTemplate("({0} < {1})")] private static bool Less(long a, long b) => throw null!;
                        [JsTemplate("({0} === {1})")] private static bool Same(long a, long b) => throw null!;
                        [JsTemplate("BigInt({0})")] private static long Whole(double a) => throw null!;
                        [JsTemplate("BigInt({0})")] private static long Digits(string a) => throw null!;
                        [JsTemplate("Number({0})")] private static double Real(long a) => throw null!;
                        [JsTemplate("{0}")] private static long Raw(ulong a) => throw null!;
                        [JsTemplate("{0}.toString({1})")] private static string Written(long a, int radix) => throw null!;
                        private static string? Clean(string value)
                        {
                            int i = 0, end = value.Length;
                            while (end > 0 && value[end - 1] == '\0') end--;
                            while (i < end && (value[i] == ' ' || value[i] >= '\t' && value[i] <= '\r')) i++;
                            while (end > i && (value[end - 1] == ' ' || value[end - 1] >= '\t' && value[end - 1] <= '\r')) end--;
                            var sign = "";
                            if (i < end && (value[i] == '-' || value[i] == '\u2212')) { sign = "-"; i++; } else if (i < end && value[i] == '+') i++;
                            if (i == end) return null;
                            for (var k = i; k < end; k++) if (value[k] < '0' || value[k] > '9') return null;
                            return sign + value.Substring(i, end - i);
                        }
                        [JsTemplate("$numI({0}, {1} ?? false)")] private static string Plain(long value, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$ldec({0}, {1}, {2} ?? false)")] private static string Padded(long value, int digits, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$nf({0}, {1}, {2}, {3} ?? false, \"\")")] private static string Standard(long value, string kind, int digits, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$ng({0}, {1}, {2}, {3} ?? false, \"\")")] private static string General(long value, int digits, string e, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$custom({0}, {1}, {2} ?? false, \"\")")] private static string Custom(long value, string format, IFormatProvider? provider) => throw null!;
                        private static string Formatted(long value, string? format, IFormatProvider? provider, bool round)
                        {
                            if (string.IsNullOrEmpty(format)) return Plain(value, provider);
                            var kind = char.ToUpperInvariant(format[0]); var size = 0;
                            if (!(kind >= 'A' && kind <= 'Z')) return Custom(value, format, provider);
                            for (var i = 1; i < format.Length; i++) { if (format[i] < '0' || format[i] > '9') return Custom(value, format, provider); size = size * 10 + (format[i] - '0'); }
                            if (kind == 'D' || round && (kind == 'G' || kind == 'R')) return Padded(value, size, provider);
                            if (kind == 'R' || kind == 'G' && size == 0) return Plain(value, provider);
                            if (kind == 'G') return General(value, size, format[0] == 'g' ? "e" : "E", provider);
                            if (kind == 'N' || kind == 'F' || kind == 'P') return Standard(value, kind.ToString(), format.Length > 1 ? size : -1, provider);
                            if (kind == 'E') return Standard(value, format[0].ToString(), format.Length > 1 ? size : -1, provider);
                            if (kind == 'C') throw new NotSupportedException("A browser's language doesn't say its currency, which .NET's C writes; write the symbol yourself.");
                            throw new FormatException("Format specifier was invalid.");
                        }

                        [JsTemplate("{0}")] private static ulong Unsigned(long value) => throw null!;
                        [JsTemplate("BigInt.asUintN(64, {0})")] private static ulong Low64(long value) => throw null!;
                        [JsTemplate("BigInt.asIntN(64, {0})")] private static long Low(long value) => throw null!;
                        public static UInt128 MaxValue => new UInt128(Digits("340282366920938463463374607431768211455"), true);
                        public static UInt128 MinValue => new UInt128(Digits("0"), true);
                        public static UInt128 Zero => Of(0L);
                        public static UInt128 One => Of(1L);

                        public static UInt128 Parse(string s) { ArgumentNullException.ThrowIfNull(s); if (Clean(s) is not { } text) throw new FormatException($"The input string '{s}' was not in a correct format."); var made = Digits(text); if (!Same(Cut(made), made)) throw new OverflowException("Value was either too large or too small for a UInt128."); return Of(made); }
                        public static UInt128 Parse(string s, IFormatProvider? provider) => Parse(s);
                        public static bool TryParse(string? s, out UInt128 result) { if (s != null && Clean(s) is { } text && Same(Cut(Digits(text)), Digits(text))) { result = Of(Digits(text)); return true; } result = Of(0L); return false; }
                        public static UInt128 operator /(UInt128 left, UInt128 right) { if (Same(right._v, 0L)) throw new DivideByZeroException(); return Sure(Over(left._v, right._v)); }
                        public static UInt128 operator %(UInt128 left, UInt128 right) { if (Same(right._v, 0L)) throw new DivideByZeroException(); return Of(Rest(left._v, right._v)); }
                        public static UInt128 operator &(UInt128 left, UInt128 right) => Of(And(left._v, right._v));
                        public static UInt128 operator |(UInt128 left, UInt128 right) => Of(Or(left._v, right._v));
                        public static UInt128 operator ^(UInt128 left, UInt128 right) => Of(Xor(left._v, right._v));
                        public static UInt128 operator <<(UInt128 value, int shiftAmount) => Of(Left(value._v, shiftAmount & 127));
                        public static UInt128 operator >>(UInt128 value, int shiftAmount) => Of(Right(value._v, shiftAmount & 127));
                        [JsTemplate("BigInt.asUintN(128, {0})")] private static long Bits(long raw) => throw null!;
                        public static UInt128 operator >>>(UInt128 value, int shiftAmount) => Of(Right(Bits(value._v), shiftAmount & 127));
                        public static UInt128 operator ~(UInt128 value) => Of(Not(value._v));
                        public static UInt128 operator +(UInt128 value) => value;
                        public static bool operator ==(UInt128 left, UInt128 right) => Same(left._v, right._v);
                        public static bool operator !=(UInt128 left, UInt128 right) => !Same(left._v, right._v);
                        public static bool operator <(UInt128 left, UInt128 right) => Less(left._v, right._v);
                        public static bool operator >(UInt128 left, UInt128 right) => Less(right._v, left._v);
                        public static bool operator <=(UInt128 left, UInt128 right) => !Less(right._v, left._v);
                        public static bool operator >=(UInt128 left, UInt128 right) => !Less(left._v, right._v);
                        public int CompareTo(UInt128 value) => Less(_v, value._v) ? -1 : Same(_v, value._v) ? 0 : 1;
                        int IComparable.CompareTo(object? value) => throw new NotSupportedException();
                        public override int GetHashCode() => _v.GetHashCode();
                        public bool Equals(UInt128 other) => Same(_v, other._v);
                        public static UInt128 Max(UInt128 x, UInt128 y) => x >= y ? x : y;
                        public static UInt128 Min(UInt128 x, UInt128 y) => x <= y ? x : y;
                        public static bool IsEvenInteger(UInt128 value) => Same(And(value._v, 1L), 0L);
                        public static bool IsOddInteger(UInt128 value) => !Same(And(value._v, 1L), 0L);
                        public static (UInt128 Quotient, UInt128 Remainder) DivRem(UInt128 left, UInt128 right) => (left / right, left % right);
                        public static UInt128 LeadingZeroCount(UInt128 value) => Of(Same(value._v, 0L) ? 128L : 128 - Written(Bits(value._v), 2).Length);
                        public static UInt128 PopCount(UInt128 value) => Of(Written(Bits(value._v), 2).Replace("0", "").Length);
                        public override string ToString() => ToString(null, null);
                        public string ToString(IFormatProvider? provider) => ToString(null, provider);
                        public string ToString(string? format) => ToString(format, null);
                        public string ToString(string? format, IFormatProvider? provider)
                        {
                            if (format is { Length: > 0 } && (format[0] is 'X' or 'x' or 'B' or 'b'))
                            {
                                var made = Written(Bits(_v), format[0] is 'X' or 'x' ? 16 : 2);
                                if (format.Length > 1) made = made.PadLeft(int.Parse(format.Substring(1)), '0');
                                return format[0] == 'X' ? made.ToUpperInvariant() : made;
                            }
                            return Formatted(_v, format, provider, false);
                        }
                        public static UInt128 operator +(UInt128 left, UInt128 right) => Of(Plus(left._v, right._v));
                        public static UInt128 operator checked +(UInt128 left, UInt128 right) => Sure(Plus(left._v, right._v));
                        public static UInt128 operator -(UInt128 left, UInt128 right) => Of(Minus(left._v, right._v));
                        public static UInt128 operator checked -(UInt128 left, UInt128 right) => Sure(Minus(left._v, right._v));
                        public static UInt128 operator *(UInt128 left, UInt128 right) => Of(Times(left._v, right._v));
                        public static UInt128 operator checked *(UInt128 left, UInt128 right) => Sure(Times(left._v, right._v));
                        public static UInt128 operator checked /(UInt128 left, UInt128 right) => left / right;
                        public static UInt128 operator -(UInt128 value) => Of(Neg(value._v));
                        public static UInt128 operator checked -(UInt128 value) => Sure(Neg(value._v));
                        public static UInt128 operator ++(UInt128 value) => Of(Plus(value._v, 1L));
                        public static UInt128 operator checked ++(UInt128 value) => Sure(Plus(value._v, 1L));
                        public static UInt128 operator --(UInt128 value) => Of(Minus(value._v, 1L));
                        public static UInt128 operator checked --(UInt128 value) => Sure(Minus(value._v, 1L));
                        public static explicit operator UInt128(sbyte value) => Of((long)value);
                        public static explicit operator checked UInt128(sbyte value) => Sure((long)value);
                        public static explicit operator sbyte(UInt128 value) => unchecked((sbyte)Low(value._v));
                        public static explicit operator checked sbyte(UInt128 value) { if (Less(value._v, -128L) || Less(127L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((sbyte)Low(value._v)); }
                        public static implicit operator UInt128(byte value) => Of((long)value);
                        public static explicit operator byte(UInt128 value) => unchecked((byte)Low(value._v));
                        public static explicit operator checked byte(UInt128 value) { if (Less(value._v, 0L) || Less(255L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((byte)Low(value._v)); }
                        public static explicit operator UInt128(short value) => Of((long)value);
                        public static explicit operator checked UInt128(short value) => Sure((long)value);
                        public static explicit operator short(UInt128 value) => unchecked((short)Low(value._v));
                        public static explicit operator checked short(UInt128 value) { if (Less(value._v, -32768L) || Less(32767L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((short)Low(value._v)); }
                        public static implicit operator UInt128(ushort value) => Of((long)value);
                        public static explicit operator ushort(UInt128 value) => unchecked((ushort)Low(value._v));
                        public static explicit operator checked ushort(UInt128 value) { if (Less(value._v, 0L) || Less(65535L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((ushort)Low(value._v)); }
                        public static explicit operator UInt128(int value) => Of((long)value);
                        public static explicit operator checked UInt128(int value) => Sure((long)value);
                        public static explicit operator int(UInt128 value) => unchecked((int)Low(value._v));
                        public static explicit operator checked int(UInt128 value) { if (Less(value._v, -2147483648L) || Less(2147483647L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((int)Low(value._v)); }
                        public static implicit operator UInt128(uint value) => Of((long)value);
                        public static explicit operator uint(UInt128 value) => unchecked((uint)Low(value._v));
                        public static explicit operator checked uint(UInt128 value) { if (Less(value._v, 0L) || Less(4294967295L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((uint)Low(value._v)); }
                        public static explicit operator UInt128(long value) => Of((long)value);
                        public static explicit operator checked UInt128(long value) => Sure((long)value);
                        public static explicit operator long(UInt128 value) => Low(value._v);
                        public static explicit operator checked long(UInt128 value) { if (Less(value._v, long.MinValue) || Less(long.MaxValue, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return Low(value._v); }
                        public static implicit operator UInt128(ulong value) => Of(Raw(value));
                        public static explicit operator ulong(UInt128 value) => Low64(value._v);
                        public static explicit operator checked ulong(UInt128 value) { if (Less(value._v, 0L) || Less(Raw(ulong.MaxValue), value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return Low64(value._v); }
                        public static implicit operator UInt128(char value) => Of((long)value);
                        public static explicit operator char(UInt128 value) => unchecked((char)Low(value._v));
                        public static explicit operator checked char(UInt128 value) { if (Less(value._v, 0L) || Less(65535L, value._v)) throw new OverflowException("Arithmetic operation resulted in an overflow."); return unchecked((char)Low(value._v)); }
                        public static explicit operator UInt128(double value)
                        {
                            if (double.IsNaN(value)) return Zero;
                            if (value >= 3.402823669209385e+38) return MaxValue;
                            if (value <= 0.0) return MinValue;
                            return Of(Whole(Math.Truncate(value)));
                        }
                        public static explicit operator checked UInt128(double value)
                        {
                            if (!(value >= 0.0) || value >= 3.402823669209385e+38) throw new OverflowException("Arithmetic operation resulted in an overflow.");
                            return Of(Whole(Math.Truncate(value)));
                        }
                        public static explicit operator UInt128(float value) => (UInt128)(double)value;
                        public static explicit operator checked UInt128(float value) => checked((UInt128)(double)value);
                        public static explicit operator UInt128(decimal value) => value <= -1m ? throw new OverflowException("Arithmetic operation resulted in an overflow.") : Of(Digits(decimal.Truncate(value).ToString("F0", System.Globalization.CultureInfo.InvariantCulture)));
                        public static explicit operator double(UInt128 value) => Real(value._v);
                        [JsTemplate("Math.fround(Number({0}))")] private static float Single(long value) => throw null!;
                        public static explicit operator float(UInt128 value) => Single(value._v);
                        public static explicit operator decimal(UInt128 value) { var size = Less(value._v, 0L) ? Neg(value._v) : value._v; if (Less(Digits("79228162514264337593543950335"), size)) throw new OverflowException("Value was either too large or too small for a Decimal."); return decimal.Parse(Written(value._v, 10), System.Globalization.CultureInfo.InvariantCulture); }
                        public static explicit operator Int128(UInt128 value) => Int128.Of(value._v);
                        public static explicit operator checked Int128(UInt128 value) => Int128.Sure(value._v);
                    }
                }
                """),
            ["Half"] = (new[] { "System.Half" }, """
                namespace System
                {
                    public readonly struct Half : IComparable, IComparable<Half>, IEquatable<Half>, IFormattable
                    {
                        private readonly float _v;
                        private Half(float value) { _v = value; }
                        private static Half Of(double value)
                        {
                            if (value == 0 || double.IsNaN(value) || double.IsInfinity(value)) return new Half((float)value);
                            var size = Math.Abs(value); var unit = Math.ScaleB(1.0, Math.Max(Math.ILogB(size), -14) - 10);
                            var made = Math.Round(size / unit) * unit;
                            if (made >= 65536) made = double.PositiveInfinity;
                            return new Half((float)(value < 0 ? -made : made));
                        }
                        public static Half Epsilon => new Half(5.9604645E-08f);
                        public static Half MaxValue => new Half(65504f);
                        public static Half MinValue => new Half(-65504f);
                        public static Half NaN => new Half(float.NaN);
                        public static Half PositiveInfinity => new Half(float.PositiveInfinity);
                        public static Half NegativeInfinity => new Half(float.NegativeInfinity);
                        public static Half Zero => new Half(0f);
                        public static Half One => new Half(1f);
                        public static Half NegativeOne => new Half(-1f);
                        public static Half Pi => new Half(3.140625f);
                        public static Half E => new Half(2.71875f);
                        public static bool IsNaN(Half value) => double.IsNaN(value._v);
                        public static bool IsInfinity(Half value) => double.IsInfinity(value._v);
                        public static bool IsFinite(Half value) => double.IsFinite(value._v);
                        public static bool IsNegative(Half value) => double.IsNegative(value._v);
                        public static bool IsPositiveInfinity(Half value) => value._v == float.PositiveInfinity;
                        public static bool IsNegativeInfinity(Half value) => value._v == float.NegativeInfinity;
                        public static Half operator +(Half left, Half right) => Of(left._v + right._v);
                        public static Half operator -(Half left, Half right) => Of(left._v - right._v);
                        public static Half operator *(Half left, Half right) => Of(left._v * right._v);
                        public static Half operator /(Half left, Half right) => Of(left._v / right._v);
                        public static Half operator %(Half left, Half right) => Of(left._v % right._v);
                        public static Half operator -(Half value) => new Half(-value._v);
                        public static Half operator +(Half value) => value;
                        public static Half operator ++(Half value) => Of(value._v + 1f);
                        public static Half operator --(Half value) => Of(value._v - 1f);
                        public static bool operator ==(Half left, Half right) => left._v == right._v;
                        public static bool operator !=(Half left, Half right) => left._v != right._v;
                        public static bool operator <(Half left, Half right) => left._v < right._v;
                        public static bool operator >(Half left, Half right) => left._v > right._v;
                        public static bool operator <=(Half left, Half right) => left._v <= right._v;
                        public static bool operator >=(Half left, Half right) => left._v >= right._v;
                        public static Half Abs(Half value) => new Half(Math.Abs(value._v));
                        public static Half Sqrt(Half x) => Of((float)Math.Sqrt(x._v));
                        public static Half Floor(Half x) => new Half((float)Math.Floor(x._v));
                        public static Half Ceiling(Half x) => new Half((float)Math.Ceiling(x._v));
                        public static Half Truncate(Half x) => new Half((float)Math.Truncate(x._v));
                        public static Half Round(Half x) => new Half((float)Math.Round((double)x._v));
                        public static Half Max(Half x, Half y) => new Half(Math.Max(x._v, y._v));
                        public static Half Min(Half x, Half y) => new Half(Math.Min(x._v, y._v));
                        public static int Sign(Half value) => Math.Sign(value._v);
                        public int CompareTo(Half other) => _v.CompareTo(other._v);
                        int IComparable.CompareTo(object? obj) => throw new NotSupportedException();
                        // (Its 16 bits.)
                        public override int GetHashCode()
                        {
                            if (double.IsNaN(_v)) return 0x7c00;
                            var a = Math.Abs(_v); var sign = _v < 0 ? 0x8000 : 0; var e = 0;
                            if (a == 0) return 0;
                            if (double.IsInfinity(a)) return sign + 0x7c00;
                            while (a >= 2) { a /= 2; e++; }
                            while (a < 1 && e > -14) { a *= 2; e--; }
                            return sign + (a < 1 ? (int)(a * 1024) : (e + 15) * 1024 + (int)(a * 1024) - 1024);
                        }
                        public bool Equals(Half other) => _v == other._v || double.IsNaN(_v) && double.IsNaN(other._v);
                        public static explicit operator Half(double value) => Of(value);
                        public static explicit operator Half(float value) => Of(value);
                        public static explicit operator Half(int value) => Of((float)value);
                        public static explicit operator Half(long value) => Of((float)value);
                        public static explicit operator Half(decimal value) => Of((float)value);
                        public static implicit operator Half(byte value) => Of(value);
                        public static implicit operator Half(sbyte value) => Of(value);
                        public static explicit operator Half(short value) => Of(value);
                        public static explicit operator Half(char value) => Of((float)(int)value);
                        public static explicit operator Half(ushort value) => Of(value);
                        public static explicit operator Half(uint value) => Of((float)value);
                        public static implicit operator float(Half value) => value._v;
                        public static implicit operator double(Half value) => value._v;
                        public static explicit operator int(Half value) => (int)value._v;
                        public static explicit operator checked int(Half value) => checked((int)value._v);
                        public static explicit operator checked long(Half value) => checked((long)value._v);
                        public static explicit operator checked byte(Half value) => checked((byte)value._v);
                        public static explicit operator checked sbyte(Half value) => checked((sbyte)value._v);
                        public static explicit operator checked short(Half value) => checked((short)value._v);
                        public static explicit operator checked ushort(Half value) => checked((ushort)value._v);
                        public static explicit operator checked uint(Half value) => checked((uint)value._v);
                        public static explicit operator checked ulong(Half value) => checked((ulong)value._v);
                        public static explicit operator checked char(Half value) => checked((char)value._v);
                        public static explicit operator long(Half value) => (long)value._v;
                        public static explicit operator byte(Half value) => (byte)value._v;
                        public static explicit operator sbyte(Half value) => (sbyte)value._v;
                        public static explicit operator short(Half value) => (short)value._v;
                        public static explicit operator ushort(Half value) => (ushort)value._v;
                        public static explicit operator uint(Half value) => (uint)value._v;
                        public static explicit operator ulong(Half value) => (ulong)value._v;
                        public static explicit operator char(Half value) => (char)value._v;
                        public static explicit operator decimal(Half value) => (decimal)value._v;
                        [JsTemplate("Number({0})")] private static double Read(string text) => throw null!;
                        [JsTemplate("{0}.toExponential(40)")] private static string Exact(double value) => throw null!;
                        [JsTemplate("$nf({0}, {1}, {2}, {3} ?? false, \"d\")")] private static string Standard(double value, string kind, int digits, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$ng({0}, {1}, {2}, {3} ?? false, \"d\")")] private static string General(double value, int digits, string e, IFormatProvider? provider) => throw null!;
                        [JsTemplate("$custom({0}, {1}, {2} ?? false, \"d\")")] private static string Custom(double value, string format, IFormatProvider? provider) => throw null!;
                        private double Shortest()
                        {
                            if (_v == 0 || !double.IsFinite(_v)) return _v;
                            var exact = Exact(Math.Abs((double)_v)); var at = exact.IndexOf('e');
                            var digits = exact.Substring(0, 1) + exact.Substring(2, at - 2);
                            // (The digits cut there, or one more: the one that is this number again; the nearer of two, at the middle the even one.)
                            for (var n = 1; ; n++)
                            {
                                var kept = double.Parse(digits.Substring(0, n), System.Globalization.CultureInfo.InvariantCulture); var power = "e" + (int.Parse(exact.Substring(at + 1), System.Globalization.CultureInfo.InvariantCulture) - n + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                                double down = Read(kept + power), up = Read((kept + 1) + power);
                                bool low = Of(down)._v == Math.Abs(_v), high = Of(up)._v == Math.Abs(_v);
                                if (!low && !high) continue;
                                if (low && high) { var rest = digits.Substring(n).TrimEnd('0'); high = string.CompareOrdinal(rest, "5") > 0 || rest == "5" && kept % 2 != 0; }
                                return (_v < 0 ? -1 : 1) * (high ? up : down);
                            }
                        }
                        public static Half Parse(string s) => Of(double.Parse(s));
                        public static bool TryParse(string? s, out Half result) { var ok = double.TryParse(s, out var made); result = Of(made); return ok; }
                        public override string ToString() => Shortest().ToString();
                        public string ToString(IFormatProvider? provider) => Shortest().ToString(provider);
                        public string ToString(string? format) => ToString(format, null);
                        public string ToString(string? format, IFormatProvider? provider)
                        {
                            if (string.IsNullOrEmpty(format)) return Shortest().ToString(provider);
                            var kind = char.ToUpperInvariant(format[0]); var size = 0;
                            if (!(kind >= 'A' && kind <= 'Z')) return Custom(_v == 0 || !double.IsFinite(_v) ? _v : Read(Standard(_v, "E", 4, System.Globalization.CultureInfo.InvariantCulture)), format, provider);
                            for (var i = 1; i < format.Length; i++) { if (format[i] < '0' || format[i] > '9') return Custom(_v == 0 || !double.IsFinite(_v) ? _v : Read(Standard(_v, "E", 4, System.Globalization.CultureInfo.InvariantCulture)), format, provider); size = size * 10 + (format[i] - '0'); }
                            if (kind == 'R' || kind == 'G' && size == 0) return format[0] == 'r' || format[0] == 'g' ? Shortest().ToString("g", provider) : Shortest().ToString(provider);
                            if (kind == 'G') return General(_v, size, format[0] == 'g' ? "e" : "E", provider);
                            if (kind == 'N' || kind == 'F' || kind == 'P') return Standard(_v, kind.ToString(), format.Length > 1 ? size : -1, provider);
                            if (kind == 'E') return Standard(_v, format[0].ToString(), format.Length > 1 ? size : -1, provider);
                            if (kind == 'C') throw new NotSupportedException("A browser's language doesn't say its currency, which .NET's C writes; write the symbol yourself.");
                            throw new FormatException("Format specifier was invalid.");
                        }
                    }
                }
                """),
        };
    }
}
