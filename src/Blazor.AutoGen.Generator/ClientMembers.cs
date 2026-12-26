using System.Collections.Generic;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// Members of framework types that aren't among the translator's templates, written here in C#: a class for each type, whose static
    /// methods have the member's name and parameters (an instance member's object first; a property's getter by the property's
    /// name). Like ClientFramework's types they are added only to a compilation whose code asks for one, and each method is
    /// written out only where it's called. One whose work is the browser's has a [JsTemplate].
    /// </summary>
    internal static class ClientMembers
    {
        internal const string Namespace = "Blazor.AutoGen.StandIns";

        internal const string JsonAsked = "is read from JSON with code of .NET's";

        internal static readonly Dictionary<string, (string[] Asked, string Code)> Types = new(System.StringComparer.Ordinal)
        {
            ["Convert"] = (new[] { "'System.Convert.To" }, """
                public static class System_Convert
                {
                    public static sbyte ToSByte(object? value) => Number(value) switch { null => (sbyte)0, int v => Convert.ToSByte(v), double v => Convert.ToSByte(v), decimal v => Convert.ToSByte(v), long v => Convert.ToSByte(v), string v => Convert.ToSByte(v), bool v => Convert.ToSByte(v), float v => Convert.ToSByte(v), uint v => Convert.ToSByte(v), ulong v => Convert.ToSByte(v), short v => Convert.ToSByte(v), ushort v => Convert.ToSByte(v), byte v => Convert.ToSByte(v), sbyte v => Convert.ToSByte(v), char v => Convert.ToSByte(v), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'SByte'."), _ => throw NotConvertible(value) };
                    public static byte ToByte(object? value) => Number(value) switch { null => (byte)0, int v => Convert.ToByte(v), double v => Convert.ToByte(v), decimal v => Convert.ToByte(v), long v => Convert.ToByte(v), string v => Convert.ToByte(v), bool v => Convert.ToByte(v), float v => Convert.ToByte(v), uint v => Convert.ToByte(v), ulong v => Convert.ToByte(v), short v => Convert.ToByte(v), ushort v => Convert.ToByte(v), byte v => Convert.ToByte(v), sbyte v => Convert.ToByte(v), char v => Convert.ToByte(v), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'Byte'."), _ => throw NotConvertible(value) };
                    public static short ToInt16(object? value) => Number(value) switch { null => (short)0, int v => Convert.ToInt16(v), double v => Convert.ToInt16(v), decimal v => Convert.ToInt16(v), long v => Convert.ToInt16(v), string v => Convert.ToInt16(v), bool v => Convert.ToInt16(v), float v => Convert.ToInt16(v), uint v => Convert.ToInt16(v), ulong v => Convert.ToInt16(v), short v => Convert.ToInt16(v), ushort v => Convert.ToInt16(v), byte v => Convert.ToInt16(v), sbyte v => Convert.ToInt16(v), char v => Convert.ToInt16(v), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'Int16'."), _ => throw NotConvertible(value) };
                    public static ushort ToUInt16(object? value) => Number(value) switch { null => (ushort)0, int v => Convert.ToUInt16(v), double v => Convert.ToUInt16(v), decimal v => Convert.ToUInt16(v), long v => Convert.ToUInt16(v), string v => Convert.ToUInt16(v), bool v => Convert.ToUInt16(v), float v => Convert.ToUInt16(v), uint v => Convert.ToUInt16(v), ulong v => Convert.ToUInt16(v), short v => Convert.ToUInt16(v), ushort v => Convert.ToUInt16(v), byte v => Convert.ToUInt16(v), sbyte v => Convert.ToUInt16(v), char v => Convert.ToUInt16(v), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'UInt16'."), _ => throw NotConvertible(value) };
                    public static int ToInt32(object? value) => Number(value) switch { null => 0, int v => Convert.ToInt32(v), double v => Convert.ToInt32(v), decimal v => Convert.ToInt32(v), long v => Convert.ToInt32(v), string v => Convert.ToInt32(v), bool v => Convert.ToInt32(v), float v => Convert.ToInt32(v), uint v => Convert.ToInt32(v), ulong v => Convert.ToInt32(v), short v => Convert.ToInt32(v), ushort v => Convert.ToInt32(v), byte v => Convert.ToInt32(v), sbyte v => Convert.ToInt32(v), char v => Convert.ToInt32(v), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'Int32'."), _ => throw NotConvertible(value) };
                    public static uint ToUInt32(object? value) => Number(value) switch { null => 0u, int v => Convert.ToUInt32(v), double v => Convert.ToUInt32(v), decimal v => Convert.ToUInt32(v), long v => Convert.ToUInt32(v), string v => Convert.ToUInt32(v), bool v => Convert.ToUInt32(v), float v => Convert.ToUInt32(v), uint v => Convert.ToUInt32(v), ulong v => Convert.ToUInt32(v), short v => Convert.ToUInt32(v), ushort v => Convert.ToUInt32(v), byte v => Convert.ToUInt32(v), sbyte v => Convert.ToUInt32(v), char v => Convert.ToUInt32(v), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'UInt32'."), _ => throw NotConvertible(value) };
                    public static long ToInt64(object? value) => Number(value) switch { null => 0L, int v => Convert.ToInt64(v), double v => Convert.ToInt64(v), decimal v => Convert.ToInt64(v), long v => Convert.ToInt64(v), string v => Convert.ToInt64(v), bool v => Convert.ToInt64(v), float v => Convert.ToInt64(v), uint v => Convert.ToInt64(v), ulong v => Convert.ToInt64(v), short v => Convert.ToInt64(v), ushort v => Convert.ToInt64(v), byte v => Convert.ToInt64(v), sbyte v => Convert.ToInt64(v), char v => Convert.ToInt64(v), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'Int64'."), _ => throw NotConvertible(value) };
                    public static ulong ToUInt64(object? value) => Number(value) switch { null => 0UL, int v => Convert.ToUInt64(v), double v => Convert.ToUInt64(v), decimal v => Convert.ToUInt64(v), long v => Convert.ToUInt64(v), string v => Convert.ToUInt64(v), bool v => Convert.ToUInt64(v), float v => Convert.ToUInt64(v), uint v => Convert.ToUInt64(v), ulong v => Convert.ToUInt64(v), short v => Convert.ToUInt64(v), ushort v => Convert.ToUInt64(v), byte v => Convert.ToUInt64(v), sbyte v => Convert.ToUInt64(v), char v => Convert.ToUInt64(v), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'UInt64'."), _ => throw NotConvertible(value) };
                    public static float ToSingle(object? value) => Number(value) switch { null => 0f, int v => Convert.ToSingle(v), double v => Convert.ToSingle(v), decimal v => Convert.ToSingle(v), long v => Convert.ToSingle(v), string => throw new NotSupportedException("In the browser a text isn't read as a float; use Convert.ToDouble."), bool v => Convert.ToSingle(v), float v => Convert.ToSingle(v), uint v => Convert.ToSingle(v), ulong v => Convert.ToSingle(v), short v => Convert.ToSingle(v), ushort v => Convert.ToSingle(v), byte v => Convert.ToSingle(v), sbyte v => Convert.ToSingle(v), char => throw new InvalidCastException("Invalid cast from 'Char' to 'Single'."), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'Single'."), _ => throw NotConvertible(value) };
                    public static double ToDouble(object? value) => Number(value) switch { null => 0d, int v => Convert.ToDouble(v), double v => Convert.ToDouble(v), decimal v => Convert.ToDouble(v), long v => Convert.ToDouble(v), string v => Convert.ToDouble(v), bool v => Convert.ToDouble(v), float v => Convert.ToDouble(v), uint v => Convert.ToDouble(v), ulong v => Convert.ToDouble(v), short v => Convert.ToDouble(v), ushort v => Convert.ToDouble(v), byte v => Convert.ToDouble(v), sbyte v => Convert.ToDouble(v), char => throw new InvalidCastException("Invalid cast from 'Char' to 'Double'."), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'Double'."), _ => throw NotConvertible(value) };
                    public static decimal ToDecimal(object? value) => Number(value) switch { null => 0m, int v => Convert.ToDecimal(v), double v => Convert.ToDecimal(v), decimal v => Convert.ToDecimal(v), long v => Convert.ToDecimal(v), string v => Convert.ToDecimal(v), bool v => Convert.ToDecimal(v), float v => Convert.ToDecimal(v), uint v => Convert.ToDecimal(v), ulong v => Convert.ToDecimal(v), short v => Convert.ToDecimal(v), ushort v => Convert.ToDecimal(v), byte v => Convert.ToDecimal(v), sbyte v => Convert.ToDecimal(v), char => throw new InvalidCastException("Invalid cast from 'Char' to 'Decimal'."), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'Decimal'."), _ => throw NotConvertible(value) };
                    public static bool ToBoolean(object? value) => Number(value) switch { null => false, int v => Convert.ToBoolean(v), double v => Convert.ToBoolean(v), decimal v => Convert.ToBoolean(v), long v => Convert.ToBoolean(v), string v => Convert.ToBoolean(v), bool v => Convert.ToBoolean(v), float v => Convert.ToBoolean(v), uint v => Convert.ToBoolean(v), ulong v => Convert.ToBoolean(v), short v => Convert.ToBoolean(v), ushort v => Convert.ToBoolean(v), byte v => Convert.ToBoolean(v), sbyte v => Convert.ToBoolean(v), char => throw new InvalidCastException("Invalid cast from 'Char' to 'Boolean'."), DateTime => throw new InvalidCastException("Invalid cast from 'DateTime' to 'Boolean'."), _ => throw NotConvertible(value) };
                    private static Exception NotConvertible(object value) => new InvalidCastException("Unable to cast object of type '" + TypeName(value) + "' to type 'System.IConvertible'.");
                    [JsTemplate("(($o) => { const $t = $clr($o); if (!$t || $t[0] === \"\\u0001\") throw $untold(\"its type\"); return $inmost($t); })({0})")] private static string TypeName(object value) => throw null!;
                    // (An enum as the number it is.)
                    [JsTemplate("(($o) => $o != null && $o.u && $o.u !== $o[$ty] ? $box($o.u, $o[$bv]) : $o)({0})")] private static object? Number(object? value) => throw null!;
                    public static int ToInt32(object? value, IFormatProvider? provider) => value is string v ? int.Parse(v, provider) : ToInt32(value);
                    public static long ToInt64(object? value, IFormatProvider? provider) => value is string v ? long.Parse(v, provider) : ToInt64(value);
                    public static double ToDouble(object? value, IFormatProvider? provider) => value is string v ? double.Parse(v, provider) : ToDouble(value);
                    public static decimal ToDecimal(object? value, IFormatProvider? provider) => value is string v ? decimal.Parse(v, provider) : ToDecimal(value);
                    public static float ToSingle(object? value, IFormatProvider? provider) => ToSingle(value);
                    public static string ToString(DateTime value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(int value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(uint value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(long value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(ulong value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(short value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(ushort value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(byte value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(sbyte value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(float value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(double value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(decimal value, IFormatProvider? provider) => value.ToString(provider);
                    public static string ToString(bool value, IFormatProvider? provider) => value ? "True" : "False";
                    public static string ToString(char value, IFormatProvider? provider) => value.ToString();
                    public static string? ToString(string? value, IFormatProvider? provider) => value;
                    public static string? ToString(object? value) => value == null ? "" : value.ToString();
                    public static string? ToString(object? value, IFormatProvider? provider) => value switch { null => "", string v => v, int v => v.ToString(provider), double v => v.ToString(provider), decimal v => v.ToString(provider), long v => v.ToString(provider), float v => v.ToString(provider), uint v => v.ToString(provider), ulong v => v.ToString(provider), short v => v.ToString(provider), ushort v => v.ToString(provider), byte v => v.ToString(provider), sbyte v => v.ToString(provider), DateTime v => v.ToString(provider), DateTimeOffset v => v.ToString(provider), DateOnly v => v.ToString(provider), TimeOnly v => v.ToString(provider), _ => value.ToString() };
                    public static sbyte ToSByte(sbyte value) { return (sbyte)value; }
                    public static sbyte ToSByte(byte value) { if (value > sbyte.MaxValue) throw new OverflowException("Value was either too large or too small for a signed byte."); return (sbyte)value; }
                    public static sbyte ToSByte(short value) { if (value < sbyte.MinValue || value > sbyte.MaxValue) throw new OverflowException("Value was either too large or too small for a signed byte."); return (sbyte)value; }
                    public static sbyte ToSByte(ushort value) { if (value > sbyte.MaxValue) throw new OverflowException("Value was either too large or too small for a signed byte."); return (sbyte)value; }
                    public static sbyte ToSByte(int value) { if (value < sbyte.MinValue || value > sbyte.MaxValue) throw new OverflowException("Value was either too large or too small for a signed byte."); return (sbyte)value; }
                    public static sbyte ToSByte(uint value) { if (value > sbyte.MaxValue) throw new OverflowException("Value was either too large or too small for a signed byte."); return (sbyte)value; }
                    public static sbyte ToSByte(long value) { if (value < sbyte.MinValue || value > sbyte.MaxValue) throw new OverflowException("Value was either too large or too small for a signed byte."); return (sbyte)value; }
                    public static sbyte ToSByte(ulong value) { if (value > (ulong)sbyte.MaxValue) throw new OverflowException("Value was either too large or too small for a signed byte."); return (sbyte)value; }
                    public static sbyte ToSByte(bool value) => (sbyte)(value ? 1 : 0);
                    public static sbyte ToSByte(char value) { if (value > sbyte.MaxValue) throw new OverflowException("Value was either too large or too small for a signed byte."); return (sbyte)value; }
                    public static sbyte ToSByte(decimal value) => (sbyte)Math.Round(value);
                    public static sbyte ToSByte(float value) => ToSByte((double)value);
                    public static sbyte ToSByte(double value) => ToSByte(ToInt32(value));
                    public static sbyte ToSByte(string? value) => value == null ? (sbyte)0 : sbyte.Parse(value);
                    public static byte ToByte(sbyte value) { if (value < 0) throw new OverflowException("Value was either too large or too small for an unsigned byte."); return (byte)value; }
                    public static byte ToByte(byte value) { return (byte)value; }
                    public static byte ToByte(short value) { if (value < 0 || value > byte.MaxValue) throw new OverflowException("Value was either too large or too small for an unsigned byte."); return (byte)value; }
                    public static byte ToByte(ushort value) { if (value > byte.MaxValue) throw new OverflowException("Value was either too large or too small for an unsigned byte."); return (byte)value; }
                    public static byte ToByte(int value) { if (value < 0 || value > byte.MaxValue) throw new OverflowException("Value was either too large or too small for an unsigned byte."); return (byte)value; }
                    public static byte ToByte(uint value) { if (value > byte.MaxValue) throw new OverflowException("Value was either too large or too small for an unsigned byte."); return (byte)value; }
                    public static byte ToByte(long value) { if (value < 0 || value > byte.MaxValue) throw new OverflowException("Value was either too large or too small for an unsigned byte."); return (byte)value; }
                    public static byte ToByte(ulong value) { if (value > (ulong)byte.MaxValue) throw new OverflowException("Value was either too large or too small for an unsigned byte."); return (byte)value; }
                    public static byte ToByte(bool value) => (byte)(value ? 1 : 0);
                    public static byte ToByte(char value) { if (value > byte.MaxValue) throw new OverflowException("Value was either too large or too small for an unsigned byte."); return (byte)value; }
                    public static byte ToByte(decimal value) => (byte)Math.Round(value);
                    public static byte ToByte(float value) => ToByte((double)value);
                    public static byte ToByte(double value) => ToByte(ToInt32(value));
                    public static byte ToByte(string? value) => value == null ? (byte)0 : byte.Parse(value);
                    public static short ToInt16(sbyte value) { return (short)value; }
                    public static short ToInt16(byte value) { return (short)value; }
                    public static short ToInt16(short value) { return (short)value; }
                    public static short ToInt16(ushort value) { if (value > short.MaxValue) throw new OverflowException("Value was either too large or too small for an Int16."); return (short)value; }
                    public static short ToInt16(int value) { if (value < short.MinValue || value > short.MaxValue) throw new OverflowException("Value was either too large or too small for an Int16."); return (short)value; }
                    public static short ToInt16(uint value) { if (value > short.MaxValue) throw new OverflowException("Value was either too large or too small for an Int16."); return (short)value; }
                    public static short ToInt16(long value) { if (value < short.MinValue || value > short.MaxValue) throw new OverflowException("Value was either too large or too small for an Int16."); return (short)value; }
                    public static short ToInt16(ulong value) { if (value > (ulong)short.MaxValue) throw new OverflowException("Value was either too large or too small for an Int16."); return (short)value; }
                    public static short ToInt16(bool value) => (short)(value ? 1 : 0);
                    public static short ToInt16(char value) { if (value > short.MaxValue) throw new OverflowException("Value was either too large or too small for an Int16."); return (short)value; }
                    public static short ToInt16(decimal value) => (short)Math.Round(value);
                    public static short ToInt16(float value) => ToInt16((double)value);
                    public static short ToInt16(double value) => ToInt16(ToInt32(value));
                    public static short ToInt16(string? value) => value == null ? (short)0 : short.Parse(value);
                    public static ushort ToUInt16(sbyte value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a UInt16."); return (ushort)value; }
                    public static ushort ToUInt16(byte value) { return (ushort)value; }
                    public static ushort ToUInt16(short value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a UInt16."); return (ushort)value; }
                    public static ushort ToUInt16(ushort value) { return (ushort)value; }
                    public static ushort ToUInt16(int value) { if (value < 0 || value > ushort.MaxValue) throw new OverflowException("Value was either too large or too small for a UInt16."); return (ushort)value; }
                    public static ushort ToUInt16(uint value) { if (value > ushort.MaxValue) throw new OverflowException("Value was either too large or too small for a UInt16."); return (ushort)value; }
                    public static ushort ToUInt16(long value) { if (value < 0 || value > ushort.MaxValue) throw new OverflowException("Value was either too large or too small for a UInt16."); return (ushort)value; }
                    public static ushort ToUInt16(ulong value) { if (value > (ulong)ushort.MaxValue) throw new OverflowException("Value was either too large or too small for a UInt16."); return (ushort)value; }
                    public static ushort ToUInt16(bool value) => (ushort)(value ? 1 : 0);
                    public static ushort ToUInt16(char value) { return (ushort)value; }
                    public static ushort ToUInt16(decimal value) => (ushort)Math.Round(value);
                    public static ushort ToUInt16(float value) => ToUInt16((double)value);
                    public static ushort ToUInt16(double value) => ToUInt16(ToInt32(value));
                    public static ushort ToUInt16(string? value) => value == null ? (ushort)0 : ushort.Parse(value);
                    public static int ToInt32(sbyte value) { return (int)value; }
                    public static int ToInt32(byte value) { return (int)value; }
                    public static int ToInt32(short value) { return (int)value; }
                    public static int ToInt32(ushort value) { return (int)value; }
                    public static int ToInt32(int value) { return (int)value; }
                    public static int ToInt32(uint value) { if (value > int.MaxValue) throw new OverflowException("Value was either too large or too small for an Int32."); return (int)value; }
                    public static int ToInt32(long value) { if (value < int.MinValue || value > int.MaxValue) throw new OverflowException("Value was either too large or too small for an Int32."); return (int)value; }
                    public static int ToInt32(ulong value) { if (value > (ulong)int.MaxValue) throw new OverflowException("Value was either too large or too small for an Int32."); return (int)value; }
                    public static int ToInt32(bool value) => (int)(value ? 1 : 0);
                    public static int ToInt32(char value) { return (int)value; }
                    public static int ToInt32(decimal value) => (int)Math.Round(value);
                    public static int ToInt32(float value) => ToInt32((double)value);
                    public static int ToInt32(double value) { if (!(value >= -2147483648.5 && value < 2147483647.5)) throw new OverflowException("Value was either too large or too small for an Int32."); return (int)Math.Round(value); }
                    public static int ToInt32(string? value) => value == null ? (int)0 : int.Parse(value);
                    public static uint ToUInt32(sbyte value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a UInt32."); return (uint)value; }
                    public static uint ToUInt32(byte value) { return (uint)value; }
                    public static uint ToUInt32(short value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a UInt32."); return (uint)value; }
                    public static uint ToUInt32(ushort value) { return (uint)value; }
                    public static uint ToUInt32(int value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a UInt32."); return (uint)value; }
                    public static uint ToUInt32(uint value) { return (uint)value; }
                    public static uint ToUInt32(long value) { if (value < 0 || value > uint.MaxValue) throw new OverflowException("Value was either too large or too small for a UInt32."); return (uint)value; }
                    public static uint ToUInt32(ulong value) { if (value > (ulong)uint.MaxValue) throw new OverflowException("Value was either too large or too small for a UInt32."); return (uint)value; }
                    public static uint ToUInt32(bool value) => (uint)(value ? 1 : 0);
                    public static uint ToUInt32(char value) { return (uint)value; }
                    public static uint ToUInt32(decimal value) => (uint)Math.Round(value);
                    public static uint ToUInt32(float value) => ToUInt32((double)value);
                    public static uint ToUInt32(double value) { if (!(value >= -0.5 && value < 4294967295.5)) throw new OverflowException("Value was either too large or too small for a UInt32."); return (uint)Math.Round(value); }
                    public static uint ToUInt32(string? value) => value == null ? (uint)0 : uint.Parse(value);
                    public static long ToInt64(sbyte value) { return (long)value; }
                    public static long ToInt64(byte value) { return (long)value; }
                    public static long ToInt64(short value) { return (long)value; }
                    public static long ToInt64(ushort value) { return (long)value; }
                    public static long ToInt64(int value) { return (long)value; }
                    public static long ToInt64(uint value) { return (long)value; }
                    public static long ToInt64(long value) { return (long)value; }
                    public static long ToInt64(ulong value) { if (value > (ulong)long.MaxValue) throw new OverflowException("Value was either too large or too small for an Int64."); return (long)value; }
                    public static long ToInt64(bool value) => (long)(value ? 1 : 0);
                    public static long ToInt64(char value) { return (long)value; }
                    public static long ToInt64(decimal value) => (long)Math.Round(value);
                    public static long ToInt64(float value) => ToInt64((double)value);
                    public static long ToInt64(double value) => checked((long)Math.Round(value));
                    public static long ToInt64(string? value) => value == null ? (long)0 : long.Parse(value);
                    public static ulong ToUInt64(sbyte value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a UInt64."); return (ulong)value; }
                    public static ulong ToUInt64(byte value) { return (ulong)value; }
                    public static ulong ToUInt64(short value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a UInt64."); return (ulong)value; }
                    public static ulong ToUInt64(ushort value) { return (ulong)value; }
                    public static ulong ToUInt64(int value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a UInt64."); return (ulong)value; }
                    public static ulong ToUInt64(uint value) { return (ulong)value; }
                    public static ulong ToUInt64(long value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a UInt64."); return (ulong)value; }
                    public static ulong ToUInt64(ulong value) { return (ulong)value; }
                    public static ulong ToUInt64(bool value) => (ulong)(value ? 1 : 0);
                    public static ulong ToUInt64(char value) { return (ulong)value; }
                    public static ulong ToUInt64(decimal value) => (ulong)Math.Round(value);
                    public static ulong ToUInt64(float value) => ToUInt64((double)value);
                    public static ulong ToUInt64(double value) => checked((ulong)Math.Round(value));
                    public static ulong ToUInt64(string? value) => value == null ? (ulong)0 : ulong.Parse(value);
                    public static double ToDouble(sbyte value) => (double)value;
                    public static double ToDouble(byte value) => (double)value;
                    public static double ToDouble(short value) => (double)value;
                    public static double ToDouble(ushort value) => (double)value;
                    public static double ToDouble(int value) => (double)value;
                    public static double ToDouble(uint value) => (double)value;
                    public static double ToDouble(long value) => (double)value;
                    public static double ToDouble(ulong value) => (double)value;
                    public static double ToDouble(float value) => (double)value;
                    public static double ToDouble(double value) => (double)value;
                    public static double ToDouble(decimal value) => (double)value;
                    public static double ToDouble(bool value) => value ? 1 : 0;
                    public static double ToDouble(string? value) => value == null ? 0 : double.Parse(value);
                    public static float ToSingle(sbyte value) => (float)value;
                    public static float ToSingle(byte value) => (float)value;
                    public static float ToSingle(short value) => (float)value;
                    public static float ToSingle(ushort value) => (float)value;
                    public static float ToSingle(int value) => (float)value;
                    public static float ToSingle(uint value) => (float)value;
                    public static float ToSingle(long value) => (float)value;
                    public static float ToSingle(ulong value) => (float)value;
                    public static float ToSingle(float value) => (float)value;
                    public static float ToSingle(double value) => (float)value;
                    public static float ToSingle(decimal value) => (float)value;
                    public static float ToSingle(bool value) => value ? 1 : 0;
                    public static decimal ToDecimal(sbyte value) => (decimal)value;
                    public static decimal ToDecimal(byte value) => (decimal)value;
                    public static decimal ToDecimal(short value) => (decimal)value;
                    public static decimal ToDecimal(ushort value) => (decimal)value;
                    public static decimal ToDecimal(int value) => (decimal)value;
                    public static decimal ToDecimal(uint value) => (decimal)value;
                    public static decimal ToDecimal(long value) => (decimal)value;
                    public static decimal ToDecimal(ulong value) => (decimal)value;
                    public static decimal ToDecimal(float value) => (decimal)value;
                    public static decimal ToDecimal(double value) => (decimal)value;
                    public static decimal ToDecimal(decimal value) => (decimal)value;
                    public static decimal ToDecimal(bool value) => value ? 1 : 0;
                    public static decimal ToDecimal(string? value) => value == null ? 0 : decimal.Parse(value);
                    public static bool ToBoolean(sbyte value) => value != 0;
                    public static bool ToBoolean(byte value) => value != 0;
                    public static bool ToBoolean(short value) => value != 0;
                    public static bool ToBoolean(ushort value) => value != 0;
                    public static bool ToBoolean(int value) => value != 0;
                    public static bool ToBoolean(uint value) => value != 0;
                    public static bool ToBoolean(long value) => value != 0;
                    public static bool ToBoolean(ulong value) => value != 0;
                    public static bool ToBoolean(float value) => value != 0;
                    public static bool ToBoolean(double value) => value != 0;
                    public static bool ToBoolean(decimal value) => value != 0;
                    public static bool ToBoolean(bool value) => value;
                    public static bool ToBoolean(string? value) => value != null && bool.Parse(value);
                    public static char ToChar(sbyte value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a character."); return (char)value; }
                    public static char ToChar(byte value) { return (char)value; }
                    public static char ToChar(short value) { if (value < 0) throw new OverflowException("Value was either too large or too small for a character."); return (char)value; }
                    public static char ToChar(ushort value) { return (char)value; }
                    public static char ToChar(int value) { if (value < 0 || value > char.MaxValue) throw new OverflowException("Value was either too large or too small for a character."); return (char)value; }
                    public static char ToChar(uint value) { if (value > char.MaxValue) throw new OverflowException("Value was either too large or too small for a character."); return (char)value; }
                    public static char ToChar(long value) { if (value < 0 || value > char.MaxValue) throw new OverflowException("Value was either too large or too small for a character."); return (char)value; }
                    public static char ToChar(ulong value) { if (value > char.MaxValue) throw new OverflowException("Value was either too large or too small for a character."); return (char)value; }
                    public static char ToChar(char value) => value;
                    public static char ToChar(string value) { ArgumentNullException.ThrowIfNull(value); if (value.Length != 1) throw new FormatException("String must be exactly one character long."); return value[0]; }
                    public static string ToString(byte value, int toBase) => Convert.ToString((int)value, toBase);
                    public static string ToString(short value, int toBase) => toBase == 10 ? value.ToString(System.Globalization.CultureInfo.InvariantCulture) : Convert.ToString((int)(ushort)value, toBase);
                    public static string ToString(long value, int toBase)
                    {
                        if (toBase != 2 && toBase != 8 && toBase != 10 && toBase != 16) throw new ArgumentException("Invalid Base.");
                        if (toBase == 10) return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        if (value == 0) return "0";
                        var rest = (ulong)value; var by = (ulong)toBase; var text = "";
                        while (rest != 0) { text = "0123456789abcdef"[(int)(rest % by)] + text; rest /= by; }
                        return text;
                    }
                    public static ulong Digits(string? value, int fromBase, ulong most, string type)
                    {
                        if (fromBase != 2 && fromBase != 8 && fromBase != 10 && fromBase != 16) throw new ArgumentException("Invalid Base.");
                        if (value == null) return 0;
                        if (value.Length == 0) throw new ArgumentOutOfRangeException("Index was out of range. Must be non-negative and less than the size of the collection.");
                        if (value[0] == '-' && fromBase == 10) throw new OverflowException("The string was being parsed as an unsigned number and could not have a negative sign.");
                        if (value[0] == '-') throw new ArgumentException("String cannot contain a minus sign if the base is not 10.");
                        var at = value[0] == '+' ? 1 : 0;
                        if (fromBase == 16 && value.Length > at + 1 && value[at] == '0' && (value[at + 1] == 'x' || value[at + 1] == 'X')) at += 2;
                        var start = at; ulong total = 0; var limit = most / (ulong)fromBase;
                        for (; at < value.Length; at++)
                        {
                            var c = value[at];
                            var digit = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : 99;
                            if (digit >= fromBase) break;
                            if (total > limit || total == limit && (ulong)digit > most - limit * (ulong)fromBase) throw new OverflowException("Value was either too large or too small for " + type + ".");
                            total = total * (ulong)fromBase + (ulong)digit;
                        }
                        if (at == start) throw new FormatException("Could not find any recognizable digits.");
                        if (at < value.Length) throw new FormatException("Additional non-parsable characters are at the end of the string.");
                        return total;
                    }
                    public static long ToInt64(string? value, int fromBase) => fromBase == 10 ? value is { Length: > 1 } && value[0] == '-' ? value[1] == '+' || value[1] == '-' ? throw new FormatException("Could not find any recognizable digits.") : (long)(0 - Digits(value.Substring(1), 10, 9223372036854775808UL, "an Int64")) : value == "-" ? throw new FormatException("Could not find any recognizable digits.") : (long)Digits(value, 10, long.MaxValue, "an Int64") : (long)Digits(value, fromBase, ulong.MaxValue, "a UInt64");
                    public static ulong ToUInt64(string? value, int fromBase) => Digits(value, fromBase, ulong.MaxValue, "a UInt64");
                    public static uint ToUInt32(string? value, int fromBase) => (uint)Digits(value, fromBase, uint.MaxValue, "a UInt32");
                    public static short ToInt16(string? value, int fromBase) { var n = Convert.ToInt32(value, fromBase); if (fromBase != 10 && n >= 0 && n <= 65535) return (short)n; if (n < short.MinValue || n > short.MaxValue || fromBase != 10 && n < 0) throw new OverflowException("Value was either too large or too small for an Int16."); return (short)n; }
                    public static sbyte ToSByte(string? value, int fromBase) { var n = Convert.ToInt32(value, fromBase); if (fromBase != 10 && n >= 0 && n <= 255) return (sbyte)n; if (n < sbyte.MinValue || n > sbyte.MaxValue || fromBase != 10 && n < 0) throw new OverflowException("Value was either too large or too small for a signed byte."); return (sbyte)n; }
                    public static ushort ToUInt16(string? value, int fromBase) { var n = Convert.ToInt32(value, fromBase); if (fromBase == 10 && n < 0) throw new OverflowException("The string was being parsed as an unsigned number and could not have a negative sign."); if (n < 0 || n > 65535) throw new OverflowException("Value was either too large or too small for a UInt16."); return (ushort)n; }
                }
                """),
            ["Char"] = (new[] { "'char.", "CharUnicodeInfo.", "System.Globalization.TextInfo" }, """
                public static class System_Char
                {
                    [JsTemplate("(($c) => [\"Lu\", \"Ll\", \"Lt\", \"Lm\", \"Lo\", \"Mn\", \"Mc\", \"Me\", \"Nd\", \"Nl\", \"No\", \"Zs\", \"Zl\", \"Zp\", \"Cc\", \"Cf\", \"Cs\", \"Co\", \"Pc\", \"Pd\", \"Ps\", \"Pe\", \"Pi\", \"Pf\", \"Po\", \"Sm\", \"Sc\", \"Sk\", \"So\", \"Cn\"].findIndex($x => new RegExp(\"^\\\\p{\" + $x + \"}$\", \"u\").test($c)))({0})")] private static int Category(string point) => throw null!;
                    public static System.Globalization.UnicodeCategory GetUnicodeCategory(char c) => (System.Globalization.UnicodeCategory)Category(c.ToString());
                    public static System.Globalization.UnicodeCategory GetUnicodeCategory(string s, int index)
                    {
                        ArgumentNullException.ThrowIfNull(s);
                        if ((uint)index >= (uint)s.Length) throw new ArgumentOutOfRangeException(nameof(index), "Specified argument was out of the range of valid values.");
                        return (System.Globalization.UnicodeCategory)Category(char.IsHighSurrogate(s[index]) && index + 1 < s.Length && char.IsLowSurrogate(s[index + 1]) ? s.Substring(index, 2) : s[index].ToString());
                    }
                    [JsTemplate("String.fromCodePoint({0})")] private static string Text(int point) => throw null!;
                    public static string ConvertFromUtf32(int utf32)
                    {
                        if (utf32 < 0 || utf32 > 0x10ffff || utf32 >= 0xd800 && utf32 <= 0xdfff) throw new ArgumentOutOfRangeException(nameof(utf32), "A valid UTF32 value is between 0x000000 and 0x10ffff, inclusive, and should not include surrogate codepoint values (0x00d800 ~ 0x00dfff).");
                        return Text(utf32);
                    }
                    public static int ConvertToUtf32(char highSurrogate, char lowSurrogate)
                    {
                        if (highSurrogate < '\ud800' || highSurrogate > '\udbff') throw new ArgumentOutOfRangeException(nameof(highSurrogate), "A valid high surrogate character is between 0xd800 and 0xdbff, inclusive.");
                        if (lowSurrogate < '\udc00' || lowSurrogate > '\udfff') throw new ArgumentOutOfRangeException(nameof(lowSurrogate), "A valid low surrogate character is between 0xdc00 and 0xdfff, inclusive.");
                        return (highSurrogate - 0xd800) * 0x400 + (lowSurrogate - 0xdc00) + 0x10000;
                    }
                    public static int ConvertToUtf32(string s, int index)
                    {
                        ArgumentNullException.ThrowIfNull(s);
                        if (index < 0 || index >= s.Length) throw new ArgumentOutOfRangeException(nameof(index), "Index was out of range. Must be non-negative and less than the size of the collection.");
                        int c = s[index];
                        if (c < 0xd800 || c > 0xdfff) return c;
                        if (c > 0xdbff) throw new ArgumentException($"Found a low surrogate char without a preceding high surrogate at index: {index}. The input may not be in this encoding, or may not contain valid Unicode (UTF-16) characters.", nameof(s));
                        if (index + 1 < s.Length && s[index + 1] >= '\udc00' && s[index + 1] <= '\udfff') return (c - 0xd800) * 0x400 + (s[index + 1] - 0xdc00) + 0x10000;
                        throw new ArgumentException($"Found a high surrogate char without a following low surrogate at index: {index}. The input may not be in this encoding, or may not contain valid Unicode (UTF-16) characters.", nameof(s));
                    }
                }
                public static class System_Globalization_CharUnicodeInfo
                {
                    public static System.Globalization.UnicodeCategory GetUnicodeCategory(char ch) => System_Char.GetUnicodeCategory(ch);
                    public static System.Globalization.UnicodeCategory GetUnicodeCategory(string s, int index) => System_Char.GetUnicodeCategory(s, index);
                    public static System.Globalization.UnicodeCategory GetUnicodeCategory(int codePoint) => System_Char.GetUnicodeCategory(codePoint < 0x10000 ? ((char)codePoint).ToString() : System_Char.ConvertFromUtf32(codePoint), 0);
                }
                public static class System_Globalization_TextInfo
                {
                    private static bool Letter(System.Globalization.UnicodeCategory c) => (int)c <= 4;
                    private static bool Separator(System.Globalization.UnicodeCategory c) => (int)c is >= 11 and <= 16 or >= 18 and <= 28;
                    public static string ToTitleCase(System.Globalization.TextInfo info, string str)
                    {
                        ArgumentNullException.ThrowIfNull(str);
                        var made = new System.Text.StringBuilder(); string? lower = null; var i = 0;
                        while (i < str.Length)
                        {
                            var kind = System_Char.GetUnicodeCategory(str, i);
                            var size = char.IsHighSurrogate(str[i]) && i + 1 < str.Length && char.IsLowSurrogate(str[i + 1]) ? 2 : 1;
                            if (!Letter(kind)) { made.Append(str.Substring(i, size)); i += size; continue; }
                            made.Append(size == 2 ? str.Substring(i, 2).ToUpper() : Title(str[i]));
                            i += size;
                            var from = i; var hasLower = kind == System.Globalization.UnicodeCategory.LowercaseLetter;
                            while (i < str.Length)
                            {
                                kind = System_Char.GetUnicodeCategory(str, i);
                                size = char.IsHighSurrogate(str[i]) && i + 1 < str.Length && char.IsLowSurrogate(str[i + 1]) ? 2 : 1;
                                if (Letter(kind)) { if (kind == System.Globalization.UnicodeCategory.LowercaseLetter) hasLower = true; i += size; }
                                else if (str[i] == '\'')
                                {
                                    i++;
                                    if (hasLower) { lower ??= str.ToLower(); made.Append(lower.Substring(from, i - from)); } else made.Append(str.Substring(from, i - from));
                                    from = i; hasLower = true;
                                }
                                else if (!Separator(kind)) i += size;
                                else break;
                            }
                            if (i > from) { if (hasLower) { lower ??= str.ToLower(); made.Append(lower.Substring(from, i - from)); } else made.Append(str.Substring(from, i - from)); }
                            if (i < str.Length) { made.Append(str.Substring(i, size)); i += size; }
                        }
                        return made.ToString();
                    }
                    private static string Title(char c) => c >= '\u01c4' && c <= '\u01cc' ? c <= '\u01c6' ? "\u01c5" : c <= '\u01c9' ? "\u01c8" : "\u01cb" : c >= '\u01f1' && c <= '\u01f3' ? "\u01f2" : c.ToString().ToUpper();
                }
                """),
            ["Culture"] = (new[] { "'System.Globalization." }, """
                public static class System_Globalization_CultureInfo
                {
                    [JsTemplate("({0} ? \"\" : Intl.NumberFormat().resolvedOptions().locale)")] public static string Name(System.Globalization.CultureInfo culture) => throw null!;
                    [JsTemplate("({0} ? \"iv\" : Intl.NumberFormat().resolvedOptions().locale.split(\"-\")[0])")] public static string TwoLetterISOLanguageName(System.Globalization.CultureInfo culture) => throw null!;
                    [JsTemplate("{0}")] public static System.Globalization.NumberFormatInfo NumberFormat(System.Globalization.CultureInfo culture) => throw null!;
                    [JsTemplate("{0}")] public static System.Globalization.TextInfo TextInfo(System.Globalization.CultureInfo culture) => throw null!;
                    [JsTemplate("{0}")] public static System.Globalization.Calendar Calendar(System.Globalization.CultureInfo culture) => throw null!;
                    public static string ToString(System.Globalization.CultureInfo culture) => Name(culture);
                }
                public static class System_Globalization_NumberFormatInfo
                {
                    [JsTemplate("$culture({0}).d")] public static string NumberDecimalSeparator(System.Globalization.NumberFormatInfo info) => throw null!;
                    [JsTemplate("$culture({0}).g")] public static string NumberGroupSeparator(System.Globalization.NumberFormatInfo info) => throw null!;
                    [JsTemplate("$culture({0}).m")] public static string NegativeSign(System.Globalization.NumberFormatInfo info) => throw null!;
                    [JsTemplate("$culture({0}).p")] public static string PositiveSign(System.Globalization.NumberFormatInfo info) => throw null!;
                    [JsTemplate("$culture({0}).nan")] public static string NaNSymbol(System.Globalization.NumberFormatInfo info) => throw null!;
                    [JsTemplate("$culture({0}).inf")] public static string PositiveInfinitySymbol(System.Globalization.NumberFormatInfo info) => throw null!;
                }
                public static class System_Globalization_DateTimeFormatInfo
                {
                    [JsTemplate("(($d) => { if ($d === $dfi) return 0; const $l = new Intl.Locale(Intl.NumberFormat().resolvedOptions().locale), $w = $l.getWeekInfo?.() ?? $l.weekInfo; if ($w) return $w.firstDay % 7; const $r = $l.maximize().region; return $r === \"MV\" ? 5 : \"AE AF BH DJ DZ EG IQ IR JO KW LY OM QA SD SY\".includes($r) ? 6 : \"AG AS BD BR BS BT BW BZ CA CO DM DO ET GT GU HK HN ID IL IN JM JP KE KH KR LA MH MM MO MT MX MZ NI NP PA PE PH PK PR PT PY SA SG SV TH TT TW UM US VE VI WS YE ZA ZW\".includes($r) ? 0 : 1; })({0})")] public static DayOfWeek FirstDayOfWeek(System.Globalization.DateTimeFormatInfo info) => throw null!;
                }
                public static class System_Globalization_Calendar
                {
                    private static int First(int dayOfYear, DateTime time, int first) { var day = (int)time.DayOfWeek - dayOfYear % 7; var offset = (day - first + 14) % 7; return (dayOfYear + offset) / 7 + 1; }
                    private static int Full(DateTime time, int first, int full)
                    {
                        var day = time.DayOfYear - 1; var dayFor1 = (int)time.DayOfWeek - day % 7; var offset = (first - dayFor1 + 14) % 7;
                        if (offset != 0 && offset >= full) offset -= 7;
                        var used = day - offset;
                        if (used >= 0) return used / 7 + 1;
                        if (time <= DateTime.MinValue.AddDays(day)) return Least(DateTime.MinValue, first, full);
                        return Full(time.AddDays(-(day + 1)), first, full);
                    }
                    private static int Least(DateTime min, int first, int least)
                    {
                        var before = 7 - (((int)min.DayOfWeek - first + 7) % 7);
                        if (before == 0 || before >= least) return 1;
                        return 52;
                    }
                    public static int GetWeekOfYear(System.Globalization.Calendar calendar, DateTime time, System.Globalization.CalendarWeekRule rule, DayOfWeek firstDayOfWeek)
                    {
                        if ((int)firstDayOfWeek < 0 || (int)firstDayOfWeek > 6) throw new ArgumentOutOfRangeException(nameof(firstDayOfWeek), firstDayOfWeek, "Valid values are between Sunday and Saturday, inclusive.");
                        return rule switch
                        {
                            System.Globalization.CalendarWeekRule.FirstDay => First(time.DayOfYear - 1, time, (int)firstDayOfWeek),
                            System.Globalization.CalendarWeekRule.FirstFullWeek => Full(time, (int)firstDayOfWeek, 7),
                            System.Globalization.CalendarWeekRule.FirstFourDayWeek => Full(time, (int)firstDayOfWeek, 4),
                            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "Valid values are between FirstDay and FirstFourDayWeek, inclusive."),
                        };
                    }
                    public static int GetYear(System.Globalization.Calendar calendar, DateTime time) => time.Year;
                    public static int GetMonth(System.Globalization.Calendar calendar, DateTime time) => time.Month;
                    public static int GetDayOfMonth(System.Globalization.Calendar calendar, DateTime time) => time.Day;
                    public static DayOfWeek GetDayOfWeek(System.Globalization.Calendar calendar, DateTime time) => time.DayOfWeek;
                    public static int GetDayOfYear(System.Globalization.Calendar calendar, DateTime time) => time.DayOfYear;
                }
                """),
            ["Math"] = (new[] { "'System.Math", "'int.", "'uint.", "'long.", "'ulong.", "'byte.", "'float.", "'double." }, """
                public static class System_Math
                {
                    public static (long Quotient, long Remainder) DivRem(long left, long right) => (left / right, left % right);
                    public static (ulong Quotient, ulong Remainder) DivRem(ulong left, ulong right) => (left / right, left % right);
                    public static (uint Quotient, uint Remainder) DivRem(uint left, uint right) => (left / right, left % right);
                    public static long DivRem(long a, long b, out long result) { result = a % b; return a / b; }
                    public static (double Sin, double Cos) SinCos(double x) => (Math.Sin(x), Math.Cos(x));
                    public static double MaxMagnitude(double x, double y) { double a = Math.Abs(x), b = Math.Abs(y); return a > b || double.IsNaN(a) ? x : a == b ? double.IsNegative(x) ? y : x : y; }
                    public static double MinMagnitude(double x, double y) { double a = Math.Abs(x), b = Math.Abs(y); return a < b || double.IsNaN(a) ? x : a == b ? double.IsNegative(x) ? x : y : y; }
                    public static double Log(double a, double newBase) =>
                        double.IsNaN(a) ? a : double.IsNaN(newBase) ? newBase : newBase == 1 || a != 1 && (newBase == 0 || double.IsPositiveInfinity(newBase)) ? double.NaN : Math.Log(a) / Math.Log(newBase);
                    public static double IEEERemainder(double x, double y)
                    {
                        if (double.IsNaN(x)) return x;
                        if (double.IsNaN(y)) return y;
                        var rest = x % y;
                        if (double.IsNaN(rest)) return double.NaN;
                        if (rest == 0 && double.IsNegative(x)) return -0.0;
                        var other = rest - Math.Abs(y) * Math.Sign(x);
                        if (Math.Abs(other) == Math.Abs(rest)) { var by = x / y; return Math.Abs(Math.Round(by)) > Math.Abs(by) ? other : rest; }
                        return Math.Abs(other) < Math.Abs(rest) ? other : rest;
                    }
                }
                public static class System_MathF
                {
                    public static (float Sin, float Cos) SinCos(float x) => (MathF.Sin(x), MathF.Cos(x));
                    public static float Abs(float x) => Math.Abs(x);
                    public static float Acos(float x) => (float)Math.Acos(x);
                    public static float Asin(float x) => (float)Math.Asin(x);
                    public static float Atan(float x) => (float)Math.Atan(x);
                    public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
                    [JsTemplate("Math.fround(Math.cbrt({0}))")] public static float Cbrt(float x) => throw null!;
                    public static float Ceiling(float x) => (float)Math.Ceiling(x);
                    public static float Cos(float x) => (float)Math.Cos(x);
                    [JsTemplate("Math.fround(Math.cosh({0}))")] public static float Cosh(float x) => throw null!;
                    public static float Exp(float x) => (float)Math.Exp(x);
                    public static float Floor(float x) => (float)Math.Floor(x);
                    public static float Log(float x) => (float)Math.Log(x);
                    public static float Log(float x, float y) =>
                        float.IsNaN(x) ? x : float.IsNaN(y) ? y : y == 1 || x != 1 && (y == 0 || float.IsPositiveInfinity(y)) ? float.NaN : Log(x) / Log(y);
                    public static float Log10(float x) => (float)Math.Log10(x);
                    public static float Log2(float x) => (float)Math.Log2(x);
                    public static float Max(float x, float y) => Math.Max(x, y);
                    public static float Min(float x, float y) => Math.Min(x, y);
                    public static float Pow(float x, float y) => (float)Math.Pow(x, y);
                    public static float Round(float x) => (float)Math.Round((double)x);
                    public static float Round(float x, MidpointRounding mode) => (float)Math.Round((double)x, mode);
                    public static float Round(float x, int digits) => Round(x, digits, MidpointRounding.ToEven);
                    public static float Round(float x, int digits, MidpointRounding mode)
                    {
                        if (digits < 0 || digits > 6) throw new ArgumentOutOfRangeException(nameof(digits), "Rounding digits must be between 0 and 6, inclusive.");
                        if (!(Math.Abs(x) < 1e8f)) return x;
                        var by = 1f;
                        for (var i = 0; i < digits; i++) by *= 10f;
                        return Round(x * by, mode) / by;
                    }
                    public static int Sign(float x) => Math.Sign(x);
                    public static float Sin(float x) => (float)Math.Sin(x);
                    [JsTemplate("Math.fround(Math.sinh({0}))")] public static float Sinh(float x) => throw null!;
                    public static float Sqrt(float x) => (float)Math.Sqrt(x);
                    public static float Tan(float x) => (float)Math.Tan(x);
                    [JsTemplate("Math.fround(Math.tanh({0}))")] public static float Tanh(float x) => throw null!;
                    public static float Truncate(float x) => (float)Math.Truncate(x);
                }
                public static class System_Int32 { public static int Log2(int value) { if (value < 0) throw new ArgumentOutOfRangeException(nameof(value), "Non-negative number required."); return 31 - int.LeadingZeroCount(value | 1); } }
                public static class System_UInt32 { public static uint Log2(uint value) => (uint)(31 - System.Numerics.BitOperations.LeadingZeroCount(value | 1)); }
                """),
            ["Spans"] = (new[] { "Span<", "Memory<", "'System.MemoryExtensions.", "'System.Collections.Generic.CollectionExtensions.", "'string.Create", "'string.CopyTo", "'string.TryCopyTo" }, """
                public static class System_MemoryExtensions
                {
                    [JsTemplate("({0} ?? [])")] public static Span<T> AsSpan<T>(T[]? array) => throw null!;
                    [JsTemplate("$viewFrom({0} ?? [], {1})")] public static Span<T> AsSpan<T>(T[]? array, int start) => throw null!;
                    [JsTemplate("$view({0} ?? [], {1}, {2})")] public static Span<T> AsSpan<T>(T[]? array, int start, int length) => throw null!;
                    [JsTemplate("(($a, $r) => $a == null && $r.Start === 0 && $r.End === 0 ? [] : $viewCut($notNull($a, \"array\"), ...$ends($r.Start), ...$ends($r.End), \"length\"))({0}, {1})")] public static Span<T> AsSpan<T>(T[]? array, Range range) => throw null!;
                    [JsTemplate("(($a, $r) => $a == null && $r.Start === 0 && $r.End === 0 ? \"\" : $viewCut($notNull($a, \"text\"), ...$ends($r.Start), ...$ends($r.End), \"length\"))({0}, {1})")] public static ReadOnlySpan<char> AsSpan(string? text, Range range) => throw null!;
                    [JsTemplate("({0} ?? \"\")")] public static ReadOnlySpan<char> AsSpan(string? text) => throw null!;
                    [JsTemplate("$viewFrom({0} ?? \"\", {1}, \"start\")")] public static ReadOnlySpan<char> AsSpan(string? text, int start) => throw null!;
                    [JsTemplate("$view({0} ?? \"\", {1}, {2}, \"start\")")] public static ReadOnlySpan<char> AsSpan(string? text, int start, int length) => throw null!;
                    [JsTemplate("({0} ?? [])")] public static Memory<T> AsMemory<T>(T[]? array) => throw null!;
                    [JsTemplate("$viewFrom({0} ?? [], {1})")] public static Memory<T> AsMemory<T>(T[]? array, int start) => throw null!;
                    [JsTemplate("$view({0} ?? [], {1}, {2})")] public static Memory<T> AsMemory<T>(T[]? array, int start, int length) => throw null!;
                    [JsTemplate("(($a, $r) => $a == null && $r.Start === 0 && $r.End === 0 ? [] : $viewCut($notNull($a, \"array\"), ...$ends($r.Start), ...$ends($r.End), \"length\"))({0}, {1})")] public static Memory<T> AsMemory<T>(T[]? array, Range range) => throw null!;
                    [JsTemplate("(($a, $r) => $a == null && $r.Start === 0 && $r.End === 0 ? \"\" : $viewCut($notNull($a, \"text\"), ...$ends($r.Start), ...$ends($r.End), \"length\"))({0}, {1})")] public static ReadOnlyMemory<char> AsMemory(string? text, Range range) => throw null!;
                    [JsTemplate("({0} ?? \"\")")] public static ReadOnlyMemory<char> AsMemory(string? text) => throw null!;
                    [JsTemplate("$viewFrom({0} ?? \"\", {1}, \"start\")")] public static ReadOnlyMemory<char> AsMemory(string? text, int start) => throw null!;
                    [JsTemplate("$view({0} ?? \"\", {1}, {2}, \"start\")")] public static ReadOnlyMemory<char> AsMemory(string? text, int start, int length) => throw null!;
                    private static bool Same<T>(T a, T b) => EqualityComparer<T>.Default.Equals(a, b);
                    private static bool Among<T>(T item, ReadOnlySpan<T> values) { foreach (var value in values) if (Same(item, value)) return true; return false; }
                    private static int First<T>(ReadOnlySpan<T> span, ReadOnlySpan<T> values, bool among) { for (var i = 0; i < span.Length; i++) if (Among(span[i], values) == among) return i; return -1; }
                    private static int Last<T>(ReadOnlySpan<T> span, ReadOnlySpan<T> values, bool among) { for (var i = span.Length - 1; i >= 0; i--) if (Among(span[i], values) == among) return i; return -1; }
                    private static ReadOnlySpan<T> Of<T>(params T[] values) => values;
                    public static void Reverse<T>(this Span<T> span) { for (int i = 0, j = span.Length - 1; i < j; i++, j--) { var held = span[i]; span[i] = span[j]; span[j] = held; } }
                    public static void Replace<T>(this Span<T> span, T oldValue, T newValue) where T : IEquatable<T>? { for (var i = 0; i < span.Length; i++) if (Same(span[i], oldValue)) span[i] = newValue; }
                    public static bool IsWhiteSpace(this ReadOnlySpan<char> span) { foreach (var c in span) if (!char.IsWhiteSpace(c)) return false; return true; }
                    public static void CopyTo<T>(this T[]? source, Span<T> destination) => new ReadOnlySpan<T>(source).CopyTo(destination);
                    public static int IndexOfAny<T>(this Span<T> span, T value0, T value1) where T : IEquatable<T>? => First(span, Of(value0, value1), true);
                    public static int IndexOfAny<T>(this ReadOnlySpan<T> span, T value0, T value1) where T : IEquatable<T>? => First(span, Of(value0, value1), true);
                    public static int IndexOfAny<T>(this Span<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => First(span, Of(value0, value1, value2), true);
                    public static int IndexOfAny<T>(this ReadOnlySpan<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => First(span, Of(value0, value1, value2), true);
                    public static int IndexOfAny<T>(this Span<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => First(span, values, true);
                    public static int IndexOfAny<T>(this ReadOnlySpan<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => First(span, values, true);
                    public static int LastIndexOfAny<T>(this Span<T> span, T value0, T value1) where T : IEquatable<T>? => Last(span, Of(value0, value1), true);
                    public static int LastIndexOfAny<T>(this ReadOnlySpan<T> span, T value0, T value1) where T : IEquatable<T>? => Last(span, Of(value0, value1), true);
                    public static int LastIndexOfAny<T>(this Span<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => Last(span, Of(value0, value1, value2), true);
                    public static int LastIndexOfAny<T>(this ReadOnlySpan<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => Last(span, Of(value0, value1, value2), true);
                    public static int LastIndexOfAny<T>(this Span<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => Last(span, values, true);
                    public static int LastIndexOfAny<T>(this ReadOnlySpan<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => Last(span, values, true);
                    public static bool ContainsAny<T>(this Span<T> span, T value0, T value1) where T : IEquatable<T>? => First(span, Of(value0, value1), true) >= 0;
                    public static bool ContainsAny<T>(this ReadOnlySpan<T> span, T value0, T value1) where T : IEquatable<T>? => First(span, Of(value0, value1), true) >= 0;
                    public static bool ContainsAny<T>(this Span<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => First(span, Of(value0, value1, value2), true) >= 0;
                    public static bool ContainsAny<T>(this ReadOnlySpan<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => First(span, Of(value0, value1, value2), true) >= 0;
                    public static bool ContainsAny<T>(this Span<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => First(span, values, true) >= 0;
                    public static bool ContainsAny<T>(this ReadOnlySpan<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => First(span, values, true) >= 0;
                    public static int IndexOfAnyExcept<T>(this Span<T> span, T value) where T : IEquatable<T>? => First(span, Of(value), false);
                    public static int IndexOfAnyExcept<T>(this ReadOnlySpan<T> span, T value) where T : IEquatable<T>? => First(span, Of(value), false);
                    public static int IndexOfAnyExcept<T>(this Span<T> span, T value0, T value1) where T : IEquatable<T>? => First(span, Of(value0, value1), false);
                    public static int IndexOfAnyExcept<T>(this ReadOnlySpan<T> span, T value0, T value1) where T : IEquatable<T>? => First(span, Of(value0, value1), false);
                    public static int IndexOfAnyExcept<T>(this Span<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => First(span, Of(value0, value1, value2), false);
                    public static int IndexOfAnyExcept<T>(this ReadOnlySpan<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => First(span, Of(value0, value1, value2), false);
                    public static int IndexOfAnyExcept<T>(this Span<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => First(span, values, false);
                    public static int IndexOfAnyExcept<T>(this ReadOnlySpan<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => First(span, values, false);
                    public static int LastIndexOfAnyExcept<T>(this Span<T> span, T value) where T : IEquatable<T>? => Last(span, Of(value), false);
                    public static int LastIndexOfAnyExcept<T>(this ReadOnlySpan<T> span, T value) where T : IEquatable<T>? => Last(span, Of(value), false);
                    public static int LastIndexOfAnyExcept<T>(this Span<T> span, T value0, T value1) where T : IEquatable<T>? => Last(span, Of(value0, value1), false);
                    public static int LastIndexOfAnyExcept<T>(this ReadOnlySpan<T> span, T value0, T value1) where T : IEquatable<T>? => Last(span, Of(value0, value1), false);
                    public static int LastIndexOfAnyExcept<T>(this Span<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => Last(span, Of(value0, value1, value2), false);
                    public static int LastIndexOfAnyExcept<T>(this ReadOnlySpan<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => Last(span, Of(value0, value1, value2), false);
                    public static int LastIndexOfAnyExcept<T>(this Span<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => Last(span, values, false);
                    public static int LastIndexOfAnyExcept<T>(this ReadOnlySpan<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => Last(span, values, false);
                    public static bool ContainsAnyExcept<T>(this Span<T> span, T value) where T : IEquatable<T>? => First(span, Of(value), false) >= 0;
                    public static bool ContainsAnyExcept<T>(this ReadOnlySpan<T> span, T value) where T : IEquatable<T>? => First(span, Of(value), false) >= 0;
                    public static bool ContainsAnyExcept<T>(this Span<T> span, T value0, T value1) where T : IEquatable<T>? => First(span, Of(value0, value1), false) >= 0;
                    public static bool ContainsAnyExcept<T>(this ReadOnlySpan<T> span, T value0, T value1) where T : IEquatable<T>? => First(span, Of(value0, value1), false) >= 0;
                    public static bool ContainsAnyExcept<T>(this Span<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => First(span, Of(value0, value1, value2), false) >= 0;
                    public static bool ContainsAnyExcept<T>(this ReadOnlySpan<T> span, T value0, T value1, T value2) where T : IEquatable<T>? => First(span, Of(value0, value1, value2), false) >= 0;
                    public static bool ContainsAnyExcept<T>(this Span<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => First(span, values, false) >= 0;
                    public static bool ContainsAnyExcept<T>(this ReadOnlySpan<T> span, ReadOnlySpan<T> values) where T : IEquatable<T>? => First(span, values, false) >= 0;
                    public static int Count<T>(this Span<T> span, T value) where T : IEquatable<T>? { var n = 0; foreach (var item in span) if (Same(item, value)) n++; return n; }
                    public static int Count<T>(this ReadOnlySpan<T> span, T value) where T : IEquatable<T>? { var n = 0; foreach (var item in span) if (Same(item, value)) n++; return n; }
                    public static int Count<T>(this Span<T> span, ReadOnlySpan<T> value) where T : IEquatable<T>? { if (value.Length == 0) return 0; var n = 0; for (var i = 0; i + value.Length <= span.Length;) { var j = 0; while (j < value.Length && Same(span[i + j], value[j])) j++; if (j == value.Length) { n++; i += j; } else i++; } return n; }
                    public static int Count<T>(this ReadOnlySpan<T> span, ReadOnlySpan<T> value) where T : IEquatable<T>? { if (value.Length == 0) return 0; var n = 0; for (var i = 0; i + value.Length <= span.Length;) { var j = 0; while (j < value.Length && Same(span[i + j], value[j])) j++; if (j == value.Length) { n++; i += j; } else i++; } return n; }
                    public static int CommonPrefixLength<T>(this Span<T> span, ReadOnlySpan<T> other) { var i = 0; while (i < span.Length && i < other.Length && Same(span[i], other[i])) i++; return i; }
                    public static int CommonPrefixLength<T>(this ReadOnlySpan<T> span, ReadOnlySpan<T> other) { var i = 0; while (i < span.Length && i < other.Length && Same(span[i], other[i])) i++; return i; }
                    public static ReadOnlySpan<char> Trim(this ReadOnlySpan<char> span) { int i = 0, j = span.Length; while (i < j && char.IsWhiteSpace(span[i])) i++; while (j > i && char.IsWhiteSpace(span[j - 1])) j--; return span.Slice(i, j - i); }
                    public static Span<char> Trim(this Span<char> span) { int i = 0, j = span.Length; while (i < j && char.IsWhiteSpace(span[i])) i++; while (j > i && char.IsWhiteSpace(span[j - 1])) j--; return span.Slice(i, j - i); }
                    public static Memory<char> Trim(this Memory<char> memory) { int i = 0, j = memory.Length; while (i < j && char.IsWhiteSpace(memory.Span[i])) i++; while (j > i && char.IsWhiteSpace(memory.Span[j - 1])) j--; return memory.Slice(i, j - i); }
                    public static ReadOnlyMemory<char> Trim(this ReadOnlyMemory<char> memory) { int i = 0, j = memory.Length; while (i < j && char.IsWhiteSpace(memory.Span[i])) i++; while (j > i && char.IsWhiteSpace(memory.Span[j - 1])) j--; return memory.Slice(i, j - i); }
                    public static ReadOnlySpan<char> Trim(this ReadOnlySpan<char> span, char trimChar) { int i = 0, j = span.Length; while (i < j && span[i] == trimChar) i++; while (j > i && span[j - 1] == trimChar) j--; return span.Slice(i, j - i); }
                    public static ReadOnlySpan<char> Trim(this ReadOnlySpan<char> span, ReadOnlySpan<char> trimChars) { int i = 0, j = span.Length; while (i < j && (trimChars.Length == 0 ? char.IsWhiteSpace(span[i]) : Among(span[i], trimChars))) i++; while (j > i && (trimChars.Length == 0 ? char.IsWhiteSpace(span[j - 1]) : Among(span[j - 1], trimChars))) j--; return span.Slice(i, j - i); }
                    public static ReadOnlySpan<T> Trim<T>(this ReadOnlySpan<T> span, T trimElement) where T : IEquatable<T>? { int i = 0, j = span.Length; while (i < j && Same(span[i], trimElement)) i++; while (j > i && Same(span[j - 1], trimElement)) j--; return span.Slice(i, j - i); }
                    public static Span<T> Trim<T>(this Span<T> span, T trimElement) where T : IEquatable<T>? { int i = 0, j = span.Length; while (i < j && Same(span[i], trimElement)) i++; while (j > i && Same(span[j - 1], trimElement)) j--; return span.Slice(i, j - i); }
                    public static ReadOnlySpan<char> TrimStart(this ReadOnlySpan<char> span) { int i = 0, j = span.Length; while (i < j && char.IsWhiteSpace(span[i])) i++; return span.Slice(i, j - i); }
                    public static Span<char> TrimStart(this Span<char> span) { int i = 0, j = span.Length; while (i < j && char.IsWhiteSpace(span[i])) i++; return span.Slice(i, j - i); }
                    public static Memory<char> TrimStart(this Memory<char> memory) { int i = 0, j = memory.Length; while (i < j && char.IsWhiteSpace(memory.Span[i])) i++; return memory.Slice(i, j - i); }
                    public static ReadOnlyMemory<char> TrimStart(this ReadOnlyMemory<char> memory) { int i = 0, j = memory.Length; while (i < j && char.IsWhiteSpace(memory.Span[i])) i++; return memory.Slice(i, j - i); }
                    public static ReadOnlySpan<char> TrimStart(this ReadOnlySpan<char> span, char trimChar) { int i = 0, j = span.Length; while (i < j && span[i] == trimChar) i++; return span.Slice(i, j - i); }
                    public static ReadOnlySpan<char> TrimStart(this ReadOnlySpan<char> span, ReadOnlySpan<char> trimChars) { int i = 0, j = span.Length; while (i < j && (trimChars.Length == 0 ? char.IsWhiteSpace(span[i]) : Among(span[i], trimChars))) i++; return span.Slice(i, j - i); }
                    public static ReadOnlySpan<T> TrimStart<T>(this ReadOnlySpan<T> span, T trimElement) where T : IEquatable<T>? { int i = 0, j = span.Length; while (i < j && Same(span[i], trimElement)) i++; return span.Slice(i, j - i); }
                    public static Span<T> TrimStart<T>(this Span<T> span, T trimElement) where T : IEquatable<T>? { int i = 0, j = span.Length; while (i < j && Same(span[i], trimElement)) i++; return span.Slice(i, j - i); }
                    public static ReadOnlySpan<char> TrimEnd(this ReadOnlySpan<char> span) { int i = 0, j = span.Length; while (j > i && char.IsWhiteSpace(span[j - 1])) j--; return span.Slice(i, j - i); }
                    public static Span<char> TrimEnd(this Span<char> span) { int i = 0, j = span.Length; while (j > i && char.IsWhiteSpace(span[j - 1])) j--; return span.Slice(i, j - i); }
                    public static Memory<char> TrimEnd(this Memory<char> memory) { int i = 0, j = memory.Length; while (j > i && char.IsWhiteSpace(memory.Span[j - 1])) j--; return memory.Slice(i, j - i); }
                    public static ReadOnlyMemory<char> TrimEnd(this ReadOnlyMemory<char> memory) { int i = 0, j = memory.Length; while (j > i && char.IsWhiteSpace(memory.Span[j - 1])) j--; return memory.Slice(i, j - i); }
                    public static ReadOnlySpan<char> TrimEnd(this ReadOnlySpan<char> span, char trimChar) { int i = 0, j = span.Length; while (j > i && span[j - 1] == trimChar) j--; return span.Slice(i, j - i); }
                    public static ReadOnlySpan<char> TrimEnd(this ReadOnlySpan<char> span, ReadOnlySpan<char> trimChars) { int i = 0, j = span.Length; while (j > i && (trimChars.Length == 0 ? char.IsWhiteSpace(span[j - 1]) : Among(span[j - 1], trimChars))) j--; return span.Slice(i, j - i); }
                    public static ReadOnlySpan<T> TrimEnd<T>(this ReadOnlySpan<T> span, T trimElement) where T : IEquatable<T>? { int i = 0, j = span.Length; while (j > i && Same(span[j - 1], trimElement)) j--; return span.Slice(i, j - i); }
                    public static Span<T> TrimEnd<T>(this Span<T> span, T trimElement) where T : IEquatable<T>? { int i = 0, j = span.Length; while (j > i && Same(span[j - 1], trimElement)) j--; return span.Slice(i, j - i); }
                }
                public static class System_Span_1
                {
                    [JsTemplate("$viewFrom({0}, {1})")] public static Span<T> Slice<T>(Span<T> self, int start) => throw null!;
                    [JsTemplate("$view({0}, {1}, {2})")] public static Span<T> Slice<T>(Span<T> self, int start, int length) => throw null!;
                    public static T[] ToArray<T>(Span<T> self) { var span = self; var made = new T[span.Length]; for (var i = 0; i < made.Length; i++) made[i] = span[i]; return made; }
                    public static void CopyTo<T>(Span<T> self, Span<T> destination) { if (self.Length > destination.Length) throw new ArgumentException("Destination is too short.", "destination"); var held = self.ToArray(); var to = destination; for (var i = 0; i < held.Length; i++) to[i] = held[i]; }
                    public static bool TryCopyTo<T>(Span<T> self, Span<T> destination) { if (self.Length > destination.Length) return false; self.CopyTo(destination); return true; }
                    [JsTemplate("$spanText({0})")] private static string Text<T>(Span<T> self) => throw null!;
                    public static string ToString<T>(Span<T> self) => typeof(T) == typeof(char) ? Text(self) : "System.Span<" + typeof(T).Name + ">[" + self.Length + "]";
                    public static void Fill<T>(Span<T> self, T value) { for (var i = 0; i < self.Length; i++) self[i] = value; }
                    public static void Clear<T>(Span<T> self) { for (var i = 0; i < self.Length; i++) self[i] = default!; }
                }
                public static class System_ReadOnlySpan_1
                {
                    [JsTemplate("$viewFrom({0}, {1})")] public static ReadOnlySpan<T> Slice<T>(ReadOnlySpan<T> self, int start) => throw null!;
                    [JsTemplate("$view({0}, {1}, {2})")] public static ReadOnlySpan<T> Slice<T>(ReadOnlySpan<T> self, int start, int length) => throw null!;
                    public static T[] ToArray<T>(ReadOnlySpan<T> self) { var span = self; var made = new T[span.Length]; for (var i = 0; i < made.Length; i++) made[i] = span[i]; return made; }
                    public static void CopyTo<T>(ReadOnlySpan<T> self, Span<T> destination) { if (self.Length > destination.Length) throw new ArgumentException("Destination is too short.", "destination"); var held = self.ToArray(); var to = destination; for (var i = 0; i < held.Length; i++) to[i] = held[i]; }
                    public static bool TryCopyTo<T>(ReadOnlySpan<T> self, Span<T> destination) { if (self.Length > destination.Length) return false; self.CopyTo(destination); return true; }
                    [JsTemplate("$spanText({0})")] private static string Text<T>(ReadOnlySpan<T> self) => throw null!;
                    public static string ToString<T>(ReadOnlySpan<T> self) => typeof(T) == typeof(char) ? Text(self) : "System.ReadOnlySpan<" + typeof(T).Name + ">[" + self.Length + "]";
                }
                public static class System_Memory_1
                {
                    [JsTemplate("$viewFrom({0}, {1}, \"start\")")] public static Memory<T> Slice<T>(Memory<T> self, int start) => throw null!;
                    [JsTemplate("$view({0}, {1}, {2})")] public static Memory<T> Slice<T>(Memory<T> self, int start, int length) => throw null!;
                    public static T[] ToArray<T>(Memory<T> self) { var span = self.Span; var made = new T[span.Length]; for (var i = 0; i < made.Length; i++) made[i] = span[i]; return made; }
                    public static void CopyTo<T>(Memory<T> self, Memory<T> destination) { if (self.Length > destination.Length) throw new ArgumentException("Destination is too short.", "destination"); var held = self.ToArray(); var to = destination.Span; for (var i = 0; i < held.Length; i++) to[i] = held[i]; }
                    public static bool TryCopyTo<T>(Memory<T> self, Memory<T> destination) { if (self.Length > destination.Length) return false; self.CopyTo(destination); return true; }
                    [JsTemplate("$spanText({0})")] private static string Text<T>(Memory<T> self) => throw null!;
                    public static string ToString<T>(Memory<T> self) => typeof(T) == typeof(char) ? Text(self) : "System.Memory<" + typeof(T).Name + ">[" + self.Length + "]";
                }
                public static class System_ReadOnlyMemory_1
                {
                    [JsTemplate("$viewFrom({0}, {1}, \"start\")")] public static ReadOnlyMemory<T> Slice<T>(ReadOnlyMemory<T> self, int start) => throw null!;
                    [JsTemplate("$view({0}, {1}, {2})")] public static ReadOnlyMemory<T> Slice<T>(ReadOnlyMemory<T> self, int start, int length) => throw null!;
                    public static T[] ToArray<T>(ReadOnlyMemory<T> self) { var span = self.Span; var made = new T[span.Length]; for (var i = 0; i < made.Length; i++) made[i] = span[i]; return made; }
                    public static void CopyTo<T>(ReadOnlyMemory<T> self, Memory<T> destination) { if (self.Length > destination.Length) throw new ArgumentException("Destination is too short.", "destination"); var held = self.ToArray(); var to = destination.Span; for (var i = 0; i < held.Length; i++) to[i] = held[i]; }
                    public static bool TryCopyTo<T>(ReadOnlyMemory<T> self, Memory<T> destination) { if (self.Length > destination.Length) return false; self.CopyTo(destination); return true; }
                    [JsTemplate("$spanText({0})")] private static string Text<T>(ReadOnlyMemory<T> self) => throw null!;
                    public static string ToString<T>(ReadOnlyMemory<T> self) => typeof(T) == typeof(char) ? Text(self) : "System.ReadOnlyMemory<" + typeof(T).Name + ">[" + self.Length + "]";
                }
                public static class System_Collections_Generic_CollectionExtensions
                {
                    public static void AddRange<T>(this List<T> list, ReadOnlySpan<T> source) => list.AddRange(source.ToArray());
                    public static void InsertRange<T>(this List<T> list, int index, ReadOnlySpan<T> source) => list.InsertRange(index, source.ToArray());
                    public static void CopyTo<T>(this List<T> list, Span<T> destination) => new ReadOnlySpan<T>(list.ToArray()).CopyTo(destination);
                }
                public static class System_String
                {
                    public static string Create<TState>(int length, TState state, System.Buffers.SpanAction<char, TState> action)
                    {
                        ArgumentNullException.ThrowIfNull(action);
                        ArgumentOutOfRangeException.ThrowIfNegative(length);
                        if (length == 0) return "";
                        var chars = new char[length];
                        action(chars, state);
                        return new string(chars);
                    }
                    public static void CopyTo(string self, Span<char> destination) => self.AsSpan().CopyTo(destination);
                    public static bool TryCopyTo(string self, Span<char> destination) => self.AsSpan().TryCopyTo(destination);
                }
                """),
            ["Path"] = (new[] { "'System.IO.Path." }, """
                public static class System_IO_Path
                {
                    // (As .NET has it in the browser, where a slash alone parts a path.)
                    public static string? GetFileName(string? path) => path == null ? null : path.Substring(path.LastIndexOf('/') + 1);
                    public static string? GetExtension(string? path) { if (path == null) return null; var name = GetFileName(path)!; var dot = name.LastIndexOf('.'); return dot < 0 || dot == name.Length - 1 ? "" : name.Substring(dot); }
                    public static bool HasExtension(string? path) => path != null && GetExtension(path)!.Length > 0;
                    public static string? GetFileNameWithoutExtension(string? path) { if (path == null) return null; var name = GetFileName(path)!; var dot = name.LastIndexOf('.'); return dot < 0 ? name : name.Substring(0, dot); }
                    public static string? ChangeExtension(string? path, string? extension)
                    {
                        if (path == null) return null;
                        if (path.Length == 0) return "";
                        var name = GetFileName(path)!; var dot = name.LastIndexOf('.'); var kept = dot < 0 ? path : path.Substring(0, path.Length - name.Length + dot);
                        return extension == null ? kept : kept + (extension.StartsWith('.') ? "" : ".") + extension;
                    }
                }
                """),
            // (What each number type has for generic code: see ClientGeneric.)
            ["Number"] = (new[] { "System.Numerics.I", "'sbyte.", "'byte.", "'short.", "'ushort.", "'int.", "'uint.", "'long.", "'ulong.", "'float.", "'double.", "'decimal." }, ClientGeneric.Code),
            ["Lists"] = (new[] { "'System.Array.", "'System.Collections.Generic.List<" }, """
                public static class System_Array
                {
                    private const string From = "Index was out of range. Must be non-negative and less than or equal to the size of the collection.", Within = "Index was out of range. Must be non-negative and less than the size of the collection.", Many = "Count must be positive and count must refer to a location within the string/array/collection.";
                    public static int IndexOf<T>(T[] array, T value, int startIndex) { ArgumentNullException.ThrowIfNull(array); return IndexOf(array, value, startIndex, array.Length - startIndex); }
                    public static int IndexOf<T>(T[] array, T value, int startIndex, int count) { ArgumentNullException.ThrowIfNull(array); return First(i => EqualityComparer<T>.Default.Equals(array[i], value), array.Length, startIndex, count); }
                    public static int LastIndexOf<T>(T[] array, T value, int startIndex) { ArgumentNullException.ThrowIfNull(array); return LastIndexOf(array, value, startIndex, array.Length == 0 ? 0 : startIndex + 1); }
                    public static int LastIndexOf<T>(T[] array, T value, int startIndex, int count)
                    {
                        ArgumentNullException.ThrowIfNull(array);
                        if (array.Length == 0)
                        {
                            if (startIndex != -1 && startIndex != 0) throw new ArgumentOutOfRangeException(nameof(startIndex), From);
                            if (count != 0) throw new ArgumentOutOfRangeException(nameof(count), Many);
                            return -1;
                        }
                        if (startIndex < 0 || startIndex >= array.Length) throw new ArgumentOutOfRangeException(nameof(startIndex), Within);
                        if (count < 0 || startIndex - count + 1 < 0) throw new ArgumentOutOfRangeException(nameof(count), Many);
                        for (var i = startIndex; i > startIndex - count; i--) if (EqualityComparer<T>.Default.Equals(array[i], value)) return i;
                        return -1;
                    }
                    public static int FindIndex<T>(T[] array, int startIndex, Predicate<T> match) { ArgumentNullException.ThrowIfNull(array); return FindIndex(array, startIndex, array.Length - startIndex, match); }
                    public static int FindIndex<T>(T[] array, int startIndex, int count, Predicate<T> match)
                    {
                        ArgumentNullException.ThrowIfNull(array);
                        return First(i => match(array[i]), array.Length, startIndex, count, match == null);
                    }
                    internal static int First(Func<int, bool> at, int length, int startIndex, int count, bool none = false)
                    {
                        if (startIndex < 0 || startIndex > length) throw new ArgumentOutOfRangeException(nameof(startIndex), From);
                        if (count < 0 || count > length - startIndex) throw new ArgumentOutOfRangeException(nameof(count), Many);
                        if (none) throw new ArgumentNullException("match");
                        for (var i = startIndex; i < startIndex + count; i++) if (at(i)) return i;
                        return -1;
                    }
                    public static int FindLastIndex<T>(T[] array, int startIndex, Predicate<T> match) { ArgumentNullException.ThrowIfNull(array); return FindLastIndex(array, startIndex, startIndex + 1, match); }
                    public static int FindLastIndex<T>(T[] array, int startIndex, int count, Predicate<T> match) { ArgumentNullException.ThrowIfNull(array); return Last(i => match(array[i]), array.Length, startIndex, count, match == null); }
                    internal static int Last(Func<int, bool> at, int length, int startIndex, int count, bool none)
                    {
                        if (none) throw new ArgumentNullException("match");
                        if (length == 0 ? startIndex != -1 : startIndex < 0 || startIndex >= length) throw new ArgumentOutOfRangeException(nameof(startIndex), Within);
                        if (count < 0 || startIndex - count + 1 < 0) throw new ArgumentOutOfRangeException(nameof(count), Many);
                        for (var i = startIndex; i > startIndex - count; i--) if (at(i)) return i;
                        return -1;
                    }
                    public static void ForEach<T>(T[] array, Action<T> action)
                    {
                        ArgumentNullException.ThrowIfNull(array); ArgumentNullException.ThrowIfNull(action);
                        for (var i = 0; i < array.Length; i++) action(array[i]);
                    }
                    public static int BinarySearch<T>(T[] array, T value, IComparer<T>? comparer) { ArgumentNullException.ThrowIfNull(array); return Find(i => array[i], 0, array.Length, value, comparer); }
                    public static int BinarySearch<T>(T[] array, int index, int length, T value) => BinarySearch(array, index, length, value, null);
                    public static int BinarySearch<T>(T[] array, int index, int length, T value, IComparer<T>? comparer)
                    {
                        ArgumentNullException.ThrowIfNull(array);
                        if (index < 0) throw new ArgumentOutOfRangeException(nameof(index), "Non-negative number required.");
                        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length), "Non-negative number required.");
                        if (array.Length - index < length) throw new ArgumentException("Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
                        return Find(i => array[i], index, length, value, comparer);
                    }
                    internal static int Find<T>(Func<int, T> at, int index, int length, T value, IComparer<T>? comparer)
                    {
                        comparer = comparer ?? Comparer<T>.Default;
                        int from = index, to = index + length - 1;
                        while (from <= to)
                        {
                            var i = from + (to - from >> 1);
                            int order;
                            try { order = comparer.Compare(at(i), value); }
                            catch (Exception e) { throw new InvalidOperationException("Failed to compare two elements in the array.", e); }
                            if (order == 0) return i;
                            if (order < 0) from = i + 1; else to = i - 1;
                        }
                        return ~from;
                    }
                }
                public static class System_Collections_Generic_List_1
                {
                    public static int IndexOf<T>(List<T> self, T item, int index)
                    {
                        if (index > self.Count) throw new ArgumentOutOfRangeException(nameof(index), "Index was out of range. Must be non-negative and less than or equal to the size of the collection.");
                        return System_Array.First(i => EqualityComparer<T>.Default.Equals(self[i], item), self.Count, index, self.Count - index);
                    }
                    public static int IndexOf<T>(List<T> self, T item, int index, int count)
                    {
                        if (index > self.Count) throw new ArgumentOutOfRangeException(nameof(index), "Index was out of range. Must be non-negative and less than or equal to the size of the collection.");
                        if (count < 0 || index > self.Count - count) throw new ArgumentOutOfRangeException(nameof(count), "Count must be positive and count must refer to a location within the string/array/collection.");
                        return System_Array.First(i => EqualityComparer<T>.Default.Equals(self[i], item), self.Count, index, count);
                    }
                    public static int LastIndexOf<T>(List<T> self, T item, int index)
                    {
                        if (index >= self.Count) throw new ArgumentOutOfRangeException(nameof(index), "Index was out of range. Must be non-negative and less than the size of the collection.");
                        return LastIndexOf(self, item, index, index + 1);
                    }
                    public static int LastIndexOf<T>(List<T> self, T item, int index, int count)
                    {
                        if (self.Count != 0 && index < 0) throw new ArgumentOutOfRangeException(nameof(index), "Non-negative number required.");
                        if (self.Count != 0 && count < 0) throw new ArgumentOutOfRangeException(nameof(count), "Non-negative number required.");
                        if (self.Count == 0) return -1;
                        if (index >= self.Count) throw new ArgumentOutOfRangeException(nameof(index), "Larger than collection size.");
                        if (count > index + 1) throw new ArgumentOutOfRangeException(nameof(count), "Larger than collection size.");
                        for (var i = index; i > index - count; i--) if (EqualityComparer<T>.Default.Equals(self[i], item)) return i;
                        return -1;
                    }
                    public static int FindIndex<T>(List<T> self, int startIndex, Predicate<T> match) => FindIndex(self, startIndex, self.Count - startIndex, match);
                    public static int FindIndex<T>(List<T> self, int startIndex, int count, Predicate<T> match) => System_Array.First(i => match(self[i]), self.Count, startIndex, count, match == null);
                    public static int FindLastIndex<T>(List<T> self, int startIndex, Predicate<T> match) => FindLastIndex(self, startIndex, startIndex + 1, match);
                    public static int FindLastIndex<T>(List<T> self, int startIndex, int count, Predicate<T> match) => System_Array.Last(i => match(self[i]), self.Count, startIndex, count, match == null);
                    public static int BinarySearch<T>(List<T> self, T item, IComparer<T>? comparer) => System_Array.Find(i => self[i], 0, self.Count, item, comparer);
                    public static int BinarySearch<T>(List<T> self, int index, int count, T item, IComparer<T>? comparer)
                    {
                        if (index < 0) throw new ArgumentOutOfRangeException(nameof(index), "Non-negative number required.");
                        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count), "Non-negative number required.");
                        if (self.Count - index < count) throw new ArgumentException("Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
                        return System_Array.Find(i => self[i], index, count, item, comparer);
                    }
                }
                """),
            // What a value held as an IFormattable or an IComparable does, by the type it says it is.
            ["Held"] = (new[] { "'System.IFormattable.ToString'", "'System.IComparable.CompareTo'" }, """
                public static class System_IFormattable
                {
                    [JsTemplate("String({0}[$bv])")] private static string Number(IFormattable value) => throw null!;
                    [JsTemplate("({0}.u)")] private static string Under(IFormattable value) => throw null!;
                    [JsTemplate("($clr({0}) ?? \"object\")")] private static string Kind(IFormattable value) => throw null!;
                    public static string ToString(IFormattable self, string? format, IFormatProvider? formatProvider) => self switch
                    {
                        int v => v.ToString(format, formatProvider), double v => v.ToString(format, formatProvider), decimal v => v.ToString(format, formatProvider), long v => v.ToString(format, formatProvider),
                        float v => v.ToString(format, formatProvider), byte v => v.ToString(format, formatProvider), sbyte v => v.ToString(format, formatProvider), short v => v.ToString(format, formatProvider), ushort v => v.ToString(format, formatProvider),
                        uint v => v.ToString(format, formatProvider), ulong v => v.ToString(format, formatProvider), DateTime v => v.ToString(format, formatProvider), DateTimeOffset v => v.ToString(format, formatProvider),
                        DateOnly v => v.ToString(format, formatProvider), TimeOnly v => v.ToString(format, formatProvider), TimeSpan v => v.ToString(format, formatProvider), Guid v => v.ToString(format), char v => v.ToString(),
                        Enum v => format switch
                        {
                            null or "" or "G" or "g" or "F" or "f" => v.ToString(), "D" or "d" => Number(self), "X" or "x" => Hex(Number(self), Under(self)),
                            _ => throw new FormatException("Format string can be only \"G\", \"g\", \"X\", \"x\", \"F\", \"f\", \"D\" or \"d\"."),
                        },
                        _ => throw new NotSupportedException("In the browser a '" + Kind(self) + "' held as an IFormattable isn't written in a format."),
                    };
                    private static string Hex(string number, string under)
                    {
                        var digits = under switch { "System.Byte" or "System.SByte" => 2, "System.Int16" or "System.UInt16" => 4, "System.Int64" or "System.UInt64" => 16, _ => 8 };
                        var text = under == "System.UInt64" ? ulong.Parse(number).ToString("X16") : long.Parse(number).ToString("X16");
                        return text.Substring(16 - digits);
                    }
                }
                public static class System_IComparable
                {
                    [JsTemplate("(($a, $b) => $a < $b ? -1 : $a > $b ? 1 : 0)({0}[$bv], {1}[$bv])")] private static int Order(IComparable a, object b) => throw null!;
                    [JsTemplate("($clr({0}) ?? \"object\")")] private static string Kind(object value) => throw null!;
                    private static int By<T>(T a, object? b, string name) where T : IComparable<T> => b is null ? 1 : b is T x ? a.CompareTo(x) : throw new ArgumentException("Object must be of type " + name + ".");
                    public static int CompareTo(IComparable self, object? obj) => self switch
                    {
                        int v => By(v, obj, "Int32"), double v => By(v, obj, "Double"), decimal v => By(v, obj, "Decimal"), long v => By(v, obj, "Int64"), string v => By(v, obj, "String"), bool v => By(v, obj, "Boolean"), char v => By(v, obj, "Char"),
                        float v => By(v, obj, "Single"), byte v => By(v, obj, "Byte"), sbyte v => By(v, obj, "SByte"), short v => By(v, obj, "Int16"), ushort v => By(v, obj, "UInt16"), uint v => By(v, obj, "UInt32"), ulong v => By(v, obj, "UInt64"),
                        DateTime v => By(v, obj, "DateTime"), DateTimeOffset v => By(v, obj, "DateTimeOffset"), DateOnly v => By(v, obj, "DateOnly"), TimeOnly v => By(v, obj, "TimeOnly"), TimeSpan v => By(v, obj, "TimeSpan"),
                        Guid v => obj is null ? 1 : obj is Guid x ? Math.Sign(string.CompareOrdinal(v.ToString(), x.ToString())) : throw new ArgumentException("Object must be of type Guid."),
                        Enum => obj is null ? 1 : Kind(self) == Kind(obj) ? Order(self, obj) : throw new ArgumentException("Object must be the same type as the enum. The type passed in was '" + Kind(obj) + "'; the enum type was '" + Kind(self) + "'."),
                        _ => throw new NotSupportedException("In the browser a '" + Kind(self) + "' held as an IComparable isn't compared."),
                    };
                }
                """),
            ["Bits"] = (new[] { "'System.BitConverter." }, """
                public static class System_BitConverter
                {
                    private static byte[] Made(ulong value, int size) { var bytes = new byte[size]; for (var i = 0; i < size; i++) bytes[i] = unchecked((byte)(value >> (8 * i))); return bytes; }
                    public static byte[] GetBytes(bool value) => new byte[] { value ? (byte)1 : (byte)0 };
                    public static byte[] GetBytes(char value) => Made(value, 2);
                    public static byte[] GetBytes(short value) => Made(unchecked((ulong)value), 2);
                    public static byte[] GetBytes(ushort value) => Made(value, 2);
                    public static byte[] GetBytes(int value) => Made(unchecked((ulong)value), 4);
                    public static byte[] GetBytes(uint value) => Made(value, 4);
                    public static byte[] GetBytes(long value) => Made(unchecked((ulong)value), 8);
                    public static byte[] GetBytes(ulong value) => Made(value, 8);
                    [JsTemplate("[...new Uint8Array(new Float32Array([{0}]).buffer)]")] private static byte[] Bytes(float value) => throw null!;
                    [JsTemplate("[...new Uint8Array(new Float64Array([{0}]).buffer)]")] private static byte[] Bytes(double value) => throw null!;
                    public static byte[] GetBytes(float value) => float.IsNaN(value) ? new byte[] { 0, 0, 192, 255 } : Bytes(value);
                    public static byte[] GetBytes(double value) => double.IsNaN(value) ? new byte[] { 0, 0, 0, 0, 0, 0, 248, 255 } : Bytes(value);
                    public static long DoubleToInt64Bits(double value) => unchecked((long)Read(GetBytes(value)));
                    public static ulong DoubleToUInt64Bits(double value) => Read(GetBytes(value));
                    public static int SingleToInt32Bits(float value) => unchecked((int)Read(GetBytes(value)));
                    public static uint SingleToUInt32Bits(float value) => (uint)Read(GetBytes(value));
                    public static double Int64BitsToDouble(long value) => Double(GetBytes(value));
                    public static double UInt64BitsToDouble(ulong value) => Double(GetBytes(value));
                    public static float Int32BitsToSingle(int value) => Single(GetBytes(value));
                    public static float UInt32BitsToSingle(uint value) => Single(GetBytes(value));
                    [JsTemplate("new Float32Array(new Uint8Array({0}).buffer)[0]")] private static float Single(byte[] value) => throw null!;
                    [JsTemplate("new Float64Array(new Uint8Array({0}).buffer)[0]")] private static double Double(byte[] value) => throw null!;
                    private static byte[] Part(byte[] value, int startIndex, int size)
                    {
                        ArgumentNullException.ThrowIfNull(value);
                        if (startIndex < 0 || startIndex >= value.Length) throw new ArgumentOutOfRangeException(nameof(startIndex), "Index was out of range. Must be non-negative and less than the size of the collection.");
                        if (startIndex > value.Length - size) throw new ArgumentException("The array starting from the specified index is not long enough to read a value of the specified type.", nameof(value));
                        var part = new byte[size];
                        for (var i = 0; i < size; i++) part[i] = value[startIndex + i];
                        return part;
                    }
                    private static byte[] Part(ReadOnlySpan<byte> value, int size)
                    {
                        if (value.Length < size) throw new ArgumentOutOfRangeException(nameof(value));
                        var part = new byte[size];
                        for (var i = 0; i < size; i++) part[i] = value[i];
                        return part;
                    }
                    private static ulong Read(byte[] part) { ulong all = 0; for (var i = part.Length - 1; i >= 0; i--) all = all << 8 | part[i]; return all; }
                    public static bool ToBoolean(byte[] value, int startIndex) => Part(value, startIndex, 1)[0] != 0;
                    public static char ToChar(byte[] value, int startIndex) => (char)Read(Part(value, startIndex, 2));
                    public static short ToInt16(byte[] value, int startIndex) => unchecked((short)Read(Part(value, startIndex, 2)));
                    public static ushort ToUInt16(byte[] value, int startIndex) => (ushort)Read(Part(value, startIndex, 2));
                    public static int ToInt32(byte[] value, int startIndex) => unchecked((int)Read(Part(value, startIndex, 4)));
                    public static uint ToUInt32(byte[] value, int startIndex) => (uint)Read(Part(value, startIndex, 4));
                    public static long ToInt64(byte[] value, int startIndex) => unchecked((long)Read(Part(value, startIndex, 8)));
                    public static ulong ToUInt64(byte[] value, int startIndex) => Read(Part(value, startIndex, 8));
                    public static float ToSingle(byte[] value, int startIndex) => Single(Part(value, startIndex, 4));
                    public static double ToDouble(byte[] value, int startIndex) => Double(Part(value, startIndex, 8));
                    public static bool ToBoolean(ReadOnlySpan<byte> value) => Part(value, 1)[0] != 0;
                    public static char ToChar(ReadOnlySpan<byte> value) => (char)Read(Part(value, 2));
                    public static short ToInt16(ReadOnlySpan<byte> value) => unchecked((short)Read(Part(value, 2)));
                    public static ushort ToUInt16(ReadOnlySpan<byte> value) => (ushort)Read(Part(value, 2));
                    public static int ToInt32(ReadOnlySpan<byte> value) => unchecked((int)Read(Part(value, 4)));
                    public static uint ToUInt32(ReadOnlySpan<byte> value) => (uint)Read(Part(value, 4));
                    public static long ToInt64(ReadOnlySpan<byte> value) => unchecked((long)Read(Part(value, 8)));
                    public static ulong ToUInt64(ReadOnlySpan<byte> value) => Read(Part(value, 8));
                    public static float ToSingle(ReadOnlySpan<byte> value) => Single(Part(value, 4));
                    public static double ToDouble(ReadOnlySpan<byte> value) => Double(Part(value, 8));
                }
                """),
            ["Days"] = (new[] { "'System.TimeOnly.", "'System.DateTime.ToOADate'", "'System.DateTime.FromOADate'" }, """
                public static class System_TimeOnly
                {
                    public static TimeOnly Add(TimeOnly self, TimeSpan value, out int wrappedDays)
                    {
                        long ticks = self.Ticks + value.Ticks % TimeSpan.TicksPerDay, days = value.Ticks / TimeSpan.TicksPerDay;
                        if (ticks < 0) { days--; ticks += TimeSpan.TicksPerDay; } else if (ticks >= TimeSpan.TicksPerDay) { days++; ticks -= TimeSpan.TicksPerDay; }
                        wrappedDays = (int)days;
                        return new TimeOnly(ticks);
                    }
                    public static TimeOnly AddHours(TimeOnly self, double value, out int wrappedDays) => Add(self, new TimeSpan((long)(value * TimeSpan.TicksPerHour)), out wrappedDays);
                    public static TimeOnly AddMinutes(TimeOnly self, double value, out int wrappedDays) => Add(self, new TimeSpan((long)(value * TimeSpan.TicksPerMinute)), out wrappedDays);
                }
                public static class System_DateTime
                {
                    private const long Day = 86400000, From = 693593L * TimeSpan.TicksPerDay;
                    public static double ToOADate(DateTime self)
                    {
                        var value = self.Ticks;
                        if (value == 0) return 0.0;
                        if (value < TimeSpan.TicksPerDay) value += From;
                        if (value < 36159L * TimeSpan.TicksPerDay) throw new OverflowException("Not a legal OleAut date.");
                        var millis = (value - From) / TimeSpan.TicksPerMillisecond;
                        if (millis < 0) { var rest = millis % Day; if (rest != 0) millis -= (Day + rest) * 2; }
                        return (double)millis / Day;
                    }
                    public static DateTime FromOADate(double d)
                    {
                        if (!(d < 2958466.0 && d > -657435.0)) throw new ArgumentException("Not a legal OleAut date.");
                        var millis = (long)(d * Day + (d >= 0 ? 0.5 : -0.5));
                        if (millis < 0) millis -= millis % Day * 2;
                        return new DateTime((millis + From / TimeSpan.TicksPerMillisecond) * TimeSpan.TicksPerMillisecond);
                    }
                }
                """),
            ["Nullable"] = (new[] { "'System.Nullable." }, """
                public static class System_Nullable
                {
                    public static int Compare<T>(T? n1, T? n2) where T : struct => n1.HasValue ? n2.HasValue ? Comparer<T>.Default.Compare(n1.Value, n2.Value) : 1 : n2.HasValue ? -1 : 0;
                    public static bool Equals<T>(T? n1, T? n2) where T : struct => n1.HasValue ? n2.HasValue && EqualityComparer<T>.Default.Equals(n1.Value, n2.Value) : !n2.HasValue;
                }
                """),
            ["Debug"] = (new[] { "'System.Diagnostics.Debug.", "'System.Diagnostics.Trace." }, """
                public static class System_Diagnostics_Debug
                {
                    [JsTemplate("console.debug({0} ?? \"\")")] public static void WriteLine(string? message) => throw null!;
                    [JsTemplate("console.debug({0} ?? \"\")")] public static void Write(string? message) => throw null!;
                    [JsTemplate("console.assert({0})")] public static void Assert(bool condition) => throw null!;
                    [JsTemplate("console.assert({0}, {1} ?? \"\")")] public static void Assert(bool condition, string? message) => throw null!;
                    [JsTemplate("console.assert(false, {0} ?? \"\")")] public static void Fail(string? message) => throw null!;
                }
                public static class System_Diagnostics_Trace
                {
                    [JsTemplate("console.debug({0} ?? \"\")")] public static void WriteLine(string? message) => throw null!;
                }
                """),
            // Collections and texts .NET's JSON reads as themselves: made of the list, dictionary or string the JSON is, and back (see JsTranslator.JsonForm).
            ["Json"] = (new[] { JsonAsked, "System.Uri", "System.Version" }, """
                public static class JsonForms
                {
                    public static System.Collections.Generic.HashSet<T>? System_Collections_Generic_HashSet_1<T>(List<T>? made) => made == null ? null : new System.Collections.Generic.HashSet<T>(made);
                    public static System.Collections.Generic.ISet<T>? System_Collections_Generic_ISet_1<T>(List<T>? made) => made == null ? null : new HashSet<T>(made);
                    public static System.Collections.Generic.SortedSet<T>? System_Collections_Generic_SortedSet_1<T>(List<T>? made) => made == null ? null : new System.Collections.Generic.SortedSet<T>(made);
                    public static System.Collections.Generic.Queue<T>? System_Collections_Generic_Queue_1<T>(List<T>? made) => made == null ? null : new System.Collections.Generic.Queue<T>(made);
                    public static System.Collections.Generic.Stack<T>? System_Collections_Generic_Stack_1<T>(List<T>? made) => made == null ? null : new System.Collections.Generic.Stack<T>(made);
                    public static System.Collections.Generic.LinkedList<T>? System_Collections_Generic_LinkedList_1<T>(List<T>? made) => made == null ? null : new System.Collections.Generic.LinkedList<T>(made);
                    public static System.Collections.ObjectModel.Collection<T>? System_Collections_ObjectModel_Collection_1<T>(List<T>? made) => made == null ? null : Filled(new System.Collections.ObjectModel.Collection<T>(), made);
                    public static System.Collections.ObjectModel.ObservableCollection<T>? System_Collections_ObjectModel_ObservableCollection_1<T>(List<T>? made) => made == null ? null : Filled(new System.Collections.ObjectModel.ObservableCollection<T>(), made);
                    public static System.Collections.Generic.SortedDictionary<TKey, TValue>? System_Collections_Generic_SortedDictionary_2<TKey, TValue>(Dictionary<TKey, TValue>? made) where TKey : notnull => made == null ? null : new System.Collections.Generic.SortedDictionary<TKey, TValue>(made);
                    public static System.Collections.Generic.SortedList<TKey, TValue>? System_Collections_Generic_SortedList_2<TKey, TValue>(Dictionary<TKey, TValue>? made) where TKey : notnull => made == null ? null : new System.Collections.Generic.SortedList<TKey, TValue>(made);
                    public static System.Collections.Immutable.ImmutableList<T>? System_Collections_Immutable_ImmutableList_1<T>(List<T>? made) => made == null ? null : System.Collections.Immutable.ImmutableList.CreateRange(made);
                    public static System.Collections.Immutable.ImmutableHashSet<T>? System_Collections_Immutable_ImmutableHashSet_1<T>(List<T>? made) => made == null ? null : System.Collections.Immutable.ImmutableHashSet.CreateRange(made);
                    public static System.Collections.Immutable.ImmutableSortedSet<T>? System_Collections_Immutable_ImmutableSortedSet_1<T>(List<T>? made) => made == null ? null : System.Collections.Immutable.ImmutableSortedSet.CreateRange(made);
                    public static System.Collections.Immutable.ImmutableQueue<T>? System_Collections_Immutable_ImmutableQueue_1<T>(List<T>? made) => made == null ? null : System.Collections.Immutable.ImmutableQueue.CreateRange(made);
                    public static System.Collections.Immutable.ImmutableStack<T>? System_Collections_Immutable_ImmutableStack_1<T>(List<T>? made) => made == null ? null : System.Collections.Immutable.ImmutableStack.CreateRange(made);
                    public static System.Collections.Immutable.ImmutableDictionary<TKey, TValue>? System_Collections_Immutable_ImmutableDictionary_2<TKey, TValue>(Dictionary<TKey, TValue>? made) where TKey : notnull => made == null ? null : System.Collections.Immutable.ImmutableDictionary.CreateRange(made);
                    public static System.Collections.Immutable.ImmutableSortedDictionary<TKey, TValue>? System_Collections_Immutable_ImmutableSortedDictionary_2<TKey, TValue>(Dictionary<TKey, TValue>? made) where TKey : notnull => made == null ? null : System.Collections.Immutable.ImmutableSortedDictionary.CreateRange(made);
                    public static System.Collections.Immutable.ImmutableArray<T> System_Collections_Immutable_ImmutableArray_1<T>(List<T> made) => System.Collections.Immutable.ImmutableArray.CreateRange(made);
                    public static Uri? System_Uri(string? made) => made == null ? null : new Uri(made, UriKind.RelativeOrAbsolute);
                    [JsTemplate("(() => { throw $jsonNull({1}, {0}); })()")] private static Version NotOne(string path, string type) => throw null!;
                    public static Version? System_Version(string? made, string path, string type) => made == null ? null : made.Length > 0 && char.IsAsciiDigit(made[0]) && char.IsAsciiDigit(made[made.Length - 1]) && Version.TryParse(made, out var version) ? version : NotOne(path, type);
                    public static string? Text(Uri? value) => value?.OriginalString;
                    public static string? Text(Version? value) => value?.ToString();
                    private static C Filled<C, T>(C into, List<T> made) where C : System.Collections.ObjectModel.Collection<T> { foreach (var item in made) into.Add(item); return into; }
                    public static List<T>? Items<T>(IEnumerable<T>? value) => value == null ? null : new List<T>(value);
                    public static List<T> Items<T>(System.Collections.Immutable.ImmutableArray<T> value) => new List<T>(value);
                    public static Dictionary<TKey, TValue>? Pairs<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>>? value) where TKey : notnull
                    {
                        if (value == null) return null;
                        var made = new Dictionary<TKey, TValue>();
                        foreach (var pair in value) made.Add(pair.Key, pair.Value);
                        return made;
                    }
                }
                """),
            ["Tasks"] = (new[] { "'System.Threading.Tasks." }, """
                public static class System_Threading_Tasks_Task
                {
                    private static TaskCanceledException Stopped() => new TaskCanceledException();
                    [JsTemplate("{0}.then(() => 0, () => 0)")] internal static Task Settled(Task task) => throw null!;
                    internal static void Check(Task self, TaskContinuationOptions options)
                    {
                        if ((options & (self.IsFaulted ? TaskContinuationOptions.NotOnFaulted : self.IsCanceled ? TaskContinuationOptions.NotOnCanceled : TaskContinuationOptions.NotOnRanToCompletion)) != 0) throw Stopped();
                    }
                    public static Task ContinueWith(Task self, Action<Task> continuationAction) => ContinueWith(self, continuationAction, TaskContinuationOptions.None);
                    public static Task ContinueWith(Task self, Action<Task> continuationAction, TaskContinuationOptions continuationOptions) { ArgumentNullException.ThrowIfNull(continuationAction); return Next(self, continuationAction, continuationOptions); }
                    private static async Task Next(Task self, Action<Task> continuationAction, TaskContinuationOptions options) { await System_Threading_Tasks_Task.Settled(self); System_Threading_Tasks_Task.Check(self, options); continuationAction(self); }
                    public static Task<TResult> ContinueWith<TResult>(Task self, Func<Task, TResult> continuationFunction) => ContinueWith(self, continuationFunction, TaskContinuationOptions.None);
                    public static Task<TResult> ContinueWith<TResult>(Task self, Func<Task, TResult> continuationFunction, TaskContinuationOptions continuationOptions) { ArgumentNullException.ThrowIfNull(continuationFunction); return Next(self, continuationFunction, continuationOptions); }
                    private static async Task<TResult> Next<TResult>(Task self, Func<Task, TResult> continuationFunction, TaskContinuationOptions options) { await System_Threading_Tasks_Task.Settled(self); System_Threading_Tasks_Task.Check(self, options); return continuationFunction(self); }
                    public static Task WaitAsync(Task self, TimeSpan timeout) => WaitAsync(self, timeout, default);
                    public static Task WaitAsync(Task self, System.Threading.CancellationToken cancellationToken) => WaitAsync(self, TimeSpan.FromMilliseconds(-1), cancellationToken);
                    public static Task WaitAsync(Task self, TimeSpan timeout, System.Threading.CancellationToken cancellationToken)
                    {
                        var wait = timeout.TotalMilliseconds;
                        if (wait < -1 || wait > 4294967294.0) throw new ArgumentOutOfRangeException(nameof(timeout));
                        return Wait(self, (long)wait, cancellationToken);
                    }
                    private static async Task Wait(Task self, long wait, System.Threading.CancellationToken cancellationToken)
                    {
                        using var end = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        var stopped = Task.Delay(TimeSpan.FromMilliseconds(wait), end.Token);
                        if (await Task.WhenAny(self, stopped) == self) { end.Cancel(); await self; return; }
                        if (cancellationToken.IsCancellationRequested) throw Stopped();
                        throw new TimeoutException("The operation has timed out.");
                    }
                    public static async Task Run(Action action) { ArgumentNullException.ThrowIfNull(action); await Task.Yield(); action(); }
                    public static async Task Run(Action action, System.Threading.CancellationToken cancellationToken) { ArgumentNullException.ThrowIfNull(action); if (!cancellationToken.IsCancellationRequested) await Task.Yield(); if (cancellationToken.IsCancellationRequested) throw Stopped(); action(); }
                    public static async Task<TResult> Run<TResult>(Func<TResult> function) { ArgumentNullException.ThrowIfNull(function); await Task.Yield(); return function(); }
                    public static async Task<TResult> Run<TResult>(Func<TResult> function, System.Threading.CancellationToken cancellationToken) { ArgumentNullException.ThrowIfNull(function); if (!cancellationToken.IsCancellationRequested) await Task.Yield(); if (cancellationToken.IsCancellationRequested) throw Stopped(); return function(); }
                    public static async Task Run(Func<Task?> function) { ArgumentNullException.ThrowIfNull(function); await Task.Yield(); await (function() ?? throw Stopped()); }
                    public static async Task Run(Func<Task?> function, System.Threading.CancellationToken cancellationToken) { ArgumentNullException.ThrowIfNull(function); if (!cancellationToken.IsCancellationRequested) await Task.Yield(); if (cancellationToken.IsCancellationRequested) throw Stopped(); await (function() ?? throw Stopped()); }
                    public static async Task<TResult> Run<TResult>(Func<Task<TResult>?> function) { ArgumentNullException.ThrowIfNull(function); await Task.Yield(); return await (function() ?? throw Stopped()); }
                    public static async Task<TResult> Run<TResult>(Func<Task<TResult>?> function, System.Threading.CancellationToken cancellationToken) { ArgumentNullException.ThrowIfNull(function); if (!cancellationToken.IsCancellationRequested) await Task.Yield(); if (cancellationToken.IsCancellationRequested) throw Stopped(); return await (function() ?? throw Stopped()); }
                }
                public static class System_Threading_Tasks_Task_1
                {
                    public static Task ContinueWith<TResult>(Task<TResult> self, Action<Task<TResult>> continuationAction) => ContinueWith(self, continuationAction, TaskContinuationOptions.None);
                    public static Task ContinueWith<TResult>(Task<TResult> self, Action<Task<TResult>> continuationAction, TaskContinuationOptions continuationOptions) { ArgumentNullException.ThrowIfNull(continuationAction); return Next(self, continuationAction, continuationOptions); }
                    private static async Task Next<TResult>(Task<TResult> self, Action<Task<TResult>> continuationAction, TaskContinuationOptions options) { await System_Threading_Tasks_Task.Settled(self); System_Threading_Tasks_Task.Check(self, options); continuationAction(self); }
                    public static Task<TNewResult> ContinueWith<TResult, TNewResult>(Task<TResult> self, Func<Task<TResult>, TNewResult> continuationFunction) => ContinueWith(self, continuationFunction, TaskContinuationOptions.None);
                    public static Task<TNewResult> ContinueWith<TResult, TNewResult>(Task<TResult> self, Func<Task<TResult>, TNewResult> continuationFunction, TaskContinuationOptions continuationOptions) { ArgumentNullException.ThrowIfNull(continuationFunction); return Next(self, continuationFunction, continuationOptions); }
                    private static async Task<TNewResult> Next<TResult, TNewResult>(Task<TResult> self, Func<Task<TResult>, TNewResult> continuationFunction, TaskContinuationOptions options) { await System_Threading_Tasks_Task.Settled(self); System_Threading_Tasks_Task.Check(self, options); return continuationFunction(self); }
                    public static async Task<TResult> WaitAsync<TResult>(Task<TResult> self, TimeSpan timeout) { await System_Threading_Tasks_Task.WaitAsync(self, timeout); return await self; }
                    public static async Task<TResult> WaitAsync<TResult>(Task<TResult> self, System.Threading.CancellationToken cancellationToken) { await System_Threading_Tasks_Task.WaitAsync(self, cancellationToken); return await self; }
                    public static async Task<TResult> WaitAsync<TResult>(Task<TResult> self, TimeSpan timeout, System.Threading.CancellationToken cancellationToken) { await System_Threading_Tasks_Task.WaitAsync(self, timeout, cancellationToken); return await self; }
                }
                public static class System_Threading_Tasks_Parallel
                {
                    public static async Task ForEachAsync<TSource>(IEnumerable<TSource> source, Func<TSource, System.Threading.CancellationToken, ValueTask> body) { foreach (var item in source) await body(item, default); }
                }
                """),
        };
    }
}
