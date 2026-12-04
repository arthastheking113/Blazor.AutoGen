using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// Reads MVC controllers the way MVC itself finds them: public, non-abstract classes named *Controller or
    /// marked [Controller]/[ApiController], not [NonController]. Only attribute routes can be known at compile time;
    /// conventionally routed actions are skipped.
    /// </summary>
    internal static class Controllers
    {
        private static bool IsMvc(INamedTypeSymbol? type, string name) =>
            type is not null && type.Name == name && type.ContainingNamespace?.ToDisplayString() == "Microsoft.AspNetCore.Mvc";

        private static bool HasAttribute(ISymbol symbol, string name) => symbol.GetAttributes().Any(a => IsMvc(a.AttributeClass, name));

        private static bool DerivesFrom(INamedTypeSymbol? attributeClass, string name, string ns = "Microsoft.AspNetCore.Mvc")
        {
            for (var t = attributeClass; t is not null; t = t.BaseType)
                if (t.Name == name && t.ContainingNamespace?.ToDisplayString() == ns) return true;
            return false;
        }

        // Its public methods and those it inherits, as MVC finds actions: a base controller's actions are this one's too.
        // An override stands for the base method; a 'new' one doesn't (MVC sees both). MVC's own Controller and
        // ControllerBase have none.
        private static IEnumerable<IMethodSymbol> Actions(INamedTypeSymbol type)
        {
            var overridden = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object
                                && t.ContainingNamespace?.ToDisplayString() != "Microsoft.AspNetCore.Mvc"; t = t.BaseType)
                foreach (var method in t.GetMembers().OfType<IMethodSymbol>())
                {
                    if (overridden.Contains(method.OriginalDefinition)) continue;
                    for (var o = method.OverriddenMethod; o is not null; o = o.OverriddenMethod) overridden.Add(o.OriginalDefinition);
                    yield return method;
                }
        }

        // An action's attributes as MVC reads them (inherit: true): its own and those of the methods it overrides.
        private static IEnumerable<AttributeData> Attributes(IMethodSymbol method)
        {
            for (var m = method; m is not null; m = m.OverriddenMethod)
                foreach (var a in m.GetAttributes())
                    yield return a;
        }

        private static IMethodSymbol Root(IMethodSymbol method)
        {
            while (method.OverriddenMethod is not null) method = method.OverriddenMethod;
            return method;
        }

        private static bool IsRouting(AttributeData a) =>
            DerivesFrom(a.AttributeClass, "HttpMethodAttribute", "Microsoft.AspNetCore.Mvc.Routing")
            || IsMvc(a.AttributeClass, "AcceptVerbsAttribute") || IsMvc(a.AttributeClass, "RouteAttribute");

        // Route and verb attributes aren't merged down an override chain: MVC takes the method's own or, with none, those
        // of the method it first overrides (GetBaseDefinition), never the ones in between.
        private static List<AttributeData> RoutingAttributes(IMethodSymbol method)
        {
            var own = method.GetAttributes().Where(IsRouting).ToList();
            return own.Count > 0 ? own : Root(method).GetAttributes().Where(IsRouting).ToList();
        }

        // Not actions to MVC: overrides of object's methods, and the Dispose that implements IDisposable.
        private static bool IsObjectOrDispose(IMethodSymbol method, INamedTypeSymbol type) =>
            Root(method).ContainingType.SpecialType == SpecialType.System_Object
            || method.Name == "Dispose" && method.Parameters.Length == 0 && type.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_IDisposable);

        public static ControllerInfo? Read(INamedTypeSymbol type)
        {
            if (type.IsAbstract || type.IsGenericType || type.DeclaredAccessibility != Accessibility.Public || type.TypeKind != TypeKind.Class) return null;
            if (HasAttribute(type, "NonControllerAttribute")) return null;

            var markedController = false;
            for (var t = type; t is not null && !markedController; t = t.BaseType)
                markedController = t.GetAttributes().Any(a => DerivesFrom(a.AttributeClass, "ControllerAttribute"));
            if (!type.Name.EndsWith("Controller") && !markedController) return null;

            var controllerName = type.Name.EndsWith("Controller") && type.Name.Length > "Controller".Length
                ? type.Name.Substring(0, type.Name.Length - "Controller".Length)
                : type.Name;

            // [Route] is inherited: the nearest class that has it supplies the templates.
            var classTemplates = new List<string>();
            for (var t = type; t is not null && classTemplates.Count == 0; t = t.BaseType)
                classTemplates.AddRange(t.GetAttributes().Where(a => IsMvc(a.AttributeClass, "RouteAttribute")).Select(Template).Where(x => x is not null)!);

            var found = new List<RouteInfo>();
            foreach (var method in Actions(type))
            {
                if (method.MethodKind != MethodKind.Ordinary || method.IsStatic || method.IsAbstract || method.IsGenericMethod
                    || method.DeclaredAccessibility != Accessibility.Public || IsObjectOrDispose(method, type)
                    || Attributes(method).Any(a => IsMvc(a.AttributeClass, "NonActionAttribute")))
                    continue;

                var routing = RoutingAttributes(method);
                var verbs = routing.Where(a => !IsMvc(a.AttributeClass, "RouteAttribute")).ToList();
                var routes = routing.Where(a => IsMvc(a.AttributeClass, "RouteAttribute")).ToList();
                // A [Route] on the action takes the methods of its verb attributes without a template (one with a template is
                // its own route), or any method when it has none.
                var silent = verbs.Where(v => Template(v) is null).ToList();
                var routeMethods = silent.Count == 0 ? Any : silent.SelectMany(Methods).Distinct().ToList();

                // A verb attribute without a template next to a [Route] only limits that route's methods: it adds no route.
                var entries = verbs.Select(v => (Template: Template(v), Methods: Methods(v)))
                    .Where(e => e.Template is not null || routes.Count == 0)
                    .Concat(routes.Select(r => (Template: Template(r), Methods: (IReadOnlyList<string>)routeMethods)))
                    .ToList();
                if (entries.Count == 0) entries.Add((null, Any)); // action routed only by the class template

                // [ActionName], or the method name without "Async", as MVC names actions by default.
                var action = Attributes(method).Where(a => IsMvc(a.AttributeClass, "ActionNameAttribute")).Select(Template).FirstOrDefault()
                             ?? Routes.StripAsync(method.Name);
                foreach (var (template, methods) in entries)
                {
                    foreach (var full in Combine(classTemplates, template))
                    {
                        var route = full.Replace("[controller]", controllerName).Replace("[action]", action);
                        if (route.Contains('[')) continue; // [area] and other tokens can't be resolved here
                        // {parameters} are compared too (Routes.Comparable): a remote route can have them as well.
                        foreach (var httpMethod in methods)
                            found.Add(new RouteInfo(Routes.Trim(route), $"{type.Name}.{method.Name}", LocationInfo.From(method, lineSpan: false) ?? LocationInfo.From(type, lineSpan: false), httpMethod));
                    }
                }
            }

            return new ControllerInfo(type.Name, new EquatableArray<string>(classTemplates), new EquatableArray<RouteInfo>(found), LocationInfo.From(type, lineSpan: false));
        }

        private static readonly IReadOnlyList<string> Any = new[] { "*" };

        private static IEnumerable<string> Combine(List<string> classTemplates, string? actionTemplate)
        {
            if (actionTemplate is not null && Routes.IsAbsolute(actionTemplate)) { yield return actionTemplate; yield break; }
            if (classTemplates.Count == 0)
            {
                if (actionTemplate is not null) yield return actionTemplate; // attribute route on the action only
                yield break;                                                 // conventional routing: unknown here
            }
            foreach (var c in classTemplates)
                yield return actionTemplate is null or "" ? c : Routes.Trim(c) + "/" + Routes.Trim(actionTemplate);
        }

        private static string? Template(AttributeData attribute)
        {
            if (IsMvc(attribute.AttributeClass, "AcceptVerbsAttribute"))
                return attribute.NamedArguments.FirstOrDefault(n => n.Key == "Route").Value.Value as string;
            return attribute.ConstructorArguments.Length > 0 && attribute.ConstructorArguments[0].Kind == TypedConstantKind.Primitive
                ? attribute.ConstructorArguments[0].Value as string
                : null;
        }

        /// <summary>
        /// The HTTP methods of a verb attribute: [HttpGet] and the others (including your own subclasses of them), or
        /// the list given to [AcceptVerbs]. A direct subclass of HttpMethodAttribute is unknown here and yields none.
        /// </summary>
        private static IReadOnlyList<string> Methods(AttributeData attribute)
        {
            if (IsMvc(attribute.AttributeClass, "AcceptVerbsAttribute"))
                return attribute.ConstructorArguments
                    .SelectMany(a => a.Kind == TypedConstantKind.Array ? (IEnumerable<TypedConstant>)a.Values : new[] { a })
                    .Select(v => v.Value as string).Where(v => v is not null).Select(v => v!.ToUpperInvariant()).ToList();

            for (var t = attribute.AttributeClass; t is not null; t = t.BaseType)
            {
                if (t.ContainingNamespace?.ToDisplayString() != "Microsoft.AspNetCore.Mvc") continue;
                switch (t.Name)
                {
                    case "HttpGetAttribute": return new[] { "GET" };
                    case "HttpPostAttribute": return new[] { "POST" };
                    case "HttpPutAttribute": return new[] { "PUT" };
                    case "HttpPatchAttribute": return new[] { "PATCH" };
                    case "HttpDeleteAttribute": return new[] { "DELETE" };
                    case "HttpHeadAttribute": return new[] { "HEAD" };
                    case "HttpOptionsAttribute": return new[] { "OPTIONS" };
                }
            }
            return System.Array.Empty<string>();
        }
    }
}
