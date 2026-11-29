using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace InteractiveAutoCodeGen.Generator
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

            var postRoutes = new List<RouteInfo>();
            foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
            {
                if (method.MethodKind != MethodKind.Ordinary || method.IsStatic || method.IsAbstract
                    || method.DeclaredAccessibility != Accessibility.Public || HasAttribute(method, "NonActionAttribute"))
                    continue;

                var verbs = method.GetAttributes().Where(a => DerivesFrom(a.AttributeClass, "HttpMethodAttribute", "Microsoft.AspNetCore.Mvc.Routing") || IsMvc(a.AttributeClass, "AcceptVerbsAttribute")).ToList();
                var routes = method.GetAttributes().Where(a => IsMvc(a.AttributeClass, "RouteAttribute")).ToList();
                var anyVerbAllowsPost = verbs.Count == 0 || verbs.Any(AllowsPost);

                var entries = verbs.Select(v => (Template: Template(v), Post: AllowsPost(v)))
                    .Concat(routes.Select(r => (Template: Template(r), Post: anyVerbAllowsPost)))
                    .ToList();
                if (entries.Count == 0) entries.Add((null, true)); // action routed only by the class template

                var action = Routes.StripAsync(method.Name); // MVC drops "Async" from action names by default
                foreach (var (template, post) in entries)
                {
                    if (!post) continue;
                    foreach (var full in Combine(classTemplates, template))
                    {
                        var route = full.Replace("[controller]", controllerName).Replace("[action]", action);
                        if (route.Contains('[') || route.Contains('{')) continue; // [area] or {parameters}: literal routes win anyway
                        postRoutes.Add(new RouteInfo(Routes.Trim(route), $"{type.Name}.{method.Name}", LocationInfo.From(method)));
                    }
                }
            }

            return new ControllerInfo(type.Name, new EquatableArray<string>(classTemplates), new EquatableArray<RouteInfo>(postRoutes), LocationInfo.From(type));
        }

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

        private static bool AllowsPost(AttributeData attribute)
        {
            if (IsMvc(attribute.AttributeClass, "HttpPostAttribute")) return true;
            if (!IsMvc(attribute.AttributeClass, "AcceptVerbsAttribute")) return false;
            return attribute.ConstructorArguments.SelectMany(a => a.Kind == TypedConstantKind.Array ? (IEnumerable<TypedConstant>)a.Values : new[] { a })
                .Any(v => v.Value is string s && s.Equals("POST", System.StringComparison.OrdinalIgnoreCase));
        }
    }
}
