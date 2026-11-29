using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Blazor.AutoGen.Generator
{
    /// <summary>The assembly-level [RemoteConvention], read from the assembly that declares the interface.</summary>
    internal sealed record Convention(string Template, int Casing, bool StripAsync)
    {
        public const int AsIs = 0, Lower = 1, Kebab = 2;

        public static Convention? Of(IAssemblySymbol? assembly)
        {
            if (assembly is null) return null;
            foreach (var a in assembly.GetAttributes())
            {
                if (a.AttributeClass is not { Name: "RemoteConventionAttribute", ContainingNamespace: { Name: "AutoGen", ContainingNamespace: { Name: "Blazor", ContainingNamespace.IsGlobalNamespace: true } } }) continue;
                var template = a.ConstructorArguments.Length > 0 ? a.ConstructorArguments[0].Value as string : null;
                int casing = AsIs;
                var strip = true;
                foreach (var named in a.NamedArguments)
                {
                    if (named.Key == "Casing" && named.Value.Value is int c) casing = c;
                    if (named.Key == "StripAsyncSuffix" && named.Value.Value is bool b) strip = b;
                }
                return new Convention(template ?? "", casing, strip);
            }
            return null;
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

            if (model.InterfaceRoute is not null && !IsValidLiteral(model.InterfaceRoute))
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
                if (m.IsRemote)
                {
                    var payload = m.Parameters.Where(p => !p.IsCancellationToken).Select(p => p.Name.TrimStart('@')).ToList();
                    var isOverload = overloaded.Contains(m.Name);
                    route = Method(model.RouteName, model.TypeName, model.InterfaceRoute, model.Convention, m.Name, m.DeclaredRoute, isOverload ? payload : null);
                    var label = isOverload ? $"{model.TypeName}.{m.Name}({string.Join(", ", payload)})" : $"{model.TypeName}.{m.Name}";
                    if (IsValidLiteral(route)) routes.Add(new RouteInfo(route, label, m.Location));
                    else Invalid(route, label, m.Location);
                }
                methods.Add(m with { Key = key, Route = route });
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

        /// <summary>Route of an interface or method from [Remote("...")] or [Remote(Route = "...")]; null when not set.</summary>
        public static string? Declared(ISymbol symbol)
        {
            foreach (var a in symbol.GetAttributes())
            {
                if (a.AttributeClass is not { Name: "RemoteAttribute", ContainingNamespace: { Name: "AutoGen", ContainingNamespace: { Name: "Blazor", ContainingNamespace.IsGlobalNamespace: true } } }) continue;
                if (a.ConstructorArguments.Length > 0 && a.ConstructorArguments[0].Value is string fromCtor) return fromCtor;
                foreach (var named in a.NamedArguments)
                    if (named.Key == "Route" && named.Value.Value is string fromProperty) return fromProperty;
            }
            return null;
        }

        public static string Trim(string route) => route.Trim().TrimStart('~').Trim('/');

        /// <summary>ASP.NET Core matches routes case-insensitively and ignores a trailing slash.</summary>
        public static string Comparable(string route) => Trim(route).ToLowerInvariant();

        public static bool IsAbsolute(string route) => route.TrimStart().StartsWith("/") || route.TrimStart().StartsWith("~/");

        /// <summary>A literal path: no {parameters}, leftover [tokens], query, spaces or empty segments.</summary>
        public static bool IsValidLiteral(string route)
        {
            var trimmed = Trim(route);
            if (trimmed.Length == 0 || trimmed.Contains("//")) return false;
            foreach (var c in trimmed)
                if (c is '{' or '}' or '[' or ']' or '?' or '#' or '\\' || char.IsWhiteSpace(c)) return false;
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
