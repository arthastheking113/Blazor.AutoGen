using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Blazor.AutoGen.Generator
{
    // DateTime, DateTimeOffset, TimeSpan, DateOnly, TimeOnly (see ClientDates for how each is held) and Guid (its lower-case text).
    internal sealed partial class JsTranslator
    {
        private enum Time { No, DateTime, Offset, Span, Day, Clock }

        private static Time TimeOf(ITypeSymbol? t) => Underlying(t) is INamedTypeSymbol { TypeKind: TypeKind.Struct, ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } n
            ? n.Name switch { "DateTime" => Time.DateTime, "DateTimeOffset" => Time.Offset, "TimeSpan" => Time.Span, "DateOnly" => Time.Day, "TimeOnly" => Time.Clock, _ => Time.No } : Time.No;

        private static bool IsTime(ITypeSymbol? t) => TimeOf(t) != Time.No;

        private static string TimeZero(Time t) => t switch { Time.DateTime => "new $Dt(0n, 0)", Time.Offset => "new $Do(0n, 0)", Time.Day => "0", _ => "0n" };

        // The function that gives equal values of a type one key, and the one that orders them, for the types whose values are
        // objects of the script's own; null for those JavaScript compares as they are.
        private static string? OwnKey(ITypeSymbol? t) => IsDecimalType(t) ? "$dkey" : TimeOf(t) switch { Time.DateTime => "$dtKey", Time.Offset => "$doKey", _ => null };
        private string? OwnOrder(ITypeSymbol? of) => (of is null ? null : Closed(of)) is var t && IsTuple(t) && !IsNullable(t) ? TupleOrder(t!) : OwnCompare(t) is { } own ? own : IsString(t) ? "$collate" : IsDecimalType(t) ? "$dcmp" : TimeOf(t) switch { Time.DateTime => "$dtCmp", Time.Offset => "$doCmp", _ => null };

        // (a, b), by a, then b: as ValueTuple compares, each by its type's own order.
        private string TupleOrder(ITypeSymbol t) => "(($a, $b) => " + string.Join(" || ", Elements(t).Select(f => (OwnOrder(f.Type) ?? "$compare") + "($a." + ItemName(f) + ", $b." + ItemName(f) + ")")) + ")";

        // A value written in a format ("" or null for ToString()'s); inv: "true" for the invariant culture.
        private static string TimeText(Time t, string value, string format, string inv) => t switch
        {
            Time.Span => format == "\"\"" ? "$tsText(" + value + ")" : "$tsFormat(" + value + ", " + format + ", " + inv + ")",
            Time.Day => "$onlyFormat(" + value + ", " + format + ", " + inv + ")",
            Time.Clock => "$onlyFormat(" + value + ", " + format + ", " + inv + ", true)",
            _ => "$dtFormat(" + value + ", " + format + ", " + inv + ")",
        };

        // A value in a format known here, written without the code that reads formats: null for one of the standard ones the culture has,
        // and what's rare. (See $dtCustom, which does the same as the page runs.)
        private static string? Fixed(Time type, Func<string> value, string format, string inv)
        {
            if (type is Time.No or Time.Span) return null;
            var (day, clock, utc) = (type == Time.Day, type == Time.Clock, false);
            if (format.Length == 1)
            {
                var standard = (format, type) switch
                {
                    ("s", Time.DateTime or Time.Offset) => "yyyy-MM-ddTHH:mm:ss",
                    ("u", Time.DateTime or Time.Offset) => "yyyy-MM-dd HH:mm:ss'Z'",
                    ("R" or "r", Time.DateTime or Time.Offset) => "ddd, dd MMM yyyy HH:mm:ss 'GMT'",
                    ("O" or "o", Time.Day) => "yyyy-MM-dd",
                    ("R" or "r", Time.Day) => "ddd, dd MMM yyyy",
                    ("O" or "o", Time.Clock) => "HH:mm:ss.fffffff",
                    ("R" or "r", Time.Clock) => "HH:mm:ss",
                    _ => null,
                };
                if (standard is null) return null;
                (utc, format, inv) = (type == Time.Offset && format is "u" or "R" or "r" && type == Time.Offset, standard, "true");
            }
            var parts = new List<string>();
            var text = new StringBuilder();
            var used = 1; // (the ticks; 4 with the year, the month and the day)
            var culture = inv == "true" ? "$dfi" : "$dates(" + inv + ")";
            var dated = Regex.IsMatch(Regex.Replace(format, @"\\.|'[^']*'|""[^""]*""", ""), "(^|[^d])d{1,2}([^d]|$)");
            for (var i = 0; i < format.Length;)
            {
                var (l, n) = (format[i], 1);
                while (i + n < format.Length && format[i + n] == l) n++;
                if (day && "hHmsfFtzK:".IndexOf(l) >= 0 || clock && "dMygzK/".IndexOf(l) >= 0) return null; // (.NET throws)
                string Two(string code) => n == 1 ? code : "$pad2(" + code + ")";
                switch (l)
                {
                    case 'd': Date(n < 3 ? Two("$d") : culture + (n == 3 ? ".day3" : ".days") + "[$dow($dtDays($t))]"); break;
                    case 'M': Date(n < 3 ? Two("$m") : culture + (n == 3 ? dated ? ".mgen" : ".mon" : dated ? ".gen" : ".months") + "[$m - 1]"); break;
                    case 'y': Date(n == 1 ? "($y % 100)" : n == 2 ? "$pad2($y % 100)" : "$pad2($y, " + n + ")"); break;
                    case 'h': Part(Two("($part($t, \"h\", 24) % 12 || 12)")); break;
                    case 'H': Part(Two("$part($t, \"h\", 24)")); break;
                    case 'm': Part(Two("$part($t, \"m\", 60)")); break;
                    case 's': Part(Two("$part($t, \"s\", 60)")); break;
                    case 'f' when n <= 7: Part("$pad2($t % $tk.s, 7)" + (n == 7 ? "" : ".slice(0, " + n + ")")); break;
                    case 't': Part("($part($t, \"h\", 24) < 12 ? " + culture + ".am : " + culture + ".pm)" + (n == 1 ? ".slice(0, 1)" : "")); break;
                    case 'f' or 'F' or 'g' or 'z' or 'K': return null;
                    case ':' or '/': n = 1; if (inv == "true") text.Append(l); else Part(culture + (l == ':' ? ".ts" : ".ds")); break;
                    case '\'' or '"':
                    {
                        var end = i + 1;
                        for (; end < format.Length && format[end] != l; end++)
                        {
                            if (format[end] == '\\' && ++end >= format.Length) return null;
                            text.Append(format[end]);
                        }
                        if (end >= format.Length) return null;
                        n = end - i + 1;
                        break;
                    }
                    case '%': if (i + 1 >= format.Length || format[i + 1] == '%') return null; n = 1; break;
                    case '\\': if (i + 1 >= format.Length) return null; text.Append(format[i + 1]); n = 2; break;
                    default: n = 1; text.Append(l); break;
                }
                i += n;
            }
            Flush();
            if (parts.Count == 0) return null;
            var ticks = type switch { Time.DateTime => Wrap(value()) + "?.t", Time.Offset => utc ? Wrap(value()) + "?.u" : "$doTicks(" + value() + ")", Time.Day => "$dayTicks(" + value() + ")", _ => value() };
            return (used == 1 ? "$tmPut(" : "$dtPut(") + ticks + ", (" + (used == 1 ? "$t" : "$t, $y, $m, $d") + ") => " + (parts[0][0] == '"' ? "" : "\"\" + ") + string.Join(" + ", parts) + ")";

            void Date(string code) { used = 4; Part(code); }
            void Part(string code) { Flush(); parts.Add(code); }
            void Flush() { if (text.Length > 0) parts.Add(Str(text.ToString())); text.Clear(); }
        }

        // $s read in a format known here that has only numbers and what's between them: null for another. (See $exact.)
        private static string? FixedRead(Time type, string format, string inv)
        {
            if (type is not (Time.DateTime or Time.Day or Time.Clock) || format.Length < 2) return null;
            var (reads, order) = (new StringBuilder("/^"), "");
            for (var i = 0; i < format.Length;)
            {
                var (l, n) = (format[i], 1);
                while (i + n < format.Length && format[i + n] == l) n++;
                if ("dMyHmsf".IndexOf(l) >= 0)
                {
                    if (order.IndexOf(l) >= 0 || (l == 'y' ? n != 4 : l == 'f' ? n > 7 : n > 2) || (type == Time.Day ? "Hmsf" : type == Time.Clock ? "dMy" : "").IndexOf(l) >= 0) return null;
                    // (One digit or two: as many as there are, which what's next must end.)
                    if (n == 1 && l != 'f' && i + 1 < format.Length && "-/:. ,T".IndexOf(format[i + 1]) < 0) return null;
                    order += l;
                    reads.Append(n == 1 && l != 'f' ? @"(\d{1,2})" : @"(\d{" + n + "})");
                }
                else
                {
                    if (l is ':' or '/' ? inv != "true" : "-. ,T".IndexOf(l) < 0) return null;
                    for (var k = 0; k < n; k++) reads.Append(l is '/' or '.' ? "\\" + l : l.ToString());
                }
                i += n;
            }
            if (type != Time.Clock && "yMd".Any(x => order.IndexOf(x) < 0) || order.Length == 0) return null;
            return "$dtRead($s, " + reads + "$/, " + Str(order) + ", " + Str(type switch { Time.DateTime => "DateTime", Time.Day => "DateOnly", _ => "TimeOnly" }) + ")";
        }

        // +, -, *, / and comparisons with one of these; null when neither side is one.
        private string? TimeOperator(SyntaxKind kind, ITypeSymbol? left, ITypeSymbol? right, string a, string b, SyntaxNode node)
        {
            var (l, r) = (TimeOf(left), TimeOf(right));
            if (l == Time.No && r == Time.No) return null;
            string Lifted(string code, string whenNull = "null") => IsNullable(left) || IsNullable(right)
                ? "(($a, $b) => $a == null || $b == null ? " + whenNull + " : " + code + ")(" + a + ", " + b + ")" : "(($a, $b) => " + code + ")(" + a + ", " + b + ")";
            var key = OwnKey(left ?? right) ?? OwnKey(right);
            switch (kind)
            {
                case SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression:
                    var op = kind == SyntaxKind.EqualsExpression ? " === " : " !== ";
                    return key is not null ? key + "(" + a + ")" + op + key + "(" + b + ")" : "(" + Wrap(a) + " ?? null)" + op + "(" + Wrap(b) + " ?? null)";
                case SyntaxKind.LessThanExpression or SyntaxKind.LessThanOrEqualExpression or SyntaxKind.GreaterThanExpression or SyntaxKind.GreaterThanOrEqualExpression:
                    var sign = kind switch { SyntaxKind.LessThanExpression => " < ", SyntaxKind.LessThanOrEqualExpression => " <= ", SyntaxKind.GreaterThanExpression => " > ", _ => " >= " };
                    return Lifted(key is not null ? key + "($a)" + sign + key + "($b)" : "$a" + sign + "$b", "false");
            }
            var code = (l, kind, r) switch
            {
                (Time.DateTime, SyntaxKind.AddExpression, Time.Span) => "$dtAdd($a, $b, \"t\")",
                (Time.DateTime, SyntaxKind.SubtractExpression, Time.Span) => "$dtAdd($a, -$b, \"t\")",
                (Time.DateTime, SyntaxKind.SubtractExpression, Time.DateTime) => "$a.t - $b.t",
                (Time.Offset, SyntaxKind.AddExpression, Time.Span) => "$doWith($a, $c => $dtAdd($c, $b))",
                (Time.Offset, SyntaxKind.SubtractExpression, Time.Span) => "$doWith($a, $c => $dtAdd($c, -$b))",
                (Time.Offset, SyntaxKind.SubtractExpression, Time.Offset) => "$a.u - $b.u",
                (Time.Span, SyntaxKind.AddExpression, Time.Span) => "$ts64($a + $b)",
                (Time.Span, SyntaxKind.SubtractExpression, Time.Span) => "$ts64($a - $b)",
                (Time.Span, SyntaxKind.MultiplyExpression, Time.No) => "$tsMul($a, $b)",
                (Time.No, SyntaxKind.MultiplyExpression, Time.Span) => "$tsMul($b, $a)",
                (Time.Span, SyntaxKind.DivideExpression, Time.No) => "$tsDiv($a, $b)",
                (Time.Span, SyntaxKind.DivideExpression, Time.Span) => "$bn($a) / $bn($b)",
                (Time.Clock, SyntaxKind.SubtractExpression, Time.Clock) => "$timeAdd($a, -$b)",
                _ => null,
            };
            return code is null ? Error(node, "this operator between these types isn't supported") : Lifted(code);
        }

        // new DateTime(2024, 3, 5), new TimeSpan(1, 30, 0)...: null for a type that isn't one of these.
        private string? NewTime(INamedTypeSymbol type, IMethodSymbol? ctor, List<string> args, SyntaxNode node)
        {
            var t = TimeOf(type);
            if (t == Time.No) return null;
            if (ctor is null || ctor.Parameters.Length == 0) return TimeZero(t);
            var types = string.Join(",", ctor.Parameters.Select(p => p.Type.Name));
            string All() => string.Join(", ", args);
            var made = (t, types) switch
            {
                (Time.DateTime, "Int64") => "$dtOf(" + args[0] + ", 0)",
                (Time.DateTime, "Int64,DateTimeKind") => "$dtOf(" + All() + ")",
                (Time.DateTime, "Int32,Int32,Int32" or "Int32,Int32,Int32,Int32,Int32,Int32" or "Int32,Int32,Int32,Int32,Int32,Int32,Int32" or "Int32,Int32,Int32,Int32,Int32,Int32,Int32,DateTimeKind") => "$dt(" + All() + ")",
                (Time.DateTime, "Int32,Int32,Int32,Int32,Int32,Int32,DateTimeKind") => "$dt(" + string.Join(", ", args.Take(6)) + ", 0, " + args[6] + ")",
                (Time.DateTime, "DateOnly,TimeOnly") => "$dtOf(BigInt(" + args[0] + ") * $tk.d + " + Wrap(args[1]) + ", 0)",
                (Time.DateTime, "DateOnly,TimeOnly,DateTimeKind") => "$dtOf(BigInt(" + args[0] + ") * $tk.d + " + Wrap(args[1]) + ", " + args[2] + ")",
                (Time.Offset, "DateTime" or "DateTime,TimeSpan") => "$doOf(" + All() + ")",
                (Time.Offset, "Int64,TimeSpan") => "$doOf($dtOf(" + args[0] + ", 0), " + args[1] + ")",
                (Time.Offset, "Int32,Int32,Int32,Int32,Int32,Int32,TimeSpan") => "$doOf($dt(" + string.Join(", ", args.Take(6)) + "), " + args[6] + ")",
                (Time.Offset, "Int32,Int32,Int32,Int32,Int32,Int32,Int32,TimeSpan") => "$doOf($dt(" + string.Join(", ", args.Take(7)) + "), " + args[7] + ")",
                (Time.Span, "Int64") => args[0],
                (Time.Span, "Int32,Int32,Int32") => "$ts(0, " + All() + ")",
                (Time.Span, "Int32,Int32,Int32,Int32" or "Int32,Int32,Int32,Int32,Int32" or "Int32,Int32,Int32,Int32,Int32,Int32") => "$ts(" + All() + ")",
                (Time.Day, "Int32,Int32,Int32") => "$days(" + All() + ")",
                (Time.Clock, "Int32,Int32" or "Int32,Int32,Int32" or "Int32,Int32,Int32,Int32" or "Int32,Int32,Int32,Int32,Int32") => "$time(" + All() + ")",
                (Time.Clock, "Int64") => "$timeOf(" + args[0] + ")",
                _ => null,
            };
            return made ?? Error(node, $"this constructor of {type.Name} isn't supported (a calendar, for one, is .NET code)");
        }

        // What takes a format or a culture: ToString, ParseExact and TryParseExact. Null for the rest, which are templates below.
        private string? TimeCall(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            var t = TimeOf(m.ContainingType);
            if (t == Time.No) return null;
            ExpressionSyntax? Argument(string name) => m.Parameters.FirstOrDefault(p => p.Name == name) is { } p ? ArgumentSyntaxFor(operation, p.Ordinal) : null;
            string Inv(string name) => Argument(name) is { } e ? Provider(e) : "false";
            if (m.Name == "ToString" && !m.IsStatic)
            {
                var self = inv.Expression is MemberAccessExpressionSyntax ma ? Expr(ma.Expression) : inv.Expression is MemberBindingExpressionSyntax ? Bound() : null;
                if (self is not null && Argument("format") is { } fixedFormat && _model.GetConstantValue(fixedFormat, _ct) is { HasValue: true, Value: string spec }
                    && Fixed(t, () => self, spec, m.Parameters.Any(p => p.Name is "provider" or "formatProvider") ? Inv(m.Parameters.Any(p => p.Name == "provider") ? "provider" : "formatProvider") : "false") is { } written) return written;
                return self is null ? Error(inv, "the value can't be resolved") : TimeText(t, self, Argument("format") is { } f ? (MayBeNull(f) ? Wrap(Expr(f)) + " ?? \"\"" : Expr(f)) : "\"\"", m.Parameters.Any(p => p.Name is "provider" or "formatProvider") ? Inv(m.Parameters.Any(p => p.Name == "provider") ? "provider" : "formatProvider") : "false");
            }
            var name = m.ContainingType.Name;
            if (m.Name is "Parse" or "TryParse" && t == Time.Span && m.Parameters.Length > 0 && IsString(m.Parameters[0].Type) && ArgumentSyntaxFor(operation, 0) is { } spanText)
            {
                var by = Inv(m.Parameters.FirstOrDefault(p => p.Type.Name == "IFormatProvider")?.Name ?? "");
                return m.Name == "Parse" ? "$tsParse(" + Expr(spanText) + ", " + by + ")" : "$tryParse($tsParse, " + Expr(spanText) + ", " + by + (OutTarget(ArgumentSyntaxFor(operation, m.Parameters.Length - 1), inv) is { Length: > 0 } given ? given : ", undefined") + ", 0n)";
            }
            if (m.Name is "Parse" or "TryParse")
                return Error(inv, $"{name}.{m.Name} takes a text in many forms, which JavaScript can't read as .NET does; say its format: {name}.{m.Name}Exact(s, \"{(t == Time.Clock ? "HH:mm" : t == Time.Offset ? "yyyy-MM-ddTHH:mm:ss.FFFFFFFK" : "yyyy-MM-dd")}\", CultureInfo.InvariantCulture{(m.Name == "TryParse" ? ", DateTimeStyles.None, out var d" : "")})");
            if (m.Name is not ("ParseExact" or "TryParseExact")) return null;
            if (t == Time.Span) return Error(inv, "a TimeSpan isn't read by a format; TimeSpan.Parse and TryParse read \"1.02:03:04\" and the like, or read its numbers, and make it with new TimeSpan(...)");
            if ((Argument("style") ?? Argument("styles")) is { } style && _model.GetConstantValue(style, _ct) is not { HasValue: true, Value: 0 }) return Error(style, "only DateTimeStyles.None is supported here");
            var input = t == Time.Offset ? "input" : "s";
            var several = Argument("formats") is not null;
            if (Argument(input) is not { } text || (Argument("format") ?? Argument("formats")) is not { } format || m.Parameters.Any(p => (p.Name == input || p.Name == "format") && !IsString(p.Type))) return Error(inv, "only the overloads that take a string are supported");
            var provider = t == Time.Offset ? "formatProvider" : "provider";
            var parse = t switch { Time.DateTime => "$dtExact", Time.Offset => "$doExact", Time.Day => "(($s, $f, $i) => $exact($s, $f, $i, \"DateOnly\").days)", _ => "(($s, $f, $i) => $exact($s, $f, $i, \"TimeOnly\").time)" };
            if (!several && _model.GetConstantValue(format, _ct) is { HasValue: true, Value: string known } && FixedRead(t, known, Inv(provider)) is { } reads) parse = "($s => " + reads + ")";
            if (several) parse = "(($s, $fs, $i) => $anyExact($fs, $f => " + parse + "($s, $f, $i)" + (t is Time.Day or Time.Clock ? ", \"String '\" + $s + \"' was not recognized as a valid " + name + ".\"" : ", undefined, $s") + "))";
            var call = parse + "(" + (m.Name == "ParseExact" ? Expr(text) + ", " + Expr(format) + ", " + Inv(provider) : "$s, $f, $i") + ")";
            if (m.Name == "ParseExact") return call;
            var result = m.Parameters[m.Parameters.Length - 1];
            var to = OutTarget(ArgumentSyntaxFor(operation, result.Ordinal), inv);
            return "(($s, $f, $i) => $tryExact(() => " + call + ", " + TimeZero(t) + to + "))(" + Expr(text) + ", " + Expr(format) + ", " + Inv(provider) + ")";
            string Bound() { _guard = true; return _binding!; }
        }

        private static bool Template(string key, out string? template) => Regexes.TryGetValue(key, out template) || Builtins.TryGetValue(key, out template) || Times.TryGetValue(key, out template) || Collections.TryGetValue(key, out template) || Simple.TryGetValue(key, out template)
            // (A set held as an interface is a HashSet: another isn't converted to one.)
            || key.StartsWith("System.Collections.Generic.I", StringComparison.Ordinal) && Regex.Match(key, @"^System\.Collections\.Generic\.I(ReadOnly)?Set<T>\.(.*)$") is { Success: true } set && Collections0(set.Groups[2].Value, out template);

        private static bool Collections0(string member, out string? template) => Template("System.Collections.Generic.HashSet<T>." + member, out template);

        // Static fields of the framework's that have a value here.
        private static readonly Dictionary<string, string> Constants = new(StringComparer.Ordinal)
        {
            ["System.DateTime.MinValue"] = "new $Dt(0n, 0)", ["System.DateTime.MaxValue"] = "new $Dt($dtMax, 0)", ["System.DateTime.UnixEpoch"] = "new $Dt($dtUnix, 1)",
            ["System.DateTimeOffset.MinValue"] = "new $Do(0n, 0)", ["System.DateTimeOffset.MaxValue"] = "new $Do($dtMax, 0)", ["System.DateTimeOffset.UnixEpoch"] = "new $Do($dtUnix, 0)",
            ["System.TimeSpan.Zero"] = "0n", ["System.Threading.Timeout.InfiniteTimeSpan"] = "-10000n", ["System.TimeSpan.MinValue"] = "-9223372036854775808n", ["System.TimeSpan.MaxValue"] = "9223372036854775807n",
            ["System.TimeSpan.TicksPerDay"] = "864000000000n", ["System.TimeSpan.TicksPerSecond"] = "10000000n",
            ["System.EventArgs.Empty"] = "$noArgs",
            ["System.BitConverter.IsLittleEndian"] = "true",
            ["System.Guid.Empty"] = "\"00000000-0000-0000-0000-000000000000\"",
        };

        private static readonly Dictionary<string, string> Times = MakeTimes();

        private static Dictionary<string, string> MakeTimes()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            void Of(string type, params (string Member, string Code)[] all) { foreach (var (member, code) in all) d["System." + type + "." + member] = code; }
            Of("DateTime",
                ("Now", "$dtNow()"), ("UtcNow", "$utcNow()"), ("Today", "$dtDate($dtNow())"), ("Year", "$dtGet({this}, 0)"), ("Month", "$dtGet({this}, 1)"), ("Day", "$dtGet({this}, 2)"), ("DayOfYear", "$dtGet({this}, 3)"),
                ("Hour", "$part({this}.t, \"h\", 24)"), ("Minute", "$part({this}.t, \"m\", 60)"), ("Second", "$part({this}.t, \"s\", 60)"), ("Millisecond", "$part({this}.t, \"ms\", 1000)"), ("Microsecond", "$us({this}.t)"),
                ("Ticks", "{this}.t"), ("Kind", "{this}.k"), ("Date", "$dtDate({this})"), ("TimeOfDay", "({this}.t % $tk.d)"), ("DayOfWeek", "$dow($dtDays({this}.t))"),
                ("Add(System.TimeSpan)", "$dtAdd({this}, {0})"), ("AddTicks(long)", "$dtAdd({this}, {0})"), ("Subtract(System.TimeSpan)", "$dtAdd({this}, -{0})"), ("Subtract(System.DateTime)", "({this}.t - {0}.t)"),
                ("AddDays(double)", "$dtUnit({this}, {0}, \"d\")"), ("AddHours(double)", "$dtUnit({this}, {0}, \"h\")"), ("AddMinutes(double)", "$dtUnit({this}, {0}, \"m\")"), ("AddSeconds(double)", "$dtUnit({this}, {0}, \"s\")"),
                ("AddMilliseconds(double)", "$dtUnit({this}, {0}, \"ms\")"), ("AddMonths(int)", "$dtMonths({this}, {0})"), ("AddYears(int)", "$dtYears({this}, {0})"),
                ("ToLocalTime()", "$toLocal({this})"), ("ToUniversalTime()", "$toUtc({this})"), ("SpecifyKind(System.DateTime, System.DateTimeKind)", "new $Dt({0}.t, {1})"),
                ("DaysInMonth(int, int)", "$dim({0}, {1})"), ("IsLeapYear(int)", "$leap({0})"), ("CompareTo(System.DateTime)", "$dtCmp({this}, {0})"), ("Compare(System.DateTime, System.DateTime)", "$dtCmp({0}, {1})"),
                ("Equals(System.DateTime)", "({this}.t === {0}.t)"), ("Equals(System.DateTime, System.DateTime)", "({0}.t === {1}.t)"), ("ToShortDateString()", "$dtFormat({this}, \"d\", false)"), ("ToLongDateString()", "$dtFormat({this}, \"D\", false)"),
                ("ToShortTimeString()", "$dtFormat({this}, \"t\", false)"), ("ToLongTimeString()", "$dtFormat({this}, \"T\", false)"), ("IsDaylightSavingTime()", "($d => $d.k !== 1 && $zoneOf($d.t, $d.a) !== Math.min($zoneOf($dt($dtGet($d, 0), 1, 1).t), $zoneOf($dt($dtGet($d, 0), 7, 1).t)))({this})"));
            Of("DateTimeOffset",
                ("Now", "$doOf($dtNow())"), ("UtcNow", "$doOf($utcNow())"), ("DateTime", "$doClock({this})"), ("UtcDateTime", "new $Dt({this}.u, 1)"), ("LocalDateTime", "$toLocal(new $Dt({this}.u, 1))"), ("Offset", "(BigInt({this}.o) * $tk.m)"),
                ("TotalOffsetMinutes", "{this}.o"), ("Ticks", "$doClock({this}).t"), ("UtcTicks", "{this}.u"), ("Date", "$dtDate($doClock({this}))"), ("TimeOfDay", "($doClock({this}).t % $tk.d)"), ("DayOfWeek", "$dow($dtDays($doClock({this}).t))"),
                ("Year", "$dtGet($doClock({this}), 0)"), ("Month", "$dtGet($doClock({this}), 1)"), ("Day", "$dtGet($doClock({this}), 2)"), ("DayOfYear", "$dtGet($doClock({this}), 3)"), ("Hour", "$part($doClock({this}).t, \"h\", 24)"),
                ("Minute", "$part($doClock({this}).t, \"m\", 60)"), ("Second", "$part({this}.u, \"s\", 60)"), ("Millisecond", "$part({this}.u, \"ms\", 1000)"), ("Add(System.TimeSpan)", "$doWith({this}, $c => $dtAdd($c, {0}))"),
                ("Subtract(System.TimeSpan)", "$doWith({this}, $c => $dtAdd($c, -{0}))"), ("Subtract(System.DateTimeOffset)", "({this}.u - {0}.u)"), ("AddDays(double)", "$doWith({this}, $c => $dtUnit($c, {0}, \"d\"))"), ("AddHours(double)", "$doWith({this}, $c => $dtUnit($c, {0}, \"h\"))"),
                ("AddMinutes(double)", "$doWith({this}, $c => $dtUnit($c, {0}, \"m\"))"), ("AddSeconds(double)", "$doWith({this}, $c => $dtUnit($c, {0}, \"s\"))"), ("AddMilliseconds(double)", "$doWith({this}, $c => $dtUnit($c, {0}, \"ms\"))"),
                ("AddMonths(int)", "$doWith({this}, $c => $dtMonths($c, {0}))"), ("AddYears(int)", "$doWith({this}, $c => $dtYears($c, {0}))"), ("AddTicks(long)", "$doWith({this}, $c => $dtAdd($c, {0}))"), ("ToOffset(System.TimeSpan)", "$doTo({this}, {0})"),
                ("ToUniversalTime()", "new $Do({this}.u, 0)"), ("ToLocalTime()", "($x => new $Do($x.u, $zone($x.u)))({this})"), ("ToUnixTimeSeconds()", "(($n, $k) => ($n - (($n % $k) + $k) % $k) / $k)({this}.u - $dtUnix, $tk.s)"), ("ToUnixTimeMilliseconds()", "(($n, $k) => ($n - (($n % $k) + $k) % $k) / $k)({this}.u - $dtUnix, $tk.ms)"),
                ("FromUnixTimeSeconds(long)", "$unix({0}, \"s\")"), ("FromUnixTimeMilliseconds(long)", "$unix({0}, \"ms\")"), ("CompareTo(System.DateTimeOffset)", "$doCmp({this}, {0})"), ("Compare(System.DateTimeOffset, System.DateTimeOffset)", "$doCmp({0}, {1})"), ("Equals(System.DateTimeOffset)", "({this}.u === {0}.u)"),
                ("EqualsExact(System.DateTimeOffset)", "(($a, $b) => $a.u === $b.u && $a.o === $b.o)({this}, {0})"));
            Of("TimeSpan",
                ("Ticks", "{this}"), ("Days", "Number({this} / $tk.d)"), ("Hours", "$part({this}, \"h\", 24)"), ("Minutes", "$part({this}, \"m\", 60)"), ("Seconds", "$part({this}, \"s\", 60)"), ("Milliseconds", "$part({this}, \"ms\", 1000)"), ("Microseconds", "$us({this})"),
                ("TotalDays", "$tsTotal({this}, \"d\")"), ("TotalHours", "$tsTotal({this}, \"h\")"), ("TotalMinutes", "$tsTotal({this}, \"m\")"), ("TotalSeconds", "$tsTotal({this}, \"s\")"), ("TotalMilliseconds", "$tsTotal({this}, \"ms\")"),
                ("FromDays(double)", "$tsFrom({0}, \"d\")"), ("FromHours(double)", "$tsFrom({0}, \"h\")"), ("FromMinutes(double)", "$tsFrom({0}, \"m\")"), ("FromSeconds(double)", "$tsFrom({0}, \"s\")"), ("FromMilliseconds(double)", "$tsFrom({0}, \"ms\")"), ("FromTicks(long)", "{0}"),
                ("FromDays(int)", "$ts({0}, 0, 0, 0)"), ("FromHours(int)", "$ts(0, {0}, 0, 0)"), ("FromMinutes(long)", "$tsOf({0}, \"m\")"), ("FromSeconds(long)", "$tsOf({0}, \"s\")"), ("FromMilliseconds(long)", "$tsOf({0}, \"ms\")"),
                ("FromMilliseconds(long, long)", "$ts64($tsOf({0}, \"ms\") + {1} * 10n)"), ("FromDays(int, int, long, long, long, long)", "$ts({0}, {1}, {2}, {3}, {4}, {5})"), ("FromHours(int, long, long, long, long)", "$ts(0, {0}, {1}, {2}, {3}, {4})"),
                ("FromMinutes(long, long, long, long)", "$ts(0, 0, {0}, {1}, {2}, {3})"), ("FromSeconds(long, long, long)", "$ts(0, 0, 0, {0}, {1}, {2})"),
                ("Add(System.TimeSpan)", "$ts64({this} + {0})"), ("Subtract(System.TimeSpan)", "$ts64({this} - {0})"), ("Negate()", "$tsNeg({this})"), ("Duration()", "$tsAbs({this})"), ("Multiply(double)", "$tsMul({this}, {0})"), ("Divide(double)", "$tsDiv({this}, {0})"),
                ("Divide(System.TimeSpan)", "($bn({this}) / $bn({0}))"), ("CompareTo(System.TimeSpan)", "$compare({this}, {0})"), ("Compare(System.TimeSpan, System.TimeSpan)", "$compare({0}, {1})"), ("Equals(System.TimeSpan)", "({this} === {0})"));
            Of("DateOnly",
                ("MinValue", "0"), ("MaxValue", "3652058"), ("Year", "$ymd({this})[0]"), ("Month", "$ymd({this})[1]"), ("Day", "$ymd({this})[2]"), ("DayOfYear", "$ymd({this})[3]"), ("DayNumber", "{this}"), ("DayOfWeek", "$dow({this})"),
                ("FromDateTime(System.DateTime)", "$dtDays({0}.t)"), ("FromDayNumber(int)", "$dayOf({0})"), ("AddDays(int)", "$dayAdd({this}, {0})"), ("AddMonths(int)", "$dtDays($months(BigInt({this}) * $tk.d, {0}))"),
                ("AddYears(int)", "$dtDays($dtYears(new $Dt(BigInt({this}) * $tk.d, 0), {0}).t)"), ("ToDateTime(System.TimeOnly)", "$dtOf(BigInt({this}) * $tk.d + {0}, 0)"), ("ToDateTime(System.TimeOnly, System.DateTimeKind)", "$dtOf(BigInt({this}) * $tk.d + {0}, {1})"),
                ("ToShortDateString()", "$onlyFormat({this}, \"d\", false)"), ("ToLongDateString()", "$onlyFormat({this}, \"D\", false)"), ("CompareTo(System.DateOnly)", "$compare({this}, {0})"), ("Equals(System.DateOnly)", "({this} === {0})"));
            Of("TimeOnly",
                ("MinValue", "0n"), ("MaxValue", "863999999999n"), ("Hour", "$part({this}, \"h\", 24)"), ("Minute", "$part({this}, \"m\", 60)"), ("Second", "$part({this}, \"s\", 60)"), ("Millisecond", "$part({this}, \"ms\", 1000)"), ("Ticks", "{this}"),
                ("FromDateTime(System.DateTime)", "({0}.t % $tk.d)"), ("FromTimeSpan(System.TimeSpan)", "$timeOf({0})"), ("ToTimeSpan()", "{this}"), ("Add(System.TimeSpan)", "$timeAdd({this}, {0})"), ("AddHours(double)", "$timeAdd({this}, $tsFrom({0}, \"h\"))"), ("AddMinutes(double)", "$timeAdd({this}, $tsFrom({0}, \"m\"))"),
                ("IsBetween(System.TimeOnly, System.TimeOnly)", "(($x, $a, $b) => $a <= $b ? $x >= $a && $x < $b : $x >= $a || $x < $b)({this}, {0}, {1})"), ("ToShortTimeString()", "$onlyFormat({this}, \"t\", false, true)"), ("ToLongTimeString()", "$onlyFormat({this}, \"T\", false, true)"), ("CompareTo(System.TimeOnly)", "$compare({this}, {0})"), ("Equals(System.TimeOnly)", "({this} === {0})"));
            Of("Guid", ("NewGuid()", "$newGuid()"), ("ToString()", "{this}"), ("Equals(System.Guid)", "({this} === {0})"));
            return d;
        }
    }
}
