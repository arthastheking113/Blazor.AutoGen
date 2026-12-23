using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Text;

namespace Blazor.AutoGen.Browser
{
    /// <summary>
    /// The JavaScript a member of a browser type becomes when a <see cref="ClientOnlyAttribute"/> method uses it.
    /// <c>{this}</c> is the object it's called on, <c>{0}</c>, <c>{1}</c>... its arguments in parameter order (a
    /// <c>params</c> array is one argument, a JavaScript array). On a property, the template is read and assigned.
    /// </summary>
    /// <example><c>[JsTemplate("navigator.clipboard.writeText({0})")] public static Task WriteText(string text)</c></example>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Constructor, Inherited = false)]
    public sealed class JsTemplateAttribute : Attribute
    {
        /// <param name="template">The JavaScript, with <c>{this}</c> and <c>{0}</c>, <c>{1}</c>... placeholders.</param>
        public JsTemplateAttribute(string template) => Template = template;

        /// <summary>The JavaScript, with <c>{this}</c> and <c>{0}</c>, <c>{1}</c>... placeholders.</summary>
        public string Template { get; }
    }

    /// <summary>
    /// Marks a type as a JavaScript object for <see cref="ClientOnlyAttribute"/> methods: a member without a
    /// <see cref="JsTemplateAttribute"/> is used by its name in camelCase (<c>TextContent</c> is <c>textContent</c>).
    /// Its .NET members are never called; write them as <c>throw null!</c>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class BrowserTypeAttribute : Attribute
    {
    }

    /// <summary>
    /// Writes .NET values as JavaScript literals, for the generated <c>Js</c> helpers of
    /// <see cref="ClientOnlyAttribute"/> classes. Not for your code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class JsLiteral
    {
        /// <summary>A JavaScript string literal, or <c>null</c>.</summary>
        public static string String(string? value)
        {
            if (value is null) return "null";
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    // '<' keeps "</script>" and "<!--" harmless anywhere the call is written; '&' and '\'' keep it
                    // the same text when it ends up in an attribute or a single-quoted context.
                    case '<': case '>': case '&': case '\'':
                    case (char)0x2028: case (char)0x2029:
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); break;
                    default:
                        if (c < ' ' || c == '\u007f' || char.IsSurrogate(c)) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        /// <summary>A one-character JavaScript string, or <c>null</c>.</summary>
        public static string Char(char? value) => value is { } c ? String(c.ToString()) : "null";

        /// <summary><c>true</c>, <c>false</c> or <c>null</c>.</summary>
        public static string Bool(bool? value) => value is null ? "null" : value.Value ? "true" : "false";

        /// <summary>A long, as the BigInt a [ClientOnly] method takes.</summary>
        public static string BigInt(long? value) => value is { } v ? "(" + v.ToString(CultureInfo.InvariantCulture) + "n)" : "null";

        /// <summary>A ulong, as the BigInt a [ClientOnly] method takes.</summary>
        public static string BigInt(ulong? value) => value is { } v ? v.ToString(CultureInfo.InvariantCulture) + "n" : "null";

        /// <summary>A JavaScript number, or <c>null</c>.</summary>
        public static string Number(long? value) => value is { } v ? "(" + v.ToString(CultureInfo.InvariantCulture) + ")" : "null";

        /// <summary>A JavaScript number, or <c>null</c>.</summary>
        public static string Number(ulong? value) => value is { } v ? v.ToString(CultureInfo.InvariantCulture) : "null";

        /// <summary>A JavaScript number (<c>NaN</c> and <c>Infinity</c> included), or <c>null</c>.</summary>
        public static string Number(double? value)
        {
            if (value is not { } v) return "null";
            if (double.IsNaN(v)) return "NaN";
            if (double.IsPositiveInfinity(v)) return "Infinity";
            if (double.IsNegativeInfinity(v)) return "(-Infinity)";
            return "(" + v.ToString("R", CultureInfo.InvariantCulture) + ")";
        }

        /// <summary>An enum's numeric value, or <c>null</c>.</summary>
        public static string Enum(Enum? value) =>
            value is null ? "null" : "(" + Convert.ToDecimal(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) + ")";

        /// <summary>A JavaScript array of the items, each written by <paramref name="item"/>, or <c>null</c>.</summary>
        public static string Array<T>(IEnumerable<T>? values, Func<T, string> item)
        {
            if (values is null) return "null";
            var sb = new StringBuilder("[");
            var first = true;
            foreach (var v in values)
            {
                if (!first) sb.Append(',');
                sb.Append(item(v));
                first = false;
            }
            return sb.Append(']').ToString();
        }
    }

    internal static class Browser
    {
        public static Exception Only() =>
            new NotSupportedException("This member runs in the browser only, in a [ClientOnly] method translated to JavaScript.");
    }
}
