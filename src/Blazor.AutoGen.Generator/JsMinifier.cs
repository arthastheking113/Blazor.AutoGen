using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// Removes the whitespace and comments of the JavaScript the generator writes (and of [JsTemplate]s), without
    /// changing what it does. Strings, template literals and regular expression literals are copied as they are. A line
    /// break is kept where removing it could join two statements (automatic semicolon insertion): after anything but
    /// ; { } and ,. Of the names, Shorten changes only the runtime's own: the app's stay, for the page's scripts and for errors.
    /// </summary>
    internal static class JsMinifier
    {
        public static string Minify(string js) => Minify(js, null);

        /// <summary>
        /// A minified script with these names written short, the most used with the shortest. Each becomes one that the
        /// script doesn't have as a variable, everywhere, parameters of that name included: what each means stays the same.
        /// </summary>
        public static string Shorten(string js, IEnumerable<string> names)
        {
            var may = new HashSet<string>(names, StringComparer.Ordinal);
            var uses = new Dictionary<string, int>(StringComparer.Ordinal);
            js = Minify(js, w => { uses[w] = uses.TryGetValue(w, out var n) ? n + 1 : 1; return w; });
            var shorter = new Dictionary<string, string>(StringComparer.Ordinal);
            var next = 0;
            foreach (var name in uses.Where(u => may.Contains(u.Key) || u.Value > 1 && u.Key.StartsWith(ForKey, StringComparison.Ordinal)).OrderByDescending(u => u.Value).ThenBy(u => u.Key, StringComparer.Ordinal).Select(u => u.Key))
            {
                string to;
                do to = Short(next++); while (uses.ContainsKey(to) || to is "do" or "if" or "in" or "of" or "as");
                shorter[name] = to;
            }
            var made = shorter.Where(s => s.Key.StartsWith(ForKey, StringComparison.Ordinal)).Select(s => s.Value + "=" + s.Key).ToList();
            js = Minify(js, w => shorter.TryGetValue(w, out var to) ? to : w);
            return made.Count == 0 ? js : js.Insert(js.IndexOf('{') + 1, "const " + string.Join(",", made) + ";");
        }

        // The key of a field that isn't the page's to see, Symbol.for("Type.Name"): made once for the script, at its start.
        private const string ForKey = "Symbol.for(\"";

        private static readonly Regex ForKeyAt = new(@"\GSymbol\.for\(""[^""\\]*""\)", RegexOptions.CultureInvariant);

        private const string Letters = "etnoisarldcuhfpmgybvwkxETSACRNLMDPIOBHFGUVWKXYjqzJQZ";

        // e, t, ..., Z, ee, et, ...
        private static string Short(int n) => n < Letters.Length ? Letters[n].ToString() : Short(n / Letters.Length - 1) + Letters[n % Letters.Length];

        // name: what to write for a variable's name (not for a property's: a.name, or { name: 1 }).
        private static string Minify(string js, Func<string, string>? name)
        {
            var sb = new StringBuilder(js.Length);
            char last = '\0';          // the last character written
            var word = "";             // the last identifier or keyword written, for "return /re/"
            var space = false;
            var newline = false;
            var i = 0;
            while (i < js.Length)
            {
                var c = js[i];
                if (c == '\n' || c == '\r') { newline = true; i++; continue; }
                if (c == ' ' || c == '\t') { space = true; i++; continue; }
                if (c == '/' && i + 1 < js.Length && js[i + 1] == '/')
                {
                    while (i < js.Length && js[i] != '\n') i++;
                    newline = true;
                    continue;
                }
                if (c == '/' && i + 1 < js.Length && js[i + 1] == '*')
                {
                    var end = js.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                    var comment = end < 0 ? js.Substring(i) : js.Substring(i, end + 2 - i);
                    if (comment.IndexOf('\n') >= 0) newline = true; else space = true;
                    i = end < 0 ? js.Length : end + 2;
                    continue;
                }

                // Whitespace before this token: a line break where it may end a statement, a space between two words.
                if (sb.Length > 0 && (space || newline))
                {
                    // (A } may end an expression, f = x => { ... }, which the line break then ends as a statement.)
                    if (newline && ";{,".IndexOf(last) < 0 && !(last == '}' && "}),];:".IndexOf(c) >= 0)) sb.Append('\n');
                    else if (Joins(last, c)) sb.Append(' ');
                }
                space = newline = false;

                int start = i;
                if (c == '"' || c == '\'') i = SkipString(js, i);
                else if (c == '`')
                {
                    // A template literal: its text as it is, its ${...} expressions minified.
                    i = Template(js, i, sb, name);
                    last = '`';
                    word = "";
                    continue;
                }
                else if (c == '/' && RegexMayStart(last, word)) i = SkipRegex(js, i);
                else if (IsWord(c))
                {
                    // (Symbol.for("X")in x: a name in its place needs the space.)
                    if (IsWord(last) && sb.Length > 0 && IsWord(sb[sb.Length - 1])) sb.Append(' ');
                    while (i < js.Length && IsWord(js[i])) i++;
                    if (name is not null && c == 'S' && last != '.' && i - start == 6 && ForKeyAt.Match(js, start) is { Success: true } key) i += key.Length - 6;
                    word = last == '.' ? "" : js.Substring(start, i - start); // obj.return is a name, not a keyword
                    // (last is the character before the word: a . or, in an object, a { or a comma, which a : then follows.)
                    if (name is null || last == '.' && !(sb.Length > 1 && sb[sb.Length - 2] == '.') || char.IsDigit(c) || "{,".IndexOf(last) >= 0 && Next(js, i) == ':') sb.Append(js, start, i - start);
                    else
                    {
                        var written = name(js.Substring(start, i - start));
                        sb.Append(written);
                        last = written[written.Length - 1];
                        continue;
                    }
                    last = js[i - 1];
                    continue;
                }
                else if (c == '(' && "(,[=:?".IndexOf(last) >= 0 && NumberInParentheses(js, i) is { } end)
                {
                    // f((5), (-1)), a === (1): a number between delimiters needs no parentheses (where a . or an operator
                    // may follow, as in (5).toString() or (-1) ** 2, they stay).
                    sb.Append(js, i + 1, end - i - 1);
                    last = js[end - 1];
                    word = "";
                    i = end + 1;
                    continue;
                }
                else i++;
                sb.Append(js, start, i - start);
                last = js[i - 1];
                word = "";
            }
            return sb.ToString();
        }

        // The end (the ')') of "(digits)" or "(-digits)" at i, with an optional fraction, when what follows is ) , ] ; : ? }
        // or nothing.
        private static int? NumberInParentheses(string js, int i)
        {
            var k = i + 1;
            if (k < js.Length && js[k] == '-') k++;
            var digits = k;
            while (k < js.Length && char.IsDigit(js[k])) k++;
            if (k == digits) return null;
            if (k < js.Length && js[k] == '.')
            {
                var fraction = ++k;
                while (k < js.Length && char.IsDigit(js[k])) k++;
                if (k == fraction) return null;
            }
            if (k >= js.Length || js[k] != ')') return null;
            var next = k + 1;
            while (next < js.Length && js[next] == ' ') next++;
            // (-1.5)?.toFixed(2) keeps them: -1.5?.toFixed(2) is -(1.5?.toFixed(2)).
            if (next + 1 < js.Length && js[next] == '?' && js[next + 1] == '.') return null;
            return next >= js.Length || "),];:?}".IndexOf(js[next]) >= 0 ? k : null;
        }

        // A template literal from its opening ` at i: copied, each ${...} expression minified. Returns the index after it.
        private static int Template(string js, int i, StringBuilder sb, Func<string, string>? name)
        {
            sb.Append('`');
            i++;
            while (i < js.Length && js[i] != '`')
            {
                if (js[i] == '\\') { sb.Append(js, i, System.Math.Min(2, js.Length - i)); i += 2; }
                else if (js[i] == '$' && i + 1 < js.Length && js[i + 1] == '{')
                {
                    var end = SkipExpression(js, i + 2, out var closed); // after its }
                    if (!closed) { sb.Append(js, i, js.Length - i); return js.Length; } // not a template this reads: as it is
                    sb.Append("${").Append(Minify(js.Substring(i + 2, end - 1 - (i + 2)), name)).Append('}');
                    i = end;
                }
                else sb.Append(js[i++]);
            }
            if (i < js.Length) { sb.Append('`'); i++; }
            return i;
        }

        // The next character that isn't a space, from i.
        private static char Next(string js, int i)
        {
            while (i < js.Length && char.IsWhiteSpace(js[i])) i++;
            return i < js.Length ? js[i] : '\0';
        }

        private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '$' || c > 127;

        // Two tokens that would read as one without the space: words, numbers, and + +, - -, / /.
        private static bool Joins(char before, char after) =>
            IsWord(before) && IsWord(after) || before == after && (before == '+' || before == '-' || before == '/') || before == '.' && char.IsDigit(after)
            || char.IsDigit(before) && after == '.'; // 5 .toString()

        // A '/' starts a regular expression after an operator or punctuation, or after a keyword that takes an expression.
        private static bool RegexMayStart(char last, string word) =>
            last == '\0' || "(,=:[!&|?{};+-*%<>~^".IndexOf(last) >= 0
            || word is "return" or "typeof" or "case" or "do" or "else" or "in" or "of" or "new" or "delete" or "void" or "throw" or "yield" or "await";

        private static int SkipString(string js, int i)
        {
            var quote = js[i++];
            while (i < js.Length && js[i] != quote)
                i += js[i] == '\\' ? 2 : 1;
            return System.Math.Min(i + 1, js.Length);
        }

        private static int SkipTemplate(string js, int i)
        {
            i++;
            while (i < js.Length && js[i] != '`')
            {
                if (js[i] == '\\') i += 2;
                else if (js[i] == '$' && i + 1 < js.Length && js[i + 1] == '{') i = SkipExpression(js, i + 2, out _);
                else i++;
            }
            return System.Math.Min(i + 1, js.Length);
        }

        // From after "${" to after its "}", over nested braces, strings, templates, comments and regular expressions
        // (whose quotes and braces, /"/ or /\{/, aren't the expression's). closed: whether the "}" was found.
        private static int SkipExpression(string js, int i, out bool closed)
        {
            var depth = 1;
            char last = '{';
            var word = "";
            while (i < js.Length && depth > 0)
            {
                var c = js[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '/' && i + 1 < js.Length && js[i + 1] is '/' or '*')
                {
                    var end = js[i + 1] == '/' ? js.IndexOf('\n', i) : js.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                    i = end < 0 ? js.Length : js[i + 1] == '/' ? end : end + 2;
                    continue;
                }
                var start = i;
                if (c == '"' || c == '\'') i = SkipString(js, i);
                else if (c == '`') i = SkipTemplate(js, i);
                else if (c == '/' && RegexMayStart(last, word)) i = SkipRegex(js, i);
                else if (IsWord(c))
                {
                    while (i < js.Length && IsWord(js[i])) i++;
                    word = last == '.' ? "" : js.Substring(start, i - start);
                    last = js[i - 1];
                    continue;
                }
                else
                {
                    if (c == '{') depth++;
                    else if (c == '}') depth--;
                    i++;
                }
                last = js[i - 1];
                word = "";
            }
            closed = depth == 0;
            return System.Math.Min(i, js.Length);
        }

        private static int SkipRegex(string js, int i)
        {
            i++;
            var inClass = false;
            while (i < js.Length && (inClass || js[i] != '/'))
            {
                if (js[i] == '\\') i++;
                else if (js[i] == '[') inClass = true;
                else if (js[i] == ']') inClass = false;
                else if (js[i] == '\n') return i; // not a regular expression after all
                i++;
            }
            i = System.Math.Min(i + 1, js.Length);
            while (i < js.Length && char.IsLetter(js[i])) i++; // flags
            return i;
        }
    }
}
