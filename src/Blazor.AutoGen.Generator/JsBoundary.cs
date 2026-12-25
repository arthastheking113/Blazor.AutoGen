using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// A [ClientOnly] class of another project was translated there, with the types that project knows. Its script tells
    /// objects apart by those: given one of a type it never heard of, it would take it for another. So a script says which
    /// types it tells apart (<c>ClientScript.Kinds</c>), and a method that may be given another is translated again where it's called,
    /// from its recorded code (see ClientSources), with that project's types.
    /// </summary>
    internal sealed partial class JsTranslator
    {
        // "Ns.Shape", tab, a member (or nothing), tab, the types it knows of it: what tells them apart, a member's calls only where
        // one overrides it. ">Ns.Class": a [ClientOnly] class it calls, which may tell others apart.
        private readonly SortedSet<string> _kinds = new(StringComparer.Ordinal);
        private Dictionary<string, string?>? _kindsOf;

        private void NoteKinds(INamedTypeSymbol family, IEnumerable<INamedTypeSymbol> known, string member = "")
        {
            if (family.IsSealed || family.IsValueType || family.TypeKind is not (TypeKind.Class or TypeKind.Interface) || !IsAppCode(family)) return;
            _kinds.Add(Tag((INamedTypeSymbol)Closed(family)) + "\t" + member + "\t" + string.Join("\t", known.Where(t => !t.IsAbstract).Select(Tag).OrderBy(t => t, StringComparer.Ordinal)));
        }

        // The function to call instead when what's given to a method of another project's [ClientOnly] class may be of a type its script
        // doesn't know: that method, translated here. "undefined" when reported; null when its script is right.
        private string? Strange(IMethodSymbol method, SyntaxNode node)
        {
            var type = method.ContainingType;
            if (SymbolEqualityComparer.Default.Equals(type, _class)) return null;
            _kinds.Add(">" + ScriptName(type));
            // (Its code is here only when it's translated again with what other projects recorded.)
            var recorded = Source(type).FirstOrDefault()?.SyntaxTree is { } tree ? ClientSources.ProjectOf(tree) : null;
            if (Source(type).Length > 0 && recorded is null) return null;
            var told = new List<string[]>();
            var classes = new HashSet<string>(StringComparer.Ordinal);
            void Read(string name)
            {
                if (!classes.Add(name) || !KindsOf().TryGetValue(name, out var kinds) || kinds is null) return;
                foreach (var line in kinds.Split('\n'))
                    if (line.StartsWith(">", StringComparison.Ordinal)) Read(line.Substring(1));
                    else if (line.Length > 0) told.Add(line.Split('\t'));
            }
            Read(ScriptName(type));
            if (told.Count == 0) return null;
            foreach (var given in Given(method, node))
                foreach (var one in Reachable(given.Type, given.Exact))
                {
                    var tag = Tag(one);
                    var bases = Bases(one).Concat(one.AllInterfaces).Select(b => (Type: b, Tag: Tag(b))).ToList();
                    foreach (var kind in told)
                    {
                        if (kind.Skip(2).Contains(tag) || !bases.Any(b => b.Tag == kind[0])) continue;
                        // (One that has the member of a type it knows is as good as that one, where it's called without asking.)
                        if (kind[1].Length > 0 && one.IsReferenceType && !Bases(one).TakeWhile(b => !kind.Skip(2).Contains(Tag(b)) && Tag(b) != kind[0]).Any(b => b.IsRecord || b.GetMembers(kind[1]).Any(m => m.IsOverride))) continue;
                        if (recorded is not null && !Keeps(type)) return OwnMethod(method.ReducedFrom is null ? method : method.GetConstructedReducedFrom() ?? method.ReducedFrom, node) ?? "undefined";
                        return Error(node, $"'{type.Name}' is translated with its own project, '{recorded ?? type.ContainingAssembly.Name}', which doesn't know '{one.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)}', and what's given here may be one: its script would take it for another '{ShortTag(kind[0])}'. (It's translated again here where it can be: not when it has static fields that change, which would be two then, nor without its recorded code.) Move '{type.Name}' to this project, or '{one.Name}' to that one, or give '{method.Name}' values it needs instead");
                    }
                }
            return null;
        }

        // Whether a class (or one nested in it) has state, which a second translation of its methods wouldn't share.
        private bool Keeps(INamedTypeSymbol type) => type.GetMembers().Any(m => IsStaticValue(m) && m is not (IFieldSymbol { IsReadOnly: true } or IPropertySymbol { SetMethod: null }) || m is INamedTypeSymbol { IsStatic: true } nested && Keeps(nested));

        private static string ShortTag(string tag) => tag.Split('[')[0].Split('`')[0].Split('.', '+').Last();

        private Dictionary<string, string?> KindsOf()
        {
            if (_kindsOf is null)
            {
                _kindsOf = new(StringComparer.Ordinal);
                foreach (var assembly in (ClientSources.Original(_compilation) ?? _compilation).SourceModule.ReferencedAssemblySymbols.Where(IsAppAssembly))
                    foreach (var script in ClientOnly.FromAssembly(assembly)) _kindsOf[script.Name] = script.Kinds;
            }
            return _kindsOf;
        }

        // The types of what a call gives, as the arguments are written (new Circle() is no other shape); a method passed around is
        // given what its parameters say.
        private IEnumerable<(ITypeSymbol Type, bool Exact)> Given(IMethodSymbol method, SyntaxNode node)
        {
            if (node is not InvocationExpressionSyntax call) return method.Parameters.Select(p => (p.Type, false));
            var given = call.ArgumentList.Arguments.Select(a => a.Expression).ToList();
            if (method.ReducedFrom is not null && call.Expression is MemberAccessExpressionSyntax { Expression: var on }) given.Add(on);
            var types = given.Select(e => (Info: _model.GetTypeInfo(e, _ct), Exact: e is BaseObjectCreationExpressionSyntax))
                .Select(t => (Type: t.Info.Type is { TypeKind: not TypeKind.Error } own ? own : t.Info.ConvertedType, t.Exact)).Where(t => t.Type is not null).Select(t => (t.Type!, t.Exact)).ToList();
            return given.Count > types.Count || method.ReducedFrom is not null && call.Expression is not MemberAccessExpressionSyntax ? types.Concat((method.ReducedFrom ?? method).Parameters.Select(p => (p.Type, false))) : types;
        }

        // The app's types whose objects a value may be, or hold.
        private IEnumerable<INamedTypeSymbol> Reachable(ITypeSymbol from, bool exact)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var found = new List<INamedTypeSymbol>();
            var next = new Stack<ITypeSymbol>(new[] { from });
            while (next.Count > 0 && seen.Count < 2000)
            {
                var t = Closed(next.Pop());
                if (t is IArrayTypeSymbol array) { next.Push(array.ElementType); continue; }
                if (IsObject(t))
                {
                    if (!seen.Add("object")) continue;
                    _askedHeld = true;
                    foreach (var held in _boxed.Values) next.Push(held);
                    continue;
                }
                if (t is not INamedTypeSymbol n || n.TypeKind is TypeKind.Enum or TypeKind.Error || n.IsAnonymousType && !seen.Add(n.ToDisplayString()) || !n.IsAnonymousType && !seen.Add(OfTypes(n))) continue;
                foreach (var of in n.TypeArguments) next.Push(of);
                if (!IsAppCode(n) && !n.IsAnonymousType) continue;
                if (!n.IsAnonymousType && !IsDto(n) && n.TypeKind != TypeKind.Interface) continue;
                foreach (var one in n.IsAnonymousType ? new List<INamedTypeSymbol> { n } : exact && SymbolEqualityComparer.Default.Equals(n, Closed(from)) ? new List<INamedTypeSymbol> { n } : Tagged(n))
                {
                    if (!one.IsAnonymousType && !one.IsAbstract && one.TypeKind != TypeKind.Interface) found.Add(one);
                    foreach (var m in Bases(one).SelectMany(b => b.GetMembers()).Where(m => !m.IsStatic))
                        if (m is IFieldSymbol f) next.Push(f.Type);
                        else if (m is IPropertySymbol { Parameters.Length: 0 } p) next.Push(p.Type);
                }
            }
            return found;
        }
    }
}
