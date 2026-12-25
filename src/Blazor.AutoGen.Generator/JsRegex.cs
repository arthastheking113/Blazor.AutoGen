using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// A .NET regular expression, read when the app is built, as a JavaScript one that matches the same: over UTF-16 units, as
    /// .NET matches, with .NET's classes (\d, \w, \s by Unicode), its $ before a last \n, and its groups' numbers. What JavaScript's
    /// engine does another way (a group that keeps what an earlier turn of a loop captured, atomic groups...) is refused.
    /// </summary>
    internal sealed class JsRegex
    {
        private readonly string _p;
        private readonly bool _ignoreCase, _multiline, _singleline, _spaced, _explicit, _invariant;
        private int _i;
        private string? _why;
        private readonly List<string?> _groups = new(); // in the order written: a name, or null
        private readonly List<int> _open = new();       // the groups this place is in
        private readonly HashSet<int> _hollow = new();  // the groups that may match nothing
        private readonly HashSet<int> _sure = new();    // the groups that matched once this place is reached

        private JsRegex(string pattern, int options)
        {
            _p = pattern;
            _ignoreCase = (options & 1) != 0;
            _multiline = (options & 2) != 0;
            _explicit = (options & 4) != 0;
            _singleline = (options & 16) != 0;
            _spaced = (options & 32) != 0;
            _invariant = (options & 512) != 0;
        }

        private struct Part
        {
            public string Code;
            public bool Empty;         // it may match nothing
            public bool Drops;         // it has a group that may not take part
            public bool Captures;
            public bool Assertion;
        }

        /// <summary>
        /// Its source, where \u0001x\u0002 stands for a class the script makes (see $rx); each group's number and name as .NET
        /// has them, in JavaScript's order; and why there's none.
        /// </summary>
        public static (string Source, List<(int Number, string Name)> Groups, string? Why) Read(string pattern, int options)
        {
            // (Compiled and NonBacktracking change how, not what; CultureInvariant only what case is.)
            if ((options & ~(1 | 2 | 4 | 8 | 16 | 32 | 512)) != 0) return ("", new(), "these RegexOptions");
            var r = new JsRegex(pattern, options);
            var all = r.Alternatives();
            if (r._why is null && r._i < r._p.Length) r._why = "an unmatched )";
            // (Unnamed groups first, then the named, in their order.)
            var n = 1;
            var numbers = new int[r._groups.Count];
            for (var i = 0; i < numbers.Length; i++) if (r._groups[i] is null) numbers[i] = n++;
            for (var i = 0; i < numbers.Length; i++) if (r._groups[i] is not null) numbers[i] = n++;
            return (all.Code ?? "", r._groups.Select((g, i) => (numbers[i], g ?? numbers[i].ToString(CultureInfo.InvariantCulture))).ToList(), r._why);
        }

        private bool More => _i < _p.Length && _why is null;
        private char Peek(int n = 0) => _i + n < _p.Length ? _p[_i + n] : '\0';
        private bool Take(string s)
        {
            if (string.CompareOrdinal(_p, _i, s, 0, s.Length) != 0) return false;
            _i += s.Length;
            return true;
        }
        private Part Refuse(string why) { _why ??= why; return new Part { Code = "" }; }

        private Part Alternatives()
        {
            var parts = new List<Part>();
            var before = new HashSet<int>(_sure);
            var kept = new List<HashSet<int>>();
            do
            {
                _sure.Clear(); _sure.UnionWith(before);
                parts.Add(Sequence());
                kept.Add(new HashSet<int>(_sure));
            } while (More && Take("|"));
            _sure.Clear(); _sure.UnionWith(kept.Aggregate((a, b) => { a.IntersectWith(b); return a; }));
            return new Part
            {
                Code = string.Join("|", parts.Select(p => p.Code)), Empty = parts.Any(p => p.Empty), Captures = parts.Any(p => p.Captures),
                Drops = parts.Any(p => p.Drops) || parts.Count > 1 && parts.Any(p => p.Captures),
            };
        }

        private Part Sequence()
        {
            var sb = new StringBuilder();
            var all = new Part { Empty = true };
            while (More && Peek() is not ('|' or ')'))
            {
                if (_spaced && char.IsWhiteSpace(Peek())) { _i++; continue; }
                if (_spaced && Peek() == '#') { while (More && Peek() != '\n') _i++; continue; }
                if (Take("(?#")) { while (More && Peek() != ')') _i++; if (!Take(")")) Refuse("an unfinished comment"); continue; }
                var before = new HashSet<int>(_sure);
                var part = Quantified(Atom(), before);
                sb.Append(part.Code);
                all.Empty &= part.Empty; all.Drops |= part.Drops; all.Captures |= part.Captures;
            }
            all.Code = sb.ToString();
            return all;
        }

        private Part Quantified(Part atom, HashSet<int> before)
        {
            while (_spaced && More && char.IsWhiteSpace(Peek())) _i++;
            string? how = null;
            int least = 0, most = int.MaxValue;
            if (Take("*")) how = "*";
            else if (Take("+")) { how = "+"; least = 1; }
            else if (Take("?")) { how = "?"; most = 1; }
            else if (Peek() == '{')
            {
                // ({ that isn't a count is itself.)
                var end = _p.IndexOf('}', _i);
                var inner = end < 0 ? "" : _p.Substring(_i + 1, end - _i - 1);
                var two = inner.Split(',');
                if (inner.Length > 0 && two.Length <= 2 && two[0].Length > 0 && two[0].All(IsDigit) && (two.Length == 1 || two[1].All(IsDigit)))
                {
                    if (!int.TryParse(two[0], out least) || two.Length == 2 && two[1].Length > 0 && !int.TryParse(two[1], out most)) return Refuse("a count this large");
                    if (two.Length == 1) most = least;
                    if (most < least) return Refuse("a count whose end is before its start");
                    how = "{" + inner + "}";
                    _i = end + 1;
                }
            }
            if (how is null) return atom;
            if (atom.Assertion) return Refuse("a repeated assertion");
            if (Take("?")) how += "?";
            while (_spaced && More && char.IsWhiteSpace(Peek())) _i++;
            if (Peek() is '*' or '+' or '?' || CountAt(_i)) return Refuse("a quantifier after a quantifier");
            if (most > 1 && atom.Empty) return Refuse("a repeated group that may match nothing");
            // (.NET keeps what an earlier turn captured, where JavaScript forgets it.)
            if (most > 1 && atom.Drops) return Refuse("a repeated group in which another group doesn't take part each time");
            if (least == 0) { _sure.Clear(); _sure.UnionWith(before); }
            // (An optional group that matched nothing has matched in .NET; JavaScript would try it again another way.)
            if (most == 1 && least == 0 && atom.Empty) atom.Code = how.EndsWith("??", System.StringComparison.Ordinal) || how.EndsWith("}?", System.StringComparison.Ordinal) ? "(?:|" + atom.Code + ")" : "(?:" + atom.Code + "|)";
            else atom.Code += how;
            atom.Empty |= least == 0;
            atom.Drops |= least == 0 && atom.Captures;
            return atom;
        }

        // {2}, {2,}, {2,3}: a count, where { is otherwise itself.
        private bool CountAt(int at) => at + 1 < _p.Length && _p[at] == '{' && IsDigit(_p[at + 1]) && _p.IndexOf('}', at) is var close && close > 0
                                        && _p.Substring(at + 1, close - at - 1) is var inner && inner.All(c => IsDigit(c) || c == ',') && inner.Count(c => c == ',') <= 1;

        private static bool IsDigit(char c) => c is >= '0' and <= '9';

        private Part Atom()
        {
            var c = _p[_i++];
            switch (c)
            {
                case '(': return Group();
                case '[': return new Part { Code = Class() };
                case '.': return new Part { Code = _singleline ? "[^]" : "[^\\n]" };
                case '^': return new Part { Code = _multiline ? "(?<![^\\n])" : "(?<![^])", Empty = true, Assertion = true };
                case '$': return new Part { Code = _multiline ? "(?![^\\n])" : "(?=\\n?(?![^]))", Empty = true, Assertion = true };
                case '\\': return Escape();
                case '*' or '+' or '?': return Refuse("a quantifier after nothing");
                case '{' when CountAt(_i - 1): return Refuse("a quantifier after nothing");
                default: return new Part { Code = Letter(c) };
            }
        }

        // A letter of the pattern, in either case where case is ignored. (Those whose cases aren't two letters are the culture's.)
        private string Letter(char c)
        {
            if (!_ignoreCase || c < 128 && !char.IsLetter(c)) return Quote(c);
            if (c >= 128) { Refuse("a letter outside a-z where case is ignored"); return ""; }
            var (low, up) = (char.ToLowerInvariant(c), char.ToUpperInvariant(c));
            // (An i's cases are the browser's language's: see $rxSet.)
            return low == 'i' && !_invariant ? "[\u0001" + c + "\u0002]" : "[" + low + up + (low == 'k' ? "\\u212a" : "") + "]";
        }

        private static string Quote(char c) => "^$\\.*+?()[]{}|/-".IndexOf(c) >= 0 ? "\\" + c : c is >= ' ' and < '\x7f' ? c.ToString() : "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture);

        private Part Group()
        {
            var wrap = "(?:";
            var capture = -1;
            var look = false;
            var behind = false;
            if (Take("?:")) { }
            else if (Take("?=")) { wrap = "(?="; look = true; }
            else if (Take("?!")) { wrap = "(?!"; look = true; }
            else if (Take("?<=")) { wrap = "(?<="; look = behind = true; }
            else if (Take("?<!")) { wrap = "(?<!"; look = behind = true; }
            else if (Peek() == '?' && Peek(1) is '<' or '\'')
            {
                _i++;
                var close = _p[_i++] == '<' ? '>' : '\'';
                var end = _p.IndexOf(close, _i);
                var name = end < 0 ? "" : _p.Substring(_i, end - _i);
                if (name.Length == 0 || !name.All(x => char.IsLetterOrDigit(x) || x == '_') || IsDigit(name[0])) return Refuse("a group with a number or two names");
                if (_groups.Contains(name)) return Refuse("two groups of one name");
                _i = end + 1;
                capture = _groups.Count;
                _groups.Add(name);
                wrap = "(";
            }
            else if (Peek() == '?') return Refuse(Peek(1) == '>' ? "an atomic group" : Peek(1) == '(' ? "a conditional" : "options within the pattern");
            else if (!_explicit) { capture = _groups.Count; _groups.Add(null); wrap = "("; }
            var before = new HashSet<int>(_sure);
            if (capture >= 0) _open.Add(capture);
            var inner = Alternatives();
            if (!Take(")")) return Refuse("a ( without its )");
            if (behind && inner.Captures) return Refuse("a group within a lookbehind");
            if (wrap == "(?!" && inner.Captures) return Refuse("a group within a negative lookahead");
            if (look && wrap != "(?=") { _sure.Clear(); _sure.UnionWith(before); }
            if (capture >= 0) { _open.Remove(capture); _sure.Add(capture); if (inner.Empty) _hollow.Add(capture); }
            return new Part { Code = wrap + inner.Code + ")", Empty = look || inner.Empty, Drops = inner.Drops, Captures = inner.Captures || capture >= 0, Assertion = look };
        }

        private Part Escape()
        {
            if (!More) return Refuse("a \\ at its end");
            var c = _p[_i++];
            switch (c)
            {
                case 'b': case 'B':
                    // (A word's letters, and the joiners.)
                    return new Part { Code = c == 'b' ? "(?:(?<=[\u0001b\u0002])(?![\u0001b\u0002])|(?<![\u0001b\u0002])(?=[\u0001b\u0002]))" : "(?:(?<=[\u0001b\u0002])(?=[\u0001b\u0002])|(?<![\u0001b\u0002])(?![\u0001b\u0002]))", Empty = true, Assertion = true };
                case 'A': return new Part { Code = "(?<![^])", Empty = true, Assertion = true };
                case 'z': return new Part { Code = "(?![^])", Empty = true, Assertion = true };
                case 'Z': return new Part { Code = "(?=\\n?(?![^]))", Empty = true, Assertion = true };
                case 'G': return Refuse("\\G");
                case 'k':
                {
                    var end = Peek() is '<' or '\'' ? _p.IndexOf(Peek() == '<' ? '>' : '\'', _i + 1) : -1;
                    if (end < 0) return Refuse("a \\k without a name");
                    var name = _p.Substring(_i + 1, end - _i - 1);
                    _i = end + 1;
                    return Back(_groups.IndexOf(name));
                }
                case >= '1' and <= '9':
                {
                    if (IsDigit(Peek())) return Refuse("a \\ and two digits");
                    // (By .NET's numbers: the unnamed ones first. One that may come later isn't known here.)
                    var unnamed = _groups.Select((g, i) => (g, i)).Where(x => x.g is null).Select(x => x.i).ToList();
                    return Back(c - '1' < unnamed.Count && _groups.All(g => g is null) ? unnamed[c - '1'] : -1);
                }
            }
            _i--;
            if (Set() is { } set) return new Part { Code = "[" + set + "]" };
            return Char() is { } one ? new Part { Code = Letter(one) } : new Part();
        }

        private Part Back(int group)
        {
            if (group < 0 || _open.Contains(group) || !_sure.Contains(group)) return Refuse("a reference to a group that may not have matched");
            if (_ignoreCase) return Refuse("a reference to a group where case is ignored");
            return new Part { Code = "(?:\\" + (group + 1).ToString(CultureInfo.InvariantCulture) + ")", Empty = _hollow.Contains(group) };
        }

        // \d, \w, \s, \p{L} and their opposites, after the \, as a class's inside; null for another letter.
        private string? Set()
        {
            var c = Peek();
            if (c is 'd' or 'D' or 'w' or 'W' or 's' or 'S') { _i++; return "\u0001" + c + "\u0002"; }
            if (c is not ('p' or 'P')) return null;
            var end = _p.IndexOf('}', _i);
            var name = Peek(1) == '{' && end > 0 ? _p.Substring(_i + 2, end - _i - 2) : "";
            if (!Categories.Contains(name)) { Refuse("a \\p{...} that isn't a Unicode category"); return ""; }
            if (_ignoreCase && name is "Lu" or "Ll" or "Lt") { Refuse("\\p{" + name + "} where case is ignored"); return ""; }
            _i = end + 1;
            return "\u0001" + c + name + "\u0002";
        }

        private static readonly HashSet<string> Categories = new()
        {
            "L", "Lu", "Ll", "Lt", "Lm", "Lo", "M", "Mn", "Mc", "Me", "N", "Nd", "Nl", "No", "P", "Pc", "Pd", "Ps", "Pe", "Pi", "Pf", "Po", "S", "Sm", "Sc", "Sk", "So", "Z", "Zs", "Zl", "Zp",
        };

        // The letter an escape stands for.
        private char? Char(bool inClass = false)
        {
            var c = _p[_i++];
            switch (c)
            {
                case 't': return '\t';
                case 'n': return '\n';
                case 'r': return '\r';
                case 'f': return '\f';
                case 'v': return '\v';
                case 'a': return '\a';
                case 'e': return '\x1b';
                case 'b' when inClass: return '\b';
                case '0' when !IsDigit(Peek()): return '\0';
                case 'x': case 'u':
                {
                    var n = c == 'x' ? 2 : 4;
                    if (_i + n > _p.Length || !int.TryParse(_p.Substring(_i, n), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code)) { Refuse("an unfinished \\" + c); return null; }
                    _i += n;
                    return (char)code;
                }
                default:
                    if (c < 128 && (char.IsLetterOrDigit(c) || c == '_')) { Refuse("\\" + c); return null; }
                    return c;
            }
        }

        private string Class()
        {
            var sb = new StringBuilder(Take("^") ? "[^" : "[");
            var first = true;
            while (More && (first || Peek() != ']'))
            {
                first = false;
                if (Peek() == '[' && Peek(1) == ':') { Refuse("a [: in a class"); break; }
                char? from;
                if (Peek() == '\\')
                {
                    _i++;
                    if (!More) break;
                    if (Set() is { } set)
                    {
                        sb.Append(set);
                        if (Peek() == '-' && Peek(1) is not (']' or '\0')) Refuse("a range from a class");
                        continue;
                    }
                    from = Char(inClass: true);
                }
                else from = _p[_i++];
                if (from is not { } low) break;
                if (low == '-' && Peek() == '[') { Refuse("a class without another ([a-z-[aeiou]])"); break; }
                if (Peek() == '-' && Peek(1) is not (']' or '\0'))
                {
                    _i++;
                    if (Peek() == '[') { Refuse("a class without another ([a-z-[aeiou]])"); break; }
                    char? to;
                    if (Peek() == '\\') { _i++; if (Peek() is 'd' or 'D' or 'w' or 'W' or 's' or 'S' or 'p' or 'P') { Refuse("a range to a class"); break; } to = More ? Char(inClass: true) : null; }
                    else to = _p[_i++];
                    if (to is not { } high) break;
                    if (high < low) { Refuse("a range whose end is before its start"); break; }
                    sb.Append(Quote(low)).Append('-').Append(Quote(high));
                    if (_ignoreCase)
                    {
                        if (high >= 128) { Refuse("letters outside a-z where case is ignored"); break; }
                        for (var x = low; x <= high; x++) if (char.IsLetter(x)) sb.Append(Letter(x).Trim('[', ']'));
                    }
                }
                else sb.Append(Letter(low) is { Length: > 1 } both && both[0] == '[' && _ignoreCase && char.IsLetter(low) ? both.Trim('[', ']') : Quote(low));
            }
            if (!Take("]")) Refuse("a [ without its ]");
            return sb.Append(']').ToString();
        }
    }
}
