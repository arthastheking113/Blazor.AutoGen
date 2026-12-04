using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Blazor.AutoGen.Generator
{
    /// <summary>The route part of the assembly-level [RemoteConvention], read from the assembly that declares the interface.</summary>
    internal sealed record Convention(string Template, int Casing, bool StripAsync)
    {
        public const int AsIs = 0, Lower = 1, Kebab = 2;

        private static AttributeData? Find(IAssemblySymbol? assembly)
        {
            if (assembly is null) return null;
            foreach (var a in assembly.GetAttributes())
                if (a.AttributeClass is { Name: "RemoteConventionAttribute", ContainingNamespace: { Name: "AutoGen", ContainingNamespace: { Name: "Blazor", ContainingNamespace.IsGlobalNamespace: true } } })
                    return a;
            return null;
        }

        /// <summary>The route convention; null without the attribute or when it has no template (default routes).</summary>
        public static Convention? Of(IAssemblySymbol? assembly)
        {
            if (Find(assembly) is not { } a || a.ConstructorArguments.Length == 0 || a.ConstructorArguments[0].Value is not string template)
                return null;
            int casing = AsIs;
            var strip = true;
            foreach (var named in a.NamedArguments)
            {
                if (named.Key == "Casing" && named.Value.Value is int c) casing = c;
                if (named.Key == "StripAsyncSuffix" && named.Value.Value is bool b) strip = b;
            }
            return new Convention(template, casing, strip);
        }

        /// <summary>
        /// Whether method names pick the HTTP method: the default, unless the declaring assembly says
        /// [RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)].
        /// </summary>
        public static bool MethodsFromName(IAssemblySymbol? assembly)
        {
            if (Find(assembly) is not { } a) return true;
            foreach (var named in a.NamedArguments)
                if (named.Key == "HttpMethodInference" && named.Value.Value is int value) return value == 0; // FromName
            return true;
        }

        // First word of the method name -> HTTP method, for RemoteHttpMethodInference.FromName.
        private static readonly (string Word, string Method)[] Words =
        {
            ("Get", "GET"), ("Find", "GET"), ("List", "GET"), ("Search", "GET"), ("Count", "GET"), ("Fetch", "GET"), ("Load", "GET"),
            ("Delete", "DELETE"), ("Remove", "DELETE"),
            ("Update", "PUT"), ("Replace", "PUT"),
            ("Patch", "PATCH"),
        };

        /// <summary>The HTTP method a name asks for, and the word that decided it; POST and null when no word matches.</summary>
        public static (string Method, string? Word) FromName(string name)
        {
            foreach (var (word, method) in Words)
                if (name.StartsWith(word, System.StringComparison.Ordinal)
                    && (name.Length == word.Length || char.IsUpper(name[word.Length]) || char.IsDigit(name[word.Length]) || name[word.Length] == '_'))
                    return (method, word);
            return ("POST", null);
        }
    }

    internal static class Routes
    {
        /// <summary>
        /// Computes keys, routes and route diagnostics from the raw model. Runs in its own pipeline step, so Roslyn
        /// skips it whenever the raw model is unchanged (almost every keystroke).
        /// </summary>
        public static InterfaceModel Finish(InterfaceModel model)
        {
            var diagnostics = model.Diagnostics.ToList();
            var hasErrors = model.HasErrors;
            void Invalid(string route, string label, LocationInfo? at)
            {
                hasErrors = true;
                if (at is not null) diagnostics.Add(new DiagnosticInfo(Diagnostics.InvalidRoute.Id, at, new EquatableArray<string>(new[] { route, label })));
            }

            if (model.InterfaceRoute is not null && !IsValidTemplate(model.InterfaceRoute, null))
                Invalid(model.InterfaceRoute, model.TypeName, model.Location);

            var overloaded = new HashSet<string>(model.Methods.Where(m => m.IsRemote).GroupBy(m => m.Name).Where(g => g.Count() > 1).Select(g => g.Key));
            var counts = model.Methods.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Count());
            var seen = new Dictionary<string, int>();
            var routes = new List<RouteInfo>();
            var methods = new List<MethodModel>(model.Methods.Count);
            foreach (var m in model.Methods)
            {
                seen[m.Name] = seen.TryGetValue(m.Name, out var n) ? n + 1 : 1;
                var key = counts[m.Name] > 1 ? $"{m.Name}_{seen[m.Name]}" : m.Name;
                var route = "";
                var parameters = m.Parameters;
                if (m.IsRemote)
                {
                    var payload = m.Parameters.Where(p => !p.IsCancellationToken).Select(p => p.Name.TrimStart('@')).ToList();
                    var isOverload = overloaded.Contains(m.Name);
                    route = Method(model.RouteName, model.TypeName, model.InterfaceRoute, model.Convention, m.Name, m.DeclaredRoute, isOverload ? payload : null);
                    var label = isOverload ? $"{model.TypeName}.{m.Name}({string.Join(", ", payload)})" : $"{model.TypeName}.{m.Name}";
                    var names = new List<string>();
                    if (!IsValidTemplate(route, names)) Invalid(route, label, m.Location);
                    else if (BindRoute(m.Parameters, names, out var bound) is { } wrong)
                    {
                        hasErrors = true;
                        if (m.Location is not null)
                            diagnostics.Add(new DiagnosticInfo(Diagnostics.RouteParameter.Id, m.Location, new EquatableArray<string>(new[] { route, label, wrong })));
                    }
                    else
                    {
                        parameters = bound;
                        routes.Add(new RouteInfo(route, label, m.Location, m.HttpMethod));
                    }
                }
                methods.Add(m with { Key = key, Route = route, Parameters = parameters });
            }

            return model with
            {
                Methods = new EquatableArray<MethodModel>(methods),
                Routes = new EquatableArray<RouteInfo>(routes),
                Diagnostics = new EquatableArray<DiagnosticInfo>(diagnostics),
                HasErrors = hasErrors,
                DefaultNaming = model.InterfaceRoute is null && model.Convention is null,
            };
        }

        private static bool IsRemote(AttributeData a) =>
            a.AttributeClass is { Name: "RemoteAttribute", ContainingNamespace: { Name: "AutoGen", ContainingNamespace: { Name: "Blazor", ContainingNamespace.IsGlobalNamespace: true } } };

        /// <summary>Route of an interface or method from [Remote("...")] or [Remote(Route = "...")]; null when not set.</summary>
        public static string? Declared(ISymbol symbol)
        {
            foreach (var a in symbol.GetAttributes())
            {
                if (!IsRemote(a)) continue;
                foreach (var argument in a.ConstructorArguments)
                    if (argument.Value is string fromCtor) return fromCtor;
                foreach (var named in a.NamedArguments)
                    if (named.Key == "Route" && named.Value.Value is string fromProperty) return fromProperty;
            }
            return null;
        }

        /// <summary>
        /// HTTP method of an interface or method from [Remote(RemoteHttpMethod.Get)] or [Remote(Method = ...)];
        /// null when not set, so a method without one falls back to its interface's.
        /// </summary>
        public static string? DeclaredMethod(ISymbol symbol)
        {
            foreach (var a in symbol.GetAttributes())
            {
                if (!IsRemote(a)) continue;
                foreach (var argument in a.ConstructorArguments)
                    if (argument.Kind == TypedConstantKind.Enum && argument.Value is int fromCtor) return HttpMethod(fromCtor);
                foreach (var named in a.NamedArguments)
                    if (named.Key == "Method" && named.Value.Value is int fromProperty) return HttpMethod(fromProperty);
            }
            return null;
        }

        /// <summary>RemoteHttpMethod values, in declaration order. An undefined value (a cast int) means POST.</summary>
        private static string HttpMethod(int value) => value switch
        {
            1 => "GET",
            2 => "PUT",
            3 => "PATCH",
            4 => "DELETE",
            _ => "POST",
        };

        /// <summary>GET and DELETE carry their parameters in the query string; the others in a JSON body.</summary>
        public static bool InQuery(string httpMethod) => httpMethod is "GET" or "DELETE";

        public static string Trim(string route) => route.Trim().TrimStart('~').Trim('/');

        private static readonly System.Text.RegularExpressions.Regex NumberConstraint =
            new(":(?:int|long|float|double|decimal)(?=:|$)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>
        /// ASP.NET Core matches routes case-insensitively and ignores a trailing slash; a {parameter} matches the same
        /// requests whatever its name. The constraint stays: {id:int} outranks {name}, so the two aren't ambiguous.
        /// </summary>
        public static string Comparable(string route)
        {
            var trimmed = Trim(route).ToLowerInvariant();
            if (trimmed.IndexOf('{') < 0) return trimmed;
            var sb = new StringBuilder(trimmed.Length);
            for (var i = 0; i < trimmed.Length; i++)
            {
                var end = trimmed[i] == '{' ? trimmed.IndexOf('}', i) : -1;
                if (end < 0) { sb.Append(trimmed[i]); continue; }
                // A controller's {id?} or {id=1} also matches a value there: compared as a plain parameter. A catch-all
                // ({*path}) ranks below any parameter, so it's never ambiguous with one: it keeps its own marker.
                var token = trimmed.Substring(i + 1, end - i - 1);
                if (token.StartsWith("*")) { sb.Append("{*}"); i = end; continue; }
                var equals = token.IndexOf('=');
                if (equals >= 0) token = token.Substring(0, equals);
                token = token.TrimEnd('?');
                var colon = token.IndexOf(':');
                // "5" passes int, long, float, double and decimal alike: two of those are as ambiguous as one twice.
                var constraint = colon < 0 ? "" : NumberConstraint.Replace(token.Substring(colon), ":number");
                sb.Append('{').Append(constraint).Append('}');
                i = end;
            }
            return sb.ToString();
        }

        /// <summary>
        /// Marks the parameters the route's {names} fill. Returns the first name that isn't a parameter, names one twice,
        /// or names one that isn't a single simple value; null when all bind.
        /// </summary>
        private static string? BindRoute(EquatableArray<ParameterModel> parameters, List<string> names, out EquatableArray<ParameterModel> bound)
        {
            bound = parameters;
            if (names.Count == 0) return null;
            var result = parameters.ToArray();
            // ASP.NET Core refuses a template naming a parameter twice, ignoring case ({id}/{ID}) when it maps the endpoint.
            var seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                if (!seen.Add(name)) return name;
                var index = Match(result.Where(p => !p.IsCancellationToken).ToList(), name, out var match) ? System.Array.IndexOf(result, match) : -1;
                if (index < 0 || result[index].InRoute || result[index].Scalar is null) return name;
                result[index] = result[index] with { InRoute = true };
            }
            bound = new EquatableArray<ParameterModel>(result);
            return null;
        }

        /// <summary>
        /// The parameter a route's {name} fills: the one of that exact name, else the only one that matches ignoring case
        /// (ASP.NET route values ignore case). False when none matches, or several do and none exactly.
        /// </summary>
        internal static bool Match(IReadOnlyList<ParameterModel> parameters, string name, out ParameterModel match)
        {
            match = parameters.FirstOrDefault(p => p.Name.TrimStart('@') == name)!;
            if (match is not null) return true;
            var loose = parameters.Where(p => string.Equals(p.Name.TrimStart('@'), name, System.StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            match = loose.Count == 1 ? loose[0] : null!;
            return match is not null;
        }

        public static bool IsAbsolute(string route) => route.TrimStart().StartsWith("/") || route.TrimStart().StartsWith("~/");

        /// <summary>
        /// A path of literal segments and {name} or {name:constraint} parameters: no leftover [tokens], query, spaces,
        /// quotes, empty, "." or ".." segments, and no optional (?), default (=) or catch-all (*) parameters. The names found are
        /// added to <paramref name="names"/>.
        /// </summary>
        public static bool IsValidTemplate(string route, List<string>? names)
        {
            var trimmed = Trim(route);
            if (trimmed.Length == 0 || trimmed.Contains("//") || trimmed.Contains("}{")) return false;
            // "." and ".." segments: the client's URI resolves them away, the server's route keeps them, so calls get 404.
            foreach (var segment in trimmed.Split('/'))
                if (segment is "." or "..") return false;
            for (var i = 0; i < trimmed.Length; i++)
            {
                var c = trimmed[i];
                if (c == '{')
                {
                    var end = trimmed.IndexOf('}', i);
                    if (end < 0) return false;
                    var token = trimmed.Substring(i + 1, end - i - 1);
                    var colon = token.IndexOf(':');
                    var name = colon < 0 ? token : token.Substring(0, colon);
                    if (!IsIdentifier(name) || colon == token.Length - 1) return false;
                    foreach (var t in token)
                        if (t is '{' or '/' or '?' or '*' or '=' or '#' or '\\' or '"' || char.IsWhiteSpace(t)) return false;
                    names?.Add(name);
                    i = end;
                    continue;
                }
                // '"' and '\' would also break the C# string literals the route is generated into.
                if (c is '}' or '[' or ']' or '?' or '#' or '\\' or '"' || char.IsWhiteSpace(c)) return false;
            }
            return true;
        }

        private static bool IsIdentifier(string name)
        {
            if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_')) return false;
            foreach (var c in name)
                if (!(char.IsLetterOrDigit(c) || c == '_')) return false;
            return true;
        }

        public static string ServiceName(string interfaceName)
        {
            var name = interfaceName.Length > 1 && interfaceName[0] == 'I' && char.IsUpper(interfaceName[1]) ? interfaceName.Substring(1) : interfaceName;
            return name.Length > "Service".Length && name.EndsWith("Service") ? name.Substring(0, name.Length - "Service".Length) : name;
        }

        public static string StripAsync(string name) =>
            name.Length > "Async".Length && name.EndsWith("Async") ? name.Substring(0, name.Length - "Async".Length) : name;

        public static string Case(string text, int casing) => casing switch
        {
            Convention.Lower => text.ToLowerInvariant(),
            Convention.Kebab => Kebab(text),
            _ => text,
        };

        /// <summary>GetForecast -> get-forecast, HTTPServer -> http-server, Item2Name -> item2-name.</summary>
        public static string Kebab(string text)
        {
            var sb = new StringBuilder(text.Length + 4);
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c is '_' or ' ') { if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-'); continue; }
                if (char.IsUpper(c) && i > 0 && sb.Length > 0 && sb[sb.Length - 1] != '-'
                    && (char.IsLower(text[i - 1]) || char.IsDigit(text[i - 1]) || (i + 1 < text.Length && char.IsLower(text[i + 1]) && char.IsUpper(text[i - 1]))))
                    sb.Append('-');
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>The route every method of the interface starts from, when the method has no absolute route.</summary>
        public static string Base(string fullName, string interfaceName, string? interfaceRoute, Convention? convention)
        {
            if (interfaceRoute is not null) return Trim(interfaceRoute);
            if (convention is null) return "_remote/" + fullName;
            var withService = Tokens(convention.Template, service: Case(ServiceName(interfaceName), convention.Casing), method: null);
            return Trim(withService.Replace("//", "/"));
        }

        /// <summary>The final route of one method.</summary>
        public static string Method(string fullName, string interfaceName, string? interfaceRoute, Convention? convention,
            string methodName, string? methodRoute, IReadOnlyList<string>? overloadParameters)
        {
            if (methodRoute is not null)
                return IsAbsolute(methodRoute)
                    ? Trim(methodRoute)
                    : Base(fullName, interfaceName, interfaceRoute, convention) + "/" + Trim(methodRoute);

            var casing = convention?.Casing ?? Convention.AsIs;
            var name = convention is { StripAsync: true } ? StripAsync(methodName) : methodName;
            var segment = Case(name, casing);
            if (overloadParameters is not null && overloadParameters.Count > 0)
                segment += "-" + string.Join("-", overloadParameters.Select(p => Case(p, casing)));

            if (interfaceRoute is null && convention is not null)
            {
                var template = Tokens(convention.Template, service: Case(ServiceName(interfaceName), casing), method: segment);
                var hasMethodToken = convention.Template.Contains("[method]") || convention.Template.Contains("[action]");
                return Trim(hasMethodToken ? template : template + "/" + segment);
            }
            return Base(fullName, interfaceName, interfaceRoute, convention) + "/" + segment;
        }

        private static string Tokens(string template, string service, string? method)
        {
            var result = template.Replace("[service]", service).Replace("[controller]", service);
            return method is null
                ? result.Replace("[method]", "").Replace("[action]", "")
                : result.Replace("[method]", method).Replace("[action]", method);
        }

        /// <summary>
        /// From controller class templates ("api/[controller]", "api/v1/orders"), the RemoteConvention that gives
        /// remote endpoints the same shape: (template, casing name or null, example).
        /// </summary>
        public static (string Template, string? Casing, string Example)? Suggest(IEnumerable<ControllerInfo> controllers)
        {
            var templates = controllers.SelectMany(c => c.ClassTemplates).Where(t => Trim(t).Length > 0).ToList();
            if (templates.Count == 0) return null;

            var prefixes = new List<string>();
            var literalNames = new List<string>();
            foreach (var template in templates)
            {
                var segments = Trim(template).Split('/');
                var literal = segments.TakeWhile(s => s.IndexOf('[') < 0 && s.IndexOf('{') < 0).ToList();
                if (literal.Count == segments.Length) { literalNames.Add(literal[literal.Count - 1]); literal.RemoveAt(literal.Count - 1); }
                prefixes.Add(string.Join("/", literal));
            }
            var prefix = prefixes.GroupBy(p => p).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, System.StringComparer.Ordinal).First().Key;

            string? casing = null;
            if (!templates.Any(t => t.Contains("[controller]")) && literalNames.Count > 0)
            {
                if (literalNames.Any(n => n.Contains('-'))) casing = "KebabCase";
                else if (literalNames.All(n => n == n.ToLowerInvariant())) casing = "LowerCase";
            }
            return ((prefix.Length > 0 ? prefix + "/" : "") + "[service]/[method]", casing, Trim(templates[0]));
        }
    }
}
