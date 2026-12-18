using System.Text;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// Removes the whitespace and comments of the JavaScript the generator writes (and of [JsTemplate]s), without
    /// changing what it does. Strings, template literals and regular expression literals are copied as they are. A line
    /// break is kept where removing it could join two statements (automatic semicolon insertion): after anything but
    /// ; { } and ,. Names aren't shortened: the script calls the page's names, and Brotli takes care of repetition.
    /// </summary>
    internal static class JsMinifier
    {
        public static string Minify(string js)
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
                    if (newline && ";{},".IndexOf(last) < 0) sb.Append('\n');
                    else if (Joins(last, c)) sb.Append(' ');
                }
                space = newline = false;

                int start = i;
                if (c == '"' || c == '\'') i = SkipString(js, i);
                else if (c == '`') i = SkipTemplate(js, i);
                else if (c == '/' && RegexMayStart(last, word)) i = SkipRegex(js, i);
                else if (IsWord(c))
                {
                    while (i < js.Length && IsWord(js[i])) i++;
                    word = last == '.' ? "" : js.Substring(start, i - start); // obj.return is a name, not a keyword
                    sb.Append(js, start, i - start);
                    last = js[i - 1];
                    continue;
                }
                else i++;
                sb.Append(js, start, i - start);
                last = js[i - 1];
                word = "";
            }
            return sb.ToString();
        }

        private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '$' || c > 127;

        // Two tokens that would read as one without the space: words, numbers, and + +, - -, / /.
        private static bool Joins(char before, char after) =>
            IsWord(before) && IsWord(after) || before == after && (before == '+' || before == '-' || before == '/') || before == '.' && char.IsDigit(after);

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
                else if (js[i] == '$' && i + 1 < js.Length && js[i + 1] == '{') i = SkipExpression(js, i + 2);
                else i++;
            }
            return System.Math.Min(i + 1, js.Length);
        }

        // From after "${" to after its "}", over nested braces, strings, templates and regular expressions (whose
        // quotes and braces, /"/ or /\{/, aren't the expression's).
        private static int SkipExpression(string js, int i)
        {
            var depth = 1;
            char last = '{';
            var word = "";
            while (i < js.Length && depth > 0)
            {
                var c = js[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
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
