using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Blazor.AutoGen.Generator
{
    // Small members of .NET that everyday code calls: argument checks, enums' helpers, a nullable's own members, parsing
    // by a NumberStyles, and .NET's methods passed around (texts.Where(string.IsNullOrEmpty)).
    internal sealed partial class JsTranslator
    {
        private static readonly Dictionary<string, string> Simple = new(StringComparer.Ordinal)
        {
            ["System.Delegate.GetInvocationList()"] = "$calls({this}).slice()",
            ["System.MulticastDelegate.GetInvocationList()"] = "$calls({this}).slice()",
            ["System.Exception.GetBaseException()"] = "$baseError({this})",
            ["System.AggregateException.GetBaseException()"] = "$baseError({this})",
            ["System.Collections.Generic.List<T>.AsReadOnly()"] = "$roOf({this})",
            ["System.Math.DivRem(int, int)"] = "(($a, $b) => ({ Item1: $div($a, $b), Item2: $mod($a, $b) }))({0}, {1})",
            ["System.Math.BigMul(int, int)"] = "(BigInt({0}) * BigInt({1}))",
            ["System.Convert.ToInt32(double)"] = "$toInt32({0})",
            ["System.Convert.ToInt32(float)"] = "$toInt32({0})",
            ["System.Convert.ToInt32(string, int)"] = "$fromBase({0}, {1}, 32)",
            ["System.Convert.ToByte(string, int)"] = "(($s, $b) => { const $n = $fromBase($s, $b, 32); if ($n < 0 && $b === 10) throw new Error(\"The string was being parsed as an unsigned number and could not have a negative sign.\"); if ($n < 0 || $n > 255) throw $tooBig(\"Byte\"); return $n; })({0}, {1})",
            ["System.Convert.ToString(int, int)"] = "$toBase({0}, {1}, 32)",
            ["System.Convert.ToHexStringLower(byte[])"] = "$notNull({0}, \"inArray\").map($b => $b.toString(16).padStart(2, \"0\")).join(\"\")",
            ["System.Convert.ToHexStringLower(System.ReadOnlySpan<byte>)"] = "({0} ?? []).map($b => $b.toString(16).padStart(2, \"0\")).join(\"\")",
            ["System.Convert.ToHexString(byte[])"] = "$notNull({0}, \"inArray\").map($b => $b.toString(16).padStart(2, \"0\")).join(\"\").toUpperCase()",
            ["System.Convert.ToHexString(System.ReadOnlySpan<byte>)"] = "({0} ?? []).map($b => $b.toString(16).padStart(2, \"0\")).join(\"\").toUpperCase()",
            ["System.BitConverter.ToString(byte[])"] = "$notNull({0}, \"value\").map($b => $b.toString(16).padStart(2, \"0\")).join(\"-\").toUpperCase()",
            ["System.Convert.FromHexString(string)"] = "$fromHex({0})",
            ["System.Math.CopySign(double, double)"] = "(($x, $y) => ($signed($y) ? -1 : 1) * Math.abs($x))({0}, {1})",
            ["System.Math.ILogB(double)"] = "$ilogb({0})",
            ["System.Math.ScaleB(double, int)"] = "$scaleb({0}, {1})",
            ["System.Math.BitIncrement(double)"] = "$nextUp({0})",
            ["System.Math.BitDecrement(double)"] = "(-$nextUp(-({0})))",
            ["double.IsNegative(double)"] = "$signed({0})",
            ["double.IsFinite(double)"] = "Number.isFinite({0})",
            ["double.IsInfinity(double)"] = "(Math.abs({0}) === Infinity)",
            ["double.IsPositiveInfinity(double)"] = "({0} === Infinity)",
            ["double.IsNegativeInfinity(double)"] = "({0} === -Infinity)",
            ["System.Convert.ToBase64String(byte[])"] = "$base64({0})",
            ["System.Convert.ToBase64String(System.ReadOnlySpan<byte>, System.Base64FormattingOptions)"] = "$base64({0} ?? [], {1})",
            ["System.Convert.ToBase64String(byte[], System.Base64FormattingOptions)"] = "$base64({0}, {1})",
            ["System.Convert.FromBase64String(string)"] = "$unbase64({0})",
            ["double.IsInteger(double)"] = "Number.isInteger({0})",
            ["double.IsEvenInteger(double)"] = "({0} % 2 === 0)",
            ["double.IsOddInteger(double)"] = "(Math.abs({0} % 2) === 1)",
            ["double.IsNormal(double)"] = "(($x) => $x >= 2.2250738585072014e-308 && $x < Infinity)(Math.abs({0}))",
            ["double.IsSubnormal(double)"] = "(($x) => $x > 0 && $x < 2.2250738585072014e-308)(Math.abs({0}))",
            ["double.DegreesToRadians(double)"] = "({0} * 3.141592653589793 / 180)",
            ["double.RadiansToDegrees(double)"] = "({0} * 180 / 3.141592653589793)",
            ["int.PopCount(int)"] = "({0} >>> 0).toString(2).replace(/0/g, \"\").length",
            ["uint.PopCount(uint)"] = "({0} >>> 0).toString(2).replace(/0/g, \"\").length",
            ["System.Numerics.BitOperations.PopCount(uint)"] = "({0} >>> 0).toString(2).replace(/0/g, \"\").length",
            ["int.LeadingZeroCount(int)"] = "Math.clz32({0})",
            ["System.Numerics.BitOperations.LeadingZeroCount(uint)"] = "Math.clz32({0})",
            ["int.TrailingZeroCount(int)"] = "(($x) => $x ? 31 - Math.clz32($x & -$x) : 32)({0})",
            ["System.Numerics.BitOperations.TrailingZeroCount(int)"] = "(($x) => $x ? 31 - Math.clz32($x & -$x) : 32)({0})",
            ["System.Numerics.BitOperations.TrailingZeroCount(uint)"] = "(($x) => $x ? 31 - Math.clz32($x & -$x) : 32)({0})",
            ["int.IsPow2(int)"] = "(($x) => $x > 0 && ($x & $x - 1) === 0)({0})",
            ["System.Numerics.BitOperations.IsPow2(int)"] = "(($x) => $x > 0 && ($x & $x - 1) === 0)({0})",
            ["System.Numerics.BitOperations.Log2(uint)"] = "(31 - Math.clz32({0} | 1))",
            ["int.RotateLeft(int, int)"] = "(($x, $n) => $x << $n | $x >>> -$n)({0}, {1})",
            ["int.RotateRight(int, int)"] = "(($x, $n) => $x >>> $n | $x << -$n)({0}, {1})",
            ["System.Numerics.BitOperations.RotateLeft(uint, int)"] = "(($x, $n) => ($x << $n | $x >>> -$n) >>> 0)({0}, {1})",
            ["System.Numerics.BitOperations.RotateRight(uint, int)"] = "(($x, $n) => ($x >>> $n | $x << -$n) >>> 0)({0}, {1})",
            ["int.IsEvenInteger(int)"] = "({0} % 2 === 0)",
            ["int.IsOddInteger(int)"] = "({0} % 2 !== 0)",
            ["int.IsNegative(int)"] = "({0} < 0)",
            ["int.IsPositive(int)"] = "({0} >= 0)",
            ["string.ReplaceLineEndings()"] = "$lines({this}, \"\\n\")",
            ["string.ReplaceLineEndings(string)"] = "$lines({this}, $notNull({0}, \"replacementText\"))",
            ["System.Text.Encoding.UTF8"] = "$utf8",
            ["System.Text.Encoding.GetBytes(string)"] = "$self({this}).bytes($notNull({0}, \"s\"))",
            ["System.Text.Encoding.GetByteCount(string)"] = "$self({this}).bytes($notNull({0}, \"s\")).length",
            ["System.Text.Encoding.GetString(System.ReadOnlySpan<byte>)"] = "$self({this}).text({0})",
            ["System.Text.Encoding.GetString(byte[])"] = "$self({this}).text($notNull({0}, \"bytes\"))",
            ["System.Globalization.CultureInfo.DateTimeFormat"] = "$dates({this})",
            ["System.Globalization.DateTimeFormatInfo.InvariantInfo"] = "$dates(true)",
            ["System.Globalization.DateTimeFormatInfo.CurrentInfo"] = "$dates(false)",
            ["System.Globalization.DateTimeFormatInfo.GetDayName(System.DayOfWeek)"] = "$named({this}.days, {0}, 0, \"dayofweek\")",
            ["System.Globalization.DateTimeFormatInfo.GetAbbreviatedDayName(System.DayOfWeek)"] = "$named({this}.day3, {0}, 0, \"dayofweek\")",
            ["System.Globalization.DateTimeFormatInfo.GetMonthName(int)"] = "$named({this}.months, {0}, 1, \"month\")",
            ["System.Globalization.DateTimeFormatInfo.GetAbbreviatedMonthName(int)"] = "$named({this}.mon, {0}, 1, \"month\")",
            ["System.Globalization.DateTimeFormatInfo.DayNames"] = "{this}.days.slice()",
            ["System.Globalization.DateTimeFormatInfo.AbbreviatedDayNames"] = "{this}.day3.slice()",
            ["System.Globalization.DateTimeFormatInfo.MonthNames"] = "[...{this}.months, \"\"]",
            ["System.Globalization.DateTimeFormatInfo.AbbreviatedMonthNames"] = "[...{this}.mon, \"\"]",
            ["System.Convert.ToChar(int)"] = "$toChar({0})",
            ["string.Normalize()"] = "$self({this}).normalize()",
            ["string.Normalize(System.Text.NormalizationForm)"] = "$self({this}).normalize({ 1: \"NFC\", 2: \"NFD\", 5: \"NFKC\", 6: \"NFKD\" }[{0}])",
            ["string.IsNormalized()"] = "(($s) => $s.normalize() === $s)($self({this}))",
            ["System.Guid.Parse(string)"] = "$guidParse({0})",
            ["System.Guid.Parse(string, System.IFormatProvider)"] = "$guidParse({0})",
            ["System.Guid.ToString(string)"] = "$guidText({this}, {0})",
            ["System.Guid.CompareTo(System.Guid)"] = "Math.sign($ordinal({this}, {0}))",
            ["string.Insert(int, string)"] = "$strInsert({this}, {0}, {1})",
            ["string.Remove(int)"] = "$strRemove({this}, {0})",
            ["string.Remove(int, int)"] = "$strRemove({this}, {0}, {1})",
            ["string.ToCharArray()"] = "$self({this}).split(\"\")",
            ["string.Concat(string, string)"] = "[{0}, {1}].join(\"\")", // (a null is empty, as join has it)
            ["string.Concat(string, string, string)"] = "[{0}, {1}, {2}].join(\"\")",
            ["string.Concat(string, string, string, string)"] = "[{0}, {1}, {2}, {3}].join(\"\")",
            ["string.Concat(string[])"] = "$notNull({0}, \"values\").join(\"\")",
            ["string.Concat(System.ReadOnlySpan<string>)"] = "({0} ?? []).join(\"\")",
            ["string.Concat(System.Collections.Generic.IEnumerable<T>)"] = "[...$notNull({0}, \"values\")].join(\"\")", // (of chars: see Everyday)
            ["string.Concat(System.Collections.Generic.IEnumerable<string>)"] = "[...$notNull({0}, \"values\")].join(\"\")",
            ["System.Collections.Generic.List<T>.Reverse(int, int)"] = "$reverse({this}, {0}, {1})",
            ["bool.Parse(string)"] = "$parseBool({0})",
            ["System.Convert.ToInt32(string)"] = "(($s) => $s == null ? 0 : $parseInt($s))({0})",
            ["System.Convert.ToInt32(char)"] = "{0}.charCodeAt(0)",
            ["System.Convert.ToInt32(bool)"] = "({0} ? 1 : 0)",
            ["System.Convert.ToDouble(string)"] = "(($s) => $s == null ? 0 : $parseDouble($s))({0})",
            ["System.Convert.ToDouble(int)"] = "{0}",
            ["System.Convert.ToBoolean(int)"] = "({0} !== 0)",
            ["System.ArgumentNullException.ThrowIfNull(object, string)"] = "$notNull({0}, {1})",
            ["System.ArgumentException.ThrowIfNullOrEmpty(string, string)"] = "$nonEmpty({0}, {1})",
            ["System.ArgumentException.ThrowIfNullOrWhiteSpace(string, string)"] = "$nonBlank({0}, {1})",
        };

        // What's seen as an ICollection<T> or an IList<T>: a list, an array (whose length is fixed) or a set.
        // Whether a dictionary has a pair: its key, with that value. Null when values of that type aren't compared here.
        private string? PairFound(string d, string p, INamedTypeSymbol pair) => Equality(pair.TypeArguments[1]) is not (var by, null) ? null
            : d + ".has(" + p + ".key) && " + (by is null ? "$qSame(" + d + ".get(" + p + ".key), " + p + ".value)" : "(($k) => $k(" + d + ".get(" + p + ".key)) === $k(" + p + ".value))(" + by + ")");

        private string? AsCollection(IMethodSymbol d, IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv, Func<string> receiver)
        {
            // (A ReadOnlyCollection's Contains and IndexOf are its list's.)
            var view = !d.IsStatic && d.ContainingType.OriginalDefinition.ToDisplayString() == "System.Collections.ObjectModel.ReadOnlyCollection<T>";
            if (d.IsStatic || !view && d.ContainingType.OriginalDefinition.SpecialType is not (SpecialType.System_Collections_Generic_ICollection_T or SpecialType.System_Collections_Generic_IList_T) || m.ContainingType.TypeArguments[0] is not { } declared) return null;
            var of = inv.Expression is MemberAccessExpressionSyntax { Expression: var on } ? _model.GetTypeInfo(on, _ct).Type : inv.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault(c => c.WhenNotNull.Span.Contains(inv.Expression.SpanStart)) is { } within ? _model.GetTypeInfo(within.Expression, _ct).Type : null;
            if (!view && of?.OriginalDefinition.SpecialType is not (SpecialType.System_Collections_Generic_ICollection_T or SpecialType.System_Collections_Generic_IList_T) && !(of is not null && IsDictionary(of) && _compilation.ClassifyConversion(of, d.ContainingType).Exists | IsPair(declared))) return null;
            var item = Closed(declared);
            if (IsPair(item))
                return of is not null && IsDictionary(of) ? d.Name switch
                {
                    "Clear" => Wrap(receiver()) + ".clear()",
                    "Add" => "(($d, $p) => $d.put($p.key, $p.value, 1))($self(" + receiver() + "), " + Arguments(operation, inv)[0] + ")",
                    "Contains" or "Remove" when PairFound("$d", "$p", (INamedTypeSymbol)item) is { } found =>
                        "(($d, $p) => " + found + (d.Name == "Remove" ? " && $d.del($p.key)" : "") + ")($self(" + receiver() + "), " + Arguments(operation, inv)[0] + ")",
                    _ => null,
                } : null;
            string? key = null;
            if (d.Name is "Contains" or "Remove" or "IndexOf")
            {
                if (ByValue(item) is { } byValue) return Error(inv, byValue);
                key = EqualityKey(item);
            }
            var index = key is null ? "$indexOf($l, $x)" : "$vIndex($l, $x, " + key + ")";
            var (list, set) = d.Name switch
            {
                "Add" => ("$bump($grows($l)).push($x)", "Add(T)"),
                "Contains" => (index + " >= 0", "Contains(T)"),
                "Remove" => (key is null ? "$remove($grows($l), $x)" : "$vRemove($grows($l), $x, " + key + ")", "Remove(T)"),
                "Clear" => ("$bump($grows($l, 1)).splice(0)", "Clear()"),
                "IndexOf" => (index, null),
                "Insert" => ("$insert($grows($l), $x, $y)", null),
                "RemoveAt" => ("$removeAt($grows($l), $x)", null),
                _ => ((string?)null, (string?)null),
            };
            if (list is null) return null;
            var other = set is not null && Template("System.Collections.Generic.HashSet<T>." + set, out var ofSet) ? " : $l instanceof $Hash ? " + CallTemplate(ofSet!, "$l", d.Parameters.Length == 0 ? new List<string>() : new List<string> { "$x" }, inv) : "";
            return "(($l, $x, $y) => Array.isArray($l) ? " + list + other + " : " + (d.Name == "Contains" ? "$l.view ? (($l) => " + index + " >= 0)([...$l])" : "$l.view ? $noView($l)") + " : $throw($untold(\"what it is\")))(" + string.Join(", ", new[] { "$self(" + receiver() + ")" }.Concat(Arguments(operation, inv))) + ")";
        }

        // stream.ConfigureAwait(false), which is the stream, and Rows(5).WithCancellation(token): the token as the argument the method
        // has for it ([EnumeratorCancellation]), which is what .NET gives its value to. Null for another method.
        private string? Stream(IMethodSymbol d, InvocationExpressionSyntax inv)
        {
            // (stream.ConfigureAwait(false).WithCancellation(token) is the stream's.)
            var configured = d.Name == "WithCancellation" && d.ContainingType.Name == "ConfiguredCancelableAsyncEnumerable";
            if (!configured && d.ContainingType.ToDisplayString() != "System.Threading.Tasks.TaskAsyncEnumerableExtensions" || inv.Expression is not MemberAccessExpressionSyntax { Expression: var source } || inv.ArgumentList.Arguments.Count != 1) return null;
            if (d.Name == "ConfigureAwait") return Expr(source);
            while (configured && UnwrapParens(source) is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait", Expression: var within } }) source = within;
            if (d.Name != "WithCancellation" || UnwrapParens(source) is not InvocationExpressionSyntax call || _model.GetSymbolInfo(call, _ct).Symbol is not IMethodSymbol made || !IsAppCode(made.ContainingType) || !made.IsStatic || made.ReducedFrom is not null) return null;
            var takes = made.Parameters.FirstOrDefault(p => p.GetAttributes().Any(a => a.AttributeClass?.Name == "EnumeratorCancellationAttribute"));
            // (An iterator with nowhere for it doesn't see it.)
            if (takes is null) return made.IsAsync ? "(($s) => $s)(" + Expr(source) + ", " + Expr(inv.ArgumentList.Arguments[0].Expression) + ")" : null;
            if (takes.Ordinal != made.Parameters.Length - 1 || call.ArgumentList.Arguments.Count != takes.Ordinal || call.ArgumentList.Arguments.Any(a => a.NameColon is not null)) return null;
            var code = Expr(source);
            // (What was written is f(a, b): the token goes last.)
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, @"^[\w$.\[\]""]+\(") || code.StartsWith("$iterate(", StringComparison.Ordinal) || !code.EndsWith(")", StringComparison.Ordinal)) return null;
            var depth = 0;
            for (var i = code.IndexOf('('); i < code.Length; i++)
                if (code[i] == '"') { while (code[++i] != '"') if (code[i] == '\\') i++; }
                else if (code[i] == '(') depth++;
                else if (code[i] == ')' && --depth == 0 && i < code.Length - 1) return null;
            code = code.Substring(0, code.Length - 1);
            if (code.EndsWith("$noToken", StringComparison.Ordinal)) return code.Substring(0, code.Length - 8) + Expr(inv.ArgumentList.Arguments[0].Expression) + ")"; // (its default, written out)
            return code + (code.EndsWith("(", StringComparison.Ordinal) ? "" : ", ") + Expr(inv.ArgumentList.Arguments[0].Expression) + ")";
        }

        // Null when it's another member.
        private string? Everyday(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            var d = (m.ReducedFrom ?? m).OriginalDefinition;
            var key = Key(d);
            var bound = inv.Expression is MemberBindingExpressionSyntax;
            string Receiver() => bound ? _binding! : Wrap(Expr(((MemberAccessExpressionSyntax)inv.Expression).Expression));
            string Arg(int i) => ArgumentSyntaxFor(operation, i) is { } e ? Expr(e) : Error(inv, "unsupported argument");

            // An ISet<T>'s Contains and Remove are its ICollection<T>'s, which may be a list; this one is a HashSet.
            if (d.ContainingType.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_ICollection_T && d.Name is "Contains" or "Remove" or "Clear" && inv.Expression is MemberAccessExpressionSyntax { Expression: var set }
                && _model.GetTypeInfo(set, _ct).Type?.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.ISet<T>" && Template(key.Replace("ICollection<T>", "HashSet<T>"), out var ofSet))
                return CallTemplate(ofSet!, Receiver(), d.Parameters.Select((_, i) => Arg(i)).ToList(), inv);
            if (AsCollection(d, m, operation, inv, Receiver) is { } changed) return changed;
            if (Stream(d, inv) is { } stream) return stream;
            // n.GetValueOrDefault(), n.GetValueOrDefault(5), n.Equals(5) of a nullable.
            if (d.ContainingType.SpecialType == SpecialType.System_Nullable_T && inv.Expression is MemberAccessExpressionSyntax)
            {
                var type = ((INamedTypeSymbol)m.ContainingType).TypeArguments[0];
                if (d.Name == "GetValueOrDefault")
                {
                    var got = d.Parameters.Length == 0 ? "(" + Receiver() + " ?? " + Default(type, inv) + ")" : "(($v, $d) => $v ?? $d)(" + Receiver() + ", " + (ArgumentSyntaxFor(operation, 0) is { } other ? Value(other) : "null") + ")";
                    return IsStructDto(type) ? Copy(type, got) : got;
                }
                if (d.Name == "Equals" && ArgumentSyntaxFor(operation, 0) is { } to)
                {
                    if (IsNullLiteral(to)) return "(" + Receiver() + " == null)";
                    if (IsObject(TypeOf(to))) return "$oeq(" + Box(Receiver(), _compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(type)) + ", " + Expr(to) + ")";
                    if (_model.GetTypeInfo(to, _ct).Type is not { } given || !SymbolEqualityComparer.Default.Equals(Underlying(given), type)) return Error(to, "Equals with a value of another type isn't supported; convert it first");
                    var (by, why) = Equality(type);
                    if (why is not null) return Error(inv, why);
                    return "(($a, $b) => $a == null || $b == null ? $a == $b : " + (by is null ? "$qSame($a, $b)" : "(($k) => $k($a) === $k($b))(" + by + ")") + ")(" + Receiver() + ", " + Expr(to) + ")";
                }
            }

            // values.GetValue(i): the item as object.
            if (key == "System.Array.GetValue(int)" && !bound && _model.GetTypeInfo(((MemberAccessExpressionSyntax)inv.Expression).Expression, _ct).Type is { } holds)
                return holds is IArrayTypeSymbol { Rank: 1 } line ? (Held(Closed(line.ElementType), _compilation.ObjectType) ? Box("$at(" + Receiver() + ", " + Arg(0) + ")", line.ElementType) : "$at(" + Receiver() + ", " + Arg(0) + ")")
                    : holds is IArrayTypeSymbol ? null : "$at(" + Receiver() + ", " + Arg(0) + ")";
            if (d.ContainingType.ToDisplayString() == "System.ArgumentOutOfRangeException" && d.Name.StartsWith("ThrowIf", StringComparison.Ordinal))
            {
                var type = Closed(m.Parameters[0].Type);
                if (type.TypeKind == TypeKind.Enum || IsNullable(type) || IntRange(type) is null && !IsWide(type) && !IsReal(type)) return Error(inv, $"{d.Name} checks numbers here; write the if and the throw");
                var how = Str(d.Name.Substring(7));
                if (IntRange(type) is null) how = "[" + how + ", " + NumberText(type) + ", \"" + (IsReal(type) ? "f" : IsDecimalType(type) ? "d" : "") + "\"]";
                return "$throwIf(" + how + ", " + string.Join(", ", Arguments(operation, inv)) + ")";
            }

            // ObjectDisposedException.ThrowIf(_disposed, this), or of a typeof.
            if (d.ContainingType.ToDisplayString() == "System.ObjectDisposedException" && d.Name == "ThrowIf" && ArgumentSyntaxFor(operation, 1) is { } gone)
            {
                gone = UnwrapParens(gone);
                var typed = gone is TypeOfExpressionSyntax said ? _model.GetTypeInfo(said.Type, _ct).Type is { } whole && Closed(whole) is INamedTypeSymbol { IsGenericType: false } plain ? Str(ClrTypeName(plain)) : null
                    : _model.GetTypeInfo(gone, _ct).Type is { } its && Closed(its) is INamedTypeSymbol { IsGenericType: false } seen && !IsException(seen) ? KeyOfType(seen) : null;
                if (typed is null) return Error(inv, "the object's type isn't known by name here; write if (disposed) throw new ObjectDisposedException(name)");
                return "(($if, $o) => { if ($if) throw " + Typed("System.ObjectDisposedException", "new Error(\"Cannot access a disposed object.\\nObject name: '\" + " + Wrap(typed) + " + \"'.\")") + "; })(" + Arg(0) + ", " + (gone is TypeOfExpressionSyntax ? "null" : Expr(gone)) + ")";
            }

            if (d.ContainingType.SpecialType == SpecialType.System_Enum && (d.IsStatic && !(d.Name == "GetName" && d.IsGenericMethod) || d.Name == "HasFlag")) return EnumCall(m, d, operation, inv);

            if (d.Name is "Parse" or "TryParse" && d.Parameters.Length >= 2 && d.Parameters[1].Type.ToDisplayString() == "System.Globalization.NumberStyles") return ParseStyled(m, operation, inv);

            if (key == "string.Concat(System.Collections.Generic.IEnumerable<T>)" && !IsChar(m.TypeArguments[0]) && !IsString(m.TypeArguments[0]) && TextOf(m.TypeArguments[0]) is { Write: { } itemText })
                return "[...$notNull(" + Arg(0) + ", \"values\")].map($v => " + itemText + "($v)).join(\"\")";
            if (key == "string.Concat(System.Collections.Generic.IEnumerable<T>)" && !IsChar(m.TypeArguments[0]) && !IsString(m.TypeArguments[0])) return Error(inv, "write each item as text first: string.Concat(items.Select(x => x.ToString()))");
            if (d.Name == "Concat" && d.Parameters.Length == 1 && d.Parameters[0].Type is IArrayTypeSymbol { ElementType: var parts } && IsObject(parts) && operation?.Arguments.FirstOrDefault()?.ArgumentKind == ArgumentKind.Explicit)
                return "[...$notNull(" + Arg(0) + ", \"args\")].map($strs).join(\"\")";
            // string.Concat("a", 1, 'c'): each as + writes it.
            if (d.Name == "Concat" && d.ContainingType.SpecialType == SpecialType.System_String && (d.Parameters.All(p => p.Type.SpecialType == SpecialType.System_Object)
                || inv.ArgumentList.Arguments.Count > 3 && (ElementType(d.Parameters[0].Type) ?? (d.Parameters[0].Type as INamedTypeSymbol)?.TypeArguments.FirstOrDefault())?.SpecialType == SpecialType.System_Object))
                return "[" + string.Join(", ", inv.ArgumentList.Arguments.Select(a => Text(a.Expression))) + "].join(\"\")";
            // Convert.ToString(5): as its ToString().
            if (d.ContainingType.ToDisplayString() == "System.Convert" && d.Name == "ToString" && d.Parameters.Length == 1 && d.Parameters[0].Type.SpecialType is not SpecialType.System_Object && ArgumentSyntaxFor(operation, 0) is { } converted)
                return IsString(d.Parameters[0].Type) ? Expr(converted) : Text(converted); // (a null text stays null)
            if (d.Name == "CompareTo" && IsTuple(m.ContainingType) && ArgumentSyntaxFor(operation, 0) is { } tuple && !bound && Ordered(m.ContainingType, false) is null) return OwnOrder(m.ContainingType) + "(" + Receiver() + ", " + Expr(tuple) + ")";
            if (d.Name == "ToString" && d.Parameters.Length == 0 && d.ContainingType.ToDisplayString().StartsWith("System.Collections.Generic.KeyValuePair<", StringComparison.Ordinal) && TextOf(m.ContainingType) is { Write: { } pairText }) return pairText + "(" + Receiver() + ")";
            // byte.Parse, short.TryParse...: as a long, in the type's range.
            if (d.Name is "Parse" or "TryParse" && IntRange(d.ContainingType) is var (low, high) && d.ContainingType.SpecialType != SpecialType.System_Int32 && d.ContainingType.TypeKind != TypeKind.Enum && IsString(d.Parameters[0].Type)
                && (d.Name == "Parse" ? d.Parameters.Length == 1 || d.Parameters.Length == 2 && d.Parameters[1].Type.Name == "IFormatProvider" : d.Parameters.Length == 2 || d.Parameters.Length == 3 && d.Parameters[1].Type.Name == "IFormatProvider"))
            {
                var parse = "$parseSmall(" + Str(d.ContainingType.Name) + ", " + low.ToString(CultureInfo.InvariantCulture) + ", " + high.ToString(CultureInfo.InvariantCulture) + ")";
                var inv0 = d.Parameters.Any(p => p.Type.Name == "IFormatProvider") && ArgumentSyntaxFor(operation, 1) is { } by ? Provider(by) : "false";
                return d.Name == "Parse" ? parse + "(" + Arg(0) + ", " + inv0 + ")" : "$tryParse(" + parse + ", " + Arg(0) + ", " + inv0 + OutTarget(ArgumentSyntaxFor(operation, d.Parameters.Length - 1), inv) + ")";
            }
            if (d.ContainingType.SpecialType == SpecialType.System_Enum && d.Name == "GetName" && d.IsGenericMethod && Closed(m.TypeArguments[0]) is INamedTypeSymbol named && OneNameEach(named)) return "(" + EnumNames(named) + "[" + Arg(0) + "] ?? null)";
            if (d.ContainingType.SpecialType == SpecialType.System_Enum && !d.IsStatic) return EnumOwn(m, d, operation, inv);
            switch (key)
            {
                case "System.Math.DivRem(int, int, int)":
                    return "(($a, $b) => { const $r = $mod($a, $b); " + (OutTarget(ArgumentSyntaxFor(operation, 2), inv) is { Length: > 0 } rest ? "(" + rest.Substring(2) + ")($r); " : "") + "return $div($a, $b); })(" + Arg(0) + ", " + Arg(1) + ")";
                case "System.Array.Clear(System.Array)": case "System.Array.Clear(System.Array, int, int)":
                    return ArgumentSyntaxFor(operation, 0) is { } cleared && _model.GetTypeInfo(cleared, _ct).Type is IArrayTypeSymbol { Rank: 1 } emptied
                        ? "$clearArray(" + Expr(cleared) + ", () => (" + Default(emptied.ElementType, inv) + ")" + (d.Parameters.Length == 3 ? ", " + Arg(1) + ", " + Arg(2) : "") + ")" : null;
                case "System.Guid.TryParse(string, System.Guid)": case "System.Guid.TryParse(string, System.IFormatProvider, System.Guid)":
                    return "(($g) => { " + (OutTarget(ArgumentSyntaxFor(operation, d.Parameters.Length - 1), inv) is { Length: > 0 } guid ? "(" + guid.Substring(2) + ")($g ?? \"00000000-0000-0000-0000-000000000000\"); " : "") + "return $g != null; })($guidRead(" + Arg(0) + "))";
                case "System.Text.StringBuilder.AppendFormat(string, object)": case "System.Text.StringBuilder.AppendFormat(string, object, object)": case "System.Text.StringBuilder.AppendFormat(string, object, object, object)":
                case "System.Text.StringBuilder.AppendFormat(string, object[])": case "System.Text.StringBuilder.AppendFormat(string, System.ReadOnlySpan<object>)":
                case "System.Text.StringBuilder.AppendFormat(System.IFormatProvider, string, object)": case "System.Text.StringBuilder.AppendFormat(System.IFormatProvider, string, object, object)":
                case "System.Text.StringBuilder.AppendFormat(System.IFormatProvider, string, object, object, object)": case "System.Text.StringBuilder.AppendFormat(System.IFormatProvider, string, object[])":
                    return bound ? Error(inv, "'?.AppendFormat' isn't supported; test it for null first") : Receiver() + ".add(" + Format(m, operation, inv) + ")";
                case "System.Array.BinarySearch(T[], T)":
                    if (Ordered(m.TypeArguments[0], false) is { } unordered) return Error(inv, unordered);
                    return "$search($notNull(" + Arg(0) + ", \"array\"), " + Arg(1) + ", " + (OwnOrder(m.TypeArguments[0]) ?? "$compare") + ")";
                case "System.Collections.Generic.List<T>.BinarySearch(T)" when !bound:
                    if (Ordered(m.ContainingType.TypeArguments[0], false) is { } unlisted) return Error(inv, unlisted);
                    return "$search(" + Receiver() + ", " + Arg(0) + ", " + (OwnOrder(m.ContainingType.TypeArguments[0]) ?? "$compare") + ")";
                case "bool.TryParse(string, bool)":
                    return "$tryBool(" + Arg(0) + OutTarget(ArgumentSyntaxFor(operation, 1), inv) + ")";
                // Its key's value too, out of the dictionary: d.Remove(k, out var v).
                case "System.Collections.Generic.Dictionary<TKey, TValue>.Remove(TKey, TValue)" when !bound:
                    return "(($m, $k) => { const $ok = $m.tryGet($k" + (OutTarget(ArgumentSyntaxFor(operation, 1), inv) is { Length: > 0 } outTo
                        ? outTo + ", " + Default(((INamedTypeSymbol)m.ContainingType).TypeArguments[1], inv) : "") + "); $m.del($k); return $ok; })(" + Receiver() + ", " + Arg(0) + ")";
                case "System.Text.StringBuilder.AppendJoin(string, object[])" or "System.Text.StringBuilder.AppendJoin(char, object[])"
                    or "System.Text.StringBuilder.AppendJoin(string, System.ReadOnlySpan<object>)" or "System.Text.StringBuilder.AppendJoin(char, System.ReadOnlySpan<object>)" when !bound:
                {
                    // (Each as its own type writes itself; the items of an array of objects don't say theirs.)
                    if (operation?.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == 1) is not { ArgumentKind: not (ArgumentKind.Explicit or ArgumentKind.DefaultValue) } || inv.ArgumentList.Arguments.Any(x => x.NameColon is not null)) return null;
                    return Receiver() + ".add([" + string.Join(", ", inv.ArgumentList.Arguments.Skip(1).Select(x => Text(x.Expression))) + "].join(" + Wrap(Arg(0)) + " ?? \"\"))";
                }
                case "System.Text.StringBuilder.AppendJoin(string, string[])": case "System.Text.StringBuilder.AppendJoin(char, string[])":
                case "System.Text.StringBuilder.AppendJoin(string, System.ReadOnlySpan<string>)": case "System.Text.StringBuilder.AppendJoin(char, System.ReadOnlySpan<string>)":
                case "System.Text.StringBuilder.AppendJoin(string, System.Collections.Generic.IEnumerable<T>)": case "System.Text.StringBuilder.AppendJoin(char, System.Collections.Generic.IEnumerable<T>)":
                {
                    if (bound) return Error(inv, "'?.AppendJoin' isn't supported; test it for null first");
                    var item = ElementType(m.Parameters[1].Type) ?? m.Parameters[1].Type;
                    if (TextOf(item) is not { Write: { } write }) return Error(inv, TextOf(item).Why!);
                    var receiver = Receiver();
                    var args = Arguments(operation, inv);
                    return receiver + ".add([...$notNull(" + args[1] + ", \"values\")]" + (IsString(item) ? "" : ".map($v => " + write + "($v))") + ".join(" + Wrap(args[0]) + " ?? \"\"))";
                }
            }
            return null;
        }

        // An enum value's own ToString(format) and CompareTo.
        private string? EnumOwn(IMethodSymbol m, IMethodSymbol d, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            if (d.Name == "HasFlag" || inv.Expression is not MemberAccessExpressionSyntax { Expression: var value } || ArgumentSyntaxFor(operation, 0) is not { } given) return null;
            if (d.Name == "ToString" && d.Parameters.Length == 1 && _model.GetConstantValue(given, _ct) is { HasValue: true, Value: string spec }) return FormatNumber(value, spec, "false", inv);
            if (d.Name == "CompareTo" && IntRange(_model.GetTypeInfo(value, _ct).Type) is not null && SymbolEqualityComparer.Default.Equals(_model.GetTypeInfo(value, _ct).Type, _model.GetTypeInfo(given, _ct).Type))
                // (Of a small type, how far apart they are.)
                return _model.GetTypeInfo(value, _ct).Type is INamedTypeSymbol { EnumUnderlyingType.SpecialType: SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16 }
                    ? "(" + Wrap(Expr(value)) + " - " + Wrap(Expr(given)) + ")" : "$compare(" + Expr(value) + ", " + Expr(given) + ")";
            return null;
        }

        // An enum's members by name, its type's range and name: see $enumOf.
        private static string EnumTable(INamedTypeSymbol e)
        {
            string Number(long v) => v.ToString(CultureInfo.InvariantCulture);
            return "[{ " + string.Join(", ", e.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).Select(f => (f.Name, Value: Convert.ToInt64(f.ConstantValue, CultureInfo.InvariantCulture))).OrderBy(f => unchecked((ulong)f.Value)).Select(f => Str(f.Name) + ": " + Number(f.Value)))
                + " }, " + Number(IntRange(e)!.Value.Item1) + ", " + Number(IntRange(e)!.Value.Item2) + ", " + Str(e.EnumUnderlyingType!.Name) + "]";
        }

        // What the generic form gives, for one called with typeof(T).
        private string EnumList(INamedTypeSymbol listed, string name, InvocationExpressionSyntax inv) =>
            _compilation.GetSpecialType(SpecialType.System_Enum).GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(x => x.IsGenericMethod && x.Parameters.Length == 0) is { } generic
                ? EnumCall(generic.Construct(listed), generic, null, inv) : Error(inv, $"write Enum.{name}<{listed.Name}>()");

        // Enum.GetValues<T>(), GetNames<T>(), IsDefined(v), Parse<T>(s), TryParse<T>(s, out v), value.HasFlag(f).
        private string EnumCall(IMethodSymbol m, IMethodSymbol d, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            if (d.Name == "HasFlag" && inv.Expression is MemberAccessExpressionSyntax { Expression: var value } && ArgumentSyntaxFor(operation, 0) is { } flag)
            {
                var type = _model.GetTypeInfo(value, _ct).Type is { } enumeration ? Closed(enumeration) : null;
                if (IntRange(type) is null && WideEnum(type) is null || !SymbolEqualityComparer.Default.Equals(type, _model.GetTypeInfo(flag, _ct).Type is { } flags ? Closed(flags) : null)) return Error(inv, "HasFlag works here with a flag of the same enum");
                return (WideEnum(type) is not null ? "(($v, $f) => ($v & $f) === $f)(" : "(($v, $f) => ($v & $f) === ($f | 0))(") + Expr(value) + ", " + Expr(flag) + ")";
            }
            if (d.IsGenericMethod && Closed(m.TypeArguments[0]) is INamedTypeSymbol { TypeKind: TypeKind.Enum } e && IntRange(e) is not null)
            {
                // In .NET's order: by value, as unsigned; members of one value in no order that's promised.
                var members = e.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue)
                    .Select(f => (f.Name, Value: Convert.ToInt64(f.ConstantValue, CultureInfo.InvariantCulture))).OrderBy(f => unchecked((ulong)f.Value)).ToList();
                if (members.Select(f => f.Value).Distinct().Count() != members.Count && d.Name is not ("IsDefined" or "Parse" or "TryParse")) return Error(inv, $"'{e.Name}' has members of one value, whose order .NET doesn't promise; list them");
                string Number(long v) => v.ToString(CultureInfo.InvariantCulture);
                switch (d.Name, d.Parameters.Length)
                {
                    case ("GetValues", 0): return "[" + string.Join(", ", members.Select(f => Number(f.Value))) + "]";
                    case ("GetNames", 0): return "[" + string.Join(", ", members.Select(f => Str(f.Name))) + "]";
                    case ("IsDefined", 1): return "[" + string.Join(", ", members.Select(f => Number(f.Value)).Distinct()) + "].includes(" + string.Join(", ", Arguments(operation, inv)) + ")";
                    case ("Parse", 1 or 2) when IsString(d.Parameters[0].Type) && Case(1, out var ci):
                        return "$parseEnum(" + Table() + ", " + Given(0) + ", " + ci + ")";
                    case ("TryParse", 2 or 3) when IsString(d.Parameters[0].Type) && Case(d.Parameters.Length == 3 ? 1 : 9, out var ci):
                        return "$tryEnum(" + Table() + ", " + Given(0) + ", " + ci + OutTarget(ArgumentSyntaxFor(operation, d.Parameters.Length - 1), inv) + ")";
                }
                string Given(int i) => ArgumentSyntaxFor(operation, i) is { } x ? Expr(x) : Error(inv, "unsupported argument");
                bool Case(int at, out string how)
                {
                    how = "false";
                    if (at >= d.Parameters.Length || ArgumentSyntaxFor(operation, at) is not { } x) return true;
                    if (_model.GetConstantValue(x, _ct) is { HasValue: true, Value: bool constant }) { how = constant ? "true" : "false"; return true; }
                    how = Expr(x);
                    return true;
                }
                string Table() => EnumTable(e);
            }
            // Enum.GetValues(typeof(Color)), whose items are objects, and GetNames(typeof(Color)).
            if (d.Name is "GetValues" or "GetNames" && !d.IsGenericMethod && ArgumentSyntaxFor(operation, 0) is { } typed && UnwrapParens(typed) is TypeOfExpressionSyntax { Type: var named }
                && _model.GetTypeInfo(named, _ct).Type is { } asked && Closed(asked) is INamedTypeSymbol { TypeKind: TypeKind.Enum } listed && IntRange(listed) is not null
                )
            {
                var all = EnumList(listed, d.Name, inv);
                return d.Name == "GetNames" ? all : all + ".map($v => " + Box("$v", listed) + ")";
            }
            // Enum.Parse(typeof(Color), text) and the like: what the generic forms do, as objects.
            if (!d.IsGenericMethod && d.Parameters.Length > 1 && ArgumentSyntaxFor(operation, 0) is { } first && UnwrapParens(first) is TypeOfExpressionSyntax { Type: var naming }
                && _model.GetTypeInfo(naming, _ct).Type is { } about && Closed(about) is INamedTypeSymbol { TypeKind: TypeKind.Enum } x && IntRange(x) is not null)
            {
                string Arg(int i) => ArgumentSyntaxFor(operation, i) is { } a ? Expr(a) : Error(inv, "unsupported argument");
                var ignores = d.Parameters.FirstOrDefault(p => p.Name == "ignoreCase") is { } cased ? Arg(cased.Ordinal) : "false";
                // (What's given as an object: the enum's own value, or a number of the type under it.)
                var valued = ArgumentSyntaxFor(operation, 1) is { } second && _model.GetTypeInfo(second, _ct).Type is { } of ? Closed(of) : null;
                var number = SymbolEqualityComparer.Default.Equals(valued, x) || SymbolEqualityComparer.Default.Equals(valued, x.EnumUnderlyingType);
                var fields = x.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).ToList();
                var alike = $"'{x.Name}' has members of one value, whose order .NET doesn't promise; list them";
                var twice = fields.Select(f => f.ConstantValue).Distinct().Count() != fields.Count;
                switch (d.Name)
                {
                    // (As an object it says its name wherever it's written.)
                    case "Parse" or "TryParse" when twice && !(inv.Ancestors().SkipWhile(n => n is ParenthesizedExpressionSyntax).FirstOrDefault() is CastExpressionSyntax into && SymbolEqualityComparer.Default.Equals(_model.GetTypeInfo(into, _ct).Type, x)):
                        return Error(inv, $"'{x.Name}' has members of one value, and which name an object says isn't promised; write " + (d.Name == "Parse" ? $"({x.Name})Enum.Parse(...), or Enum.Parse<{x.Name}>(text)" : $"Enum.TryParse<{x.Name}>(text, out var value)"));
                    case "Parse" when IsString(d.Parameters[1].Type):
                        return Box("$parseEnum(" + EnumTable(x) + ", " + Arg(1) + ", " + ignores + ")", x);
                    case "TryParse" when IsString(d.Parameters[1].Type):
                        var to = OutTarget(ArgumentSyntaxFor(operation, d.Parameters.Length - 1), inv);
                        return "(($s, $c) => { let $r; const $k = $tryEnum(" + EnumTable(x) + ", $s, $c, $v => { $r = $v; }); " + (to.Length > 0 ? "(" + to.Substring(2) + ")($k ? " + Box("$r", x) + " : null); " : "") + "return $k; })(" + Arg(1) + ", " + ignores + ")";
                    case "GetName" when number:
                        if (twice) return Error(inv, alike);
                        return "(" + EnumNames(x) + "[" + Arg(1) + "] ?? null)";
                    case "IsDefined" when number || IsString(valued):
                        return "[" + string.Join(", ", fields.Select(f => number ? Convert.ToString(f.ConstantValue, CultureInfo.InvariantCulture)! : Str(f.Name)).Distinct()) + "].includes($notNull(" + Arg(1) + ", \"value\"))";
                    case "ToObject" when number || SymbolEqualityComparer.Default.Equals(d.Parameters[1].Type, x.EnumUnderlyingType):
                        return Box(Arg(1), x);
                    case "GetName" or "IsDefined" or "ToObject":
                        return Error(inv, $"'Enum.{d.Name}' takes a {x.Name} or its {x.EnumUnderlyingType!.ToDisplayString()} here; cast the value: ({x.Name})value");
                    case "Format":
                        return Error(inv, $"write (({x.Name})value).ToString(format)");
                }
            }
            return Error(inv, $"'Enum.{d.Name}' with these arguments isn't supported; the generic forms are, for an enum of int or smaller: Enum.GetValues<T>(), GetNames<T>(), IsDefined(value), Parse<T>(text), TryParse<T>(text, out var value)");
        }

        // int.Parse(s, NumberStyles.Integer, culture), double.TryParse(s, NumberStyles.Any, culture, out var d): the styles that
        // mean what the type's own Parse does; the others read what it doesn't, or refuse what it reads.
        private string ParseStyled(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            var type = m.ContainingType;
            var own = type.SpecialType switch { SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_UInt64 => 7, SpecialType.System_Double => 231, SpecialType.System_Decimal => 111, _ => -1 };
            if (IsString(m.Parameters[0].Type) && ArgumentSyntaxFor(operation, 1) is { } hexed && _model.GetConstantValue(hexed, _ct) is { HasValue: true, Value: 512 or 515 } hex && IntRange(type) is var (least, most))
            {
                var read = "$parseHex(" + Str(type.Name) + ", " + (least < 0 ? "true" : "false") + ", " + (most > ushort.MaxValue ? "32" : most > byte.MaxValue || most == short.MaxValue ? "16" : "8") + ", " + (hex.Value is 512 ? "true" : "false") + ")";
                var digits = ArgumentSyntaxFor(operation, 0) is { } hexText ? Expr(hexText) : Error(inv, "unsupported argument");
                return m.Name == "Parse" ? read + "(" + digits + ")" : "$tryParse(" + read + ", " + digits + ", false" + OutTarget(ArgumentSyntaxFor(operation, m.Parameters.Length - 1), inv) + ")";
            }
            if (own < 0 || !IsString(m.Parameters[0].Type)) return Error(inv, NotInBrowser(m));
            if (ArgumentSyntaxFor(operation, 1) is not { } styles || _model.GetConstantValue(styles, _ct) is not { HasValue: true, Value: int style } || style != own && !(style == 167 && own == 231))
                return Error(inv, $"'{type.Name}.{m.Name}' reads the style its own {m.Name} without one does here: NumberStyles.{(own == 7 ? "Integer" : own == 111 ? "Number" : "Float | NumberStyles.AllowThousands (or Float alone)")}");
            var last = m.Parameters.Length - 1;
            var provider = m.Parameters.FirstOrDefault(p => p.Name == "provider") is { } given && ArgumentSyntaxFor(operation, given.Ordinal) is { } culture && !IsNullLiteral(culture) ? Provider(culture) : "false";
            var parse = Parser(type) is var parser && parser == "$parseULong" ? "(($s, $i) => $parseLong($s, $i, true))" : parser;
            // (NumberStyles.Float: no group separators, a typed space among them.)
            if (style == 167) parse = "(($s, $i) => { if ($s != null && ($s.includes($culture($i).g) || /\\d\\s+\\d/.test($s))) throw $bad($s); return $parseDouble($s, $i); })";
            var text = ArgumentSyntaxFor(operation, 0) is { } input ? Expr(input) : Error(inv, "unsupported argument");
            if (m.Name == "Parse") return parse + "(" + text + ", " + provider + ")";
            var set = OutTarget(ArgumentSyntaxFor(operation, last), inv);
            if (IsWide(type) && set.Length > 0) set = ", $x => (" + set.Substring(2) + ")($x === 0 ? " + Default(type, inv) + " : $x)";
            return "$tryParse(" + parse + ", " + text + ", " + provider + set + ")";
        }

        private const string Unnamed = "an anonymous type's name is one the compiler makes up; use a class or a record";

        // x.GetType().Name, typeof(T).Name: the name of the type an object says it is, or of the only one it can be. Null for another member.
        private string? TypeName(IPropertySymbol p, ExpressionSyntax? receiver, SyntaxNode node)
        {
            if (p.Name != "Name" || p.ContainingType.ToDisplayString() is not ("System.Reflection.MemberInfo" or "System.Type") || receiver is null) return null;
            receiver = UnwrapParens(receiver);
            if (receiver is TypeOfExpressionSyntax of && _model.GetTypeInfo(of.Type, _ct).Type is { } written) return Closed(written) is INamedTypeSymbol n ? n.IsAnonymousType ? Error(node, Unnamed) : Str(n.MetadataName) : Error(node, "only a class's, a struct's or an enum's name can be asked for");
            if (receiver is not InvocationExpressionSyntax asked || _model.GetSymbolInfo(asked, _ct).Symbol is not IMethodSymbol { Name: "GetType", Parameters.Length: 0, IsStatic: false } get || !(get.ContainingType.SpecialType == SpecialType.System_Object || IsException(get.ContainingType))) return null;
            var value = (asked.Expression as MemberAccessExpressionSyntax)?.Expression; // (null: this object's own)
            var bound = asked.Expression is MemberBindingExpressionSyntax; // x?.GetType()
            if (bound ? _binding is null || _bindingType is null : value is null && asked.Expression is not SimpleNameSyntax) return null;
            if ((bound ? _bindingType : value is null ? asked.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } here ? _model.GetDeclaredSymbol(here, _ct) : null : _model.GetTypeInfo(value, _ct).Type) is not ITypeSymbol given || IsNullable(given) || !bound && value is null && _self is null) return null;
            var type = (Underlying(Closed(given)) ?? Closed(given)).WithNullableAnnotation(NullableAnnotation.None);
            if (type.IsAnonymousType) return Error(node, Unnamed);
            string Object() => bound ? _binding! : value is null ? _self! : Expr(value);
            if (IsObject(type)) return "$oname(" + Object() + ")";
            if (IsException(type)) return "$xt($self(" + Object() + ")).split(/[.+]/).pop()";
            if (type is INamedTypeSymbol app && IsAppCode(app) && (IsDto(app) || app.TypeKind == TypeKind.Interface))
            {
                var types = Tagged(app).Where(t => !t.IsAbstract).ToList();
                // (Other projects derive from it too: the object says.)
                if (_recording && app is { TypeKind: TypeKind.Class, IsSealed: false }) return "(($o) => $o[$ty] ? $oname($o) : " + Str(app.MetadataName) + ")($self(" + Object() + "))";
                if (app.TypeKind != TypeKind.Interface && !IsTagged(app)) NoteKinds(app, types);
                if (app.TypeKind != TypeKind.Interface && !IsTagged(app)) return "($self(" + Object() + "), " + Str(app.MetadataName) + ")";
                NoteKinds(app, types);
                if (types.Count > 0 && types.All(IsTagged)) return "({ " + string.Join(", ", types.Select(t => Str(Tag(t)) + ": " + Str(t.MetadataName))) + " })[$self(" + Object() + ")[$ty]" + (app.IsAbstract ? "" : " ?? " + Str(Tag(app))) + "]";
            }
            else if (type is INamedTypeSymbol { IsValueType: true, IsTupleType: false } or { SpecialType: SpecialType.System_String } && type is INamedTypeSymbol v) return "(" + (v.IsReferenceType || IsNullable(Closed(given)) ? "$self(" + Object() + ")" : Object()) + ", " + Str(v.MetadataName) + ")";
            return Error(node, $"a JavaScript value doesn't say which .NET type it is, and '{type.ToDisplayString()}' can be of several");
        }

        // a.GetType() == b.GetType(), x?.GetType() != typeof(Money): by the names their objects say. Null when one isn't known by name.
        private string? SameType(BinaryExpressionSyntax b)
        {
            if (b.Kind() is not (SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression) || TypeKey(UnwrapParens(b.Left)) is not { } left || TypeKey(UnwrapParens(b.Right)) is not { } right || left.Thrown != right.Thrown) return null;
            return "(" + left.Code() + (b.IsKind(SyntaxKind.EqualsExpression) ? " === " : " !== ") + right.Code() + ")";
        }

        // (Thrown: an exception, which says its name in its own way; null for a type's own name.)
        private (Func<string> Code, bool Thrown)? TypeKey(ExpressionSyntax e)
        {
            if (e is TypeOfExpressionSyntax of) return _model.GetTypeInfo(of.Type, _ct).Type is { } written && Closed(written) is INamedTypeSymbol { IsAnonymousType: false, IsUnboundGenericType: false } n && !Open(n) && !(IsException(n) && n.IsGenericType) ? (() => Str(IsException(n) ? ShortName(MetadataName(n)) : HeldAs(n)), IsException(n)) : null;
            var perhaps = e as ConditionalAccessExpressionSyntax;
            if ((perhaps?.WhenNotNull ?? e) is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } asked || _model.GetSymbolInfo(asked, _ct).Symbol is not IMethodSymbol { Name: "GetType", IsStatic: false } get || !(get.ContainingType.SpecialType == SpecialType.System_Object || IsException(get.ContainingType))) return null;
            var value = perhaps is not null ? asked.Expression is MemberBindingExpressionSyntax ? perhaps.Expression : null : (asked.Expression as MemberAccessExpressionSyntax)?.Expression;
            if (value is null && (perhaps is not null || asked.Expression is not SimpleNameSyntax || _self is null)) return null;
            if ((value is null ? asked.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } here ? _model.GetDeclaredSymbol(here, _ct) : null : _model.GetTypeInfo(value, _ct).Type) is not { } given) return null;
            var type = (Underlying(Closed(given)) ?? Closed(given)).WithNullableAnnotation(NullableAnnotation.None);
            return KeyOfType(type) is not { } key ? null : (() => "(($o) => " + (perhaps is null ? "" : "$o == null ? null : ") + key + ")(" + (value is null ? _self : perhaps is null ? "$self(" + Expr(value) + ")" : Expr(value)) + ")", IsException(type));
        }

        // The name of the type an object ($o) says it is, seen as this type; null when it isn't known.
        private string? KeyOfType(ITypeSymbol type)
        {
            string? key = null;
            if (IsObject(type)) key = "(($t) => { if (!$t || $t[0] === \"\\u0001\" || $t.startsWith(\"<>f\")) throw $untold(\"its type\"); return $t; })($clr($o))";
            else if (IsException(type)) key = type is INamedTypeSymbol { IsGenericType: true } ? null : "$xt($o)";
            else if (type is INamedTypeSymbol { IsAnonymousType: false } app && IsAppCode(app) && (IsDto(app) || app.TypeKind == TypeKind.Interface))
            {
                var types = Tagged(app).Where(t => !t.IsAbstract).ToList();
                NoteKinds(app, types);
                if (app.TypeKind != TypeKind.Interface && !IsTagged(app) && !_recording) key = Str(Tag(app));
                else if (types.All(IsTagged) || _recording) key = "($o[$ty] ?? " + (app.TypeKind == TypeKind.Interface ? "$throw($untold(\"its type\"))" : Str(Tag(app))) + ")";
            }
            else if (type is INamedTypeSymbol { IsValueType: true } or { SpecialType: SpecialType.System_String }) key = Str(HeldAs(type));
            return key;
        }

        // The order a type of the app's gives itself (IComparable<T>), as .NET's default comparer asks for it; null when it has none.
        private string? OwnCompare(ITypeSymbol? type)
        {
            if (!CanOwn || type is null || Underlying(Closed(type)) is not INamedTypeSymbol t || !IsAppCode(t) || !IsDto(t)) return null;
            if (t.AllInterfaces.FirstOrDefault(i => i.OriginalDefinition.ToDisplayString() == "System.IComparable<T>" && SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], t)) is not { } comparable
                || t.FindImplementationForInterfaceMember(comparable.GetMembers("CompareTo")[0]) is not IMethodSymbol { IsVirtual: false, IsAbstract: false, IsOverride: false } compare || Source(compare).Length == 0) return null;
            if (OwnMethod(compare, compare.DeclaringSyntaxReferences[0].GetSyntax(_ct)) is not { } own) return "$compare"; // (reported)
            string Given(string x) => IsStructDto(t) ? Copy(t, x) : x;
            return "(($a, $b) => $a == null ? ($b == null ? 0 : -1) : $b == null ? 1 : " + own + "(" + Given("$a") + ", " + Given("$b") + "))";
        }

        // new string('-', 20), new string(chars), new string(chars, 1, 2). Null for another type.
        private string? NewString(INamedTypeSymbol type, IMethodSymbol? ctor, List<string> args, SyntaxNode node)
        {
            if (!IsString(type)) return null;
            return string.Join(",", ctor?.Parameters.Select(p => p.Type.ToDisplayString()) ?? Enumerable.Empty<string>()) switch
            {
                "char,int" or "char, int" => "$repeat(" + args[0] + ", " + args[1] + ")",
                "char[]" or "char[]?" => "(" + args[0] + " ?? []).join(\"\")",
                "System.ReadOnlySpan<char>" => "$spanText(" + args[0] + ")",
                _ => Error(node, "this constructor of string isn't supported; use new string(c, count) or new string(chars)"),
            };
        }

        // .NET's own method given as a delegate: a function that calls it as a call here does. The receiver is read once, when
        // the delegate is made.
        private string? FrameworkGroup(IMethodSymbol m, SyntaxNode node)
        {
            if (m.MethodKind != MethodKind.Ordinary || m.Parameters.Any(p => p.RefKind != RefKind.None || IsStructDto(p.Type)) || !IsFramework(m.ContainingType.ContainingNamespace?.ToDisplayString()) || IsStructDto(m.ReturnType)) return null;
            if (m.ReducedFrom is not null || m.IsStatic && Linqs(m)) return null;
            var names = m.Parameters.Select((_, i) => "$a" + i).ToList();
            var key = Key(m.OriginalDefinition);
            var template = key switch
            {
                "long.Parse(string)" or "ulong.Parse(string)" or "decimal.Parse(string)" => Parser(m.ContainingType) is var parser && parser == "$parseULong" ? "$parseLong({0}, false, true)" : parser + "({0})",
                _ when MustBeDefault(m).Any() => null,
                _ => MethodTemplate(m, node),
            };
            if (template is null || template.Contains("default}") || template.Contains("{cop")) return null;
            if (m.IsStatic) return "((" + string.Join(", ", names) + ") => " + Body(Substitute(template, null, names, node)) + ")";
            if (node is not MemberAccessExpressionSyntax { Expression: var receiver } || m.ContainingType.IsValueType) return null;
            return "(($o) => (" + string.Join(", ", names) + ") => " + Body(Substitute(template, "$o", names, node)) + ")($target(" + Expr(receiver) + "))";

            static bool Linqs(IMethodSymbol x) => x.ContainingType.ToDisplayString() is "System.Linq.Enumerable" or "System.MemoryExtensions";
            static string Body(string code) => code.StartsWith("{", StringComparison.Ordinal) ? "(" + code + ")" : code;
        }
    }
}
