using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// A [ClientOnly] class of another project was translated there, with the types that project knows. Its script tells
    /// objects apart by those: given one of a type it never heard of, it would take it for another. So a script says which
    /// types it tells apart (<c>ClientScript.Kinds</c>), and the project that serves the scripts, which sees every type, makes
    /// again those that don't know one (<see cref="ClientOnly.Retell"/>). A class's static state is the page's, whichever script reads it.
    /// </summary>
    internal sealed partial class JsTranslator
    {
        // "Ns.Shape", tab, a member (or nothing), tab, the types it knows of it: what tells them apart, a member's calls only where
        // one overrides it.
        private readonly SortedSet<string> _kinds = new(StringComparer.Ordinal);

        // The types whose values are written as JSON while held as object.
        private const string HeldKind = "object";

        private bool NoteKinds(INamedTypeSymbol family, IEnumerable<INamedTypeSymbol> known, string member = "")
        {
            if (family.IsSealed || family.IsValueType || family.TypeKind is not (TypeKind.Class or TypeKind.Interface) || !IsAppCode(family) && !IsException(family) && !OfFramework(family)) return true;
            _kinds.Add(Tag((INamedTypeSymbol)Closed(family)) + "\t" + member + "\t" + string.Join("\t", known.Where(t => !t.IsAbstract).Select(Tag).Distinct().OrderBy(t => t, StringComparer.Ordinal)));
            return true;
        }

        // Whether a type of a library's is for the projects that reference it to implement, or derive from: none does here.
        private bool ForOthers(INamedTypeSymbol family)
        {
            if (InWhole() is not null) return !family.AllInterfaces.Append(family).Any(IsRemoteInterface); // (nor does code of the browser anywhere)
            // (In an app there's no one else: an interface that nothing implements is a service that isn't marked [Remote].)
            if (_compilation.Options.OutputKind != OutputKind.DynamicallyLinkedLibrary || family.AllInterfaces.Append(family).Any(IsRemoteInterface)) return false;
            for (var t = family; t is not null; t = t.ContainingType) if (t.DeclaredAccessibility != Accessibility.Public) return false;
            // (Something of a project referenced here does: what that makes of it is known where its code is here too.)
            if (AppTypes().Any(t => !t.IsAbstract && !SymbolEqualityComparer.Default.Equals(t.ContainingAssembly, _compilation.Assembly)
                && Bases(t).Skip(1).Concat(t.AllInterfaces).Any(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, family.OriginalDefinition)))) return false;
            NoteKinds(family, Enumerable.Empty<INamedTypeSymbol>());
            return true;
        }

        /// <summary>A type here that a script which tells apart what these say (see NoteKinds) doesn't know; null when there's none.</summary>
        public static INamedTypeSymbol? Stranger(Compilation compilation, string kinds, CancellationToken ct)
        {
            var t = new JsTranslator(compilation, ct);
            var whole = t.InWhole() is not null;
            var told = kinds.Split('\n').Select(l => l.Split('\t')).ToList();
            if (told.FirstOrDefault(k => k[0] == HeldKind) is { } sent)
            {
                // (Before the projects' code is here, any type may be.)
                if (!whole) return Anyone();
                foreach (var held in t.AllHeld()) t.NoteHeld(held);
                if (t._boxed.Where(b => !sent.Skip(2).Contains(b.Key)).Select(b => b.Value).ToList() is { Count: > 0 } more) return more.OfType<INamedTypeSymbol>().FirstOrDefault(IsAppCode) ?? Anyone();
            }
            var families = told.ToLookup(k => k[0], StringComparer.Ordinal);
            var open = new HashSet<string>(told.Select(k => k[0].Split('[')[0]), StringComparer.Ordinal);
            foreach (var type in t.AppTypes().Where(x => !x.IsAbstract))
            {
                ct.ThrowIfCancellationRequested();
                if (!Open(type)) { if (Unknown(type)) return type; }
                else if (Bases(type).Skip(1).Concat(type.AllInterfaces).Any(b => open.Contains(MetadataName(b.OriginalDefinition))) && (!whole || t.Made(type).Any(Unknown))) return type;
            }
            return null;

            INamedTypeSymbol? Anyone() => t.AppTypes().FirstOrDefault() ?? AllTypes(compilation.Assembly.GlobalNamespace).FirstOrDefault();

            bool Unknown(INamedTypeSymbol one)
            {
                var tag = t.Tag(one);
                return Bases(one).Skip(1).Concat(one.AllInterfaces).Any(b => families[t.Tag(b)].Any(kind => !kind.Skip(2).Contains(tag)
                    // (One that has the member of a type it knows is as good as that one, where it's called without asking.)
                    && (kind[1].Length == 0 || !one.IsReferenceType || Bases(one).TakeWhile(x => !kind.Skip(2).Contains(t.Tag(x)) && t.Tag(x) != kind[0]).Any(x => x.IsRecord || x.GetMembers(kind[1]).Any(m => m.IsOverride)))));
            }
        }

        // The compilations that have the code of every project here.
        private static readonly ConditionalWeakTable<Compilation, object> WholeApps = new();

        /// <summary>Says that a compilation has every project's code: it's the app, all of it.</summary>
        public static void IsWhole(Compilation compilation) => WholeApps.GetValue(compilation, _ => new object());

        private HashSet<string>? InWhole() => WholeApps.TryGetValue(_compilation, out _) || ClientSources.Original(_compilation) is { } original && WholeApps.TryGetValue(original, out _) ? InTheBrowser() : null;

        private static readonly ConditionalWeakTable<Compilation, HashSet<string>> InReach = new();

        // The types of this compilation that code in the browser names, whose objects may be there.
        private HashSet<string> InTheBrowser()
        {
            return OfAll(InReach, c =>
            {
                var asked = Asked;
                var types = new HashSet<string>(InBrowser().Select(n => Model(n.SyntaxTree).GetDeclaredSymbol(n, _ct)).OfType<INamedTypeSymbol>().SelectMany(AndNested).Select(MetadataName), StringComparer.Ordinal);
                Asked = asked;
                return types;
            }, Asks.Types);

            static IEnumerable<INamedTypeSymbol> AndNested(INamedTypeSymbol t) => t.GetTypeMembers().SelectMany(AndNested).Append(t);
        }

        /// <summary>
        /// The app's types that each declaration of a type names, by their metadata names. They stay while only what's inside the methods of
        /// other files changes: the compilations of an edit share them, and those with more code in them have their own (see ClientSources).
        /// </summary>
        internal sealed class TypesNamed
        {
            private static readonly ConditionalWeakTable<Compilation, TypesNamed> All = new();

            private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TypesNamed> _merged = new(StringComparer.Ordinal);

            public ConditionalWeakTable<SyntaxNode, string[]> In { get; } = new();

            public static TypesNamed Of(Compilation compilation) => All.GetValue(compilation, static _ => new TypesNamed());

            public void Take(Compilation compilation) { lock (All) { All.Remove(compilation); All.Add(compilation, this); } }

            public void Take(string key, Compilation merged) => _merged.GetOrAdd(key, static _ => new TypesNamed()).Take(merged);
        }

        /// <summary>The types of the app's that the browser's code names, those of the projects it references too.</summary>
        internal static HashSet<string> NamedInBrowser(Compilation compilation)
        {
            var all = new HashSet<string>(StringComparer.Ordinal);
            new JsTranslator(compilation, default).Reachable(all);
            return all;
        }

        /// <summary>The class a script is of, by the name it has there; null when its code isn't here.</summary>
        public static INamedTypeSymbol? ScriptClass(Compilation compilation, string script) =>
            compilation.Assembly.GetTypeByMetadataName(script) is { } type && type.DeclaringSyntaxReferences.Length > 0 && IsClientOnly(type) ? type : null;

        private static readonly ConditionalWeakTable<Compilation, List<ITypeSymbol>> HeldAnywhere = new();

        // What's held as object anywhere may come here: what's translated knows those types.
        private void AskHeld()
        {
            if (!_askedHeld)
            {
                _askedHeld = true;
                foreach (var held in OfAll(HeldAnywhere, _ => AllHeld())) NoteHeld(held);
            }
            _kinds.Add(HeldKind + "\t\t" + string.Join("\t", _boxed.Keys.OrderBy(k => k, StringComparer.Ordinal)));
        }

        // The app's types whose values code in the browser holds as object somewhere.
        private List<ITypeSymbol> AllHeld()
        {
            var found = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
            foreach (var node in InBrowser())
            {
                var model = Model(node.SyntaxTree);
                foreach (var e in node.DescendantNodes().OfType<ExpressionSyntax>())
                {
                    _ct.ThrowIfCancellationRequested();
                    var info = model.GetTypeInfo(e, _ct);
                    if (info.Type is null || info.ConvertedType is null || SymbolEqualityComparer.Default.Equals(info.Type, info.ConvertedType)) continue;
                    if (IsObject(info.ConvertedType)) Note(info.Type);
                    else if (info.ConvertedType is INamedTypeSymbol { IsGenericType: true } to && to.TypeArguments.Any(IsObject) && info.Type is INamedTypeSymbol from) foreach (var t in from.TypeArguments) Note(t);
                }
            }
            return found.ToList();

            void Note(ITypeSymbol t)
            {
                if (Underlying(Enumerated(t) ?? t) is { } n && !Open(n) && (Gathers(n) || IsPair(n) || WideEnum(n) is not null || n is INamedTypeSymbol app && (IsAppCode(app) || app.IsAnonymousType))) found.Add(n);
            }
        }
    }
}
