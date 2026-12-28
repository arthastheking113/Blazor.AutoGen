using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// Translates the methods of a [ClientOnly] class, a subset of C#, to JavaScript. Anything outside the subset is
    /// reported (BAG032) at its own node and translation goes on, so every problem shows at once.
    /// </summary>
    /// <remarks>
    /// The script is one statement, <c>$B["Ns.Class"] = { M(a) { ... }, ... };</c>, run inside the bundle's
    /// <c>($B => { ... })(globalThis.BlazorAutoGen ??= {})</c>. Names the translator introduces start with '$', which C#
    /// identifiers can't, so they never collide with the method's own.
    /// </remarks>
    internal sealed partial class JsTranslator
    {
        internal const string ClientOnlyAttributeName = "Blazor.AutoGen.ClientOnlyAttribute";
        private const string TemplateAttributeName = "Blazor.AutoGen.Browser.JsTemplateAttribute";
        private const string BrowserTypeAttributeName = "Blazor.AutoGen.Browser.BrowserTypeAttribute";
        private const char Binding = '\u0001'; // marks a receiver reached through ?. (see Substitute)

        private readonly Compilation _compilation;
        private readonly CancellationToken _ct;
        private readonly List<DiagnosticInfo> _diagnostics = new();
        private readonly HashSet<(string, Microsoft.CodeAnalysis.Text.TextSpan, string)> _reported = new();
        private readonly Dictionary<SyntaxTree, SemanticModel> _models = new();
        private SemanticModel _model = null!;
        private string? _binding;               // the receiver of the ?. being translated
        private ITypeSymbol? _bindingType;      // and its type
        private bool _guard;                    // the ?. chain uses its receiver where JavaScript's ?. can't carry it
        private readonly HashSet<ILocalSymbol> _hoisted = new(SymbolEqualityComparer.Default); // a switch's locals, declared before it
        private readonly Stack<string> _catches = new(); // the catch variable of each enclosing catch, for "throw;"
        private int _temp;
        private string? _cultureNext;           // the culture the next interpolated string formats its holes in: "true" for the invariant one, or code that gives it
        private string? _self;                  // in a data type's constructor (or getter): the object, which 'this' and its own properties name
        private readonly HashSet<IMethodSymbol> _constructing = new(SymbolEqualityComparer.Default); // constructors being translated
        private INamedTypeSymbol? _concrete;    // the type of the object a constructor being translated makes
        private bool _callsOwn;                 // a method of _class calls one of its own ($C)
        private INamedTypeSymbol? _class;       // the [ClientOnly] class being translated (Translate), whose object is $C
        private bool _recording;                // translating a constructor for its project to record (RecordedConstructorScript)

        // (Most often a library not built again since this package's version, or without it.)
        internal const string NotRecordedThere = "is compiled in another project, which didn't record its code for the browser: build that project again with this version of Blazor.AutoGen (and without BlazorAutoGenRecordClientData or BlazorAutoGenEnabled set to false)";

        internal const string Elsewhere = "is compiled in another project", Unresolved = "the method can't be resolved", NotTheirs = "this use of one of .NET's types isn't supported in the browser: ";
        private SyntaxNode? _asked;             // this project's code that asks for what's being translated of another's (see ClientSources)

        private JsTranslator(Compilation compilation, CancellationToken ct)
        {
            _compilation = compilation;
            _ct = ct;
        }

        /// <summary>The class's script, and the problems found in it.</summary>
        public static (string Script, List<DiagnosticInfo> Diagnostics, string Kinds) Translate(INamedTypeSymbol type, IEnumerable<IMethodSymbol> methods,
            Compilation compilation, CancellationToken ct)
        {
            var t = new JsTranslator(compilation, ct) { _class = type };
            var all = methods.ToList();
            var body = new StringBuilder();
            void Each()
            {
                foreach (var m in all)
                    try { t.Method(m, body); }
                    catch (InsufficientExecutionStackException) { t.Error(m.DeclaringSyntaxReferences[0].GetSyntax(ct), TooDeep); }
            }
            // It calls generic methods: again, with those written out for the types they're called with (see Instantiate). The data
            // types' members it uses may call others.
            var bodies = all.SelectMany(m => m.DeclaringSyntaxReferences).Select(r => r.GetSyntax(ct)).ToList();
            var wanted = new Dictionary<string, IMethodSymbol>(StringComparer.Ordinal);
            var instances = new Dictionary<string, Instance>(StringComparer.Ordinal);
            var written = compilation;
            var (madeBefore, heldBefore, variedBefore) = (0, 0, 0);
            while (true)
            {
                Each();
                try { t.Instances(body); }
                catch (InsufficientExecutionStackException) { t.Error(bodies[0], TooDeep); }
                try { t.OwnMembers(body); }
                catch (InsufficientExecutionStackException) { t.Error(type.DeclaringSyntaxReferences[0].GetSyntax(ct), TooDeep); }
                var known = wanted.Count;
                foreach (var w in t._wanted) wanted[w.Key] = w.Value;
                // (Generic types' objects seen as something else: again, now that it's known of which types there are any.)
                var more = t._askedMade && t._made.Count > madeBefore || t._askedHeld && t._boxed.Count > heldBefore || t._varied.Count > variedBefore || t._again;
                if (wanted.Count == known && !more) break;
                (madeBefore, heldBefore, variedBefore) = (t._made.Count, t._boxed.Count, t._varied.Count);
                if (wanted.Count > known) (written, instances) = Instantiate(bodies, wanted.Values, compilation, ct);
                all = bodies.Select(b => ModelIn(written, b.SyntaxTree).GetDeclaredSymbol(b, ct)).OfType<IMethodSymbol>()
                    .Where(m => m.PartialImplementationPart is null).ToList();
                t = new JsTranslator(written, ct) { _class = all.FirstOrDefault()?.ContainingType ?? type, _instances = instances, _cant = t._cant,
                    _made = t._made.ToDictionary(x => x.Key, x => (INamedTypeSymbol)In(written, x.Value), StringComparer.Ordinal),
                    _boxed = t._boxed.ToDictionary(x => x.Key, x => In(written, x.Value), StringComparer.Ordinal), _varied = t._varied.ToDictionary(x => x.Key, x => In(written, x.Value), StringComparer.Ordinal) };
                body.Clear();
            }
            if (t.StaticConstructor(t._class!) is { } first && t.Unrun(t._class!) is { } unrun) t.Error(first, unrun);
            t.UnsetStatics();
            // When its methods call each other, $C names the class's object, in a block of its own.
            var calls = t._callsOwn;
            var sb = new StringBuilder(calls ? "{\nconst $C = " : "");
            sb.Append("$B[").Append(Str(ScriptName(type))).Append("] = {\n").Append(body).Append("};\n");
            if (calls) sb.Append("}\n");
            return (sb.ToString(), t._diagnostics.Concat(t._warnings).ToList(), string.Join("\n", t._kinds));
        }

        // Where a symbol of this project is declared; nothing for another project's. An IDE and dotnet watch hand the
        // generator the projects it references with their source, where a build hands it their DLLs: either way they are
        // compiled elsewhere here, known by their metadata and by what they recorded (the source isn't this compilation's).
        private ImmutableArray<SyntaxReference> Source(ISymbol symbol) =>
            symbol.ContainingAssembly is { } assembly && !SymbolEqualityComparer.Default.Equals(assembly, _compilation.Assembly) ? ImmutableArray<SyntaxReference>.Empty : WithCode(symbol).DeclaringSyntaxReferences;

        // A partial constructor's or event's part that has the code (C# 14; a method's and a property's are looked for where they're read).
        private static ISymbol WithCode(ISymbol symbol) => symbol.OriginalDefinition switch
        {
            IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.EventAdd or MethodKind.EventRemove, PartialImplementationPart: { } written } => written,
            IEventSymbol { AddMethod.PartialImplementationPart.AssociatedSymbol: { } written } => written,
            _ => symbol,
        };

        // A data type of a project or package without this version of Blazor.AutoGen: nothing recorded what making it does.
        private void WarnUnknown(INamedTypeSymbol type, SyntaxNode node)
        {
            for (var t = type; t is not null && IsDto(t); t = t.BaseType)
                if (t.ContainingAssembly is { } assembly && !t.IsAnonymousType && !SymbolEqualityComparer.Default.Equals(assembly, _compilation.Assembly)
                    && !ClientOnly.Records(assembly) && _unknown.Add(assembly))
                    _warnings.Add(new DiagnosticInfo(Diagnostics.UnknownInitializers.Id, At(node), new EquatableArray<string>(new[] { t.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(), assembly.Name })));
        }

        private readonly HashSet<IAssemblySymbol> _unknown = new(SymbolEqualityComparer.Default);
        private readonly List<DiagnosticInfo> _warnings = new(); // apart from _diagnostics, which stop a translation

        // Code nested deeper than the stack holds ("a" + b + "c" + ... a thousand times) isn't translated: a stack overflow
        // would end the compiler. Expr and Statement check, and the entry points catch what they throw.
        private const string TooDeep = "it's nested too deeply to translate; split it";

        public static string ScriptName(INamedTypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "");

        // ---------------------------------------------------------------- methods and statements

        private void Method(IMethodSymbol m, StringBuilder sb, string? name = null)
        {
            m = m.PartialImplementationPart ?? m;
            var syntax = m.DeclaringSyntaxReferences.Select(r => r.GetSyntax(_ct)).OfType<MethodDeclarationSyntax>()
                .FirstOrDefault(d => d.Body is not null || d.ExpressionBody is not null);
            if (syntax is null) return; // reported by the class checks (BAG031)
            Use(syntax.SyntaxTree);
            foreach (var p in m.Parameters) CheckType(p.Type, syntax.ParameterList.Parameters[p.Ordinal], $"parameter '{p.Name}'");
            if (!m.ReturnsVoid && !IsTask(m.ReturnType)) CheckType(m.ReturnType, syntax.ReturnType, "the return type");

            var w = new Writer(1);
            w.Line($"{Head(m)}{name ?? JsName(m)}({Parameters(m.Parameters, syntax.ParameterList)}) {{");
            w.Indent++;
            Tracked(m, w, () => Body(m, syntax.Body, syntax.ExpressionBody?.Expression, w));
            w.Indent--;
            w.Line("},");
            sb.Append(w);
        }

        private string Parameters(IEnumerable<IParameterSymbol> parameters, BaseParameterListSyntax? list) =>
            string.Join(", ", parameters.Select(p =>
            {
                // Discards, (_, _) =>, would be a duplicate parameter name, which JavaScript refuses.
                var name = p.IsDiscard ? "$_" + p.Ordinal : Name(p.Name);
                if (!p.HasExplicitDefaultValue) return name;
                return name + " = " + DefaultArgument(p, list?.Parameters[p.Ordinal]);
            }));

        // An optional parameter's default: its constant, or for Point p = default (a DateTime's, a T's that is an int) its type's zeros.
        private string DefaultArgument(IParameterSymbol p, SyntaxNode? node) =>
            p.ExplicitDefaultValue is null && !IsNullable(p.Type) && p.Type.IsValueType ? Default(p.Type, node)
            : (IsWide(Underlying(p.Type)) || WideEnum(p.Type) is not null) && p.ExplicitDefaultValue is { } given && WideLiteral(given, WideEnum(p.Type) ?? Underlying(p.Type)!) is { } wide ? wide
            : Literal(p.ExplicitDefaultValue, node);

        // An enum of a long (or a null one) as the long it counts with; another type as itself.
        private ITypeSymbol? Counted(ITypeSymbol? t) => WideEnum(t) is not { } of ? t : IsNullable(t) ? _compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(of) : of;

        // The long or ulong an enum is of; null for any other type.
        private static ITypeSymbol? WideEnum(ITypeSymbol? t) => Underlying(t) is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } of } && IsWide(of) ? of : null;

        private static bool IsWide(ITypeSymbol? t) => t?.SpecialType is SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Decimal;

        // A method's, local function's or lambda's body. An expression body returns its value unless there is none.
        private void Body(IMethodSymbol m, BlockSyntax? block, ExpressionSyntax? expression, Writer w)
        {
            if (block is not null)
            {
                if (Yields(block)) { Iterator(m, block, w); return; }
                Statements(block.Statements, w);
                return;
            }
            if (expression is null) return;
            if (DeclareOuts(Outs(expression)) is { Length: > 0 } outs) w.Line(outs);
            var returns = !m.ReturnsVoid && !(m.IsAsync && IsTask(m.ReturnType) && m.ReturnType is INamedTypeSymbol { TypeArguments.Length: 0 });
            w.Line((returns ? Returns() + Value(expression) : StatementOf(Expr(expression, statement: true))) + ";");
        }

        // An async method's task says whether it has finished, and with what, as soon as it has ($async, see ClientOnly.Runtime): an await
        // of one that has goes on at once, as in .NET, and IsCompleted and Result read it. (An async void has no task.)
        private static bool IsTracked(IMethodSymbol m) => Promises(m) && !m.ReturnsVoid;

        private static string Head(IMethodSymbol m) => Promises(m) && !IsTracked(m) ? "async " : "";

        private bool _tracked; // whether the function being written is one

        private string Returns() => _tracked ? "return $my.v = " : "return ";

        private const string TrackedStart = "$async(async $my => { try {", TrackedEnd = "} catch ($oh) { throw $fail($my, $oh); } finally { $my.d = 1; } })";

        private void Tracked(IMethodSymbol m, Writer w, Action body)
        {
            var outer = _tracked;
            _tracked = IsTracked(m);
            if (_tracked) w.Line("return " + TrackedStart);
            body();
            if (_tracked) w.Line(TrackedEnd + ";");
            _tracked = outer;
        }

        // An expression as a statement: one that starts with { would be read as a block.
        private static string StatementOf(string code) => code.StartsWith("{", StringComparison.Ordinal) ? "(" + code + ")" : code;

        // The variables int.TryParse(s, out var n) declares in this code (not in its lambdas, nor its inner statements).
        private List<ILocalSymbol> Outs(SyntaxNode? code) =>
            code is null ? new List<ILocalSymbol>()
                : code.DescendantNodesAndSelf(n => n is not (AnonymousFunctionExpressionSyntax or StatementSyntax)).OfType<SingleVariableDesignationSyntax>()
                    .Where(d => d.Parent is DeclarationExpressionSyntax or DeclarationPatternSyntax or RecursivePatternSyntax or ListPatternSyntax or VarPatternSyntax or ParenthesizedVariableDesignationSyntax)
                    .Select(d => _model.GetDeclaredSymbol(d, _ct)).OfType<ILocalSymbol>().ToList();

        private HashSet<ILocalSymbol> _outs = new(SymbolEqualityComparer.Default); // those declared in the JavaScript

        // A function's code may be written out more than once (for each type a generic one is called with, in a trial, wherever an object
        // with it as a default is made): what it declares, each declares.
        private void Again(SyntaxNode function)
        {
            if (_outs.Count > 0) _outs.RemoveWhere(o => o.DeclaringSyntaxReferences.Any(r => r.SyntaxTree == function.SyntaxTree && function.Span.Contains(r.Span)));
        }

        // let n; before the code that sets it.
        private string DeclareOuts(IEnumerable<ILocalSymbol> outs, bool apart = false)
        {
            var names = outs.Where(o => _outs.Add(o)).Select(o => OutName(o, apart)).ToList();
            return names.Count == 0 ? "" : "let " + string.Join(", ", names) + ";";
        }

        // Each switch arm's n is another variable in C#, as is one of a loop's condition or an else if (apart): declared
        // together in JavaScript, they get names of their own (n$3).
        private string OutName(ILocalSymbol o, bool apart)
        {
            apart |= o.DeclaringSyntaxReferences.Select(r => r.GetSyntax(_ct)).Any(d => d.Ancestors()
                .TakeWhile(n => n is not (StatementSyntax or AnonymousFunctionExpressionSyntax or MemberDeclarationSyntax)).Any(n => n is SwitchExpressionArmSyntax));
            return _outNames[o] = apart ? Name(o.Name) + "$" + _temp++ : Name(o.Name);
        }

        private readonly Dictionary<ILocalSymbol, string> _outNames = new(SymbolEqualityComparer.Default);

        private string LocalName(ILocalSymbol local) => _outNames.TryGetValue(local, out var name) ? name : Name(local.Name);

        // goto: labels on what break, continue and goto leave or start again. JavaScript's own reach only through what has one, so a
        // method with a goto names every loop and switch.
        private readonly Dictionary<SyntaxNode, string> _labels = new();
        private readonly Dictionary<SyntaxNode, bool> _jumps = new();

        private static SyntaxNode Whole(SyntaxNode n) => n.Ancestors().FirstOrDefault(a => a is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax or AccessorDeclarationSyntax) ?? n.SyntaxTree.GetRoot();

        private bool Jumps(SyntaxNode n)
        {
            var whole = Whole(n);
            if (!_jumps.TryGetValue(whole, out var any)) _jumps[whole] = any = whole.DescendantNodes(x => x == whole || x is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)).Any(x => x is GotoStatementSyntax);
            return any;
        }

        private string LabelOf(SyntaxNode n) => _labels.TryGetValue(n, out var name) ? name : _labels[n] = "$l" + _labels.Count;

        private string Labeled(SyntaxNode n) => Jumps(n) ? LabelOf(n) + ": " : "";

        // " $l2" of the loop (or switch) a break or continue is of.
        private string Leaves(StatementSyntax s) => !Jumps(s) || s.Ancestors().FirstOrDefault(a => a is WhileStatementSyntax or DoStatementSyntax or ForStatementSyntax or CommonForEachStatementSyntax || s is BreakStatementSyntax && a is SwitchStatementSyntax) is not { } of ? "" : " " + LabelOf(of);

        // A block with labels: $g says where it goes on from, and goto L sets it and starts the block again.
        private bool Labels(IReadOnlyList<StatementSyntax> all, Writer w)
        {
            if (!all.Any(s => s is LabeledStatementSyntax) || all.Count == 0 || !Jumps(all[0])) return false;
            if (all.OfType<LocalDeclarationStatementSyntax>().FirstOrDefault(d => d.UsingKeyword != default) is { } used) Error(used, "a 'using' declaration in a block with labels isn't supported; use using (...) { }");
            var locals = all.Select(s => { while (s is LabeledStatementSyntax l) s = l.Statement; return s; }).OfType<LocalDeclarationStatementSyntax>().Where(d => !d.IsConst).SelectMany(d => d.Declaration.Variables).Select(v => _model.GetDeclaredSymbol(v, _ct)).OfType<ILocalSymbol>().ToList();
            if (locals.Count > 0) w.Line("let " + string.Join(", ", locals.Select(LocalName)) + ";");
            foreach (var l in locals) _hoisted.Add(l);
            var block = all[0].Parent!;
            var name = LabelOf(block);
            w.Line("let " + name + "g = 0;");
            w.Line(name + ": for (;;) {");
            w.Line("switch (" + name + "g) {");
            w.Line("case 0:");
            w.Indent++;
            foreach (var each in all)
            {
                var s = each;
                while (s is LabeledStatementSyntax l)
                {
                    w.Line("case " + Str(l.Identifier.ValueText) + ":");
                    s = l.Statement;
                }
                Statement(s, w);
            }
            w.Indent--;
            w.Line("}");
            w.Line("break;");
            w.Line("}");
            return true;
        }

        private void Goto(GotoStatementSyntax g, Writer w)
        {
            if (g.IsKind(SyntaxKind.GotoStatement))
            {
                var label = (g.Expression as IdentifierNameSyntax)?.Identifier.ValueText;
                var at = g.Ancestors().FirstOrDefault(a => a is BlockSyntax b && Has(b.Statements) || a is SwitchSectionSyntax x && Has(x.Statements));
                bool Has(IEnumerable<StatementSyntax> all) => all.Any(s => { while (s is LabeledStatementSyntax l) { if (l.Identifier.ValueText == label) return true; s = l.Statement; } return false; });
                if (at is not BlockSyntax) { Error(g, "a label directly in a switch's section isn't supported; write goto case with that section's value"); return; }
                w.Line("{ " + LabelOf(at) + "g = " + Str(label!) + "; continue " + LabelOf(at) + "; }");
                return;
            }
            var of = g.Ancestors().OfType<SwitchStatementSyntax>().First();
            if (_patterned.Contains(of)) { Error(g, (g.Expression is null ? "'goto default'" : "'goto case'") + " in a switch with patterns isn't supported; call a local function from both cases"); return; }
            w.Line("{ " + LabelOf(of) + "v = " + (g.Expression is { } to ? Expr(to) : "{}") + "; continue " + LabelOf(of) + "s; }");
        }

        private readonly HashSet<SwitchStatementSyntax> _patterned = new();

        private void Statement(StatementSyntax s, Writer w)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            _ct.ThrowIfCancellationRequested();
            // An out variable of these lives on in the block after the statement.
            var after = Outs(s switch
            {
                YieldStatementSyntax x => x.Expression,
                ExpressionStatementSyntax x => x.Expression,
                LocalDeclarationStatementSyntax x => x.Declaration,
                IfStatementSyntax x => x.Condition,
                ReturnStatementSyntax x => x.Expression,
                ThrowStatementSyntax x => x.Expression,
                _ => null,
            });
            if (DeclareOuts(after) is { Length: > 0 } declaresAfter) w.Line(declaresAfter);
            // One of these ends with it: declared in a block of its own.
            var within = new List<ILocalSymbol>();
            for (var next = (s as IfStatementSyntax)?.Else?.Statement as IfStatementSyntax; next is not null; next = next.Else?.Statement as IfStatementSyntax) within.AddRange(Outs(next.Condition));
            var looped = s switch
            {
                WhileStatementSyntax x => Outs(x.Condition),
                DoStatementSyntax x => Outs(x.Condition),
                ForStatementSyntax x => Outs(x.Condition).Concat(x.Incrementors.SelectMany(Outs)).ToList(),
                _ => new List<ILocalSymbol>(),
            };
            // (C# makes a loop's anew each time round, which only a lambda that keeps it can tell.)
            if (looped.Count > 0 && _model.AnalyzeDataFlow(s) is { Succeeded: true } flowed && looped.Any(o => flowed.Captured.Contains(o, SymbolEqualityComparer.Default)))
                Error(s, "a lambda keeps an out variable of the loop's condition; declare it in the loop's body");
            within.AddRange(looped);
            if (s is ForStatementSyntax started) within.AddRange(started.Initializers.SelectMany(Outs).Concat(Outs(started.Declaration)));
            within.AddRange(Outs((s as ForEachStatementSyntax)?.Expression));
            within.AddRange(Outs((s as SwitchStatementSyntax)?.Expression));
            if (DeclareOuts(within, apart: true) is { Length: > 0 } declaresWithin)
            {
                w.Line("{");
                w.Indent++;
                w.Line(declaresWithin);
                Translate(s, w);
                w.Indent--;
                w.Line("}");
            }
            else Translate(s, w);
        }

        private void Translate(StatementSyntax s, Writer w)
        {
            switch (s)
            {
                case BlockSyntax b:
                    w.Line("{");
                    w.Indent++;
                    Statements(b.Statements, w);
                    w.Indent--;
                    w.Line("}");
                    break;
                case LocalDeclarationStatementSyntax d:
                    if (Declaration(d.Declaration, d.IsConst ? "const" : "let") is { Length: > 0 } declared) w.Line(declared + ";");
                    break;
                case ExpressionStatementSyntax e:
                {
                    // _ = value; evaluates the value and keeps nothing.
                    var code = e.Expression is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } discard
                               && _model.GetOperation(discard.Left, _ct) is IDiscardOperation
                        ? Wrap(Value(discard.Right))
                        : Expr(e.Expression, statement: true);
                    w.Line(StatementOf(code) + ";");
                    break;
                }
                case IfStatementSyntax i:
                    w.Line("if (" + Condition(i.Condition) + ") {");
                    Embedded(i.Statement, w);
                    var elseClause = i.Else;
                    while (elseClause is not null)
                    {
                        if (elseClause.Statement is IfStatementSyntax nested)
                        {
                            w.Line("} else if (" + Condition(nested.Condition) + ") {");
                            Embedded(nested.Statement, w);
                            elseClause = nested.Else;
                        }
                        else
                        {
                            w.Line("} else {");
                            Embedded(elseClause.Statement, w);
                            elseClause = null;
                        }
                    }
                    w.Line("}");
                    break;
                case WhileStatementSyntax wh:
                    w.Line(Labeled(wh) + "while (" + Condition(wh.Condition) + ") {");
                    Embedded(wh.Statement, w);
                    w.Line("}");
                    break;
                case DoStatementSyntax d:
                    w.Line(Labeled(d) + "do {");
                    Embedded(d.Statement, w);
                    w.Line("} while (" + Condition(d.Condition) + ");");
                    break;
                case ForStatementSyntax f:
                {
                    // JavaScript's for (let i...) gives each iteration its own i; C# has one i for the whole loop. When a
                    // lambda or local function captures it, it's declared before the loop, so they all see the one variable.
                    var shared = f.Declaration is not null && _model.AnalyzeDataFlow(f) is { Succeeded: true } flow
                        && f.Declaration.Variables.Any(v => _model.GetDeclaredSymbol(v, _ct) is ILocalSymbol local && flow.Captured.Contains(local, SymbolEqualityComparer.Default));
                    var init = f.Declaration is not null ? Declaration(f.Declaration, "let") : string.Join(", ", f.Initializers.Select(x => Expr(x, statement: true)));
                    if (shared)
                    {
                        w.Line("{");
                        w.Indent++;
                        w.Line(init + ";");
                        init = "";
                    }
                    var condition = f.Condition is null ? "" : Condition(f.Condition);
                    var next = string.Join(", ", f.Incrementors.Select(x => Expr(x, statement: true)));
                    w.Line(Labeled(f) + $"for ({init}; {condition}; {next}) {{");
                    Embedded(f.Statement, w);
                    w.Line("}");
                    if (shared)
                    {
                        w.Indent--;
                        w.Line("}");
                    }
                    break;
                }
                case ForEachStatementSyntax fe:
                {
                    var collection = _model.GetTypeInfo(fe.Expression, _ct).Type;
                    if (collection is not null && !IsRegex(collection, "GroupCollection") && IsDictionary(collection) && UnreadDictionary(collection) is { } unread) Error(fe.Expression, unread);
                    var through = _model.GetForEachStatementInfo(fe).GetEnumeratorMethod is { } extension && IsAppCode(extension.ContainingType) && (extension.IsExtensionMethod || extension.ContainingType.Name.Length == 0) ? OfBlock(extension) : null;
                    if (through is not null && fe.AwaitKeyword != default) { Error(fe.Expression, "an extension GetAsyncEnumerator isn't supported; write a method that gives an IAsyncEnumerable<T>"); break; }
                    if (through is null && OwnSequence(collection) is { } mine) { Error(fe.Expression, mine); break; }
                    var local = (ILocalSymbol?)_model.GetDeclaredSymbol(fe, _ct);
                    if (local is { RefKind: RefKind.Ref } && IsSpan(collection))
                    {
                        var (held, i) = ("$r" + _temp, "$i" + _temp++);
                        w.Line("const " + held + " = " + Expr(fe.Expression) + ";");
                        w.Line(Labeled(fe) + $"for (let {i} = 0; {i} < {held}.length; {i}++) {{");
                        w.Indent++;
                        w.Line("let " + Name(local.Name) + " = $ref(" + held + ", " + i + ");");
                        w.Indent--;
                        Embedded(fe.Statement, w);
                        w.Line("}");
                        break;
                    }
                    if (local is { RefKind: RefKind.Ref }) { Error(fe, "'foreach (ref ...)' goes through a span here; go through an enumerator of your own with while (e.MoveNext()) and ref var x = ref e.Current"); break; }
                    if (local is { RefKind: not RefKind.None }) _plainRefs.Add(local); // (read only: the item itself)
                    // foreach (Derived d in bases) casts each item, checking its type.
                    var info = _model.GetForEachStatementInfo(fe);
                    string? cast = null;
                    if (IsRegex(collection, "MatchCollection") && IsRegex(local?.Type, "Match") || IsRegex(collection, "GroupCollection") && IsRegex(local?.Type, "Group")) { } // (of nothing else)
                    else if (info.ElementConversion is { IsReference: true, IsExplicit: true } && local is not null && info.ElementType is { } each && Checked(() => "$v", Closed(each), Closed(local.Type)) is { } one) cast = one;
                    else if (info.ElementConversion is { IsUnboxing: true } && local is not null && Unbox("$v", local.Type) is { } unboxed) cast = unboxed;
                    else if (info.ElementConversion is { IsUnboxing: true } or { IsReference: true, IsExplicit: true })
                        Error(fe.Type, "a cast that checks the value's type (unboxing, or to a derived type or an interface) isn't supported: JavaScript values don't carry .NET types");
                    // foreach (byte b in ints) casts each item: explicit conversions (numbers, nullables, enums) and your own
                    // aren't done here; implicit ones (a char to int, an int to float) are, as Converted does them.
                    else if (info.ElementType is not null && info.ElementConversion is { IsUserDefined: true } || info.ElementType is not null && info.ElementConversion is { IsExplicit: true } && !info.ElementConversion.IsIdentity)
                        Error(fe.Type, "a foreach variable of another type than the items converts each one, which isn't supported here; write 'foreach (var x in ...)' and convert x in the body");
                    var converted = cast ?? Converted("$v", info.ElementType, local?.Type);
                    // A string's for...of yields code points; C# yields UTF-16 chars, as Length and the indexer count them.
                    // A list changed while it's enumerated (Add, Remove, a set...) throws in .NET; $each checks its version.
                    // An array can be written to meanwhile, so the check is only for the other collections.
                    var items = through is not null ? ByExtension(through, fe.Expression) : IsString(collection) ? Wrap(Expr(fe.Expression)) + ".split(\"\")"
                        : fe.AwaitKeyword != default ? "$self(" + Expr(fe.Expression) + ")"
                        : IsSpan(collection) && IsChar(ElementType(collection)) ? "$chars(" + Expr(fe.Expression) + ")" : collection is IArrayTypeSymbol || IsSpan(collection) ? Wrap(Expr(fe.Expression))
                        : "$each(" + (IsChar(ElementType(collection)) ? "$chars(" + Sequenced(collection, Expr(fe.Expression), fe.Expression) + ")" : Sequenced(collection, Expr(fe.Expression), fe.Expression)) + ")";
                    var variable = Name(local?.Name ?? fe.Identifier.ValueText);
                    if (IsStructDto(local?.Type) || IsFloat(local?.Type) && IsFloat(ElementType(collection)) || converted != "$v")
                    {
                        // The variable is a copy of the item: a struct, changed in the array meanwhile, isn't changed here.
                        // A float from JSON (a List<float> a server sent) is rounded to a float, as .NET reads it.
                        var item = "$it" + _temp++;
                        w.Line(Labeled(fe) + $"for{(fe.AwaitKeyword != default ? " await" : "")} (const {item} of {items}) {{");
                        w.Indent++;
                        w.Line($"const {variable} = {(converted != "$v" ? Regex.Replace(converted, @"\$v(?![\w$])", _ => item) : IsFloat(local!.Type) ? "$fround(" + item + ")" : Copy(local!.Type, item))};");
                        w.Indent--;
                    }
                    else w.Line(Labeled(fe) + $"for{(fe.AwaitKeyword != default ? " await" : "")} (const {variable} of {items}) {{");
                    Embedded(fe.Statement, w);
                    w.Line("}");
                    break;
                }
                case ForEachVariableStatementSyntax parts:
                    ForEachParts(parts, w);
                    break;
                case YieldStatementSyntax y:
                    w.Line(y.Expression is null ? "return;" : "yield " + Value(y.Expression) + ";");
                    break;
                // (One thread: nothing waits. Its object is evaluated, and must not be null.)
                case LockStatementSyntax l:
                    // (One of .NET's own Lock says while it's held: IsHeldByCurrentThread.)
                    if (_model.GetTypeInfo(l.Expression, _ct).Type is INamedTypeSymbol { Name: "Lock" } own && WrittenAgain(own) && own.GetMembers("Enter").FirstOrDefault() is IMethodSymbol enters && own.GetMembers("Exit").FirstOrDefault() is IMethodSymbol exits)
                    {
                        var held = "$k" + _temp++;
                        w.Line("const " + held + " = $self(" + Expr(l.Expression) + ");");
                        w.Line(OwnCall(enters, held, new List<string>(), l) + ";");
                        w.Line("try {");
                        Embedded(l.Statement, w);
                        w.Line("} finally { " + OwnCall(exits, held, new List<string>(), l) + "; }");
                        break;
                    }
                    if (_model.GetTypeInfo(l.Expression, _ct).Type?.ToDisplayString() == "System.Threading.Lock") w.Line("$self(" + Expr(l.Expression) + ");");
                    else w.Line("if ((" + Expr(l.Expression) + ") == null) throw " + Typed("System.ArgumentNullException", "new Error(\"Value cannot be null.\")") + ";");
                    w.Line("{");
                    Embedded(l.Statement, w);
                    w.Line("}");
                    break;
                case ReturnStatementSyntax r:
                    // (A data type's constructor is written into the code that calls it: see Constructors.)
                    if (r.Ancestors().First(a => a is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax) is ConstructorDeclarationSyntax) w.Line("break $made;");
                    else w.Line(r.Expression is null ? "return;" : Returns() + Value(r.Expression) + ";");
                    break;
                case BreakStatementSyntax:
                    w.Line("break" + Leaves(s) + ";");
                    break;
                case GotoStatementSyntax g:
                    Goto(g, w);
                    break;
                case ContinueStatementSyntax:
                    w.Line("continue" + Leaves(s) + ";");
                    break;
                case ThrowStatementSyntax t:
                    if (t.Expression is not null) w.Line("throw " + Expr(t.Expression) + ";");
                    else if (_catches.Count > 0) w.Line("throw " + _catches.Peek() + ";");
                    else Error(t, "'throw;' outside a catch");
                    break;
                case UsingStatementSyntax us:
                    Using(us, w);
                    break;
                case TryStatementSyntax t:
                    Try(t, w);
                    break;
                case SwitchStatementSyntax sw:
                    Switch(sw, w);
                    break;
                case LocalFunctionStatementSyntax lf:
                {
                    if (_model.GetDeclaredSymbol(lf, _ct) is not IMethodSymbol fn) { Error(lf, "unknown local function"); break; }
                    if (!fn.IsGenericMethod) { Written(Name(fn.Name)); break; }
                    // (A generic one is written out for each set of types it's called with, as a generic method is.)
                    var sets = LocalSets(lf)[fn];
                    for (var i = 0; i < sets.Count; i++)
                    {
                        var outer = _closed;
                        _closed = With(outer, fn, sets[i]);
                        Written(LocalFunctionName(fn, i, sets.Count));
                        _closed = outer;
                    }
                    break;

                    void Written(string name)
                    {
                        Again(lf);
                        w.Line($"{Head(fn)}function {name}({Parameters(fn.Parameters, lf.ParameterList)}) {{");
                        w.Indent++;
                        Tracked(fn, w, () => Body(fn, lf.Body, lf.ExpressionBody?.Expression, w));
                        w.Indent--;
                        w.Line("}");
                    }
                }
                case EmptyStatementSyntax:
                    break;
                case CheckedStatementSyntax uc:
                    Statement(uc.Block, w);
                    break;
                default:
                    Error(s, Describe(s) + " isn't supported in a [ClientOnly] method");
                    break;
            }
        }

        private static string Describe(StatementSyntax s) => s switch
        {
            UnsafeStatementSyntax or FixedStatementSyntax => "unsafe code",
            _ => "this statement",
        };

        // A block's statements: what follows a using declaration runs in a try whose finally disposes it.
        private void Statements(IReadOnlyList<StatementSyntax> all, Writer w)
        {
            if (Labels(all, w)) return;
            for (var i = 0; i < all.Count; i++)
            {
                Statement(all[i], w);
                if (all[i] is not LocalDeclarationStatementSyntax d || d.UsingKeyword == default) continue;
                var rest = all.Skip(i + 1).ToList();
                // (JavaScript's try is a block: a function declared in it is seen in it only.)
                foreach (var f in rest.OfType<LocalFunctionStatementSyntax>())
                    if (all.Take(i + 1).SelectMany(x => x.DescendantNodes()).OfType<IdentifierNameSyntax>().Any(n => n.Identifier.ValueText == f.Identifier.ValueText))
                        Error(f, "declare a local function that's used before a 'using' declaration before it too");
                if (d.Declaration.Variables.Count > 1) Error(d, "declare each 'using' variable in a statement of its own");
                var held = d.Declaration.Variables[0];
                w.Line("try {");
                w.Indent++;
                Statements(rest, w);
                w.Indent--;
                w.Line("} finally {");
                w.Line("  " + Disposed((_model.GetDeclaredSymbol(held, _ct) as ILocalSymbol)?.Type, Name(held.Identifier.ValueText), d.AwaitKeyword != default, d));
                w.Line("}");
                return;
            }
        }

        private void Using(UsingStatementSyntax us, Writer w)
        {
            var ends = new Stack<string>();
            void Open(string declaration, ITypeSymbol? type, string name)
            {
                w.Line("{");
                w.Indent++;
                w.Line(declaration + ";");
                w.Line("try {");
                w.Indent++;
                ends.Push(Disposed(type, name, us.AwaitKeyword != default, us));
            }
            if (us.Expression is { } value)
            {
                var name = "$d" + _temp++;
                Open("const " + name + " = " + Value(value), TypeOf(value), name);
            }
            foreach (var v in us.Declaration is { } declared ? declared.Variables.ToArray() : new VariableDeclaratorSyntax[0])
                if (_model.GetDeclaredSymbol(v, _ct) is ILocalSymbol local)
                    Open(Declaration(us.Declaration!, "let", v), local.Type, Name(local.Name));
            if (us.Statement is BlockSyntax b) Statements(b.Statements, w);
            else Statement(us.Statement, w);
            while (ends.Count > 0)
            {
                w.Indent--;
                w.Line("} finally {");
                w.Line("  " + ends.Pop());
                w.Line("}");
                w.Indent--;
                w.Line("}");
            }
        }

        // What a using runs at its end: the value's own Dispose.
        private string Disposed(ITypeSymbol? type, string name, bool awaits, SyntaxNode node)
        {
            var (of, what, end) = awaits ? ("System.IAsyncDisposable", "DisposeAsync", "$endAsync") : ("System.IDisposable", "Dispose", "$end");
            string? call = null;
            if ((type is null ? null : Underlying(Closed(type))) is INamedTypeSymbol t)
            {
                if (t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.Threading.CancellationTokenSource") call = name + ".stop()";
                else if (t.ToDisplayString() == "System.Threading.CancellationTokenRegistration") call = name + "()";
                else if (IsAppCode(t) && t.TypeKind is TypeKind.Class or TypeKind.Struct)
                {
                    var through = t.AllInterfaces.FirstOrDefault(i => i.ToDisplayString() == of);
                    var own = through is null ? Bases(t).SelectMany(x => x.GetMembers(what)).OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == 0)
                        : t.FindImplementationForInterfaceMember(through.GetMembers(what)[0]) as IMethodSymbol;
                    call = own is null ? null : OwnCall(own, name, new List<string>(), node);
                }
                else if (t.ToDisplayString() == of || t.SpecialType is SpecialType.System_Collections_IEnumerator or SpecialType.None && t.Name is "Enumerator" or "IEnumerator" && !awaits || t.TypeKind == TypeKind.Interface && IsAppCode(t)
                         || t.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerator_T) call = name + "." + end + "()";
            }
            if (call is null) return Error(node, $"'{type?.ToDisplayString()}' has no {what} that can be translated");
            return "if (" + name + " != null) " + (awaits ? "await " : "") + call + ";";
        }

        private void Embedded(StatementSyntax s, Writer w)
        {
            w.Indent++;
            if (s is BlockSyntax b) Statements(b.Statements, w);
            else Statement(s, w);
            w.Indent--;
        }

        private string Declaration(VariableDeclarationSyntax d, string keyword, VariableDeclaratorSyntax? only = null)
        {
            var parts = new List<string>();
            var assignedOnly = false;
            foreach (var v in d.Variables)
            {
                if (only is not null && v != only) continue;
                if (_model.GetDeclaredSymbol(v, _ct) is ILocalSymbol local) CheckType(local.Type, v, $"local '{local.Name}'");
                var name = Name(v.Identifier.ValueText);
                // Declared before its switch (see Switch): here it's only assigned.
                var hoisted = _model.GetDeclaredSymbol(v, _ct) is ILocalSymbol h && _hoisted.Contains(h);
                if (hoisted && v.Initializer is null) continue;
                // (ref var x = ref a[i]: x is { v }, as a ref parameter is.)
                if (v.Initializer is { Value: RefExpressionSyntax to })
                {
                    parts.Add(name + " = " + RefArgument(to.Expression, to));
                    if (hoisted) assignedOnly = true;
                    continue;
                }
                parts.Add(v.Initializer is null ? name : name + " = " + Value(v.Initializer.Value));
                if (hoisted) assignedOnly = true;
            }
            if (parts.Count == 0) return "";
            return (assignedOnly ? "" : keyword + " ") + string.Join(", ", parts);
        }

        private void Try(TryStatementSyntax t, Writer w)
        {
            w.Line("try {");
            Embedded(t.Block, w);
            if (t.Catches.Count > 1 || t.Catches.Any(x => x.Filter is not null || x.Declaration is not null && _model.GetTypeInfo(x.Declaration.Type, _ct).Type?.ToDisplayString() != "System.Exception")) Catches(t, w);
            else if (t.Catches.FirstOrDefault() is { } c)
            {
                var named = c.Declaration is not null && c.Declaration.Identifier != default;
                var name = named ? Name(c.Declaration!.Identifier.ValueText) : "$e" + _temp++;
                // throw; rethrows the exception caught, even after the code assigns its variable: then it's kept apart.
                var caught = name;
                if (named && _model.GetDeclaredSymbol(c.Declaration!, _ct) is ILocalSymbol local
                    && _model.AnalyzeDataFlow(c.Block) is { Succeeded: true } flow && flow.WrittenInside.Contains(local))
                    caught = "$e" + _temp++;
                w.Line($"}} catch ({caught}) {{");
                // A null dereference is JavaScript's TypeError; .NET's NullReferenceException has its own message.
                if (caught != name) w.Line("  let " + name + " = " + caught + " = $nre(" + caught + ");");
                else if (named) w.Line("  " + name + " = $nre(" + name + ");");
                _catches.Push(caught);
                Embedded(c.Block, w);
                _catches.Pop();
            }
            if (t.Finally is not null)
            {
                w.Line("} finally {");
                Embedded(t.Finally.Block, w);
            }
            w.Line("}");
        }

        private void Switch(SwitchStatementSyntax sw, Writer w)
        {
            // case null matches undefined too (switch compares with ===).
            var governing = Expr(sw.Expression);
            if (MayBeNull(sw.Expression)) governing = Wrap(governing) + " ?? null";
            // A local declared in one section can be assigned and read in another in C#; a JavaScript let there would be
            // in its dead zone. So the switch's locals are declared before it, in a block of their own.
            var locals = sw.Sections.SelectMany(x => x.Statements).OfType<LocalDeclarationStatementSyntax>().Where(d => !d.IsConst)
                .SelectMany(d => d.Declaration.Variables).Select(v => _model.GetDeclaredSymbol(v, _ct)).OfType<ILocalSymbol>()
                // (Out variables of the sections' statements too.)
                .Concat(sw.Sections.SelectMany(x => x.Statements).SelectMany(x => Outs(x switch
                {
                    ExpressionStatementSyntax y => y.Expression, LocalDeclarationStatementSyntax y => y.Declaration, IfStatementSyntax y => y.Condition,
                    ReturnStatementSyntax y => y.Expression, ThrowStatementSyntax y => y.Expression, YieldStatementSyntax y => y.Expression, _ => null,
                })).Where(o => _outs.Add(o)).Select(o => { OutName(o, apart: false); return o; })).ToList();
            // Cases with patterns or 'when': switch (true), each case the test of the subject, held once. Their variables are
            // each section's own in C#: declared before the switch, by names of their own.
            var patterned = sw.Sections.SelectMany(x => x.Labels).Any(l => l is CasePatternSwitchLabelSyntax c && !(c.Pattern is ConstantPatternSyntax && c.WhenClause is null))
                || sw.Sections.SelectMany(x => x.Labels).Any(l => l is CaseSwitchLabelSyntax c && _model.GetSymbolInfo(c.Value, _ct).Symbol is INamedTypeSymbol)
                || IsDecimalType(_model.GetTypeInfo(sw.Expression, _ct).Type) || IsObject(TypeOf(sw.Expression));
            if (patterned)
                locals.AddRange(sw.Sections.SelectMany(x => x.Labels).OfType<CasePatternSwitchLabelSyntax>()
                    .SelectMany(l => l.Pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>()
                        .Select(d => _model.GetDeclaredSymbol(d, _ct)).OfType<ILocalSymbol>().Concat(Outs(l.WhenClause?.Condition))).Where(o => _outs.Add(o)).Select(o => { OutName(o, apart: true); return o; }));
            string? subject = null;
            if (locals.Count > 0 || patterned)
            {
                w.Line("{");
                w.Indent++;
                if (locals.Count > 0) w.Line("let " + string.Join(", ", locals.Select(LocalName)) + ";");
                foreach (var l in locals) _hoisted.Add(l);
                if (patterned)
                {
                    subject = "$q" + _temp++;
                    w.Line("const " + subject + " = " + governing + ";");
                }
            }
            var nullableSubject = IsNullable(_model.GetTypeInfo(sw.Expression, _ct).Type);
            // (Its patterns say for themselves what can be told.)
            if (Untyped(_model.GetTypeInfo(sw.Expression, _ct).Type) && !IsObject(TypeOf(sw.Expression)) && sw.Sections.SelectMany(x => x.Labels).OfType<CaseSwitchLabelSyntax>().Any(l => !IsNullLiteral(l.Value) && _model.GetSymbolInfo(l.Value, _ct).Symbol is not INamedTypeSymbol)) Error(sw.Expression, UntypedReason);
            // (goto case x: the switch again, on x.)
            var again = sw.DescendantNodes().OfType<GotoStatementSyntax>().Any(g => !g.IsKind(SyntaxKind.GotoStatement) && g.Ancestors().OfType<SwitchStatementSyntax>().First() == sw);
            if (patterned) _patterned.Add(sw);
            else if (again)
            {
                w.Line("let " + LabelOf(sw) + "v = " + governing + ";");
                w.Line(LabelOf(sw) + "s: for (;;) {");
                governing = LabelOf(sw) + "v";
            }
            w.Line(Labeled(sw) + "switch (" + (subject is null ? governing : "true") + ") {");
            w.Indent++;
            foreach (var section in sw.Sections)
            {
                foreach (var label in section.Labels)
                {
                    switch (label)
                    {
                        case CaseSwitchLabelSyntax { Value: var type } when subject is not null && _model.GetSymbolInfo(type, _ct).Symbol is INamedTypeSymbol typeCase:
                            w.Line("case " + (TypeTest(subject, _model.GetTypeInfo(sw.Expression, _ct).Type, typeCase, out var noCase) ?? Error(type, noCase!)) + ":");
                            break;
                        case CaseSwitchLabelSyntax c when subject is not null && IsObject(TypeOf(sw.Expression)):
                            w.Line("case " + HeldTest(subject, c.Value) + ":");
                            break;
                        case CaseSwitchLabelSyntax c when subject is not null:
                            w.Line("case " + (IsNullLiteral(c.Value) ? subject + " == null" : IsNaN(c.Value) ? "Number.isNaN(" + subject + ")" : IsDecimalType(_model.GetTypeInfo(sw.Expression, _ct).Type) ? "$deq(" + subject + ", " + Expr(c.Value) + ")" : subject + " === " + Wrap(Expr(c.Value))) + ":");
                            break;
                        case CasePatternSwitchLabelSyntax p when subject is not null:
                            w.Line("case " + Test(subject, p.Pattern, nullableSubject) + (p.WhenClause is null ? "" : " && " + Wrap(Condition(p.WhenClause.Condition))) + ":");
                            break;
                        case CaseSwitchLabelSyntax c when IsNaN(c.Value):
                        case CasePatternSwitchLabelSyntax { Pattern: ConstantPatternSyntax nan } when IsNaN(nan.Expression):
                            Error(label, "case NaN never matches in JavaScript's switch, which compares with ===; test double.IsNaN in an if");
                            break;
                        case CaseSwitchLabelSyntax c:
                            w.Line("case " + Expr(c.Value) + ":");
                            break;
                        case DefaultSwitchLabelSyntax:
                            w.Line("default:");
                            break;
                        case CasePatternSwitchLabelSyntax { Pattern: ConstantPatternSyntax cp, WhenClause: null }:
                            w.Line("case " + Expr(cp.Expression) + ":");
                            break;
                        default:
                            Error(label, "only constant cases are supported in a switch");
                            break;
                    }
                }
                w.Indent++;
                foreach (var s in section.Statements) Statement(s, w);
                w.Indent--;
            }
            w.Indent--;
            w.Line("}");
            if (again && !patterned)
            {
                w.Line("break;");
                w.Line("}");
            }
            if (locals.Count > 0 || patterned)
            {
                w.Indent--;
                w.Line("}");
            }
        }

        // ---------------------------------------------------------------- expressions

        private string Expr(ExpressionSyntax e, bool statement = false)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack(); // (see TooDeep)
            if (ClientSources.ProjectOf(e.SyntaxTree) is null) _asked = e;
            if (NotWrittenAgain(e) is { } unlike) return Error(e, unlike);
            var info = _model.GetTypeInfo(e, _ct);
            if (_forEachT && DependsOnT(e, info)) return Error(e, ItDependsOnT);
            // (A ReadOnlySpan<char> given to .NET's method: its text, to the one that takes a string.)
            if (_asText.Contains(e) && _whole != e)
            {
                var outer = _whole;
                _whole = e;
                try { return IsString(info.Type) ? Expr(e) : "$spanText(" + Expr(e) + ")"; }
                finally { _whole = outer; }
            }
            // A value (or an object) held as object says its type there: see Box.
            if (info.Type is not null && Held(info.Type, info.ConvertedType) && !AsItIs(e)) return Box(ExprCore(e, statement), info.Type);
            if (IsObject(info.Type) && InnerArgument(e) is not null && ToBrowser(e) && !JsonBody(e)) return "$bare(" + ExprCore(e, statement) + ")";
            if (AsVaried(e, info, () => "") is { Length: > 0 }) return AsVaried(e, info, () => Plainly(e, info, statement));
            return Plainly(e, info, statement);
        }

        // A collection of values seen as a plain IEnumerable, whose items are objects; null for anything else.
        private string? AsPlainItems(ExpressionSyntax e, ITypeSymbol? from, ITypeSymbol? to, Func<string> code)
        {
            if (to is not ({ SpecialType: SpecialType.System_Collections_IEnumerable } or { Name: "ICollection" or "IList", ContainingNamespace: { Name: "Collections", ContainingNamespace.Name: "System" } })
                || from is not { } typed || typed.AllInterfaces.Concat(typed is INamedTypeSymbol itself ? new[] { itself } : Array.Empty<INamedTypeSymbol>()).FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0] is not { } item
                || !Held(Closed(item), _compilation.ObjectType)) return null;
            if (to.SpecialType != SpecialType.System_Collections_IEnumerable) return Error(e, $"a '{typed.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)}' as an '{to.Name}' doesn't say its items' type in the browser; keep it as its own type, or an IEnumerable");
            var items = IsChar(Closed(item)) ? "$chars(" + code() + ")" : Sequenced(typed, code(), e);
            return CastsItems(e) ? items : "$qSelect(" + items + ", $v => " + Box("$v", item) + ")";
        }

        // Whether this is the source of a Cast<T>() or an OfType<T>(), or of a query's from int x in xs, which convert the items from their own type.
        private bool CastsItems(ExpressionSyntax e)
        {
            var o = Outermost(e);
            var call = o.Parent is MemberAccessExpressionSyntax on && on.Expression == o ? on.Parent as InvocationExpressionSyntax : o.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax given } ? given : null;
            if (call is not null) return _model.GetSymbolInfo(call, _ct).Symbol is IMethodSymbol { Name: "Cast" or "OfType" } m && m.ContainingType.ToDisplayString() == "System.Linq.Enumerable";
            return (o.Parent switch { FromClauseSyntax f => f.Type, JoinClauseSyntax j when j.InExpression == o => j.Type, _ => null }) is { } typed && _model.GetTypeInfo(typed, _ct).Type is { } to && Closed(to).IsValueType;
        }

        private string Plainly(ExpressionSyntax e, TypeInfo info, bool statement)
        {
            // A collection as a plain IEnumerable gives each as object; as an ICollection or an IList, which says more, it can't.
            // (foreach's own conversion isn't one of the code's.)
            if (Outermost(e).Parent is not CommonForEachStatementSyntax && AsPlainItems(e, info.Type, info.ConvertedType, () => ExprCore(e, statement)) is { } plain) return plain;
            // (An array as a System.Array doesn't either; what .NET's own methods take as one is the array.)
            if (info.ConvertedType?.SpecialType == SpecialType.System_Array && info.Type is IArrayTypeSymbol { ElementType: var ofArray } && Held(Closed(ofArray), _compilation.ObjectType)
                && !(Outermost(e).Parent is ArgumentSyntax takenBy && ParameterOf(takenBy)?.ContainingSymbol is IMethodSymbol takes && !IsAppCode(takes.ContainingType)) && Outermost(e).Parent is not MemberAccessExpressionSyntax)
                return Error(e, $"a '{info.Type.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)}' as an 'Array' doesn't say its items' type in the browser; keep it as its own type");
            if (IsView(info.ConvertedType) && IsNullLiteral(e)) return "[]";
            // An array, or text, as a span: itself; a null one is empty.
            if (IsView(info.ConvertedType) && info.Type is { } viewed && !IsView(viewed) && viewed.TypeKind != TypeKind.Pointer)
                return viewed is not IArrayTypeSymbol && !IsString(viewed) ? Error(e, $"a '{viewed.Name}' as a span isn't supported") : MayBeNull(e) ? "(" + Wrap(ExprCore(e, statement)) + " ?? " + (IsString(viewed) ? "\"\"" : "[]") + ")" : ExprCore(e, statement);
            // object[] o = strings (or an IList<object>, ICollection<object> of them): .NET checks each write's type
            // (ArrayTypeMismatchException), a JavaScript array doesn't. Passed to the browser (a JsObject call's params
            // object?[]), nothing writes to it.
            if (info.Type is IArrayTypeSymbol fromArray && WritableAs(info.ConvertedType) is { } written
                && _compilation.ClassifyConversion(fromArray.ElementType, written) is not { IsIdentity: true } && !ToBrowser(e))
                return Error(e, "an array used as an array of a base type (covariance) isn't supported: .NET checks the type of what's written to it");
            // A char used as a number (int code = s[0]; c >= 48; counts[c]) is its UTF-16 code, as C# converts it (for a data
            // type's long or decimal property too).
            if (TimeOf(info.Type) == Time.DateTime && TimeOf(info.ConvertedType) == Time.Offset) return Converted(ExprCore(e, statement), info.Type, info.ConvertedType);
            if (WideEnum(info.ConvertedType) is { } flags && _model.GetConstantValue(e, _ct) is { HasValue: true, Value: { } flag } && WideLiteral(flag, flags) is { } flagged) return flagged;
            if (IsWide(Underlying(info.ConvertedType)) || IsWide(Underlying(info.Type)))
            {
                // A constant is its converted value's literal; anything else is converted as Converted does it.
                if (_model.GetConstantValue(e, _ct) is { HasValue: true, Value: { } wide } && info.ConvertedType is { } asWide && WideLiteral(wide, Underlying(asWide)!) is { } literal) return literal;
                return Held(info.Type, info.ConvertedType) ? ExprCore(e, statement) : Converted(ExprCore(e, statement), info.Type, info.ConvertedType);
            }
            if (IsChar(info.Type) && !IsChar(info.ConvertedType) && IsNumeric(info.ConvertedType))
            {
                if (_model.GetConstantValue(e, _ct) is { HasValue: true, Value: char constantChar }) return ((int)constantChar).ToString(CultureInfo.InvariantCulture);
                var code0 = ExprCore(e, statement);
                return IsNullable(info.Type) ? "$code(" + code0 + ")" : Wrap(code0) + ".charCodeAt(0)";
            }
            var code = ExprCore(e, statement);
            if (info.ConvertedType is INamedTypeSymbol { TypeKind: TypeKind.Interface } wanted && !IsAppCode(wanted) && OwnSequence(info.Type, wanted) is { } own2) return Error(e, own2);
            if (IsIndex(info.ConvertedType) && !IsIndex(info.Type) && info.Type?.SpecialType == SpecialType.System_Int32) return "$index(" + ExprCore(e, statement) + ")";
            if (info.ConvertedType is INamedTypeSymbol { Name: "IComparer" or "IEqualityComparer", TypeKind: TypeKind.Interface } compares && info.Type is INamedTypeSymbol { TypeKind: TypeKind.Class } made && (IsAppCode(made) || made.ToDisplayString() == "System.StringComparer") && compares.ContainingNamespace.ToDisplayString() == "System.Collections.Generic")
                return Comparer(e, compares) ?? Error(e, $"'{made.Name}' can't be used as a comparer here");
            // (Its Dispose is asked for by the interface's name, which an object made without its code hasn't got.)
            if (CanOwn && info.Type is INamedTypeSymbol { TypeKind: TypeKind.Class } ends && info.ConvertedType?.ToDisplayString() is "System.IDisposable" or "System.IAsyncDisposable" && IsAppCode(ends) && Source(ends).Length == 0)
                return Error(e, $"'{ends.Name}' {NotRecordedThere}");
            // (A U as the T it is: what T stands for.)
            var into = info.ConvertedType is ITypeParameterSymbol bound && info.Type is ITypeParameterSymbol ? Closed(bound) : info.ConvertedType;
            if (info.Type is { IsValueType: true } or ITypeParameterSymbol && Closed(info.Type) is { IsValueType: true } && into?.ToDisplayString() is "System.IDisposable" or "System.IAsyncDisposable")
                return Closed(info.Type) is INamedTypeSymbol { IsTupleType: false } disposed && !IsNullable(disposed) && IsAppCode(disposed) && IsDto(disposed) ? Ending(disposed, Copy(disposed, code)) : Error(e, "a struct as an IDisposable isn't supported; keep it as its own type");
            if (info.Type is { IsValueType: true } or ITypeParameterSymbol && Closed(info.Type) is { IsValueType: true } && into is INamedTypeSymbol { TypeKind: TypeKind.Interface } seen && !IsObject(into))
                return Converted(code, info.Type, into) is var given && IsAppCode(seen) && Closed(info.Type) is INamedTypeSymbol { IsTupleType: false } ending && !IsNullable(ending) && IsAppCode(ending) && Keeps(ending) ? Ending(ending, given) : given;
            // (A tuple written out has its elements converted already.)
            if (IsTuple(info.Type) && IsTuple(info.ConvertedType) && UnwrapParens(e) is not TupleExpressionSyntax) return Converted(code, info.Type, info.ConvertedType);
            // An int, say, used as a float is rounded to one (16777217 is 16777216f), as .NET converts it; null stays null.
            if (!IsFloat(info.ConvertedType) || IsFloat(info.Type) || !IsNumeric(info.Type)) return code;
            if (_model.GetConstantValue(e, _ct) is { HasValue: true, Value: { } constant })
                return Literal((float)Convert.ToDouble(constant, CultureInfo.InvariantCulture), e);
            return (IsNullable(info.Type) ? "$fround(" : "Math.fround(") + code + ")";
        }

        // The framework's types written again (ClientFramework) don't have all of .NET's members and interfaces: code that C# no longer
        // takes with them, or that now calls another method, isn't what .NET runs. Null where it's the same.
        private string? NotWrittenAgain(ExpressionSyntax e)
        {
            if (ClientSources.Original(_compilation) is not { } original || ClientSources.ProjectOf(e.SyntaxTree) == ClientFramework.Project) return null;
            var own = original.ContainsSyntaxTree(e.SyntaxTree);
            var member = e.FirstAncestorOrSelf<MemberDeclarationSyntax>() ?? (SyntaxNode)e;
            if (!_unlike.TryGetValue(member, out var errors))
            {
                _unlike[member] = errors = Wrong(_compilation, member);
                if (own && errors.Count > 0)
                {
                    var before = Wrong(original, member);
                    errors.RemoveAll(d => before.Any(b => b.Id == d.Id && b.Location.SourceSpan == d.Location.SourceSpan));
                }
            }
            if (errors.FirstOrDefault(d => e.Span.Contains(d.Location.SourceSpan)) is { } error)
            {
                errors.Remove(error);
                var said = error.GetMessage(CultureInfo.InvariantCulture);
                // (A member it doesn't have there. What C# says next, that a using may be missing, isn't so.)
                return NotTheirs + (error.Id is "CS1061" or "CS0117" && said.Split('\'') is { Length: > 3 } parts ? $"there, '{parts[1]}' has no '{parts[3]}'"
                    : error.Id is "CS1501" && said.Split('\'') is { Length: > 1 } named ? $"there, '{named[1]}' has no form with this many arguments"
                    : error.Id is "CS0029" or "CS0266" or "CS1503" && said.Split('\'') is { Length: > 3 } types ? $"there, a '{types[1]}' isn't a '{types[3]}'; keep it as its own type"
                    : error.Id is "CS0315" or "CS0311" && said.Contains("System.Numerics.I") && said.Split('\'') is { Length: > 1 } number ? $"generic math works on the whole number types up to 64 bits, float, double, decimal and number types of yours, not on '{number[1]}'" : said)
                    // (.NET keeps them in the order of hashes of its own.)
                    + (said.Contains("Frozen") ? "; the order a frozen collection keeps its items in is .NET's own: go through the list or dictionary it was made from" : "");
            }
            if (own && e is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax && _model.GetSymbolInfo(e, _ct).Symbol is { } now && !(now.ContainingType is { } of && WrittenAgain(of))
                && ModelIn(original, e.SyntaxTree).GetSymbolInfo(e, _ct).Symbol is { } then && now.OriginalDefinition.ToDisplayString() != then.OriginalDefinition.ToDisplayString()
                // (An ImmutableArray<T>'s own Where, Select, First... do what Enumerable's do.)
                && !(then.ContainingType?.Name == "ImmutableArrayExtensions" && now.ContainingType?.ToDisplayString() == "System.Linq.Enumerable" && now.Name == then.Name))
                return $"with one of .NET's types here it calls '{then.ToDisplayString()}', and in the browser would call '{now.ToDisplayString()}'; cast the argument, or give the methods other names";
            return null;
        }

        private readonly Dictionary<SyntaxNode, List<Diagnostic>> _unlike = new();

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, System.Collections.Concurrent.ConcurrentDictionary<SyntaxTree, List<Diagnostic>>> Mistakes = new();

        // C#'s errors in a member. (Asked once for a file: for each member it would take as long.)
        private List<Diagnostic> Wrong(Compilation compilation, SyntaxNode member) =>
            Mistakes.GetValue(compilation, _ => new()).GetOrAdd(member.SyntaxTree, tree => ModelIn(compilation, tree).GetDiagnostics(cancellationToken: _ct).Where(d => d.DefaultSeverity == DiagnosticSeverity.Error).ToList())
                .Where(d => d.Location.SourceSpan.IntersectsWith(member.Span)).ToList();

        // await of a task that has finished goes on at once in .NET, where JavaScript's await always waits for its turn: $ready says
        // whether it has, and $w is its result then ($w: read at once, before anything else can run), the task itself otherwise.
        private string Await(AwaitExpressionSyntax aw)
        {
            var operand = aw.Expression;
            while (true)
            {
                while (operand is ParenthesizedExpressionSyntax p) operand = p.Expression;
                // t.ConfigureAwait(false) is t ({this}).
                if (operand is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } ma } ca
                    && ca.ArgumentList.Arguments.All(a => _model.GetConstantValue(a.Expression, _ct).HasValue)
                    && _model.GetSymbolInfo(ca, _ct).Symbol is { ContainingType.ContainingNamespace: { } home } configured && home.ToDisplayString() == "System.Threading.Tasks")
                {
                    // (ConfigureAwaitOptions: None and ContinueOnCapturedContext, as true and false.)
                    if (configured is IMethodSymbol { Parameters: { Length: 1 } how } && how[0].Type.TypeKind == TypeKind.Enum && _model.GetConstantValue(ca.ArgumentList.Arguments[0].Expression, _ct) is { Value: int options } && (options & ~1) != 0)
                        return Error(ca, (options & 2) != 0 ? "SuppressThrowing isn't supported; write try { await task; } catch { }" : "ForceYielding isn't supported; write await Task.Yield() before it");
                    operand = ma.Expression;
                }
                else break;
            }
            var symbol = _model.GetSymbolInfo(operand, _ct).Symbol;
            var name = symbol is null ? "" : symbol.ContainingType?.ToDisplayString() + "." + symbol.Name;
            switch (name)
            {
                case "System.Threading.Tasks.Task.Yield":
                    return "await new Promise($r => setTimeout($r))";
                case "System.Threading.Tasks.Task.CompletedTask" or "System.Threading.Tasks.ValueTask.CompletedTask":
                    return "void 0";
                // (The task that finished first, in a box: a promise of a promise would wait for both.)
                case "System.Threading.Tasks.Task.WhenAny" when operand is InvocationExpressionSyntax any && _model.GetOperation(any, _ct) is IInvocationOperation anyOf:
                {
                    var given = Arguments(anyOf, any);
                    return "($ready($whenAny(" + (given.Count == 1 ? given[0] : "[" + string.Join(", ", given) + "]") + ")) ? $w : await $w).task";
                }
                case "System.Threading.Tasks.Task.FromResult" or "System.Threading.Tasks.ValueTask.FromResult" when operand is InvocationExpressionSyntax { ArgumentList.Arguments.Count: 1 } fr:
                    return Wrap(Value(fr.ArgumentList.Arguments[0].Expression));
                case "System.Threading.Tasks.Task.Delay" or "Blazor.AutoGen.Browser.Window.Delay"
                    when operand is InvocationExpressionSyntax { ArgumentList.Arguments.Count: 1 } delay && ((IMethodSymbol)symbol!).Parameters[0].Type.SpecialType == SpecialType.System_Int32
                         && _model.GetConstantValue(delay.ArgumentList.Arguments[0].Expression, _ct) is { HasValue: true, Value: int ms }:
                    // A constant: 0 doesn't wait, another always does.
                    return ms == 0 ? "void 0" : "await " + Expr(operand);
            }
            _awaited = operand;
            var code = Expr(operand);
            // A browser API's, or a call to the server's, hasn't finished when it's made.
            if (Starts(symbol)) return "await " + Wrap(code);
            var type = _model.GetTypeInfo(operand, _ct).Type;
            var ready = "$ready(" + code + (type is { IsValueType: true } ? " ?? $done" : "") + ")"; // (default(ValueTask) has finished)
            return aw.Parent is ExpressionStatementSyntax ? ready + " || await $w" : "(" + ready + " ? $w : await $w)";
        }

        private ExpressionSyntax? _awaited;

        // A method whose task the script's own code doesn't finish: the browser's, or the server's.
        private bool Starts(ISymbol? symbol) => symbol is IMethodSymbol m && (IsTask(m.ReturnType) && IsRemote(m)
            || m.Name != "Delay" && (IsBrowserType(m.ContainingType) || Attribute(m, TemplateAttributeName) is not null && !WrittenAgain(m.ContainingType)));

        // Its task, kept: from here on it says when it has finished.
        private string Kept(InvocationExpressionSyntax call)
        {
            var awaited = call == _awaited;
            var code = Invocation(call);
            return !awaited && call.Parent is not ExpressionStatementSyntax && _model.GetSymbolInfo(call, _ct).Symbol is IMethodSymbol m && IsTask(m.ReturnType) && Starts(m) ? "$finishes(" + code + ")" : code;
        }

        // An operation the checked context makes throw where the translation would wrap. Not / and % (int.MinValue / -1
        // throws either way, as $div and $mod do), nor a conversion that can't overflow ((double)i, (long)b).
        // A cast from or to an enum, which Roslyn's operation doesn't say is checked.
        private bool CheckedEnum(IOperation operation)
        {
            if (operation is not IConversionOperation { Operand.Type: { } from, Type: { } to } || Underlying(from)?.TypeKind != TypeKind.Enum && Underlying(to)?.TypeKind != TypeKind.Enum) return false;
            foreach (var n in operation.Syntax.Ancestors())
                if (n.Kind() is SyntaxKind.CheckedExpression or SyntaxKind.CheckedStatement) return true;
                else if (n.Kind() is SyntaxKind.UncheckedExpression or SyntaxKind.UncheckedStatement) return false;
            return ClientSources.ProjectOf(operation.Syntax.SyntaxTree) is null ? _compilation.Options.CheckOverflow : ClientSources.IsChecked(operation.Syntax.SyntaxTree);
        }

        private static bool IsChecked(IOperation operation) => Checks(operation) is not { } project ? Checked(operation, null) : project && Checked(operation, true);

        // Whether another project's code that says neither checked nor unchecked is checked: as that project's setting has it. Null for this one's.
        private static bool? Checks(IOperation operation)
        {
            if (operation.Syntax is not { } node || ClientSources.ProjectOf(node.SyntaxTree) is null) return null;
            foreach (var n in node.AncestorsAndSelf())
                if (n is CheckedExpressionSyntax or CheckedStatementSyntax) return n.Kind() is SyntaxKind.CheckedExpression or SyntaxKind.CheckedStatement;
            return ClientSources.IsChecked(node.SyntaxTree);
        }

        // (all: whether its context is checked where the compilation's isn't: an integer's operations then are.)
        private static bool Checked(IOperation operation, bool? all) => operation switch
        {
            IBinaryOperation b => (all is null ? b.IsChecked : Integer(b.Type)) && b.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder),
            // (sbyte and short /= -1 can overflow when the result is cut to them.)
            ICompoundAssignmentOperation c => (all is null ? c.IsChecked : Integer(c.Target.Type)) && (c.OperatorKind is not (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder)
                || c.OperatorKind == BinaryOperatorKind.Divide && Underlying(c.Target.Type)?.SpecialType is SpecialType.System_SByte or SpecialType.System_Int16),
            IIncrementOrDecrementOperation i => all is null ? i.IsChecked : Integer(i.Target.Type),
            IUnaryOperation u => all is null ? u.IsChecked : u.OperatorKind == UnaryOperatorKind.Minus && Integer(u.Type),
            IConversionOperation c => (all is null ? c.IsChecked : !c.IsImplicit && c.OperatorMethod is null) && MayOverflow(c.Operand.Type, c.Type),
            _ => false,
        };

        private static bool Integer(ITypeSymbol? t) => Underlying(t)?.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
            or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64;

        // Whether converting from one numeric type to another can overflow: to an integer, from one with a wider range or
        // from a floating-point number.
        private static bool MayOverflow(ITypeSymbol? from, ITypeSymbol? to)
        {
            static (decimal Min, decimal Max)? Range(ITypeSymbol? t)
            {
                var u = Underlying(t);
                if (u is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } e }) u = e;
                return u?.SpecialType switch
                {
                    SpecialType.System_SByte => (sbyte.MinValue, sbyte.MaxValue),
                    SpecialType.System_Byte => (byte.MinValue, byte.MaxValue),
                    SpecialType.System_Int16 => (short.MinValue, short.MaxValue),
                    SpecialType.System_UInt16 or SpecialType.System_Char => (ushort.MinValue, ushort.MaxValue),
                    SpecialType.System_Int32 => (int.MinValue, int.MaxValue),
                    SpecialType.System_UInt32 => (uint.MinValue, uint.MaxValue),
                    SpecialType.System_Int64 => (long.MinValue, long.MaxValue),
                    SpecialType.System_UInt64 => (ulong.MinValue, ulong.MaxValue),
                    _ => null,
                };
            }
            if (Range(to) is not { } target) return false; // to a floating-point number (or not a number)
            return Range(from) is not { } source || source.Min < target.Min || source.Max > target.Max;
        }

        private readonly HashSet<ExpressionSyntax> _asText = new();
        private ExpressionSyntax? _whole;

        // Span<T>, ReadOnlySpan<T>; with Memory<T> and ReadOnlyMemory<T>: see $view.
        private static bool IsSpan(ITypeSymbol? t) => t is INamedTypeSymbol { IsValueType: true, TypeArguments.Length: 1, Name: "Span" or "ReadOnlySpan", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } };
        private static bool IsView(ITypeSymbol? t) => IsSpan(t) || t is INamedTypeSymbol { IsValueType: true, TypeArguments.Length: 1, Name: "Memory" or "ReadOnlyMemory", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } };

        // int.Parse(ReadOnlySpan<char>): .NET's method of the same name that takes a string there, which does the same with its text.
        private IMethodSymbol OfText(IMethodSymbol m, IInvocationOperation? operation, SyntaxNode node)
        {
            static bool Text(ITypeSymbol t) => IsSpan(t) && t.Name == "ReadOnlySpan" && ElementType(t)?.SpecialType == SpecialType.System_Char;
            if (operation is null || !m.Parameters.Any(p => Text(p.Type)) || m.ReducedFrom is not null || m.IsGenericMethod || IsAppCode(m.ContainingType) || WrittenAgain(m.ContainingType) || IsView(m.ContainingType) || MethodTemplate(m, node) is not null) return m;
            // (int.Parse(ReadOnlySpan<char>, NumberStyles = Integer, IFormatProvider? = null) is Parse(string).)
            var given = m.Parameters.Where(p => operation.Arguments.Any(a => a.Parameter?.Ordinal == p.Ordinal && a.ArgumentKind == ArgumentKind.Explicit)).ToList();
            IMethodSymbol? With(IReadOnlyList<IParameterSymbol> ps) => m.ContainingType.GetMembers(m.Name).OfType<IMethodSymbol>().FirstOrDefault(x => x.IsStatic == m.IsStatic && !x.IsGenericMethod && x.DeclaredAccessibility == Accessibility.Public
                && x.Parameters.Length == ps.Count && x.Parameters.Zip(ps, (a, b) => a.RefKind == b.RefKind && (Text(b.Type) ? IsString(a.Type) : SymbolEqualityComparer.Default.Equals(a.Type, b.Type))).All(alike => alike));
            var same = With(given) ?? With(m.Parameters);
            if (same is null) return m;
            foreach (var a in operation.Arguments)
                if (a is { ArgumentKind: ArgumentKind.Explicit, Parameter: { } p } && Text(p.Type) && Written(a) is { } text) _asText.Add(text);
            return same;
        }

        // name.Equals("x", StringComparison.OrdinalIgnoreCase) of a ReadOnlySpan<char>: string's own, of its text.
        private string? TextOfSpans(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            var d = m.ReducedFrom ?? m;
            if (operation is null || d.ContainingType.ToDisplayString() != "System.MemoryExtensions" || d.Parameters.Length != 3 || d.Parameters[2].Type.ToDisplayString() != "System.StringComparison") return null;
            if (operation.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == 2)?.Value.ConstantValue is not { HasValue: true, Value: int how and (4 or 5) }) return Error(inv, "pass StringComparison.Ordinal or OrdinalIgnoreCase, as a constant, or compare strings");
            if (!Comparisons.TryGetValue(d.Name == "CompareTo" ? "string.Compare(string, string, System.StringComparison)" : "string." + d.Name + "(string, System.StringComparison)", out var forms)) return Error(inv, NotInBrowser(m));
            var texts = Enumerable.Range(0, 2).Select(i => ArgumentSyntaxFor(operation, i) is { } e ? "$spanText(" + Expr(e) + ")" : Error(inv, "unsupported argument")).ToList();
            return CallTemplate(how == 5 ? forms.IgnoreCase : forms.Ordinal, d.Name == "CompareTo" ? null : texts[0], d.Name == "CompareTo" ? texts : texts.Skip(1).ToList(), inv);
        }

        private string ExprCore(ExpressionSyntax e, bool statement)
        {
            _ct.ThrowIfCancellationRequested();
            // order.Id = 5; for a data type's long, date... (see UnusedValue), as a statement: nothing uses the assignment's value.
            if (statement && e is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression or (int)SyntaxKind.CoalesceAssignmentExpression } kept
                && _model.GetSymbolInfo(kept.Left, _ct).Symbol is IPropertySymbol { IsStatic: false } own && IsDto(own.ContainingType) && UnusedValue(own.Type, kept.Right) is { } unused)
                return Target(kept.Left) + " " + kept.OperatorToken.Text + " " + unused;
            var info = _model.GetTypeInfo(e, _ct);
            if (info.Type is { } type && e is not (LambdaExpressionSyntax or StackAllocArrayCreationExpressionSyntax or ImplicitStackAllocArrayCreationExpressionSyntax) && !_nullTested.Contains(e)) CheckType(type, e, null);

            // An implicit conversion the app's code defines (implicit operator) is .NET code too.
            // (What it converts is e itself, translated with the conversion set aside.)
            if (_operand == e) _operand = null; // (once: the same expression may be written again, converted)
            else if (OwnConverted(e) is { } conversion)
            {
                _operand = e;
                var operand = ExprCore(e, false);
                // (A struct is given to it as to any method: a copy, unless nothing can change it.)
                if (info.Type is { IsReadOnly: false } && IsStructDto(info.Type) && !Fresh(e)) operand = Copy(info.Type, operand);
                return OwnConversion(conversion, operand, info.Type, info.ConvertedType, e);
            }

            // Constants (literals, const fields and locals, enum members, nameof...) are written as their value.
            if (e is not InterpolatedStringExpressionSyntax && _model.GetConstantValue(e, _ct) is { HasValue: true } constant)
                return Literal(constant.Value, e);

            // Where C# checks (checked(...), <CheckForOverflowUnderflow>), an integer that overflows throws; elsewhere it wraps.
            var over = _over;
            _over = e is BinaryExpressionSyntax or AssignmentExpressionSyntax or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax or CastExpressionSyntax && _model.GetOperation(e, _ct) is { } counted && (IsChecked(counted) || CheckedEnum(counted));
            try { return Written(e, info, statement); }
            finally { _over = over; }
        }

        private readonly HashSet<ILocalSymbol> _plainRefs = new(SymbolEqualityComparer.Default);

        private bool _over; // the operation being written throws when it overflows

        private string Written(ExpressionSyntax e, TypeInfo info, bool statement)
        {
            switch (e)
            {
                // What's inside ( ), and before !, has the whole's converted type: Expr converts the whole (a char to its
                // code), once.
                // (The app's own conversion too, which Roslyn gives for each of them.)
                case ParenthesizedExpressionSyntax p:
                    return "(" + Inside(p.Expression, false) + ")";
                case LiteralExpressionSyntax l when l.IsKind(SyntaxKind.DefaultLiteralExpression):
                    return Default(info.ConvertedType, e);
                case DefaultExpressionSyntax:
                    return Default(info.Type, e);
                case GenericNameSyntax named when _model.GetSymbolInfo(named, _ct).Symbol is IMethodSymbol group:
                    return MethodGroup(group, named);
                case IdentifierNameSyntax id:
                    return Identifier(id);
                case { RawKind: FieldExpression }:
                    return FieldKeyword(e);
                case MemberAccessExpressionSyntax ma:
                    return Member(ma, ma.Expression, write: false);
                case MemberBindingExpressionSyntax mb:
                    return Member(mb, null, write: false);
                case ElementBindingExpressionSyntax eb:
                    if (eb.ArgumentList.Arguments.Count == 1 && _bindingType is { } bound && _binding is { } held)
                    {
                        var at = UnwrapParens(eb.ArgumentList.Arguments[0].Expression);
                        if (at is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.IndexExpression } or RangeExpressionSyntax) { _guard = true; return FromEnd(eb, at, Underlying(bound), false, held); }
                        if (IsDictionary(bound))
                        {
                            if (UnreadDictionary(bound) is { } unread) return Error(eb, unread);
                            _guard = true;
                            return held + ".get(" + Expr(at) + ")";
                        }
                    }
                    if (_binding is { } mine && _model.GetSymbolInfo(eb, _ct).Symbol is IPropertySymbol { IsIndexer: true, GetMethod: { } reads } indexed && IsAppCode(indexed.ContainingType) && !indexed.ContainingType.IsValueType
                        && _model.GetOperation(eb, _ct) is IPropertyReferenceOperation asked)
                    {
                        _guard = true;
                        var given = Arguments(asked.Arguments, eb.ArgumentList);
                        if (OwnCall(reads, mine, given, eb) is { } read) return ByReference(indexed) ? "(" + read + ")?.v" : read;
                        return OwnMethod(reads, eb) is { } get ? get + "(" + string.Join(", ", new[] { mine }.Concat(given)) + ")" : "undefined";
                    }
                    if (eb.ArgumentList.Arguments.Count != 1 || _bindingType is null || !IsListLike(_bindingType))
                        return Error(eb, "?[ ] works on strings, arrays, lists and dictionaries, with one index; test the others for null first");
                    _guard = true; // a?[i] is $at(a, i): checked, inside the guard
                    return "$at(" + _binding + ", " + Expr(eb.ArgumentList.Arguments[0].Expression) + RangeKind(Underlying(_bindingType)!) + ")";
                case InvocationExpressionSyntax inv:
                    return Refers(inv) ? Invocation(inv) + ".v" : Kept(inv);
                case ConditionalExpressionSyntax either when Refers(either):
                    return RefArgument(either, either) + ".v";
                case ElementAccessExpressionSyntax ea:
                    return ElementAccess(ea);
                case ConditionalAccessExpressionSyntax ca:
                    return ConditionalAccess(ca);
                case BinaryExpressionSyntax b:
                    return Binary(b);
                case AssignmentExpressionSyntax a:
                    return Assignment(a);
                case PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.IndexExpression } last:
                    return "$index(" + Expr(last.Operand) + ", true)";
                case PrefixUnaryExpressionSyntax u:
                    return Prefix(u);
                case PostfixUnaryExpressionSyntax u:
                    if (u.IsKind(SyntaxKind.SuppressNullableWarningExpression)) return Inside(u.Operand, false);
                    return Step(u, u.Operand, u.IsKind(SyntaxKind.PostIncrementExpression), postfix: !statement);
                case ConditionalExpressionSyntax c:
                    return Wrap(Condition(c.Condition)) + " ? " + Wrap(Expr(c.WhenTrue)) + " : " + Wrap(Expr(c.WhenFalse));
                case AwaitExpressionSyntax aw:
                    return Await(aw);
                case InterpolatedStringExpressionSyntax s:
                    return Interpolated(s);
                case CastExpressionSyntax c:
                    return Cast(c);
                case IsPatternExpressionSyntax ip:
                    return Pattern(ip.Expression, ip.Pattern);
                case BaseObjectCreationExpressionSyntax oc:
                    return Create(oc);
                case AnonymousObjectCreationExpressionSyntax ao:
                    return Anonymous(ao);
                case ArrayCreationExpressionSyntax ac:
                    return NewArray(ac);
                case ImplicitArrayCreationExpressionSyntax ia when info.Type is IArrayTypeSymbol { Rank: > 1 } grid:
                    return Grid(ia.Initializer, grid);
                case ImplicitArrayCreationExpressionSyntax ia:
                    return "[" + string.Join(", ", ia.Initializer.Expressions.Select(x => Value(x))) + "]";
                case StackAllocArrayCreationExpressionSyntax or ImplicitStackAllocArrayCreationExpressionSyntax when !IsSpan(info.ConvertedType) && !IsSpan(info.Type):
                    return Error(e, "pointers aren't supported; keep it as a Span<T>");
                case LiteralExpressionSyntax l when l.IsKind(SyntaxKind.Utf8StringLiteralExpression): // "..."u8
                    return "[" + string.Join(", ", System.Text.Encoding.UTF8.GetBytes(l.Token.ValueText)) + "]";
                case ImplicitStackAllocArrayCreationExpressionSyntax st:
                    return "[" + string.Join(", ", st.Initializer.Expressions.Select(x => Value(x))) + "]";
                case StackAllocArrayCreationExpressionSyntax { Initializer: { } filled }:
                    return "[" + string.Join(", ", filled.Expressions.Select(x => Value(x))) + "]";
                case StackAllocArrayCreationExpressionSyntax { Type: ArrayTypeSyntax stack }:
                    return "$newArray(" + Size(stack.RankSpecifiers[0].Sizes[0]) + ", () => (" + Default(_model.GetTypeInfo(stack.ElementType, _ct).Type, e) + "))";
                case InitializerExpressionSyntax init when init.IsKind(SyntaxKind.ArrayInitializerExpression) && init.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax grids } } && _model.GetTypeInfo(grids.Type, _ct).Type is IArrayTypeSymbol { Rank: > 1 } grid:
                    return Grid(init, grid);
                case InitializerExpressionSyntax init when init.IsKind(SyntaxKind.ArrayInitializerExpression):
                    return "[" + string.Join(", ", init.Expressions.Select(x => Value(x))) + "]";
                case CollectionExpressionSyntax ce:
                    return Collection(ce, info.ConvertedType);
                case LambdaExpressionSyntax lambda:
                    return Lambda(lambda);
                case ThrowExpressionSyntax t:
                    return "$throw(" + Expr(t.Expression) + ")"; // not an arrow function: the value may await
                case WithExpressionSyntax we:
                    return With(we);
                case SwitchExpressionSyntax se:
                    return SwitchExpression(se);
                case CheckedExpressionSyntax ch: // (what's in it knows: see IsChecked)
                    return Inside(ch.Expression, statement);
                case ThisExpressionSyntax or BaseExpressionSyntax:
                    return _self ?? Error(e, "'this' and 'base' don't exist in a static class");
                case TupleExpressionSyntax tuple:
                    return Tuple(tuple);
                case AnonymousMethodExpressionSyntax method:
                    return Lambda(method);
                case TypeOfExpressionSyntax:
                    return Error(e, "a Type is no value in the browser; compare it (x.GetType() == typeof(T)) or use its name: typeof(T).Name");
                case DeclarationExpressionSyntax:
                    return Error(e, "out variables are supported in int.TryParse and double.TryParse only");
                case RangeExpressionSyntax span:
                    return "{ Start: " + Place(span.LeftOperand, "0") + ", End: " + Place(span.RightOperand, "~0") + " }";

                case QueryExpressionSyntax q:
                    return Query(q);
                case RefExpressionSyntax:
                    return Error(e, "a ref can't be used here; keep it in a ref local: ref var x = ref ...");
                default:
                    return Error(e, "this expression isn't supported in a [ClientOnly] method");
            }
        }

        private string Inside(ExpressionSyntax e, bool statement)
        {
            _operand = e;
            return ExprCore(e, statement);
        }

        // The operator a node calls. (Of a ?? b, x = y or x++ whose value is converted by the app's code, Roslyn gives that conversion.)
        private ISymbol? OperatorOf(SyntaxNode node) => _model.GetSymbolInfo(node, _ct).Symbol is var symbol && symbol is IMethodSymbol { MethodKind: MethodKind.Conversion } ? null
            // (a + b of a T : INumber<T>, or of an interface of the app's with operators: that of the type T stands for.)
            : symbol is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator } op ? OfInterface(op) : symbol;

        // An operator or a conversion an interface has: that of the type T stands for.
        private IMethodSymbol OfInterface(IMethodSymbol op)
        {
            if (op.ContainingType.TypeKind != TypeKind.Interface || !op.IsAbstract && !op.IsVirtual
                || op.Parameters.Select(p => p.Type).Append(op.ReturnType).Select(Underlying).OfType<ITypeParameterSymbol>().FirstOrDefault() is not { } self || Closed(self) is not INamedTypeSymbol given) return op;
            // (A number's, before its operators are part of the compilation: the interface's, which asks for them. See UserOperator.)
            if (OfNumber(op, given) is { } number) return number;
            if (IsNumeric(given) || IsWide(given) || given.SpecialType == SpecialType.System_Char) return op;
            var own = given.FindImplementationForInterfaceMember(AsClosed(op)) as IMethodSymbol;
            // checked(a + b) of a type with no checked + of its own: .NET's interfaces give it the other one.
            if (own is null or { ContainingType.TypeKind: TypeKind.Interface } && !IsAppCode(op.ContainingType) && op.Name.StartsWith("op_Checked", StringComparison.Ordinal)
                && op.ContainingType.GetMembers("op_" + op.Name.Substring("op_Checked".Length)).OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == op.Parameters.Length) is { } plain)
                return given.FindImplementationForInterfaceMember(AsClosed(plain)) as IMethodSymbol ?? op;
            return own ?? op;
        }

        // ---------------------------------------------------------------- struct copies

        // An expression where C# copies its value (assigned, passed, returned, stored in a list...). A struct is a
        // JavaScript object, shared by reference: one read from a variable, a property or an element is copied here, so
        // changing the copy leaves the original alone, as in .NET. Receivers (points[0].X = 5) aren't values: they stay.
        private string Value(ExpressionSyntax e)
        {
            if (e is RefExpressionSyntax refers) // return ref a[i]
                return _model.GetSymbolInfo(Root(refers.Expression), _ct).Symbol is IParameterSymbol { RefKind: not (RefKind.None or RefKind.Ref or RefKind.Out) } given && (given.Type.IsValueType || UnwrapParens(refers.Expression) is IdentifierNameSyntax) ? Error(refers.Expression, "an 'in' parameter is the caller's value here, not its variable: take it by ref to return a reference to it")
                    : RefArgument(refers.Expression, refers);
            var code = Expr(e);
            var info = _model.GetTypeInfo(e, _ct);
            var type = info.Type ?? info.ConvertedType; // (c ? point : null, given to a Point?, has no type of its own)
            // A value given to a browser API (JsObject.Call, Set...) that may hold a query, there or in its properties or items,
            // gets them as arrays, as a library expects ($qJs).
            if (type is not null && ToBrowser(e) && !JsonBody(e) && HoldsTicks(type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default)))
                return "$qJs(" + TicksText(type, new Dictionary<string, string>(StringComparer.Ordinal), e) + "(" + code + "))";
            // (A JSON body is written by its type, see JsonWrite, its queries too.)
            if (JsonBody(e)) return code;
            if (type is not null && ToBrowser(e) && (MayHoldQuery(type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default)) || !JsonBody(e) && HoldsOwn(type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default)))) return "$qJs(" + code + ")";
            // (What the app's conversion gave is a value of its own; a tuple converted element by element is of the new type.)
            if (OwnConverted(e) is not null || code.StartsWith("(($s) => $qLazy(", StringComparison.Ordinal) || code.Contains(", \"$end") && info.ConvertedType is { } seen && Closed(seen).IsReferenceType && Closed(info.Type ?? info.ConvertedType) is INamedTypeSymbol { TypeKind: TypeKind.Struct } ends && Keeps(ends)) return code; // (a copy already: see Ending)
            if (IsTuple(info.ConvertedType)) type = info.ConvertedType;
            return IsStructDto(type) && !Fresh(e) ? Copy(type!, code) : code;
        }

        // The implicit conversion of the app's code that C# converts e by, once it has a value; null when none does.
        private IMethodSymbol? OwnConverted(ExpressionSyntax e) =>
            _model.GetConversion(e, _ct) is { IsUserDefined: true, MethodSymbol: { } conversion } && IsAppCode(conversion.ContainingType) ? conversion : null;

        // What Http.PostJson sends, which JsonWrite writes (exactly).
        private bool JsonBody(ExpressionSyntax e) => e.Parent?.Parent?.Parent is InvocationExpressionSyntax call
            && _model.GetSymbolInfo(call, _ct).Symbol is IMethodSymbol { Name: "PostJson" } m && m.ContainingType.ToDisplayString() == "Blazor.AutoGen.Browser.Http";

        // Whether a value of this type is or holds what the script keeps in a form of its own: a long (BigInt), a decimal, a
        // dictionary or a set. Given to a library they become numbers, objects and arrays ($qJs); coming back, they are made again.
        private bool HoldsOwn(ITypeSymbol type, HashSet<ITypeSymbol> seen)
        {
            var t = Underlying(type);
            if (t is null || IsString(t) || IsBrowserType(t) || IsDelegate(t) || !seen.Add(t)) return false;
            if (IsWide(t) || IsTime(t) || IsHash(t) || IsDictionary(t) || IsDeque(t) || IsBuilder(t)) return true;
            if (IsTuple(t)) return Elements(t).Any(f => HoldsOwn(f.Type, seen));
            if (ElementType(t) is { } item) return HoldsOwn(item, seen);
            return t is INamedTypeSymbol n && (n.IsAnonymousType || IsDto(n)) && Members(n).Any(p => HoldsOwn(p.Type, seen));
        }

        // Whether a value is or holds a DateOnly, a TimeOnly or a TimeSpan, which the script keeps as numbers: a library gets their
        // JSON's text, by their type.
        private bool HoldsTicks(ITypeSymbol type, HashSet<ITypeSymbol> seen)
        {
            var t = Underlying(type);
            if (t is null || IsString(t) || IsBrowserType(t) || IsDelegate(t) || !seen.Add(t)) return false;
            if (IsTime(t)) return TimeOf(t) is not (Time.DateTime or Time.Offset);
            if (IsTuple(t)) return Elements(t).Any(f => HoldsTicks(f.Type, seen));
            if (IsDictionary(t) && t is INamedTypeSymbol { TypeArguments.Length: 2 } d) return d.TypeArguments.Any(a => HoldsTicks(a, seen));
            if (ElementType(t) is { } item) return HoldsTicks(item, seen);
            return t is INamedTypeSymbol n && (n.IsAnonymousType || IsDto(n)) && Members(n).Any(p => HoldsTicks(p.Type, seen));
        }

        private string TicksText(ITypeSymbol type, Dictionary<string, string> making, SyntaxNode node)
        {
            var t = Underlying(type)!;
            bool Holds(ITypeSymbol x) => HoldsTicks(x, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default));
            if (!Holds(t)) return "($v => $v)";
            if (IsTime(t)) return JsonWrite(t, node) ?? "($v => $v)";
            if (IsDictionary(t) && t is INamedTypeSymbol { TypeArguments.Length: 2 } d)
                return "($v => { if ($v == null) return $v; const $o = {}; for (const $p of $v) $o[" + TicksText(d.TypeArguments[0], making, node) + "($p.key)] = " + TicksText(d.TypeArguments[1], making, node) + "($p.value); return $o; })";
            if (!IsTuple(t) && ElementType(t) is { } item) return "($v => $v == null ? $v : [...$v].map(" + TicksText(item, making, node) + "))";
            var id = TypeId(t);
            if (making.TryGetValue(id, out var known)) return known;
            var name = making[id] = "$j" + making.Count;
            var members = IsTuple(t) ? Elements(t).Select(f => (f.Type, Key: ItemName(f), Read: "." + ItemName(f)))
                : Members((INamedTypeSymbol)t).Where(IsData).Select(p => (p.Type, Key: PropertyKey(p), Read: Access(p)));
            var written = members.Where(m => Holds(m.Type)).Select(m => m.Key + ": " + TicksText(m.Type, making, node) + "($v" + m.Read + ")").ToList();
            making.Remove(id);
            return "(function " + name + "($v) { return $v == null ? $v : { ...$v, " + string.Join(", ", written) + " }; })";
        }

        // What a browser type's member gives (code), as the script holds a value of its type.
        private string FromBrowser(string code, IMethodSymbol m, SyntaxNode node)
        {
            if (!IsBrowserType(m.ContainingType) && (Attribute(m.OriginalDefinition, TemplateAttributeName) is null || WrittenAgain(m.ContainingType)) || JsonRead(m) is not null || m.ReturnsVoid) return code;
            var task = IsTask(m.ReturnType);
            var type = task ? (m.ReturnType as INamedTypeSymbol)?.TypeArguments.FirstOrDefault() : m.ReturnType;
            if (type is null || !HoldsOwn(type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default)) || JsonShape(type, node) is not { } shape) return code;
            return task ? "$json(" + code + ", " + shape + ")" : "(" + shape + ")(" + code + ", \"$\")";
        }

        // Whether a value of this type may be or hold a LINQ query: a sequence that isn't a list or an array, something held
        // as object or an interface, or a data type, array or list with one of those inside.
        private bool MayHoldQuery(ITypeSymbol type, HashSet<ITypeSymbol> seen)
        {
            var t = Underlying(type);
            if (t is null || t.SpecialType == SpecialType.System_String || IsBrowserType(t) || IsDelegate(t) || !seen.Add(t)) return false;
            if (Untyped(t)) return true;
            if (t is IArrayTypeSymbol || IsListLike(t)) return ElementType(t) is { } item && MayHoldQuery(item, seen);
            if (t.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T
                || t.AllInterfaces.Any(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T) && !IsDictionary(t)) return true;
            return t is INamedTypeSymbol n && (n.IsAnonymousType || IsDto(n)) && Members(n).Any(p => MayHoldQuery(p.Type, seen));
        }

        // A value nothing else holds yet: made here, or returned by a call (which copies what it returns). Not an await: a
        // task gives the same result to every await of it.
        private bool Fresh(ExpressionSyntax e)
        {
            while (e is ParenthesizedExpressionSyntax p) e = p.Expression;
            if (Refers(e)) return false;
            return e is BaseObjectCreationExpressionSyntax or DefaultExpressionSyntax or WithExpressionSyntax or InvocationExpressionSyntax
                or LiteralExpressionSyntax or TupleExpressionSyntax;
        }

        private static bool IsStringEmpty(IFieldSymbol f) => f is { Name: "Empty", ContainingType.SpecialType: SpecialType.System_String };

        private bool IsStructDto(ITypeSymbol? t) => t is ITypeParameterSymbol or INamedTypeSymbol { TypeArguments.Length: 1, OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } && Closed(t) is var closed && !SymbolEqualityComparer.Default.Equals(closed, t) ? IsStructDto(closed) : IsTuple(t) || Underlying(t) is INamedTypeSymbol { TypeKind: TypeKind.Struct } n && IsDto(n);

        // What a computed property is read of: a null throws, also where the getter doesn't read it (Kind => "circle").
        private string Present(IPropertySymbol p, string self) =>
            p.IsStatic || p.ContainingType.IsValueType || self == _self || self == _binding || self == "$this" || self == "this" || ReadsItself(p) ? self : "$self(" + self + ")";

        // Whether the first thing a getter does is to read a property or field of its object.
        private bool ReadsItself(IPropertySymbol p)
        {
            if (Source(p).Select(r => r.GetSyntax(_ct)).OfType<PropertyDeclarationSyntax>().FirstOrDefault() is not { } d) return false;
            var get = d.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
            SyntaxNode? body = d.ExpressionBody?.Expression ?? get?.ExpressionBody?.Expression ?? (get?.Body?.Statements.FirstOrDefault() as ReturnStatementSyntax)?.Expression;
            while (true)
                switch (body)
                {
                    case BinaryExpressionSyntax b: body = b.Left; break;
                    case ParenthesizedExpressionSyntax q: body = q.Expression; break;
                    case ConditionalExpressionSyntax c: body = c.Condition; break;
                    case MemberAccessExpressionSyntax m when Model(m.SyntaxTree).GetSymbolInfo(m, _ct).Symbol is { IsStatic: false }: body = m.Expression; break;
                    case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax m } i when Model(i.SyntaxTree).GetSymbolInfo(i, _ct).Symbol is IMethodSymbol { IsStatic: false, ReducedFrom: null }: body = m.Expression; break;
                    case IdentifierNameSyntax n:
                        return Model(n.SyntaxTree).GetSymbolInfo(n, _ct).Symbol is IPropertySymbol { IsStatic: false } or IFieldSymbol { IsStatic: false };
                    default: return false;
                }
        }

        private string CopyBound(ITypeSymbol type, string self)
        {
            if (self[0] != Binding) return Copy(type, self);
            _guard = true;
            return Copy(type, self.Substring(1));
        }

        // A copy of a data object, null as it is: its properties, and copies of the structs among them.
        private string Copy(ITypeSymbol type, string code, bool getters = false)
        {
            type = Closed(type); // (the T of a generic type)
            if (IsTuple(type))
            {
                var structs = Elements(type).Where(f => IsStructDto(f.Type)).ToList();
                return structs.Count == 0 ? "$copy(" + code + ")"
                    : "(($s) => $s == null ? $s : { ...$s, " + string.Join(", ", structs.Select(f => ItemName(f) + ": " + Copy(f.Type, "$s." + ItemName(f)))) + " })(" + code + ")";
            }
            var nested = Underlying(type) is INamedTypeSymbol t ? Members(t).Where(p => IsData(p) && IsStructDto(p.Type)).Select(p => (Key: PropertyKey(p), p.Type, Access: Access(p)))
                .Concat(Slots(t).Where(s => IsStructDto(s.Type)).Select(s => (Key: s.Access, s.Type, s.Access))).ToList() : new();
            if (nested.Count == 0) return "$copy(" + code + ")";
            // (getters: what's computed stays so, which the spread would write as its value.)
            return "(($s) => $s == null ? $s : " + (getters ? "Object.assign($clone($s), { " : "{ ...$s, ") + string.Join(", ", nested.Select(p => p.Key + ": " + Copy(p.Type, "$s" + p.Access))) + (getters ? " })" : " }") + ")(" + code + ")";
        }

        // new Dictionary<TKey, TValue>(...) and new HashSet<T>(...): with StringComparer.Ordinal or OrdinalIgnoreCase or none,
        // from a collection, with a capacity, and their initializers ({ k, v }, [k] = v, items), in the order written.
        private string NewHash(INamedTypeSymbol type, IMethodSymbol? ctor, IObjectCreationOperation? operation, BaseObjectCreationExpressionSyntax oc)
        {
            type = (INamedTypeSymbol)Closed(type);
            var set = type.TypeArguments.Length == 1;
            var key = type.TypeArguments[0];
            // (A comparer of the app's: its own code finds the keys.)
            var given = (operation?.Arguments ?? ImmutableArray<IArgumentOperation>.Empty).Where(a => a.Parameter?.Type.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IEqualityComparer<T>")
                .Select(a => Written(a) is { } by && !IsNullLiteral(by) && !(_model.GetSymbolInfo(by, _ct).Symbol is IPropertySymbol { Name: "Ordinal" or "OrdinalIgnoreCase" }) ? Comparer(by, a.Parameter!.Type) : null).FirstOrDefault(x => x is not null);
            if (given is null && ByValue(key) is { } byValue) return Error(oc, byValue);
            if (!set && KeyEnum(key) is { } keyEnum) return Error(oc, keyEnum);
            var ci = given ?? EqualityKey(key) ?? "false";
            string? source = null, capacity = null;
            foreach (var a in operation?.Arguments ?? ImmutableArray<IArgumentOperation>.Empty)
            {
                if (a.Parameter is not { } p || Written(a) is not { } e) continue;
                if (p.Type.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IEqualityComparer<T>")
                {
                    if (IsNullLiteral(e)) continue;
                    if (given is not null) { ci = given; continue; }
                    var property = _model.GetSymbolInfo(e, _ct).Symbol is IPropertySymbol prop ? prop.ContainingType.ToDisplayString() + "." + prop.Name : null;
                    if (property == "System.StringComparer.OrdinalIgnoreCase") ci = "$ci";
                    else if (property != "System.StringComparer.Ordinal") return Error(e, "only StringComparer.Ordinal and StringComparer.OrdinalIgnoreCase can be passed here: another comparer is .NET code");
                }
                else if (p.Type.SpecialType == SpecialType.System_Int32) capacity = Expr(e);
                else source = "(" + Value(e) + "), " + Str(p.Name);
            }
            var made = "new $Hash(" + ci + ", " + (set ? "1" : "0") + ", " + (KeyText(key) ?? "undefined") + (capacity is null ? ")" : ", $hashCap(" + capacity + "))");
            if (source is not null) made = (set ? "$setFill(" : "$hashFill(") + made + ", " + source + ")";
            var adds = new List<string>();
            foreach (var x in oc.Initializer?.Expressions ?? default)
            {
                if (HashAdd("$h", x, set) is { } add) adds.Add(add);
                else adds.Add(Error(x, "this initializer isn't supported; write { key, value }, [key] = value, or the set's items"));
            }
            if (oc.Initializer is { } init && HasAwait(init)) return Error(init, "assign the awaited values to locals first: an initializer here can't await");
            return adds.Count == 0 ? made : "(($h) => (" + string.Join(", ", adds) + ", $h))(" + made + ")";
        }

        // How a dictionary's messages write a key, when not as $text does.
        private string? KeyText(ITypeSymbol k) => IsString(k) || IsBool(k) || IsChar(k) || Underlying(k)?.SpecialType == SpecialType.System_Double ? null : TextOf(k).Write;

        // A [Flags] enum's value as .NET writes it ("A, B"), from its members' names and values, largest first (see $flags);
        // null for one with two members of one value, whose name .NET picks its own way.
        private static string? FlagsText(INamedTypeSymbol e)
        {
            var members = e.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue)
                .Select(f => (f.Name, Value: Convert.ToDecimal(f.ConstantValue, CultureInfo.InvariantCulture))).OrderBy(m => m.Value).ToList();
            var suffix = IsWide(e) || IsWide(e.EnumUnderlyingType) ? "n" : "";
            if (!e.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute") || members.GroupBy(m => m.Value).Any(g => g.Count() > 1)
                || members.Any(m => m.Value < 0)) return null;
            return "($v => $v == null ? \"\" : $flags($v, [" + string.Join(", ", members.Select(m => Str(m.Name))) + "], [" + string.Join(", ", members.Select(m => m.Value.ToString(CultureInfo.InvariantCulture) + suffix)) + "]))";
        }

        // Why a dictionary's keys of this type can't be written in its messages as .NET writes them; null when they can.
        private string? KeyEnum(ITypeSymbol k) => TextOf(k).Why is { } why ? why + " (a dictionary's messages show its keys)" : null;

        // A list's or array's items, each copied when they are structs: what C# copies when it copies a collection.
        private string Items(ITypeSymbol? collection, string code)
        {
            var element = collection switch
            {
                IArrayTypeSymbol a => a.ElementType,
                INamedTypeSymbol { TypeArguments.Length: 1 } n => n.TypeArguments[0],
                _ => null,
            };
            // A string's items are its UTF-16 chars, where JavaScript's iterator yields code points.
            if (IsString(collection) || IsChar(element)) return "$chars(" + code + ")";
            // (An IEnumerable<T> may be a query: spread, not mapped.)
            if (!IsStructDto(element)) return code;
            return (collection is IArrayTypeSymbol || collection is not null && IsListLike(collection) ? Wrap(code) : "[..." + code + "]") + ".map($v => " + Copy(element!, "$v") + ")";
        }

        private static bool IsWritten(ExpressionSyntax e) => e.Parent is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } bang ? IsWritten(bang) : e.Parent is AssignmentExpressionSyntax a && a.Left == e || e.Parent is PostfixUnaryExpressionSyntax or ArgumentSyntax { RefKindKeyword.RawKind: not 0 }
            || e.Parent is PrefixUnaryExpressionSyntax p && p.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression;


        private string Identifier(IdentifierNameSyntax id)
        {
            var symbol = _model.GetSymbolInfo(id, _ct).Symbol;
            switch (symbol)
            {
                case ILocalSymbol local:
                    return LocalName(local) + (local.RefKind != RefKind.None && !_plainRefs.Contains(local) ? ".v" : "");
                case IParameterSymbol parameter:
                    if (CapturedAccess(parameter) is { } kept)
                        return _recording && parameter.Type.IsValueType && !IsNullable(parameter.Type) && !IsWritten(id) ? "(" + kept + " ?? " + Default(parameter.Type, null) + ")" : kept;
                    return (ByRef(parameter) ? Name(parameter.Name) + ".v" : Name(parameter.Name));
                case IRangeVariableSymbol range:
                    return Name(range.Name);
                case IMethodSymbol method:
                    return MethodGroup(method, id);
                case IPropertySymbol:
                    return Member(id, null, write: false);
                case IFieldSymbol f when IsStringEmpty(f):
                    return "\"\"";
                case IFieldSymbol { IsStatic: true } f when Constants.TryGetValue(f.ContainingType.ToDisplayString() + "." + f.Name, out var constant):
                    return constant;
                case IFieldSymbol f when IsOwnField(f):
                    return Field(f, _self, write: false, id);
                case IFieldSymbol { IsStatic: true } f when IsAppCode(f.ContainingType):
                    return StaticField(f, id);
                case IFieldSymbol f:
                    return Error(id, $"field '{f.Name}' has no JavaScript equivalent");
                case IEventSymbol e:
                    return EventPlace(e, _self, id);
                default:
                    return Error(id, $"'{id.Identifier.ValueText}' is unknown here");
            }
        }

        // Why a method can't be called from the browser: the server's, the app's own .NET code, or a framework member.
        // What to write for a method of .NET's people often reach for, that isn't here.
        private const string OwnHttp = "write Http.GetJson<T>(url) and the like, or take a [Remote] interface as a parameter";
        private const string OneHash = "write HashCode.Combine(a, b, ...)";
        private const string OptionsInCall = " as a value of its own: write the options in the call to JsonSerializer, or keep them in a static readonly field";
        private const string OneTimer = "write a loop with a PeriodicTimer, or Window.SetInterval; to wait until typing stops, cancel the last CancellationTokenSource and await Task.Delay(300, token)";
        private const string OneCulture = "a browser has CultureInfo.InvariantCulture and CultureInfo.CurrentCulture (its own language), and no others";

        private static string? Instead(IMethodSymbol m) => (m.ContainingType.OriginalDefinition.ToDisplayString() + "." + m.Name) switch
        {
            "System.IFormattable.ToString" when false => "ask for the types the value may be: o switch { double d => d.ToString(\"N2\"), DateTime t => t.ToString(\"d\"), _ => o.ToString() }",
            "System.TimeZoneInfo.ConvertTimeFromUtc" or "System.TimeZoneInfo.ConvertTime" or "System.TimeZoneInfo.ConvertTimeToUtc" or "System.TimeZoneInfo.FindSystemTimeZoneById" => "the browser's own time zone is there with ToLocalTime() and ToUniversalTime(), and a known difference with DateTimeOffset.ToOffset",
            "System.Threading.CancellationTokenSource.CancelAsync" => "write Cancel()",
            "System.Convert.ToDateTime" => "write DateTime.ParseExact(text, format, CultureInfo.InvariantCulture)",
            "System.IComparable.CompareTo" => "it doesn't say in JavaScript which type it is; compare values of their own types (for a choice of columns: a function for each, that orders the items)",
            "System.Delegate.Combine" or "System.Delegate.Remove" => "write a += b, or a -= b",
            "System.DateOnly.TryFormat" or "System.TimeOnly.TryFormat" => "write ToString(format)",
            "System.IO.Path.Combine" => "write folder + \"/\" + file",
            "System.Web.HttpUtility.HtmlEncode" or "System.Web.HttpUtility.HtmlAttributeEncode" => "write System.Net.WebUtility.HtmlEncode(text)",
            "System.Web.HttpUtility.UrlEncode" => "write Uri.EscapeDataString(text), or System.Net.WebUtility.UrlEncode(text)",
            "System.Net.WebUtility.UrlDecode" or "System.Web.HttpUtility.UrlDecode" => "write Uri.UnescapeDataString(text.Replace('+', ' '))",
            "System.Net.WebUtility.HtmlDecode" => "decode it on the server, before it's sent",
            "System.Collections.Generic.CollectionExtensions.GetValueOrDefault" => "write d.TryGetValue(key, out var value) ? value : other",
            "System.ComponentModel.DataAnnotations.Validator.TryValidateObject" or "System.ComponentModel.DataAnnotations.Validator.ValidateObject" => "attributes are read by reflection, which isn't in the browser; write the checks in a method",
            "object.MemberwiseClone" => "copy the properties into a new object, or make the type a record and write x with { }",
            "System.Globalization.CultureInfo.GetCultureInfo" or "System.Globalization.CultureInfo.CreateSpecificCulture" => OneCulture,
            "System.Guid.CreateVersion7" => "write Guid.NewGuid()",
            "System.Threading.Tasks.Task.WhenEach" => "write a loop with Task.WhenAny, taking each finished task out of a list",
            "System.Linq.Enumerable.TryGetNonEnumeratedCount" => "write Count()",
            "System.ObjectDisposedException.ThrowIf" => "write if (disposed) throw new ObjectDisposedException(name)",
            "System.BitConverter.ToString" => "write BitConverter.ToString(bytes[start..end])",
            "System.Convert.ToHexString" or "System.Convert.ToHexStringLower" or "System.Convert.ToBase64String" => "give it the bytes themselves: bytes[start..end]",
            "System.Collections.Generic.CollectionExtensions.AsReadOnly" => "write new ReadOnlyDictionary<TKey, TValue>(dictionary), or give it as an IReadOnlyDictionary<TKey, TValue>",
            "object.GetType" or "System.Exception.GetType" => "of a type, x.GetType().Name works, and 'is' tests which it is",
            "System.Text.Json.JsonDocument.Parse" or "System.Text.Json.Nodes.JsonNode.Parse" => "write a class with the properties you read, and JsonSerializer.Deserialize<T>(text)",
            "System.Collections.Generic.HashSet<T>.TryGetValue" => "a SortedSet<T> has it",
            "string.GetHashCode" => "write StringComparer.OrdinalIgnoreCase.GetHashCode(text), or text.GetHashCode()",
            "System.HashCode.Add" or "System.HashCode.ToHashCode" => OneHash,
            "System.Array.GetValue" => "with one index it works; for more, keep the array as its own type",
            _ when m.ContainingType.ToDisplayString() is "System.Net.Http.HttpClient" or "System.Net.Http.Json.HttpClientJsonExtensions" => OwnHttp,
            _ when m.ContainingType.ToDisplayString() is "Microsoft.JSInterop.IJSRuntime" or "Microsoft.JSInterop.JSRuntimeExtensions" => "this method is JavaScript already: call the browser's functions with Window, Dom and JsObject",
            "Microsoft.AspNetCore.Components.NavigationManager.NavigateTo" => "write Window.Location = url",
            "System.Threading.Thread.Sleep" => "it would stop the page; await Task.Delay(...)",
            "System.Exception.ToString" => "it has .NET's stack trace; write its Message (and GetType().Name)",
            "System.Threading.Tasks.TaskAsyncEnumerableExtensions.WithCancellation" => "give the token to the method that makes the stream, as an argument",
            _ => null,
        };

        private static string NotInBrowser(IMethodSymbol m)
        {
            var name = $"'{m.ContainingType.ToDisplayString()}.{m.Name}'";
            if (m is { ContainingType.TypeKind: TypeKind.Interface, IsStatic: true }) return name + " is a static member of an interface, which isn't supported here; put it in a static class";
            if (IsRemote(m))
                return name + " runs on the server: from the browser, call it through its [Remote] interface, which a [ClientOnly] method can take as a parameter";
            if (m.ContainingType.Name.Length == 0 && m.DeclaringSyntaxReferences.Length > 0) return name + " is in an extension block, whose methods and readable properties are translated, but not this use of it; write a method with a 'this' parameter";
            if (IsAppCode(m.ContainingType) && m.ContainingType.IsFileLocal) return name + " " + FileLocal;
            if (IsAppCode(m.ContainingType))
                return name + (m.ContainingType.TypeKind == TypeKind.Interface ? " is an interface's: write what it does in a class of this project"
                    : " " + Elsewhere + ", which didn't record its code for the browser (it has no Blazor.AutoGen, an older one, or BlazorAutoGenRecordClientData or BlazorAutoGenEnabled turned off); write what it does in a class of this project");
            if (Instead(m) is { } instead) return name + " has no JavaScript equivalent: " + instead;
            // (Those of the numbers and Math that depend on their types are in Culture and MethodTemplate, not in Builtins.)
            var other = m.Name switch
            {
                "Parse" or "TryParse" => m.ContainingType.SpecialType is SpecialType.System_Int32 or SpecialType.System_Double,
                "ToString" => IsNumeric(m.ContainingType),
                "Round" or "Clamp" or "Abs" or "Sign" => m.ContainingType.ToDisplayString() == "System.Math",
                _ => false,
            };
            return name + (other || Builtins.Keys.Concat(Simple.Keys).Any(k => k.StartsWith(TypeKey(m.ContainingType.OriginalDefinition) + "." + m.Name + "(", StringComparison.Ordinal))
                ? " has no JavaScript equivalent with these parameters (another form of it does)" : " has no JavaScript equivalent");
        }

        private static bool HasRemote(ISymbol s) => s.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Blazor.AutoGen.RemoteAttribute");

        private static bool IsRemoteInterface(INamedTypeSymbol i) => HasRemote(i) || i.GetMembers().OfType<IMethodSymbol>().Any(HasRemote);

        // A member of a [Remote] interface, or of a class that implements one (the server's implementation).
        private static bool IsRemote(IMethodSymbol m) =>
            HasRemote(m) || m.ContainingType.TypeKind == TypeKind.Interface && IsRemoteInterface(m.ContainingType)
            || m.ContainingType.AllInterfaces.Any(IsRemoteInterface);

        // (An async iterator gives its sequence at once; what's async is its enumeration.)
        private static bool Promises(IMethodSymbol m) => m.IsAsync && m.ReturnType.OriginalDefinition.ToDisplayString() != "System.Collections.Generic.IAsyncEnumerable<T>";

        // A framework type whose code is here, in C# (see ClientFramework): one of the app's, for the translation.
        internal static bool WrittenAgain(INamedTypeSymbol t) =>
            t.OriginalDefinition.DeclaringSyntaxReferences is { Length: > 0 } code && ClientSources.ProjectOf(code[0].SyntaxTree) == ClientFramework.Project;

        internal static bool IsAppCode(INamedTypeSymbol t)
        {
            var ns = t.ContainingNamespace?.ToDisplayString() ?? "";
            return !(ns == "System" || ns.StartsWith("System.", StringComparison.Ordinal) || ns == "Microsoft" || ns.StartsWith("Microsoft.", StringComparison.Ordinal)) || WrittenAgain(t);
        }

        // An operator or conversion a type defines in C# (operator +, implicit operator...) is a .NET method: JavaScript's
        // operator would do something else. Null (go on) for a built-in operator.
        private string? UserOperator(SyntaxNode node, ISymbol? symbol) =>
            // (A time's own operators are translated, see TimeOperator; two Guids are equal as their texts are.)
            symbol is IMethodSymbol m && (m.MethodKind is MethodKind.UserDefinedOperator or MethodKind.Conversion || IsExplicitOperator(m)) && !IsTime(m.ContainingType)
            && !(m.ContainingType.ToDisplayString() == "System.Guid" && m.Name is "op_Equality" or "op_Inequality")
                ? Error(node, $"'{m.ContainingType.ToDisplayString()}' defines this {(m.MethodKind == MethodKind.Conversion ? "conversion" : "operator")} in .NET code, which isn't in the browser; " + (m.ContainingType.ToDisplayString() == "System.Type" ? "test what an object is with 'is' (x is Order), or compare the types' Names" : "write what it does in this method"))
                : null;

        private bool IsDelegateCombination(ExpressionSyntax left) => _model.GetTypeInfo(left, _ct).Type?.TypeKind == TypeKind.Delegate;

        private string MethodGroup(IMethodSymbol method, SyntaxNode node) =>
            method.MethodKind == MethodKind.LocalFunction ? LocalFunction(method, node)
            : Key(method.OriginalDefinition) == "string.CompareOrdinal(string, string)" ? "$ordinal" // names.Sort(string.CompareOrdinal)
            : IsClientOnly(method.ContainingType) && method.IsStatic
                ? method.ReducedFrom is not null ? Error(node, "an extension method of a value can't be passed around; write a lambda: x => value.Method(x)") : NoScript(method, node) ?? Ref(method, node)
                : OwnGroup(method, node) ?? FrameworkGroup(method, node) ?? Error(node, $"'{method.Name}' can only be called here, not passed around; write a lambda{Calling(method, node)}");

        // : (a, b) => String.Compare(a, b).
        private static string Calling(IMethodSymbol m, SyntaxNode node)
        {
            if (m.Parameters.Any(p => p.RefKind != RefKind.None)) return " that calls it";
            var names = string.Join(", ", m.Parameters.Select(p => p.Name));
            return ": " + (m.Parameters.Length == 1 ? names : "(" + names + ")") + " => " + (m.IsStatic ? m.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat) : (node as MemberAccessExpressionSyntax ?? node.Parent as MemberAccessExpressionSyntax)?.Expression.ToString() ?? "value") + "." + m.Name + "(" + names + ")";
        }

        // A [ClientOnly] class compiled in another project without its script (the generator didn't run there): the call
        // would find nothing in the browser. Reported; null when the script is there.
        private string? NoScript(IMethodSymbol method, SyntaxNode node)
        {
            var type = method.ContainingType;
            if (Source(type).Length > 0 || type.ContainingAssembly is not { } assembly) return null;
            var name = ScriptName(type);
            if (!_scripts.TryGetValue(assembly, out var names))
                _scripts[assembly] = names = new HashSet<string>(ClientOnly.FromAssembly(assembly).Select(s => s.Name), StringComparer.Ordinal);
            return names.Contains(name) ? null
                : Error(node, $"'{name}' is compiled in '{assembly.Name}' without its script (Blazor.AutoGen didn't run there), so the browser has no '{method.Name}'");
        }

        private readonly Dictionary<IAssemblySymbol, HashSet<string>> _scripts = new(SymbolEqualityComparer.Default);

        private string Ref(IMethodSymbol method, SyntaxNode node)
        {
            if (method.ReducedFrom is not null) method = method.GetConstructedReducedFrom() ?? method.ReducedFrom;
            if (method.IsGenericMethod)
            {
                method = Closed(method);
                _callsOwn = true;
                if (CanOwn && ByStatics(method) && Source(method).Length > 0) return OwnMethod(method, node) ?? "undefined";
                if (_instances.TryGetValue(InstanceKey(method), out var instance)) return "$C." + instance.Js;
                if (_instances.Count < MaxInstances && Source(method).Length > 0 && !method.TypeArguments.Any(t => HasNoName(t) || Depth(t) > 10))
                {
                    _wanted[InstanceKey(method)] = method; // (translated again: see Translate)
                    return "undefined";
                }
                return Error(node, _instances.Count >= MaxInstances || method.TypeArguments.Any(t => Depth(t) > 10) ? "this generic method calls itself with ever more types; JavaScript would need one of each"
                    : method.TypeArguments.Any(HasNoName) ? "a generic method can't be called with an anonymous type: it's written out for each type it's called with, by the type's name; use a class or a record"
                    : "a generic method of another project can't be called: it's written out for each type it's called with, from its source; put it in this project");
            }
            if (!SymbolEqualityComparer.Default.Equals(method.ContainingType, _class)) return "$B[" + Str(ScriptName(method.ContainingType)) + "]." + JsName(method);
            _callsOwn = true;
            return "$C." + JsName(method);
        }

        // A property: obj.Prop, Prop, or .Prop after ?. (receiver null: the member is reached through _binding).
        // receiverCode: the receiver already translated (a name that holds it, see Compound), instead of translating receiver.
        private string Member(ExpressionSyntax node, ExpressionSyntax? receiver, bool write, string? receiverCode = null)
        {
            var symbol = _model.GetSymbolInfo(node, _ct).Symbol;
            if (symbol is not null) symbol = OfParameter(symbol, receiver);
            if (symbol is IPropertySymbol written)
            {
                if (GeneratedRegex(written) is { } regex) return GeneratedCode(regex, node);
                if (Source(written).Select(r => r.GetSyntax(_ct)).OfType<PropertyDeclarationSyntax>().ToList() is { Count: > 0 } parts && parts.All(x => x.Modifiers.Any(m => m.ValueText == "partial") && x.ExpressionBody is null && x.Initializer is null
                        && x.AccessorList?.Accessors.All(a => a.Body is null && a.ExpressionBody is null) == true) && !Declarations(written, _ct).Any(HasBody))
                    return Error(node, $"'{written.ContainingType.Name}.{written.Name}' is written by another source generator, whose code can't be seen here");
            }
            switch (symbol)
            {
                case IMethodSymbol m:
                    return MethodGroup(m, node);
                case IFieldSymbol f when IsStringEmpty(f):
                    return "\"\"";
                case IFieldSymbol { IsStatic: true } f when Constants.TryGetValue(f.ContainingType.ToDisplayString() + "." + f.Name, out var constant):
                    return constant;
                case IFieldSymbol f when IsTuple(f.ContainingType):
                {
                    var tuple = node is MemberBindingExpressionSyntax ? Binding + _binding : receiverCode ?? (receiver is null ? null : Wrap(Expr(receiver)));
                    return tuple is null ? Error(node, "the tuple can't be resolved") : Substitute("{this}." + ItemName(f), tuple, new List<string>(), node);
                }
                case IFieldSymbol f when IsOwnField(f):
                    return Field(f, node is MemberBindingExpressionSyntax ? Binding + _binding : receiverCode ?? (receiver is null ? _self : Wrap(Expr(receiver))), write, node);
                case IFieldSymbol { IsStatic: true } f when IsAppCode(f.ContainingType):
                    return StaticField(f, node);
                case IFieldSymbol f:
                    return Error(node, $"field '{f.ContainingType.ToDisplayString()}.{f.Name}' has no JavaScript equivalent");
                case IEventSymbol e:
                    return EventPlace(e, node is MemberBindingExpressionSyntax ? Binding + _binding : receiver is null ? _self : Wrap(Expr(receiver)), node);
                case IPropertySymbol p:
                {
                    if (TypeName(p, receiver, node) is { } typeName) return typeName;
                    if (ByReference(p))
                        return p.GetMethod is { } refers && OwnCall(refers, p.IsStatic ? null : node is MemberBindingExpressionSyntax ? Binding + _binding : receiverCode ?? (receiver is null ? _self : Wrap(Expr(receiver))), new List<string>(), node) is { } held ? held + ".v" : Error(node, $"'{p.ContainingType.Name}.{p.Name}' can't be translated");
                    var self = p.IsStatic ? null : node is MemberBindingExpressionSyntax ? Binding + _binding : receiverCode ?? (receiver is null ? _self : Wrap(p.Name == "HasValue" && IsNullable(p.ContainingType) ? NullTested(receiver) : Expr(receiver)));
                    if (!write && p.GetMethod is { } reads && InExtensionBlock(p)) return ExtensionCall(reads, self, new List<string>(), node);
                    // base.Message in an exception that overrides it: what the constructor gave .NET's (see $made).
                    if (p.Name == "Message" && receiver is BaseExpressionSyntax && !IsAppCode(p.ContainingType)) return "(" + self + ".$m ?? " + self + ".message)";
                    if (write && p.IsStatic && p.ContainingType.ToDisplayString() == "System.Globalization.CultureInfo") return Error(node, "the current culture is the browser's language, which a script can't change; format with CultureInfo.InvariantCulture where you need it: x.ToString(CultureInfo.InvariantCulture)");
                    if (PropertyTemplate(p, write) is { } template && !(receiver is BaseExpressionSyntax && IsAppCode(p.ContainingType))) return write ? Substitute(template, self, new List<string>(), node) : CallTemplate(template, self, new List<string>(), node);
                    if (p is { IsStatic: true, Name: "Default", ContainingType: { Name: "Comparer", TypeArguments.Length: 1 } ordering } && !IsAppCode(ordering))
                        return Ordered(Closed(ordering.TypeArguments[0]), false) is { } unordered
                            // (new SortedSet<T>(comparer) falls back on it: only for a null one, with which .NET throws.)
                            ? ClientSources.ProjectOf(node.SyntaxTree) == ClientFramework.Project && node.Parent is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } && !Closed(ordering.TypeArguments[0]).AllInterfaces.Any(i => i.Name == "IComparable")
                                ? "(($a, $b) => { if ($a === $b) return 0; throw $ex(\"ArgumentException\", new Error(\"At least one object must implement IComparable.\")); })" : Error(node, unordered)
                            // (Of two chars or small integers, .NET gives how far apart they are.)
                            : Closed(ordering.TypeArguments[0]).SpecialType switch
                            {
                                SpecialType.System_Char => "(($a, $b) => $a.charCodeAt(0) - $b.charCodeAt(0))",
                                SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16 => "(($a, $b) => $a - $b)",
                                _ => DefaultOf(Closed(ordering.TypeArguments[0]), false),
                            };
                    if (p is { IsStatic: true, Name: "Default", ContainingType: { Name: "EqualityComparer", TypeArguments.Length: 1 } equal } && !IsAppCode(equal))
                        return ByValue(Closed(equal.TypeArguments[0])) is { } unlike ? Error(node, unlike) : DefaultOf(Closed(equal.TypeArguments[0]), true);
                    if (p.IsStatic && IsAppCode(p.ContainingType) && CanOwn && IsStaticValue(p)) return StaticValue(p, node);
                    if (p.IsStatic && write && IsAppCode(p.ContainingType) && CanOwn && Source(p).Length > 0 && p.GetMethod is { } gets && p.SetMethod is { } puts)
                        return OwnMethod(gets, node) is { } got && OwnMethod(puts, node) is { } put ? "$stat(" + got + ", " + put + ").v" : "undefined";
                    var shared = p.IsStatic && p.ContainingType.IsGenericType && Closed(p.ContainingType) is INamedTypeSymbol from ? from.GetMembers(p.Name).OfType<IPropertySymbol>().FirstOrDefault(x => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, p.OriginalDefinition)) ?? p : p;
                    if (p.IsStatic && IsAppCode(p.ContainingType) && Unrun(p.ContainingType) is { } unrun) return Error(node, unrun);
                    if (p.IsStatic && IsAppCode(p.ContainingType) && (IsDto(p.ContainingType) || IsClientOnly(p.ContainingType) || IsPartOf(p.ContainingType) || p.ContainingType.TypeKind == TypeKind.Interface && !p.IsAbstract))
                        return write ? Error(node, $"'{p.ContainingType.Name}.{p.Name}' can't be set here")
                            : Source(p).Length == 0 || !CanOwn ? Error(node, $"'{p.ContainingType.Name}.{p.Name}' {NotRecordedThere}")
                            // (Maybe<T>.None: of what T is here, as its getter is written later.)
                            : OwnName("static get " + p.OriginalDefinition.ToDisplayString() + " of " + Closed(p.ContainingType).ToDisplayString(), (name, sb) =>
                            {
                                if (Apart(null, () => GetterFunction(shared, node)) is { } get) sb.Append("  ").Append(name).Append(": ").Append(get).Append(",\n");
                            }) + "()";
                    if (!write && StandIn(p) is { } stands) return StandInCall(stands, self, new List<string>(), node);
                    if (p.IsStatic) return Error(node, $"'{p.ContainingType.ToDisplayString()}.{p.Name}' has no JavaScript equivalent" + (p.ContainingType.Name == "JsonSerializerOptions" ? OptionsInCall : ""));
                    if (self is null) return Error(node, $"'{p.Name}' has no receiver");
                    if (IsExceptionValue(p) && !IsDto(p.ContainingType)) return write ? Error(node, $"'{p.ContainingType.Name}.{p.Name}' can only be set where the exception is made") : Substitute("$self({this})[" + ExceptionKey(p) + "]", self, new List<string>(), node);
                    if (IsBrowserType(p.ContainingType)) return Substitute("{this}." + Camel(p.Name), self, new List<string>(), node);
                    // A virtual or abstract property reads what the object has: a value, or the getter of the override
                    // its type defines (see Getters), as .NET calls the override.
                    // base.P: the base's getter itself (the object's P is the override's); a base auto-property the type
                    // overrides keeps a value of its own in .NET, which one JavaScript property can't.
                    if (receiver is BaseExpressionSyntax && IsDto(p.ContainingType) && !write && Getter(p))
                        return CanOwn && Source(p).Length > 0 ? ObjectGetter(p, node) is { } above ? above + "(" + self + ")" : "undefined"
                            : GetterFunction(p, node) is { } baseGetter ? "(" + baseGetter + ")()" : "undefined";
                    if (receiver is BaseExpressionSyntax && IsDto(p.ContainingType) && Dispatched(p) && !Coded(p)
                        && node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() is { } within
                        && _model.GetDeclaredSymbol(within, _ct) is INamedTypeSymbol owner
                        && owner.GetMembers(p.Name).OfType<IPropertySymbol>().Any(x => x.IsOverride))
                        return KeptApart(p) ? Substitute("{this}" + SlotAccess(p), self, new List<string>(), node) : Error(node, $"'base.{p.Name}' is the base's own value, which .NET keeps apart from the override's and a JavaScript object can't");
                    if (IsDto(p.ContainingType) && AccessorCode(p) is { } accessorCode) return Error(node, accessorCode);
                    if (receiver is BaseExpressionSyntax && write && Coded(p)) return OwnAccessors(p, self, node);
                    if (IsDto(p.ContainingType) && (IsData(p) || Dispatched(p) || Getter(p)))
                    {
                        // A JSON name that isn't an identifier ("my-prop", "größe") is read with brackets. A float read from
                        // JSON is rounded to a float, as .NET reads it.
                        // (A private Lazy<string> nobody here reads doesn't stop the type; reading it does.)
                        if (!write && Hidden(p) && Untranslated(p)) return Error(node, $"'{p.ContainingType.Name}.{p.Name}' has an initializer that can't run in the browser");
                        var access = Substitute("{this}" + Access(p), self, new List<string>(), node);
                        if (write) return access;
                        // A value type a JavaScript value (Window.CallAsync<T>) lacks reads as its type's default, not
                        // undefined. (An object made here, or read from JSON, has every property.)
                        if (p.Type.IsValueType && !IsNullable(p.Type) && self != _self) access = "(" + access + " ?? " + Default(p.Type, node) + ")";
                        return IsFloat(p.Type) ? (IsNullable(p.Type) ? "$fround(" : "Math.fround(") + access + ")" : access; // a null float? stays null
                    }
                    if (IsDto(p.ContainingType))
                        return write ? Coded(p) ? OwnAccessors(p, self, node) : Error(node, $"'{p.ContainingType.Name}.{p.Name}' can't be set here") : Computed(p, node) is { } computed ? computed + "(" + Present(p, Substitute("{this}", p.ContainingType.IsValueType && p.GetMethod is { } getting && OnCopy(node, getting) ? CopyBound(p.ContainingType, self) : self, new List<string>(), node)) + ")" : "undefined";
                    if (p.ContainingType.TypeKind == TypeKind.Interface && IsAppCode(p.ContainingType) && !p.IsIndexer) return Through(p, self, write, node);
                    return Error(node, $"'{p.ContainingType.ToDisplayString()}.{p.Name}' has no JavaScript equivalent");
                }
                default:
                    return Error(node, "this member can't be translated");
            }
        }

        // A static class nested in a [ClientOnly] class: a part of it.
        // (Another static class of the app's too: its methods are translated where one is called.)
        private bool IsPartOf(INamedTypeSymbol t) => t is { IsStatic: true, ContainingType: { } outer } && (IsClientOnly(outer) || IsPartOf(outer))
            || CanOwn && t.IsStatic && IsAppCode(t) && !IsClientOnly(t) && !IsBrowserType(t) && Source(t).Length > 0;

        // A property to write whose accessors are functions of the object (a struct's, or base.P): { v }, which gets and sets it.
        private string OwnAccessors(IPropertySymbol p, string self, SyntaxNode node)
        {
            if (p.ContainingType.IsValueType && node is MemberAccessExpressionSyntax { Expression: var place } && node.Parent is AssignmentExpressionSyntax { Right: var given } && StructMayBeReplaced(place, given))
                return Error(node, "assign it to a local first: the value may replace the struct it's written to");
            return OwnMethod(p.GetMethod!, node) is { } get && OwnMethod(p.SetMethod!, node) is { } set ? "$indexed(" + get + ", " + set + ", " + self + ").v" : "undefined";
        }

        // The type a browser call reads JSON as: Http.GetJson<T>, Http.PostJson<T>, Response.Json<T>; null for the others.
        private static ITypeSymbol? JsonRead(IMethodSymbol m) =>
            m.TypeArguments.Length == 1 && m.ContainingType.ToDisplayString() is "Blazor.AutoGen.Browser.Http" or "Blazor.AutoGen.Browser.Response"
            && m.Name is "GetJson" or "PostJson" or "Json" ? m.TypeArguments[0] : null;

        // A function (value, path) that makes a JSON value of type T what System.Text.Json (web defaults) makes of it, or
        // null when nothing is to be done:
        // - a data object is made as .NET makes it (see $obj): with its constructor (the [JsonConstructor] one, or the
        //   parameterless one, or a class's only one), whose parameters take the JSON values of the properties of the
        //   same names (or their defaults); then the JSON sets the properties that have a public setter. Others, and
        //   [JsonIgnore]d ones, keep what the constructor made. Names match ignoring case; the last of a name wins;
        // - a value of the wrong JSON kind throws its "could not be converted" message, and a number in a string is read
        //   for a number ({"n": "5"}); a null where .NET has a non-nullable value throws; so does a missing required one;
        // - the arrays .NET makes lists of (List<T> and the collection interfaces, not T[]) get a list's version.
        // Each data type is a named function, so a type inside itself (a tree) is followed all the way down. The path is
        // .NET's: $.items[0].count, with the names as the JSON writes them. Messages end at the path: the line and byte
        // position .NET adds aren't in a parsed value.
        private string? JsonShape(ITypeSymbol root, SyntaxNode node)
        {
            _wide = false;
            var definitions = new List<string>();
            var types = new Dictionary<ITypeSymbol, string>(SymbolEqualityComparer.Default);
            var objects = new Dictionary<ITypeSymbol, string>(SymbolEqualityComparer.Default); // (types: a base type's with [JsonDerivedType]s)
            var reads = new Dictionary<string, string>(StringComparer.Ordinal);
            var done = new HashSet<string>(StringComparer.Ordinal);

            // ($x, $q) => what .NET makes of the JSON value $x at path $q, as a function's name; null for the value as it
            // is. owner: the object whose constructor takes the value, which .NET's message names for a simple one.
            string? Read(ITypeSymbol type, INamedTypeSymbol? owner = null, string? called = null, IPropertySymbol? of = null) // (called: the name .NET's message gives it)
            {
                System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack(); // (see TooDeep)
                if (Converting(type, of, node, false, owner) is { } converted) return converted;
                var names = of is not null && StringEnum(of) is not null;
                names |= Underlying(type) is INamedTypeSymbol named && StringEnumType(named);
                if (names && WideEnum(type) is { } whole) return Error(node, $"'{type.ToDisplayString()}' can't be read in the browser: an enum of a {whole.ToDisplayString()} is read from its number, not from its name");
                if (IsTuple(type)) return Error(node, $"'{type.ToDisplayString()}' can't be read in the browser: .NET's JSON leaves out a tuple's items (they are fields); use a class or a record");
                if (type is IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte }) return "$bytesIn";
                if (JsonForm(type, node, out var formed) is { } form) return (Read(formed!, null, ClrTypeName(IsString(formed) && owner is not null ? owner : JsonMade(type))) ?? "0") is var held && held == "0" ? "(($v) => " + form + "($v))" : "(($v, $p) => " + form + "(" + held + "($v, $p)" + (ClrTypeName(type) == "System.Version" ? ", $p, " + Str(ClrTypeName(owner ?? type)) : "") + "))";
                if ((JsonEnum(type) ?? JsonCollection(type)) is { } issue) return Error(node, $"'{type.ToDisplayString()}' can't be read in the browser: {issue}");
                if (IsDelegate(Underlying(type)) || ClrTypeName(Underlying(type)!) is "System.Type" or "System.Half" or "System.Int128" or "System.UInt128")
                    return Error(node, $"'{type.ToDisplayString()}' can't be read in the browser: .NET's JSON doesn't read it, or as a number JavaScript doesn't have; ignore the property ([JsonIgnore])");
                var (kind, range) = Kind(type);
                var ofLong = IsWide(Underlying(type)) || WideEnum(type) is not null;
                if (WideEnum(type) is { SpecialType: SpecialType.System_Int64 }) range = (long.MinValue, long.MaxValue);
                var name = owner is not null && kind is not ("o" or "l") ? ClrTypeName(owner)
                    : kind is "o" ? ClrTypeName(Underlying(type)!) : ClrTypeName(type);
                name = called ?? name;
                var nullable = !type.IsValueType || IsNullable(type);
                var inner = Of(type);
                if (kind is null && nullable && inner is null) return null;
                // $rd(check, kind, type, null allowed, inner, min, max), trailing defaults left out.
                var args = new List<string>
                {
                    kind is null ? "0" : IsTime(type) ? TimeOf(type) switch { Time.DateTime => "$jvDt", Time.Offset => "$jvDo", Time.Day => "$jvDay", _ => "$jvTs" } : ofLong ? kind == "m" ? "$jvDec" : "$jvBig" : kind == "e" && names ? "$jvNames(" + EnumTable((INamedTypeSymbol)Underlying(type)!) + ")" : kind is "i" or "u" or "e" ? "$jvInt" : kind is "d" or "f" or "m" ? "$jvReal" : kind is "g" ? "$jvGuid" : "$jv",
                    kind is null ? "0" : "\"" + kind + "\"", Str(name), nullable ? "1" : "0", inner ?? "0",
                };
                if (ofLong) _wide = true;
                if (range is { } b && b != (int.MinValue, int.MaxValue))
                    args.AddRange(ofLong ? new[] { "\"" + b.Item1.ToString(CultureInfo.InvariantCulture) + "\"", "\"" + b.Item2.ToString(CultureInfo.InvariantCulture) + "\"" } : new[] { b.Item1.ToString(CultureInfo.InvariantCulture), b.Item2.ToString(CultureInfo.InvariantCulture) });
                if ((WideEnum(type) ?? Underlying(type))?.SpecialType == SpecialType.System_UInt64) args.AddRange(new[] { "0", "\"18446744073709551615\"" });
                while (args.Count > 3 && args[args.Count - 1] == "0") args.RemoveAt(args.Count - 1);
                var code = "$rd(" + string.Join(", ", args) + ")";
                if (!_json.FromText && kind is "i" or "u" or "d" or "f" or "m") code = "$jsonStrict(" + code + ", " + Str(name) + ")";
                if (!reads.TryGetValue(code, out var fn))
                {
                    reads[code] = fn = "$r" + reads.Count;
                    definitions.Add("const " + fn + " = " + code + ";");
                }
                return fn;
            }

            // A function (value, path) for what's inside: a list's items, an object's properties.
            string? Of(ITypeSymbol type)
            {
                var t = Underlying(type);
                if (t is IArrayTypeSymbol array)
                    return Read(array.ElementType) is { } each ? "$items(" + each + ")" : null;
                if (t is INamedTypeSymbol { TypeArguments.Length: 1 } list && list.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.List<T>"
                        or "System.Collections.Generic.IList<T>" or "System.Collections.Generic.ICollection<T>" or "System.Collections.Generic.IEnumerable<T>"
                        or "System.Collections.Generic.IReadOnlyList<T>" or "System.Collections.Generic.IReadOnlyCollection<T>")
                    return "$items(" + (Read(list.TypeArguments[0]) ?? "0") + ", 1)";
                if (Polymorphic(t) is { } family && (family.Known.Any(k => k.Discriminator is not null) || t is not { IsAbstract: false }))
                {
                    if (types.TryGetValue(t!, out var made)) return done.Contains(made) ? made : "(($v, $p) => " + made + "($v, $p))";
                    if (types.Count > MaxTypes || Endless(t!)) return Error(node, TooManyTypes(root));
                    var poly = types[t!] = "$s" + types.Count;
                    string Plain(INamedTypeSymbol of) => IsDto(of) && of.TypeKind != TypeKind.Interface ? "(($v, $p) => " + ObjectOf(of) + "($v, $p))" : Error(node, $"'{of.Name}' can't be read in the browser: it isn't a class of data");
                    var kinds = family.Known.Where(k => k.Discriminator is not null).Select(k => "[" + k.Discriminator + ", " + Plain(k.Type) + "]").ToList();
                    var itself = t is INamedTypeSymbol { IsAbstract: false, TypeKind: not TypeKind.Interface } own ? Plain(own) : "0";
                    definitions.Add("const " + poly + " = $polyIn(new Map([" + string.Join(", ", kinds) + "]), " + itself + ", " + Str(family.Name) + ", " + (family.Lax ? "1" : "0") + ", " + Str(ClrTypeName(t!)) + ");");
                    done.Add(poly);
                    return poly;
                }
                // .NET can't make an interface (it throws), and makes a JsonElement of object.
                if (Untyped(t) && ElementType(t) is null && !IsDictionary(t!))
                    return Error(node, $"'{t!.ToDisplayString()}' can't be read in the browser: .NET doesn't read JSON as an interface (it throws) and reads object as a JsonElement; read a class");
                // A dictionary: its keys and values read, in a $Hash, in the order of the JSON's text.
                if (t is INamedTypeSymbol { TypeArguments.Length: 2 } map && IsDictionary(map) && UnreadDictionary(map) is null)
                {
                    if (JsonKeyed(map) is { } unread) return Error(node, unread);
                    _wide = true;
                    var key = map.TypeArguments[0];
                    var readKey = IsString(key) ? "0" : "$keyInt(" + Str(ClrTypeName(key)) + ", " + (IsWide(key) ? key.SpecialType == SpecialType.System_UInt64 ? "0, \"18446744073709551615\", true" : "\"-9223372036854775808\", \"9223372036854775807\", true" : FormattableString.Invariant($"{IntRange(key)!.Value.Min}, {IntRange(key)!.Value.Max}")) + ")";
                    return "$hashOf(" + (Read(map.TypeArguments[1]) ?? "0") + ", " + readKey + ", false, " + (KeyText(key) ?? "undefined") + ")";
                }
                // (One of the framework's a method elsewhere may have the code of: see ClientFramework.)
                if (t is INamedTypeSymbol framework && !IsAppCode(framework) && ClientFramework.Named(new[] { t.ToDisplayString() }).Any())
                    return Error(node, $"'{t.ToDisplayString()}' can't be read in the browser: .NET reads it its own way, which the script doesn't; ignore the property ([JsonIgnore]), or use a class of yours");
                if (t is INamedTypeSymbol pair && IsPair(pair))
                {
                    var parts = new[] { "Key", "Value" }.Select(n => (IPropertySymbol)pair.GetMembers(n)[0]).ToList();
                    return "$obj(" + (_json.AnyCase ? "$fa" : "$same") + ", [" + string.Join(", ", parts.Select(p => "[" + Str(p.Name == "Key" ? "key" : "value") + ", " + (Read(p.Type, pair) ?? "0") + ", 1, " + Str(TextName(p)) + "]"))
                        + "], ($j) => ({ key: \"key\" in $j ? $j.key : " + Default(parts[0].Type, node) + ", value: \"value\" in $j ? $j.value : " + Default(parts[1].Type, node) + " }))";
                }
                if (t is not INamedTypeSymbol dto || !IsDto(dto) || IsException(dto)) return null;
                return ObjectOf(dto);
            }

            string ObjectOf(INamedTypeSymbol dto)
            {
                // Written: by name. Being written (a type inside itself): through a function, as the name isn't defined yet.
                if (objects.TryGetValue(dto, out var known)) return done.Contains(known) ? known : "(($v, $p) => " + known + "($v, $p))";
                // (Rc<T> with an Rc<Rc<T>> property never ends.)
                if (objects.Count > MaxTypes || Endless(dto)) return Error(node, TooManyTypes(root));
                var fn = "$o" + objects.Count;
                objects[dto] = fn;
                definitions.Add("const " + fn + " = " + ObjectShape(dto) + ";");
                done.Add(fn);
                return fn;
            }

            string ObjectShape(INamedTypeSymbol dto)
            {
                WarnUnknown(dto, node);
                if ((Layout(dto) ?? JsonUnsupported(dto)) is { } layout) return Error(node, $"'{dto.Name}' can't be read in the browser: {layout}");
                // (A WhenReading one is still read when it's a constructor's parameter, as .NET reads it.)
                var properties = Properties(dto).Where(p => (IsData(p) || Coded(p)) && IgnoreCondition(p) != 1).ToList();
                if (dto.IsValueType && properties.FirstOrDefault(Coded) is { } sets) return Error(node, $"'{dto.Name}' can't be read in the browser: its '{sets.Name}' has a setter of code, and it's a struct; make it a class");
                // The constructor's parameters (name, type, default) and how it's called: a private [JsonConstructor]
                // of a type compiled elsewhere isn't in its metadata, only in what its project recorded.
                List<(string Name, ITypeSymbol? Type, string Fallback)> signature;
                Func<List<string>, string> make;
                var setsRequired = false; // the constructor's [SetsRequiredMembers]: only [JsonRequired] is then checked
                if (HiddenJsonConstructor(dto, node) is { } hidden) (signature, make) = hidden;
                else
                {
                    var ctor = JsonConstructor(dto, node);
                    signature = (ctor?.Parameters ?? ImmutableArray<IParameterSymbol>.Empty)
                        .Select(x => (x.Name, (ITypeSymbol?)x.Type, x.HasExplicitDefaultValue ? DefaultArgument(x, node) : Default(x.Type, node))).ToList();
                    make = args => Construct(dto, ctor ?? Parameterless(dto), args, node);
                    setsRequired = (ctor ?? Parameterless(dto))?.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute") == true;
                }
                var bound = new List<IPropertySymbol?>();
                foreach (var parameter in signature)
                {
                    // (Also one that computes its value, public int Age => age: .NET binds to any public property.)
                    var match = Properties(dto).FirstOrDefault(p => string.Equals(p.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)
                                                                   && SymbolEqualityComparer.Default.Equals(p.Type, parameter.Type ?? p.Type));
                    // .NET refuses to read the type at all.
                    if (match is null)
                        return "($v, $p) => { if ($v != null) throw new Error(" + Str($"Each parameter in the deserialization constructor on type '{ClrTypeName(dto)}' must bind to an object property or field on deserialization. Each parameter name and type must match with a property or field on the object. Fields are only considered when 'JsonSerializerOptions.IncludeFields' is enabled. The name match can be case-insensitive.") + "); return $v; }";
                    bound.Add(IgnoreCondition(match) == 1 ? null : match);
                }
                var parameters = new HashSet<IPropertySymbol>(bound.Where(p => p is not null)!, SymbolEqualityComparer.Default);
                properties.RemoveAll(p => IgnoreCondition(p) == 5 && !parameters.Contains(p));
                properties.AddRange(parameters.Where(p => !IsData(p) && !Coded(p)));
                var entries = new List<string>();
                foreach (var p in properties)
                {
                    var isParameter = parameters.Contains(p);
                    if (!isParameter && p.SetMethod is not { DeclaredAccessibility: Accessibility.Public }) continue; // read-only: the JSON can't set it
                    var read = Read(p.Type, isParameter ? dto : null, null, p);
                    var text = TextName(p) == JsonName(p) ? null : Str(TextName(p));
                    entries.Add("[" + Str(JsonName(p)) + (read is null && !isParameter && text is null ? "" : ", " + (read ?? "0")) + (isParameter ? ", 1" : text is null ? "" : ", 0") + (text is null ? "" : ", " + text) + "]");
                }
                // The constructor's arguments: the JSON's values, or the parameters' defaults.
                var args = signature.Select((parameter, i) =>
                    bound[i] is { } p ? "(" + Str(JsonName(p)) + " in $j ? $j[" + Str(JsonName(p)) + "] : " + parameter.Fallback + ")" : parameter.Fallback).ToList();
                var made = make(args);
                var required = properties.Where(p => p.IsRequired && !setsRequired || p.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonRequiredAttribute"))
                    .OrderBy(JsonOrder).ThenBy(p => { var depth = 0; for (var t = dto; t is not null && !SymbolEqualityComparer.Default.Equals(t, p.ContainingType); t = t.BaseType) depth++; return depth; }).ToList(); // in the order .NET writes them
                var fold = !_json.AnyCase ? "$same" : properties.All(p => JsonName(p).All(c => c < 128)) ? "$fa" : "$ci";
                return "$obj(" + fold + ", [" + string.Join(", ", entries) + "], ($j) => " + (made.StartsWith("{", StringComparison.Ordinal) ? "(" + made + ")" : made)
                       + (required.Count == 0 ? "" : ", " + Str(dto.IsGenericType ? OfTypes(dto) : MetadataName(dto)) + ", [" + string.Join(", ", required.Select(p => Str(TextName(p)))) + "]") + ")";
            }

            var rootRead = Read(root);
            if (rootRead is null) return null;
            return "(() => { " + (_wide ? string.Join(" ", definitions).Replace(" = $rd(", " = $rdW(").Replace("$jsonStrict($rd(", "$jsonStrict($rdW(") : string.Join(" ", definitions)) + " return " + rootRead + "; })()";
        }

        private const int MaxTypes = 200;

        // Rc<Rc<Rc<...>>>: 50 types in one name. Long before MaxTypes, as only to write such a name takes stack for each,
        // and an overflow there ends the compiler. (Counted, not measured in depth: with (T, T) they double.)
        private static bool Endless(ITypeSymbol type)
        {
            var left = 50;
            bool Over(ITypeSymbol t) => --left < 0 || (t is IArrayTypeSymbol a ? Over(a.ElementType) : t is INamedTypeSymbol n && n.TypeArguments.Any(Over));
            return Over(type);
        }

        private static string TooManyTypes(ITypeSymbol root) => $"'{root.ToDisplayString()}' holds more than {MaxTypes} types, or one with more than 50 in its name: a generic one that holds itself with another type argument never ends";

        // A non-public [JsonConstructor] of a type compiled elsewhere, as its project recorded it (".json": the
        // constructor's key, then each parameter's name and default, see ClientOnly.ReadDefault); null when none was.
        private (List<(string Name, ITypeSymbol? Type, string Fallback)> Signature, Func<List<string>, string> Make)? HiddenJsonConstructor(INamedTypeSymbol type, SyntaxNode node)
        {
            if (RecordedScript(type, JsonConstructorKey) is not { } recorded) return null;
            var parts = recorded.Split('\u0001');
            if (RecordedScript(type, parts[0]) is not { } script) return null;
            var signature = parts.Skip(1).Select(x => x.Split('\u0002')).Select(x =>
            {
                var property = Properties(type).FirstOrDefault(p => string.Equals(p.Name, x[0], StringComparison.OrdinalIgnoreCase));
                return (x[0], property?.Type, x.Length > 1 && x[1].Length > 0 ? x[1] : Default(property?.Type, node));
            }).ToList();
            return (signature, args =>
            {
                if (script.StartsWith("!", StringComparison.Ordinal))
                    return Error(node, $"'{type.ToDisplayString()}'s constructor runs code that can't be translated, so the object can't be made in the browser: {script.Substring(1)}");
                var w = new Writer(1);
                if (!DefineGetters(type, w, node)) return "undefined";
                return "(($this) => {\n" + w + "  (" + script + ")(" + string.Join(", ", new[] { "$this", Skips(type) }.Concat(args)) + ");\n  return $this;\n})(" + AsTagged(type, Zeros(type, node)) + ")";
            });
        }

        internal const string JsonConstructorKey = ".json";

        // The JSON kind a .NET type reads: i(nteger, with its range), e(num, a number in its underlying range), d(ouble),
        // f(loat), m (decimal), u (an unsigned integer, no sign), b(ool), s(tring), c(har), g(uid), o(bject), l(ist or
        // array); null for others. A date or a time is text whose format isn't checked, a dictionary an object whose
        // items aren't (see the README): the methods can't use them, and JsonWrite doesn't send them.
        private (string? Kind, (long, long)? Range) Kind(ITypeSymbol type)
        {
            var t = Underlying(type);
            return t switch
            {
                INamedTypeSymbol { TypeKind: TypeKind.Enum } e => ("e", IntRange(e)),
                _ when IntRange(t) is { } r => (r.Item1 == 0 ? "u" : "i", r),
                { SpecialType: SpecialType.System_Double } => ("d", null),
                { SpecialType: SpecialType.System_Single } => ("f", null),
                { SpecialType: SpecialType.System_Boolean } => ("b", null),
                { SpecialType: SpecialType.System_String } => ("s", null),
                { SpecialType: SpecialType.System_Char } => ("c", null),
                { SpecialType: SpecialType.System_Int64 } => ("i", (long.MinValue, long.MaxValue)),
                { SpecialType: SpecialType.System_UInt64 } => ("u", null),
                { SpecialType: SpecialType.System_Decimal } => ("m", null),
                IArrayTypeSymbol => ("l", null),
                INamedTypeSymbol n when IsListLike(n) || n.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T => ("l", null),
                INamedTypeSymbol n when IsTime(n) => (TimeOf(n) == Time.Clock ? "time" : "date", null),
                INamedTypeSymbol n when n.ToDisplayString() == "System.Guid" => ("g", null),
                INamedTypeSymbol n when ClrTypeName(n) == "System.Uri" || TextDefault(n) is not null => ("s", null),
                INamedTypeSymbol n when IsDictionary(n) || IsPair(n) => ("o", null),
                INamedTypeSymbol n when IsDto(n) && !IsException(n) => ("o", null),
                _ => (null, null),
            };
        }

        // The default of a type JSON carries as text, as .NET writes it; null for others.
        private static string? TextDefault(ITypeSymbol t) => t.ToDisplayString() switch
        {
            "System.Guid" => "00000000-0000-0000-0000-000000000000",
            _ => null,
        };

        // The function that makes a type .NET's JSON reads as itself (a set, an immutable list, a Uri) of the list, dictionary or text its
        // JSON is, or that gives that back (see ClientMembers' JsonForms), and the type of that; null for others.
        private string? JsonForm(ITypeSymbol type, SyntaxNode node, out ITypeSymbol? formed, bool write = false)
        {
            formed = null;
            if (type is not INamedTypeSymbol t || IsAppCode(t) && !WrittenAgain(t)) return null;
            var name = MetadataName(t.OriginalDefinition).Replace('.', '_').Replace('`', '_');
            if (!JsonFormed.Contains(name) || name == "System_Uri" && !WrittenAgain(t)) return null; // (a Uri no code reads stays the text it is)
            var arguments = t.TypeArguments.ToArray();
            formed = arguments.Length switch
            {
                0 => _compilation.GetSpecialType(SpecialType.System_String),
                1 => _compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!.Construct(arguments),
                _ => _compilation.GetTypeByMetadataName("System.Collections.Generic.Dictionary`2")!.Construct(arguments),
            };
            if (_compilation.GetTypeByMetadataName(ClientMembers.Namespace + ".JsonForms") is not { } holder) return Error(node, $"'{t.ToDisplayString()}' {ClientMembers.JsonAsked}");
            var found = holder.GetMembers(!write ? name : arguments.Length switch { 0 => "Text", 1 => "Items", _ => "Pairs" }).OfType<IMethodSymbol>()
                .First(m => !write || m.Parameters[0].Type.IsValueType == t.IsValueType && (arguments.Length > 0 || SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, t)));
            return OwnMethod(arguments.Length == 0 ? found : found.Construct(arguments), node) ?? "undefined";
        }

        // (.NET's messages name what it makes of an ISet<T>.)
        private ITypeSymbol JsonMade(ITypeSymbol type) =>
            type is INamedTypeSymbol { TypeKind: TypeKind.Interface, TypeArguments.Length: 1 } set ? _compilation.GetTypeByMetadataName("System.Collections.Generic.HashSet`1")!.Construct(set.TypeArguments[0]) : type;

        private static readonly HashSet<string> JsonFormed = new(new[] { "HashSet_1", "ISet_1", "SortedSet_1", "Queue_1", "Stack_1", "LinkedList_1", "SortedDictionary_2", "SortedList_2" }.Select(n => "System_Collections_Generic_" + n)
            .Concat(new[] { "Collection_1", "ObservableCollection_1" }.Select(n => "System_Collections_ObjectModel_" + n))
            .Concat(new[] { "ImmutableList_1", "ImmutableArray_1", "ImmutableHashSet_1", "ImmutableSortedSet_1", "ImmutableQueue_1", "ImmutableStack_1", "ImmutableDictionary_2", "ImmutableSortedDictionary_2" }.Select(n => "System_Collections_Immutable_" + n))
            .Concat(new[] { "System_Uri", "System_Version" }), StringComparer.Ordinal);

        // A type with [JsonDerivedType]s: those, each with its discriminator (as JavaScript; null: none), the name it goes by, what's done
        // with a type that isn't one of them (0 refused, 1 written as the base, 2 as the nearest one), and whether an unknown name is let pass.
        private (List<(INamedTypeSymbol Type, string? Discriminator)> Known, string Name, int Unknown, bool Lax)? Polymorphic(ITypeSymbol? type)
        {
            if (type is not INamedTypeSymbol t || !IsAppCode(t) || t.TypeKind is not (TypeKind.Class or TypeKind.Interface)) return null;
            AttributeData[] Of(string name) => t.GetAttributes().Where(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization." + name).ToArray();
            var known = Of("JsonDerivedTypeAttribute").Where(a => a.ConstructorArguments.Length > 0 && a.ConstructorArguments[0].Value is INamedTypeSymbol)
                .Select(a => ((INamedTypeSymbol)a.ConstructorArguments[0].Value!, a.ConstructorArguments.Length < 2 ? null : a.ConstructorArguments[1].Value switch { string s => Str(s), int i => i.ToString(CultureInfo.InvariantCulture), _ => null })).ToList();
            if (known.Count == 0) return null;
            var how = Of("JsonPolymorphicAttribute").FirstOrDefault()?.NamedArguments.ToDictionary(x => x.Key, x => x.Value.Value);
            object? Said(string name) => how is not null && how.TryGetValue(name, out var v) ? v : null;
            return (known, Said("TypeDiscriminatorPropertyName") as string ?? "$type", Said("UnknownDerivedTypeHandling") is int unknown ? unknown : 0, Said("IgnoreUnrecognizedTypeDiscriminators") is true);
        }

        // Why a collection can't be read or sent as JSON: a byte[] is base64 text, and a set, a stack or the like isn't its
        // JSON's items as they are. Null for an array, a list, the interfaces they are read as, a dictionary, and others.
        private static string? JsonCollection(ITypeSymbol? type)
        {
            var t = Underlying(type);
            if (t is IArrayTypeSymbol { Rank: > 1 }) return ".NET's JSON doesn't take an array of more than one dimension; use an array of arrays";
            if (t is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte }) return "a byte[] is base64 text in .NET's JSON, and an array here; use a string or a List<byte>";
            if (t?.OriginalDefinition.ToDisplayString() == "System.Collections.ObjectModel.ReadOnlyCollection<T>") return ".NET's JSON doesn't read a ReadOnlyCollection<T>; use a List<T>";
            if (t is not INamedTypeSymbol n || IsListLike(n) || IsDictionary(n) && IsFramework(n.ContainingNamespace?.ToDisplayString()) || n.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T) return null;
            return n.SpecialType == SpecialType.System_Collections_IEnumerable || n.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_Collections_IEnumerable)
                ? "only arrays, List<T>, their interfaces and dictionaries are read from JSON as .NET reads them (a set drops duplicates, a stack turns the items around); use a List<T>" : null;
        }

        // The constructor System.Text.Json makes a type with: the [JsonConstructor] one; else a struct's parameterless
        // one (its own, or zeros); a class's public parameterless one, or its only public one. A class with neither is a
        // build error: .NET can't read it.
        private IMethodSymbol? JsonConstructor(INamedTypeSymbol type, SyntaxNode node)
        {
            var marked = type.InstanceConstructors.FirstOrDefault(c => c.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonConstructorAttribute"));
            if (marked is not null) return marked.Parameters.Length > 0 ? marked : null;
            if (type.IsValueType) return null;
            var visible = type.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public).ToList();
            if (visible.Any(c => c.Parameters.Length == 0)) return null;
            if (visible.Count == 1) return visible[0];
            Error(node, $"System.Text.Json can't make '{type.ToDisplayString()}': it has no public parameterless constructor and not exactly one public constructor; mark the one to use [JsonConstructor]");
            return null;
        }

        private static int JsonOrder(IPropertySymbol p) =>
            p.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonPropertyOrderAttribute")
                ?.ConstructorArguments.FirstOrDefault().Value is int order ? order : 0;

        // A property's [JsonIgnore] Condition: 1 Always, 2 WhenWritingDefault, 3 WhenWritingNull, 4 WhenWriting, 5 WhenReading;
        // 0 none (or Never).
        private static int IgnoreCondition(IPropertySymbol p) =>
            p.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonIgnoreAttribute") is { } ignore
                ? ignore.NamedArguments.FirstOrDefault(n => n.Key == "Condition").Value.Value is int condition ? condition : 1
                : 0;

        // A function that makes a value what System.Text.Json writes of it, for a body JSON.stringify sends (PostJson):
        // the properties in .NET's order (the type's own first, then its base's; [JsonPropertyOrder]), without the
        // [JsonIgnore]d ones and, when they hold their default, the WhenWritingNull/WhenWritingDefault ones; a NaN or
        // infinite double throws, as .NET can't write it; a float has its fewest digits. Null when nothing is to be done.
        private string? JsonWrite(ITypeSymbol root, SyntaxNode node, bool asObject = false)
        {
            var definitions = new List<string>();
            var objectWriter = false;
            var types = new Dictionary<ITypeSymbol, string>(SymbolEqualityComparer.Default); // a base type's with [JsonDerivedType]s
            var objects = new Dictionary<ITypeSymbol, string>(SymbolEqualityComparer.Default);

            string? Write(ITypeSymbol type, IPropertySymbol? of = null)
            {
                System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack(); // (see TooDeep)
                if (Converting(type, of, node, true) is { } converted) return converted;
                var names = of is not null && StringEnum(of) is not null;
                var t = Underlying(type);
                if (t is null) return null;
                t = Enumerated(t) ?? t;
                if (IsPair(t))
                {
                    var (key, value) = ((IPropertySymbol)t.GetMembers("Key")[0], (IPropertySymbol)t.GetMembers("Value")[0]);
                    return "(($x) => $x == null ? $x : { " + Str(TextName(key)) + ": " + Part(key, "key") + ", " + Str(TextName(value)) + ": " + Part(value, "value") + " })";
                    string Part(IPropertySymbol p, string of) => Write(p.Type) is { } write ? Wrap(write) + "($x." + of + ")" : "$x." + of;
                }
                if (IsTuple(t)) { Error(node, $"'{t.ToDisplayString()}' can't be sent from the browser: .NET's JSON leaves out a tuple's items (they are fields); use a class or a record"); return null; }
                if (t is IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte }) return _json.Text ? "(($x) => $jsonPlus($bytesOut($x)))" : "$bytesOut";
                if (names || t is INamedTypeSymbol named && StringEnumType(named)) return TextOf(t) is { Write: { } text } ? "$wnames(" + text + (WideEnum(t) is not null && (_wide = true) ? ", $wbig" : "") + ")" : Error(node, TextOf(t).Why!);
                if (JsonForm(t, node, out var formed, true) is { } form) return Write(formed!) is { } writes ? "(($x) => " + writes + "(" + form + "($x)))" : "(($x) => " + form + "($x))";
                if (Polymorphic(t) is { } family)
                {
                    if (types.TryGetValue(t, out var made)) return "(($x) => " + made + "($x))";
                    if (types.Count > MaxTypes || Endless(t!)) { Error(node, TooManyTypes(root)); return null; }
                    var poly = types[t] = "$w" + types.Count;
                    string Plain(INamedTypeSymbol of) => IsDto(of) && of.TypeKind != TypeKind.Interface ? "(($x) => " + ObjectOf(of) + "($x))" : Error(node, $"'{of.Name}' can't be sent from the browser: it isn't a class of data");
                    string? Entry(INamedTypeSymbol of) => family.Known.FirstOrDefault(k => SymbolEqualityComparer.Default.Equals(k.Type, of)) is { Type: not null } k ? Plain(of) + (k.Discriminator is { } d ? ", " + d : "")
                        : SymbolEqualityComparer.Default.Equals(of, t) ? Plain(of) : null;
                    NoteKinds((INamedTypeSymbol)t, Tagged((INamedTypeSymbol)t));
                    var kinds = Tagged((INamedTypeSymbol)t).Where(x => !x.IsAbstract).Select(x => Str(Tag(x)) + ": [" + (Entry(x)
                        ?? (family.Unknown == 2 ? Bases(x).Skip(1).TakeWhile(b => IsDto(b)).Select(b => b.IsAbstract ? null : Entry(b)).FirstOrDefault(e => e is not null) : family.Unknown == 1 && t.TypeKind != TypeKind.Interface ? Entry((INamedTypeSymbol)t) : null)
                        ?? Str(ClrTypeName(x))) + "]").ToList();
                    definitions.Add("const " + poly + " = $polyOut({ " + string.Join(", ", kinds) + " }, " + Str(family.Name) + ", " + Str(ClrTypeName(t)) + ");");
                    return "(($x) => " + poly + "($x))";
                }
                if ((JsonEnum(t) ?? JsonCollection(t)) is { } issue) { Error(node, $"'{t.ToDisplayString()}' can't be sent from the browser: {issue}"); return null; }
                if (_json.Text && t.SpecialType is SpecialType.System_Double or SpecialType.System_Single)
                {
                    _wide = true; // (1E+21 and -0, which JavaScript writes otherwise)
                    return "$jsonReal(" + NumberText(t) + ")";
                }
                if (_json.Text && IsTime(t) && TimeOf(t) is Time.Offset or Time.DateTime) return "(($x) => $jsonPlus(" + (TimeOf(t) == Time.Offset ? "$doJson" : "$dtJson") + "($x)))";
                if (t.SpecialType == SpecialType.System_Double) return "$fin";
                if (IsTime(t)) return TimeOf(t) switch { Time.DateTime => "$dtJson", Time.Offset => "$doJson", Time.Day => "$dayJson", Time.Clock => "$timeJson", _ => "(($x) => $x == null ? $x : $tsText($x))" };
                if (IsWide(t) || WideEnum(t) is not null) { _wide = true; return t.SpecialType == SpecialType.System_Decimal ? "$wdec" : "$wbig"; }
                if (t.SpecialType == SpecialType.System_Single) return "$f32";
                if (t.SpecialType is SpecialType.System_String or SpecialType.System_Char) return "$wstr";
                if ((t is IArrayTypeSymbol || IsListLike(t) || t.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IEnumerable<T>")
                    && t.SpecialType != SpecialType.System_String && ElementType(t) is { } element)
                {
                    var each = Write(element);
                    // An IEnumerable<T> may be a query, which JSON enumerates: its items, as an array, whatever they are.
                    // (An ICollection<T> may be a set.)
                    if (t.TypeKind == TypeKind.Interface) return "(($x) => $x == null ? $x : [...$chars($x)]" + (each is null ? "" : ".map(" + each + ")") + ")";
                    return each is not null ? "(($x) => $x == null ? $x : " + (IsChar(element) ? "$chars($x)" : "$x") + ".map(" + each + "))" : null;
                }
                if (t is INamedTypeSymbol { TypeArguments.Length: 2 } map && IsDictionary(map) && UnreadDictionary(map) is null)
                {
                    if (JsonKeyed(map) is { } unwritten) { Error(node, unwritten); return null; }
                    _wide = true;
                    return "$wdict(" + (Write(map.TypeArguments[1]) ?? "0") + (IsString(map.TypeArguments[0]) ? "" : ", String") + ")";
                }
                // .NET writes a value held as object by its own type, and one held as an interface or a base class by
                // the properties of that type: a JavaScript value doesn't carry its type, nor which properties are whose.
                // (As object: text, and the values that say their type. Another object's writer isn't known here.)
                if (t.SpecialType == SpecialType.System_Object)
                {
                    var each = new[] { "System.Int64", "System.UInt64", "System.Decimal", "System.Double", "System.Single", "System.DateTime", "System.DateTimeOffset", "System.DateOnly", "System.TimeOnly", "System.TimeSpan" }
                        .Select(n => (Name: n, Write: _compilation.GetTypeByMetadataName(n) is { } held ? Write(held) : null)).Where(x => x.Write is not null);
                    // (A list of objects may hold a list of objects.)
                    if (objectWriter) return "(($x) => $wo($x))";
                    objectWriter = true;
                    // (Other [ClientOnly] classes', whose objects may come here.)
                    AskHeld();
                    // (The app's own by theirs; one that can't be written says so when it's sent.)
                    // (An enum of a long as its number, whole.)
                    string? Whole(ITypeSymbol e) { if (WideEnum(e) is null || StringEnumType((INamedTypeSymbol)e) || ConverterOf(e) is not null) return null; _wide = true; return "$wbig"; }
                    var own = _boxed.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => (Name: x.Key, Write: Whole(x.Value) ?? Quietly(() => x.Value is INamedTypeSymbol { TypeKind: not TypeKind.Enum } o && !Gathers(o) ? Exactly(o) : Gathers(x.Value) ? (Gathered(x.Value) && !Same(x.Value) ? Error(node, "") : Write(x.Value) ?? "($v => $v)") : Write(x.Value)) ?? (x.Value.TypeKind == TypeKind.Enum ? "() => { throw $untold(\"how it's sent\"); }" : null))).Where(x => x.Write is not null).ToList();
                    definitions.Add("const $wo = $wheld({ " + string.Join(", ", each.Concat(own).Select(x => Str(x.Name) + ": " + x.Write)) + " });");
                    return "$wo";

                    // (What's seen as an interface: its items are written as the interface's, unless their list's could be of another type.)
                    bool Same(ITypeSymbol t) => ((INamedTypeSymbol)t).TypeArguments.Last() is var item && (item.IsValueType || item.IsSealed || IsString(item) || item.SpecialType == SpecialType.System_Object || item is INamedTypeSymbol app && IsAppCode(app) && IsDto(app) && !Below(app, _ => true) || Enumerated(item) is { } within && Same(within));
                }
                if (Untyped(t) && ElementType(t) is null && !IsDictionary(t))
                {
                    Error(node, $"'{t.ToDisplayString()}' can't be sent from the browser: .NET writes a value held as object by its own type and one held as an interface by the interface's properties, and a JavaScript value doesn't carry its type; send a class");
                    return null;
                }
                if (t is not INamedTypeSymbol dto || !IsDto(dto) || IsException(dto))
                {
                    // Numbers, bools and enums are written as they are, a Guid and a Uri as the text they were read as.
                    if (IntRange(t) is null && !IsBool(t) && t.TypeKind != TypeKind.Enum && ClrTypeName(t) is not ("System.Guid" or "System.Uri"))
                        Error(node, $"'{t.ToDisplayString()}' can't be sent from the browser: a JavaScript value doesn't keep it as .NET writes it; leave it out of what you send, or send it as a string");
                    return null;
                }
                return ObjectOf(dto);
            }

            // (What's held as a base class is written with the base's properties only, as .NET writes it.)
            string ObjectOf(INamedTypeSymbol dto)
            {
                if (objects.TryGetValue(dto, out var known)) return known;
                if (objects.Count > MaxTypes || Endless(dto)) return Error(node, TooManyTypes(root));
                var fn = "$x" + objects.Count;
                objects[dto] = fn;
                WarnUnknown(dto, node);
                if ((Layout(dto) ?? JsonUnsupported(dto)) is { } layout) Error(node, (dto.IsAnonymousType ? "an anonymous type" : $"'{dto.Name}'") + $" can't be sent from the browser: {layout}");
                var entries = new List<(int Order, string Code)>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (var x = dto; x is not null && x.SpecialType != SpecialType.System_Object && x.ToDisplayString() != "System.ValueType"; x = x.BaseType)
                    foreach (var p in x.GetMembers().OfType<IPropertySymbol>())
                    {
                        if (p.IsStatic || p.IsIndexer || p.DeclaredAccessibility != Accessibility.Public || p.GetMethod is not { DeclaredAccessibility: Accessibility.Public }
                            || p.Name == "EqualityContract" || !seen.Add(p.Name)) continue;
                        var condition = IgnoreCondition(p);
                        if (condition is 1 or 4) continue;
                        string? get = null; // a computed property is sent too: its getter
                        if (!IsData(p) && !Getter(p) && (get = Computed(p, node)) is null) continue;
                        if (get is null && TextName(p) != JsonName(p)) get = "($v) => $v" + Access(p);
                        var write = Write(p.Type, p);
                        var skip = condition == 3 ? "1" : condition == 2 ? "($x) => " + IsDefault(p.Type, "$x") : null;
                        entries.Add((JsonOrder(p), "[" + Str(TextName(p)) + (write is null && skip is null && get is null ? "" : ", " + (write ?? "0")) + (skip is null && get is null ? "" : ", " + (skip ?? "0")) + (get is null ? "" : ", " + get) + "]"));
                    }
                // Stable: the same order keeps the type's own properties first.
                definitions.Add("const " + fn + " = ($x) => $out($x, [" + string.Join(", ", entries.Select((e, i) => (e, i)).OrderBy(x => x.e.Order).ThenBy(x => x.i).Select(x => x.e.Code)) + "]);");
                return fn;
            }

            // Whether the value is its type's default, as WhenWritingDefault compares (a struct: all its properties).
            string IsDefault(ITypeSymbol type, string value)
            {
                if (type.IsReferenceType || IsNullable(type)) return value + " == null";
                if (IsBool(type)) return value + " === false";
                if (IsChar(type)) return value + " === \"\\0\"";
                if (IsTime(type)) return OwnKey(type) is { } timeKey ? timeKey + "(" + value + ") === 0n" : value + " === " + TimeZero(TimeOf(type));
                if (TextDefault(type) is { } text) return value + " === " + Str(text);
                if (Underlying(type) is INamedTypeSymbol s && IsStructDto(s))
                    return Properties(s).Where(IsData).Select(p => (p.Type, Access: Access(p))).Concat(Slots(s).Select(f => (f.Type, f.Access))).Select(p => "(" + IsDefault(p.Type, value + p.Access) + ")")
                        .DefaultIfEmpty("true").Aggregate((a, b) => a + " && " + b);
                if (WideEnum(type) is not null) return value + " === 0n";
                if (IsWide(type)) return type.SpecialType == SpecialType.System_Decimal ? "$deq(" + value + ", " + Zero(type) + ")" : value + " === " + Zero(type);
                return value + " === 0"; // -0 too, not NaN
            }

            // An object of just this type, as object: by the nearest base with [JsonDerivedType]s. Null when that's not known here.
            string? Exactly(INamedTypeSymbol type) => Bases(type).Concat(type.AllInterfaces).FirstOrDefault(b => Polymorphic(b) is not null) is { } known ? Write(known)
                : Converting(type, null, node, true) is { } converted ? converted : (Layout(type) ?? JsonUnsupported(type)) is null ? "(($x) => " + ObjectOf(type) + "($x))" : null;

            // What's given as an object .NET writes as the type it is, and by the nearest base with [JsonDerivedType]s.
            string? Runtime(INamedTypeSymbol type)
            {
                ITypeSymbol By(INamedTypeSymbol t) => Bases(t).Concat(t.AllInterfaces).FirstOrDefault(b => Polymorphic(b) is not null) ?? t;
                var all = (IsTagged(type) || type.TypeKind == TypeKind.Interface ? Tagged(type) : new List<INamedTypeSymbol>()).Where(t => !t.IsAbstract).ToList();
                NoteKinds(type, all);
                if (all.Count == 0) return Write(By(type));
                var writers = all.Select(t => (Tag: Str(Tag(t)), Write: Write(By(t)))).ToList();
                return writers.All(w => w.Write == writers[0].Write) ? writers[0].Write
                    : "$polyOut({ " + string.Join(", ", writers.Select(w => w.Tag + ": [" + w.Write + "]")) + " }, \"\", " + Str(ClrTypeName(type)) + ")";
            }

            var rootWrite = asObject && root is INamedTypeSymbol { IsAnonymousType: false, TypeKind: TypeKind.Class or TypeKind.Interface } given && IsAppCode(given) && !(given.TypeKind == TypeKind.Class && !IsDto(given)) ? Runtime(given) : Write(root);
            if (rootWrite is null) return null;
            return "(() => { " + string.Join(" ", definitions) + " return " + rootWrite + "; })()";
        }

        // A type's name as .NET's Type.ToString() writes it, in System.Text.Json's messages: System.Int32,
        // System.Collections.Generic.List`1[System.Int32], System.Nullable`1[System.Int32], System.Int32[].
        private static string ClrTypeName(ITypeSymbol t) => t switch
        {
            IArrayTypeSymbol a => ClrTypeName(a.ElementType) + "[]",
            INamedTypeSymbol { IsGenericType: true } g => OfTypes(g),
            INamedTypeSymbol n => MetadataName(n),
            _ => t.ToDisplayString(),
        };

        // What System.Text.Json does with a type that the browser's reading and writing don't: polymorphism, custom
        // converters, number handling, unmapped members, populating, [JsonInclude] of a non-public accessor, extension
        // data, enum member names; and a JSON name that is a number, which a JavaScript object puts first. Null when none.
        private string? JsonUnsupported(INamedTypeSymbol type)
        {
            if (WrittenAgain(type)) return ".NET writes and reads it its own way, which the script doesn't; ignore the property ([JsonIgnore]), or use a class of yours";
            // What its project recorded: another project doesn't see its members that aren't public.
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                if (RecordedScript(t, HiddenJsonKey) is { } unseen) return unseen.Substring(1);
            if (type.AllInterfaces.FirstOrDefault(i => i.ToDisplayString() is "System.Text.Json.Serialization.IJsonOnDeserialized" or "System.Text.Json.Serialization.IJsonOnDeserializing" or "System.Text.Json.Serialization.IJsonOnSerialized" or "System.Text.Json.Serialization.IJsonOnSerializing") is { } callback)
                return $"it implements {callback.Name}, whose method .NET's JSON calls and the browser's doesn't";
            static string Short(AttributeData a) => "[" + a.AttributeClass!.Name.Replace("Attribute", "") + "]";
            // (A converter on an enum too, the string enum ones included: the browser reads and writes an enum as its number.)
            static AttributeData? Unsupported(ISymbol s) => s.GetAttributes().FirstOrDefault(a =>
                a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "System.Text.Json.Serialization"
                && a.AttributeClass.Name switch
                {
                    "JsonNumberHandlingAttribute" or "JsonUnmappedMemberHandlingAttribute"
                        or "JsonObjectCreationHandlingAttribute" or "JsonExtensionDataAttribute" => true,
                    "JsonConverterAttribute" => true,
                    _ => false,
                });
            string? EnumIssue(ITypeSymbol? t)
            {
                if (Underlying(t) is not INamedTypeSymbol { TypeKind: TypeKind.Enum } e) return null;
                if (!StringEnumType(e) && ConverterOf(e) is null && Unsupported(e) is { } a) return $"its enum '{e.Name}' has {Short(a)}";
                return e.GetMembers().OfType<IFieldSymbol>().Any(f => f.GetAttributes().Any(x => x.AttributeClass?.Name == "JsonStringEnumMemberNameAttribute"))
                    ? $"its enum '{e.Name}' has [JsonStringEnumMemberName]" : null;
            }
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
            {
                // (A converter on a base class isn't its derived ones'.)
                if (Unsupported(t) is { } onType && (onType.AttributeClass!.Name != "JsonConverterAttribute" || SymbolEqualityComparer.Default.Equals(t, type))) return $"'{t.Name}' has {Short(onType)}, which the browser's JSON doesn't do";
                // A field .NET reads and writes ([JsonInclude]) or keeps the other members in ([JsonExtensionData]).
                foreach (var f in t.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic && !f.IsImplicitlyDeclared))
                    if (f.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() is "System.Text.Json.Serialization.JsonIncludeAttribute" or "System.Text.Json.Serialization.JsonExtensionDataAttribute") is { } onField)
                        return $"'{t.Name}.{f.Name}' is a field with {Short(onField)}, which the browser's JSON doesn't do";
                foreach (var p in t.GetMembers().OfType<IPropertySymbol>().Where(p => !p.IsStatic && !p.IsIndexer))
                {
                    // System.Text.Json refuses these at once, whatever the JSON.
                    if (IgnoreCondition(p) == 3 && p.Type.IsValueType && !IsNullable(p.Type))
                        return $"'{t.Name}.{p.Name}' has [JsonIgnore(Condition = WhenWritingNull)] and is never null, which .NET's JSON refuses";
                    if (IgnoreCondition(p) is 1 or 5 && (p.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonRequiredAttribute") || p.IsRequired
                        && !type.InstanceConstructors.Any(c => c.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute"))))
                        return $"'{t.Name}.{p.Name}' is required and [JsonIgnore]d, which .NET's JSON refuses";
                    if (p.SetMethod is null && p.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonRequiredAttribute"))
                        return $"'{t.Name}.{p.Name}' has [JsonRequired] and no setter, which .NET's JSON refuses";
                    // Not in the JSON: ignored, or not public.
                    if (IgnoreCondition(p) == 1 || p.DeclaredAccessibility != Accessibility.Public
                        && !p.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() is "System.Text.Json.Serialization.JsonIncludeAttribute" or "System.Text.Json.Serialization.JsonExtensionDataAttribute")) continue;
                    if (StringEnum(p) is null && ConverterOf(p) is null && Unsupported(p) is { } onProperty) return $"'{t.Name}.{p.Name}' has {Short(onProperty)}, which the browser's JSON doesn't do";
                    if (p.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonIncludeAttribute")
 && (p.SetMethod is null && Source(p).Length == 0 && Records(p.ContainingAssembly).Count == 0 // (compiled, a private setter doesn't show; its project records it)
                            || p.DeclaredAccessibility != Accessibility.Public || p.GetMethod is { DeclaredAccessibility: not Accessibility.Public } || p.SetMethod is { DeclaredAccessibility: not Accessibility.Public }))
                        return $"'{t.Name}.{p.Name}' has [JsonInclude] on a non-public accessor, which the browser's JSON doesn't do";
                    if (ConverterOf(p) is null && (EnumIssue(p.Type) ?? EnumIssue(ElementType(p.Type)) ?? EnumIssue(ElementType(ElementType(p.Type)))) is { } issue) return $"'{t.Name}.{p.Name}': {issue}, which the browser's JSON doesn't do";
                    if (Regex.IsMatch(JsonName(p), "^(0|[1-9][0-9]{0,9})$") && ulong.Parse(JsonName(p), CultureInfo.InvariantCulture) < 4294967295)
                        return $"'{t.Name}.{p.Name}' is \"{JsonName(p)}\" in JSON, a number, which a JavaScript object puts before the other properties; name it otherwise ([JsonPropertyName])";
                }
            }
            return null;
        }

        /// <summary>For its assembly to record ("json"): a member that isn't public and is in the type's JSON.</summary>
        internal const string HiddenJsonKey = "json";

        // An enum type JSON carries otherwise than as its number (a [JsonConverter] on it, the string enum ones too).
        private static string? JsonEnum(ITypeSymbol? t) =>
            Underlying(t) is INamedTypeSymbol { TypeKind: TypeKind.Enum } e ? !StringEnumType(e) && e.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonConverterAttribute")
                ? $"the enum '{e.Name}' has [JsonConverter], and the browser's JSON reads and writes an enum as its number" : null : null;

        // The app's own JsonConverter<T> on a type or a property ([JsonConverter(typeof(MoneyConverter))]).
        private static INamedTypeSymbol? ConverterOf(ISymbol? s) => s?.GetAttributes().Where(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonConverterAttribute")
            .Select(a => a.ConstructorArguments.FirstOrDefault().Value as INamedTypeSymbol).FirstOrDefault(c => c is { IsUnboundGenericType: false } && IsAppCode(c) && Converts(c) is not null);

        private static ITypeSymbol? Converts(INamedTypeSymbol converter) =>
            Bases(converter).FirstOrDefault(b => b.Name == "JsonConverter" && b.TypeArguments.Length == 1 && b.ContainingNamespace.ToDisplayString() == "System.Text.Json.Serialization")?.TypeArguments[0];

        // The function that reads (value, path) or writes (value) JSON with the property's converter, or its type's; null when neither has one.
        private string? Converting(ITypeSymbol type, IPropertySymbol? of, SyntaxNode node, bool write, INamedTypeSymbol? owner = null)
        {
            if (Underlying(type) is not { } t || (ConverterOf(of) ?? (of is not null && NamesConverter(of) is not null ? null : ConverterOf(t))) is not { } converter) return null;
            if (_compilation.GetTypeByMetadataName(ClientMembers.Namespace + ".JsonConverting") is not { } holder) return Error(node, $"'{converter.ToDisplayString()}' {ClientTypes.JsonConverterAsked}");
            var converts = Converts(converter)!;
            var nullable = IsNullable(type) && !IsNullable(converts);
            if (!SymbolEqualityComparer.Default.Equals(converts, nullable ? t : type)) return Error(node, $"'{converter.Name}' converts '{converts.ToDisplayString()}', and is on a '{type.ToDisplayString()}'");
            if (Parameterless(converter) is not { DeclaredAccessibility: Accessibility.Public } made) return Error(node, $"'{converter.Name}' has no public constructor without parameters, which .NET's JSON needs");
            // What the browser has nothing to give for: the options .NET reads and writes with, and the type.
            foreach (var m in Bases(converter).Where(b => !WrittenAgain(b)).SelectMany(b => b.GetMembers(write ? "Write" : "Read")).OfType<IMethodSymbol>().Where(m => m.Parameters.Length == 3))
                foreach (var code in Source(m).Select(s => s.GetSyntax(_ct)))
                    foreach (var name in code.DescendantNodes().OfType<IdentifierNameSyntax>())
                        if (m.Parameters.Skip(write ? 2 : 1).FirstOrDefault(p => p.Name == name.Identifier.ValueText && SymbolEqualityComparer.Default.Equals(ModelOf(name).GetSymbolInfo(name, _ct).Symbol, p)) is { } unknown)
                            return Error(node, $"'{converter.Name}.{m.Name}' uses its parameter '{unknown.Name}', which a converter doesn't get in the browser; read and write the value's parts with the reader and the writer");
            var run = holder.GetMembers(write ? "Write" : "Read").OfType<IMethodSymbol>().First(m => m.IsGenericMethod).Construct(converter, converts);
            if (OwnMethod(run, node) is not { } fn) return "undefined";
            _wide = true; // (a number's text, 1.50, is the converter's to read)
            var one = Construct(converter, made, Array.Empty<string>(), node);
            return write ? "$convOut($v => " + fn + "(" + one + ", $v, " + Str(ClrTypeName(converter)) + ")" + (_json.Text ? ", 1" : ", 0") + (nullable ? ", 1" : "") + ")"
                : "$convIn(($t, $p) => " + fn + "(" + one + ", $t, $p, " + Str(ClrTypeName(owner ?? type)) + ", " + Str(ClrTypeName(converter)) + ")" + (nullable ? ", 1" : "") + ")";
        }

        // Whether JSON has the enum as its names: [JsonConverter(typeof(JsonStringEnumConverter))] on the type, or on a property.
        private static bool StringEnumType(INamedTypeSymbol e) => e.TypeKind == TypeKind.Enum && NamesConverter(e) is not null;

        private static string? NamesConverter(ISymbol s) => s.GetAttributes()
            .Where(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonConverterAttribute")
            .Select(a => (a.ConstructorArguments.FirstOrDefault().Value as ITypeSymbol)?.OriginalDefinition).Where(c => c is { Name: "JsonStringEnumConverter" } && c.ContainingNamespace.ToDisplayString() == "System.Text.Json.Serialization").Select(c => c!.Name).FirstOrDefault();

        private static string? StringEnum(IPropertySymbol p) => Underlying(p.Type) is INamedTypeSymbol { TypeKind: TypeKind.Enum } e ? NamesConverter(p) ?? NamesConverter(e) : null;

        // foreach (var i in 1..4), with a GetEnumerator(this Range r) of the app's.
        private string ByExtension(IMethodSymbol m, ExpressionSyntax over)
        {
            var from = m.ReducedFrom is not null ? m.GetConstructedReducedFrom() ?? m.ReducedFrom : m;
            if (m.ReturnType is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } made && IsAppCode(made)) return Error(over, "an extension GetEnumerator must give an IEnumerator<T> here");
            if (from.ContainingType.Name.Length == 0) return "$iterate(" + ExtensionCall(from, Expr(over), new List<string>(), over) + ")"; // (of an extension block)
            return OwnMethod(from, over) is { } own ? "$iterate(" + own + "(" + Converted(Expr(over), _model.GetTypeInfo(over, _ct).Type, from.Parameters[0].Type) + "))" : "[]";
        }

        // T.Kind, of an interface's static abstract member: that of the type T stands for.
        private ISymbol OfParameter(ISymbol s, ExpressionSyntax? receiver) =>
            s is { IsStatic: true, ContainingType.TypeKind: TypeKind.Interface } && (s.IsAbstract || s.IsVirtual) && receiver is not null && _model.GetSymbolInfo(receiver, _ct).Symbol is ITypeParameterSymbol p
            && Closed(p) is INamedTypeSymbol given && given.FindImplementationForInterfaceMember(AsClosed(s)) is { } own
                ? own is IMethodSymbol { IsGenericMethod: true } generic && s is IMethodSymbol called ? generic.ConstructedFrom.Construct(called.TypeArguments.ToArray())
                    // (What only the interface has a body for, INumber<T>.MaxNumber.)
                    : own is IMethodSymbol { ContainingType.TypeKind: TypeKind.Interface } ? OfNumber(own, given) ?? own : own
                : s;

        // Internal to another project whose code is here: C# never sees it there, but would take it here before an overload it does see.
        private string? NotSeen(IMethodSymbol m, SyntaxNode at)
        {
            var of = m.ReducedFrom ?? m;
            if (of.DeclaredAccessibility is not (Accessibility.Internal or Accessibility.ProtectedAndInternal) && of.ContainingType.DeclaredAccessibility != Accessibility.Internal) return null;
            if (Source(of).FirstOrDefault() is not { } code || ClientSources.ProjectOf(code.SyntaxTree) is not { } project || project == ClientFramework.Project) return null;
            var from = ClientSources.ProjectOf(at.SyntaxTree);
            if (from == project || from is not null && ClientSources.IsIn(_compilation, code.SyntaxTree, from)) return null;
            var assemblies = _compilation.References.Select(r => _compilation.GetAssemblyOrModuleSymbol(r)).OfType<IAssemblySymbol>().ToList();
            var seen = from is null ? _compilation.Assembly : assemblies.FirstOrDefault(a => a.Name == from);
            return seen is null || assemblies.FirstOrDefault(a => a.Name == project)?.GivesAccessTo(seen) != false ? null
                : $"'{of.ContainingType.Name}.{of.Name}' has an overload internal to '{project}' that would be taken here, where .NET takes a public one; give one of them another name";
        }

        // A call of a [Conditional("DEBUG")] method where that symbol isn't defined.
        private static bool LeftOut(IMethodSymbol m, SyntaxNode call)
        {
            while (m.OverriddenMethod is { } above) m = above;
            var symbols = m.GetAttributes().Where(a => a.AttributeClass?.ToDisplayString() == "System.Diagnostics.ConditionalAttribute").Select(a => a.ConstructorArguments.FirstOrDefault().Value as string).ToList();
            if (symbols.Count == 0) return false;
            var defined = new HashSet<string>(call.SyntaxTree.Options.PreprocessorSymbolNames, StringComparer.Ordinal);
            foreach (var trivia in call.SyntaxTree.GetRoot().GetFirstToken(includeZeroWidth: true).LeadingTrivia)
            {
                if (trivia.GetStructure() is DefineDirectiveTriviaSyntax { IsActive: true } on) defined.Add(on.Name.ValueText);
                else if (trivia.GetStructure() is UndefDirectiveTriviaSyntax { IsActive: true } off) defined.Remove(off.Name.ValueText);
            }
            return !symbols.Any(s => s is not null && defined.Contains(s));
        }

        private string Invocation(InvocationExpressionSyntax inv)
        {
            var symbol = _model.GetSymbolInfo(inv, _ct).Symbol as IMethodSymbol;
            // (Js is written by the generator, for markup: it isn't here yet to be resolved, and what's around a call of it isn't either.)
            if (symbol is null && inv.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Select(i => i.Expression).OfType<MemberAccessExpressionSyntax>()
                    .FirstOrDefault(a => (a.Expression as MemberAccessExpressionSyntax)?.Name.Identifier.ValueText == "Js" || a.Expression is IdentifierNameSyntax { Identifier.ValueText: "Js" }) is { } js
                && _model.GetSymbolInfo(js.Expression, _ct) is { Symbol: null, CandidateSymbols.Length: 0 })
                return Error(js, "Js is for markup .NET writes (onclick=\"@Ui.Js.Open(id)\"), not for code in the browser: give the element an id, a class or a data-... attribute, and add a listener with AddEventListener");
            if (symbol is null)
                return Error(inv, ClientSources.ProjectOf(inv.SyntaxTree) is not null && _model.GetSymbolInfo(inv, _ct) is { CandidateSymbols: { Length: > 1 } either } && !SymbolEqualityComparer.Default.Equals(either[0].ContainingType, either[1].ContainingType)
                    ? $"two projects here have a '{either[0].Name}' this could be ('{either[0].ContainingType.Name}' and '{either[1].ContainingType.Name}'), and the script can't tell which: rename one, or call it by its class" : Unresolved);
            // (t.Dispose(), of a T: see the conversion to IDisposable in Expr.)
            if (CanOwn && symbol.ContainingType.ToDisplayString() is "System.IDisposable" or "System.IAsyncDisposable" && _model.GetOperation(inv, _ct) is IInvocationOperation { Instance.Type: ITypeParameterSymbol ended }
                && Closed(ended) is INamedTypeSymbol ends && IsAppCode(ends))
                if (ends.TypeKind == TypeKind.Class && Source(ends).Length == 0) return Error(inv, $"'{ends.Name}' {NotRecordedThere}");
                // (A struct has no methods on it.)
                else if (ends.TypeKind == TypeKind.Struct && ends.FindImplementationForInterfaceMember(symbol) is IMethodSymbol ending && (inv.Expression is MemberAccessExpressionSyntax { Expression: var of } ? Expr(of) : _binding) is { } on)
                    return OwnCall(ending, on, new List<string>(), inv) ?? "undefined";
            if (NotSeen(symbol, inv) is { } unseen) return Error(inv, unseen);
            // (Debug.WriteLine(F()) in a Release build: C# leaves the call out, with its arguments.)
            if (LeftOut(symbol, inv)) return "void 0";
            symbol = (IMethodSymbol)OfParameter(symbol, (inv.Expression as MemberAccessExpressionSyntax)?.Expression);
            if (symbol is { IsStatic: true, IsAbstract: true }) return Error(inv, $"'{symbol.ContainingType.Name}.{symbol.Name}' is an interface's static abstract method, called through a type that isn't known here");
            var operation = _model.GetOperation(inv, _ct) as IInvocationOperation;

            // x.ToString("N2", culture) of a T : INumber<T>: that of the type T stands for.
            if (symbol is { Name: "ToString", ContainingType: { Name: "IFormattable" } formattable } && !IsAppCode(formattable) && inv.Expression is MemberAccessExpressionSyntax { Expression: var formed } && _model.GetTypeInfo(formed, _ct).Type is ITypeParameterSymbol generic
                && Closed(generic) is INamedTypeSymbol exact && exact.GetMembers("ToString").OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Select(p => p.Type).SequenceEqual(symbol.Parameters.Select(p => p.Type), SymbolEqualityComparer.Default)) is { } its) symbol = its;

            if (ThroughFramework(symbol, inv) is { } through) return through;
            // (Room for items: a JavaScript array makes its own. What .NET says it has then isn't known here.)
            if (symbol.Name is "EnsureCapacity" or "TrimExcess" && !symbol.IsStatic && !IsAppCode(symbol.ContainingType) && (IsList(symbol.ContainingType) || IsDictionary(symbol.ContainingType) || IsHash(symbol.ContainingType)) && inv.Expression is MemberAccessExpressionSyntax { Expression: var roomy })
                return inv.Parent is not ExpressionStatementSyntax && !(inv.Parent is LambdaExpressionSyntax does && _model.GetTypeInfo(does, _ct).ConvertedType is INamedTypeSymbol { DelegateInvokeMethod.ReturnsVoid: true }) ? Error(inv, "how many items a collection has room for isn't known in a browser; call it by itself")
                    : inv.ArgumentList.Arguments.Count == 0 ? "$self(" + Expr(roomy) + ")" : "(($c, $n) => { $self($c); if ($n < 0) throw $ex(\"ArgumentOutOfRangeException\", new Error(\"" + (IsList(symbol.ContainingType) ? "Non-negative number required." : "Specified argument was out of the range of valid values.") + " (Parameter 'capacity')\")); })(" + Expr(roomy) + ", " + Expr(inv.ArgumentList.Arguments[0].Expression) + ")";
            symbol = OfText(symbol, operation, inv);
            if (TextOfSpans(symbol, operation, inv) is { } spanned) return spanned;

            // A delegate: action(x), action.Invoke(x).
            if (symbol.MethodKind == MethodKind.DelegateInvoke)
            {
                // handler?.Invoke(x); not o?.Handler(x), whose .Handler is the delegate
                if (inv.Expression is MemberBindingExpressionSyntax && _model.GetSymbolInfo(inv.Expression, _ct).Symbol is IMethodSymbol)
                    return _binding + "?.(" + string.Join(", ", Arguments(operation, inv)) + ")";
                var target = inv.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Invoke" } ma ? ma.Expression : inv.Expression;
                return Wrap(Expr(target)) + "(" + string.Join(", ", Arguments(operation, inv)) + ")";
            }

            // A local function is a JavaScript function in the same scope, static or not.
            if (symbol.MethodKind == MethodKind.LocalFunction)
                return LocalFunction(symbol, inv) + "(" + string.Join(", ", Arguments(operation, inv)) + ")";
            if (Dropped(symbol)) return "undefined"; // (C# drops the call, and doesn't evaluate its arguments)

            if (symbol is { Name: "ReferenceEquals", ContainingType.SpecialType: SpecialType.System_Object } && ArgumentSyntaxFor(operation, 0) is { } one && ArgumentSyntaxFor(operation, 1) is { } two)
            {
                // ReferenceEquals(null, obj): whether there's an object.
                if ((IsNullLiteral(one) ? two : IsNullLiteral(two) ? one : null) is { } asked && _model.GetTypeInfo(asked, _ct).Type is { IsReferenceType: true }) return "(" + Wrap(Expr(asked)) + " == null)";
                // (An object that may be a boxed value is never the one a class of yours has.)
                var sides = new[] { one, two }.Where(x => !IsNullLiteral(x)).Select(x => _model.GetTypeInfo(x, _ct).Type).OfType<ITypeSymbol>().ToList();
                var known = sides.OfType<INamedTypeSymbol>().Any(t => t.TypeKind == TypeKind.Class && !IsString(t) && t.SpecialType != SpecialType.System_Object && IsDto(t));
                if (sides.FirstOrDefault(t => t.IsValueType || IsString(t) || t.SpecialType == SpecialType.System_Object && !known) is { } valued)
                    return Error(inv, $"references to '{valued.ToDisplayString()}' values can't be compared: JavaScript has only the values");
                return sides.Any(t => t is IArrayTypeSymbol || Gathered(t)) ? "($eid(" + Expr(one) + ") === $eid(" + Expr(two) + "))" : "((" + Expr(one) + " ?? null) === (" + Expr(two) + " ?? null))";
            }
            // n.CompareTo(n++): .NET passes where the number is, and reads it after the arguments; the script passes its value.
            if (symbol is { IsStatic: false, ReducedFrom: null, ContainingType.IsValueType: true } && inv.Expression is MemberAccessExpressionSyntax { Expression: var valueOf } && inv.ArgumentList.Arguments.Count > 0
                && (!IsAppCode(symbol.ContainingType) || symbol.IsImplicitlyDeclared) && _model.GetSymbolInfo(UnwrapParens(valueOf), _ct).Symbol is ILocalSymbol or IParameterSymbol or IFieldSymbol
                && _model.GetSymbolInfo(UnwrapParens(valueOf), _ct).Symbol is { } changed && inv.ArgumentList.DescendantNodes().OfType<IdentifierNameSyntax>().Any(x => x.Identifier.ValueText == changed.Name
                    && IsWritten(x.Parent is MemberAccessExpressionSyntax of && of.Name == x ? of : x) && SymbolEqualityComparer.Default.Equals(_model.GetSymbolInfo(x, _ct).Symbol, changed)))
                return Error(inv, $"an argument changes '{changed.Name}', which {symbol.Name} is called on; assign the argument to a local first");
            if (InExtensionBlock(symbol)) return ExtensionCall(symbol, symbol.IsStatic ? null : inv.Expression switch { MemberAccessExpressionSyntax ma => Expr(ma.Expression), MemberBindingExpressionSyntax => Binding + _binding, _ => null }, Arguments(operation, inv), inv);
            if (RemoteCall(symbol, operation, inv) is { } sent) return sent;
            if (RegexCall(symbol, operation, inv) is { } matched) return matched;
            if (JsonText(symbol, operation, inv) is { } json) return json;
            if (TimeCall(symbol, operation, inv) is { } timed) return timed;
            if (symbol.Name == "Format" && Format(symbol, operation, inv) is { } formatted0) return formatted0;
            if (DequeTry(symbol, operation, inv) is { } tried0) return tried0;
            if (ArrayMove(symbol, operation, inv) is { } moved) return moved;
            if (Everyday(symbol, operation, inv) is { } everyday) return everyday;
            if ((Hashing(symbol, inv) ?? DefaultComparer(symbol, inv) ?? ByOrder(symbol, inv)) is { } compared) return compared;
            if (Culture(symbol, operation, inv) is { } cultured) return cultured;
            // d.TryGetValue(k, out var v): v is the value, or TValue's default.
            if (symbol.Name == "TryGetValue" && symbol.Parameters.Length == 2 && symbol.Parameters[1].RefKind == RefKind.Out && symbol.ContainingType is { TypeArguments.Length: 2 } held
                && held.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.Dictionary<TKey, TValue>" or "System.Collections.Generic.IDictionary<TKey, TValue>" or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>"
                && inv.Expression is MemberAccessExpressionSyntax tried)
                return Wrap(Expr(tried.Expression)) + ".tryGet(" + (ArgumentSyntaxFor(operation, 0) is { } k ? Expr(k) : Error(inv, "unsupported argument")) + (OutTarget(ArgumentSyntaxFor(operation, 1), inv) is { Length: > 0 } outTo ? (IsStructDto(held.TypeArguments[1]) ? outTo.Substring(0, outTo.Length - 2) + Copy(held.TypeArguments[1], "$v") : outTo) : ", undefined") + ", " + Default(held.TypeArguments[1], inv) + ")";
            if (Interpolated(symbol, operation, inv) is { } appended) return appended;
            if (StandIn(symbol) is { } stands) return symbol.ReducedFrom is not null && inv.Expression is MemberBindingExpressionSyntax && operation is not null
                ? StandInCall(stands, Binding + _binding, Arguments(operation.Arguments.Where(a => a.Parameter?.Ordinal != 0), inv.ArgumentList), inv)
                : StandInCall(stands, symbol.IsStatic || symbol.ReducedFrom is not null ? null : inv.Expression switch { MemberAccessExpressionSyntax ma => Expr(ma.Expression), MemberBindingExpressionSyntax => Binding + _binding, _ => _self }, Arguments(operation, inv), inv);
            // One error, not another for each argument (the out variable, a NumberStyles).
            if (symbol.Parameters.Any(p => p.RefKind is RefKind.Out or RefKind.Ref) && !WrittenAgain(symbol.ContainingType) && IsFramework(symbol.ContainingType.ContainingNamespace?.ToDisplayString())) return Error(inv, NotInBrowser(symbol));

            if (Linq(symbol, operation, inv) is { } linq) return linq;
            // x.Ext(y) is Ext(x, y); in x?.Ext(y), x is the receiver bound, tested for null first.
            var boundExtension = symbol.ReducedFrom is not null && inv.Expression is MemberBindingExpressionSyntax && operation is not null;
            var args = boundExtension ? Arguments(operation!.Arguments.Where(a => a.Parameter?.Ordinal != 0), inv.ArgumentList) : Arguments(operation, inv);
            if (boundExtension)
            {
                args.Insert(0, _binding!);
                _guard = true;
            }
            string? self = null;
            if (!symbol.IsStatic || symbol.ReducedFrom is not null)
                self = inv.Expression switch
                {
                    MemberAccessExpressionSyntax ma => Wrap(Expr(ma.Expression)),
                    MemberBindingExpressionSyntax => Binding + _binding,
                    _ => null,
                };

            if (BuilderCall(symbol, self, args, operation, inv) is { } built) return built;
            var key = Key((symbol.ReducedFrom ?? symbol).OriginalDefinition);
            // By the culture's rules, the browser's language's (which are ICU's, as .NET's are).
            if (key is "string.CompareTo(string)") return CallTemplate("$collate($self({this}), {0})", self, args, inv);
            if (key is "string.Compare(string, string)") return CallTemplate("$collate({0}, {1})", self, args, inv);
            if (key is "string.Compare(string, string, bool)") return CallTemplate("$collate({0}, {1}, {2} ? 1 : 0)", self, args, inv);
            if (CultureFinds.TryGetValue(symbol.Name, out var how) && CultureSearch.Contains(key))
            {
                if (args.Count > 1 && symbol.Name == "LastIndexOf" || args.Count > 2) return Error(inv, "searching from a start by the current culture's rules isn't supported here; pass StringComparison.Ordinal or OrdinalIgnoreCase, or search a Substring");
                return CallTemplate("$cfind({this}, {0}, " + how + ", 0" + (args.Count > 1 ? ", {1})" : ")"), self, args, inv);
            }
            // The StringComparison overloads: Ordinal and OrdinalIgnoreCase, which JavaScript can do exactly.
            if (Comparisons.TryGetValue(key, out var forms))
            {
                var comparison = operation?.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == symbol.Parameters.Length - 1);
                var ignoreCase = comparison?.Value.ConstantValue is { HasValue: true, Value: int c } ? c switch { 4 => false, 5 => true, _ => (bool?)null } : null;
                string? ByCulture(string text) => (symbol.Name, args.Count - 1) switch
                {
                    ("Compare", 2) => "$collate({0}, {1}, " + text + ")",
                    ("Equals", 2) => "($collate({0}, {1}, " + text + ") === 0)",
                    ("Equals", 1) => "($collate($self({this}), {0}, " + text + ") === 0)",
                    ("Contains", 1) => "($cfind({this}, {0}, 0, " + text + ") >= 0)",
                    ("IndexOf", 2) => "$cfind({this}, {0}, 0, " + text + ", {1})",
                    (var name, 1) when CultureFinds.TryGetValue(name, out var way) => "$cfind({this}, {0}, " + way + ", " + text + ")",
                    _ => null,
                };
                if (ignoreCase is null)
                {
                    if (comparison?.Value.ConstantValue is { HasValue: true, Value: int culture and >= 0 and <= 3 })
                    {
                        if (ByCulture(culture.ToString(CultureInfo.InvariantCulture)) is not { } way0) return Error(inv, "this overload isn't supported by a culture's rules; pass StringComparison.Ordinal or OrdinalIgnoreCase");
                        args.RemoveAt(args.Count - 1);
                        return CallTemplate(way0, self, args, inv);
                    }
                    // (Known when it runs.)
                    var kind = "{" + (args.Count - 1).ToString(CultureInfo.InvariantCulture) + "}";
                    if (comparison?.Value.ConstantValue.HasValue != false || ByCulture(kind) is not { } byRules) return Error(comparison?.Syntax ?? inv, "the StringComparison of this overload must be a constant");
                    return CallTemplate("($oneOf(" + kind + ") === 4 ? " + forms.Ordinal + " : " + kind + " === 5 ? " + forms.IgnoreCase + " : " + byRules + ")", self, args, inv);
                }
                args.RemoveAt(args.Count - 1);
                return CallTemplate(ignoreCase.Value ? forms.IgnoreCase : forms.Ordinal, self, args, inv);
            }

            if (self is not null && inv.Expression is MemberBindingExpressionSyntax && _bindingType is not null && Underlying(_bindingType) is { } boundType
                && ByType(symbol, new IInvocationOperationView(inv, null, _binding!, inv.ArgumentList.Arguments.FirstOrDefault()?.Expression, boundType)) is { } boundTyped)
            {
                _guard = true;
                return boundTyped;
            }
            if (self is not null && inv.Expression is MemberAccessExpressionSyntax { Expression: var receiver }
                && ByType(symbol, new IInvocationOperationView(inv, receiver, self, inv.ArgumentList.Arguments.FirstOrDefault()?.Expression)) is { } typed) return typed;
            if (MethodTemplate(symbol, inv) is { } template)
            {
                foreach (var index in MustBeDefault(symbol))
                    if (operation is not null && operation.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == index) is { } arg
                        && arg.ArgumentKind != ArgumentKind.DefaultValue && !(arg.Value.ConstantValue is { HasValue: true, Value: 0 }))
                        Error(arg.Syntax, "only the default value is supported for this argument");
                if (template.Contains("{vdefault}"))
                    template = template.Replace("{vdefault}", Default(((INamedTypeSymbol)(symbol.ReducedFrom is not null ? symbol.ReceiverType! : symbol.Parameters[0].Type)).TypeArguments[1], inv));
                switch (Key((symbol.ReducedFrom ?? symbol).OriginalDefinition))
                {
                    // A struct is copied into each place.
                    case "System.Array.Fill(T[], T)" when ElementType(symbol.Parameters[0].Type) is { } filled && IsStructDto(filled):
                        template = "(($a, $x) => { for (let $i = 0; $i < $a.length; $i++) $a[$i] = " + Copy(filled, "$x") + "; })($notNull({0}, \"array\"), {1})";
                        break;
                    // A struct value comes out as a copy.
                    case var got when got.StartsWith("System.Collections.Generic.CollectionExtensions.GetValueOrDefault(", StringComparison.Ordinal)
                                      && ((INamedTypeSymbol)(symbol.ReducedFrom is not null ? symbol.ReceiverType! : symbol.Parameters[0].Type)).TypeArguments[1] is { } gotType && IsStructDto(gotType):
                        template = Copy(gotType, template);
                        break;
                    // .NET finds values with their default equality.
                    case "System.Collections.Generic.Dictionary<TKey, TValue>.ContainsValue(TValue)":
                        if (ByValue(symbol.ContainingType.TypeArguments[1]) is { } valued) return Error(inv, valued);
                        if (EqualityKey(symbol.ContainingType.TypeArguments[1]) is { } valueKey) template = "{this}.hasValue({0}, " + valueKey + ")";
                        break;
                }
                if (template.Contains("{copy}") || template.Contains("{default}") || template.Contains("{copies}"))
                {
                    // A list's T, or an Array method's array's items: a struct's are copies, given to the predicate and returned.
                    var item = (symbol.IsStatic ? ElementType(symbol.Parameters[0].Type) : symbol.ContainingType.TypeArguments[0])!;
                    var copy = IsStructDto(item) ? "$v => " + Copy(item, "$v") : "undefined";
                    template = template.Replace("{copy}", copy).Replace("{copies}", IsStructDto(item) ? ".map(" + copy + ")" : "").Replace("{default}", Default(item, inv));
                    if (symbol.Name is "Find" or "FindLast" && IsStructDto(item)) template = Copy(item, template);
                }
                switch (Key((symbol.ReducedFrom ?? symbol).OriginalDefinition))
                {
                    // With options other than None, by .NET's steps (see $split).
                    case "string.Split(char, System.StringSplitOptions)" or "string.Split(char[], System.StringSplitOptions)" or "string.Split(string, System.StringSplitOptions)"
                        when operation?.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == 1) is { } options && options.ArgumentKind != ArgumentKind.DefaultValue && !(options.Value.ConstantValue is { HasValue: true, Value: 0 }):
                        template = symbol.Parameters[0].Type is IArrayTypeSymbol ? "$split({this}, {0}, 2147483647, {1})"
                            : IsString(symbol.Parameters[0].Type) ? "$split({this}, [{0}], 2147483647, {1}, true)" : "$split({this}, [{0}], 2147483647, {1})";
                        break;
                    // Structs are copied into and out of a list, as .NET does.
                    case "System.Collections.Generic.List<T>.AddRange(System.Collections.Generic.IEnumerable<T>)" when args.Count == 1:
                        if (IsStructDto(symbol.ContainingType.TypeArguments[0])) template = "$addRange({this}, {0}, $v => " + Copy(symbol.ContainingType.TypeArguments[0], "$v") + ")";
                        break;
                    case "System.Collections.Generic.List<T>.ToArray()":
                        if (IsStructDto(symbol.ContainingType.TypeArguments[0]))
                            template = "{this}.map($v => " + Copy(symbol.ContainingType.TypeArguments[0], "$v") + ")";
                        break;
                    // The value as .NET writes it ("True", 1E+21, null as ""), not JavaScript's console form of it.
                    case var line when line.StartsWith("System.Console.WriteLine(", StringComparison.Ordinal) && args.Count == 1 && inv.ArgumentList.Arguments.Count == 1:
                        args[0] = Text(inv.ArgumentList.Arguments[0].Expression);
                        break;
                    // Items that aren't text are written as .NET writes them ("True", the culture's numbers, null as "").
                    case var join when join.StartsWith("string.Join(", StringComparison.Ordinal) && args.Count == 2:
                        var joined = symbol.Parameters[1].Type switch
                        {
                            IArrayTypeSymbol a => a.ElementType,
                            INamedTypeSymbol { TypeArguments.Length: 1 } n => n.TypeArguments[0],
                            _ => null,
                        };
                        // A null separator is none; null items are .NET's ArgumentNullException, named by the parameter.
                        template = "$join({0}, {1}, " + Str(symbol.Parameters[1].Name) + ")";
                        if (joined?.SpecialType == SpecialType.System_Object && ArgumentSyntaxFor(operation, 1) is { } array && _model.GetTypeInfo(array, _ct).Type is IArrayTypeSymbol { ElementType: { IsReferenceType: true } items }) joined = Closed(items);
                        if (joined is null || IsString(joined) || IsChar(joined)) break;
                        // Items written out (params): each as its own type writes itself (a float, an enum constant...).
                        // (params T[] or params ReadOnlySpan<T>: the items are the arguments after the separator.)
                        if (operation?.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == 1) is { ArgumentKind: not (ArgumentKind.Explicit or ArgumentKind.DefaultValue) })
                        {
                            args[1] = "[" + string.Join(", ", inv.ArgumentList.Arguments.Skip(1).Where(x => x.NameColon is null).Select(x => Text(x.Expression))) + "]";
                            break;
                        }
                        if (!IsNumeric(joined) && !IsWide(Underlying(joined)) && !IsBool(joined))
                        {
                            if (TextOf(joined) is not { Write: { } writeItem }) return Error(inv, TextOf(joined).Why!);
                            template = "$join({0}, {1}, " + Str(symbol.Parameters[1].Name) + ", " + writeItem + ")";
                            break;
                        }
                        template = "$join({0}, {1}, " + Str(symbol.Parameters[1].Name) + ", " + (IsFloat(joined) || IsWide(Underlying(joined)) ? NumberText(joined) : "$text") + ")";
                        break;
                    // .NET finds structs and records by value; JavaScript's includes and indexOf, by reference.
                    case "System.Collections.Generic.List<T>.Sort()":
                        var sorted = Closed(symbol.ContainingType.TypeArguments[0]);
                        // (Text by the culture's order.)
                        if (IsWide(Underlying(sorted)) || IsTime(sorted) || IsString(sorted) || IsTuple(sorted) && Ordered(sorted, false) is null || OwnCompare(sorted) is not null)
                        {
                            if (OwnOrder(sorted) is { } order) template = "$sort({this}, " + order + ")";
                            break;
                        }
                        if (!IsNumeric(sorted) && !IsBool(sorted) && !IsChar(sorted) && Underlying(sorted)?.TypeKind != TypeKind.Enum)
                            return Error(inv, $"Sort() orders '{sorted.ToDisplayString()}' by its own .NET code; pass a comparison: (a, b) => a.X.CompareTo(b.X)");
                        if (IsFloatingPoint(sorted)) template = "$sort({this}, $compare, undefined, false, true)";
                        break;
                    case "System.Collections.Generic.List<T>.Sort(System.Collections.Generic.IComparer<T>)":
                    {
                        var of = Closed(symbol.ContainingType.TypeArguments[0]);
                        var by = ArgumentSyntaxFor(operation, 0);
                        if ((by is null || IsNullLiteral(by) ? Ordered(of, false) is null ? DefaultOf(of, false) : null : Comparer(by, symbol.Parameters[0].Type)) is { } sorts) template = "$sort({this}, " + sorts + ")";
                        else return Error(inv, "this comparer can't be used here; pass a comparison: (a, b) => ...");
                        break;
                    }
                    case "System.Collections.Generic.List<T>.Sort(int, int, System.Collections.Generic.IComparer<T>)":
                    case "System.Array.Sort(T[], int, int)": case "System.Array.Sort(T[], int, int, System.Collections.Generic.IComparer<T>)":
                    {
                        var fixedSize = symbol.IsStatic;
                        var of = Closed(fixedSize ? symbol.TypeArguments[0] : symbol.ContainingType.TypeArguments[0]);
                        var by = fixedSize && symbol.Parameters.Length == 3 ? null : ArgumentSyntaxFor(operation, fixedSize ? 3 : 2);
                        var usual = by is null || IsNullLiteral(by);
                        if ((usual ? Ordered(of, false) is null ? DefaultOf(of, false) : null : Comparer(by!, symbol.Parameters[fixedSize ? 3 : 2].Type)) is not { } sorts) return Error(inv, "this comparer can't be used here; sort a GetRange(index, count) with a comparison: (a, b) => ...");
                        template = (fixedSize ? "$sortPart($notNull({0}, \"array\"), {1}, {2}, " : "$sortPart({this}, {0}, {1}, ") + sorts + (usual && IsFloatingPoint(of) ? ", true" : "") + ")";
                        break;
                    }
                    case "System.Collections.Generic.List<T>.Sort(System.Comparison<T>)":
                        // (The message for a comparison that contradicts itself names its type.)
                        template = template.Substring(0, template.Length - 1) + ", " + Str(ClrTypeName(symbol.ContainingType.TypeArguments[0])) + ")";
                        // (A struct's comparison gets copies.)
                        if (IsStructDto(symbol.ContainingType.TypeArguments[0]))
                            template = template.Replace("$notNull({0}, \"comparison\")", "(($f) => ($a, $b) => $f(" + Copy(symbol.ContainingType.TypeArguments[0], "$a") + ", " + Copy(symbol.ContainingType.TypeArguments[0], "$b") + "))($notNull({0}, \"comparison\"))");
                        break;
                    case "System.Collections.Generic.Queue<T>.Peek()" or "System.Collections.Generic.Stack<T>.Peek()" when IsStructDto(symbol.ContainingType.TypeArguments[0]):
                        template = Copy(symbol.ContainingType.TypeArguments[0], template);
                        break;
                    case "System.Collections.Generic.Queue<T>.ToArray()" or "System.Collections.Generic.Stack<T>.ToArray()" when IsStructDto(symbol.ContainingType.TypeArguments[0]):
                        template += ".map($v => " + Copy(symbol.ContainingType.TypeArguments[0], "$v") + ")";
                        break;
                    case "System.Collections.Generic.Queue<T>.Contains(T)":
                    case "System.Collections.Generic.Stack<T>.Contains(T)":
                        if (ByValue(symbol.Parameters[0].Type) is { } uncompared) return Error(inv, uncompared);
                        template = "$qContains({this}, {0}, " + (EqualityKey(symbol.Parameters[0].Type) ?? "undefined") + ")";
                        break;
                    case "System.Collections.Generic.List<T>.Remove(T)":
                    case "System.Collections.Generic.List<T>.Contains(T)":
                    case "System.Collections.Generic.List<T>.IndexOf(T)":
                    case "System.Collections.Generic.List<T>.LastIndexOf(T)":
                    case "System.Array.IndexOf(T[], T)":
                    case "System.Array.LastIndexOf(T[], T)":
                        if (ByValue(symbol.Parameters[symbol.Parameters.Length - 1].Type) is { } byValue) return Error(inv, byValue);
                        if (EqualityKey(symbol.Parameters[symbol.Parameters.Length - 1].Type) is { } itemKey)
                        {
                            var found = (symbol.IsStatic ? "$notNull({0}, \"array\"), {1}, " : "{this}, {0}, ") + itemKey;
                            template = symbol.Name switch
                            {
                                "Remove" => "$vRemove(" + found + ")",
                                "Contains" => "($vIndex(" + found + ") >= 0)",
                                "LastIndexOf" => "$vIndex(" + found + ", true)",
                                _ => "$vIndex(" + found + ")",
                            };
                        }
                        break;
                }
                // A JSON body is what .NET writes of it (see JsonWrite).
                if (symbol.ContainingType.ToDisplayString() == "Blazor.AutoGen.Browser.Http" && symbol.Name == "PostJson" && args.Count > 1
                    && ArgumentSyntaxFor(operation, 1) is { } body && !IsNullLiteral(body))
                {
                    // (Without its type, what's sent can't be checked: a [JsonIgnore]d property would go out.)
                    if (_model.GetTypeInfo(body, _ct).Type is not { } bodyType) return Error(body, "assign it to a local of its type first: its branches have none in common, and JSON is written by type");
                    _wide = false;
                    if (JsonWrite(Closed(bodyType), body, true) is { } writer) args[1] = writer + "(" + args[1] + ")";
                    if (_wide) template = template.Replace("JSON.stringify(", "$stringify(");
                }
                var call = CallTemplate(template, self, args, inv);
                // JSON read as T (see JsonShape).
                // (With a long or a decimal in it, from the text: JSON.parse would round it.)
                return JsonRead(symbol) is { } read && JsonShape(Closed(read), inv) is { } shape ? "$json(" + (_wide ? Regex.Replace(call, @"([$\w.()]+)\.json\(\)", "$1.text().then($$raw)") : call) + ", " + shape + ")" : FromBrowser(call, symbol, inv);
            }
            if ((symbol.IsStatic || symbol.ReducedFrom is not null) && IsClientOnly(symbol.ContainingType))
            {
                if (NoScript(symbol, inv) is { } missing) return missing;
                return Ref(symbol, inv) + "(" + string.Join(", ", args) + ")";
            }
            if (!symbol.IsStatic && IsBrowserType(symbol.ContainingType) && self is not null)
                return FromBrowser(CallTemplate("{this}." + Camel(symbol.Name) + "(" + string.Join(", ", args.Select((_, i) => "{" + i + "}")) + ")", self, args, inv), symbol, inv);
            // text.Shorten(5), an extension method of a static class of the app's.
            if (symbol.ReducedFrom is not null && IsPartOf(symbol.ContainingType)) return OwnMethod(symbol.GetConstructedReducedFrom() ?? symbol.ReducedFrom, inv) is { } extends ? extends + "(" + string.Join(", ", args) + ")" : "undefined";
            if (OwnCall(symbol, self, args, inv) is { } own) return own;
            // (Interlocked, Tuple.Create: a static class of the framework's, written again.)
            if (symbol.IsStatic && symbol.ContainingType.IsStatic && WrittenAgain(symbol.ContainingType)) return OwnMethod(symbol, inv) is { } again ? again + "(" + string.Join(", ", args) + ")" : "undefined";
            return Error(inv, NotInBrowser(symbol));
        }

        // ---------------------------------------------------------------- LINQ

        // Why a value can't be enumerated: a class of the app's with a GetEnumerator of its own is an object here. Null when it can.
        private string? OwnSequence(ITypeSymbol? type, ITypeSymbol? seenAs = null) => CanOwn && Underlying(type) is INamedTypeSymbol { TypeKind: TypeKind.Class } own && IsDto(own) && Source(own).Length > 0 && Enumerates(own) is not null
            && !(seenAs is not null && (IsListLike(seenAs) || IsDictionary(seenAs))) || StructSequence(type) is not null && !(seenAs is not null && (IsListLike(seenAs) || IsDictionary(seenAs))) ? null : Underlying(type) is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } t && IsAppCode(t)
            && (t.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_Collections_IEnumerable) || Bases(t).Any(b => b.GetMembers("GetEnumerator").Length > 0))
                ? $"'{t.Name}' enumerates itself with code of its own, which JavaScript doesn't call here; pass it as an IEnumerable<T>, or give it a method that returns one" : null;

        // System.Linq.Enumerable, by the runtime's $q helpers (see ClientOnly): lazy where .NET is, so a query runs its
        // source again each time it is enumerated, and with .NET's exceptions. What JavaScript can't do as .NET does
        // (order text by the culture, find structs by value, test types) is refused. Null where it isn't Enumerable's.
        private string? Linq(IMethodSymbol symbol, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            var d = (symbol.ReducedFrom ?? symbol).OriginalDefinition;
            // C# 14 binds array.Contains(x) and array.SequenceEqual(other) to MemoryExtensions' span overloads, which do
            // what Enumerable's do (the items' default equality, or the comparer passed), and lets arrays call its IndexOf,
            // LastIndexOf, StartsWith, EndsWith and Sort. A span here is an array (a null one is empty), or a string's chars.
            var span = d.ContainingType.ToDisplayString() == "System.MemoryExtensions"
                       && d.Name is "Contains" or "SequenceEqual" or "IndexOf" or "LastIndexOf" or "StartsWith" or "EndsWith" or "Sort"
                       && d.Parameters.FirstOrDefault() is { } spanned && IsSpan(spanned.Type);
            // Array.Sort(array), (array, comparison) and (array, comparer) sort as a span's Sort does (a null array throws).
            var arraySort = d.ContainingType.ToDisplayString() == "System.Array" && d.Name == "Sort" && d.IsGenericMethod && d.Parameters.Length is 1 or 2
                            && d.Parameters[0].Type is IArrayTypeSymbol;
            span |= arraySort;
            if (d.ContainingType.ToDisplayString() != "System.Linq.Enumerable" && !span) return null;
            if (operation is null) return Error(inv, "the call can't be resolved");
            var m = operation.TargetMethod;
            if (m.ReducedFrom is not null) m = m.GetConstructedReducedFrom() ?? m;
            var ps = m.Parameters;
            var name = d.Name;

            static bool IsComparerType(ITypeSymbol t) => t.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IComparer<T>" or "System.Collections.Generic.IEqualityComparer<T>";
            // (By the definition's parameter: Sort's comparer is a TComparer, constrained to be one.)
            bool IsComparer(IParameterSymbol p) => IsComparerType(p.Type)
                || p.Ordinal < d.Parameters.Length && d.Parameters[p.Ordinal].Type is ITypeParameterSymbol tp && tp.ConstraintTypes.Any(IsComparerType);
            ITypeSymbol? ItemType(ITypeSymbol? t) => IsString(t) ? _compilation.GetSpecialType(SpecialType.System_Char) : ElementType(t);
            static bool IsSequence(ITypeSymbol t) => t is IArrayTypeSymbol || t.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T;
            static IMethodSymbol? Invoke(ITypeSymbol t) => (t as INamedTypeSymbol)?.DelegateInvokeMethod;

            // A comparer: StringComparer.Ordinal ("", a string's own order and equality) or OrdinalIgnoreCase ("ci"); null, the default.
            string? comparer = null, equality = null, order = null; // ("=": the app's own, as a function: see Comparer)
            // (Only one passed: C# 14's span Contains has an optional comparer, null when left out.)
            foreach (var a in operation.Arguments.Where(a => a.Parameter is not null && IsComparer(a.Parameter) && a.ArgumentKind == ArgumentKind.Explicit))
            {
                if (Written(a) is not { } e || IsNullLiteral(e)) continue;
                var property = _model.GetSymbolInfo(e, _ct).Symbol is IPropertySymbol p ? p.ContainingType.ToDisplayString() + "." + p.Name : null;
                comparer = property switch { "System.StringComparer.Ordinal" => "", "System.StringComparer.OrdinalIgnoreCase" => "ci", _ => null };
                if (comparer is null && a.Parameter!.Type.OriginalDefinition.ToDisplayString() is not "System.Collections.Generic.IEqualityComparer<T>")
                    comparer = property switch { "System.StringComparer.CurrentCulture" => "0", "System.StringComparer.CurrentCultureIgnoreCase" => "1", "System.StringComparer.InvariantCulture" => "2", "System.StringComparer.InvariantCultureIgnoreCase" => "3", _ => null };
                if (comparer is null && Comparer(e, a.Parameter!.Type) is { } written) { comparer = "="; (a.Parameter.Type.OriginalDefinition.Name == "IEqualityComparer" ? ref equality : ref order) = written; }
                if (comparer is null) return Error(e, "only a StringComparer can be passed here (to tell equal texts, only Ordinal and OrdinalIgnoreCase): another comparer is .NET code");
            }

            // The arguments by parameter, comparers left out. Through ?. (list?.Count()), the source is the bound receiver.
            var bound = symbol.ReducedFrom is not null && inv.Expression is MemberBindingExpressionSyntax;
            var passed = operation.Arguments.Where(a => a.Parameter is not null && !IsComparer(a.Parameter) && !(bound && a.Parameter.Ordinal == 0)).ToList();
            foreach (var a in passed)
                if (Written(a) is { } from && OwnSequence(_model.GetTypeInfo(from, _ct).Type) is { } own) return Error(from, own);
            // (A range, or ^1, is read where it's used.)
            static bool Ranged(IArgumentOperation a) => Written(a) is { } x && UnwrapParens(x) is RangeExpressionSyntax or PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.IndexExpression };
            var translated = passed.Any(Ranged) ? passed.Select(a => Ranged(a) ? "0" : Written(a) is { } x ? Value(x) : "undefined").ToList() : Arguments(passed, inv.ArgumentList);
            var code = new string?[ps.Length];
            var ordinals = passed.Select(a => a.Parameter!.Ordinal).OrderBy(o => o).ToList();
            for (var k = 0; k < ordinals.Count; k++) code[ordinals[k]] = translated[k];
            if (bound)
            {
                code[0] = _binding;
                _guard = true; // used as a value: ConditionalAccess tests it for null first
            }
            // A null array is an empty span (null.Contains(x) is false).
            if (span)
                for (var i = 0; i < ps.Length; i++)
                    if (code[i] is { } spanCode && IsSpan(ps[i].Type) && !(i == 0 && bound) && !spanCode.EndsWith(" ?? [])", StringComparison.Ordinal)) code[i] = "(" + Wrap(spanCode) + " ?? [])";
            if (arraySort && code[0] is { } sortedArray) code[0] = "$notNull(" + sortedArray + (ps.Length == 2 && ps[1].Type is IArrayTypeSymbol ? ", \"keys\")" : ", \"array\")");
            // Struct items are copies, as .NET's are: a sequence's as they're read, and a delegate's arguments. An operator
            // that returns one item copies that instead, and reads its source as it is (a list stays a list: ElementAt's
            // message, Last's order).
            var returnsItem = !m.ReturnsVoid && IsStructDto(m.ReturnType) && !IsSequence(m.ReturnType);
            // (An array that's itself an item, all.Contains(line), rows.Append(line), is passed as it is: a reference.)
            for (var i = 0; i < ps.Length; i++)
            {
                if (code[i] is null) continue;
                if (IsSequence(ps[i].Type) && !(i < d.Parameters.Length && d.Parameters[i].Type is ITypeParameterSymbol) && ItemType(ps[i].Type) is { } item && IsStructDto(item) && !(returnsItem && i == 0) && !(arraySort && i == 0))
                    code[i] = "$qCopies(" + code[i] + ", $v => " + Copy(item, "$v") + ")";
                else if (Invoke(ps[i].Type) is { } invoke && invoke.Parameters.Any(x => IsStructDto(x.Type)))
                    code[i] = "$qCopying(" + code[i] + ", [" + string.Join(", ", invoke.Parameters.Select(x => IsStructDto(x.Type) ? "$v => " + Copy(x.Type, "$v") : "null")) + "])";
            }

            var source = ps.Length > 0 && ItemType(ps[0].Type) is { } itemType ? Closed(itemType) : null;
            // A dictionary is a JSON object here, not a sequence of pairs (as foreach over one is refused).
            var given = bound ? _bindingType : operation.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == 0) is { } first && Written(first) is { } e0 ? _model.GetTypeInfo(e0, _ct).Type : null;
            if (given is not null && !IsRegex(given, "GroupCollection") && IsDictionary(given) && UnreadDictionary(given) is { } unread) return Error(inv, unread);
            string Arg(int i) => i < code.Length && code[i] is { } c ? c : "undefined";
            string Call(string helper, params string[] a)
            {
                var list = a.ToList();
                while (list.Count > 1 && list[list.Count - 1] == "undefined") list.RemoveAt(list.Count - 1);
                return helper + "(" + string.Join(", ", list) + ")";
            }
            // The predicate or selector (the parameter that is a delegate), and an OrDefault's default value.
            // (By the method's definition: in funcs.FirstOrDefault(f), f is a TSource, the default, though it's a delegate.)
            var dps = d.Parameters;
            var fn = Enumerable.Range(1, Math.Max(ps.Length - 1, 0)).Where(i => Invoke(dps[i].Type) is not null).Select(i => (int?)i).FirstOrDefault();
            var value = Enumerable.Range(1, Math.Max(ps.Length - 1, 0)).Where(i => Invoke(dps[i].Type) is null && !IsComparer(ps[i])).Select(i => (int?)i).FirstOrDefault();
            ITypeSymbol? Returned(int? i) => i is { } at ? Invoke(ps[at].Type)?.ReturnType is { } made ? Closed(made) : null : null;
            string OrDefault() => name.EndsWith("OrDefault", StringComparison.Ordinal) ? "[" + (value is { } v ? Arg(v) : Default(source, inv)) + "]" : "undefined";
            string Flag(bool b) => b ? "true" : "false";
            ITypeSymbol? ordered = null; // what the operator orders by: decimals have an order of their own
            string Order() => comparer switch { "=" => order ?? "undefined", "" => "$ordinal", "ci" => "($a, $b) => $ordinal($a, $b, true)", { Length: 1 } => "($a, $b) => $collate($a, $b, " + comparer + ")", _ => OwnOrder(ordered) ?? "undefined" };
            string? Equality() => source is null ? null : Unlike(source);
            string? Unlike(ITypeSymbol type) => equality is not null ? null : ByValue(type);
            string Key() => KeyOf(source);
            string KeyOf(ITypeSymbol? type) => equality ?? (comparer == "ci" ? "$ci" : EqualityKey(type) ?? "undefined"); // (what two equal values share)

            var result = span && name is not ("Contains" or "SequenceEqual") ? SpanOp() : Op();
            return returnsItem ? Copy(m.ReturnType, result) : result;

            // MemoryExtensions' own: the searches as Contains finds, and Sort as List.Sort orders (in place, by .NET's steps).
            string SpanOp()
            {
                if (name == "Sort")
                {
                    if (ps.Length == 2 && ps[0].Type is IArrayTypeSymbol && ps[1].Type is IArrayTypeSymbol && !IsFloatingPoint(source))
                        return Ordered(source!, false) is { } unordered ? Error(inv, unordered) : "$sortKeys(" + Arg(0) + ", " + Arg(1) + ", " + (OwnOrder(source) ?? "$compare") + ")";
                    if (ps.Length > 1 && (IsSpan(ps[1].Type) || ps[1].Type is IArrayTypeSymbol)) return Error(inv, "sorting keys and items together isn't supported; sort items that hold their key, by a comparison");
                    var sorted = source!;
                    if (ps.Length > 1 && Invoke(ps[1].Type) is not null)
                        return "$sort(" + Arg(0) + ", $notNull(" + Arg(1) + ", \"comparison\"), " + Str(ClrTypeName(sorted)) + ", true)";
                    if (comparer is null && ps.Length > 1) return Error(inv, "only StringComparer.Ordinal and StringComparer.OrdinalIgnoreCase can be passed here: another comparer is .NET code");
                    if (Ordered(sorted, comparer is not null) is { } why) return Error(inv, why + "; or pass a comparison: (a, b) => ...");
                    return "$sort(" + Arg(0) + ", " + (comparer is null ? (OwnOrder(sorted) ?? "$compare") : Order()) + ", undefined, true" + (comparer is null && IsFloatingPoint(sorted) ? ", true)" : ")");
                }
                if (Equality() is { } byValue) return Error(inv, byValue);
                var how = name switch { "IndexOf" => "0", "LastIndexOf" => "1", "StartsWith" => "2", _ => "3" };
                return Call("$qFind", Arg(0), Arg(1), how, Flag(IsSpan(ps[1].Type)), Key());
            }

            string Op()
            {
                switch (name)
                {
                    case "Select":
                        // (Select with an index: .NET reads its source as a sequence, see $qSelect.)
                        return Call("$qSelect", Arg(0), Arg(1), Invoke(ps[1].Type)?.Parameters.Length == 2 ? "1" : "undefined");
                    case "Where": case "TakeWhile": case "SkipWhile": case "All":
                        return Call("$q" + name, Arg(0), Arg(1));
                    case "SelectMany":
                        return Call("$qSelectMany", Arg(0), Arg(1), Arg(2));
                    case "TakeLast": case "SkipLast":
                        return Call("$qFromEnd", Arg(0), Arg(1), Flag(name == "SkipLast"));
                    case "Take": case "Skip":
                        if (ps[1].Type.SpecialType != SpecialType.System_Int32)
                            return passed.Select(Written).OfType<ExpressionSyntax>().Select(UnwrapParens).OfType<RangeExpressionSyntax>().FirstOrDefault() is { } part
                                ? "$qTakeRange(" + Arg(0) + ", " + Bound(part.LeftOperand, true) + ", " + Bound(part.RightOperand, false) + ")" : Error(inv, $"{name} of a Range held in a variable isn't supported; write the range in the call");
                        return Call("$q" + name, Arg(0), Arg(1));
                    case "Concat": case "Zip" when ps.Length == 3 && Invoke(ps[2].Type) is not null:
                        return Call("$q" + name, Arg(0), Arg(1), Arg(2));
                    case "Zip":
                        if (IsSequence(ps[ps.Length - 1].Type) && ps.Length == 3) return "$qZip($qZip(" + Arg(0) + ", " + Arg(1) + ", ($a, $b) => [$a, $b]), " + Arg(2) + ", ($p, $c) => ({ Item1: $p[0], Item2: $p[1], Item3: $c }), \"third\")";
                        return Call("$qZip", Arg(0), Arg(1), "($a, $b) => ({ Item1: $a, Item2: $b })");
                    case "Index":
                        return Call("$qSelect", Arg(0), "($v, $i) => ({ Item1: $i, Item2: $v })", "1");
                    case "Append": case "Prepend":
                        return Call("$qAppend", Arg(0), Arg(1), Flag(name == "Prepend"));
                    case "Reverse":
                        return Call("$qReverse", Arg(0));
                    case "DefaultIfEmpty":
                        return Call("$qDefaultIfEmpty", Arg(0), "[" + (ps.Length > 1 ? Arg(1) : Default(source, inv)) + "]");
                    // (A dictionary finds a pair by its key, as its comparer does.)
                    case "Contains" when ps.Length == 2 && given is not null && IsHash(given) && source is INamedTypeSymbol held && IsPair(held) && PairFound("$d", "$p", held) is { } found:
                        return "(($d, $p) => " + found + ")($notNull(" + Arg(0) + ", \"source\"), " + Arg(1) + ")";
                    case "Distinct": case "Contains": case "SequenceEqual":
                        if (name == "SequenceEqual" && equality is null && comparer is null && source is not null && IsObject(source)) return Call("$q" + name, Arg(0), Arg(1), "$uniq(() => 0, $oeq)");
                        if (Equality() is { } byValue) return Error(inv, byValue);
                        return name == "Distinct" ? Call("$qDistinct", Arg(0), Key()) : name == "Contains" && comparer is null && !span ? Call("$qContains", Arg(0), Arg(1), Key(), "1") : Call("$q" + name, Arg(0), Arg(1), Key());
                    case "OrderBy": case "OrderByDescending": case "ThenBy": case "ThenByDescending": case "Order": case "OrderDescending":
                    {
                        var key = name.StartsWith("Order", StringComparison.Ordinal) && !name.StartsWith("OrderBy", StringComparison.Ordinal) ? source : Returned(fn);
                        if (key is not null && Ordered(key, comparer is not null) is { } why) return Error(inv, why);
                        ordered = key;
                        var selector = fn is null ? "$v => $v" : Arg(fn.Value);
                        return Call(name.StartsWith("Then", StringComparison.Ordinal) ? "$qThenBy" : "$qOrderBy", Arg(0), selector, Flag(name.EndsWith("Descending", StringComparison.Ordinal)), Order());
                    }
                    case "AsEnumerable":
                        return Arg(0);
                    case "ToList": case "ToArray":
                        return Call("$q" + name, Arg(0));
                    case "LongCount":
                        return "BigInt(" + Call("$qCount", Arg(0), fn is { } counts ? Arg(counts) : "undefined") + ")";
                    case "Count": case "Any":
                        return Call("$q" + name, Arg(0), fn is { } f ? Arg(f) : "undefined");
                    case "First": case "FirstOrDefault": case "Last": case "LastOrDefault": case "Single": case "SingleOrDefault":
                        return Call("$q" + name.Replace("OrDefault", ""), Arg(0), fn is { } p ? Arg(p) : "undefined", OrDefault());
                    case "ElementAt": case "ElementAtOrDefault":
                        if (ps[1].Type.SpecialType != SpecialType.System_Int32)
                            return passed.Select(Written).OfType<ExpressionSyntax>().Select(UnwrapParens).OfType<PrefixUnaryExpressionSyntax>().FirstOrDefault(x => x.IsKind(SyntaxKind.IndexExpression)) is { } last
                                ? "$qAtEnd(" + Arg(0) + ", " + Expr(last.Operand) + (name == "ElementAt" ? "" : ", [" + Default(source, inv) + "]") + ")" : Error(inv, $"{name} of an Index held in a variable isn't supported; write ^ and the number in the call");
                        return Call("$qElementAt", Arg(0), Arg(1), name == "ElementAt" ? "undefined" : "[" + Default(source, inv) + "]");
                    case "Sum": case "Average":
                    {
                        var of = fn is null ? source : Returned(fn);
                        if (Underlying(of)?.SpecialType is SpecialType.System_Int64 or SpecialType.System_Decimal)
                            return name == "Average" ? Call("$wsum", Arg(0), fn is { } w ? Arg(w) : "undefined", Flag(IsDecimalType(of)), Flag(IsNullable(of))) : Call(IsDecimalType(of) ? "$dsum" : "$lsum", fn is { } each ? new[] { Arg(0), Arg(each) } : new[] { Arg(0) });
                        var kind = Underlying(of)?.SpecialType switch { SpecialType.System_Int32 => "1", SpecialType.System_Single => "2", SpecialType.System_Double => "0", _ => null };
                        if (kind is null) return Error(inv, $"{name} of '{of?.ToDisplayString()}' isn't supported: JavaScript numbers can't hold long or decimal exactly; use int or double");
                        return name == "Sum" ? Call("$qSum", Arg(0), fn is { } s ? Arg(s) : "undefined", kind)
                            : Call("$qAverage", Arg(0), fn is { } a ? Arg(a) : "undefined", kind, Flag(IsNullable(of)));
                    }
                    case "Min": case "Max":
                    {
                        var of = fn is null ? source : Returned(fn);
                        if (of is null) return Error(inv, "the items' type can't be resolved");
                        if (Ordered(of, comparer is not null) is { } why) return Error(inv, why);
                        ordered = of;
                        return Call("$qMinMax", Arg(0), fn is { } s ? Arg(s) : "undefined", Flag(name == "Max"), Flag(IsNullable(of) || of.IsReferenceType), Order());
                    }
                    case "Aggregate":
                        return ps.Length == 2 ? Call("$qAggregate", Arg(0), Arg(1)) : Call("$qFold", Arg(0), Arg(1), Arg(2), Arg(3));
                    case "Range": case "Repeat":
                        return Call("$q" + name, Arg(0), Arg(1));
                    case "Empty":
                        return "[]";
                    case "Cast": case "OfType":
                        if (given?.ToDisplayString() is RegexSpace + "MatchCollection" or RegexSpace + "GroupCollection" && m.TypeArguments[0].ToDisplayString() == RegexSpace + given.Name.Replace("Collection", ""))
                            return Call("$qSelect", Arg(0), "$v => $v");
                    {
                        // To the items' own type or a base of it: no test of a type, only OfType's of null.
                        var to = m.TypeArguments.FirstOrDefault() is { } asked ? Closed(asked) : null;
                        // (They take a plain IEnumerable: the items' type is the argument's.)
                        var from = given is not null && (ItemType(given) ?? given.AllInterfaces.FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0]) is { } items ? Closed(items) : null;
                        if (given?.SpecialType == SpecialType.System_Collections_IEnumerable || given?.SpecialType == SpecialType.System_Array) from = _compilation.ObjectType; // (each as object)
                        var conversion = from is not null && to is not null ? _compilation.ClassifyConversion(from, to) : default;
                        if (name == "OfType" && conversion.IsExplicit && conversion.IsReference && TypeTest("$v", from, to!, out _) is { } isOne) return Call("$qWhere", Arg(0), "$v => " + isOne);
                        if (name == "Cast" && conversion.IsExplicit && conversion.IsReference && Checked(() => "$v", from!, to!) is { } cast) return Call("$qSelect", Arg(0), "$v => " + cast);
                        if (IsObject(from) && to is { IsValueType: true })
                            return name == "Cast" ? Unbox("$v", to) is { } each ? Call("$qSelect", Arg(0), "$v => " + each) : Error(inv, UntypedReason)
                                : TypeTest("$v", from, to, out var whyOf) is { } fits ? Call("$qSelect", Call("$qWhere", Arg(0), "$v => " + fits), "$v => " + Unboxed("$v", to)) : Error(inv, whyOf!);
                        // (int? to int: OfType leaves the nulls out, and Cast throws at one.)
                        if (IsNullable(from) && !IsNullable(to) && SymbolEqualityComparer.Default.Equals(Underlying(from), to))
                            return Copied(name == "Cast" ? Call("$qSelect", Arg(0), "$v => $self($v)") : Call("$qWhere", Arg(0), "$v => $v != null"));
                        // (An enum's values unboxed as its numbers, and the other way.)
                        if (name == "Cast" && conversion.IsEnumeration && !IsNullable(from) && !IsNullable(to) && SymbolEqualityComparer.Default.Equals((from as INamedTypeSymbol)?.EnumUnderlyingType ?? from, (to as INamedTypeSymbol)?.EnumUnderlyingType ?? to))
                            return Call("$qSelect", Arg(0), "$v => $v");
                        if (!conversion.Exists || !conversion.IsImplicit || conversion.IsUserDefined || conversion.IsNumeric)
                            return Error(inv, $"{name}<T>() tests each item's .NET type, which JavaScript values don't carry; select or filter by a property");
                        var each1 = Converted("$v", from, to);
                        return Copied(name == "Cast" || from!.IsValueType && !IsNullable(from) ? Call("$qSelect", Arg(0), "$v => " + each1)
                            : from.IsValueType && each1 != "$v" ? Call("$qSelect", Call("$qWhere", Arg(0), "$v => $v != null"), "$v => " + each1) : Call("$qWhere", Arg(0), "$v => $v != null"));

                        // (They take a plain IEnumerable, so the structs aren't copied yet.)
                        string Copied(string items) => IsStructDto(from) && IsStructDto(to) ? "$qCopies(" + items + ", $v => " + Copy(from!, "$v") + ")" : items;
                    }
                    case "ToDictionary": case "ToHashSet": case "GroupBy": case "DistinctBy": case "Union": case "Intersect": case "Except":
                    case "UnionBy": case "IntersectBy": case "ExceptBy":
                    {
                        // Keys found as .NET's default equality finds them (or OrdinalIgnoreCase's).
                        string? Named(string parameter) => dps.Select((x, i) => (x, i)).Where(x => x.x.Name == parameter).Select(x => code[x.i] ?? "undefined").FirstOrDefault();
                        if (name == "ToDictionary" && dps.All(x => x.Name != "keySelector")) // of pairs or tuples
                        {
                            var key = m.TypeArguments[0];
                            if (Unlike(key) is { } noKey) return Error(inv, noKey);
                            if (KeyEnum(key) is { } enumKey) return Error(inv, enumKey);
                            var (k, v) = source is { IsTupleType: true } ? (".Item1", ".Item2") : (".key", ".value");
                            return Call("$qToDictionary", Arg(0), "$p => $p" + k, "$p => $p" + v, KeyOf(key), KeyText(key) ?? "undefined");
                        }
                        var keyType = dps.Any(x => x.Name == "keySelector") ? Returned(dps.Select((x, i) => (x, i)).First(x => x.x.Name == "keySelector").i) : source;
                        if (keyType is not null && Unlike(keyType) is { } byKey) return Error(inv, byKey);
                        if (name == "ToDictionary" && keyType is not null && KeyEnum(keyType) is { } keyEnum) return Error(inv, keyEnum);
                        var ci = KeyOf(keyType);
                        return name switch
                        {
                            "ToDictionary" => Call("$qToDictionary", Arg(0), Named("keySelector")!, Named("elementSelector") ?? "undefined", ci, keyType is null ? "undefined" : KeyText(keyType) ?? "undefined"),
                            "ToHashSet" => Call("$qToHashSet", Arg(0), ci),
                            "GroupBy" => Call("$qGroupBy", Arg(0), Named("keySelector")!, Named("elementSelector") ?? "undefined", Named("resultSelector") ?? "undefined", ci),
                            "DistinctBy" => Call("$qDistinctBy", Arg(0), Named("keySelector")!, ci),
                            _ => Call("$qSetOp", Arg(0), Arg(1), name.StartsWith("Union", StringComparison.Ordinal) ? "0" : name.StartsWith("Intersect", StringComparison.Ordinal) ? "1" : "2", Named("keySelector") ?? "undefined", ci),
                        };
                    }
                    case "MinBy": case "MaxBy":
                    {
                        var keyType = Returned(fn);
                        if (keyType is null) return Error(inv, "the key's type can't be resolved");
                        if (Ordered(keyType, comparer is not null) is { } why) return Error(inv, why);
                        ordered = keyType;
                        return Call("$qMinBy", Arg(0), Arg(fn!.Value), Flag(name == "MaxBy"), Flag(source is { } item && (item.IsReferenceType || IsNullable(item))), Flag(keyType.IsReferenceType || IsNullable(keyType)), Order());
                    }
                    case "Join": case "GroupJoin": case "LeftJoin": case "RightJoin":
                    {
                        if (Returned(2) is { } joined && Unlike(joined) is { } byKey) return Error(inv, byKey);
                        return Call(name == "GroupJoin" ? "$qGroupJoin" : "$qJoin", Arg(0), Arg(1), Arg(2), Arg(3), Arg(4), KeyOf(Returned(2)),
                            name == "LeftJoin" ? "[" + Default(ItemType(ps[1].Type), inv) + "]" : name == "RightJoin" ? "[" + Default(source, inv) + ", 1]" : "undefined");
                    }
                    case "ToLookup":
                    {
                        if (Returned(1) is { } looked && Unlike(looked) is { } byKey) return Error(inv, byKey);
                        return Call("$qToLookup", Arg(0), Arg(1), dps.Length > 2 && dps[2].Name == "elementSelector" ? Arg(2) : "undefined", KeyOf(Returned(1)));
                    }
                    case "CountBy": case "AggregateBy":
                    {
                        if (Returned(1) is { } counted && Unlike(counted) is { } byKey) return Error(inv, byKey);
                        // (AggregateBy's seed: a value, or a function of the key.)
                        return name == "CountBy" ? Call("$qAggregateBy", Arg(0), Arg(1), "0", "($n) => $n + 1", KeyOf(Returned(1)), "false")
                            : Call("$qAggregateBy", Arg(0), Arg(1), Arg(2), Arg(3), KeyOf(Returned(1)), Flag(Invoke(dps[2].Type) is not null));
                    }
                    case "Chunk":
                        return Call("$qChunk", Arg(0), Arg(1));
                    case "Shuffle":
                        return Error(inv, "'Enumerable.Shuffle' isn't supported; write OrderBy(_ => Random.Shared.Next())");
                    default:
                        return Error(inv, $"'Enumerable.{name}' isn't supported. The LINQ methods translated are Where, Select, SelectMany, Take, Skip, TakeWhile, SkipWhile, TakeLast, SkipLast, Concat, Append, Prepend, Distinct, DistinctBy, Reverse, DefaultIfEmpty, OrderBy, OrderByDescending, ThenBy, ThenByDescending, Order, OrderDescending, Zip, GroupBy, Join, GroupJoin, LeftJoin, RightJoin, Union, Intersect, Except (and By), Chunk, Cast and OfType (to the items' own type), ToList, ToArray, ToDictionary, ToLookup, ToHashSet, Count, CountBy, AggregateBy, Any, All, Contains, SequenceEqual, First, Last, Single (and their OrDefault), ElementAt, ElementAtOrDefault, Sum, Average, Min, Max, MinBy, MaxBy, Aggregate, Range, Repeat and Empty");
                }
            }
        }

        // A comparer of the app's as a function: an IComparer<T>'s gives a and b's order, an IEqualityComparer<T>'s what equal values
        // share. Null for one that can't be had.
        private string? Comparer(ExpressionSyntax e, ITypeSymbol wanted)
        {
            var type = _model.GetTypeInfo(e, _ct).Type;
            if (type is null || !CanOwn) return null;
            var equality = wanted.OriginalDefinition.Name == "IEqualityComparer";
            var item = (Closed(wanted) as INamedTypeSymbol)?.TypeArguments.FirstOrDefault();
            if (item is null) return null;
            var symbol = _model.GetSymbolInfo(e, _ct).Symbol;
            if (symbol is IPropertySymbol { Name: "Default" } d && d.ContainingType.Name is "Comparer" or "EqualityComparer") return DefaultOf(item, equality);
            if (type.ToDisplayString() == "System.StringComparer") return equality ? "$scKey(" + ExprCore(e, false) + ")" : ExprCore(e, false);
            if (type is INamedTypeSymbol { TypeKind: TypeKind.Class } own && IsAppCode(own)) return OwnComparer(own, wanted, ExprCore(e, false), e);
            if (type is INamedTypeSymbol { Name: "IComparer" or "Comparer" or "IEqualityComparer" or "EqualityComparer" }) return "(" + Expr(e) + " ?? " + DefaultOf(item, equality) + ")";
            return null;
        }

        private string DefaultOf(ITypeSymbol item, bool equality) => equality ? EqualityKey(item) ?? "($v => $v)" : OwnOrder(item) ?? "$compare";

        // An object of a class that implements IComparer<T> or IEqualityComparer<T>, as Comparer gives one.
        private string? OwnComparer(INamedTypeSymbol own, ITypeSymbol wanted, string code, SyntaxNode node)
        {
            if (own.AllInterfaces.FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i, wanted)) is not { } through) return null;
            string? Call(string name, string args) => own.FindImplementationForInterfaceMember(through.GetMembers(name)[0]) is IMethodSymbol m && OwnCall(m, "$c", args.Split(' ').ToList(), node) is { } call ? call : null;
            if (through.Name == "IComparer") return Call("Compare", "$a $b") is { } compared ? "(($c) => ($a, $b) => " + compared + ")($notNull(" + code + ", \"comparer\"))" : null;
            return Call("GetHashCode", "$v") is { } hash && Call("Equals", "$a $b") is { } same ? "(($c) => $uniq($v => " + hash + ", ($a, $b) => " + same + "))($notNull(" + code + ", \"comparer\"))" : null;
        }

        // Why values of this type can't be ordered here as .NET orders them (Comparer<T>.Default, or the comparer passed);
        // null when they can.
        private string? Ordered(ITypeSymbol t, bool comparer)
        {
            if (comparer) return null; // (its order is all that's asked)
            t = Closed(t);
            if (!comparer && OwnCompare(t) is not null) return null;
            if (!comparer && IsTuple(t) && !IsNullable(t)) return Elements(t).Select(f => Ordered(f.Type, false)).FirstOrDefault(why => why is not null);
            if (IsString(t)) return null; // (by the culture's rules, or the comparer's)
            if (IsNumeric(t) || IsBool(t) || IsChar(t) || Underlying(t)?.TypeKind == TypeKind.Enum) return null;
            if (IsWide(Underlying(t))) return null;
            if (IsTime(t)) return null;
            if (Untyped(t)) return $"a value held as '{t.ToDisplayString()}' doesn't say in JavaScript which .NET type it is, and so not how it's ordered; order by a value of its own type (for a choice of columns: a function for each, that orders the items)";
            if (Underlying(t)?.ToDisplayString() == "System.Guid") return "Guids aren't ordered here; to shuffle, write OrderBy(_ => Random.Shared.Next()), or Random.Shared.Shuffle(array)";
            return $"'{t.ToDisplayString()}' is ordered by its own .NET code (IComparable), which isn't in the browser; order by one of its properties, " + (Source(t).Length > 0 ? $"or have it implement IComparable<{Underlying(t)?.Name}>" : "or by several with ThenBy");
        }

        // Why items of this type can't be found or compared as .NET's default equality does it (List.Contains, LINQ's
        // Distinct...); null when they can (by the key EqualityKey gives, where a value isn't its own).
        private string? ByValue(ITypeSymbol item)
        {
            return Equality(item).Why;
        }

        // Members that take a culture: Parse(s, provider), number.ToString(provider), FormattableString.Invariant($"..."),
        // string.Create(provider, $"..."). The provider must be the invariant culture or the current one (the browser's).
        private string? Culture(IMethodSymbol symbol, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            var d = (symbol.ReducedFrom ?? symbol).OriginalDefinition;
            var key = Key(d);
            ExpressionSyntax? Argument(int ordinal) => ArgumentSyntaxFor(operation, ordinal);
            string Invariant(int ordinal) => Argument(ordinal) is { } e ? Provider(e) : "false";
            string Formatted(int ordinal)
            {
                if (Argument(ordinal) is not InterpolatedStringExpressionSyntax text) return Error(inv, "give it an interpolated string, $\"...\"");
                return InCulture(Invariant(ordinal - 1), text, culture => { _cultureNext = culture; return Expr(text); });
            }
            switch (key)
            {
                case "string.ToUpper(System.Globalization.CultureInfo)": case "string.ToLower(System.Globalization.CultureInfo)":
                    if (inv.Expression is not MemberAccessExpressionSyntax { Expression: var cased } || Argument(0) is not { } rules) return null;
                    return "$case(" + Expr(cased) + ", " + (d.Name == "ToUpper" ? "true" : "false") + ", " + Provider(rules) + ")";
                case "System.Convert.ToDecimal(string)": case "System.Convert.ToDecimal(string, System.IFormatProvider)": case "System.Convert.ToDouble(string)": case "System.Convert.ToDouble(string, System.IFormatProvider)":
                    if (Argument(0) is not { } written) return null;
                    return "(($s) => $s == null ? " + (d.Name == "ToDecimal" ? Zero(d.ReturnType) : "0") + " : " + Parser(d.ReturnType) + "($s, " + (d.Parameters.Length == 2 ? Invariant(1) : "false") + "))(" + Expr(written) + ")";
                case "int.Parse(string, System.IFormatProvider)": case "long.Parse(string, System.IFormatProvider)": case "ulong.Parse(string, System.IFormatProvider)":
                case "double.Parse(string, System.IFormatProvider)": case "decimal.Parse(string, System.IFormatProvider)":
                case "long.Parse(string)": case "ulong.Parse(string)": case "decimal.Parse(string)":
                {
                    var parse = Parser(d.ContainingType);
                    var from = Argument(0) is { } value ? Expr(value) : Error(inv, "unsupported argument");
                    var culture = d.Parameters.Length == 2 ? Invariant(1) : "false";
                    return parse == "$parseULong" ? "$parseLong(" + from + ", " + culture + ", true)" : parse + "(" + from + (culture == "false" && d.Parameters.Length == 1 ? "" : ", " + culture) + ")";
                }
                case "long.TryParse(string, long)": case "ulong.TryParse(string, ulong)": case "decimal.TryParse(string, decimal)":
                case "long.TryParse(string, System.IFormatProvider, long)": case "ulong.TryParse(string, System.IFormatProvider, ulong)": case "decimal.TryParse(string, System.IFormatProvider, decimal)":
                case "int.TryParse(string, int)":
                case "double.TryParse(string, double)":
                case "int.TryParse(string, System.IFormatProvider, int)":
                case "double.TryParse(string, System.IFormatProvider, double)":
                {
                    var last = d.Parameters.Length - 1;
                    var parse = Parser(d.ContainingType) is var parser && parser == "$parseULong" ? "(($s, $i) => $parseLong($s, $i, true))" : parser;
                    if (IsWide(d.ContainingType))
                    {
                        // (Zero of its own kind when it isn't one.)
                        var set = OutTarget(Argument(last), inv);
                        return "$tryParse(" + parse + ", " + (Argument(0) is { } text0 ? Expr(text0) : Error(inv, "unsupported argument")) + ", " + (last == 2 ? Invariant(1) : "false")
                               + (set.Length == 0 ? "" : ", $x => (" + set.Substring(2) + ")($x === 0 ? " + Default(d.ContainingType, inv) + " : $x)") + ")";
                    }
                    return "$tryParse(" + parse + ", " + (Argument(0) is { } input ? Expr(input) : Error(inv, "unsupported argument")) + ", " + (last == 2 ? Invariant(1) : "false") + OutTarget(Argument(last), inv) + ")";
                }
                case "System.FormattableString.Invariant(System.FormattableString)":
                    if (Argument(0) is not InterpolatedStringExpressionSyntax text) return Error(inv, "give it an interpolated string, $\"...\"");
                    _cultureNext = "true";
                    return Expr(text);
                case "string.Create(System.IFormatProvider, System.Runtime.CompilerServices.DefaultInterpolatedStringHandler)":
                    return Formatted(1);
            }
            // x.ToString("F2"), x.ToString("N0", CultureInfo.InvariantCulture): a constant standard format.
            if (d.Name == "ToString" && d.Parameters.Length is 1 or 2 && IsString(d.Parameters[0].Type) && (d.Parameters.Length == 1 || TypeKey(d.Parameters[1].Type) == "System.IFormatProvider")
                && (IsNumeric(symbol.ReceiverType) || IsWide(Underlying(symbol.ReceiverType))) && inv.Expression is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax)
            {
                if (Argument(0) is not { } spec) return Error(inv, "unsupported argument");
                if (_model.GetConstantValue(spec, _ct) is not { HasValue: true, Value: var given } || given is not (string or null))
                {
                    var of = Closed(symbol.ReceiverType!);
                    if (inv.Expression is not MemberAccessExpressionSyntax) _guard = true;
                    var number = inv.Expression is MemberAccessExpressionSyntax written ? Expr(written.Expression) : _binding;
                    return "$fmtOf(" + number + ", " + Expr(spec) + ", " + (d.Parameters.Length == 2 ? Invariant(1) : "false") + ", " + NumberKind(of) + ", " + NumberText(of) + ")";
                }
                if (inv.Expression is MemberAccessExpressionSyntax formatted) return FormatNumber(formatted.Expression, (string?)given ?? "", d.Parameters.Length == 2 ? Invariant(1) : "false", inv);
                _guard = true; // (price?.ToString("N2"): the value bound, tested for null first)
                return FormatNumber(null, (string?)given ?? "", d.Parameters.Length == 2 ? Invariant(1) : "false", inv, _binding, symbol.ReceiverType);
            }
            if (d.Name == "ToString" && d.Parameters.Length == 1 && TypeKey(d.Parameters[0].Type) == "System.IFormatProvider" && (IsNumeric(symbol.ReceiverType) || IsWide(Underlying(symbol.ReceiverType))))
            {
                var self = inv.Expression switch
                {
                    MemberAccessExpressionSyntax ma => Wrap(Expr(ma.Expression)),
                    MemberBindingExpressionSyntax => Binding + _binding,
                    _ => null,
                };
                return Substitute(NumberText(symbol.ReceiverType) + "({this}, " + Invariant(0) + ")", self, new List<string>(), inv);
            }
            return null;
        }

        // A number written in a format. D and X, and F and N with their digits, of an int or a double have a small helper of their
        // own ($format); every other standard format ($nf) and custom ones ($custom) share the exact decimal digits of the value.
        // inv: "true" for the invariant culture.
        private static bool IsReal(ITypeSymbol? type) => Underlying(type)?.SpecialType is SpecialType.System_Double or SpecialType.System_Single;

        // The ToString(format, provider) of a type of the app's that is IFormattable, which .NET calls for what's between { and }.
        private IMethodSymbol? Formats(ITypeSymbol? type) => type is not null && CanOwn && Underlying(Closed(type)) is INamedTypeSymbol { TypeKind: not TypeKind.Enum } own && IsAppCode(own)
            && own.AllInterfaces.FirstOrDefault(i => i.ToDisplayString() == "System.IFormattable") is { } formattable ? own.FindImplementationForInterfaceMember(formattable.GetMembers("ToString")[0]) as IMethodSymbol : null;

        private string Formatted(IMethodSymbol formats, string code, string spec, string inv, SyntaxNode node) =>
            OwnCall(formats, "$v", new List<string> { spec, inv == "false" ? "null" : inv }, node) is { } call ? "(($v) => $v == null ? \"\" : " + call + " ?? \"\")(" + code + ")" : Error(node, NotInBrowser(formats));

        // A value between { and } with no format of its own.
        private string Shown(ExpressionSyntax e, string inv) => Formats(TypeOf(e)) is { } formats ? Formatted(formats, Expr(e), "null", inv, e) : Text(e, inv);

        // What $fmtOf calls a number's type.
        private static string NumberKind(ITypeSymbol? of) => IsFloat(of) ? "\"f\"" : IsReal(of) ? "\"d\"" : IsDecimalType(of) ? "\"m\"" : IntRange(of) is { } size 
            ? size.Max > 65535 ? "8" : size.Max > 255 ? "4" : "2" : "\"l\"";

        // (value null: what's written is in held, of type of.)
        private string FormatNumber(ExpressionSyntax? value, string spec, string inv, SyntaxNode node, string? held = null, ITypeSymbol? of = null)
        {
            string Code() => value is null ? held! : Expr(value);
            var type = value is null ? of : _model.GetTypeInfo(value, _ct).Type;
            if (Underlying(type) is ITypeParameterSymbol) type = Closed(type!);
            var wide = IsWide(Underlying(type));
            if (IsTime(type)) return Fixed(TimeOf(type), Code, spec, inv) ?? TimeText(TimeOf(type), Code(), Str(spec), inv);
            if (Formats(type) is { } formats) return Formatted(formats, Code(), Str(spec), inv, node);
            if (Underlying(type) is INamedTypeSymbol { TypeKind: TypeKind.Enum } e)
                return spec switch
                {
                    "" or "G" or "g" or "F" or "f" when e is not null => TextOf(type!) is { Write: { } name } ? name + "(" + Code() + ")" : Error(node, TextOf(type!).Why!),
                    "D" or "d" when IntRange(e) is not null || IsWide(e.EnumUnderlyingType) => "$numI(" + Code() + ", true)",
                    // (All its type's digits, in capitals, whichever case the x is.)
                    "X" or "x" when WideEnum(e) is not null => "(($n) => $n == null ? \"\" : BigInt.asUintN(64, $n).toString(16).toUpperCase().padStart(16, \"0\"))(" + Code() + ")",
                    "X" or "x" when IntRange(e) is not null => "$enumHex(" + Code() + ", " + (e.EnumUnderlyingType!.SpecialType switch { SpecialType.System_Byte or SpecialType.System_SByte => 2, SpecialType.System_Int16 or SpecialType.System_UInt16 => 4, _ => 8 }) + ")",
                    _ => Error(node, $"the format \"{spec}\" of an enum isn't supported; use G, D or X"),
                };
            if (Underlying(type)?.ToDisplayString() == "System.Guid") return IsNullable(type) ? "(($g) => $g == null ? \"\" : $guidText($g, " + Str(spec) + "))(" + Code() + ")" : "$guidText(" + Code() + ", " + Str(spec) + ")";
            if (!IsNumeric(type) && !wide) return Error(node, "format strings are supported for numbers, dates, times, enums and types with a ToString(format) of theirs (what is held as object: cast it first)");
            var code = Code();
            var integral = IntRange(type) is not null || wide && !IsDecimalType(type);
            var kind = IsFloat(type) ? "\"f\"" : integral || wide ? "\"\"" : "\"d\"";
            var m = Regex.Match(spec, "^([A-Za-z])([0-9]{0,2})$");
            if (spec.Length == 0) return NumberText(type) + "(" + code + ", " + inv + ")";
            if (!m.Success && Regex.Matches(Regex.Replace(spec, @"\\.|'[^']*'|""[^""]*""", ""), "[Ee][+-]?0").Count > 1) return Error(node, $"\"{spec}\" writes two exponents, which isn't supported");
            if (!m.Success) return Regex.IsMatch(spec, "^[A-Za-z][0-9]*$") ? Error(node, $"\"{spec}\" isn't supported: up to 99 digits are") : "$custom(" + code + ", " + Str(spec) + ", " + inv + ", " + kind + ")";
            var letter = char.ToUpperInvariant(spec[0]);
            var digits = m.Groups[2].Length > 0 ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : (int?)null;
            switch (letter)
            {
                case 'G' or 'R':
                    if (digits == 0 && IsDecimalType(type)) return "$ng(" + code + ", 29, \"" + (spec[0] is 'g' or 'r' ? "e" : "E") + "\", " + inv + ", " + kind + ")";
                    if (letter == 'R' && (integral || wide) && digits is null or 0) return NumberText(type) + "(" + code + ", " + inv + ")";
                    if (digits is not null and not 0)
                        return letter == 'R' && !integral && !wide ? Error(node, $"\"{spec}\" isn't supported: R without digits writes the number as ToString() does") : "$ng(" + code + ", " + digits.Value.ToString(CultureInfo.InvariantCulture) + ", \"" + (spec[0] == 'g' ? "e" : "E") + "\", " + inv + ", " + kind + ")";
                    return NumberText(type) + "(" + code + ", " + inv + ")" + (spec[0] is 'g' or 'r' && IsReal(type) ? ".replace(\"E\", \"e\")" : "");
                case 'D' or 'X' or 'B' when !integral:
                    return Error(node, $"\"{spec}\" is for integers: .NET throws for {type!.ToDisplayString()}");
                // (A culture in a variable says when it runs whether it's the invariant one.)
                case 'C' when inv is not ("true" or "false"):
                    return "$fmtOf(" + code + ", " + Str(spec) + ", " + inv + ", " + NumberKind(Underlying(type)) + ", " + NumberText(type) + ")";
                case 'C' when inv != "true":
                    return Error(node, "a browser's language doesn't say its currency, which .NET's C writes; write the symbol yourself: $\"${price:N2}\"");
                case 'D' or 'X' or 'B' or 'F' or 'N' when !wide && (letter is 'D' or 'X' or 'B' || digits is not null):
                {
                    // h: an integer's hex digits, for a negative one's two's complement (none for double and float).
                    var h = IntRange(type) is { } r ? (r.Item2 > 65535 ? 8 : r.Item2 > 255 ? 4 : 2) : 0;
                    return "$format(" + code + ", \"" + (letter == 'X' ? spec[0] : letter) + "\", " + (digits ?? 0).ToString(CultureInfo.InvariantCulture) + ", " + inv + ", " + h.ToString(CultureInfo.InvariantCulture) + ")";
                }
                case 'D':
                    return "$ldec(" + code + ", " + (digits ?? 0).ToString(CultureInfo.InvariantCulture) + ", " + inv + ")";
                case 'B':
                    return "$lhex(" + code + ", " + (digits ?? 0).ToString(CultureInfo.InvariantCulture) + ", false, 2)";
                case 'X':
                    return "$lhex(" + code + ", " + (digits ?? 0).ToString(CultureInfo.InvariantCulture) + (spec[0] == 'X' ? ", true)" : ")");
                case 'F' or 'N' or 'P' or 'E' or 'C':
                    return (letter == 'E' ? "$nfe(" : "$nfx(") + code + ", \"" + (letter == 'E' ? spec[0] : letter) + "\", " + (digits ?? -1).ToString(CultureInfo.InvariantCulture) + ", " + inv + ", " + kind + (letter == 'P' ? ", $percent)" : ")");
                default:
                    return Error(node, $"\"{spec}\" isn't a numeric format: .NET throws a FormatException");
            }
        }

        // What sets an out argument's variable, ", $v => n = $v"; nothing for a discard.
        private string OutTarget(ExpressionSyntax? target, SyntaxNode node)
        {
            if (target is DeclarationExpressionSyntax { Designation: DiscardDesignationSyntax } || target is not null && _model.GetSymbolInfo(target, _ct).Symbol is IDiscardSymbol) return "";
            ISymbol? variable = target switch
            {
                DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax declared } => _model.GetDeclaredSymbol(declared, _ct),
                IdentifierNameSyntax id => _model.GetSymbolInfo(id, _ct).Symbol,
                _ => null,
            };
            var place = target is null ? null : UnwrapParens(target);
            if (place is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or IdentifierNameSyntax } && _model.GetSymbolInfo(place, _ct).Symbol is var held && (IsOwnField(held) || held is IFieldSymbol { ContainingType.IsTupleType: true })) return ", $v => " + Target(place) + " = $v";
            // (values[i], order.Total.Net)
            if (place is ElementAccessExpressionSyntax or MemberAccessExpressionSyntax or { RawKind: FieldExpression } || place is not null && Refers(place)) return ", $v => (" + RefArgument(place, node) + ").v = $v";
            if (variable is not (ILocalSymbol or IParameterSymbol)) return Error(target ?? node, "give the out argument a variable: out var n");
            if (target is DeclarationExpressionSyntax && !_outs.Contains((ILocalSymbol)variable)) return Error(target, "an out variable can't be declared here; declare it in a statement");
            return ", $v => " + (variable is ILocalSymbol set ? LocalName(set) : Target(target!)) + " = $v"; // (an out parameter's own holder)
        }

        private bool Kept(ExpressionSyntax e) => UnwrapParens(e) switch
        {
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } other => Kept(other.Left) && Kept(other.Right),
            ConditionalExpressionSyntax either => IsPure(either.Condition) && Kept(either.WhenTrue) && Kept(either.WhenFalse),
            LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NullLiteralExpression } => true,
            var one => _model.GetSymbolInfo(one, _ct).Symbol switch
            {
                ILocalSymbol or IParameterSymbol => true,
                IFieldSymbol f => IsAppCode(f.ContainingType) && (one is not MemberAccessExpressionSyntax on || f.IsStatic || Still(on.Expression)),
                IPropertySymbol p => IsAppCode(p.ContainingType) ? IsAuto(p) && (one is not MemberAccessExpressionSyntax on || p.IsStatic || Still(on.Expression)) : p.ContainingType.ToDisplayString() + "." + p.Name is "System.Globalization.CultureInfo.InvariantCulture" or "System.Globalization.CultureInfo.CurrentCulture"
                    or "System.Globalization.CultureInfo.CurrentUICulture" or "System.Globalization.NumberFormatInfo.InvariantInfo" or "System.Globalization.NumberFormatInfo.CurrentInfo",
                _ => false,
            },
        };

        // What reads the same however often it's read: this, a variable, a part of one.
        private bool Still(ExpressionSyntax e) => UnwrapParens(e) is ThisExpressionSyntax or BaseExpressionSyntax || IsPure(UnwrapParens(e)) || UnwrapParens(e) is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } sure && Still(sure.Operand)
            || (UnwrapParens(e), _model.GetSymbolInfo(UnwrapParens(e), _ct).Symbol) switch
            {
                (var one, IFieldSymbol f) => IsAppCode(f.ContainingType) && (one is not MemberAccessExpressionSyntax on || f.IsStatic || Still(on.Expression)),
                (var one, IPropertySymbol p) => IsAppCode(p.ContainingType) && IsAuto(p) && (one is not MemberAccessExpressionSyntax on || p.IsStatic || Still(on.Expression)),
                _ => false,
            };

        // The text of $"..." (or of a format) by a culture, which is read once, before the holes: they may change what holds it, and there may be none.
        private static string InCulture(string culture, SyntaxNode text, Func<string, string> write)
        {
            if (culture is "true" or "false" || HasAwait(text) || IsSimple(culture) && !text.DescendantNodes().Any(n => n is InvocationExpressionSyntax or AssignmentExpressionSyntax or PostfixUnaryExpressionSyntax or PrefixUnaryExpressionSyntax)) return write(culture);
            return "(($in) => " + write("$in") + ")(" + culture + ")";
        }

        // "true" for the invariant culture, "false" for the current one (the browser's language).
        private string Provider(ExpressionSyntax e)
        {
            if (IsNullLiteral(e)) return "false";
            var name = _model.GetSymbolInfo(e, _ct).Symbol is IPropertySymbol p ? p.ContainingType.ToDisplayString() + "." + p.Name : null;
            return name switch
            {
                "System.Globalization.CultureInfo.InvariantCulture" or "System.Globalization.NumberFormatInfo.InvariantInfo" => "true",
                "System.Globalization.CultureInfo.CurrentCulture" or "System.Globalization.CultureInfo.CurrentUICulture" or "System.Globalization.NumberFormatInfo.CurrentInfo" => "false",
                // Held in a variable or a parameter: true for the invariant culture (see Builtins).
                null when _model.GetSymbolInfo(e, _ct).Symbol is ILocalSymbol or IParameterSymbol => Expr(e),
                // A field of the app's, p ?? CultureInfo.InvariantCulture, dots ? inv : cur: read wherever it's asked for, which nobody can tell.
                _ when Kept(UnwrapParens(e)) => "(" + Expr(e) + ")",
                _ => Error(e, "only CultureInfo.InvariantCulture and CultureInfo.CurrentCulture (the browser's language) can be used here"
                    + (UnwrapParens(e) is CastExpressionSyntax or ElementAccessExpressionSyntax or ConditionalExpressionSyntax || _model.GetSymbolInfo(UnwrapParens(e), _ct).Symbol is { } from && (IsAppCode(from.ContainingType) || from.ContainingType.IsTupleType)
                        ? "; one that's computed goes in a local first: var culture = ...;" : "")),
            };
        }

        // Arguments in parameter order, with omitted optional ones written as their default and a params list as an array.
        private List<string> Arguments(IInvocationOperation? operation, InvocationExpressionSyntax inv) =>
            operation is null ? inv.ArgumentList.Arguments.Select(a => Value(a.Expression)).ToList() : Arguments(operation.Arguments, inv.ArgumentList);

        private List<string> Arguments(IEnumerable<IArgumentOperation> arguments, BaseArgumentListSyntax? list)
        {
            // JavaScript evaluates them in parameter order, C# in the order written: named arguments out of order must not
            // be able to tell (constants and variables only).
            var explicitOnes = arguments.Where(a => a.ArgumentKind == ArgumentKind.Explicit && a.Parameter is not null)
                .OrderBy(a => a.Parameter!.Ordinal).Select(Written).OfType<ExpressionSyntax>().ToList();
            for (var k = 1; k < explicitOnes.Count; k++)
                if (explicitOnes[k].SpanStart < explicitOnes[k - 1].SpanStart && !explicitOnes.All(IsPure))
                {
                    Error(explicitOnes[k], "the named arguments aren't in parameter order, in which JavaScript would run them: put the values in locals first, in the order written here, and pass those");
                    break;
                }
            var result = new List<string>();
            // (Those of a params list are the ones no other parameter takes: by position, or by the list's name.)
            var given = new HashSet<SyntaxNode>(arguments.Where(a => a.ArgumentKind == ArgumentKind.Explicit).Select(a => a.Syntax is ArgumentSyntax ? a.Syntax : a.Syntax.FirstAncestorOrSelf<ArgumentSyntax>() ?? a.Syntax));
            foreach (var a in arguments.Where(a => a.Parameter is not null).OrderBy(a => a.Parameter!.Ordinal))
            {
                var p = a.Parameter!;
                if (a.ArgumentKind == ArgumentKind.Explicit)
                {
                    var syntax = Written(a);
                    if (ByRef(p)) { result.Add(RefArgument(syntax, a.Syntax)); continue; }
                    var value = syntax is null ? Error(a.Syntax, "unsupported argument")
                        : p.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor } made && IsDto(made.ContainingType) ? PassedAsText(p) ? ActualValue(Value(syntax), PassedType(a, null), syntax) : DataValue(p.Type, syntax) : Value(syntax);
                    // JavaScript gives a parameter its default for undefined too (a ?. that stopped, a missing JSON
                    // property), where C# passes null.
                    if (p.HasExplicitDefaultValue && syntax is not null && MayBeNull(syntax)) value = "(" + Wrap(value) + " ?? null)";
                    result.Add(value);
                }
                else if (a.ArgumentKind == ArgumentKind.DefaultValue)
                    result.Add(CallerInfo(p) is { } info ? info is "CallerArgumentExpressionAttribute" or "CallerMemberNameAttribute" && a.Value.ConstantValue is { HasValue: true, Value: string told } ? Str(told)
                            : Error(a.Syntax, $"'{p.Name}' is filled in by the compiler ([{info.Replace("Attribute", "")}]), which isn't done here; pass it")
                        : p.HasExplicitDefaultValue ? DefaultArgument(p, a.Syntax) : "undefined");
                else
                {
                    // A params list written out: its items, as an array.
                    IEnumerable<SyntaxNode> items = a.Value is IArrayCreationOperation { Initializer: { } init }
                        ? init.ElementValues.Select(v => v.Syntax)
                        : list?.Arguments.Where(x => !given.Contains(x)).Select(x => (SyntaxNode)x.Expression) ?? Enumerable.Empty<SyntaxNode>();
                    result.Add(Gathered(items.Select(x => x is ArgumentSyntax arg ? Value(arg.Expression) : x is ExpressionSyntax ex ? Value(ex) : Error(x, "unsupported argument")).ToList(), Closed(p.Type), a.Syntax));
                }
            }
            return result;
        }

        // The items given to a params parameter, as the collection it is.
        private string Gathered(List<string> items, ITypeSymbol target, SyntaxNode node)
        {
            var array = "[" + string.Join(", ", items) + "]";
            if (target is not INamedTypeSymbol t || IsSpan(t)) return array;
            switch (t.OriginalDefinition.ToDisplayString())
            {
                case "System.Collections.Generic.IEnumerable<T>" or "System.Collections.Generic.IReadOnlyList<T>" or "System.Collections.Generic.IReadOnlyCollection<T>":
                    return array;
                case "System.Collections.Generic.List<T>" or "System.Collections.Generic.IList<T>" or "System.Collections.Generic.ICollection<T>":
                    return "$newList(" + array + ")";
                case "System.Collections.Generic.HashSet<T>":
                    return ByValue(t.TypeArguments[0]) is { } unlike ? Error(node, unlike) : "$setFill(new $Hash(" + (EqualityKey(t.TypeArguments[0]) ?? "false") + ", 1, undefined), " + array + ", \"collection\")";
            }
            if (Maker(t, out var said) is { } makes) return OwnMethod(makes, node) is { } maker ? maker + "(" + array + ")" : "undefined";
            if (!said && CanOwn && t.TypeKind is TypeKind.Class or TypeKind.Struct && IsAppCode(t) && IsDto(t)) return Added(node, t, items.Select(i => (Item: (string?)i, Spread: (SpreadElementSyntax?)null)).ToList());
            return Error(node, $"items given one by one to a params '{t.ToDisplayString()}' aren't supported; pass the collection");
        }

        // [CallerMemberName], [CallerArgumentExpression]...: the compiler passes what it says, not the default written.
        private static string? CallerInfo(IParameterSymbol p) => p.GetAttributes().Select(a => a.AttributeClass)
            .FirstOrDefault(a => a?.Name.StartsWith("Caller", StringComparison.Ordinal) == true && a.ContainingNamespace.ToDisplayString() == "System.Runtime.CompilerServices")?.Name;

        // An expression whose evaluation does nothing else: a constant, a local or a parameter.
        private bool IsPure(ExpressionSyntax e) =>
            _model.GetConstantValue(e, _ct).HasValue || e is IdentifierNameSyntax && _model.GetSymbolInfo(e, _ct).Symbol is ILocalSymbol or IParameterSymbol;

        // A value it can't be told of when it was made: a function, a new empty list, a DateTime of constants, a text of locals.
        private bool Unseen(ExpressionSyntax e) => IsPure(e) || e switch
        {
            AnonymousFunctionExpressionSyntax => true,
            ParenthesizedExpressionSyntax p => Unseen(p.Expression),
            CollectionExpressionSyntax c => c.Elements.All(x => x is ExpressionElementSyntax { Expression: var item } && Unseen(item)),
            ArrayCreationExpressionSyntax a => a.Type.RankSpecifiers.All(r => r.Sizes.All(s => s is OmittedArraySizeExpressionSyntax || _model.GetConstantValue(s, _ct).HasValue)) && (a.Initializer?.Expressions.All(Unseen) ?? true),
            ImplicitArrayCreationExpressionSyntax a => a.Initializer.Expressions.All(Unseen),
            InterpolatedStringExpressionSyntax s => s.Contents.All(x => x is not InterpolationSyntax h || IsPure(h.Expression) && _model.GetTypeInfo(h.Expression, _ct).Type is { } t && (IsString(t) || IsNumeric(t) || IsChar(t) || IsBool(t))),
            BaseObjectCreationExpressionSyntax o => _model.GetTypeInfo(o, _ct).Type is INamedTypeSymbol made && !IsAppCode(made)
                && (o.ArgumentList?.Arguments.All(x => _model.GetConstantValue(x.Expression, _ct).HasValue) ?? true) && (o.Initializer?.Expressions.All(x => x is not AssignmentExpressionSyntax && Unseen(x)) ?? true),
            // (Computed from such values alone, by .NET's own operators: i + 1, name ?? "none", big ? 1 : 0, name.Length, i.ToString().)
            BinaryExpressionSyntax b => !IsOwnOperator(OperatorOf(b)) && Fixed(b) && Unseen(b.Left) && (b.Right is TypeSyntax || Unseen(b.Right)),
            PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression or (int)SyntaxKind.UnaryMinusExpression } u => !IsOwnOperator(OperatorOf(u)) && Unseen(u.Operand),
            ConditionalExpressionSyntax c => Unseen(c.Condition) && Unseen(c.WhenTrue) && Unseen(c.WhenFalse),
            MemberAccessExpressionSyntax m when _model.GetSymbolInfo(m, _ct).Symbol is IPropertySymbol p => p.IsStatic ? p.ContainingType.ToDisplayString() + "." + p.Name is "System.DateTime.Now" or "System.DateTime.UtcNow" or "System.DateTime.Today" or "string.Empty"
                : Unchanging(p.ContainingType) && Unseen(m.Expression),
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax on } call when _model.GetSymbolInfo(call, _ct).Symbol is IMethodSymbol { IsStatic: false } its =>
                Unchanging(its.ContainingType) && Unseen(on.Expression) && call.ArgumentList.Arguments.All(x => x.RefKindKeyword.RawKind == 0 && Unseen(x.Expression)),
            _ => false,
        };

        private bool Fixed(ExpressionSyntax e) => _model.GetTypeInfo(e, _ct).Type is { } t && Unchanging(t);

        // A number, a text, a date...: a value nobody can change, whose methods do nothing but give another.
        private static bool Unchanging(ITypeSymbol t) => IsString(t) || Underlying(t) is { } u && (IsNumeric(u) || IsWide(u) || IsBool(u) || IsChar(u) || IsTime(u) || u.ToDisplayString() == "System.Guid");

        private string Arguments(SeparatedSyntaxList<ArgumentSyntax> arguments) => string.Join(", ", arguments.Select(a => Expr(a.Expression)));

        // a[i], checked as .NET checks it: an index outside the string, array or list throws (JavaScript would read
        // undefined, or grow the array). A read is $at(a, i); a write is a[$range(i, a.length)] when a can be read
        // twice, $ref(a, i).v otherwise.
        // byRef: a write as $ref(a, i).v, whatever a and i are (see ReadWrite).
        private string ElementAccess(ElementAccessExpressionSyntax ea, bool write = false, bool byRef = false)
        {
            var type = _model.GetTypeInfo(ea.Expression, _ct).Type;
            if (_model.GetSymbolInfo(ea, _ct).Symbol is IPropertySymbol { IsIndexer: true } mine && IsAppCode(mine.ContainingType) && Attribute(mine, TemplateAttributeName) is null)
                return ByReference(mine) ? OwnIndexer(mine, ea, false) + ".v" : OwnIndexer(mine, ea, write);
            if (type is IArrayTypeSymbol { Rank: > 1 })
            {
                var at = Expr(ea.Expression) + ", " + string.Join(", ", ea.ArgumentList.Arguments.Select(a => Size(a.Expression)));
                return write ? "$gridRef(" + at + ").v" : "$gridAt(" + at + ")";
            }
            if (ea.ArgumentList.Arguments.Count != 1) return Error(ea, "only one index is supported");
            var index = ea.ArgumentList.Arguments[0].Expression;
            if (_model.GetTypeInfo(index, _ct).Type is var by && (IsIndex(by) || IsRange(by)) && UnwrapParens(index) is not (PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.IndexExpression } or RangeExpressionSyntax))
            {
                if (type is not IArrayTypeSymbol && !IsString(type) && !IsList(type) && !IsSpan(type)) return Error(ea, "an Index or a Range works on strings, arrays and lists");
                var on = Wrap(Expr(ea.Expression));
                if (IsRange(by) && IsSpan(type)) return "(($a, $r) => $viewCut($a, ...$ends($r.Start), ...$ends($r.End)))(" + on + ", " + Expr(index) + ")";
                if (IsRange(by))
                    return write ? Error(ea, "a range can't be assigned to") : "(($a, $r) => $slice($a, ...$ends($r.Start), ...$ends($r.End), " + (IsString(type) ? "0" : IsList(type) ? "2" : "1") + "))(" + on + ", " + Expr(index) + ")"
                        + (IsStructDto(ElementType(type)) ? ".map($v => " + Copy(ElementType(type)!, "$v") + ")" : "");
                if (write && !IsSimple(on)) return Error(ea, "assign it to a local first: a[i] = x with an Index reads it twice");
                var how = RangeKind(type!);
                return write ? "$ref(" + on + ", $placed(" + on + ", " + Expr(index) + ")" + (how.Length == 0 ? ", 0" : how) + ").v" : "(($a, $i) => $at($a, $placed($a, $i)" + how + "))(" + on + ", " + Expr(index) + ")";
            }
            if (UnwrapParens(index) is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.IndexExpression } or RangeExpressionSyntax)
                return FromEnd(ea, UnwrapParens(index), type, write, Expr(ea.Expression));
            if (_model.GetSymbolInfo(ea, _ct).Symbol is IPropertySymbol { IsIndexer: true } indexer && Attribute(indexer, TemplateAttributeName) is { } template)
                return Substitute(template, Wrap(Expr(ea.Expression)), new List<string> { Expr(index) }, ea);
            if (type?.OriginalDefinition.ToDisplayString() == "System.Linq.ILookup<TKey, TElement>") // no items for a key it doesn't have
                return write ? Error(ea, "a lookup can't be changed") : Wrap(Expr(ea.Expression)) + ".get(" + Expr(index) + ")";
            if (IsRegex(type, "GroupCollection")) return "$rxGroup(" + Expr(ea.Expression) + ", " + Expr(index) + ")";
            if (IsRegex(type, "MatchCollection")) return "$rxNth(" + Expr(ea.Expression) + ", " + Expr(index) + ")";
            // d[k]: KeyNotFoundException when it isn't there; written, it adds the key or replaces its value.
            if (type is not null && IsDictionary(type))
            {
                if (UnreadDictionary(type) is { } unread) return Error(ea, unread);
                return write ? "$hashRef(" + Expr(ea.Expression) + ", " + Value(index) + ").v" : Wrap(Expr(ea.Expression)) + ".get(" + Expr(index) + ")";
            }
            if (IsBuilder(type))
                return write ? "$indexed(($s, $i) => $s.at($i), ($s, $i, $v) => $s.put($i, $v), " + Expr(ea.Expression) + ", " + Expr(index) + ").v" : Wrap(Expr(ea.Expression)) + ".at(" + Expr(index) + ")";
            if (type is null || !IsListLike(type)) return Error(ea, $"indexing a '{type?.ToDisplayString() ?? "value"}' isn't supported; it works on strings, arrays, lists, dictionaries and your own indexers");
            var receiver = Wrap(Expr(ea.Expression));
            var i = Expr(index);
            var kind = RangeKind(type);
            // A float read from JSON (a List<float> a server sent) is rounded to a float, as .NET reads it.
            if (!write)
                return IsFloat(ElementType(type)) ? (IsNullable(ElementType(type)) ? "$fround" : "Math.fround") + "($at(" + receiver + ", " + i + kind + "))" : "$at(" + receiver + ", " + i + kind + ")";
            // A list's write moves its version (after the check: a write that throws changes nothing); an array has none.
            if (IsSimple(receiver) && !byRef && !ComputedRead(ea.Expression))
                return kind.Length == 0 ? receiver + "[$range(" + i + ", " + receiver + ".length)]" : receiver + "[$wi(" + receiver + ", " + i + kind + ")]";
            return "$ref(" + receiver + ", " + i + (kind.Length == 0 ? ", 0" : kind) + ").v";
        }

        // a[^i], as C# reads it: a[a.Length - i] (no check of i itself); a[i..j], as C# makes it: Substring of a string,
        // GetSubArray of an array, Slice (GetRange) of a list. Index and Range values held in variables aren't supported.
        private string FromEnd(ExpressionSyntax ea, ExpressionSyntax index, ITypeSymbol? type, bool write, string receiver)
        {
            if (IsBuilder(type) && index is PrefixUnaryExpressionSyntax last)
                return write ? Error(index, "write sb[sb.Length - 1] = c") : "(($s, $n) => $s.at($s.length - $n))(" + receiver + ", " + Expr(last.Operand) + ")";
            if (type is null || !IsListLike(type) || type is not IArrayTypeSymbol && !IsString(type) && !IsList(type) && !IsSpan(type) && !(index is PrefixUnaryExpressionSyntax && (type.TypeKind == TypeKind.Interface || type.Name == "ReadOnlyCollection")))
                return IsView(type) && index is RangeExpressionSyntax part ? "$viewCut(" + receiver + ", " + Bound(part.LeftOperand, true) + ", " + Bound(part.RightOperand, false) + ")" : OwnFromEnd(ea, index, type, write, receiver) ?? Error(index, "^ indexes and ranges work on strings, arrays, lists, and types of yours with a Count or Length and an indexer by int, or a Slice(int, int)");
            if (index is PrefixUnaryExpressionSyntax end)
            {
                var kind = RangeKind(type);
                if (!write) return "$fromEnd(" + receiver + ", " + Expr(end.Operand) + (kind.Length == 0 ? ", 0" : kind) + ")";
                if (!IsSimple(receiver)) return Error(ea, "assign it to a local first: a[^i] = x reads it twice");
                return "$ref(" + receiver + ", " + receiver + ".length - " + Wrap(Expr(end.Operand)) + (kind.Length == 0 ? ", 0" : kind) + ").v";
            }
            if (write) return Error(ea, "a range can't be assigned to");
            var range = (RangeExpressionSyntax)index;
            if (IsSpan(type)) return "$viewCut(" + receiver + ", " + Bound(range.LeftOperand, true) + ", " + Bound(range.RightOperand, false) + ")";
            var copies = IsStructDto(ElementType(type)) ? ".map($v => " + Copy(ElementType(type)!, "$v") + ")" : "";
            return "$slice(" + receiver + ", " + Bound(range.LeftOperand, true, type is not IArrayTypeSymbol) + ", " + Bound(range.RightOperand, false, type is not IArrayTypeSymbol) + ", " + (IsString(type) ? "0" : IsList(type) ? "2" : "1") + ")" + copies;
        }

        // An Index is a number here: its value, or ~value from the end. A Range is its two.
        private static bool IsIndex(ITypeSymbol? t) => t is INamedTypeSymbol { Name: "Index", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } };
        private static bool IsRange(ITypeSymbol? t) => t is INamedTypeSymbol { Name: "Range", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } };

        private string Place(ExpressionSyntax? e, string all) => e is null ? all : IsIndex(_model.GetTypeInfo(e, _ct).Type) ? ExprCore(e, false) : "$index(" + ExprCore(e, false) + ")";

        // An end of a range: its number, and whether it's from the end.
        // (An int one of an array's is made an Index first, which checks it; a string's, a list's and a span's isn't.)
        private string Bound(ExpressionSyntax? e, bool start, bool unchecked_ = true) => e is null ? (start ? "0, false" : "0, true")
                : UnwrapParens(e) is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.IndexExpression } fromEnd
                    ? unchecked_ || _model.GetConstantValue(fromEnd.Operand, _ct) is { HasValue: true, Value: >= 0 } ? Expr(fromEnd.Operand) + ", true" : "...$ends($index(" + Expr(fromEnd.Operand) + ", true))"
                : _model.GetTypeInfo(e, _ct).Type?.SpecialType == SpecialType.System_Int32 ? (unchecked_ ? ExprCore(e, false) : Expr(e)) + ", false"
                : "...$ends(" + Expr(e) + ")";

        private static ExpressionSyntax? ArgumentSyntaxFor(IInvocationOperation? operation, int ordinal) =>
            operation?.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == ordinal && a.ArgumentKind == ArgumentKind.Explicit) is { } a ? Written(a) : null;

        // An argument's expression. For one written x! or (x), Roslyn's operation has x itself for its syntax, not the argument.
        private static ExpressionSyntax? Written(IArgumentOperation a) => (a.Syntax as ArgumentSyntax)?.Expression ?? a.Syntax as ExpressionSyntax;

        private static ITypeSymbol? ElementType(ITypeSymbol? t) => t switch
        {
            IArrayTypeSymbol a => a.ElementType,
            INamedTypeSymbol { TypeArguments.Length: 1 } n when n.SpecialType != SpecialType.System_String => n.TypeArguments[0],
            _ => null,
        };

        // What the runtime is told about a collection (see $versioned): "" an array or a string, ", 1" a List<T>, ", 2" an
        // interface (IList<T>...), which may be either: only a list has a version. Both throw a list's message.
        private static string RangeKind(ITypeSymbol t) => t.SpecialType == SpecialType.System_String || t is IArrayTypeSymbol || IsSpan(t) ? "" : IsList(t) ? ", 1" : ", 2";

        // a?.B..., where JavaScript's ?. can carry the chain; else (a?.Substring(1), a?[i], which call a function with a)
        // the whole chain is guarded: (a == null ? null : ...), as C# skips all of it.
        private string ConditionalAccess(ConditionalAccessExpressionSyntax ca)
        {
            var receiver = Wrap(Expr(ca.Expression));
            var (savedBinding, savedType, savedGuard) = (_binding, _bindingType, _guard);
            // A receiver read twice must be a name; another is held by a parameter, named so it can be told apart.
            // (a?.X += v reads and writes it: a name of its own lets every read of it be told apart.)
            var assigns = ca.WhenNotNull is AssignmentExpressionSyntax && !HasAwait(ca.WhenNotNull);
            var simple = IsSimple(receiver) && !ComputedRead(ca.Expression) && !assigns;
            // It ends in 𝑥 (U+1D465, a letter, so a valid name): replacing $c3𝑥 leaves $c30𝑥 alone, and no string literal holds
            // it, since Str writes every surrogate as \uXXXX.
            // (An assignment's is a plain name, $a3_, which can be read twice.)
            var name = simple ? receiver : assigns ? "$a" + _temp++ + "_" : "$c" + _temp++ + "\U0001D465";
            _binding = name;
            _bindingType = _model.GetTypeInfo(ca.Expression, _ct).Type;
            _guard = false;
            var result = Expr(ca.WhenNotNull);
            if (result.Length > 0 && result[0] == Binding) result = result.Substring(1); // never consumed: shouldn't happen
            // JavaScript's ?. short-circuits a chain of members and calls only: a?.b.c(x) is fine, but in $at(a?.b, 0),
            // a?.b.length === x or [...a?.b] the rest still runs when a is null. So unless the result is such a chain
            // from the receiver, the whole of it is guarded, as C# skips all of it.
            // (Guarded, the receiver isn't null; and a?.x = 1, a template that assigns, isn't JavaScript.)
            var guarded = _guard || !(result.StartsWith(name + "?", StringComparison.Ordinal) && IsAtomic(result));
            (_binding, _bindingType, _guard) = (savedBinding, savedType, savedGuard);
            if (!guarded)
            {
                var chain = simple ? result : result.Replace(name, receiver);
                // JavaScript's a?.b is undefined when a is null, which a list's Contains/IndexOf and JSON tell from null.
                // (Inside a longer ?. chain, or as a statement, the value isn't kept.)
                return ca.Parent is ConditionalAccessExpressionSyntax outer && outer.WhenNotNull == ca || ca.Parent is ExpressionStatementSyntax
                    ? chain : "(" + chain + " ?? null)";
            }
            if (result.StartsWith(name + "?.", StringComparison.Ordinal))
                result = name + result.Substring(name.Length + (result.Length > name.Length + 2 && result[name.Length + 2] is '[' or '(' ? 2 : 1));
            if (!simple) result = result.Replace(name + "?.[", name + "[").Replace(name + "?.(", name + "(").Replace(name + "?.", name + ".");
            if (simple) return "(" + receiver + " == null ? null : " + result + ")";
            if (ca.WhenNotNull.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any())
                return Error(ca, "assign it to a local first: this ?. awaits, and its receiver is read twice");
            return "((" + name + ") => " + name + " == null ? null : " + result + ")(" + receiver + ")";
        }

        // What an if, a loop or ?: asks: a bool, or a value of a type of the app's that says itself whether it's true (operator true).
        private string Condition(ExpressionSyntax e) =>
            _model.GetTypeInfo(e, _ct) is { Type: { } type, ConvertedType: var to } && to?.SpecialType != SpecialType.System_Boolean && Underlying(type) is INamedTypeSymbol own
            && Bases(own).SelectMany(b => b.GetMembers("op_True")).OfType<IMethodSymbol>().FirstOrDefault() is { } asks ? OperatorCall(asks, e, new[] { Expr(e) }, new ITypeSymbol?[] { type }) : Expr(e);

        private string Binary(BinaryExpressionSyntax b)
        {
            var kind = b.Kind();
            if (kind is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression && _model.GetTypeInfo(b, _ct).Type is { SpecialType: not SpecialType.System_Boolean, TypeKind: not (TypeKind.Error or TypeKind.Dynamic) } joined)
                return Error(b, $"'{b.OperatorToken.Text}' of two '{joined.Name}' values runs the type's operators true, false and {b.OperatorToken.Text[0]}, which isn't supported; write the test with bool values");
            // typeof(T) == typeof(int), in code written out for each T.
            if (kind is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression && UnwrapParens(b.Left) is TypeOfExpressionSyntax one && UnwrapParens(b.Right) is TypeOfExpressionSyntax two
                && _model.GetTypeInfo(one.Type, _ct).Type is { } first && _model.GetTypeInfo(two.Type, _ct).Type is { } second && !Open(first = Closed(first)) && !Open(second = Closed(second)))
                return SymbolEqualityComparer.Default.Equals(first, second) == (kind == SyntaxKind.EqualsExpression) ? "true" : "false";
            if (SameType(b) is { } alike) return alike;
            if (kind == SyntaxKind.AsExpression && EnumValues(b.Left, _model.GetTypeInfo(b.Right, _ct).Type) is { } values) return values;
            if (kind == SyntaxKind.AsExpression && AsPlainItems(b.Left, TypeOf(b.Left) is { } listed ? Closed(listed) : null, _model.GetTypeInfo(b.Right, _ct).Type, () => "$a") is { } plain) return "(($a) => $a == null ? null : " + plain + ")(" + Expr(b.Left) + ")";
            if (kind == SyntaxKind.AsExpression)
                return _model.GetTypeInfo(b.Right, _ct).Type is { } asType && _model.ClassifyConversion(b.Left, asType).IsImplicit
                    ? _model.GetTypeInfo(b.Left, _ct).Type is { } boxes && Held(boxes, asType) ? Box(Expr(b.Left), boxes) : Expr(b.Left)
                    : TypeTest("$a", _model.GetTypeInfo(b.Left, _ct).Type, _model.GetTypeInfo(b.Right, _ct).Type!, out var whyAs) is { } isOne ? "(($a) => " + isOne + " ? " + (IsObject(TypeOf(b.Left)) ? PlainOf(Unboxed("$a", Closed(_model.GetTypeInfo(b.Right, _ct).Type!)), _model.GetTypeInfo(b.Right, _ct).Type!)
                        : Held(TypeOf(b.Left) is { } held ? Closed(held) : null, _model.GetTypeInfo(b.Right, _ct).Type) ? Box("$a", TypeOf(b.Left)!) : "$a") + " : null)(" + Expr(b.Left) + ")" : Error(b, whyAs!);
            // x is Color.Red, x is Max: written as a type test, it's a constant pattern.
            if (kind == SyntaxKind.IsExpression && _model.GetOperation(b, _ct) is IIsPatternOperation { Pattern: IConstantPatternOperation } matched && _model.GetConstantValue(b.Right, _ct) is { HasValue: true, Value: var tested })
                return IsObject(TypeOf(b.Left)) ? "(($a) => " + HeldTest("$a", b.Right) + ")(" + Expr(b.Left) + ")"
                    : Untyped(matched.Value.Type) ? Error(b, UntypedReason)
                    : tested is null ? Wrap(NullTested(b.Left)) + " == null"
                    : IsNaN(b.Right) ? "Number.isNaN(" + Expr(b.Left) + ")"
                    : Wrap(Expr(b.Left)) + " === " + Wrap(Expr(b.Right));
            if (kind == SyntaxKind.IsExpression)
                return _model.GetTypeInfo(b.Right, _ct).Type is not { } isType ? Error(b, "the type can't be resolved")
                    : TypeTest("$a", _model.GetTypeInfo(b.Left, _ct).Type, isType, out var whyNot) is { } typeTest ? "(($a) => " + typeTest + ")(" + Expr(b.Left) + ")" : Error(b, whyNot!);
            // x == null is a null test whatever == the type defines.
            var nullTest = kind is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression && (IsNullLiteral(b.Left) || IsNullLiteral(b.Right));
            // Of an interface of the app's, == asks whether they're one object, whatever they compare by (a struct is another object each time it's boxed).
            if (!nullTest && kind is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression && (Faced(TypeOf(b.Left)) || Faced(TypeOf(b.Right)))
                && new[] { TypeOf(b.Left), TypeOf(b.Right) }.All(x => x is { TypeKind: TypeKind.Class, SpecialType: SpecialType.None } && IsAppCode((INamedTypeSymbol)x) || x is { TypeKind: TypeKind.Interface } && IsAppCode((INamedTypeSymbol)x))
                && OperatorOf(b) is not IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator })
                return "((" + Expr(b.Left) + " ?? null)" + (kind == SyntaxKind.EqualsExpression ? " === " : " !== ") + "(" + Expr(b.Right) + " ?? null))";
            if (!nullTest && kind is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression && ValueEquality(b) is { } equality) return equality;
            if (!nullTest && (IsTime(TypeOf(b.Left)) || IsTime(TypeOf(b.Right))) && kind is not (SyntaxKind.CoalesceExpression or SyntaxKind.AddExpression)
                || kind == SyntaxKind.AddExpression && IsTime(TypeOf(b.Left)) && IsTime(TypeOf(b.Right)))
                return TimeOperator(kind, TypeOf(b.Left), TypeOf(b.Right), Expr(b.Left), Expr(b.Right), b) ?? Error(b, "this operator isn't supported");
            // (Asked before its operands are translated: a long a + b + c... would be translated twice at every level.)
            if (!nullTest && OperatorOf(b) is IMethodSymbol operation && IsOwnOperator(operation))
                return OperatorCall(operation, b, new[] { Value(b.Left), Value(b.Right) }, new[] { _model.GetTypeInfo(b.Left, _ct).ConvertedType, _model.GetTypeInfo(b.Right, _ct).ConvertedType });
            if (!nullTest && UserOperator(b, OperatorOf(b)) is { } refused) return refused;
            if (!nullTest && kind is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression && new[] { TypeOf(b.Left), TypeOf(b.Right) } is var both
                && both.All(x => x is IArrayTypeSymbol || Collected(x) || IsList(x) || IsHash(x)) && both.Any(x => x is IArrayTypeSymbol || Collected(x)))
                return "$eid(" + Expr(b.Left) + (kind == SyntaxKind.EqualsExpression ? ") === $eid(" : ") !== $eid(") + Expr(b.Right) + ")";
            if (!nullTest && kind is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression
                && (Untyped(TypeOf(b.Left)) || Untyped(TypeOf(b.Right))))
            {
                // (Of interfaces, == asks whether they're one object: a struct would be another each time it's boxed.)
                if (new[] { TypeOf(b.Left), TypeOf(b.Right) }.All(x => x is { TypeKind: TypeKind.Class, SpecialType: SpecialType.None } && IsAppCode((INamedTypeSymbol)x) || OnlyObjects(x)))
                    return Wrap(Expr(b.Left)) + (kind == SyntaxKind.EqualsExpression ? " === " : " !== ") + Wrap(Expr(b.Right));
                return Error(b, UntypedReason);
            }
            if (!nullTest && kind is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression
                && (IsDelegate(TypeOf(b.Left)) || IsDelegate(TypeOf(b.Right))))
                { if (ClientSources.ProjectOf(b.SyntaxTree) != ClientFramework.Project) return Error(b, DelegateEquality); } // (there: whether -= found it)
            if (kind is SyntaxKind.AddExpression or SyntaxKind.SubtractExpression && IsDelegateCombination(b.Left))
                return (kind == SyntaxKind.AddExpression ? "$both(" : "$less(") + Value(b.Left) + ", " + Value(b.Right) + ")";
            var left = TypeOf(b.Left);
            var right = TypeOf(b.Right);
            var result = _model.GetTypeInfo(b, _ct).Type;
            var op = b.OperatorToken.Text;

            if (kind == SyntaxKind.AddExpression && (IsString(left) || IsString(right) || IsString(result)))
                return Wrap(Text(b.Left)) + " + " + Wrap(Text(b.Right));

            switch (kind)
            {
                case SyntaxKind.EqualsExpression:
                case SyntaxKind.NotEqualsExpression:
                    var loose = IsNullLiteral(b.Left) || IsNullLiteral(b.Right); // == null also matches undefined
                    op = kind == SyntaxKind.EqualsExpression ? (loose ? "==" : "===") : (loose ? "!=" : "!==");
                    if (loose) return Wrap(NullTested(b.Left)) + " " + op + " " + Wrap(NullTested(b.Right));
                    if (IsDecimalType(_model.GetTypeInfo(b.Left, _ct).ConvertedType) || IsDecimalType(_model.GetTypeInfo(b.Right, _ct).ConvertedType))
                        return (kind == SyntaxKind.EqualsExpression ? "" : "!") + "$deq(" + Expr(b.Left) + ", " + Expr(b.Right) + ")";
                    // Both may be null: one may be undefined instead (a missing data-* value, a ?. that stopped), which ===
                    // tells apart from null. ?? null makes them the same, as .NET's one null.
                    if (!loose && MayBeNull(b.Left) && MayBeNull(b.Right))
                        return "(" + Wrap(Expr(b.Left)) + " ?? null) " + op + " (" + Wrap(Expr(b.Right)) + " ?? null)"; // Wrap: ?? can't mix with || unparenthesized
                    break;
                case SyntaxKind.AddExpression:
                case SyntaxKind.SubtractExpression:
                case SyntaxKind.MultiplyExpression:
                case SyntaxKind.ModuloExpression:
                case SyntaxKind.DivideExpression:
                    return Arithmetic(kind, result, Expr(b.Left), Expr(b.Right));
                case SyntaxKind.BitwiseAndExpression:
                case SyntaxKind.BitwiseOrExpression:
                case SyntaxKind.ExclusiveOrExpression:
                    if (IsBool(left) || IsBool(right)) return BoolOp(kind, IsNullable(left) || IsNullable(right) || IsNullable(result), Expr(b.Left), Expr(b.Right));
                    return Arithmetic(kind, result, Expr(b.Left), Expr(b.Right));
                case SyntaxKind.LeftShiftExpression:
                case SyntaxKind.RightShiftExpression:
                case SyntaxKind.UnsignedRightShiftExpression:
                    return Arithmetic(kind, result, Expr(b.Left), Expr(b.Right));
                case SyntaxKind.LessThanExpression:
                case SyntaxKind.LessThanOrEqualExpression:
                case SyntaxKind.GreaterThanExpression:
                case SyntaxKind.GreaterThanOrEqualExpression:
                    if (IsDecimalType(_model.GetTypeInfo(b.Left, _ct).ConvertedType) || IsDecimalType(_model.GetTypeInfo(b.Right, _ct).ConvertedType))
                        return IsNullable(left) || IsNullable(right) ? "(($a, $b) => $a != null && $b != null && $dcmp($a, $b) " + op + " 0)(" + Expr(b.Left) + ", " + Expr(b.Right) + ")"
                            : "$dcmp(" + Expr(b.Left) + ", " + Expr(b.Right) + ") " + op + " 0";
                    // Lifted: false when either side is null (JavaScript has null >= 0).
                    if (IsNullable(left) || IsNullable(right))
                        return "(($a, $b) => $a != null && $b != null && $a " + op + " $b)(" + Expr(b.Left) + ", " + Expr(b.Right) + ")";
                    break;
            }
            // c ?? 0 with a char? c is an int: the left converted, which Roslyn's converted type of it doesn't always say.
            if (kind == SyntaxKind.CoalesceExpression && OwnConverted(b.Left) is null && left is not null && result is not null
                && _compilation.ClassifyConversion(Underlying(left)!, result) is { IsUserDefined: true, IsImplicit: true, MethodSymbol: { } converting } && IsOwnOperator(converting))
                return "(($a) => $a == null ? null : " + OwnConversion(converting, "$a", Underlying(left), result, b) + ")(" + Expr(b.Left) + ") ?? " + Wrap(Expr(b.Right));
            if (kind == SyntaxKind.CoalesceExpression)
                return Wrap(Converted(Expr(b.Left), _model.GetTypeInfo(b.Left, _ct).ConvertedType ?? left, result)) + " " + op + " " + Wrap(Expr(b.Right));
            return Wrap(Expr(b.Left)) + " " + op + " " + Wrap(Expr(b.Right));
        }

        private static readonly Dictionary<SyntaxKind, string> Operators = new()
        {
            [SyntaxKind.AddExpression] = "+", [SyntaxKind.SubtractExpression] = "-", [SyntaxKind.MultiplyExpression] = "*",
            [SyntaxKind.DivideExpression] = "/", [SyntaxKind.ModuloExpression] = "%", [SyntaxKind.BitwiseAndExpression] = "&",
            [SyntaxKind.BitwiseOrExpression] = "|", [SyntaxKind.ExclusiveOrExpression] = "^", [SyntaxKind.LeftShiftExpression] = "<<",
            [SyntaxKind.RightShiftExpression] = ">>", [SyntaxKind.UnsignedRightShiftExpression] = ">>>",
        };

        private static readonly Dictionary<SyntaxKind, SyntaxKind> Compound = new()
        {
            [SyntaxKind.AddAssignmentExpression] = SyntaxKind.AddExpression, [SyntaxKind.SubtractAssignmentExpression] = SyntaxKind.SubtractExpression,
            [SyntaxKind.MultiplyAssignmentExpression] = SyntaxKind.MultiplyExpression, [SyntaxKind.DivideAssignmentExpression] = SyntaxKind.DivideExpression,
            [SyntaxKind.ModuloAssignmentExpression] = SyntaxKind.ModuloExpression, [SyntaxKind.AndAssignmentExpression] = SyntaxKind.BitwiseAndExpression,
            [SyntaxKind.OrAssignmentExpression] = SyntaxKind.BitwiseOrExpression, [SyntaxKind.ExclusiveOrAssignmentExpression] = SyntaxKind.ExclusiveOrExpression,
            [SyntaxKind.LeftShiftAssignmentExpression] = SyntaxKind.LeftShiftExpression, [SyntaxKind.RightShiftAssignmentExpression] = SyntaxKind.RightShiftExpression,
            [SyntaxKind.UnsignedRightShiftAssignmentExpression] = SyntaxKind.UnsignedRightShiftExpression,
        };

        // a op b as C# computes it in type: integers wrap at their size, integer division and % throw on zero (and on
        // int.MinValue / -1), and a nullable operand that is null makes the result null.
        private string Arithmetic(SyntaxKind kind, ITypeSymbol? type, string a, string b)
        {
            type = Counted(type);
            string Core(string x, string y)
            {
                var op = Operators[kind];
                if (IsWide(Underlying(type))) return WideArithmetic(kind, Underlying(type)!, x, y);
                if (IsFloat(type)) return "Math.fround(" + Wrap(x) + " " + op + " " + Wrap(y) + ")"; // computed as a double, then rounded: as exact as .NET's float
                if (IntRange(type) is null) return Wrap(x) + " " + op + " " + Wrap(y); // integers and enums (by their underlying type) wrap
                var unsigned = IntRange(type) == (uint.MinValue, uint.MaxValue);
                switch (kind)
                {
                    case SyntaxKind.DivideExpression: return Underlying(type)?.SpecialType is SpecialType.System_SByte or SpecialType.System_Int16 ? Fit(type, "$div(" + x + ", " + y + ")") : "$div(" + x + ", " + y + ")";
                    case SyntaxKind.ModuloExpression: return "$mod(" + x + ", " + y + ")";
                    case SyntaxKind.MultiplyExpression: return Fit(type, _over ? Wrap(x) + " * " + Wrap(y) : "Math.imul(" + x + ", " + y + ")");
                    case SyntaxKind.RightShiftExpression when unsigned: op = ">>>"; break;
                    // JavaScript's bitwise operators already give an int.
                    case SyntaxKind.BitwiseAndExpression or SyntaxKind.BitwiseOrExpression or SyntaxKind.ExclusiveOrExpression
                        or SyntaxKind.LeftShiftExpression or SyntaxKind.RightShiftExpression when IntRange(type) == (int.MinValue, int.MaxValue):
                        return Wrap(x) + " " + op + " " + Wrap(y);
                }
                return Fit(type, Wrap(x) + " " + op + " " + Wrap(y));
            }
            return IsNullable(type) ? "(($a, $b) => $a == null || $b == null ? null : " + Core("$a", "$b") + ")(" + a + ", " + b + ")" : Core(a, b);
        }

        // An integer value cut to the size of an integral type, as unchecked C# does; anything else as it is.
        private string Fit(ITypeSymbol? type, string code)
        {
            if (IntRange(type) is null) return code;
            if (_over && IntRange(type) is var (low, high)) return "$chk(" + code + ", " + low.ToString(CultureInfo.InvariantCulture) + ", " + high.ToString(CultureInfo.InvariantCulture) + ")";
            var u = Underlying(type);
            if (u is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } e }) u = e;
            return "(" + Wrap(code) + u!.SpecialType switch
            {
                SpecialType.System_SByte => " << 24 >> 24",
                SpecialType.System_Byte => " & 255",
                SpecialType.System_Int16 => " << 16 >> 16",
                SpecialType.System_UInt16 => " & 65535",
                SpecialType.System_UInt32 => " >>> 0",
                _ => " | 0",
            } + ")";
        }

        // ++ and --: wrapped like any integer arithmetic, and null stays null.
        private string Step(ExpressionSyntax node, ExpressionSyntax operand, bool increment, bool postfix)
        {
            var type = _model.GetTypeInfo(operand, _ct).Type;
            if (type is not null) type = Closed(type); // (a T, a T?)
            if (OperatorOf(node) is IMethodSymbol { IsStatic: false } changes && IsOwnOperator(changes)) return postfix && node.Parent is not ExpressionStatementSyntax and not ForStatementSyntax ? Error(node, "this ++ or -- changes the object itself; do it on its own line") : Changed(changes, node, operand, null);
            // An operator of a data type's: what it gives is assigned.
            if (IsOwnOperator(OperatorOf(node)) && OperatorOf(node) is IMethodSymbol own && type is not null
                && SymbolEqualityComparer.Default.Equals(own.ReturnType, own.Parameters[0].Type) && SymbolEqualityComparer.Default.Equals(own.ReturnType, IsNullable(own.ReturnType) ? type : Underlying(type)))
            {
                if (OwnMethod(own, node) is not { } step) return "undefined";
                if (IsNullable(type) && !IsNullable(own.ReturnType)) step = "($n => $n == null ? null : " + step + "($n))"; // (lifted)
                string Taken(string x) => IsStructDto(type) ? Copy(type, x) : x;
                return ReadWrite(operand, Target(operand), null, node, (t, read) => postfix ? "(($o) => (" + t + " = " + step + "(" + Taken("$o") + "), $o))(" + read + ")" : Taken("(" + t + " = " + step + "(" + Taken(read) + "))"))
                       ?? Error(node, "assign it to a local first: ++ and -- read it twice");
            }
            if (UserOperator(node, OperatorOf(node)) is { } refused) return refused;
            // i++ of a type that converts itself to a number and back.
            if (type is INamedTypeSymbol stepped && Underlying(stepped) is INamedTypeSymbol data && IsDto(data))
            {
                var numbers = data.GetMembers("op_Implicit").OfType<IMethodSymbol>().Where(x => SymbolEqualityComparer.Default.Equals(x.Parameters[0].Type, data) && (IsNumeric(x.ReturnType) && !IsNullable(x.ReturnType) || IsWide(x.ReturnType))).ToList();
                if (IsNullable(type) || UserOperator(node, OperatorOf(node)) is not null || numbers.Count != 1 || numbers[0] is not { ReturnType: { } number } into
                    || _compilation.ClassifyConversion(number, type) is not { IsUserDefined: true, IsImplicit: true, MethodSymbol: { } back }) return Error(node, "++ and -- convert this value with code of yours; write x = x + 1");
                string Stepped(string x) => OwnConversion(back, Arithmetic(increment ? SyntaxKind.AddExpression : SyntaxKind.SubtractExpression, number, OwnConversion(into, x, type, number, node), One(number)), number, type, node);
                return ReadWrite(operand, Target(operand), null, node, (t, read) => postfix ? "(($o) => (" + t + " = " + Stepped("$o") + ", $o))(" + read + ")" : "(" + t + " = " + Stepped(read) + ")")
                       ?? Error(node, "assign it to a local first: ++ and -- read it twice");
            }
            var target = Target(operand);
            if (IsChar(type))
            {
                // A char is a one-letter string: the letter of the next code.
                string Next(string x) => IsNullable(type) ? "(($c) => $c == null ? null : " + Letter("$c") + ")(" + x + ")" : Letter(x);
                string Letter(string x) => "String.fromCharCode(" + x + ".charCodeAt(0) " + (increment ? "+" : "-") + " 1 & 65535)";
                return ReadWrite(operand, target, null, node, (t, read) => postfix ? "(($o) => (" + t + " = " + Next("$o") + ", $o))(" + read + ")" : "(" + t + " = " + Next(read) + ")")
                       ?? Error(node, "assign it to a local first: ++ and -- read it twice");
            }
            type = Counted(type);
            var op = increment ? "++" : "--";
            if (IntRange(type) is null && !IsFloat(type) && !IsNullable(type) && !IsWide(type)) return postfix ? Wrap(target) + op : op + Wrap(target);
            var kind = increment ? SyntaxKind.AddExpression : SyntaxKind.SubtractExpression;
            return ReadWrite(operand, target, null, node, (t, read) => postfix
                       ? "(($o) => (" + t + " = " + Arithmetic(kind, type, "$o", One(type)) + ", $o))(" + read + ")"
                       : "(" + t + " = " + Arithmetic(kind, type, read, One(type)) + ")")
                   ?? Error(node, "assign it to a local first: ++ and -- on integers read it twice");
        }

        // x op= y and x++, which read their target and then write it: build(target, read). A target that can't be read
        // twice (points[0].X, Get().Count, list[i + 1]) is held once, as C# evaluates it once: its receiver, or the
        // element's $ref, in a parameter. Null when it can't be held.
        private string? ReadWrite(ExpressionSyntax left, string target, ExpressionSyntax? value, SyntaxNode node, Func<string, string, string> build)
        {
            if (ReadsTwice(target) && !ComputedRead(left)) return build(target, ReadOf(left, target));
            // (A static field: its type's state is made once, whoever asks.)
            if (Regex.IsMatch(target, @"^\$C\.\$m\d+\(\)\.[\w$]+$")) return build(target, target);
            if ((Refers(left) || target.StartsWith("$stat(", StringComparison.Ordinal) || target.StartsWith("$indexed(", StringComparison.Ordinal) && UnwrapParens(left) is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax }) && target.EndsWith(".v", StringComparison.Ordinal))
                return value is not null && value.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any() ? Error(value, "assign it to a local first: the value awaits, and the target is read and written around it")
                    : "(($w) => " + build("$w.v", "$w.v") + ")(" + target.Substring(0, target.Length - 2) + ")";
            while (left is ParenthesizedExpressionSyntax p) left = p.Expression;
            // A data type's own property by its bare name (Count++ in its constructor): its object is a name already.
            if (left is IdentifierNameSyntax && _self is not null && IsMemberValue(_model.GetSymbolInfo(left, _ct).Symbol)) return build(target, ReadOf(left, target));
            if (left is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } && _model.GetSymbolInfo(left, _ct).Symbol is IPropertySymbol { IsStatic: false }) return build(target, ReadOf(left, target));
            var held = "$h" + _temp++;
            string holder, heldTarget, heldRead;
            if (left is MemberAccessExpressionSyntax ma && ma.Expression is not BaseExpressionSyntax
                && _model.GetSymbolInfo(ma, _ct).Symbol is var held0 && (IsMemberValue(held0) || held0 is IFieldSymbol { IsStatic: false, ContainingType.IsTupleType: true } || held0 is IPropertySymbol { IsStatic: false, IsIndexer: false, ContainingType.TypeKind: TypeKind.Interface } && IsAppCode(held0.ContainingType)))
            {
                holder = Wrap(Expr(ma.Expression));
                heldTarget = Member(ma, ma.Expression, write: true, receiverCode: held);
                heldRead = ReadOf(left, heldTarget) == heldTarget ? heldTarget : Member(ma, ma.Expression, write: false, receiverCode: held);
            }
            else if (left is ElementAccessExpressionSyntax ea && ElementAccess(ea, write: true, byRef: true) is { } byRef
                     && (byRef.StartsWith("$ref(", StringComparison.Ordinal) || byRef.StartsWith("$hashRef(", StringComparison.Ordinal) || byRef.StartsWith("$gridRef(", StringComparison.Ordinal) || byRef.StartsWith("$indexed(", StringComparison.Ordinal)) && byRef.EndsWith(").v", StringComparison.Ordinal))
            {
                holder = byRef.Substring(0, byRef.Length - 2);
                heldTarget = heldRead = held + ".v";
            }
            else return null;
            if (!ReadsTwice(heldTarget) && !heldTarget.EndsWith(".v", StringComparison.Ordinal) && !heldTarget.StartsWith("$self(" + held + ")", StringComparison.Ordinal)) return null;
            // The rest runs in an arrow function, where await can't.
            if (value is not null && value.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any())
                return Error(value, "assign it to a local first: the value awaits, and the target is read and written around it");
            return "((" + held + ") => " + build(heldTarget, heldRead) + ")(" + holder + ")";
        }

        private static bool IsNullable(ITypeSymbol? t) => t?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

        // A target that can be read again without side effects: a name, a member chain, or one indexed (and checked, see
        // ElementAccess) by a name or number.
        private static bool ReadsTwice(string code) =>
            IsSimple(code) || Regex.IsMatch(code, @"^(?<r>" + Chain + @")(\[\$range\(([A-Za-z_$][\w$]*|\d+), \k<r>\.length(, 1)?\)\]|\[\$wi\(\k<r>, ([A-Za-z_$][\w$]*|\d+), [12]\)\])$");

        // e += 1m, where the app's code converts e to a decimal, and the sum back to e's type.
        private string ConvertedCompound(AssignmentExpressionSyntax a, ICompoundAssignmentOperation compound)
        {
            var type = _model.GetTypeInfo(a.Left, _ct).Type;
            if (_model.GetSymbolInfo(a, _ct).Symbol is not IMethodSymbol { Parameters.Length: 2 } op || !Compound.TryGetValue(a.Kind(), out var kind)
                || !IsOwnOperator(op) && !(IsNumeric(op.ReturnType) || IsWide(op.ReturnType) || IsString(op.ReturnType) && a.IsKind(SyntaxKind.AddAssignmentExpression)))
                return Error(a, "this compound assignment converts its target with code of yours; write x = x op y");
            string Through(IMethodSymbol? conversion, string code, ITypeSymbol? from, ITypeSymbol? to) => conversion is null ? Converted(code, from, to) : OwnConversion(conversion, code, from, to, a);
            var by = IsString(op.ReturnType) && !IsOwnOperator(op) ? Wrap(Text(a.Right)) : Value(a.Right);
            // (Lifted: Roslyn gives the operator of the values, whose target may be null.)
            ITypeSymbol Lifted(ITypeSymbol x) => IsNullable(type) && x.IsValueType && !IsNullable(x) ? _compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(x) : x;
            return ReadWrite(a.Left, Target(a.Left), a.Right, a, (t, r) =>
                {
                    var read = Through(compound.InConversion.MethodSymbol, r, type, Lifted(op.Parameters[0].Type));
                    var made = (IsOwnOperator(op) ? OperatorCall(op, a, new[] { read, by }, new[] { IsNullable(type) ? type : op.Parameters[0].Type, _model.GetTypeInfo(a.Right, _ct).ConvertedType }) : null) ?? (IsString(op.ReturnType) ? "(" + Wrap(read) + " ?? \"\") + " + by : Arithmetic(kind, Lifted(op.ReturnType), read, by));
                    return t + " = " + Through(compound.OutConversion.MethodSymbol, made, Lifted(op.ReturnType), type);
                })
                ?? Error(a, "assign it to a local first: this compound assignment reads it twice; write x = x op y");
        }

        // x += y and x++ by an operator that changes x itself (C# 14: public void operator +=(int n)): called on x, which is the value.
        private string Changed(IMethodSymbol op, ExpressionSyntax node, ExpressionSyntax target, ExpressionSyntax? given)
        {
            var type = op.ContainingType;
            if (given is not null && type.IsValueType && StructMayBeReplaced(target, given)) return Error(node, "assign it to a local first: the value may replace the struct it's added to");
            // (Of a T : IAdd that's a struct here: the struct's own.)
            if (type.TypeKind == TypeKind.Interface && _model.GetTypeInfo(target, _ct).Type is ITypeParameterSymbol its && Closed(its) is INamedTypeSymbol { IsValueType: true } stands && stands.FindImplementationForInterfaceMember(AsClosed(op)) is IMethodSymbol { ContainingType.IsValueType: true } there)
                (op, type) = (there, there.ContainingType);
            var value = given is null ? "" : ", " + Converted(Value(given), _model.GetTypeInfo(given, _ct).ConvertedType, op.Parameters[0].Type);
            if (!type.IsValueType) // (the one the object's own type has)
            {
                string Of(string self, params string[] with) => OwnCall(op, self, with.ToList(), node) ?? Error(node, NotInBrowser(op));
                if (node.Parent is ExpressionStatementSyntax) return given is null ? Of(Expr(target)) : Of(Expr(target), value.Substring(2));
                return given is null ? "(($o) => (" + Of("$o") + ", $o))(" + Expr(target) + ")" : "(($o, $x) => (" + Of("$o", "$x") + ", $o))(" + Expr(target) + value + ")";
            }
            if (OwnMethod(op, node) is not { } own) return "undefined";
            var self = Expr(target);
            if (node.Parent is ExpressionStatementSyntax) return own + "(" + self + value + ")";
            return "(($o" + (given is null ? "" : ", $x") + ") => (" + own + "($o" + (given is null ? "" : ", $x") + "), " + Copy(type, "$o") + "))(" + self + value + ")";
        }

        private string Assignment(AssignmentExpressionSyntax a)
        {
            if (a.Right is RefExpressionSyntax to) // x = ref b[0]
                return _model.GetSymbolInfo(a.Left, _ct).Symbol is ILocalSymbol { RefKind: not RefKind.None } refers ? LocalName(refers) + " = " + RefArgument(to.Expression, to) : Error(a, "only a ref local can be made to refer to another variable");
            if (a.Left is TupleExpressionSyntax || a.Left is DeclarationExpressionSyntax) return Deconstruct(a);
            // e => _ = Refresh(): the value is evaluated and nothing kept (as a statement, see Translate).
            if (a.IsKind(SyntaxKind.SimpleAssignmentExpression) && _model.GetOperation(a.Left, _ct) is IDiscardOperation) return Wrap(Value(a.Right));
            if (_model.GetSymbolInfo(a.Left, _ct).Symbol is IEventSymbol handled && !a.IsKind(SyntaxKind.SimpleAssignmentExpression)) return EventAssignment(a, handled);
            if (_model.GetOperation(a, _ct) is ICompoundAssignmentOperation { } compound && (compound.InConversion.IsUserDefined || compound.OutConversion.IsUserDefined)) return ConvertedCompound(a, compound);
            if (!a.IsKind(SyntaxKind.SimpleAssignmentExpression) && OperatorOf(a) is IMethodSymbol { IsStatic: false } changes && IsOwnOperator(changes))
                return Changed(changes, a, a.Left, a.Right);
            if (!a.IsKind(SyntaxKind.SimpleAssignmentExpression) && OperatorOf(a) is IMethodSymbol combine && IsOwnOperator(combine))
            {
                var by = Value(a.Right);
                return ReadWrite(a.Left, Target(a.Left), a.Right, a, (t, r) => t + " = " + OperatorCall(combine, a, new[] { IsStructDto(combine.Parameters[0].Type) ? Copy(combine.Parameters[0].Type, r) : r, by }, new[] { _model.GetTypeInfo(a.Left, _ct).Type, _model.GetTypeInfo(a.Right, _ct).ConvertedType }))
                       ?? Error(a, "assign it to a local first: this compound assignment reads it twice; write x = x op y");
            }
            if (UserOperator(a, OperatorOf(a)) is { } refused) return refused;
            if (a.Kind() is SyntaxKind.AddAssignmentExpression or SyntaxKind.SubtractAssignmentExpression && IsDelegateCombination(a.Left))
            {
                var handler = Value(a.Right);
                return ReadWrite(a.Left, Target(a.Left), a.Right, a, (t, r) => t + " = " + (a.IsKind(SyntaxKind.AddAssignmentExpression) ? "$both(" : "$less(") + r + ", " + handler + ")")
                       ?? Error(a, "assign it to a local first: this compound assignment reads it twice; write x = x + y");
            }
            var leftType = _model.GetTypeInfo(a.Left, _ct).Type;
            // Kind = "node" in a constructor, for a get-only property: .NET sets the declaring type's own field, which nobody
            // reads when the object's type overrides the property.
            if (_self is not null && UnwrapParens(a.Left) is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax }
                && _model.GetSymbolInfo(UnwrapParens(a.Left), _ct).Symbol is IPropertySymbol { SetMethod: null, IsStatic: false } own && Overridable(own))
            {
                var overridden = OverriddenBelow(own);
                if (!a.IsKind(SyntaxKind.SimpleAssignmentExpression) && (overridden || _recording)) return Error(a, "write x = x op y: the property is virtual");
                if (overridden) return DataValue(own.Type, a.Right);
                if (_recording) return "$skip && $skip.has(" + Str(SkipKey(own)) + ") ? " + Wrap(DataValue(own.Type, a.Right)) + " : (" + Self(own) + " = " + DataValue(own.Type, a.Right) + ")";
            }
            if (a.Kind() is SyntaxKind.AndAssignmentExpression or SyntaxKind.OrAssignmentExpression or SyntaxKind.ExclusiveOrAssignmentExpression && IsBool(leftType))
            {
                var boolValue = Value(a.Right);
                return ReadWrite(a.Left, Target(a.Left), a.Right, a, (t, r) => t + " = " + BoolOp(Compound[a.Kind()], IsNullable(leftType), r, boolValue))
                       ?? Error(a, "assign it to a local first: this compound assignment reads it twice; write x = x & y");
            }
            if (a.Kind() is not (SyntaxKind.SimpleAssignmentExpression or SyntaxKind.CoalesceAssignmentExpression) && IsChar(leftType))
            {
                if (IsNullable(leftType) || !Compound.TryGetValue(a.Kind(), out var lettered)) return Error(a, "this compound assignment on a char isn't supported; write c = (char)(c + 1)");
                var codes = Expr(a.Right);
                return ReadWrite(a.Left, Target(a.Left), a.Right, a, (t, r) => t + " = String.fromCharCode(" + Arithmetic(lettered, _compilation.GetSpecialType(SpecialType.System_Int32), r + ".charCodeAt(0)", codes) + " & 65535)")
                       ?? Error(a, "assign it to a local first: this compound assignment reads it twice; write c = (char)(c + 1)");
            }
            if (UnwrapParens(a.Left) is MemberAccessExpressionSyntax member && StructMayBeReplaced(member.Expression, a.Right)) return ReplacedStruct(a, member, leftType);
            // (An array's element too, where the value runs code: .NET checks the index, and the array, after the value.)
            // A list's element is written through $ref, whose setter checks the index and moves the version (which a foreach
            // checks) when it writes: for l[i] ??= v, which changes the list only when it writes, and where the value runs
            // code that may shrink the list (l[1] = Shrink(l) throws in .NET, which checks the index when it sets).
            // (A compound assignment whose value awaits keeps the plain write: its held target can't wait.)
            var target = UnwrapParens(a.Left) is ElementAccessExpressionSyntax listed
                         && _model.GetTypeInfo(listed.Expression, _ct).Type is { } listType && IsListLike(listType)
                         && (RangeKind(listType).Length > 0 && a.IsKind(SyntaxKind.CoalesceAssignmentExpression)
                             || MayRunCode(a.Right) && (a.IsKind(SyntaxKind.SimpleAssignmentExpression)
                                 || RangeKind(listType).Length > 0 && !a.Right.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any()))
                ? ElementAccess(listed, write: true, byRef: true)
                : Target(a.Left);
            if (a.IsKind(SyntaxKind.AddAssignmentExpression) && IsString(leftType))
            {
                // null + "x" is "x" in .NET and "nullx" in JavaScript.
                var text = Wrap(Text(a.Right));
                if (!MayBeNull(a.Left)) return target + " += " + text;
                return ReadWrite(a.Left, target, a.Right, a, (t, r) => t + " = (" + r + " ?? \"\") + " + text) ?? Error(a, "assign it to a local first: this compound assignment reads it twice; write x = x + y");
            }
            if (IsTime(leftType) && Compound.TryGetValue(a.Kind(), out var timed))
            {
                var by = Expr(a.Right);
                return ReadWrite(a.Left, target, a.Right, a, (t, r) => t + " = " + (TimeOperator(timed, leftType, _model.GetTypeInfo(a.Right, _ct).Type, r, by, a) ?? "undefined"))
                       ?? Error(a, "assign it to a local first: this compound assignment reads it twice; write x = x op y");
            }
            var value = leftType is not null && a.IsKind(SyntaxKind.CoalesceAssignmentExpression) ? DataValue(leftType, a.Right) : Value(a.Right);
            // a[i] = v checks the array and the index once v has run, or thrown.
            if (a.IsKind(SyntaxKind.SimpleAssignmentExpression) && !Regex.IsMatch(value, @"^[A-Za-z_$][\w$]*$") && !IsLiteralCode(value) && UnwrapParens(a.Left) is ElementAccessExpressionSyntax
                && ElementAccess((ElementAccessExpressionSyntax)UnwrapParens(a.Left), write: true, byRef: true) is { } element
                && element.StartsWith("$ref(", StringComparison.Ordinal) && element.EndsWith(").v", StringComparison.Ordinal))
                return "$set(" + element.Substring(5, element.Length - 8) + ", " + value + ")";
            if (Compound.TryGetValue(a.Kind(), out var binary) && (IntRange(leftType) is not null || IsFloat(leftType) || IsWide(Underlying(Counted(leftType))) || IsNullable(leftType) && !IsBool(leftType)))
                return ReadWrite(a.Left, target, a.Right, a, (t, r) => t + " = " + Arithmetic(binary, leftType, r, value))
                       ?? Error(a, "assign it to a local first: this compound assignment reads it twice; write x = x op y");
            return target + " " + a.OperatorToken.Text + " " + value;
        }

        // q.X = F(), where q is a struct that F may replace: .NET writes X in what q holds once F has run, and JavaScript in
        // the object q was. True for an array's element and a call, and for a local the value sets, or that is set and used
        // in a lambda or local function while the value calls or awaits something.
        private bool StructMayBeReplaced(ExpressionSyntax receiver, ExpressionSyntax value)
        {
            receiver = UnwrapParens(receiver);
            if (!MayRunCode(value) || !IsStructDto(_model.GetTypeInfo(receiver, _ct).Type)) return false;
            if (receiver is ElementAccessExpressionSyntax) return true;
            if (_model.GetSymbolInfo(receiver, _ct).Symbol is IFieldSymbol { IsReadOnly: false }) return true;
            if (_model.GetSymbolInfo(receiver, _ct).Symbol is not { } variable || variable is not (ILocalSymbol or IParameterSymbol)) return false;
            bool Is(SyntaxNode n) => n is IdentifierNameSyntax id && id.Identifier.ValueText == variable.Name && SymbolEqualityComparer.Default.Equals(_model.GetSymbolInfo(id, _ct).Symbol, variable);
            bool Sets(SyntaxNode n) => n.DescendantNodesAndSelf().OfType<AssignmentExpressionSyntax>().Any(x => Is(UnwrapParens(x.Left)));
            if (Sets(value)) return true;
            var method = receiver.Ancestors().FirstOrDefault(n => n is MemberDeclarationSyntax);
            return method is not null && Sets(method) && method.DescendantNodes()
                .Any(n => n is LambdaExpressionSyntax or AnonymousMethodExpressionSyntax or LocalFunctionStatementSyntax && n.DescendantNodes().Any(Is));
        }

        // & | ^ on bools: both sides run (JavaScript's would give a number), and bool? is three-valued: null & false is false,
        // null | true is true, else null with a null.
        private static string BoolOp(SyntaxKind kind, bool nullable, string x, string y)
        {
            if (!nullable)
                return kind switch
                {
                    SyntaxKind.BitwiseAndExpression => "!!(" + Wrap(x) + " & " + Wrap(y) + ")",
                    SyntaxKind.BitwiseOrExpression => "!!(" + Wrap(x) + " | " + Wrap(y) + ")",
                    _ => "(" + Wrap(x) + " !== " + Wrap(y) + ")",
                };
            return "(($a, $b) => " + kind switch
            {
                SyntaxKind.BitwiseAndExpression => "$a === false || $b === false ? false : $a == null || $b == null ? null : true",
                SyntaxKind.BitwiseOrExpression => "$a === true || $b === true ? true : $a == null || $b == null ? null : false",
                _ => "$a == null || $b == null ? null : $a !== $b",
            } + ")(" + x + ", " + y + ")";
        }

        // Where a struct is, as a function that gives the one there now: what holds it (a list, an object) is read once.
        private string Place(ExpressionSyntax e)
        {
            e = UnwrapParens(e);
            if (e is ElementAccessExpressionSyntax { ArgumentList.Arguments: { Count: 1 } index } element) return IsIndex(_model.GetTypeInfo(index[0].Expression, _ct).Type) ? "(($a, $i) => $slot($a, $placed($a, $i)))(" + Expr(element.Expression) + ", " + Expr(index[0].Expression) + ")" : "$slot(" + Expr(element.Expression) + ", " + Expr(index[0].Expression) + ")";
            if (e is MemberAccessExpressionSyntax ma && _model.GetSymbolInfo(ma, _ct).Symbol is IFieldSymbol f && IsOwnField(f))
                return f.ContainingType.IsValueType ? "(($h) => () => $h()" + SlotAccess(f) + ")(" + Place(ma.Expression) + ")" : "(($h) => () => $h" + SlotAccess(f) + ")($self(" + Expr(ma.Expression) + "))";
            // (A cell of a T[,]: its place is found once.)
            if (e is ElementAccessExpressionSyntax grid && ElementAccess(grid, write: true, byRef: true) is { } cell && cell.StartsWith("$gridRef(", StringComparison.Ordinal))
                return "($r => () => $r.v)(" + cell.Substring(0, cell.Length - 2) + ")";
            return "() => " + Expr(e);
        }

        private string ReplacedStruct(AssignmentExpressionSyntax a, MemberAccessExpressionSyntax member, ITypeSymbol? leftType)
        {
            var simple = a.IsKind(SyntaxKind.SimpleAssignmentExpression);
            if (a.IsKind(SyntaxKind.CoalesceAssignmentExpression) || !simple && a.Right.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any())
                return Error(a.Right, "assign it to a local first: the value may replace the struct it's written to");
            var slot = Place(member.Expression);
            var write = Member(member, member.Expression, write: true, receiverCode: "$e()");
            if (simple) return "(($e, $x) => " + write + " = $x)(" + slot + ", " + Value(a.Right) + ")";
            string value, result;
            if (a.IsKind(SyntaxKind.AddAssignmentExpression) && IsString(leftType)) (value, result) = (Text(a.Right), "($o ?? \"\") + $x");
            else
            {
                value = Value(a.Right);
                result = Compound.TryGetValue(a.Kind(), out var binary) && IsBool(leftType) && binary is SyntaxKind.BitwiseAndExpression or SyntaxKind.BitwiseOrExpression or SyntaxKind.ExclusiveOrExpression
                    ? BoolOp(binary, IsNullable(leftType), "$o", "$x")
                    : Compound.TryGetValue(a.Kind(), out binary) && (IntRange(leftType) is not null || IsFloat(leftType) || IsWide(Underlying(Counted(leftType))) || IsNullable(leftType) && !IsBool(leftType))
                    ? Arithmetic(binary, leftType, "$o", "$x") : "$o " + a.OperatorToken.Text.TrimEnd('=') + " $x";
            }
            return "(($e) => (($o, $x) => " + write + " = " + result + ")(" + Member(member, member.Expression, write: false, receiverCode: "$e()") + ", " + value + "))(" + slot + ")";
        }

        // A value that may run the app's code (a call, a constructor, an assignment, ++ or --), which may change a list.
        private static bool MayRunCode(ExpressionSyntax e) =>
            e.DescendantNodesAndSelf(n => n is not (LambdaExpressionSyntax or AnonymousMethodExpressionSyntax)).Any(n =>
                n is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax or AssignmentExpressionSyntax or AwaitExpressionSyntax
                    or PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression }
                    or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression });

        private static ExpressionSyntax UnwrapParens(ExpressionSyntax e)
        {
            while (e is ParenthesizedExpressionSyntax p) e = p.Expression;
            return e;
        }

        // What a compound assignment or ++ reads from its target: the target itself, or for a DTO's value-type property
        // the read that gives a missing one its default (the receiver is a name: ReadsTwice checked).
        private string ReadOf(ExpressionSyntax left, string target) =>
            _model.GetSymbolInfo(left, _ct).Symbol is IPropertySymbol { IsStatic: false } p && IsDto(p.ContainingType) && p.Type.IsValueType && !IsNullable(p.Type)
                ? Expr(left) : target;
        // What an assignment writes to: a local, a parameter, a property or an element.
        private string FieldKeyword(ExpressionSyntax e) =>
            e.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault() is { } within && Model(within.SyntaxTree).GetDeclaredSymbol(within, _ct) is IPropertySymbol { IsStatic: false } p && _self is not null
                ? _self + SlotAccess(p) : Error(e, "'field' of a static property isn't supported; use a field");

        private string Target(ExpressionSyntax left) => left switch
        {
            { RawKind: FieldExpression } => FieldKeyword(left),
            IdentifierNameSyntax id when _model.GetSymbolInfo(id, _ct).Symbol is IPropertySymbol or IFieldSymbol => Member(id, null, write: true),
            IdentifierNameSyntax id => Identifier(id),
            MemberAccessExpressionSyntax ma => Member(ma, ma.Expression, write: true),
            ElementAccessExpressionSyntax ea => ElementAccess(ea, write: true),
            ParenthesizedExpressionSyntax p => Target(p.Expression),
            MemberBindingExpressionSyntax mb => Member(mb, null, write: true), // a?.X = v
            ElementBindingExpressionSyntax => Error(left, "an element can't be assigned through ?.; test the list for null first"),
            InvocationExpressionSyntax or ConditionalExpressionSyntax when Refers(left) => Expr(left),
            ImplicitElementAccessSyntax => Error(left, "an element can't be set in this initializer; set it after making the object"),
            _ => Error(left, "this can't be assigned to"),
        };

        // a of a.B.C.
        private static ExpressionSyntax Root(ExpressionSyntax e) => UnwrapParens(e) is MemberAccessExpressionSyntax m ? Root(m.Expression) : UnwrapParens(e);

        // What gives a variable rather than a value: a call, a property or an indexer that returns by reference, b ? ref x : ref y. In
        // JavaScript that's a { v }, as a ref parameter is.
        private bool Refers(ExpressionSyntax e) => UnwrapParens(e) is ConditionalExpressionSyntax { WhenTrue: RefExpressionSyntax }
            || UnwrapParens(e) is not ConditionalExpressionSyntax && ByReference(_model.GetSymbolInfo(UnwrapParens(e), _ct).Symbol);

        private static bool ByReference(ISymbol? s) => s is IMethodSymbol { ReturnsByRef: true } or IMethodSymbol { ReturnsByRefReadonly: true } or IPropertySymbol { ReturnsByRef: true } or IPropertySymbol { ReturnsByRefReadonly: true }
            && (IsAppCode(s.ContainingType) || s is IMethodSymbol { MethodKind: MethodKind.LocalFunction });

        private string Prefix(PrefixUnaryExpressionSyntax u)
        {
            switch (u.Kind())
            {
                case SyntaxKind.PreIncrementExpression:
                case SyntaxKind.PreDecrementExpression:
                    return Step(u, u.Operand, u.IsKind(SyntaxKind.PreIncrementExpression), postfix: false);
                case SyntaxKind.LogicalNotExpression:
                case SyntaxKind.UnaryMinusExpression:
                case SyntaxKind.UnaryPlusExpression:
                case SyntaxKind.BitwiseNotExpression:
                {
                    if (TimeOf(_model.GetTypeInfo(u.Operand, _ct).Type) == Time.Span)
                        return "(($a) => $a == null ? null : " + (u.IsKind(SyntaxKind.UnaryMinusExpression) ? "$tsNeg($a)" : "$a") + ")(" + Expr(u.Operand) + ")";
                    if (OperatorOf(u) is IMethodSymbol operation && IsOwnOperator(operation)) return OperatorCall(operation, u, new[] { Value(u.Operand) }, new[] { _model.GetTypeInfo(u.Operand, _ct).ConvertedType });
                    if (UserOperator(u, OperatorOf(u)) is { } refused) return refused;
                    var type = Counted(_model.GetTypeInfo(u, _ct).Type);
                    // -int.MinValue and ~ on a uint wrap; a null operand gives null (JavaScript has -null === -0, !null === true).
                    string Core(string x) => u.IsKind(SyntaxKind.UnaryPlusExpression) ? x
                        : IsWide(Underlying(type)) ? Underlying(type)!.SpecialType == SpecialType.System_Decimal ? "$dneg(" + x + ")" : Wrap64(Underlying(type)!, u.OperatorToken.Text + Wrap(x))
                        : u.IsKind(SyntaxKind.LogicalNotExpression) || IntRange(type) == (int.MinValue, int.MaxValue) && u.IsKind(SyntaxKind.BitwiseNotExpression)
                            ? u.OperatorToken.Text + Wrap(x) : Fit(type, u.OperatorToken.Text + Wrap(x));
                    var operand = Expr(u.Operand);
                    return IsNullable(type) ? "(($a) => $a == null ? null : " + Core("$a") + ")(" + operand + ")" : Core(operand);
                }
                default:
                    return Error(u, "this operator isn't supported");
            }
        }

        // (Color[])Enum.GetValues(typeof(Color)): as Enum.GetValues<Color>(). Null for anything else.
        private string? EnumValues(ExpressionSyntax e, ITypeSymbol? to) => to is IArrayTypeSymbol { Rank: 1, ElementType: INamedTypeSymbol { TypeKind: TypeKind.Enum } asked } && UnwrapParens(e) is InvocationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } given } call
            && UnwrapParens(given[0].Expression) is TypeOfExpressionSyntax { Type: var named } && SymbolEqualityComparer.Default.Equals(_model.GetTypeInfo(named, _ct).Type, asked)
            && _model.GetSymbolInfo(call, _ct).Symbol is IMethodSymbol { Name: "GetValues", IsGenericMethod: false, ContainingType.SpecialType: SpecialType.System_Enum } ? EnumList(asked, "GetValues", call) : null;

        private string Cast(CastExpressionSyntax c)
        {
            var to = _model.GetTypeInfo(c.Type, _ct).Type;
            var from = _model.GetTypeInfo(c.Expression, _ct).Type;
            if (to is not null && _model.ClassifyConversion(c.Expression, to, isExplicitInSource: true) is { IsUserDefined: true, MethodSymbol: { } conversion } && IsAppCode(conversion.ContainingType))
                // (The expression comes as what C# converts it to first, implicitly: the 5 of (Eur)5 as a decimal.)
                return IsOwnOperator(OfInterface(conversion)) ? OwnConversion(conversion, Value(c.Expression), OwnConverted(c.Expression) is null && from is not null && _model.GetTypeInfo(c.Expression, _ct).ConvertedType is { } first && _compilation.ClassifyConversion(from, first).IsImplicit ? first : from, to, c) : UserOperator(c, conversion) ?? "undefined";
            // ((T)item, in code written out for each T.)
            if (to is ITypeParameterSymbol && Closed(to) is var known and not ITypeParameterSymbol && from is not null)
            {
                to = known;
                from = Closed(from);
                if (_compilation.ClassifyConversion(from, to) is { IsIdentity: true } or { IsImplicit: true, IsReference: true }) return Expr(c.Expression);
            }
            if (EnumValues(c.Expression, to) is { } values) return values;
            if (AsPlainItems(c.Expression, from, to, () => Expr(c.Expression)) is { } plain) return plain;
            if (to?.SpecialType == SpecialType.System_Array && from is IArrayTypeSymbol { ElementType: var ofArray } && Held(Closed(ofArray), _compilation.ObjectType)) return Error(c, "an array as an 'Array' doesn't say its items' type in the browser; keep it as its own type");
            // (int[])a.Clone(): the array's own type.
            if (UnwrapParens(c.Expression) is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Clone", Expression: var cloned } } clone && _model.GetSymbolInfo(clone, _ct).Symbol is IMethodSymbol { ContainingType.SpecialType: SpecialType.System_Array }
                && SymbolEqualityComparer.Default.Equals(_model.GetTypeInfo(cloned, _ct).Type, to)) 
            {
                _cloneCast = true;
                try { return Expr(c.Expression); }
                finally { _cloneCast = false; }
            }
            if (to is not null && from is not null && (_model.GetTypeInfo(c.Type, _ct).Type is ITypeParameterSymbol ? _compilation.ClassifyConversion(from, to) : _model.ClassifyConversion(c.Expression, to, isExplicitInSource: true)) is { IsReference: true, IsExplicit: true }
                && Checked(() => Expr(c.Expression), from, to) is { } castable) return castable;
            if (IsObject(from) && to is { IsValueType: true } && Unbox(Expr(c.Expression), to) is { } unboxed) return unboxed;
            if (to is not null && _model.ClassifyConversion(c.Expression, to, isExplicitInSource: true) is var cv && (cv.IsUnboxing || cv.IsReference && cv.IsExplicit) && !IsBrowserType(to))
                if (_model.GetSymbolInfo(UnwrapParens(c.Expression), _ct).Symbol is IMethodSymbol { ContainingType.SpecialType: SpecialType.System_Delegate or SpecialType.System_MulticastDelegate } combined && Instead(combined) is { } better) return Error(c, $"'Delegate.{combined.Name}' isn't supported; {better}");
                else                 return Error(c, "a cast that checks the value's type (unboxing, or to a derived type or an interface) isn't supported: JavaScript values don't carry .NET types");
            return CastValue(c, Expr(c.Expression), from, to);
        }

        // An integral type's (or char's) least and greatest value, as JavaScript writes them.
        private static (string Low, string High)? Bounds(ITypeSymbol? t) => IsChar(t) ? ("0", "65535")
            : Underlying(t)?.SpecialType == SpecialType.System_Int64 ? ("-9223372036854775808n", "9223372036854775807n") : Underlying(t)?.SpecialType == SpecialType.System_UInt64 ? ("0n", "18446744073709551615n")
            : IntRange(t) is var (low, high) ? (low.ToString(CultureInfo.InvariantCulture), high.ToString(CultureInfo.InvariantCulture)) : null;

        // A value (code) cast from one type to another, neither checked nor converted by the app's code.
        // A value cast to a class or interface of the app's, which throws when it isn't one; null when that can't be told.
        private string? Checked(Func<string> value, ITypeSymbol from, ITypeSymbol to) => !IsBrowserType(to) && TypeTest("$a", from, to, out _) is { } castable
            ? "(($a) => { if ($a == null || " + castable + ") return " + PlainOf("$a", to) + "; throw " + Typed("System.InvalidCastException", "new Error(\"Unable to cast object of type '\" + $inmost($clr($a) ?? $a.constructor.name) + \"' to type '" + (ClrTypeName(to).Contains('[') ? ClrTypeName(to) : ClrTypeName(to).Split('+').Last()) + "'.\")") + "; })(" + value() + ")"
            : null;

        private string CastValue(SyntaxNode c, string value, ITypeSymbol? from, ITypeSymbol? to)
        {
            if (from is null && c is CastExpressionSyntax { Expression: var untyped }) from = _model.GetTypeInfo(untyped, _ct).ConvertedType ?? to; // (long?)(b ? 5 : null)
            if (from is not null && Held(from, to) || to is { TypeKind: TypeKind.Interface } && from is { IsValueType: true }) return Converted(value, from, to);
            if (TimeOf(from) == Time.DateTime && TimeOf(to) == Time.Offset) return Converted(IsNullable(from) && !IsNullable(to) ? "$value(" + value + ")" : value, IsNullable(to) ? from : Underlying(from), to);
            // (int)x of a null int? throws, as reading .Value does; to a nullable type, null stays null.
            if (IsNullable(from) && !IsNullable(to) && to?.IsValueType == true) value = "$value(" + value + ")";
            if (_over && !IsDecimalType(from) && Bounds(Counted(to)) is var (low, high))
            {
                string Checked(string x) => (IsChar(to) ? "String.fromCharCode(" : "") + "$chkTo(" + (IsChar(from) ? Wrap(x) + ".charCodeAt(0)" : x) + ", " + low + ", " + high + (IsWide(Underlying(Counted(to))) ? ", true" : "") + ")" + (IsChar(to) ? ")" : "");
                return IsNullable(to) ? "(($a) => $a == null ? $a : " + Checked("$a") + ")(" + value + ")" : Checked(value);
            }
            if (IsWide(Underlying(from)) || IsWide(Underlying(to)) || WideEnum(from) is not null || WideEnum(to) is not null)
                return c is CastExpressionSyntax && _model.GetConstantValue(c, _ct) is { HasValue: true, Value: { } cast } && WideLiteral(cast, WideEnum(to) ?? Underlying(to)!) is { } known ? known
                    : WideCast(value, from!, to!) ?? Error(c, $"a cast from '{from?.ToDisplayString()}' to '{to?.ToDisplayString()}' isn't supported; cast through int");
            var nullSafe = IsNullable(to);
            if (IsFloat(to) && !IsFloat(from) && IsNumeric(from)) return (nullSafe ? "$fround(" : "Math.fround(") + value + ")";
            // A char is a one-letter string: (int)c is its UTF-16 code, (char)n the letter of that code (cut to 16 bits).
            if (IsChar(from) && IsNumeric(to))
            {
                var code = nullSafe ? "$code(" + value + ")" : Wrap(value) + ".charCodeAt(0)";
                return IntRange(to) is not { } narrow || narrow.Min <= 0 && narrow.Max >= 65535 ? code
                    : nullSafe ? "(($a) => $a == null ? $a : " + Fit(to, "$a") + ")(" + code + ")" : Fit(to, code); // Fit would make null 0
            }
            if (IsChar(to) && IsNumeric(from))
            {
                var fromDouble = Underlying(from)?.SpecialType is SpecialType.System_Double or SpecialType.System_Single;
                string Letter(string x) => "String.fromCharCode(" + Wrap(fromDouble ? DoubleToInt(x) : x) + " & 65535)"; // through int, as .NET 10
                return nullSafe ? "(($a) => $a == null ? $a : " + Letter("$a") + ")(" + value + ")" : Letter(value);
            }
            if (from is not null && IsChar(to) != IsChar(from) && (Underlying(to)?.TypeKind == TypeKind.Enum || Underlying(from)?.TypeKind == TypeKind.Enum))
                return Error(c, "casts between char and this type aren't supported: a char is a one-letter string in JavaScript; cast through int");
            // As .NET 10 does: to int and uint it saturates ((int)1e10 is int.MaxValue, NaN is 0); to a smaller type it
            // saturates to int, then wraps ((byte)300.7 is 44, (short)1e10 is -1).
            if (IntRange(to) is { } range && Underlying(from)?.SpecialType is SpecialType.System_Double or SpecialType.System_Single)
            {
                if (range == (int.MinValue, int.MaxValue)) return DoubleToInt(value);
                if (range == (uint.MinValue, uint.MaxValue)) return "$toInt(" + value + ", 0, 4294967295)";
                return nullSafe ? "(($a) => $a == null ? $a : " + Fit(to, DoubleToInt("$a")) + ")(" + value + ")" : Fit(to, DoubleToInt(value)); // Fit would make null 0
            }
            if (IntRange(to) is { } target && IntRange(from) is { } source && (source.Min < target.Min || source.Max > target.Max))
                return nullSafe ? "(($a) => $a == null ? $a : " + Fit(to, "$a") + ")(" + value + ")" : Fit(to, value);
            return value;
        }

        // The element type of an array, or of a list interface one can be written through.
        private static ITypeSymbol? WritableAs(ITypeSymbol? t) => t switch
        {
            IArrayTypeSymbol a => a.ElementType,
            INamedTypeSymbol { TypeArguments.Length: 1 } n when n.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IList<T>" or "System.Collections.Generic.ICollection<T>" => n.TypeArguments[0],
            _ => null,
        };

        // An argument of a browser API (a [BrowserType]'s or a [JsTemplate] method): it goes to JavaScript.
        private bool ToBrowser(ExpressionSyntax e) =>
            e.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call }
            && _model.GetSymbolInfo(call, _ct).Symbol is IMethodSymbol m && (IsBrowserType(m.ContainingType) || Attribute(m, TemplateAttributeName) is not null && !WrittenAgain(m.ContainingType));

        // A type whose values JavaScript can't compare or test as .NET does: object, an interface, ValueType, Enum or a type
        // parameter may hold a boxed value (5 and 5.0, 5 and (byte)5 are different objects there) or a string (compared by
        // reference there), and JavaScript values don't carry their .NET type.
        private static bool Untyped(ITypeSymbol? t) =>
            t is not null && (t.SpecialType is SpecialType.System_Object or SpecialType.System_ValueType or SpecialType.System_Enum
                              || t.TypeKind is TypeKind.Interface or TypeKind.TypeParameter or TypeKind.Dynamic);

        private static bool IsDelegate(ITypeSymbol? t) =>
            t is { TypeKind: TypeKind.Delegate } || t?.ToDisplayString() is "System.Delegate" or "System.MulticastDelegate";

        private const string DelegateEquality = "delegates compare by their method and target in .NET, where a lambda that captures nothing is made once, and by reference in JavaScript, where each evaluation makes a new function; keep each with an id of its own, or ask ReferenceEquals(a, b)";

        // A class that overrides Equals or implements IEquatable<T> (itself or a base): List.Contains and IndexOf use it.
        private static bool HasOwnEquals(ITypeSymbol t)
        {
            // (string and the numbers are found by value in JavaScript too.)
            if (t.TypeKind != TypeKind.Class || t.SpecialType != SpecialType.None) return false;
            for (var b = t as INamedTypeSymbol; b is not null && b.SpecialType != SpecialType.System_Object; b = b.BaseType)
                if (b.GetMembers("Equals").OfType<IMethodSymbol>().Any(m => m.IsOverride && m.Parameters.Length == 1 && m.Parameters[0].Type.SpecialType == SpecialType.System_Object))
                    return true;
            return t.AllInterfaces.Any(i => i.OriginalDefinition.ToDisplayString() == "System.IEquatable<T>");
        }

        // A class some type of this compilation or its (non-framework) references derives from and defines Equals in: an
        // item of the class may be one of those.
        private bool EqualsBelow(ITypeSymbol t) => t is INamedTypeSymbol n && NoteKinds(n, Tagged(n), "Equals") && Below(n, d => HasOwnEquals(d) && !(RecordType(d) && !OwnRecordEquals(d)));

        // Whether a class some type of this compilation or its (non-framework) references derives from matches.
        private bool Below(INamedTypeSymbol t, Func<INamedTypeSymbol, bool> match)
        {
            if (t is not { TypeKind: TypeKind.Class, IsSealed: false, SpecialType: SpecialType.None } item) return false;
            if (!_derived.TryGetValue(item, out var derived))
            {
                _derived[item] = derived = AppTypes().Where(d => !SymbolEqualityComparer.Default.Equals(d, item) && Derives(d, item)).ToList();
            }
            return derived.Any(match);

            static bool Derives(INamedTypeSymbol d, INamedTypeSymbol b)
            {
                for (var x = d.BaseType; x is not null; x = x.BaseType)
                    if (SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, b.OriginalDefinition)) return true;
                return false;
            }
        }

        private readonly Dictionary<INamedTypeSymbol, List<INamedTypeSymbol>> _derived = new(SymbolEqualityComparer.Default);

        private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
        {
            foreach (var t in ns.GetTypeMembers())
            {
                yield return t;
                foreach (var nested in Nested(t)) yield return nested;
            }
            foreach (var child in ns.GetNamespaceMembers())
                foreach (var t in AllTypes(child)) yield return t;

            static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol t) => t.GetTypeMembers().SelectMany(n => new[] { n }.Concat(Nested(n)));
        }

        private const string UntypedReason = "of what's held as object, == asks whether it's the very same object, which can't be told here (two equal strings may be one object in .NET or two), and collections of objects find items by an equality this doesn't have; compare with Equals, or values of their own types";

        // A double as .NET 10 makes it an int: truncated, saturated to int's range, NaN as 0.
        private static string DoubleToInt(string value) => "$toInt(" + value + ", -2147483648, 2147483647)";

        // The values an integral type (or an enum, by its underlying type) holds; null for the others.
        private static (long Min, long Max)? IntRange(ITypeSymbol? t)
        {
            var u = Underlying(t);
            if (u is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } e }) u = e;
            return u?.SpecialType switch
            {
                SpecialType.System_SByte => (sbyte.MinValue, sbyte.MaxValue),
                SpecialType.System_Byte => (byte.MinValue, byte.MaxValue),
                SpecialType.System_Int16 => (short.MinValue, short.MaxValue),
                SpecialType.System_UInt16 => (ushort.MinValue, ushort.MaxValue),
                SpecialType.System_Int32 => (int.MinValue, int.MaxValue),
                SpecialType.System_UInt32 => (uint.MinValue, uint.MaxValue),
                _ => null,
            };
        }

        // x is null, x is not null, x is 3, x is > 0 and < 10...
        private string Pattern(ExpressionSyntax subject, PatternSyntax pattern)
        {
            var constant = (pattern is UnaryPatternSyntax not ? not.Pattern : pattern) as ConstantPatternSyntax;
            var code = Wrap(constant is not null && IsNullLiteral(constant.Expression) ? NullTested(subject) : Expr(subject));
            var nullable = IsNullable(_model.GetTypeInfo(subject, _ct).Type);
            if ((Repeats(pattern) || nullable && Relational(pattern) || IsObject(TypeOf(subject))) && (!IsSimple(code) || ComputedRead(subject)))
            {
                if (HasAwait(pattern)) return Error(subject, "assign it to a local first: the pattern reads it more than once");
                var held = "$q" + _temp++;
                return "((" + held + ") => " + Test(held, pattern, nullable) + ")(" + code + ")";
            }
            return Test(code, pattern, nullable);
        }

        // Whether it awaits, itself (not in a lambda): such code can't move into an arrow function, which isn't async.
        private static bool HasAwait(SyntaxNode n) =>
            n.DescendantNodesAndSelf(x => x is not AnonymousFunctionExpressionSyntax).OfType<AwaitExpressionSyntax>().Any();

        // A read of a virtual or abstract property, which may be an override's getter that runs code each time: code
        // that looks like a name (s.sides) isn't then one to read twice.
        private bool ComputedRead(ExpressionSyntax e) =>
            e.DescendantNodesAndSelf(n => n is not (LambdaExpressionSyntax or AnonymousMethodExpressionSyntax)).OfType<ExpressionSyntax>()
                .Any(n => n is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or IdentifierNameSyntax
                          && _model.GetSymbolInfo(n, _ct).Symbol is IPropertySymbol p && Dispatched(p) && !IsBrowserType(p.ContainingType));

        private static bool Repeats(PatternSyntax p) => p is BinaryPatternSyntax or RecursivePatternSyntax or ListPatternSyntax or DeclarationPatternSyntax or VarPatternSyntax
            || p is ParenthesizedPatternSyntax pp && Repeats(pp.Pattern) || p is UnaryPatternSyntax u && Repeats(u.Pattern);

        private static bool Relational(PatternSyntax p) => p.DescendantNodesAndSelf().OfType<RelationalPatternSyntax>().Any();

        // nullable: the subject is a Nullable<T>, whose relational patterns are false for null (JavaScript has null < 5).
        private string Test(string subject, PatternSyntax pattern, bool nullable = false)
        {
            // (What's held as object: once its type is known, by int and > 5, the value itself.)
            var input = pattern is VarPatternSyntax or DiscardPatternSyntax ? null : (_model.GetOperation(pattern, _ct) as IPatternOperation)?.InputType is { } asked ? Closed(asked) : null;
            var held = IsObject(input) && _held.Add(subject);
            try { return TestOf(_held.Contains(subject) && input is { IsValueType: true } ? Unboxed(subject, input, copy: false) : subject, pattern, nullable, IsObject(input)); }
            finally { if (held) _held.Remove(subject); }
        }

        private readonly HashSet<string> _held = new(StringComparer.Ordinal);

        // o is 5, o is "a", of an object: its type and its value.
        private string HeldTest(string subject, ExpressionSyntax constant)
        {
            if (IsNullLiteral(constant)) return subject + " == null";
            if (_model.GetTypeInfo(constant, _ct).Type is not { } type) return Error(constant, UntypedReason);
            type = Closed(type);
            if (IsString(type)) return subject + " === " + Wrap(ExprCore(constant, false));
            var value = Unboxed(subject, type, copy: false);
            return "(" + TypeTest(subject, _compilation.ObjectType, type, out _) + " && " + (IsNaN(constant) ? "Number.isNaN(" + value + ")" : IsDecimalType(type) ? "$deq(" + value + ", " + ExprCore(constant, false) + ")" : value + " === " + Wrap(ExprCore(constant, false))) + ")";
        }

        private string TestOf(string subject, PatternSyntax pattern, bool nullable, bool untyped)
        {
            switch (pattern)
            {
                case ConstantPatternSyntax { Expression: var named } when _model.GetSymbolInfo(named, _ct).Symbol is INamedTypeSymbol:
                    return PatternTest(pattern, subject, named) ?? "false";
                case ConstantPatternSyntax c when IsNullLiteral(c.Expression):
                    return subject + " == null";
                case ConstantPatternSyntax c when untyped:
                    return HeldTest(subject, c.Expression);
                case RelationalPatternSyntax r when untyped && _model.GetTypeInfo(r.Expression, _ct).Type is { } ordered:
                    return "(" + TypeTest(subject, _compilation.ObjectType, ordered, out _) + " && " + (IsDecimalType(ordered) ? "$dcmp(" + Unboxed(subject, ordered, copy: false) + ", " + ExprCore(r.Expression, false) + ") " + r.OperatorToken.Text + " 0)" : Unboxed(subject, ordered, copy: false) + " " + r.OperatorToken.Text + " " + Wrap(ExprCore(r.Expression, false)) + ")");
                case ConstantPatternSyntax or RelationalPatternSyntax when _model.GetOperation(pattern, _ct) is IPatternOperation { InputType: var input } && Untyped(input):
                    return Error(pattern, input is ITypeParameterSymbol ? "a constant in a pattern is of one type, and matches a T only when it's that very type in .NET; compare them: x == T.CreateChecked(100), or EqualityComparer<T>.Default.Equals(x, y)" : UntypedReason);
                case ConstantPatternSyntax c when IsNaN(c.Expression):
                    return "Number.isNaN(" + subject + ")"; // NaN matches NaN in a pattern, never with ===
                case ConstantPatternSyntax c when IsDecimalPattern(pattern):
                    return "$deq(" + subject + ", " + Expr(c.Expression) + ")";
                case RelationalPatternSyntax r when IsDecimalPattern(pattern):
                    return "(" + subject + " != null && $dcmp(" + subject + ", " + Expr(r.Expression) + ") " + r.OperatorToken.Text + " 0)";
                case ConstantPatternSyntax c:
                    return subject + " === " + Wrap(Expr(c.Expression));
                case UnaryPatternSyntax { Pattern: ConstantPatternSyntax c } when IsNullLiteral(c.Expression):
                    return subject + " != null";
                case UnaryPatternSyntax u:
                    return "!(" + Test(subject, u.Pattern, nullable) + ")";
                case RelationalPatternSyntax r:
                    return (nullable ? "(" + subject + " != null && " : "") + subject + " " + r.OperatorToken.Text + " " + Wrap(Expr(r.Expression)) + (nullable ? ")" : "");
                case BinaryPatternSyntax b:
                    return "(" + Test(subject, b.Left, nullable) + (b.IsKind(SyntaxKind.AndPattern) ? " && " : " || ") + Test(subject, b.Right, nullable) + ")";
                case ParenthesizedPatternSyntax p:
                    return "(" + Test(subject, p.Pattern, nullable) + ")";
                case DiscardPatternSyntax:
                    return "true";
                case VarPatternSyntax { Designation: DiscardDesignationSyntax }:
                    return "true";
                case VarPatternSyntax { Designation: SingleVariableDesignationSyntax v }:
                    return "(" + Bind(v, subject) + ", true)";
                case VarPatternSyntax { Designation: ParenthesizedVariableDesignationSyntax all }:
                    return InputOf(pattern) is { } whole
                        ? "(" + subject + " != null && ((" + Targets(TargetsOf(all)!, whole, pattern) + " = " + PartsCopied(whole, all.Variables.Count, subject, pattern) + "), true))"
                        : Error(pattern, "the pattern can't be resolved");
                case VarPatternSyntax:
                    return Error(pattern, "this 'var' pattern isn't supported");
                // int n of an int?, string s of a string: a test for null. Of another type, a type test.
                case DeclarationPatternSyntax d:
                {
                    if (PatternTest(pattern, subject, d.Type) is not { } fits) return "false";
                    var named = _model.GetTypeInfo(d.Type, _ct).Type;
                    if (untyped && named is { } unboxes)
                    {
                        if (d.Designation is SingleVariableDesignationSyntax && PlainList(unboxes)) return Error(d, PlainListReason(unboxes));
                        subject = PlainOf(Unboxed(subject, Closed(unboxes)), unboxes);
                    }
                    // (T t; t is IFormattable f, where T is int: f holds it with its type.)
                    else if (_model.GetOperation(pattern, _ct) is IPatternOperation { InputType: { } known } && Held(Closed(known), named)) subject = Box(subject, known);
                    // (And a T that's a list, as a plain IEnumerable: its items are objects.)
                    else if (_model.GetOperation(pattern, _ct) is IPatternOperation { InputType: ITypeParameterSymbol of } && AsPlainItems(d.Type, Closed(of), named, () => subject) is { } items) subject = "(" + subject + " == null ? null : " + items + ")";
                    return d.Designation is not SingleVariableDesignationSyntax one ? fits
                        : fits.EndsWith(" != null", StringComparison.Ordinal) ? "(" + Bind(one, subject) + ") != null" : "(" + fits + " && ((" + Bind(one, subject) + "), true))";
                }
                case TypePatternSyntax t:
                    return PatternTest(pattern, subject, t.Type) ?? "false";
                case RecursivePatternSyntax r:
                {
                    var typed = r.Type is null ? null : PatternTest(pattern, subject, r.Type);
                    if (r.Type is not null && typed is null) return "false";
                    if (untyped && r.Type is not null && _model.GetTypeInfo(r.Type, _ct).Type is { } unboxed) subject = Unboxed(subject, Closed(unboxed), copy: false);
                    List<string>? positional = null;
                    string? taken = null; // (a Deconstruct of the app's: run once, its parts tested)
                    if (r.PositionalPatternClause is { } apart && _model.GetOperation(pattern, _ct) is IRecursivePatternOperation { MatchedType: var whole0 } && Underlying(whole0) is INamedTypeSymbol having && !IsTuple(having) && OwnDeconstruct(having, apart.Subpatterns.Count) is not null)
                    {
                        var p = "$p" + _temp++;
                        var tests = Positional(p, whole0, apart) ?? new List<string>();
                        taken = "((" + p + ") => " + (tests.Count == 0 ? "true" : string.Join(" && ", tests)) + ")(" + PartsCopied(whole0, apart.Subpatterns.Count, having.IsValueType ? Copy(having, subject) : subject, apart) + ")";
                    }
                    else if (r.PositionalPatternClause is { } clause
                        && (_model.GetOperation(pattern, _ct) is not IRecursivePatternOperation { MatchedType: var matched } || (positional = Positional(subject, matched, clause)) is null))
                        return Error(clause, untyped && r.Type is null ? "of what's held as object, a tuple is asked for by its type: value is ValueTuple<string, int> pair (and then pair.Item1)" : "positional patterns work on tuples, records' positional properties, key/value pairs and types with a Deconstruct method of their own (not an extension method); name the properties: { X: 1, Y: 2 }");
                    var parts = new List<string> { r.Designation is SingleVariableDesignationSyntax named ? "(" + Bind(named, subject) + ") != null" : subject + " != null" };
                    if (typed is not null && !typed.EndsWith(" != null", StringComparison.Ordinal)) parts.Insert(0, typed);
                    if (positional is not null) parts.AddRange(positional);
                    if (taken is not null) parts.Add(taken);
                    foreach (var sub in r.PropertyPatternClause?.Subpatterns ?? default)
                        parts.Add(Subpattern(subject, sub.ExpressionColon?.Expression ?? sub.NameColon?.Name, sub.Pattern));
                    return "(" + string.Join(" && ", parts) + ")";
                }
                case ListPatternSyntax l:
                {
                    var listType = _model.GetOperation(pattern, _ct) is IPatternOperation { InputType: var lt } ? Underlying(lt) : null;
                    if (listType is not null && OwnListPattern(l, listType, subject) is { } owned) return owned;
                    if (listType is null || !(IsString(listType) || listType is IArrayTypeSymbol || IsList(listType) || IsSpan(listType) || Collected(listType) && listType.Name is "IReadOnlyList" or "IList" || listType.Name == "ReadOnlyCollection" && IsListLike(listType)))
                        return Error(pattern, "list patterns work on strings, arrays, lists and your own types" + (listType is null ? "" : $", not on '{listType.ToDisplayString()}'"));
                    var slice = l.Patterns.Select((x, i) => (x, i)).FirstOrDefault(x => x.x is SlicePatternSyntax);
                    var sliced = l.Patterns.Any(x => x is SlicePatternSyntax);
                    var rest = sliced ? ((SlicePatternSyntax)slice.x).Pattern : null;
                    if (rest is not (null or DiscardPatternSyntax or VarPatternSyntax { Designation: SingleVariableDesignationSyntax or DiscardDesignationSyntax })) return Error(slice.x, "a slice's pattern can only be a variable here: .. var rest");
                    var n = l.Patterns.Count - (sliced ? 1 : 0);
                    var parts = new List<string> { subject + " != null", subject + ".length " + (sliced ? ">= " : "=== ") + n.ToString(CultureInfo.InvariantCulture) };
                    for (var i = 0; i < l.Patterns.Count; i++)
                    {
                        if (l.Patterns[i] is SlicePatternSyntax) continue;
                        var at = sliced && i > slice.i ? subject + "[" + subject + ".length - " + (l.Patterns.Count - i).ToString(CultureInfo.InvariantCulture) + "]" : subject + "[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                        if (l.Patterns[i] is not DiscardPatternSyntax) parts.Add(Held(at, l.Patterns[i], IsNullable(ElementType(listType))));
                    }
                    // (.. var rest: a copy of what's between, as C#'s range gives.)
                    if (rest is VarPatternSyntax { Designation: SingleVariableDesignationSyntax between })
                    {
                        var copy = IsSpan(listType) ? "$viewCut(" + subject + ", " + slice.i.ToString(CultureInfo.InvariantCulture) + ", false, " + (n - slice.i).ToString(CultureInfo.InvariantCulture) + ", true)" : subject + ".slice(" + slice.i.ToString(CultureInfo.InvariantCulture) + ", " + subject + ".length - " + (n - slice.i).ToString(CultureInfo.InvariantCulture) + ")";
                        parts.Add("(" + Bind(between, !IsSpan(listType) && ElementType(listType) is { } kept && IsStructDto(kept) ? copy + ".map($x => " + Copy(kept, "$x") + ")" : copy) + ") != null");
                    }
                    if (l.Designation is SingleVariableDesignationSyntax entire) parts.Add("(" + Bind(entire, subject) + ") != null");
                    return "(" + string.Join(" && ", parts) + ")";
                }
                default:
                    return Error(pattern, "this pattern isn't supported");
            }
        }

        // A list pattern on a type with a Length or Count and an indexer of its own: through them, the count read once. Null for others.
        private string? OwnListPattern(ListPatternSyntax l, ITypeSymbol type, string subject)
        {
            if (!CanOwn || type is not INamedTypeSymbol own || !IsAppCode(own) || !(IsDto(own) || own.TypeKind == TypeKind.Interface)) return null;
            var all = Bases(own).Concat(own.AllInterfaces).SelectMany(b => b.GetMembers()).Where(m => !m.IsStatic && m is not IPropertySymbol { ExplicitInterfaceImplementations.Length: > 0 }).ToList();
            var counts = all.OfType<IPropertySymbol>().Where(p => !p.IsIndexer && p.Type.SpecialType == SpecialType.System_Int32 && p.GetMethod is not null).ToList();
            IPropertySymbol? By(string of) => all.OfType<IPropertySymbol>().FirstOrDefault(p => p.IsIndexer && p.GetMethod is not null && p.Parameters.Length == 1 && p.Parameters[0].Type.ToDisplayString() == of);
            var byIndex = By("System.Index");
            if ((counts.FirstOrDefault(p => p.Name == "Length") ?? counts.FirstOrDefault(p => p.Name == "Count")) is not { } count || (byIndex ?? By("int")) is not { } item) return Error(l, $"'{own.Name}' needs a Length or Count and an indexer");
            string Call(IMethodSymbol m, params string[] args) => OwnCall(m, subject, args.ToList(), l) ?? Error(l, $"'{own.Name}.{m.Name}' can't be translated");
            static string Number(int x) => x.ToString(CultureInfo.InvariantCulture);
            var at = l.Patterns.IndexOf(x => x is SlicePatternSyntax);
            var n = l.Patterns.Count - (at >= 0 ? 1 : 0);
            var held = "$n" + _temp++;
            var parts = new List<string> { held + (at >= 0 ? " >= " : " === ") + Number(n) };
            for (var i = 0; i < l.Patterns.Count; i++)
            {
                if (l.Patterns[i] is DiscardPatternSyntax) continue;
                if (l.Patterns[i] is SlicePatternSyntax slice)
                {
                    if (slice.Pattern is null or DiscardPatternSyntax) continue;
                    var cut = By("System.Range") is { } range ? Call(range.GetMethod!, "{ Start: " + Number(at) + ", End: ~" + Number(n - at) + " }")
                        : all.OfType<IMethodSymbol>().FirstOrDefault(m => m.Name == "Slice" && m.Parameters.Length == 2 && m.Parameters.All(p => p.Type.SpecialType == SpecialType.System_Int32)) is { } slices ? Call(slices, Number(at), held + " - " + Number(n))
                        : Error(slice, $"'{own.Name}' needs an indexer by Range or a Slice(int, int)");
                    parts.Add(Held(cut, slice.Pattern, false));
                    continue;
                }
                var back = l.Patterns.Count - i;
                parts.Add(Held(Call(item.GetMethod!, at < 0 || i < at ? Number(i) : byIndex is not null ? "~" + Number(back) : held + " - " + Number(back)), l.Patterns[i], IsNullable(item.Type)));
            }
            var length = IsData(count) && IsDto(count.ContainingType) ? "$self(" + subject + ")" + Access(count) : count.ContainingType.TypeKind == TypeKind.Interface ? Through(count, subject, false, l) : Call(count.GetMethod!);
            var whole = subject + " != null && ((" + held + ") => " + string.Join(" && ", parts) + ")(" + length + ")";
            return "(" + whole + (l.Designation is SingleVariableDesignationSyntax entire ? " && (" + Bind(entire, subject) + ") != null" : "") + ")";
        }

        // { X: p } and { A.B: p }: the property read once (in order, after the null test), its pattern on it.
        private string Subpattern(string subject, ExpressionSyntax? member, PatternSyntax pattern)
        {
            if (member is null) return Error(pattern, "name the property: { X: ... }");
            if (member is MemberAccessExpressionSyntax)
            {
                // A.B.C: p is A: { B: { C: p } }: each step tested for null.
                var names = new List<SimpleNameSyntax>();
                for (var e = member; ; )
                {
                    if (e is MemberAccessExpressionSyntax step) { names.Insert(0, step.Name); e = step.Expression; }
                    else if (e is SimpleNameSyntax first) { names.Insert(0, first); break; }
                    else return Error(e, "name the properties: { A.B: ... }");
                }
                string Chain(string from, int i)
                {
                    if (i == names.Count - 1) return Subpattern(from, names[i], pattern);
                    var held = "$q" + _temp++;
                    return "((" + held + ") => " + held + " != null && " + Chain(held, i + 1) + ")(" + Member(names[i], null, write: false, receiverCode: from) + ")";
                }
                return Chain(subject, 0);
            }
            var matched = _model.GetSymbolInfo(member, _ct).Symbol switch { IPropertySymbol p => p.Type, IFieldSymbol f => f.Type, _ => null };
            if (matched is null) return Error(member, "only properties and fields can be matched");
            return Held(Member(member, null, write: false, receiverCode: subject), pattern, IsNullable(matched));

        }

        // A pattern on a value read once: held by a parameter when the pattern reads it more than once.
        private string Held(string code, PatternSyntax pattern, bool nullable)
        {
            if (!Repeats(pattern) && !(nullable && Relational(pattern)) && !((_model.GetOperation(pattern, _ct) as IPatternOperation)?.InputType is { } asked && IsObject(Closed(asked)))) return Test(Wrap(code), pattern, nullable);
            var held = "$q" + _temp++;
            return "((" + held + ") => " + Test(held, pattern, nullable) + ")(" + code + ")";
        }

        // n = value (a struct copied, as C# copies it into the variable), for a pattern's variable.
        private string Bind(SingleVariableDesignationSyntax d, string value)
        {
            if (_model.GetDeclaredSymbol(d, _ct) is not ILocalSymbol local) return Error(d, "the variable can't be resolved");
            if (!_outs.Contains(local)) return Error(d, "a pattern's variable can't be declared here; match in a statement");
            return LocalName(local) + " = " + (IsStructDto(Closed(local.Type)) ? Copy(Closed(local.Type), value) : value);
        }

        // Whether the subject is what a declaration, type or recursive pattern names; null, reported, when that can't be told.
        private string? PatternTest(PatternSyntax pattern, string subject, SyntaxNode at)
        {
            var op = _model.GetOperation(pattern, _ct) as IPatternOperation;
            var narrowed = op switch
            {
                IDeclarationPatternOperation d => d.MatchedType,
                ITypePatternOperation t => t.MatchedType,
                IRecursivePatternOperation r => r.MatchedType,
                _ => _model.GetTypeInfo(at, _ct).Type,
            };
            if (narrowed is null) return subject + " != null";
            var input = op?.InputType ?? InputOf(pattern);
            // (IFormattable and not IComparable: the value itself is what's asked, which no box says the type of.)
            for (SyntaxNode at1 = pattern; input is INamedTypeSymbol { TypeKind: TypeKind.Interface } && at1.Parent is PatternSyntax outer; at1 = outer)
                if (outer is BinaryPatternSyntax { RawKind: (int)SyntaxKind.AndPattern } both && both.Right == at1 && (_model.GetOperation(both, _ct) as IPatternOperation)?.InputType is { } whole) input = whole;
            if (TypeTest(subject, input, narrowed, out var why) is { } test) return test;
            Error(at, why!);
            return null;
        }

        private string SwitchExpression(SwitchExpressionSyntax se)
        {
            var subject = Wrap(Expr(se.GoverningExpression));
            // Read once, whatever it is: held by a function's parameter when it isn't a name.
            string? held = null;
            if (!IsSimple(subject) || ComputedRead(se.GoverningExpression) || se.Arms.Any(x => x.WhenClause is { } when && MayRunCode(when.Condition)))
            {
                if (se.Arms.Any(HasAwait)) return Error(se.GoverningExpression, "assign it to a local first: an arm awaits, and the switch reads it once per arm");
                (held, subject) = (subject, "$q" + _temp++);
            }
            var nullable = IsNullable(_model.GetTypeInfo(se.GoverningExpression, _ct).Type);
            var arms = new List<(string Test, string Value)>();
            // .NET's SwitchExpressionException message, with the value as .NET writes it: an enum by its member's name (a
            // value no member has, by its number), a float by its own digits.
            var governing = _model.GetTypeInfo(se.GoverningExpression, _ct).Type;
            var shown = Underlying(governing) is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType
                ? EnumNames(enumType) + "[" + subject + "]"
                : IsFloat(governing) ? "$numF(" + subject + ")" : "undefined";
            var fallback = "$throw($noMatch(" + subject + ", " + shown + "))";
            foreach (var arm in se.Arms)
            {
                var when = arm.WhenClause is null ? "" : " && " + Wrap(Condition(arm.WhenClause.Condition));
                var value = Wrap(Expr(arm.Expression));
                if (arm.Pattern is DiscardPatternSyntax && arm.WhenClause is null) { fallback = value; break; }
                arms.Add((when.Length == 0 ? Test(subject, arm.Pattern, nullable) : "(" + Test(subject, arm.Pattern, nullable) + when + ")", value));
            }
            // .NET names a [Flags] value by its flags ("A, C") and picks among members of one value its own way: the message
            // couldn't be the same, so such a switch needs an arm for everything else.
            if (fallback.StartsWith("$throw($noMatch(", StringComparison.Ordinal) && Underlying(governing) is INamedTypeSymbol { TypeKind: TypeKind.Enum } flagged && !OneNameEach(flagged))
                return Error(se, $"'{flagged.Name}' is a [Flags] enum or has members of one value, which .NET's message for a value no arm matches names in a way JavaScript can't; add a '_ =>' arm");
            // (null and not null leave nothing to match.)
            var typed = Underlying(governing);
            if (fallback.StartsWith("$throw($noMatch(", StringComparison.Ordinal) && !(IsNumeric(typed) || IsBool(typed) || IsChar(typed) || IsString(typed) || typed?.TypeKind == TypeKind.Enum)
                && !se.Arms.Any(a => a.WhenClause is null && a.Pattern is VarPatternSyntax)
                && !(se.Arms.Any(a => a.Pattern is ConstantPatternSyntax c && IsNullLiteral(c.Expression))
                     && se.Arms.Any(a => a.WhenClause is null && (a.Pattern is UnaryPatternSyntax { Pattern: ConstantPatternSyntax n } && IsNullLiteral(n.Expression)
                                                                 || a.Pattern is RecursivePatternSyntax { Type: null, PositionalPatternClause: null } r && (r.PropertyPatternClause?.Subpatterns.Count ?? 0) == 0))))
            {
                // (The compiler knows when the arms take every value: then only a null inside one is left, if it can hold any.)
                var complete = _model.GetOperation(se, _ct) is ISwitchExpressionOperation { IsExhaustive: true };
                if (!complete || !NeverNull(governing))
                {
                    var (write, why) = governing is null ? (null, null) : TextOf(governing);
                    if (write is not null) fallback = "$throw($noMatch(" + subject + ", " + write + "(" + subject + ")))";
                    else if (!complete) return Error(se, "add a '_ =>' arm: .NET's message for a value no arm matches has its text, and " + (why ?? "this one has none here"));
                }
            }
            var result = fallback;
            for (var i = arms.Count - 1; i >= 0; i--) result = "(" + arms[i].Test + " ? " + arms[i].Value + " : " + result + ")";
            return held is null ? result : "((" + subject + ") => " + (result.StartsWith("{", StringComparison.Ordinal) ? "(" + result + ")" : result) + ")(" + held + ")";
        }

        // A value that is never null, nor holds one: a number, a struct of them.
        private bool NeverNull(ITypeSymbol? t) => t is { IsValueType: true } && !IsNullable(t)
            && (IsTuple(t) ? Elements(t).All(e => NeverNull(e.Type)) : t is not INamedTypeSymbol n || !IsStructDto(n) || Members(n).All(p => NeverNull(p.Type)) && Slots(n).All(s => NeverNull(s.Type)));

        // (only: one part of it.)
        private string Interpolated(InterpolatedStringExpressionSyntax s, InterpolatedStringContentSyntax? only = null)
        {
            var culture = _cultureNext ?? "false"; // only this string's own holes: a nested $"..." uses the current culture, as in .NET
            _cultureNext = null;
            var sb = new StringBuilder("`");
            // In $"..." and $@"...", {{ and }} are one brace; the token's text keeps both (raw strings have none).
            var raw = s.StringStartToken.IsKind(SyntaxKind.InterpolatedSingleLineRawStringStartToken) || s.StringStartToken.IsKind(SyntaxKind.InterpolatedMultiLineRawStringStartToken);
            foreach (var part in s.Contents)
            {
                if (only is not null && part != only) continue;
                if (part is InterpolatedStringTextSyntax text)
                    sb.Append(Surrogates((raw ? text.TextToken.ValueText : text.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}")).Replace("\\", "\\\\").Replace("`", "\\`").Replace("${", "\\${").Replace("\r", "\\r").Replace("\n", "\\n")));
                else if (part is InterpolationSyntax hole)
                {
                    var shown = hole.FormatClause is { } format
                        ? FormatNumber(hole.Expression, format.FormatStringToken.ValueText, culture, format)
                        : Shown(hole.Expression, culture);
                    if (hole.AlignmentClause is { } align)
                        shown = _model.GetConstantValue(align.Value, _ct) is { HasValue: true, Value: int width }
                            ? "$align(" + shown + ", " + width.ToString(CultureInfo.InvariantCulture) + ")"
                            : Error(align, "the alignment must be a constant");
                    sb.Append("${").Append(shown).Append('}');
                }
            }
            return sb.Append('`').ToString();
        }

        // A value as .NET would turn it into text: null is "", bools are "True" and "False".
        private string Text(ExpressionSyntax e, string inv = "false")
        {
            var type = TypeOf(e) is { } written ? Closed(written) : null;
            if (IsNullLiteral(e)) return "\"\"";
            if (_asText.Contains(e)) return Expr(e);
            if (IsView(type) && IsChar(ElementType(type))) return "$spanText(" + Expr(e) + ")";
            if (type is null)
            {
                // c ? 1 : null has no type of its own here: each branch is written as its own type is.
                var inner = e;
                while (inner is ParenthesizedExpressionSyntax parens) inner = parens.Expression;
                return inner switch
                {
                    ConditionalExpressionSyntax c => Wrap(Condition(c.Condition)) + " ? " + Wrap(Text(c.WhenTrue, inv)) + " : " + Wrap(Text(c.WhenFalse, inv)),
                    ThrowExpressionSyntax => Expr(inner),
                    _ => Error(e, "assign it to a local of its type first: its branches have none in common"),
                };
            }
            // A constant enum value is written as its member's name, as .NET does; any other enum value is only a number here.
            if (Underlying(type) is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType)
                return _model.GetConstantValue(e, _ct) is { HasValue: true, Value: { } enumValue }
                       && enumType.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue && Equals(f.ConstantValue, enumValue)).ToList() is { Count: 1 } named
                    ? Str(named[0].Name)
                    : TextOf(type) is { Write: { } writeEnum } ? writeEnum + "(" + Expr(e) + ")" : Error(e, TextOf(type).Why!);
            var code = Expr(e);
            var number = NumberText(type) + "(" + code + (inv == "false" ? "" : ", " + inv) + ")"; // the culture's decimal separator and minus sign
            if (_model.GetConstantValue(e, _ct) is { HasValue: true, Value: not null and not bool } constant)
                return (IsNumeric(type) || IsWide(Underlying(type))) && !(IsIntegral(type) && Convert.ToDouble(constant.Value, CultureInfo.InvariantCulture) >= 0) ? number : code;
            if (IsNumeric(type) || IsWide(Underlying(type))) return number;
            if (IsTime(type)) return TimeText(TimeOf(type), code, "\"\"", inv);
            if (IsBool(type)) return IsNullable(type) ? "$text(" + code + ")" : Wrap(code) + " ? \"True\" : \"False\""; // a null bool? is ""
            if (IsString(type) || IsChar(type) || IsNumeric(type)) return MayBeNull(e) ? Wrap(code) + " ?? \"\"" : code;
            return TextOf(type) is { Write: { } write } ? write + "(" + code + (write == "$strs" && inv != "false" ? ", " + inv : "") + ")" : Error(e, TextOf(type).Why!);
        }

        // Whether a value may be null (or undefined) when the code runs. Nullable annotations don't tell: new string[n],
        // JSON and null! make nulls the compiler doesn't flag. Constants, and objects and text the code makes, aren't.
        private bool MayBeNull(ExpressionSyntax e)
        {
            var t = TypeOf(e);
            // (c ? "a" : null as an argument, say, has no type of its own; nor do a lambda and a method's name.)
            if (t is null) return e is not (AnonymousFunctionExpressionSyntax or ThrowExpressionSyntax) && _model.GetSymbolInfo(e, _ct).Symbol is not IMethodSymbol;
            t = Closed(t);
            if (!t.IsReferenceType && !IsNullable(t) && t is not ITypeParameterSymbol) return false;
            while (e is ParenthesizedExpressionSyntax p) e = p.Expression;
            if (_model.GetConstantValue(e, _ct) is { HasValue: true } constant) return constant.Value is null;
            return e is not (InterpolatedStringExpressionSyntax or BaseObjectCreationExpressionSyntax or ArrayCreationExpressionSyntax
                       or ImplicitArrayCreationExpressionSyntax or CollectionExpressionSyntax or LambdaExpressionSyntax
                       or AnonymousObjectCreationExpressionSyntax or WithExpressionSyntax)
                   && !(e is BinaryExpressionSyntax b && b.IsKind(SyntaxKind.AddExpression) && IsString(t));
        }

        private string Create(BaseObjectCreationExpressionSyntax oc)
        {
            var type = _model.GetTypeInfo(oc, _ct).Type as INamedTypeSymbol;
            var ctor = _model.GetSymbolInfo(oc, _ct).Symbol as IMethodSymbol;
            // (new T { X = 5 } sets the interface's X.)
            if (_model.GetTypeInfo(oc, _ct).Type is ITypeParameterSymbol && Closed(_model.GetTypeInfo(oc, _ct).Type!) is INamedTypeSymbol whose && HiddenSet(whose, oc.Initializer) is { } hidden) return hidden;
            // new T(): the type T is here.
            if (_model.GetTypeInfo(oc, _ct).Type is ITypeParameterSymbol parameter)
            {
                if (Closed(parameter) is not INamedTypeSymbol given) return Error(oc, $"which type '{parameter.Name}' is isn't known here");
                if (given.IsValueType && !IsAppCode(given)) return Default(given, oc);
                (type, ctor) = (given, given.InstanceConstructors.FirstOrDefault(c => c.Parameters.Length == 0));
            }
            var operation = _model.GetOperation(oc, _ct) as IObjectCreationOperation;
            // [new() { ... }]: Roslyn before the .NET 9 SDK's knows such an item only inside the collection's operation.
            if (type is null && operation is null)
                operation = oc.Ancestors().OfType<CollectionExpressionSyntax>().Select(c => _model.GetOperation(c, _ct))
                    .SelectMany(c => c?.Descendants() ?? Enumerable.Empty<IOperation>()).OfType<IObjectCreationOperation>().FirstOrDefault(o => o.Syntax == oc);
            type ??= operation?.Type as INamedTypeSymbol;
            ctor ??= operation?.Constructor;
            if (type is not null && IsHash(type)) return NewHash(type, ctor, operation, oc);
            var args = operation is null ? new List<string>() : Arguments(operation.Arguments, oc.ArgumentList);
            if (type is null) return Error(oc, "the type can't be resolved");
            if (NewTime(type, ctor, args, oc) is { } time) return time;
            if (IsRegex(type, "Regex")) return NewRegex(new ObjectCreation(oc));
            if (IsIndex(type) && args.Count is 1 or 2) return "$index(" + string.Join(", ", args) + ")";
            if (IsRange(type) && args.Count == 2) return "{ Start: " + args[0] + ", End: " + args[1] + " }";
            if (type.ToDisplayString() == "System.Threading.CancellationTokenSource" && args.Count <= 1 && (args.Count == 0 || ctor!.Parameters[0].Type.SpecialType == SpecialType.System_Int32 || TimeOf(ctor.Parameters[0].Type) == Time.Span)) return TimeOf(ctor?.Parameters.FirstOrDefault()?.Type) == Time.Span ? "new $Cts($tsWait(" + args[0] + ", \"delay\"))" : "new $Cts(" + string.Join("", args) + ")";
            if (IsView(type) && (args.Count == 0 || ctor!.Parameters[0].Type is IArrayTypeSymbol)) return args.Count switch { 0 => "[]", 1 => "(" + args[0] + " ?? [])", _ => "$view(" + args[0] + " ?? [], " + args[1] + ", " + args[2] + ")" };
            if (type.ToDisplayString() == "System.Threading.CancellationToken") return args.Count == 0 ? "$noToken" : "$ended(" + args[0] + ")";
            if (type.IsValueType && IsTask(type) && args.Count == 1 && ctor!.Parameters.Length == 1)
                return IsTask(ctor.Parameters[0].Type) ? "$notNull(" + args[0] + ", \"task\")" : "(($v) => $finish(Promise.resolve($v), $v))(" + args[0] + ")";
            if (type.OriginalDefinition.ToDisplayString() is "System.Threading.Tasks.TaskCompletionSource<TResult>" or "System.Threading.Tasks.TaskCompletionSource" && (args.Count == 0 || ctor!.Parameters[0].Type.TypeKind == TypeKind.Enum)) return "new $Tcs()";
            if (type.ToDisplayString() == "System.Guid" && ctor?.Parameters.Length == 1 && IsString(ctor.Parameters[0].Type)) return "$guidParse(" + args[0] + ", \"g\")";
            if (type.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.KeyValuePair<TKey, TValue>" && args.Count == 2) return "{ key: " + args[0] + ", value: " + args[1] + " }";
            // new Sum(x => x + 1): the function.
            if (type.TypeKind == TypeKind.Delegate && oc.ArgumentList?.Arguments is { Count: 1 } function && UnwrapParens(function[0].Expression) is AnonymousFunctionExpressionSyntax) return Expr(function[0].Expression);
            if (ctor is not null && Attribute(ctor, TemplateAttributeName) is { } template) return Substitute(template, null, args, oc);
            if (IsException(type) && !IsDto(type))
            {
                if (ctor is null) return Error(oc, "the constructor can't be resolved");
                for (var t = type; t is not null && IsAppCode(t); t = t.BaseType)
                    if (Source(t).Length > 0 && (Captured(t).Count > 0 || t.GetMembers().OfType<IFieldSymbol>().Any(f => !f.IsStatic && !f.IsImplicitlyDeclared)))
                        return Error(oc, $"'{t.Name}' keeps fields, or its constructor's parameters, which can't be recorded for other projects");
                    else if (t.GetMembers("Message").OfType<IPropertySymbol>().Any(p => p.IsOverride))
                        return Error(oc, $"'{t.Name}' overrides Message with .NET code, which isn't in the browser; pass the message to the base constructor");
                var values = operation is null ? new List<ITypeSymbol?>()
                    : args.Select((_, i) => operation.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == i) is { } a ? PassedType(a, null) : null).ToList();
                var (outer, sets) = (_exceptionSets, new List<string>());
                _exceptionSets = sets;
                // Each argument once, in order, whatever the constructors do with it (drop it, use it twice).
                if (!args.All(a => IsSimple(a) || IsLiteralCode(a)) && (args.Count > 1 || IsAppCode(type) || ctor.Parameters.Any(p => p.Name == "paramName")))
                {
                    var names = args.Select((_, i) => "$x" + i).ToList();
                    var named = Typed(MetadataName(type), "new Error(" + ExceptionMessage(type, ctor, names, values, oc, 0) + ")");
                    _exceptionSets = outer; // (this one may be made while another is)
                    return Initialized("((" + string.Join(", ", names) + ") => " + With(named, Generic(sets)) + ")(" + string.Join(", ", args) + ")");
                }
                var made = Typed(MetadataName(type), "new Error(" + ExceptionMessage(type, ctor, args, values, oc, 0) + ")");
                _exceptionSets = outer;
                return Initialized(With(made, Generic(sets)));

                string With(string error, List<string> values) => values.Count == 0 ? error : "Object.assign(" + error + ", { " + string.Join(", ", values) + " })";
                List<string> Generic(List<string> values) => Closed(type) is INamedTypeSymbol { IsGenericType: true } closed ? values.Prepend("$g: " + Str(GenericError(closed))).ToList() : values;
                // new AppException("...") { Code = 5 }
                string Initialized(string error)
                {
                    var own = new List<string>();
                    foreach (var e in oc.Initializer?.Expressions ?? default)
                        if (e is AssignmentExpressionSyntax { Left: IdentifierNameSyntax left } set && _model.GetSymbolInfo(left, _ct).Symbol is IPropertySymbol p && IsExceptionValue(p) && set.Right is not InitializerExpressionSyntax)
                            own.Add("[" + ExceptionKey(p) + "]: " + Wrap(Value(set.Right)));
                        else return Error(e, "only the auto-properties of your own exception can be set here");
                    return With(error, own);
                }
            }
            if (IsTuple(type) && !IsNullable(type) && oc.Initializer is null && Elements(type).Count() is var items0 && items0 < 8 && (args.Count == items0 || args.Count == 0)) // new(1, 2)
                return args.Count == 0 ? Default(type, oc) : "{ " + string.Join(", ", args.Select((x, i) => "Item" + (i + 1).ToString(CultureInfo.InvariantCulture) + ": " + Wrap(x))) + " }";
            // (What reads a culture here knows the invariant one and the browser's: this would be taken for one of them.)
            if (IsAppCode(type) && type.AllInterfaces.Any(i => i.ToDisplayString() == "System.IFormatProvider")) return Error(oc, $"'{type.Name}' is an IFormatProvider of its own, whose formats aren't asked for in the browser; write the text in a method");
            if (type.SpecialType == SpecialType.System_Object && args.Count == 0) return "{ }"; // (to lock, or to be told from another)
            if (NewString(type, ctor, args, oc) is { } text) return text;
            if (type.ToDisplayString() == "System.Random" && !WrittenAgain(type)) return args.Count == 0 ? "Math" : Error(oc, "a Random with a seed gives .NET's own numbers, which the browser can't; use new Random() or Random.Shared");
            if (IsBuilder(type) && oc.Initializer is { Expressions: var builderSets } )
            {
                if (builderSets.FirstOrDefault(x => x is not AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "Length" } }) is { } other) return Error(other, "only Length can be set here");
                return "Object.assign(" + BuilderOf() + ", { " + string.Join(", ", builderSets.Select(x => "length: " + Expr(((AssignmentExpressionSyntax)x).Right))) + " })";
            }
            if (IsBuilder(type)) return BuilderOf();
            string BuilderOf()
            {
                if (args.Count == 0) return "new $Sb(\"\")";
                if (args.Count == 1 && ctor?.Parameters[0].Type.SpecialType is SpecialType.System_String) return "new $Sb(" + Wrap(args[0]) + " ?? \"\")";
                return args.Count == 1 && ctor?.Parameters[0].Type.SpecialType is SpecialType.System_Int32 ? "($cap(" + args[0] + "), new $Sb(\"\"))" : Error(oc, "this constructor of StringBuilder isn't supported; use one with a text or a capacity");
            }
            if (IsDeque(type)) return NewDeque(type, ctor, args, oc);
            if (IsList(type))
            {
                var items = new List<string>();
                var capacity = ctor?.Parameters.FirstOrDefault() is { Type.SpecialType: SpecialType.System_Int32 };
                if (ctor?.Parameters.Length > 0 && !capacity) items.Add("..." + Wrap(Items(oc.ArgumentList?.Arguments.FirstOrDefault() is { } given ? _model.GetTypeInfo(given.Expression, _ct).Type ?? type : type, "$notNull(" + args[0] + ", \"collection\")")));
                if (oc.Initializer is { } init)
                    foreach (var x in init.Expressions)
                        items.Add(x is InitializerExpressionSyntax ? Error(x, "unsupported list initializer") : Value(x));
                var list = "$newList([" + string.Join(", ", items) + "])"; // a List<T> has a version from the start (see $versioned)
                return capacity ? "($cap(" + args[0] + "), " + list + ")" : list; // a negative capacity throws
            }
            // (In a data type's own initializer or constructor, = new Contact(), the object is only data, which JSON fills in:
            // its methods can't be called here either way.)
            if (IsDto(type) && type.AllInterfaces.Any(IsRemoteInterface))
                return Error(oc, $"'{type.Name}' isn't plain data: it implements a [Remote] interface, which can't run in the browser; create a class or record with only data");
            if (IsDto(type)) WarnUnknown(type, oc);
            if (IsDto(type) && Layout(type) is { } layout) return Error(oc, $"'{type.Name}' can't be made in the browser: {layout}");
            if (IsDto(type) && ctor is null && type.TypeKind == TypeKind.Class) return Error(oc, "the constructor can't be resolved"); // (code that doesn't compile)
            if (IsDto(type) && Plain(type, ctor) && Slots(type).Count == 0) return Nested(ObjectLiteral(type, ctor, args, oc.Initializer, oc), oc.Initializer);
            if (IsDto(type))
            {
                // The constructor runs, then the initializer sets what it lists, in the order written.
                var made = Construct(type, ctor, args, oc);
                if (oc.Initializer is null) return made;
                if (oc.Initializer.IsKind(SyntaxKind.CollectionInitializerExpression))
                {
                    var adds = new List<string>();
                    foreach (var x in oc.Initializer.Expressions)
                    {
                        var given = x is InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ComplexElementInitializerExpression } many ? many.Expressions.ToList() : new List<ExpressionSyntax> { x };
                        if (_model.GetCollectionInitializerSymbolInfo(x, _ct).Symbol is not IMethodSymbol { ReducedFrom: null } add || add.Parameters.Length != given.Count || add.Parameters.Any(p => p.IsParams)
                            || OwnCall(add, "$o", given.Select((g, i) => DataValue(add.Parameters[i].Type, g)).ToList(), x) is not { } call) return Error(x, "this Add can't be called here; call it after making the object");
                        adds.Add(call + ";");
                    }
                    if (oc.Initializer.DescendantNodes().Any(n => n is AwaitExpressionSyntax)) return Error(oc.Initializer, "await a value before the initializer");
                    return "(($o) => { " + string.Join(" ", adds) + " return $o; })(" + made + ")";
                }
                var sets = new List<string>();
                // (Setters of code run one by one, each after its value.)
                if ((Members(type).Any(Coded) || oc.Initializer.Expressions.Any(x => x is AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax })) && oc.Initializer.Expressions.All(x => !IsNested(x)) && !oc.Initializer.DescendantNodes().Any(n => n is AwaitExpressionSyntax))
                {
                    foreach (var x in oc.Initializer.Expressions)
                        if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax own } one
                            // (new T { X = 5 }: the X of what T stands for.)
                            && (_model.GetSymbolInfo(own, _ct).Symbol is IPropertySymbol { ContainingType.TypeKind: TypeKind.Interface } asked ? Members(type).FirstOrDefault(p => p.Name == asked.Name) : _model.GetSymbolInfo(own, _ct).Symbol) is { } member && (member is IPropertySymbol || IsOwnField(member)))
                            sets.Add((member is IPropertySymbol to ? Coded(to) && type.IsValueType ? OwnAccessors(to, "$o", x) : "$o" + Access(to) : "$o" + SlotAccess(member)) + " = " + DataValue(member is IPropertySymbol typed ? typed.Type : ((IFieldSymbol)member).Type, one.Right) + ";");
                        else if (x is AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax at, Right: var put } && _model.GetSymbolInfo(at, _ct).Symbol is IPropertySymbol { SetMethod: { } puts } && at.ArgumentList.Arguments.Count == puts.Parameters.Length - 1)
                            sets.Add(OwnCall(puts, "$o", at.ArgumentList.Arguments.Select((a, i) => DataValue(puts.Parameters[i].Type, a.Expression)).Concat(new[] { DataValue(puts.Parameters[puts.Parameters.Length - 1].Type, put) }).ToList(), x) is { } call
                                ? call + ";" : Error(x, "this indexer can't be translated"));
                        else Error(x, NotSet(x));
                    return "(($o) => { " + string.Join(" ", sets) + " return $o; })(" + made + ")";
                }
                if (type.IsValueType && Members(type).Any(Coded)) return Error(oc, "set the property whose setter runs code after making the struct, not in { ... }");
                foreach (var x in oc.Initializer.Expressions)
                    if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax name } a && !IsNested(x)
                        && Members(type).FirstOrDefault(p => p.Name == name.Identifier.ValueText) is { } prop)
                        sets.Add(PropertyKey(prop) + ": " + DataValue(prop.Type, a.Right));
                    else if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax fieldName } fa && !IsNested(x) && _model.GetSymbolInfo(fieldName, _ct).Symbol is IFieldSymbol set && IsOwnField(set))
                        sets.Add(SlotAccess(set) + ": " + DataValue(set.Type, fa.Right));
                    else if (!IsNested(x)) Error(x, NotSet(x));
                return Nested("Object.assign(" + made + ", { " + string.Join(", ", sets) + " })", oc.Initializer);
            }
            return Error(oc, $"'{type.ToDisplayString()}' can't be created in JavaScript" + (type.ToDisplayString() switch
            {
                "System.Text.Json.JsonSerializerOptions" => OptionsInCall,
                "System.Globalization.CultureInfo" => ": " + OneCulture,
                "System.Net.Http.HttpClient" => ": " + OwnHttp,
                "System.HashCode" => ": " + OneHash,
                _ when type.TypeKind == TypeKind.Delegate => $": write {type.Name} f = Method, or give it a lambda",
                "System.Timers.Timer" or "System.Threading.Timer" => ": " + OneTimer,
                _ => "",
            }));
        }

        // The Message .NET gives an exception made with this constructor: the message (or the type's default), then the
        // parameter, the actual value or the object name the framework adds. An app's own exception class works when its
        // constructors only pass their parameters on (: base(message), : this(...)); anything else in them is .NET code.
        // values: the arguments' types before they are boxed, for the actual value's text.
        // An error that says which .NET exception it is, for a catch by type.
        // (A plain Exception too: its message, which may be another's, would tell it's that one's type. See $xt.)
        private static string Typed(string type, string error) => "$ex(" + Str(ShortName(type)) + ", " + error + ")";

        // An auto-property of an exception of this project's: kept on the JavaScript error.
        private bool IsExceptionValue(IPropertySymbol p) => IsException(p.ContainingType) && IsAppCode(p.ContainingType) && !p.IsStatic && !p.IsIndexer && !Dispatched(p) && Source(p).Length > 0 && !RunsCode(p, _ct);

        private static string ExceptionKey(IPropertySymbol p) => "Symbol.for(" + Str(MetadataName(p.ContainingType) + "." + p.Name) + ")";

        // What the constructors of the exception being made set, in order: "[key]: value".
        private List<string> _exceptionSets = new();

        private void SetExceptionValue(IPropertySymbol p, IMethodSymbol ctor, IReadOnlyList<string> args, ExpressionSyntax value)
        {
            var code = Apart(null, () => { Use(value.SyntaxTree); return value.IsKind(SyntaxKind.DefaultLiteralExpression) ? Default(p.Type, null) : Value(value); });
            _exceptionSets.Add("[" + ExceptionKey(p) + "]: " + (ctor.Parameters.Length == 0 ? Wrap(code) : "((" + string.Join(", ", ctor.Parameters.Select(x => Name(x.Name))) + ") => " + Wrap(code) + ")(" + string.Join(", ", args) + ")"));
        }

        // Its properties' initializers, or their types' zeros.
        private void InitializeException(INamedTypeSymbol type, IMethodSymbol ctor, IReadOnlyList<string> args)
        {
            foreach (var p in type.GetMembers().OfType<IPropertySymbol>().Where(IsExceptionValue))
                if (Initializer(p) is { } init) SetExceptionValue(p, ctor, args, init.Value);
                else _exceptionSets.Add("[" + ExceptionKey(p) + "]: " + Default(p.Type, null));
        }

        private bool _messageOnly; // the exception made is only its type and message: see RemoteExceptions

        private string ExceptionMessage(INamedTypeSymbol created, IMethodSymbol ctor, IReadOnlyList<string> args, IReadOnlyList<ITypeSymbol?> values, SyntaxNode node, int depth)
        {
            var type = ctor.ContainingType;
            if (depth > 16) return Error(node, $"'{type.Name}'s constructors call each other too deeply");
            if (!IsAppCode(type))
            {
                string? Arg(string name) => ctor.Parameters.FirstOrDefault(p => p.Name == name) is { } p && p.Ordinal < args.Count ? args[p.Ordinal] : null;
                if (type.ToDisplayString() == "System.AggregateException" && ctor.Parameters.FirstOrDefault(p => p.Name == "innerExceptions") is { } many && many.Ordinal < args.Count)
                {
                    _exceptionSets.Add("$all: [..." + args[many.Ordinal] + "]");
                    return "$manyMsg(" + (Arg("message") ?? "null") + ", [..." + args[many.Ordinal] + "])";
                }
                if (ctor.Parameters.FirstOrDefault(p => p.Name is not ("message" or "textString" or "paramName" or "innerException" or "inner" or "statusCode" or "actualValue" or "objectName")) is { } other)
                    return Error(node, $"the constructor of '{type.ToDisplayString()}' with '{other.Name}' isn't supported; use one that takes a message");
                var name = type.ToDisplayString();
                if ((Arg("innerException") ?? Arg("inner")) is { } inner && inner != "null") _exceptionSets.Add("$i: " + inner);
                // (Said when it's none too: see $httpCode.)
                if (name == "System.Net.Http.HttpRequestException") _exceptionSets.Add("$status: " + (Arg("statusCode") ?? "null"));
                // (Said when it's none too: the message may be another's, with its parameter. See $param.)
                if (Bases(type).Any(b => b.ToDisplayString() == "System.ArgumentException")) _exceptionSets.Add("$p: " + (Arg("paramName") ?? "null"));
                var fallback = name is "System.Exception" or "System.Net.Http.HttpRequestException" ? $"Exception of type '{ClrTypeName(created)}' was thrown."
                    : DefaultMessages.TryGetValue(name, out var known) ? known : null;
                var message = Arg("message") ?? Arg("textString"); // (UriFormatException names it so)
                if (fallback is null && message is null)
                    return Error(node, $"'{name}' has a default message this translator doesn't know; give it a message");
                return "$exMsg(" + (message ?? "null") + ", " + (fallback is null ? "null" : Str(fallback)) + ", " + (Arg("paramName") ?? "null")
                       + ", " + (ctor.Parameters.FirstOrDefault(p => p.Name == "actualValue") is { } actual && actual.Ordinal < args.Count
                           ? ActualValue(args[actual.Ordinal], actual.Ordinal < values.Count ? values[actual.Ordinal] : null, node) : "null") + ", " + (Arg("objectName") ?? "null") + ")";
            }

            // The app's: its constructor must hand its parameters (or constants) to another, and do nothing else.
            if (ctor.IsImplicitlyDeclared && !_messageOnly) InitializeException(type, ctor, args);
            if (ctor.IsImplicitlyDeclared)
                return type.BaseType is { } above && Implied(above, type) is { } implicitBase
                    ? ExceptionMessage(created, implicitBase, ImpliedArguments(implicitBase, node), implicitBase.Parameters.Select(p => (ITypeSymbol?)p.Type).ToList(), node, depth + 1)
                    : Error(node, $"'{type.Name}' has no parameterless base constructor");
            var syntax = Source(ctor).Select(r => r.GetSyntax(_ct)).FirstOrDefault();
            var declaration = syntax as ConstructorDeclarationSyntax;
            if (declaration is null && syntax is not TypeDeclarationSyntax) // (a type's: its primary constructor)
                return Error(node, $"'{type.ToDisplayString()}' is compiled .NET code: its constructor, which makes the message, can't be read");
            var body = new List<(IPropertySymbol, ExpressionSyntax)>();
            foreach (var e in _messageOnly ? Enumerable.Empty<ExpressionSyntax?>() : declaration?.ExpressionBody is { } arrow ? new[] { arrow.Expression } : declaration?.Body?.Statements.Select(s => (s as ExpressionStatementSyntax)?.Expression) ?? Enumerable.Empty<ExpressionSyntax?>())
                if (e is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } set && (set.Left is IdentifierNameSyntax || set.Left is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax })
                    && Model(set.SyntaxTree).GetSymbolInfo(set.Left, _ct).Symbol is IPropertySymbol assigned && IsExceptionValue(assigned)) body.Add((assigned, set.Right));
                else return Error(node, $"'{type.Name}'s constructor runs .NET code, which isn't in the browser; give it only ': base(message)', and a body that sets its auto-properties");
            if (!_messageOnly && declaration?.Initializer?.IsKind(SyntaxKind.ThisConstructorInitializer) != true) InitializeException(type, ctor, args);
            if (!_models.TryGetValue(syntax!.SyntaxTree, out var model)) _models[syntax.SyntaxTree] = model = ModelIn(_compilation, syntax.SyntaxTree);
            IMethodSymbol? next;
            var passed = new List<string>();
            var passedValues = new List<ITypeSymbol?>();
            if (((SyntaxNode?)declaration?.Initializer ?? (syntax as TypeDeclarationSyntax)?.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault()) is { } initializer)
            {
                next = model.GetSymbolInfo(initializer, _ct).Symbol as IMethodSymbol;
                if (next is null) return Error(node, $"'{type.Name}'s base constructor can't be resolved");
                var operation = model.GetOperation(initializer, _ct)?.DescendantsAndSelf().OfType<IInvocationOperation>().FirstOrDefault();
                foreach (var a in (operation?.Arguments ?? ImmutableArray<IArgumentOperation>.Empty).Where(a => a.Parameter is not null).OrderBy(a => a.Parameter!.Ordinal))
                {
                    var value = a.Value is IConversionOperation { IsImplicit: true } conversion ? conversion.Operand : a.Value;
                    var origin = value is IParameterReferenceOperation from ? from.Parameter.Ordinal < values.Count ? values[from.Parameter.Ordinal] : null : value.Type;
                    passedValues.Add(PassedType(a, origin));
                    if (value is IParameterReferenceOperation parameter && parameter.Parameter.Ordinal < args.Count) passed.Add(args[parameter.Parameter.Ordinal]);
                    else if (value.ConstantValue is { HasValue: true } constant) passed.Add(Literal(constant.Value, node));
                    else if (a.ArgumentKind == ArgumentKind.DefaultValue && a.Parameter!.HasExplicitDefaultValue) passed.Add(Literal(a.Parameter.ExplicitDefaultValue, node));
                    else if ((a.Syntax as ArgumentSyntax)?.Expression is { } computed)
                    {
                        // (Made from the constructor's parameters, which are the arguments given.)
                        var code = Apart(null, () => { Use(computed.SyntaxTree); return Value(computed); });
                        passed.Add("((" + string.Join(", ", ctor.Parameters.Select(p => Name(p.Name))) + ") => " + Wrap(code) + ")(" + string.Join(", ", args) + ")");
                        continue;
                    }
                    else return Error(node, $"'{type.Name}'s constructor computes the message in .NET code that can't be translated");
                    if (!IsObject(a.Parameter!.Type)) passed[passed.Count - 1] = Converted(passed[passed.Count - 1], origin, a.Parameter!.Type); // a char to an int, an int to a float
                }
            }
            else
            {
                next = type.BaseType is { } above ? Implied(above, type) : null;
                if (next is null) return Error(node, $"'{type.Name}' has no parameterless base constructor");
                passed = ImpliedArguments(next, node);
                passedValues = next.Parameters.Select(p => (ITypeSymbol?)p.Type).ToList();
            }
            var text = ExceptionMessage(created, next, passed, passedValues, node, depth + 1);
            foreach (var (p, value) in body) SetExceptionValue(p, ctor, args, value);
            return text;
        }

        // The type of the value a parameter gets: the parameter's own, but for an object the type that is boxed (known: when
        // the caller knows it, for a parameter passed on).
        private ITypeSymbol? PassedType(IArgumentOperation a, ITypeSymbol? known)
        {
            if (a.Parameter!.Type.SpecialType != SpecialType.System_Object) return a.Parameter.Type;
            if (known is not null) return known;
            var value = a.Value;
            while (value is IConversionOperation { Type.SpecialType: SpecialType.System_Object } boxed) value = boxed.Operand;
            // (Its text already: see PassedAsText.)
            if (value is IParameterReferenceOperation { Parameter: var handed } && PassedAsText(handed)) return _compilation.GetSpecialType(SpecialType.System_String);
            return value.ConstantValue is { HasValue: true, Value: null } ? null : value.Type;
        }

        // An object an exception's constructor of the app's only hands to another constructor (class Bad(object? v) : ArgumentOutOfRangeException("p", v, "m")):
        // it's given as the text .NET's message has, since only where it's boxed is its type known.
        private bool PassedAsText(IParameterSymbol p) => p.Type.SpecialType == SpecialType.System_Object && p.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor, ContainingType: var made } && IsOwnException(made)
            && p.DeclaringSyntaxReferences.Select(r => r.GetSyntax(_ct).FirstAncestorOrSelf<MemberDeclarationSyntax>()).FirstOrDefault() is { } declared
            && declared.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n => n.Identifier.ValueText == p.Name && SymbolEqualityComparer.Default.Equals(Model(n.SyntaxTree).GetSymbolInfo(n, _ct).Symbol, p))
                .All(n => n.Parent is ArgumentSyntax { Parent.Parent: ConstructorInitializerSyntax or PrimaryConstructorBaseTypeSyntax });

        // An exception's actual value, as .NET's message writes it: by the type it had before it was boxed (an enum's name,
        // a float's digits). Null leaves it out.
        private string ActualValue(string code, ITypeSymbol? type, SyntaxNode node)
        {
            if (type is null || code == "null") return "null";
            if (Underlying(type) is INamedTypeSymbol { TypeKind: TypeKind.Enum } e)
                return OneNameEach(e) ? "(($n) => " + EnumNames(e) + "[$n] ?? $n)(" + code + ")"
                    : Error(node, $"'{e.Name}' is a [Flags] enum or has members of one value, whose name .NET's message picks in a way JavaScript can't; cast the value to int");
            if (IsFloat(type)) return IsNullable(type) ? "(($n) => $n == null ? null : $numF($n))(" + code + ")" : "$numF(" + code + ")";
            if (IsNumeric(type) || IsBool(type) || IsChar(type) || IsString(type)) return code;
            if (IsWide(Underlying(type)) && TextOf(type) is { Write: { } wide }) return wide + "(" + code + ")";
            return Error(node, $"the actual value is a '{type?.ToDisplayString()}', whose text .NET's message has and JavaScript doesn't; pass a number, a bool, a string or an enum");
        }

        // { "0": "Red", "1": "Blue" }: an enum's member names by value. (One name each: see OneNameEach.)
        private static string EnumNames(INamedTypeSymbol e) =>
            "({ " + string.Join(", ", e.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue)
                .GroupBy(f => Convert.ToString(f.ConstantValue, CultureInfo.InvariantCulture)).Select(g => Str(g.Key!) + ": " + Str((g.FirstOrDefault(f => IsStatusCode(e) && f.Name is "MultipleChoices" or "MovedPermanently" or "Found" or "SeeOther" or "RedirectKeepVerb" or "UnprocessableEntity") ?? g.First()).Name))) + " })";

        // (Some of HttpStatusCode's members share a value; which name .NET 10 writes is known.)
        private static bool IsStatusCode(INamedTypeSymbol e) => e.ToDisplayString() == "System.Net.HttpStatusCode";

        // Whether an enum's value has one name in .NET: not [Flags], and no two members of one value.
        private static bool OneNameEach(INamedTypeSymbol e) => IsStatusCode(e)
            || !e.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute")
            && !e.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).GroupBy(f => Convert.ToString(f.ConstantValue, CultureInfo.InvariantCulture)).Any(g => g.Count() > 1);

        // The Message of framework exceptions made without one, as .NET 10 writes them.
        private static readonly Dictionary<string, string> DefaultMessages = new(StringComparer.Ordinal)
        {
            ["System.Text.Json.JsonException"] = "Exception of type 'System.Text.Json.JsonException' was thrown.",
            ["System.InvalidOperationException"] = "Operation is not valid due to the current state of the object.",
            ["System.NotSupportedException"] = "Specified method is not supported.",
            ["System.Diagnostics.UnreachableException"] = "The program executed an instruction that was thought to be unreachable.",
            ["System.IO.IOException"] = "I/O error occurred.",
            ["System.IO.InvalidDataException"] = "Found invalid data while decoding.",
            ["System.IO.EndOfStreamException"] = "Attempted to read past the end of the stream.",
            ["System.NotImplementedException"] = "The method or operation is not implemented.",
            ["System.ArgumentException"] = "Value does not fall within the expected range.",
            ["System.ArgumentNullException"] = "Value cannot be null.",
            ["System.ArgumentOutOfRangeException"] = "Specified argument was out of the range of valid values.",
            ["System.FormatException"] = "One of the identified items was in an invalid format.",
            ["System.OperationCanceledException"] = "The operation was canceled.",
            ["System.Threading.Tasks.TaskCanceledException"] = "A task was canceled.",
            ["System.TimeoutException"] = "The operation has timed out.",
            ["System.Collections.Generic.KeyNotFoundException"] = "The given key was not present in the dictionary.",
            ["System.IndexOutOfRangeException"] = "Index was outside the bounds of the array.",
            ["System.NullReferenceException"] = "Object reference not set to an instance of an object.",
            ["System.DivideByZeroException"] = "Attempted to divide by zero.",
            ["System.OverflowException"] = "Arithmetic operation resulted in an overflow.",
            ["System.ArithmeticException"] = "Overflow or underflow in the arithmetic operation.",
            ["System.InvalidCastException"] = "Specified cast is not valid.",
            ["System.ObjectDisposedException"] = "Cannot access a disposed object.",
            ["System.ApplicationException"] = "Error in the application.",
            ["System.SystemException"] = "System error.",
            ["System.UnauthorizedAccessException"] = "Attempted to perform an unauthorized operation.",
        };

        // A DTO as the plain object JSON makes of it: every property, by its JSON name, with its value or its default.
        private string ObjectLiteral(INamedTypeSymbol type, IMethodSymbol? ctor, List<string> args, InitializerExpressionSyntax? initializer, SyntaxNode node) =>
            AsTagged(type, Literal(type, ctor, args, initializer, node));

        private string Literal(INamedTypeSymbol type, IMethodSymbol? ctor, List<string> args, InitializerExpressionSyntax? initializer, SyntaxNode node)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            var evaluated = new List<(string Name, string Code)>(); // the values given, in the order C# evaluates them
            var properties = Members(type).Where(IsData).ToList();
            // (A base's private V isn't the V an initializer names.)
            bool Named(IPropertySymbol p) => ReferenceEquals(properties.First(x => x.Name == p.Name), p);
            // A struct made without a constructor of its own (new Point(), default) is zeros: its initializers run only in
            // the constructors it declares.
            var zeros = type.IsValueType && (ctor is null || ctor.IsImplicitlyDeclared);
            string Initial(IPropertySymbol p) => zeros ? Default(p.Type, node) : Default(p);
            if (ctor is not null && ctor.Parameters.Length > 0)
            {
                // A record's primary constructor: its parameters are its properties (see Plain).
                foreach (var p in ctor.Parameters)
                    if (p.Ordinal < args.Count && properties.FirstOrDefault(x => x.Name == p.Name) is { } prop)
                    {
                        values[prop.Name] = args[p.Ordinal];
                        evaluated.Add((prop.Name, args[p.Ordinal]));
                    }
            }
            if (initializer is not null)
                foreach (var x in initializer.Expressions)
                {
                    if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax name } a && !IsNested(x))
                    {
                        values[name.Identifier.ValueText] = properties.FirstOrDefault(x => x.Name == name.Identifier.ValueText) is { } given ? DataValue(given.Type, a.Right) : Value(a.Right);
                        evaluated.Add((name.Identifier.ValueText, values[name.Identifier.ValueText]));
                    }
                    else if (!IsNested(x)) Error(x, NotSet(x)); // (see Nested)
                }

            // The literal lists the properties in their declared order (as JSON does), which is the order JavaScript
            // evaluates them in. C# evaluates them as written: when the two differ and a value can tell (a call), the
            // values are evaluated first, in C#'s order, as a function's arguments.
            // Initializers recorded by the project that compiled the type, which may run code (a call): .NET runs them
            // before the values given, the derived type's before its base's, every one (a value given replaces its result).
            var inits = new List<(string Name, string Code)>();
            if (!zeros)
                for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                    foreach (var p in t.GetMembers().OfType<IPropertySymbol>())
                        if (Source(p).Length == 0 && properties.Any(x => SymbolEqualityComparer.Default.Equals(x, p))
                            && Recorded(p) is { } recorded && !IsLiteralCode(recorded) && !IsSimple(recorded))
                            inits.Add((p.Name, recorded));
            if (inits.Count > 0)
            {
                var names = inits.Select((_, k) => "$i" + k).Concat(evaluated.Select((_, k) => "$v" + k)).ToList();
                var initial = new Dictionary<string, string>(StringComparer.Ordinal);
                for (var k = 0; k < inits.Count; k++) initial[inits[k].Name] = names[k];
                for (var k = 0; k < evaluated.Count; k++) initial[evaluated[k].Name] = names[inits.Count + k];
                var body = properties.Select(p => PropertyKey(p) + ": " + (initial.TryGetValue(p.Name, out var v) && Named(p) ? v : Initial(p)));
                return "((" + string.Join(", ", names) + ") => ({ " + string.Join(", ", body) + " }))("
                       + string.Join(", ", inits.Select(i => i.Code).Concat(evaluated.Select(e => e.Code))) + ")";
            }
            var order = evaluated.Select(e => properties.FindIndex(p => p.Name == e.Name)).ToList();
            if (order.Zip(order.Skip(1), (x, y) => x >= y).Any(b => b) && (order.Distinct().Count() < order.Count || !evaluated.All(e => IsSimple(e.Code) || IsLiteralCode(e.Code))))
            {
                var parameters = evaluated.Select((_, k) => "$v" + k).ToList();
                // Every value is evaluated (one given twice, to the constructor and in the initializer, too); the last wins.
                for (var k = 0; k < evaluated.Count; k++) values[evaluated[k].Name] = parameters[k];
                var body = properties.Select(p => PropertyKey(p) + ": " + (values.TryGetValue(p.Name, out var v) && Named(p) ? v : Initial(p)));
                return "((" + string.Join(", ", parameters) + ") => ({ " + string.Join(", ", body) + " }))(" + string.Join(", ", evaluated.Select(e => e.Code)) + ")";
            }
            var parts = properties.Select(p => PropertyKey(p) + ": " + (values.TryGetValue(p.Name, out var v) && Named(p) ? v : Initial(p)));
            return "{ " + string.Join(", ", parts) + " }";
        }

        // ---------------------------------------------------------------- constructors

        // Whether making a data object with this constructor (null: a struct's zeros) only gives its properties their
        // initial values, which an object literal can hold: no body to run, no arguments to hand on (a record's primary
        // constructor gives its parameters to the properties of the same names).
        private bool Plain(INamedTypeSymbol type, IMethodSymbol? ctor, int depth = 0)
        {
            if (ctor is null || ctor.IsImplicitlyDeclared && type.IsValueType) return true;
            if (IsException(type)) return false;
            if (depth > 32 || RecordedConstructor(ctor) is not null || depth == 0 && (Getters(type).Count > 0 || Members(type).Any(Coded) || CanOwn && (Enumerates(type) is not null || type.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_Collections_IEnumerator || i.ToDisplayString() is "System.IDisposable" or "System.IAsyncDisposable")) || Slots(type).Count > 0)) return false;
            // Initializers that run code run as .NET runs them, by the constructor (see Construct): before the arguments'
            // and the object initializer's values are set, the derived type's before its base's. A literal lists them
            // in its own order, with the values given in place of theirs.
            if (depth == 0 && !(type.IsValueType && ctor.IsImplicitlyDeclared))
                for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                    if (t.GetMembers().OfType<IPropertySymbol>().Any(p => !p.IsStatic && Initializer(p) is { } init && InitializerRunsCode(init.Value)))
                        return false;
            var baseType = DtoBase(type);
            bool BasePlain() => baseType is null || Implied(baseType, type) is var root && root is not { Parameters.Length: > 0 } && Plain(baseType, root, depth + 1);
            switch (Source(ctor).Select(r => r.GetSyntax(_ct)).FirstOrDefault())
            {
                case null: // implicit, or compiled elsewhere without a body anyone recorded (a record's parameters are its properties)
                    return (ctor.Parameters.Length == 0 || type.IsRecord) && BasePlain();
                case ConstructorDeclarationSyntax cd:
                    return ctor.Parameters.Length == 0 && cd.Initializer is null && cd.ExpressionBody is null && cd.Body is not { Statements.Count: > 0 } && BasePlain();
                case TypeDeclarationSyntax td: // a primary constructor
                    if (ctor.Parameters.Length == 0) return td.BaseList?.Types.Any(t => t is PrimaryConstructorBaseTypeSyntax) != true && BasePlain();
                    // (An initializer that reads a parameter, Y = X * 10, needs the parameters in scope.)
                    return type.IsRecord && td.BaseList?.Types.Any(t => t is PrimaryConstructorBaseTypeSyntax) != true && BasePlain()
                           && ctor.Parameters.All(p => Positional(type, p) is not null)
                           && !type.GetMembers().OfType<IPropertySymbol>().Any(p => Initializer(p) is { } init && ReadsParameter(init, ctor));
                default:
                    return false;
            }
        }

        // An initializer that may run the app's code: a call, an assignment, ++, an await, or making an object of a type
        // that isn't the framework's (whose constructor may). Lambdas run later.
        private bool InitializerRunsCode(ExpressionSyntax e)
        {
            if (!_models.TryGetValue(e.SyntaxTree, out var model)) _models[e.SyntaxTree] = model = ModelIn(_compilation, e.SyntaxTree);
            return e.DescendantNodesAndSelf(n => n is not (LambdaExpressionSyntax or AnonymousMethodExpressionSyntax)).Any(n =>
                n is InvocationExpressionSyntax or AssignmentExpressionSyntax or AwaitExpressionSyntax
                    or PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression }
                    or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression }
                || n is BaseObjectCreationExpressionSyntax oc && model.GetTypeInfo(oc, _ct).Type is { } made
                   && !IsFramework(made.ContainingNamespace?.ToDisplayString()));
        }

        private static bool IsFramework(string? ns) => ns is not null && (ns == "System" || ns.StartsWith("System.", StringComparison.Ordinal));

        private bool ReadsParameter(SyntaxNode node, IMethodSymbol ctor)
        {
            if (!_models.TryGetValue(node.SyntaxTree, out var model)) _models[node.SyntaxTree] = model = ModelIn(_compilation, node.SyntaxTree);
            // (By their names first: in a long list, the compiler binds all of it again for each name it's asked about.)
            return node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Where(id => ctor.Parameters.Any(p => p.Name == id.Identifier.ValueText))
                .Any(id => model.GetSymbolInfo(id, _ct).Symbol is IParameterSymbol p && SymbolEqualityComparer.Default.Equals(p.ContainingSymbol.OriginalDefinition, ctor.OriginalDefinition));
        }

        // A record's property its primary constructor's parameter declares (record R(int X): X), or null.
        private IPropertySymbol? Positional(INamedTypeSymbol type, IParameterSymbol parameter) =>
            type.GetMembers(parameter.Name).OfType<IPropertySymbol>().FirstOrDefault(p => Source(p).Any(r => r.GetSyntax(_ct) is ParameterSyntax));

        private INamedTypeSymbol? DtoBase(INamedTypeSymbol type) => type.BaseType is { } b && IsDto(b) ? b : null;

        private static IMethodSymbol? Parameterless(INamedTypeSymbol type) => type.InstanceConstructors.FirstOrDefault(c => c.Parameters.Length == 0);

        // The base's constructor that one without ': base(...)' calls: the parameterless one, or one whose parameters can all be left out.
        private IMethodSymbol? Implied(INamedTypeSymbol type, INamedTypeSymbol derived) =>
            type.InstanceConstructors.Where(c => c.Parameters.All(p => p.IsOptional || p.IsParams)).OrderBy(c => _compilation.IsSymbolAccessibleWithin(c, derived) ? 0 : 1)
                .ThenBy(c => c.Parameters.Length == 0 ? 0 : c.Parameters.Any(p => p.IsParams) ? 2 : 1).ThenBy(c => c.Parameters.Length).FirstOrDefault();

        private List<string> ImpliedArguments(IMethodSymbol? ctor, SyntaxNode? node) => ctor?.Parameters.Select(p => p.IsParams ? "[]" : DefaultArgument(p, node)).ToList() ?? new List<string>();

        // A data object with every property its type's default (a struct's: zeros), for a constructor to fill in.
        private string Zeros(INamedTypeSymbol type, SyntaxNode? node) =>
            "{ " + string.Join(", ", Members(type).Where(IsData).Select(p => PropertyKey(p) + ": " + Default(p.Type, node))
                .Concat(Slots(type).Select(s => s.Access + ": " + Default(s.Type, null)))) + " }";

        // new T(args) for a constructor that runs code (see Plain): a function that starts from zeros, runs the
        // constructors in .NET's order (initializers, the base constructor, the body; or the one ': this(...)' calls) on
        // $this, and returns it.
        private string Construct(INamedTypeSymbol type, IMethodSymbol? ctor, IReadOnlyList<string> args, SyntaxNode node)
        {
            if (ctor is null || ctor.IsImplicitlyDeclared && type.IsValueType) return AsTagged(type, Zeros(type, node));
            // (Of the types the code around stands for: what's written below is the type's own code, where the T of this one isn't known.)
            (type, ctor) = ((INamedTypeSymbol)Closed(type), Closed(ctor));
            if (Depth(type) > 10 && _constructing.Any(c => SymbolEqualityComparer.Default.Equals(c.OriginalDefinition, ctor.OriginalDefinition))) return Error(node, $"'{type.Name}' makes itself with ever more types; JavaScript would need one of each");
            if (Plain(type, ctor)) return ObjectLiteral(type, ctor, args.ToList(), null, node);
            if (Bases(type).Skip(1).FirstOrDefault(b => !IsAppCode(b) && b.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_Collections_IEnumerable)) is { } gathers)
                return Error(node, $"'{type.Name}' derives from .NET's '{gathers.ToDisplayString()}', which isn't supported; keep one in a field instead");
            // (Written out where they're made: types that each make two of the next would double at every level.)
            if (_constructing.Count == 0) _constructed = 0;
            if (++_constructed > 500) return Error(node, $"making '{type.ToDisplayString()}' runs more than 500 constructors");
            var w = new Writer(1);
            // (An object of its own, whole: the $skip of one being recorded isn't its.)
            var recording = _recording;
            _recording = false;
            var written = DefineGetters(type, w, node) && DefineEnumeration(type, w, node) && Constructor(type, ctor, w, node);
            _recording = recording;
            if (!written) return "undefined";
            var zeros = Zeros(type, node);
            if (IsException(type))
                zeros = "$ex(" + Str(ShortName(MetadataName(type))) + ", Object.assign(new Error(\"\"), " + (Closed(type) is INamedTypeSymbol { IsGenericType: true } closed ? "{ $g: " + Str(GenericError(closed)) + " }, " : "") + zeros + "))";
            return "((" + string.Join(", ", ctor.Parameters.Select(p => Name(p.Name))) + ") => {\n  const $this = " + AsTagged(type, zeros) + ";\n" + w + "  return " + (IsException(type) ? "$made($this)" : "$this") + ";\n})("
                   + string.Join(", ", args) + ")";
        }

        private int _constructed;

        // One constructor's statements, on $this, its parameters in scope: false when it can't be translated (reported).
        private bool Constructor(INamedTypeSymbol type, IMethodSymbol ctor, Writer w, SyntaxNode node)
        {
            if (!_constructing.Add(ctor)) { Error(node, $"'{type.Name}'s constructors make a '{type.Name}' again (endlessly, or as deep as they are told to), which would be written out inside itself; make them in a method instead"); return false; }
            var (model, self, binding, bindingType, guard, concrete) = (_model, _self, _binding, _bindingType, _guard, _concrete);
            var outs = _outs;
            _outs = new(SymbolEqualityComparer.Default); // written again at each new T(...), its out variables with it
            _self = "$this";
            _concrete = type;
            (_binding, _bindingType, _guard) = (null, null, false);
            try
            {
                return Constructors(type, ctor, w, node);
            }
            finally
            {
                _outs = outs;
                (_model, _self, _binding, _bindingType, _guard, _concrete) = (model, self, binding, bindingType, guard, concrete);
                _constructing.Remove(ctor);
            }
        }

        private bool Constructors(INamedTypeSymbol type, IMethodSymbol ctor, Writer w, SyntaxNode node)
        {
            var (closed, made) = ((INamedTypeSymbol)Closed(type), Closed(ctor));
            return Closing(closed, null, () => ConstructorCode(closed, made, w, node));
        }

        private bool ConstructorCode(INamedTypeSymbol type, IMethodSymbol ctor, Writer w, SyntaxNode node)
        {
            var parameters = ctor.Parameters.Select(p => Name(p.Name)).ToList();
            if (RecordedConstructor(ctor) is { } script)
            {
                // Compiled elsewhere: what its project recorded (see ClientDefaultAttribute).
                if (script.StartsWith("!", StringComparison.Ordinal))
                {
                    Error(node, $"'{type.ToDisplayString()}'s constructor runs code that can't be translated, so the object can't be made in the browser: {script.Substring(1)}");
                    return false;
                }
                w.Line("(" + script + ")(" + string.Join(", ", new[] { "$this", Skips(type) }.Concat(parameters)) + ");");
                return true;
            }
            var syntax = Source(ctor).Select(r => r.GetSyntax(_ct)).FirstOrDefault();
            if (syntax is null && !ctor.IsImplicitlyDeclared && ctor.Parameters.Length > 0 && !type.IsRecord)
            {
                Error(node, $"'{type.ToDisplayString()}' is compiled .NET code whose constructor wasn't recorded (its project doesn't use Blazor.AutoGen, or the constructor is internal): what it does can't be read");
                return false;
            }
            if (syntax is not null) Use(syntax.SyntaxTree);
            // (Its code names its own part's parameters.)
            if (WithCode(ctor) is IMethodSymbol { Parameters: var named } coded && !SymbolEqualityComparer.Default.Equals(coded, ctor.OriginalDefinition) && !named.Select(p => p.Name).SequenceEqual(ctor.Parameters.Select(p => p.Name)))
            {
                Error(node, $"the two parts of '{type.Name}'s partial constructor name their parameters differently; give them the same names");
                return false;
            }

            foreach (var kept in syntax is TypeDeclarationSyntax ? Captured(type) : new List<ISymbol>()) w.Line("$this" + SlotAccess(kept) + " = " + Name(kept.Name) + ";");

            // The constructor it calls first: ': this(...)' (then its own initializers don't run here), or the base's.
            IMethodSymbol? next = null;
            List<string>? nextArgs = null;
            var viaThis = false;
            ArgumentListSyntax? baseArguments = syntax switch
            {
                ConstructorDeclarationSyntax { Initializer: { } init } => init.ArgumentList,
                TypeDeclarationSyntax td => td.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault()?.ArgumentList,
                _ => null,
            };
            if (baseArguments?.Parent is SyntaxNode call)
            {
                var operation = _model.GetOperation(call, _ct)?.DescendantsAndSelf().OfType<IInvocationOperation>().FirstOrDefault();
                next = operation?.TargetMethod ?? _model.GetSymbolInfo(call, _ct).Symbol as IMethodSymbol;
                if (next is null) { Error(call, "the constructor it calls can't be resolved"); return false; }
                nextArgs = operation is null ? baseArguments.Arguments.Select(a => Value(a.Expression)).ToList() : Arguments(operation.Arguments, baseArguments);
                viaThis = call is ConstructorInitializerSyntax ci && ci.IsKind(SyntaxKind.ThisConstructorInitializer);
            }

            // A struct's ': this()' with no parameterless constructor of its own is zeros: then this one runs its
            // initializers, as one without ': this()' does.
            if (viaThis && next!.IsImplicitlyDeclared && type.IsValueType) (viaThis, next, nextArgs) = (false, null, null);

            if (viaThis)
            {
                if (!Nested(type, next!, nextArgs!, w, node)) return false;
            }
            else
            {
                // Recorded for other projects, which don't see its private and internal properties: their defaults, and
                // its internal virtual getters (unless a derived type's constructor, which runs first, defined them).
                if (_recording)
                    foreach (var p in type.GetMembers().OfType<IPropertySymbol>().Where(p => Hidden(p) && p.GetMethod is not null && !Unused(p) && p.DeclaredAccessibility is not (Accessibility.Protected or Accessibility.ProtectedOrInternal)))
                        if (!type.IsValueType && Getter(p))
                        {
                            if (GetterFunction(p, node) is not { } get) return false;
                            w.Line("if (!(" + ObjectName(p) + " in $this)) " + DefineGetter(p, get));
                        }
                        else if (IsData(p) && !p.IsOverride && !p.IsAbstract) w.Line(Self(p) + " ??= " + Default(p.Type, null) + ";");
                // Its own initializers, in declaration order (a record's positional properties are its parameters).
                if (syntax is TypeDeclarationSyntax && type.IsRecord)
                    foreach (var p in ctor.Parameters)
                        if (Positional(type, p) is { } positional)
                            w.Line(Self(positional) + " = " + Name(p.Name) + ";");
                if (_recording) // (and its fields')
                    foreach (var s in OwnSlots(type).Where(s => s.Name is not null)) w.Line("$this" + s.Access + " ??= " + Default(s.Type, null) + ";");
                // (The one that can't be made anywhere, before one that can where T is known.)
                bool Missing(ISymbol m) => Needed(type, m) && (m is IFieldSymbol lost && IsOwnField(lost) && !UnusedField(lost) && Untranslated(lost) || m is IPropertySymbol { IsStatic: false } gone && !Unused(gone) && Hidden(gone) && Untranslated(gone));
                bool Depends(ISymbol m) => Open(type) && (m is IFieldSymbol of ? FieldInitializer(of) : Initializer((IPropertySymbol)m))!.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => type.TypeParameters.Any(t => t.Name == n.Identifier.ValueText));
                if (type.GetMembers().Where(Missing).OrderBy(Depends).FirstOrDefault() is { } missing)
                {
                    Error(node, $"'{type.Name}.{missing.Name}' has an initializer that " + (Depends(missing) ? "depends on the types it's used with" : "can't run in the browser" + (_whyNot.TryGetValue(AsClosed(missing), out var why) ? ": " + why : "")));
                    return false;
                }
                foreach (var member in type.GetMembers())
                {
                    if (IsOwnField(member) && member is IFieldSymbol f && !UnusedField(f) && FieldValue(f) is { } fieldValue) w.Line("$this" + SlotAccess(f) + " = " + fieldValue + ";");
                    if (member is not IPropertySymbol { IsStatic: false } p || Unused(p)) continue;
                    // An auto-property a derived type overrides keeps its value in the derived type's own field: this
                    // initializer sets a field nobody reads. (Recorded for other projects: their derived types say.)
                    var kept = UsesField(p) || KeptApart(p) && _concrete is not null && OverriddenIn(_concrete, p);
                    if (!kept && OverriddenBelow(p)) continue;
                    string? value = null;
                    if (Initializer(p) is { } init && !(Hidden(p) && Untranslated(p)))
                    {
                        Use(init.SyntaxTree);
                        value = InitialValue(p, init);
                    }
                    else if (Recorded(p) is { } recorded) value = recorded;
                    if (value is null) continue;
                    var set = (kept ? "$this" + SlotAccess(p) : Self(p)) + " = " + value + ";";
                    w.Line(_recording && Overridable(p) ? "if (!$skip || !$skip.has(" + Str(SkipKey(p)) + ")) " + set : set);
                }
                if (syntax is null && type.IsRecord)
                    foreach (var p in ctor.Parameters)
                        if (Properties(type).FirstOrDefault(x => x.Name == p.Name) is { } prop)
                            w.Line(Self(prop) + " = " + Name(p.Name) + ";");
                if (IsException(type) && DtoBase(type) is null)
                {
                    // .NET's own exception: its message, and what else its constructor keeps.
                    next ??= type.BaseType?.InstanceConstructors.FirstOrDefault(c => c.Parameters.Length == 0);
                    if (next is null) { Error(node, $"'{type.Name}' has no parameterless base constructor"); return false; }
                    var made = _concrete ?? type;
                    var called = baseArguments?.Parent is SyntaxNode at ? _model.GetOperation(at, _ct)?.DescendantsAndSelf().OfType<IInvocationOperation>().FirstOrDefault() : null;
                    var values = next.Parameters.Select(p => called?.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == p.Ordinal) is { } a ? PassedType(a, null) : null).ToList();
                    var (outer, sets, before) = (_exceptionSets, new List<string>(), _diagnostics.Count);
                    _exceptionSets = sets;
                    var names = (nextArgs ?? new List<string>()).Select((_, i) => "$x" + i).ToList();
                    var message = ExceptionMessage(made, next, names, values, node, 0);
                    _exceptionSets = outer;
                    if (_diagnostics.Count > before) return false;
                    var overridden = Bases(made).Any(b => IsAppCode(b) && b.GetMembers("Message").OfType<IPropertySymbol>().Any(p => p.IsOverride));
                    w.Line("((" + string.Join(", ", names) + ") => Object.assign($this, { " + string.Join(", ", new[] { (overridden ? "$m: " : "message: ") + message }.Concat(sets)) + " }))(" + string.Join(", ", nextArgs ?? new List<string>()) + ");");
                }
                if (DtoBase(type) is { } baseType && (next ?? Implied(baseType, type)) is { } baseCtor
                    && !Nested(baseType, baseCtor, nextArgs ?? ImpliedArguments(baseCtor, node), w, node)) return false;
            }

            // Its body.
            if (syntax is ConstructorDeclarationSyntax body)
            {
                Use(body.SyntaxTree);
                var leaves = body.DescendantNodes(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)).Any(n => n is ReturnStatementSyntax);
                if (leaves) w.Line("$made: {");
                if (body.Body is not null) Statements(body.Body.Statements, w);
                else if (body.ExpressionBody is not null)
                {
                    if (DeclareOuts(Outs(body.ExpressionBody.Expression)) is { Length: > 0 } declares) w.Line(declares);
                    w.Line(StatementOf(Expr(body.ExpressionBody.Expression, statement: true)) + ";");
                }
                if (leaves) w.Line("}");
            }
            return true;
        }

        // A constructor another one calls: in a block of its own, its parameters bound to the arguments.
        private bool Nested(INamedTypeSymbol type, IMethodSymbol ctor, List<string> args, Writer w, SyntaxNode node)
        {
            if (!_constructing.Add(ctor)) { Error(node, $"'{type.Name}'s constructors call each other endlessly"); return false; }
            var (model, outs) = (_model, _outs);
            _outs = new(SymbolEqualityComparer.Default);
            try
            {
                var inner = new Writer(w.Indent + 1);
                if (!Constructors(type, ctor, inner, node)) return false;
                var code = inner.ToString();
                if (code.Length == 0 && args.All(a => IsSimple(a) || IsLiteralCode(a))) return true;
                w.Line("((" + string.Join(", ", ctor.Parameters.Select(p => Name(p.Name))) + ") => {");
                w.Append(code);
                w.Line("})(" + string.Join(", ", args) + ");");
                return true;
            }
            finally
            {
                (_model, _outs) = (model, outs);
                _constructing.Remove(ctor);
            }
        }

        // Whether an auto-property of the object being made (_concrete), or one whose accessors are both code, overrides this one: then this one's
        // initializer sets a field the property no longer reads.
        private static bool OverriddenIn(INamedTypeSymbol type, IPropertySymbol p)
        {
            for (var t = type; t is not null && !SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, p.ContainingType.OriginalDefinition); t = t.BaseType)
                if (t.GetMembers(p.Name).OfType<IPropertySymbol>().Any(q => q.IsOverride)) return true;
            return false;
        }

        private bool OverriddenBelow(IPropertySymbol p)
        {
            var owner = p.ContainingType.OriginalDefinition;
            for (var t = _concrete; t is not null && !SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, owner); t = t.BaseType)
                foreach (var q in t.GetMembers(p.Name).OfType<IPropertySymbol>())
                    for (var o = q.OverriddenProperty; o is not null; o = o.OverriddenProperty)
                        if (SymbolEqualityComparer.Default.Equals(o.OriginalDefinition, p.OriginalDefinition) && (IsAuto(q) || Coded(q))) return true;
            return false;
        }

        // An auto-property: no accessor with a body (one compiled elsewhere can't tell, and counts).
        private bool IsAuto(IPropertySymbol p) =>
            Source(p).Length == 0
                // compiled: computed when its getter was recorded, or its accessors' code ("set:Name")
                ? RecordedScript(p.ContainingType, GetterKey(p)) is null && RecordedScript(p.ContainingType, SetterKey(p)) is null
                : !RunsCode(p, _ct);

        // Its declarations, with a partial property's other part (C# 13: the symbol is the one without bodies).
        private static IEnumerable<PropertyDeclarationSyntax> Declarations(IPropertySymbol p, CancellationToken ct)
        {
            var own = p.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).OfType<PropertyDeclarationSyntax>().ToList();
            if (!own.Any(d => d.Modifiers.Any(SyntaxKind.PartialKeyword))) return own;
            return p.ContainingType.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).OfType<TypeDeclarationSyntax>()
                .SelectMany(t => t.Members.OfType<PropertyDeclarationSyntax>())
                .Where(d => d.Identifier.ValueText == p.Name && d.ExplicitInterfaceSpecifier is null && d.Modifiers.Any(SyntaxKind.PartialKeyword))
                .Concat(own).Distinct();
        }

        // An accessor with a body (or an expression-bodied property) in any of its declarations.
        internal static bool RunsCode(IPropertySymbol p, CancellationToken ct) => Declarations(p, ct).Any(HasBody);

        private static bool HasBody(PropertyDeclarationSyntax d) =>
            d.ExpressionBody is not null || d.AccessorList?.Accessors.Any(a => a.Body is not null || a.ExpressionBody is not null) == true;

        // A get-only property of a type compiled elsewhere whose getter is code its project recorded ("code:Name"): .NET
        // computes it, where JSON and an object made here keep a plain value.
        internal static string ComputedKey(IPropertySymbol p) => "code:" + p.Name;

        // A property .NET reads through a virtual call: abstract, virtual or an override.
        private static bool Dispatched(IPropertySymbol p) => !p.IsStatic && (p.IsVirtual || p.IsOverride || p.IsAbstract);

        // A virtual property, or an override, whose getter is code (in source, or recorded by the project that compiled
        // it, "get:Name"): an object made here has it as a JavaScript getter, so a read through the base type calls it.
        private bool Getter(IPropertySymbol p) =>
            Coded(p) && !p.ContainingType.IsValueType || !p.IsStatic && (p.IsVirtual || p.IsOverride) && !p.IsAbstract && (p.GetMethod is not null || p.SetMethod is null)
            && (Source(p).Length > 0 ? !IsAuto(p) : RecordedScript(p.ContainingType, GetterKey(p)) is not null);

        internal static string GetterKey(IPropertySymbol p) => "get:" + p.Name;

        internal static string SetterKey(IPropertySymbol p) => "set:" + p.Name;

        // A settable property whose accessors run code (a body, or C# 14's 'field'): .NET runs it on every get and set,
        // where a JavaScript object keeps a plain value. Null when there's none.
        private string? AccessorCode(IPropertySymbol p) =>
            p.SetMethod is not null && !p.IsStatic && !IsAuto(p) && !Coded(p)
                ? ClientSources.NewerIn(_compilation, p, _ct) is { } newer ? $"'{p.ContainingType.Name}.{p.Name}' can't be read: {newer}" : $"'{p.ContainingType.Name}.{p.Name}' runs code in its accessors, which .NET runs on every read and write and a JavaScript object's property doesn't; make it an auto-property and do the work in this method"
                : null;

        // A property with a setter of code whose source is here: a class's objects have it as a JavaScript accessor (see
        // DefineGetters), which any read, write or JSON runs; a struct's, which is copied, is read and written by its functions.
        private bool Coded(IPropertySymbol p) =>
            !p.IsStatic && !p.IsIndexer && CanOwn && p.SetMethod is not null && p.GetMethod is not null && Source(p).Length > 0
            && Declarations(p, _ct).Where(HasBody).FirstOrDefault() is { AccessorList: { } list } && (UsesField(p) || list.Accessors.All(a => a.Body is not null || a.ExpressionBody is not null));

        // The setter an object of this type runs for a property: the most derived one, of a type that overrides only the setter too.
        private IMethodSymbol? SetterOn(INamedTypeSymbol type, IPropertySymbol p)
        {
            for (var t = type; t is not null; t = t.BaseType)
                foreach (var x in t.GetMembers(p.Name).OfType<IPropertySymbol>().Where(x => x.SetMethod is not null))
                    for (var o = x; o is not null; o = o.OverriddenProperty)
                        if (SymbolEqualityComparer.Default.Equals(o.OriginalDefinition, p.OriginalDefinition)) return SetterOf(x);
            return SetterOf(p);
        }

        // The setter an object's property runs: its own, or the one it inherits. Null for an auto-property's, whose value no read
        // of a getter of code sees.
        private IMethodSymbol? SetterOf(IPropertySymbol p)
        {
            for (var x = p; x is not null; x = x.OverriddenProperty)
                if (x.SetMethod is { } set) return Coded(x) || Source(x).Length > 0 && Declarations(x, _ct).Any(d => d.AccessorList?.Accessors.Any(a => !a.IsKind(SyntaxKind.GetAccessorDeclaration) && (a.Body ?? (SyntaxNode?)a.ExpressionBody) is not null) == true) ? set : null;
            return null;
        }

        /// <summary>For its assembly to record ("set:Name"): a settable property of a data type whose accessors run code.</summary>
        internal static bool HasAccessorCode(IPropertySymbol p, CancellationToken ct) =>
            p.SetMethod is not null && RunsCode(p, ct);

        private List<IPropertySymbol> Getters(INamedTypeSymbol type) => type.IsValueType ? new List<IPropertySymbol>() : Members(type).Where(Getter).ToList();

        // Object.defineProperty($this, ...) for each getter of the object's type (Getters): false when one can't be
        // translated (reported).
        private bool DefineGetters(INamedTypeSymbol type, Writer w, SyntaxNode node)
        {
            foreach (var p in Getters(type))
            {
                if ((CanOwn && Source(p).Length > 0 ? ObjectGetter(p, node) : GetterFunction(p, node)) is not { } get) return false;
                // A set (an inherited auto setter, a constructor's initializer, JSON) changes nothing a read sees.
                if (CanOwn && Source(p).Length > 0)
                {
                    string? set = null;
                    if (SetterOn(type, p) is { } setter && (set = OwnMethod(setter, node)) is null) return false;
                    // (Only its getter is overridden: a set goes to the base's own value, which base.P reads.)
                    if (set is null && KeptBelow(p) is { } kept) set = "(($o, $v) => { $o" + SlotAccess(kept) + " = " + (IsStructDto(kept.Type) ? Copy(kept.Type, "$v") : "$v") + "; })";
                    // (Of the object it's read on, which a copy of this one may be.)
                    w.Line("Object.defineProperty($this, " + ObjectName(p) + ", { get() { return (" + get + ")(this); }, set(" + (set is null ? "" : "$v") + ") {" + (set is null ? "" : " " + set + "(this, $v); ") + "}, enumerable: true, configurable: true });");
                }
                else w.Line(DefineGetter(p, get));
            }
            return true;
        }

        // The auto-property whose setter a property that overrides only the getter inherits, where base.P reads its value.
        private IPropertySymbol? KeptBelow(IPropertySymbol p)
        {
            for (var o = p; o is not null; o = o.OverriddenProperty)
                if (o.SetMethod is not null) return KeptApart(o) ? o : null;
            return null;
        }

        // The getter of a property of code as a function of the object.
        private string? ObjectGetter(IPropertySymbol p, SyntaxNode node) => p.GetMethod is { } get ? OwnMethod(get, node) : null;

        private static string DefineGetter(IPropertySymbol p, string get) =>
            "Object.defineProperty($this, " + ObjectName(p) + ", { get: " + get + ", set: () => {}, enumerable: true, configurable: true });";

        // A getter as a JavaScript function of $this, which is in scope: () => value.
        private string? GetterFunction(IPropertySymbol p, SyntaxNode node)
        {
            if (Source(p).Length == 0)
            {
                var script = RecordedScript(p.ContainingType, GetterKey(p))!;
                if (!script.StartsWith("!", StringComparison.Ordinal)) return "() => (" + script + ")($this)";
                Error(node, $"'{p.ContainingType.ToDisplayString()}.{p.Name}' is computed by code that can't be translated: {script.Substring(1)}");
                return null;
            }
            // Money.Negated => new Money(-V): the object it makes has the getter too, which makes one...
            if (!_getting.Add(p.OriginalDefinition))
            {
                Error(node, $"'{p.ContainingType.Name}.{p.Name}' needs its own code again: it reads itself, or makes an object that has it too, which isn't supported here; make it a method");
                return null;
            }
            var outs = _outs;
            _outs = new(SymbolEqualityComparer.Default);
            try { return p.ContainingType.IsGenericType ? Closing((INamedTypeSymbol)Closed(p.ContainingType), null, () => SourceGetter(p, node)) : SourceGetter(p, node); }
            finally { _getting.Remove(p.OriginalDefinition); _outs = outs; }
        }

        private readonly HashSet<ISymbol> _getting = new(SymbolEqualityComparer.Default);

        private string? SourceGetter(IPropertySymbol p, SyntaxNode node)
        {
            // (a partial property's code is in its implementing part)
            var declaration = Declarations(p, _ct).OrderBy(d => HasBody(d) ? 0 : 1).FirstOrDefault();
            var get = declaration?.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
            var expression = declaration?.ExpressionBody?.Expression ?? get?.ExpressionBody?.Expression;
            var block = get?.Body;
            // { get; set => field = value + 1; }: the field itself.
            if (get is not null && expression is null && block is null && UsesField(p)) return "() => $this" + SlotAccess(p);
            if (declaration is null || expression is null && block is null)
            {
                Error(node, $"'{p.ContainingType.Name}.{p.Name}' has no getter to translate");
                return null;
            }
            var (model, self, binding, bindingType, guard, concrete) = (_model, _self, _binding, _bindingType, _guard, _concrete);
            _self = "$this";
            (_binding, _bindingType, _guard) = (null, null, false);
            try
            {
                Use(declaration.SyntaxTree);
                if (expression is not null)
                {
                    var declares = DeclareOuts(Outs(expression)); // (Rank switch { var r => ... }, int.TryParse(S, out var n))
                    var value = Value(expression);
                    return declares.Length == 0 ? "() => " + Wrap(value) : "() => { " + declares + " return " + value + "; }";
                }
                var body = new Writer(0);
                body.Line("{");
                body.Indent++;
                if (Yields(block) && p.GetMethod is { } getter) Iterator(getter, block!, body);
                else Statements(block!.Statements, body);
                body.Indent--;
                body.Line("}");
                return "() => " + body.ToString().TrimEnd('\n');
            }
            finally
            {
                (_model, _self, _binding, _bindingType, _guard, _concrete) = (model, self, binding, bindingType, guard, concrete);
            }
        }

        /// <summary>
        /// A data type's virtual computed property (or override), as a JavaScript function ($this) => value, for its
        /// assembly to record (ClientDefaultAttribute); "!" and why when it can't be translated; null when it isn't one.
        /// </summary>
        public static string? RecordedGetterScript(IPropertySymbol p, Compilation compilation, CancellationToken ct)
        {
            var t = new JsTranslator(compilation, ct) { _recording = true, _forEachT = Open(p.ContainingType) };
            if (p.IsStatic || !(p.IsVirtual || p.IsOverride) || p.IsAbstract || t.IsAuto(p)) return null;
            var node = p.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).First();
            t.Use(node.SyntaxTree);
            string? get;
            try { get = t.GetterFunction(p, node); }
            catch (InsufficientExecutionStackException) { return "!" + TooDeep; }
            if (get is null || t._diagnostics.Count > 0)
                return "!" + (t._diagnostics.FirstOrDefault()?.Arguments.ElementAtOrDefault(1) ?? "it can't be translated");
            return JsMinifier.Minify("($this) => (" + get + ")()");
        }

        // A property in $skip: by its declaring type, as an override's own initializer must still run.
        private static string SkipKey(IPropertySymbol p) => MetadataName(p.ContainingType) + "." + p.Name;

        // What .NET does with a data type's properties that one JavaScript property per name can't: an override with
        // code over an auto-property (.NET runs the code wherever the property is read, the base's constructor too), or
        // a property that hides another ('new': two values of one name). Null when there's none.
        private string? Layout(INamedTypeSymbol type)
        {
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                if (Unrecorded(t))
                    return $"'{t.ToDisplayString()}' is compiled in '{t.ContainingAssembly.Name}', whose project doesn't record its data types (<BlazorAutoGenRecordClientData> or <BlazorAutoGenEnabled> is false): its initializers, constructors and getters aren't known here";
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                if (IsAppCode(t) && Unrun(t) is { } unrun) return unrun;
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                foreach (var p in t.GetMembers().OfType<IPropertySymbol>().Where(p => !p.IsStatic && !p.IsIndexer && p.Name != "EqualityContract" && p.ExplicitInterfaceImplementations.Length == 0))
                {
                    // (Over an abstract property, or a computed one, the code is the only value: fine. One compiled
                    // elsewhere doesn't show whether it's an auto-property, and is taken as computed.)
                    // (An override with code over an auto-property is a getter whose setter keeps nothing: in .NET the
                    // setter sets the base's field, which no read sees.)
                    // A getter is defined on the object (Getters); a setter of code can't go with it.
                    if (Dispatched(p) && !IsAuto(p) && p.SetMethod is not null && !Coded(p) && !(CanOwn && p.GetMethod is null && p.OverriddenProperty is { } gets && Getter(gets) && Source(gets).Length > 0))
                        return $"'{t.Name}.{p.Name}' is virtual with a setter of code, which .NET runs wherever it's set";
                    if (p.GetMethod is null && p.OverriddenProperty is { } read && Getter(read)) continue; // (only the setter's)
                    if (AccessorCode(p) is { } code) return code;
                    // An initializer its project couldn't translate: .NET runs it when the object is made, or read from
                    // JSON that lacks the property.
                    if (Source(p).Length == 0 && RecordedScript(t, p.Name) is { } recorded && recorded.StartsWith("!", StringComparison.Ordinal))
                        return $"'{t.Name}.{p.Name}' is compiled in '{t.ContainingAssembly.Name}', and {recorded.Substring(1)} ";
                    if (p.IsOverride)
                    {
                        if (p.OverriddenProperty is { } overridden && JsonName(overridden) != JsonName(p))
                            return $"'{t.Name}.{p.Name}' is \"{JsonName(p)}\" in JSON and the property it overrides \"{JsonName(overridden)}\": one value under two names, which a JavaScript object doesn't have; give both the same [JsonPropertyName]";
                        continue;
                    }
                    for (var b = t.BaseType; b is not null && b.SpecialType != SpecialType.System_Object; b = b.BaseType)
                        if (b.GetMembers(p.Name).OfType<IPropertySymbol>().FirstOrDefault(x => !x.IsStatic) is { } hidden
                            && !Hidden(p) && !Hidden(hidden)) // (a private one has a name of its own, see ObjectName)
                            return $"'{t.Name}.{p.Name}' hides '{hidden.ContainingType.Name}.{p.Name}' ('new'): .NET keeps two values, and a JavaScript object has one property of a name";
                }
            // A property is the JavaScript property of its JSON name: two of one name ('URL' and 'Url', or a
            // [JsonPropertyName] taken twice) would share one value, and "__proto__" sets the object's prototype.
            // (Names are compared ignoring case: .NET's web JSON and the browser's reading match them so.)
            if (IsException(type)) return null; // (JSON has none of theirs)
            var names = new Dictionary<string, IPropertySymbol>(StringComparer.OrdinalIgnoreCase);
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                foreach (var p in t.GetMembers().OfType<IPropertySymbol>().Where(p => !p.IsStatic && !p.IsIndexer && !p.IsOverride && p.DeclaredAccessibility == Accessibility.Public))
                {
                    var name = JsonName(p);
                    if (name == "__proto__")
                        return $"'{t.Name}.{p.Name}' is named \"__proto__\" in JSON, which in JavaScript is the object's prototype, not a property; name it otherwise ([JsonPropertyName])";
                    if (names.TryGetValue(name, out var other) && !SymbolEqualityComparer.Default.Equals(other, p))
                        return $"'{other.ContainingType.Name}.{other.Name}' and '{t.Name}.{p.Name}' are both \"{name}\" in JSON (names match ignoring case), and a JavaScript object has one property of a name; rename one ([JsonPropertyName])";
                    names[name] = p;
                }
            return null;
        }

        private static bool Overridable(IPropertySymbol p) => (p.IsVirtual || p.IsAbstract || p.IsOverride) && !p.IsSealed && !p.ContainingType.IsSealed;

        // The JSON names of a recorded constructor's properties (its type's and its bases') that the object being made
        // overrides, which the script must not initialize ($skip); inside a recorded script, its own $skip too.
        private string Skips(INamedTypeSymbol type)
        {
            var names = new List<string>();
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                foreach (var p in t.GetMembers().OfType<IPropertySymbol>())
                    if (!p.IsStatic && OverriddenBelow(p)) names.Add(Str(SkipKey(p)));
            if (names.Count == 0) return _recording ? "$skip" : "0";
            return "new Set([" + string.Join(", ", names) + (_recording ? ", ...($skip || [])" : "") + "])";
        }

        // $this.prop, for a constructor's statements.
        private static string Self(IPropertySymbol p) => "$this" + Access(p);

        // What a type compiled elsewhere recorded for this constructor (see ClientDefaultAttribute): a function
        // ($this, ...parameters) => { ... }, or "!" and why it can't be translated; null when nothing was recorded.
        private string? RecordedConstructor(IMethodSymbol ctor) =>
            Source(ctor).Length > 0 || ctor.IsImplicitlyDeclared && SymbolEqualityComparer.Default.Equals(ctor.ContainingAssembly, _compilation.Assembly) ? null : RecordedScript(ctor.ContainingType, ConstructorKey(ctor));

        // (A generic type's constructor by its own parameter types: .ctor(T), whatever T is where it's used.)
        internal static string ConstructorKey(IMethodSymbol ctor) => ".ctor(" + string.Join(",", ctor.OriginalDefinition.Parameters.Select(p => ClrTypeName(p.Type))) + ")";

        private string Anonymous(AnonymousObjectCreationExpressionSyntax ao)
        {
            // Its members are JavaScript properties of their camelCase names: two of one name (X and x, URL and Url)
            // would be one, and __proto__ is the object's prototype.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return "{ " + string.Join(", ", ao.Initializers.Select(i =>
            {
                var name = i.NameEquals?.Name.Identifier.ValueText ?? (_model.GetDeclaredSymbol(i, _ct) as IPropertySymbol)?.Name ?? "value";
                var key = Camel(name);
                if (key == "__proto__" || !seen.Add(key))
                    return Error(i, $"'{name}' is \"{key}\" in JavaScript, which is another member's name or the object's prototype; rename it");
                return Key(key) + ": " + Value(i.Expression);
            })) + " }";
        }

        // An initializer in a generic method that sets a property of an interface, which the type here implements explicitly.
        private string? HiddenSet(INamedTypeSymbol type, InitializerExpressionSyntax? initializer) =>
            initializer?.Expressions.OfType<AssignmentExpressionSyntax>().FirstOrDefault(x => _model.GetSymbolInfo(x.Left, _ct).Symbol is IPropertySymbol { ContainingType.TypeKind: TypeKind.Interface } asked
                && Implementation(type, (IPropertySymbol)AsClosed(asked)) is not IPropertySymbol { ExplicitInterfaceImplementations.IsEmpty: true, ContainingType.TypeKind: not TypeKind.Interface }) is { } wrong
                ? Error(wrong, $"'{type.Name}' implements '{wrong.Left}' explicitly, or leaves it to the interface, which an initializer here can't set") : null;

        private string With(WithExpressionSyntax we)
        {
            if (_model.GetTypeInfo(we, _ct).Type is ITypeParameterSymbol generic && Closed(generic) is INamedTypeSymbol whose && HiddenSet(whose, we.Initializer) is { } hidden) return hidden;
            var type = _model.GetTypeInfo(we, _ct).Type is var made && made is ITypeParameterSymbol ? Closed(made) : made;
            // (Its copy has the getters too, which read the object they're called on: see DefineGetters.)
            var computed = type is INamedTypeSymbol withType && (Getters(withType).Count > 0 || Below(withType, d => Getters(d).Count > 0));
            if (computed && (type is INamedTypeSymbol t0 && Getters(t0).Concat(_derived.TryGetValue(t0, out var below) ? below.SelectMany(Getters) : Enumerable.Empty<IPropertySymbol>()).FirstOrDefault(g => Source(g).Length == 0) is { } far))
                return Error(we, $"'with' on '{type.Name}', whose '{far.Name}' {Elsewhere} and computed by a virtual getter, isn't supported; make the object with 'new'");
            computed |= type is INamedTypeSymbol { IsValueType: false } kept0 && (Keeps(kept0) || Below(kept0, d => Keeps(d)));
            // The structs it holds are copied too, as .NET copies their fields.
            var source = Expr(we.Expression);
            if (Underlying(type) is INamedTypeSymbol copied && (Members(copied).Any(p => IsData(p) && IsStructDto(p.Type)) || Slots(copied).Any(s => IsStructDto(s.Type)))) source = Copy(copied, source, computed);
            if (type is { IsReferenceType: true }) source = "$self(" + source + ")"; // null with { ... } throws
            if (IsTuple(type))
            {
                var changed = new List<string>();
                foreach (var x in we.Initializer.Expressions)
                    if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax item } set && Elements(type!).FirstOrDefault(f => f.Name == item.Identifier.ValueText || ItemName(f) == item.Identifier.ValueText) is { } element)
                        changed.Add(ItemName(element) + ": " + DataValue(element.Type, set.Right));
                    else return Error(x, "only 'Element = value' is supported in 'with'");
                return "{ ..." + Wrap(source) + ", " + string.Join(", ", changed) + " }";
            }
            // (A struct's setters of code run on the copy, in the order written.)
            if (type is INamedTypeSymbol { IsValueType: true } struck && Members(struck).Any(Coded))
            {
                if (we.Initializer.DescendantNodes().Any(n => n is AwaitExpressionSyntax)) return Error(we, "await a value before the 'with'");
                var puts = new List<string>();
                foreach (var x in we.Initializer.Expressions)
                    if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax put } to && Members(struck).FirstOrDefault(p => p.Name == put.Identifier.ValueText) is { } owned)
                        puts.Add((Coded(owned) ? OwnAccessors(owned, "$o", x) : "$o" + Access(owned)) + " = " + DataValue(owned.Type, to.Right) + ";");
                    else if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax slot } into && _model.GetSymbolInfo(slot, _ct).Symbol is IFieldSymbol kept && IsOwnField(kept))
                        puts.Add("$o" + SlotAccess(kept) + " = " + DataValue(kept.Type, into.Right) + ";");
                    else Error(x, "only 'Property = value' is supported in 'with'");
                return "(($o) => { " + string.Join(" ", puts) + " return $o; })({ ..." + Wrap(source) + " })";
            }
            var parts = new List<string> { "..." + Wrap(source) };
            foreach (var x in we.Initializer.Expressions)
            {
                if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax name } a && type is INamedTypeSymbol t
                    && Members(t).FirstOrDefault(p => p.Name == name.Identifier.ValueText) is { } prop)
                    parts.Add(PropertyKey(prop) + ": " + DataValue(prop.Type, a.Right));
                else if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax fieldName } fa && _model.GetSymbolInfo(fieldName, _ct).Symbol is IFieldSymbol set && IsOwnField(set))
                    parts.Add(SlotAccess(set) + ": " + DataValue(set.Type, fa.Right));
                else Error(x, "only 'Property = value' is supported in 'with'");
            }
            return computed ? "Object.assign($clone(" + source + "), { " + string.Join(", ", parts.Skip(1)) + " })" : "{ " + string.Join(", ", parts) + " }";
        }

        // { { 1, 2 }, { 3, 4 } } of a T[,]: its sizes, and its items in a row.
        private string Grid(InitializerExpressionSyntax init, IArrayTypeSymbol type)
        {
            var sizes = new List<int>();
            for (ExpressionSyntax? x = init; x is InitializerExpressionSyntax level && sizes.Count < type.Rank; x = level.Expressions.FirstOrDefault()) sizes.Add(level.Expressions.Count);
            while (sizes.Count < type.Rank) sizes.Add(0);
            IEnumerable<ExpressionSyntax> Items(ExpressionSyntax x, int depth) => depth == 0 ? new[] { x } : ((InitializerExpressionSyntax)x).Expressions.SelectMany(y => Items(y, depth - 1));
            return "new $Grid([" + string.Join(", ", sizes) + "], [" + string.Join(", ", Items(init, type.Rank).Select(x => Value(x))) + "])";
        }

        // An array's size, or an index of a T[,]: a number, also when it's a long (stream.Length), which is a BigInt here.
        private string Size(ExpressionSyntax e) => IsWide(_model.GetTypeInfo(e, _ct).Type) ? "Number(" + Expr(e) + ")" : Expr(e);

        private string NewArray(ArrayCreationExpressionSyntax ac)
        {
            if (_model.GetTypeInfo(ac, _ct).Type is IArrayTypeSymbol { Rank: > 1 } grid)
                return ac.Initializer is { } rows ? Grid(rows, grid) : "$newGrid(() => (" + Default(grid.ElementType, ac) + "), " + string.Join(", ", ac.Type.RankSpecifiers[0].Sizes.Select(Size)) + ")";
            if (ac.Initializer is not null) return "[" + string.Join(", ", ac.Initializer.Expressions.Select(x => Value(x))) + "]";
            var ranks = ac.Type.RankSpecifiers;
            // (new int[n][]: n arrays, null until they're set.)
            if (ranks[0].Sizes.Count != 1 || ranks.Any(r => r.Rank != 1)) return Error(ac, "only one-dimensional arrays, and arrays of arrays, are supported");
            var element = (_model.GetTypeInfo(ac, _ct).Type as IArrayTypeSymbol)?.ElementType;
            var value = Default(element, ac);
            // A function, so a struct's default (an object) is made for each element, as each .NET element is its own copy.
            // A negative size throws, as new T[-1] does.
            return "$newArray(" + Size(ranks[0].Sizes[0]) + ", () => (" + value + "))";
        }

        // The method a type says makes it of its items ([CollectionBuilder]): given them as an array, as a span is here. said: whether it says one.
        private IMethodSymbol? Maker(ITypeSymbol? target, out bool said)
        {
            var builder = CanOwn && target is INamedTypeSymbol built && IsAppCode(built) ? built.OriginalDefinition.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "System.Runtime.CompilerServices.CollectionBuilderAttribute") : null;
            said = builder is not null;
            var makes = builder is { ConstructorArguments.Length: 2 } && builder.ConstructorArguments[0].Value is INamedTypeSymbol by && builder.ConstructorArguments[1].Value is string method ? by.GetMembers(method).OfType<IMethodSymbol>()
                .FirstOrDefault(m => m.Parameters.Length == 1 && m.Parameters[0].Type.OriginalDefinition.ToDisplayString() == "System.ReadOnlySpan<T>" && m.TypeParameters.Length == ((INamedTypeSymbol)target!).TypeArguments.Length) : null;
            return makes is { IsGenericMethod: true } ? makes.Construct(((INamedTypeSymbol)Closed(target!)).TypeArguments.ToArray()) : makes;
        }

        private ITypeSymbol? ItemOf(ITypeSymbol type) => Closed(type).AllInterfaces.FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0];

        private string Collection(CollectionExpressionSyntax ce, ITypeSymbol? target)
        {
            if (IsNullable(target)) target = Underlying(target);
            if (target is INamedTypeSymbol hash && hash.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.HashSet<T>")
            {
                var held = ((INamedTypeSymbol)Closed(hash)).TypeArguments[0];
                if (ByValue(held) is { } unlike) return Error(ce, unlike);
                var made = "new $Hash(" + (EqualityKey(held) ?? "false") + ", 1, undefined)";
                return ce.Elements.Count == 0 ? made : "$setFill(" + made + ", (" + Collection(ce, _compilation.CreateArrayTypeSymbol(hash.TypeArguments[0])) + "), \"collection\")";
            }
            if (IsDeque(target) && ce.Elements.Count == 0) return "new $Deque(" + (target!.Name == "Stack" ? "true" : "false") + ")";
            if (target is INamedTypeSymbol pairs && ce.Elements.Count == 0 && pairs.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.Dictionary<TKey, TValue>")
            {
                var by = ((INamedTypeSymbol)Closed(pairs)).TypeArguments[0];
                if ((ByValue(by) ?? KeyEnum(by)) is { } unlike) return Error(ce, unlike);
                return "new $Hash(" + (EqualityKey(by) ?? "false") + ", 0, " + (KeyText(by) ?? "undefined") + ")";
            }
            var makes = Maker(target, out var said);
            if (makes is null && !said && CanOwn && target is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } adds && IsAppCode(adds) && IsDto(adds))
                return Added(ce, adds, ce.Elements.Select(x => x is SpreadElementSyntax s ? (Item: (string?)null, Spread: (SpreadElementSyntax?)s)
                    : (Item: Converted(Value(((ExpressionElementSyntax)x).Expression), _model.GetTypeInfo(((ExpressionElementSyntax)x).Expression, _ct).ConvertedType, ItemOf(adds)), Spread: null)).ToList());
            // (A span is an array here: [1, 2] given to a span parameter, as C# 14 does for a.SequenceEqual([1, 2]).)
            if (makes is null && target is not null && !IsListLike(target) && !(target is INamedTypeSymbol n && n.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IEnumerable<T>" or "System.Collections.Generic.ICollection<T>" or "System.Collections.Generic.IReadOnlyCollection<T>" or "System.ReadOnlySpan<T>" or "System.Span<T>"))
                return Error(ce, $"collection expressions work for arrays, lists, sets, observable and immutable collections, your own collections and an empty Dictionary, not for '{target.ToDisplayString()}'; use new()");
            // Each item converted to the element type, as C# converts it (a char to its code, an int to a float).
            var element = makes is not null ? ((INamedTypeSymbol)makes.Parameters[0].Type).TypeArguments[0] : ElementType(target);
            // When its spreads all have a count and the last is among its first three elements, C# evaluates everything up to
            // that one, then copies: [.. l, F(), .. l] has what F added to l twice. So when code runs between two spreads, they
            // are a function's arguments, which copies them. Else C# adds one after the other, with List.AddRange.
            var elements = ce.Elements.ToList();
            var (first, last) = (elements.FindIndex(x => x is SpreadElementSyntax), elements.FindLastIndex(x => x is SpreadElementSyntax));
            var counted = last < 3 && !elements.OfType<SpreadElementSyntax>().Any(x =>
                _model.GetTypeInfo(x.Expression, _ct).Type?.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);
            string Item(ExpressionSyntax e) => Converted(Value(e), _model.GetTypeInfo(e, _ct).ConvertedType, element); // (as Expr left it)
            string? NullParameter(SpreadElementSyntax se)
            {
                var type = _model.GetTypeInfo(se.Expression, _ct).Type;
                if (ce.Elements.Count == 1) return LoneSpreadNull(type, target);
                return !counted && SameItems(type, target) ? "collection" : null;
            }
            string Element(CollectionElementSyntax x) => x switch
            {
                ExpressionElementSyntax ee => Item(ee.Expression),
                SpreadElementSyntax se => "..." + Spread(se, Expr(se.Expression), element, NullParameter(se)),
                _ => Error(x, "unsupported element"),
            };
            string array;
            if (counted && first < last && elements.Skip(first + 1).Take(last - first).Any(x => MayRunCode(x is SpreadElementSyntax s ? s.Expression : ((ExpressionElementSyntax)x).Expression)))
            {
                var held = elements.Take(last + 1).ToList();
                array = "[...((" + string.Join(", ", held.Select((_, i) => "$i" + i)) + ") => ["
                        + string.Join(", ", held.Select((x, i) => x is SpreadElementSyntax s ? "..." + Spread(s, "$i" + i, element, null) : "$i" + i)) + "])("
                        + string.Join(", ", held.Select(x => x is SpreadElementSyntax s ? Expr(s.Expression) : Item(((ExpressionElementSyntax)x).Expression))) + ")"
                        + string.Concat(elements.Skip(last + 1).Select(x => ", " + Element(x))) + "]";
            }
            else array = "[" + string.Join(", ", elements.Select(Element)) + "]";
            if (makes is not null) return OwnMethod(makes, ce) is { } maker ? maker + "(" + array + ")" : "undefined";
            // For List<T>, IList<T> and ICollection<T> C# makes a List<T>, which has a version (see $versioned).
            return target is INamedTypeSymbol t && t.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.List<T>"
                       or "System.Collections.Generic.IList<T>" or "System.Collections.Generic.ICollection<T>"
                ? "$newList(" + array + ")" : array;
        }

        // [a, .. b] for a type with an Add: one made without arguments, then given each.
        private string Added(SyntaxNode ce, INamedTypeSymbol type, List<(string? Item, SpreadElementSyntax? Spread)> items)
        {
            if (type.IsAbstract || type.InstanceConstructors.FirstOrDefault(c => c.Parameters.All(p => p.IsOptional || p.IsParams)) is not { } ctor || ctor.Parameters.Length > 0) return Error(ce, $"'{type.Name}' needs a constructor without parameters");
            var made = type.IsValueType && ctor.IsImplicitlyDeclared ? Default(type, ce) : Construct(type, ctor, Array.Empty<string>(), ce);
            if (items.Count == 0) return made;
            var element = ItemOf(type);
            var all = Bases(type).SelectMany(b => b.GetMembers("Add").OfType<IMethodSymbol>()).Where(m => !m.IsStatic && !m.IsOverride && m.Parameters.Length == 1 && !m.IsGenericMethod && m.Parameters[0].RefKind == RefKind.None && m.DeclaredAccessibility == Accessibility.Public).ToList();
            if (element is null || (all.FirstOrDefault(m => SymbolEqualityComparer.Default.Equals(Closed(m.Parameters[0].Type), element)) ?? (all.Count == 1 ? all[0] : null)) is not { } add) return Error(ce, $"'{type.Name}' has no Add for its items; call it after making the object");
            if (ce.DescendantNodes().Any(n => n is AwaitExpressionSyntax)) return Error(ce, "await a value before the collection");
            string Add(string value) => (OwnCall(add, "$o", new List<string> { Converted(value, element, add.Parameters[0].Type) }, ce) ?? Error(ce, "this Add can't be called here")) + ";";
            var parts = items.Select(x => x.Spread is { } s ? "for (const $i of " + Spread(s, Expr(s.Expression), element, null) + ") " + Add("$i") : Add(x.Item!));
            return "(($o) => { " + string.Join(" ", parts) + " return $o; })(" + made + ")";
        }

        private static bool SameItems(ITypeSymbol? source, ITypeSymbol? target) =>
            (source?.SpecialType == SpecialType.System_String ? "char" : ElementType(source)?.ToDisplayString()) is { } item && item == ElementType(target)?.ToDisplayString();

        // The parameter the ArgumentNullException of a collection expression that is one spread of null names, as C#
        // lowers it (Enumerable.ToArray/ToList(source), new List<T>(collection)); null where it throws
        // NullReferenceException (a List<T>'s own ToArray, a copy that reads Count).
        private static string? LoneSpreadNull(ITypeSymbol? source, ITypeSymbol? target)
        {
            static string? Definition(ITypeSymbol? t) => t is INamedTypeSymbol n ? n.OriginalDefinition.ToDisplayString() : null;
            // (Items converted to another element type go through another lowering, which reads the source: NRE.)
            if (!SameItems(source, target)) return null;
            var to = target is IArrayTypeSymbol ? "array" : Definition(target);
            var from = Definition(source);
            if (from == "System.Collections.Generic.List<T>") return to == from ? "source" : null;
            if (to is "array" or "System.Collections.Generic.List<T>") return "source";
            if (from == "System.Collections.Generic.IEnumerable<T>") return "collection";
            return to is "System.Collections.Generic.IList<T>" or "System.Collections.Generic.ICollection<T>" ? null : "source";
        }

        private string Spread(SpreadElementSyntax se, string operand, ITypeSymbol? element, string? nullParameter)
        {
            var type = _model.GetTypeInfo(se.Expression, _ct).Type;
            if (type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } many && IsAppCode(many) && IsDto(many) && !many.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_Collections_IEnumerable)
                && !Bases(many).Any(b => b.GetMembers("GetEnumerator").Length > 0)) return Error(se, "an extension GetEnumerator isn't supported in a spread; add its items with foreach");
            operand = Sequenced(type, operand, se.Expression);
            var items = Wrap(Items(type, nullParameter is null ? operand : "$notNull(" + operand + ", " + Str(nullParameter) + ")"));
            var from = IsString(type) ? _model.Compilation.GetSpecialType(SpecialType.System_Char) : ElementType(type);
            var each = Converted("$v", from, element);
            return each == "$v" ? items : "[..." + items + "].map($v => " + each + ")";
        }

        // A value of one type used as another, as C# converts it implicitly: a char as its UTF-16 code, a number as a
        // float rounded to one; other implicit conversions (int to long or double, to a nullable, to a base) change nothing.
        private string Converted(string code, ITypeSymbol? from, ITypeSymbol? to)
        {
            if (from is null || to is null) return code;
            if (Held(from, to)) return Box(code, from);
            // (A struct seen as an interface of the app's is boxed: a copy, which says its type.)
            if (to is INamedTypeSymbol { TypeKind: TypeKind.Interface } seen && IsAppCode(seen) && from.IsValueType && Underlying(from) is INamedTypeSymbol boxed && IsDto(boxed))
            {
                NoteMade(boxed);
                return "$as(" + Str(Tag(boxed)) + ", " + Copy(from, code) + ")";
            }
            if (to is INamedTypeSymbol { TypeKind: TypeKind.Interface } through && !IsAppCode(through) && StructSequence(from) is not null) return Sequenced(from, code, _model.SyntaxTree.GetRoot(_ct));
            if (IsTuple(from) && IsTuple(to))
            {
                var parts = Elements(from).Zip(Elements(to), (a, b) => (Name: ItemName(a), Was: "$s." + ItemName(a), From: a.Type, To: b.Type))
                    .Select(x => (x.Name, x.Was, Now: _compilation.ClassifyConversion(x.From, x.To) is { IsUserDefined: true, MethodSymbol: { } own } ? OwnConversion(own, x.Was, x.From, x.To, _model.SyntaxTree.GetRoot(_ct)) : Converted(x.Was, x.From, x.To)))
                    .Where(x => x.Now != x.Was).ToList();
                return parts.Count == 0 ? code : "(($s) => $s == null ? $s : { ...$s, " + string.Join(", ", parts.Select(x => x.Name + ": " + x.Now)) + " })(" + code + ")";
            }
            if (WideConversion(code, from, to) is { } wide) return wide;
            if (TimeOf(from) == Time.DateTime && TimeOf(to) == Time.Offset) return IsNullable(from) ? "(($a) => $a == null ? $a : $doOf($a))(" + code + ")" : "$doOf(" + code + ")";
            if (IsChar(from) && !IsChar(to) && IsNumeric(to))
                return IsNullable(from) ? "$code(" + code + ")" : Wrap(code) + ".charCodeAt(0)";
            if (IsFloat(to) && !IsFloat(from) && IsNumeric(from))
                return (IsNullable(from) ? "$fround(" : "Math.fround(") + code + ")";
            return code;
        }

        private string Lambda(AnonymousFunctionExpressionSyntax lambda)
        {
            if (_model.GetSymbolInfo(lambda, _ct).Symbol is not IMethodSymbol fn) return Error(lambda, "the lambda can't be resolved");
            Again(lambda);
            var parameters = lambda switch
            {
                SimpleLambdaExpressionSyntax => Parameters(fn.Parameters, null),
                ParenthesizedLambdaExpressionSyntax p => Parameters(fn.Parameters, p.ParameterList),
                AnonymousMethodExpressionSyntax { ParameterList: { } list } => Parameters(fn.Parameters, list),
                _ => "",
            };
            var head = Head(fn) + "(" + parameters + ") => ";
            var outer = _tracked;
            _tracked = IsTracked(fn);
            try { return _tracked ? head + TrackedStart + " " + LambdaBody(lambda, fn).Trim() + " " + TrackedEnd : head + LambdaBody(lambda, fn); }
            finally { _tracked = outer; }
        }

        // (An async lambda's: statements.)
        private string LambdaBody(AnonymousFunctionExpressionSyntax lambda, IMethodSymbol fn)
        {
            if (lambda.ExpressionBody is { } body)
            {
                var outs = DeclareOuts(Outs(body));
                var keeps = fn.ReturnsVoid || fn.IsAsync && fn.ReturnType is INamedTypeSymbol { TypeArguments.Length: 0 };
                var code = keeps ? Expr(body, statement: true) : Value(body);
                if (_tracked) return outs + " " + (keeps ? StatementOf(code) : Returns() + code) + ";";
                if (outs.Length > 0) return "{ " + outs + " " + (keeps ? StatementOf(code) : "return " + code) + "; }";
                return code.StartsWith("{", StringComparison.Ordinal) ? "(" + code + ")" : code;
            }
            var w = new Writer(0);
            if (!_tracked) w.Line("{");
            w.Indent++;
            Statements(lambda.Block!.Statements, w);
            w.Indent--;
            if (!_tracked) w.Line("}");
            return w.ToString().TrimEnd('\n').Replace("\n", "\n" + new string(' ', 4));
        }

        // ---------------------------------------------------------------- templates and builtins

        // Replaces {this} and {0}, {1}... A receiver reached through ?. becomes "x?." where the template reads a member of it.
        // A call's template, its receiver and arguments evaluated first, as C# does: s.Contains(F()) runs F before it
        // throws for a null s, where JavaScript's s.includes(F()) reads s.includes first. (When the arguments are names
        // or literals, nothing runs between.)
        private string CallTemplate(string template, string? self, List<string> args, SyntaxNode node)
        {
            bool Plain(string code) => IsSimple(code) || IsLiteralCode(code);
            // An app's own template may write a placeholder twice, "{0} + {0}": what it stands for still runs once.
            var twice = !template.Contains("await ") && Placeholder.Matches(template).Cast<Match>().GroupBy(m => m.Groups[1].Value).Any(g => g.Count() > 1
                && (g.Key == "this" ? self is not null && !Plain(self) : int.TryParse(g.Key, out var i) && i < args.Count && !Plain(args[i])));
            var bound = self is { Length: > 0 } && self[0] == Binding;
            if (!twice && (self is null || bound || !template.Contains("{this}") || args.All(Plain))) return Substitute(template, self, args, node);
            var names = args.Select((_, i) => "$a" + i).ToList();
            var holds = self is not null && !bound;
            var body = Substitute(template, holds ? "$t" : self, names, node);
            return "((" + string.Join(", ", (holds ? new[] { "$t" } : Array.Empty<string>()).Concat(names)) + ") => " + body + ")(" + string.Join(", ", (holds ? new[] { self! } : Array.Empty<string>()).Concat(args)) + ")";
        }

        private string Substitute(string template, string? self, List<string> args, SyntaxNode node)
        {
            var failed = false;
            var result = Placeholder.Replace(template, m =>
            {
                if (m.Groups[1].Value == "this")
                {
                    if (self is null) { failed = true; return "undefined"; }
                    if (self.Length == 0 || self[0] != Binding) return self;
                    var receiver = self.Substring(1);
                    var next = m.Index + m.Length < template.Length ? template[m.Index + m.Length] : '\0';
                    if (next == '.') return receiver + "?";
                    if (next is '[' or '(') return receiver + "?.";
                    _guard = true; // used as a value ($sub(s, 1)): ConditionalAccess tests it for null first
                    return receiver;
                }
                var i = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (i < args.Count) return Wrap(args[i]);
                failed = true;
                return "undefined";
            });
            return failed ? Error(node, "this member can't be used here (with ?. or without its arguments)") : result;
        }

        private static readonly Regex Placeholder = new(@"\{(this|\d+)\}", RegexOptions.CultureInvariant);

        private static string? PropertyTemplate(IPropertySymbol p, bool write)
        {
            for (var x = p; x is not null; x = x.OverriddenProperty)
            {
                if (Attribute(x, TemplateAttributeName) is { } t) return t;
                if ((write ? x.SetMethod : x.GetMethod) is { } accessor && Attribute(accessor, TemplateAttributeName) is { } a) return a;
                if (x.OriginalDefinition is { } o && !SymbolEqualityComparer.Default.Equals(o, x) && Attribute(o, TemplateAttributeName) is { } ot) return ot;
            }
            var type = p.ContainingType.OriginalDefinition;
            if (type.SpecialType == SpecialType.System_Nullable_T)
                return p.Name switch { "HasValue" => "{this} != null", "Value" => "$value({this})", _ => null }; // .Value of null throws
            if (p.Name == "Message" && IsException(p.ContainingType) && (p.IsOverride || !IsAppCode(p.ContainingType))) return "$message({this})"; // a library may throw a string, which has no .message
            if (!write && p.Name == "InnerException" && IsException(p.ContainingType) && !IsAppCode(p.ContainingType)) return "$inner({this})";
            if (!write && p.Name == "ParamName" && type.ToDisplayString() == "System.ArgumentException") return "$param({this})";
            if (!write && p.Name == "StatusCode" && type.ToDisplayString() == "System.Net.Http.HttpRequestException") return "$httpCode({this})";
            if (!write && p.Name == "InnerExceptions" && type.ToDisplayString() == "System.AggregateException") return "($self({this}).$all ?? [])";
            if (p.Name is "Length" && (type.SpecialType == SpecialType.System_String || type.SpecialType == SpecialType.System_Array)) return "{this}.length";
            if (p.Name == "Count" && IsListLike(p.ContainingType)) return "{this}.length";
            if (IsView(p.ContainingType) && p.Name switch { "Length" => "{this}.length", "IsEmpty" => "({this}.length === 0)", "Empty" => "[]", "Span" => "{this}", _ => null } is { } part) return part;
            return !WrittenAgain(type) && Template(TypeKey(type) + "." + p.Name, out var builtin) ? builtin : null;
        }

        private static string? MethodTemplate(IMethodSymbol m, SyntaxNode node)
        {
            foreach (var x in new[] { m, m.OriginalDefinition, m.ReducedFrom, m.ConstructedFrom, m.OverriddenMethod })
                if (x is not null && Attribute(x, TemplateAttributeName) is { } t) return t;
            var d = (m.ReducedFrom ?? m).OriginalDefinition;
            var containing = d.ContainingType.OriginalDefinition;
            if (WrittenAgain(containing)) return null;
            if (Template(Key(d), out var builtin)) return builtin;
            // int.Max, double.Sqrt: Math's with the same parameters.
            if (d.IsStatic && (containing.SpecialType == SpecialType.System_Double || IntRange(containing) is not null) && containing.TypeKind == TypeKind.Struct && d.Name is not "Round" && !(d.Name == "Clamp" && containing.SpecialType == SpecialType.System_Double)
                && containing.ContainingAssembly.GetTypeByMetadataName("System.Math") is { } math
                && math.GetMembers(d.Name).OfType<IMethodSymbol>().FirstOrDefault(x => x.Parameters.Length > 0 && x.Parameters.Select(p => p.Type).SequenceEqual(d.Parameters.Select(p => p.Type), SymbolEqualityComparer.Default)) is { } same)
                return MethodTemplate(same, node);
            if (containing.ToDisplayString() == "System.Math")
            {
                // Where .NET throws, or gives another value: Abs(int.MinValue) overflows, Sign(NaN) throws, Sign(-0.0) is 0,
                // and Clamp throws when min > max.
                var first = d.Parameters.FirstOrDefault()?.Type;
                if (IsWide(first)) return WideMath(d, first!);
                if (d.Name == "Abs" && d.Parameters.Length == 1 && IntRange(first) is { } abs)
                    return "$abs({0}, " + abs.Min.ToString(CultureInfo.InvariantCulture) + ")";
                if (d.Name == "Sign" && d.Parameters.Length == 1 && first?.SpecialType is SpecialType.System_Double or SpecialType.System_Single)
                    return "$mathSign({0})";
                // To even by default; (x, digits), (x, mode), (x, digits, mode).
                if (d.Name == "Round" && first?.SpecialType == SpecialType.System_Double)
                    return d.Parameters.Length == 1 ? "$round({0})" : d.Parameters.Length == 3 ? "$round({0}, {1}, {2})"
                        : d.Parameters[1].Type.TypeKind == TypeKind.Enum ? "$round({0}, undefined, {1})" : "$round({0}, {1})";
                if (d.Name == "Clamp" && d.Parameters.Length == 3 && IsNumeric(first))
                    return IsFloat(first) ? "$clamp({0}, {1}, {2}, $numF)" : "$clamp({0}, {1}, {2})";
                if (MathNames.TryGetValue(d.Name, out var js) && !d.Parameters.Any(p => p.Type.SpecialType is SpecialType.System_Decimal or SpecialType.System_Int64 or SpecialType.System_UInt64))
                    return js + "(" + string.Join(", ", d.Parameters.Select((_, i) => "{" + i + "}")) + ")";
               return null;
            }
            if (containing.SpecialType == SpecialType.System_Decimal && d.IsStatic && WideMath(d, containing) is { } decimals) return decimals;
            if (containing.ToDisplayString() == "System.Console" && d.Name == "WriteLine" && d.Parameters.Length <= 1)
                return d.Parameters.Length == 0 ? "console.log(\"\")" : "console.log({0})";
            // a.CompareTo(b): the small integers and char give their difference, as .NET's do.
            if (d.Name == "CompareTo" && d.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(d.Parameters[0].Type, containing))
                switch (containing.SpecialType)
                {
                    case SpecialType.System_Int32: case SpecialType.System_UInt32: case SpecialType.System_Double: case SpecialType.System_Single: case SpecialType.System_Boolean:
                        return "$compare({this}, {0})";
                    case SpecialType.System_Int64: case SpecialType.System_UInt64:
                        return "$compare({this}, {0})";
                    case SpecialType.System_Decimal:
                        return "$dcmp({this}, {0})";
                    case SpecialType.System_Byte: case SpecialType.System_SByte: case SpecialType.System_Int16: case SpecialType.System_UInt16:
                        return "({this} - {0})";
                    case SpecialType.System_Char:
                        return "({this}.charCodeAt(0) - {0}.charCodeAt(0))";
                }
            if (d.Name == "ToString" && d.Parameters.Length == 0)
            {
                var receiver = m.ReceiverType;
                // A null int? or bool? is "" in .NET; the receiver is read once.
                var nullable = receiver?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
                if (IsBool(receiver)) return nullable ? "(($v) => $v == null ? \"\" : $v ? \"True\" : \"False\")({this})" : "{this} ? \"True\" : \"False\"";
                if (IsString(receiver)) return "$self({this})"; // (null.ToString() throws)
                if (IsChar(receiver)) return nullable ? "({this} ?? \"\")" : "{this}";
                if (IsNumeric(receiver) || IsWide(Underlying(receiver))) return NumberText(receiver) + "({this})"; // the current culture; null is ""
            }
            return null;
        }

        private static IEnumerable<int> MustBeDefault(IMethodSymbol m) =>
            DefaultOnly.TryGetValue(Key((m.ReducedFrom ?? m).OriginalDefinition), out var indexes) ? indexes : Enumerable.Empty<int>();

        private static readonly Dictionary<string, string> MathNames = new()
        {
            ["Abs"] = "Math.abs", ["Min"] = "Math.min", ["Max"] = "Math.max", ["Floor"] = "Math.floor", ["Ceiling"] = "Math.ceil",
            ["Sqrt"] = "Math.sqrt", ["Cbrt"] = "Math.cbrt", ["Pow"] = "$pow" /* Pow(1, NaN) is 1 */, ["Sin"] = "Math.sin", ["Cos"] = "Math.cos",
            ["Tan"] = "Math.tan", ["Asin"] = "Math.asin", ["Acos"] = "Math.acos", ["Atan"] = "Math.atan", ["Atan2"] = "Math.atan2",
            ["Exp"] = "Math.exp", ["Log10"] = "Math.log10", ["Log2"] = "Math.log2", ["Sign"] = "Math.sign", ["Truncate"] = "Math.trunc",
        };

        // .NET members with a JavaScript equivalent, by signature (see Key). Math, Console and ToString are matched by name above.
        private static readonly Dictionary<string, string> Builtins = new()
        {
            ["System.Math.Log(double)"] = "Math.log({0})",
            ["string.ToUpper()"] = "$case({this}, true)", // in the current culture, one char for one, as .NET does
            ["string.ToUpperInvariant()"] = "$case({this}, true, true)",
            ["string.ToLower()"] = "$case({this}, false)",
            ["string.ToLowerInvariant()"] = "$case({this}, false, true)",
            ["string.Trim()"] = "$trim({this}, 3)", // .NET's white space, which isn't JavaScript's
            ["string.TrimStart()"] = "$trim({this}, 1)",
            ["string.TrimEnd()"] = "$trim({this}, 2)",
            // By chars: none (null or empty) is .NET's white space. (params ReadOnlySpan<char> is .NET 9's, which C# 13 picks.)
            ["string.Trim(char)"] = "$trimAny({this}, [{0}], 3)",
            ["string.TrimStart(char)"] = "$trimAny({this}, [{0}], 1)",
            ["string.TrimEnd(char)"] = "$trimAny({this}, [{0}], 2)",
            ["string.Trim(char[])"] = "$trimAny({this}, {0}, 3)",
            ["string.TrimStart(char[])"] = "$trimAny({this}, {0}, 1)",
            ["string.TrimEnd(char[])"] = "$trimAny({this}, {0}, 2)",
            ["string.Trim(System.ReadOnlySpan<char>)"] = "$trimAny({this}, {0}, 3)",
            ["string.TrimStart(System.ReadOnlySpan<char>)"] = "$trimAny({this}, {0}, 1)",
            ["string.TrimEnd(System.ReadOnlySpan<char>)"] = "$trimAny({this}, {0}, 2)",
            ["string.Contains(string)"] = "{this}.includes($notNull({0}, \"value\"))",
            ["string.Contains(char)"] = "{this}.includes({0})",
           ["string.StartsWith(char)"] = "{this}.startsWith({0})",
           ["string.EndsWith(char)"] = "{this}.endsWith({0})",
           ["string.IndexOf(char)"] = "{this}.indexOf({0})",
           ["string.LastIndexOf(char)"] = "{this}.lastIndexOf({0})",
            ["string.Substring(int)"] = "$sub({this}, {0})", // throws out of range, as .NET does
            ["string.Substring(int, int)"] = "$sub({this}, {0}, {1})",
            // split/join: replaceAll would read $&, $1... in the new value as patterns.
            ["string.Replace(string, string)"] = "{this}.split($nonEmpty({0}, \"oldValue\")).join({1} ?? \"\")",
            ["string.Replace(char, char)"] = "{this}.split({0}).join({1})",
            ["string.Split(char, System.StringSplitOptions)"] = "{this}.split({0})",
            ["string.Split(char[])"] = "$splitAny({this}, {0})",
            ["string.Split(System.ReadOnlySpan<char>)"] = "$splitAny({this}, {0})",
            ["string.Split(char[], System.StringSplitOptions)"] = "$splitAny({this}, {0})",
            // A null or empty separator splits nothing in .NET, and into chars in JavaScript: /(?!)/ never matches.
            ["string.Split(string, System.StringSplitOptions)"] = "{this}.split({0} || /(?!)/)",
            ["string.PadLeft(int)"] = "$pad({this}, {0}, \" \", true)",
            ["string.PadLeft(int, char)"] = "$pad({this}, {0}, {1}, true)",
            ["string.PadRight(int)"] = "$pad({this}, {0}, \" \", false)",
            ["string.PadRight(int, char)"] = "$pad({this}, {0}, {1}, false)",
            ["string.Equals(string)"] = "$eq($self({this}), {0})", // null.Equals(x) throws
            ["string.Equals(string, string)"] = "$eq({0}, {1})",
            ["string.IsNullOrEmpty(string)"] = "!{0}",
            ["System.GC.SuppressFinalize(object)"] = "$notNull({0}, \"obj\")", // (nothing here has a finalizer)
            ["string.IsNullOrWhiteSpace(string)"] = "$blank({0})",
            ["string.Join(string, string[])"] = "{1}.join({0})",
            ["string.Join(char, string[])"] = "{1}.join({0})",
            ["string.Join(string, object[])"] = "{1}.join({0})",
            ["string.Join(char, object[])"] = "{1}.join({0})",
            ["string.Join(char, System.ReadOnlySpan<object>)"] = "{1}.join({0})",
            ["string.Join(string, System.ReadOnlySpan<string>)"] = "{1}.join({0})",
            ["string.Join(char, System.ReadOnlySpan<string>)"] = "{1}.join({0})",
            ["string.Join(string, System.ReadOnlySpan<object>)"] = "{1}.join({0})",
            ["string.Join(string, System.Collections.Generic.IEnumerable<string>)"] = "[...{1}].join({0})",
            ["string.Join(string, System.Collections.Generic.IEnumerable<T>)"] = "[...{1}].join({0})",
            ["string.Join(char, System.Collections.Generic.IEnumerable<T>)"] = "[...{1}].join({0})",
            // In the current culture (the browser's language), throwing where .NET does; see ClientOnly.Numbers.
            ["int.Parse(string)"] = "$parseInt({0})",
            ["double.Parse(string)"] = "$parseDouble({0})",
            ["double.IsNaN(double)"] = "Number.isNaN({0})",
            ["System.Threading.Tasks.Task.Delay(System.TimeSpan)"] = "$delay($tsWait({0}, \"delay\", 1))",
            ["System.Threading.Tasks.Task.Delay(System.TimeSpan, System.Threading.CancellationToken)"] = "$delayed($tsWait({0}, \"delay\", 1), {1})",
            ["System.Threading.CancellationTokenSource.CancelAfter(System.TimeSpan)"] = "$self({this}).after($tsWait({0}, \"delay\"))",
            ["System.Uri.UnescapeDataString(string)"] = "$unescData({0})",
            ["System.Net.WebUtility.HtmlEncode(string)"] = "$htmlEnc({0})",
            ["System.Net.WebUtility.UrlEncode(string)"] = "$urlEnc({0})",
            ["System.Threading.Tasks.Task.Delay(int)"] = "$delay({0})", // a function: {0} may await, which an arrow function can't
            ["System.Threading.Tasks.Task.WhenAll(System.Threading.Tasks.Task[])"] = "$whenAll({0})", // every task finishes, then the first failure
            ["System.Threading.Tasks.Task.WhenAll(System.Collections.Generic.IEnumerable<System.Threading.Tasks.Task>)"] = "$whenAll({0})",
            ["System.Threading.Tasks.Task.WhenAll(System.ReadOnlySpan<System.Threading.Tasks.Task>)"] = "$whenAll({0})",
            ["System.Threading.Tasks.Task.WhenAll(System.Threading.Tasks.Task<TResult>[])"] = "$whenAll({0}, true)", // the first failure in the tasks' order
            ["System.Threading.Tasks.Task.WhenAll(System.Collections.Generic.IEnumerable<System.Threading.Tasks.Task<TResult>>)"] = "$whenAll({0}, true)", // the first failure in the tasks' order
            ["System.Threading.Tasks.Task.WhenAll(System.ReadOnlySpan<System.Threading.Tasks.Task<TResult>>)"] = "$whenAll({0}, true)", // the first failure in the tasks' order
            ["System.Threading.Tasks.Task.FromException(System.Exception)"] = "$failed({0})",
            ["System.Threading.Tasks.ValueTask.FromResult(TResult)"] = "$finish(Promise.resolve({0}), {0})",
            // What a task says of itself ($state).
            ["System.Threading.Tasks.TaskCompletionSource.SetCanceled()"] = "{this}.end(null, $gone(), 1)",
            ["System.Threading.Tasks.TaskCompletionSource.SetCanceled(System.Threading.CancellationToken)"] = "{this}.end(null, $gone(), 1)",
            ["System.Threading.Tasks.TaskCompletionSource.TrySetCanceled()"] = "{this}.end(null, $gone())",
            ["System.Threading.Tasks.TaskCompletionSource.TrySetCanceled(System.Threading.CancellationToken)"] = "{this}.end(null, $gone())",
            ["System.Threading.Tasks.TaskCompletionSource<TResult>.SetCanceled()"] = "{this}.end(null, $gone(), 1)",
            ["System.Threading.Tasks.TaskCompletionSource<TResult>.SetCanceled(System.Threading.CancellationToken)"] = "{this}.end(null, $gone(), 1)",
            ["System.Threading.Tasks.TaskCompletionSource<TResult>.TrySetCanceled()"] = "{this}.end(null, $gone())",
            ["System.Threading.Tasks.TaskCompletionSource<TResult>.TrySetCanceled(System.Threading.CancellationToken)"] = "{this}.end(null, $gone())",
            ["System.Threading.Tasks.Task.FromCanceled(System.Threading.CancellationToken)"] = "$canceled({0})",
            ["System.Threading.Tasks.TaskExtensions.Unwrap(System.Threading.Tasks.Task<System.Threading.Tasks.Task>)"] = "$task({0})",
            ["System.Threading.Tasks.TaskExtensions.Unwrap(System.Threading.Tasks.Task<System.Threading.Tasks.Task<TResult>>)"] = "$task({0})",
            ["System.Threading.Tasks.Task.IsCompleted"] = "!!$state({this}).d",
            ["System.Threading.Tasks.Task.IsCompletedSuccessfully"] = "$status({this}) === 5",
            ["System.Threading.Tasks.Task.IsFaulted"] = "$status({this}) === 7",
            ["System.Threading.Tasks.Task.IsCanceled"] = "$status({this}) === 6",
            ["System.Threading.Tasks.Task.Status"] = "$status({this})",
            ["System.Threading.Tasks.Task.Exception"] = "$failure({this})",
            ["System.Threading.Tasks.Task<TResult>.Result"] = "$result({this})",
            ["System.Threading.Tasks.Task.Wait()"] = "$result({this}, 1)",
            ["System.Threading.Tasks.Task.GetAwaiter()"] = "$task({this})",
            ["System.Threading.Tasks.Task<TResult>.GetAwaiter()"] = "$task({this})",
            ["System.Runtime.CompilerServices.TaskAwaiter.IsCompleted"] = "!!$state({this}).d",
            ["System.Runtime.CompilerServices.TaskAwaiter<TResult>.IsCompleted"] = "!!$state({this}).d",
            ["System.Runtime.CompilerServices.TaskAwaiter.GetResult()"] = "$got({this})",
            ["System.Runtime.CompilerServices.TaskAwaiter<TResult>.GetResult()"] = "$got({this})",
            ["System.Threading.Tasks.ValueTask.IsCompleted"] = "!!$state({this} ?? $done).d",
            ["System.Threading.Tasks.ValueTask<TResult>.IsCompleted"] = "!!$state({this} ?? $done).d",
            ["System.Threading.Tasks.ValueTask.IsCompletedSuccessfully"] = "$status({this} ?? $done) === 5",
            ["System.Threading.Tasks.ValueTask<TResult>.IsCompletedSuccessfully"] = "$status({this} ?? $done) === 5",
            ["System.Threading.Tasks.ValueTask<TResult>.Result"] = "$got({this} ?? $done)",
            ["System.Threading.Tasks.ValueTask.CompletedTask"] = "$done",
            ["System.Threading.Tasks.ValueTask.AsTask()"] = "{this}",
            ["System.Threading.Tasks.ValueTask<TResult>.AsTask()"] = "{this}",
            ["System.Threading.Tasks.TaskCompletionSource<TResult>.Task"] = "$self({this}).task",
            ["System.Threading.Tasks.TaskCompletionSource.Task"] = "$self({this}).task",
            ["System.Threading.Tasks.TaskCompletionSource<TResult>.SetResult(TResult)"] = "{this}.end(1, {0}, 1)",
            ["System.Threading.Tasks.TaskCompletionSource<TResult>.TrySetResult(TResult)"] = "{this}.end(1, {0})",
            ["System.Threading.Tasks.TaskCompletionSource.SetResult()"] = "{this}.end(1, undefined, 1)",
            ["System.Threading.Tasks.TaskCompletionSource.TrySetResult()"] = "{this}.end(1)",
            ["System.Threading.Tasks.TaskCompletionSource<TResult>.SetException(System.Exception)"] = "{this}.end(0, $notNull({0}, \"exception\"), 1)",
            ["System.Threading.Tasks.TaskCompletionSource<TResult>.TrySetException(System.Exception)"] = "{this}.end(0, $notNull({0}, \"exception\"))",
            ["System.Threading.Tasks.TaskCompletionSource.SetException(System.Exception)"] = "{this}.end(0, $notNull({0}, \"exception\"), 1)",
            ["System.Threading.Tasks.TaskCompletionSource.TrySetException(System.Exception)"] = "{this}.end(0, $notNull({0}, \"exception\"))",
            ["System.Threading.CancellationTokenSource.Token"] = "$self({this}).live()",
            ["System.Threading.CancellationTokenSource.IsCancellationRequested"] = "$self({this}).on",
            ["System.Threading.CancellationTokenSource.Cancel()"] = "$self({this}).cancel()",
            ["System.Threading.CancellationTokenSource.CancelAfter(int)"] = "$self({this}).after({0})",
            ["System.Threading.CancellationTokenSource.CreateLinkedTokenSource(System.Threading.CancellationToken)"] = "$linked([{0}])",
            ["System.Threading.CancellationTokenSource.CreateLinkedTokenSource(System.Threading.CancellationToken, System.Threading.CancellationToken)"] = "$linked([{0}, {1}])",
            ["System.Threading.CancellationTokenSource.CreateLinkedTokenSource(System.Threading.CancellationToken[])"] = "$linked({0})",
            ["System.Threading.CancellationTokenSource.CreateLinkedTokenSource(System.ReadOnlySpan<System.Threading.CancellationToken>)"] = "$linked({0})",
            ["System.Threading.CancellationToken.Register(System.Action)"] = "$onCancel({this}, $notNull({0}, \"callback\"))",
            ["System.Threading.CancellationTokenRegistration.Dispose()"] = "{this}?.()",
            ["System.Threading.CancellationTokenRegistration.Unregister()"] = "({this}?.() ?? false)",
            ["System.Threading.CancellationTokenSource.Dispose()"] = "$self({this}).stop()",
            ["System.Threading.CancellationToken.None"] = "$noToken",
            ["System.Threading.CancellationToken.IsCancellationRequested"] = "{this}.on",
            ["System.Threading.CancellationToken.CanBeCanceled"] = "({this} !== $noToken)",
            ["System.Threading.CancellationToken.ThrowIfCancellationRequested()"] = "{this}.check()",
            ["System.Threading.Tasks.Task.Delay(int, System.Threading.CancellationToken)"] = "$delayed({0}, {1})",
            ["System.Index.Value"] = "(($i) => $i < 0 ? ~$i : $i)({this})",
            ["System.Index.IsFromEnd"] = "({this} < 0)",
            ["System.Index.GetOffset(int)"] = "(($i, $n) => $i < 0 ? $n - ~$i : $i)({this}, {0})",
            ["System.Index.FromStart(int)"] = "$index({0})",
            ["System.Index.FromEnd(int)"] = "$index({0}, true)",
            ["System.Index.Start"] = "0",
            ["System.Index.End"] = "~0",
            ["System.Index.ToString()"] = "$indexText({this})",
            ["System.Index.Equals(System.Index)"] = "({this} === {0})",
            ["System.Range.Start"] = "{this}.Start",
            ["System.Range.End"] = "{this}.End",
            ["System.Range.All"] = "{ Start: 0, End: ~0 }",
            ["System.Range.StartAt(System.Index)"] = "{ Start: {0}, End: ~0 }",
            ["System.Range.EndAt(System.Index)"] = "{ Start: 0, End: {0} }",
            ["System.Range.ToString()"] = "(($r) => $indexText($r.Start) + \"..\" + $indexText($r.End))({this})",
            ["System.Range.Equals(System.Range)"] = "(($a, $b) => $a.Start === $b.Start && $a.End === $b.End)({this}, {0})",
            ["System.Range.GetOffsetAndLength(int)"] = "$offset({this}, {0})",
            ["System.Array.GetLength(int)"] = "$gridSize({this}, {0})",
            ["System.Array.GetUpperBound(int)"] = "($gridSize({this}, {0}) - 1)",
            ["System.Array.GetLowerBound(int)"] = "($gridSize({this}, {0}), 0)",
            ["System.Array.Rank"] = "($self({this}).d?.length ?? 1)",
            ["System.Collections.Generic.IComparer<T>.Compare(T, T)"] = "{this}({0}, {1})",
            ["System.Collections.Generic.Comparer<T>.Compare(T, T)"] = "{this}({0}, {1})",
            ["System.Collections.Generic.Comparer<T>.Create(System.Comparison<T>)"] = "$notNull({0}, \"comparison\")",
            ["System.StringComparer.Compare(string, string)"] = "{this}({0}, {1})",
            ["System.StringComparer.Equals(string, string)"] = "({this}({0}, {1}) === 0)",
            ["System.StringComparer.Ordinal"] = "$scOrdinal",
            ["System.StringComparer.CurrentCulture"] = "$scBy(0)",
            ["System.StringComparer.CurrentCultureIgnoreCase"] = "$scBy(1)",
            ["System.StringComparer.InvariantCulture"] = "$scBy(2)",
            ["System.StringComparer.InvariantCultureIgnoreCase"] = "$scBy(3)",
            ["System.StringComparer.OrdinalIgnoreCase"] = "$scAnyCase",
            ["System.Collections.Generic.EqualityComparer<T>.GetHashCode(T)"] = "(($k, $a) => $a == null ? 0 : $hc($k($a)))({this}, {0})",
            ["System.Collections.Generic.IEqualityComparer<T>.GetHashCode(T)"] = "(($k, $a) => $hc($k($notNull($a, \"obj\"))))({this}, {0})",
            ["System.Environment.TickCount64"] = "BigInt(Math.floor(performance.now()))", ["System.Environment.TickCount"] = "(Math.floor(performance.now()) | 0)",
            ["System.Collections.Generic.EqualityComparer<T>.Equals(T, T)"] = "(($x, $y) => $x === $y || $x !== $x && $y !== $y)(...(($k, $a, $b) => [$k($a), $k($b)])({this}, {0}, {1}))",
            ["System.Collections.Generic.IEqualityComparer<T>.Equals(T, T)"] = "(($x, $y) => $x === $y || $x !== $x && $y !== $y)(...(($k, $a, $b) => [$k($a), $k($b)])({this}, {0}, {1}))",
            ["System.Collections.Generic.EqualityComparer<T>.Create(System.Func<T, T, bool>, System.Func<T, int>)"] = "(($e, $h) => $uniq($h ?? (() => 0), $e))($notNull({0}, \"equals\"), {1})",
            ["System.Collections.Generic.KeyValuePair.Create(TKey, TValue)"] = "{ key: {0}, value: {1} }",
            ["System.Threading.Tasks.Task.FromResult(TResult)"] = "$finish(Promise.resolve({0}), {0})",
            ["System.Runtime.CompilerServices.ConfiguredCancelableAsyncEnumerable<T>.ConfigureAwait(bool)"] = "{this}",
            ["System.Threading.Tasks.Task.ConfigureAwait(bool)"] = "{this}",
            ["System.Threading.Tasks.Task<TResult>.ConfigureAwait(bool)"] = "{this}",
            ["System.Threading.Tasks.Task.CompletedTask"] = "$done", // one finished task, as in .NET, which an await doesn't wait for
            // A change moves the list's version, which a foreach over it checks ($each).
            ["System.Collections.Generic.List<T>.Add(T)"] = "$bump({this}).push({0})",
            ["System.Collections.Generic.List<T>.AddRange(System.Collections.Generic.IEnumerable<T>)"] = "$addRange({this}, {0})",
            ["System.Collections.Generic.List<T>.Clear()"] = "$bump({this}).splice(0)",
            ["System.Collections.Generic.List<T>.Contains(T)"] = "{this}.includes({0})",
            ["System.Collections.Generic.List<T>.IndexOf(T)"] = "$indexOf({this}, {0})", // finds NaN, as Equals does
            ["System.Collections.Generic.List<T>.Insert(int, T)"] = "$insert({this}, {0}, {1})",
            ["System.Collections.Generic.List<T>.Remove(T)"] = "$remove({this}, {0})",
            ["System.Collections.Generic.List<T>.Sort()"] = "$sort({this}, $compare)",
            ["System.Collections.Generic.List<T>.Sort(System.Collections.Generic.IComparer<T>)"] = "",
            ["System.Collections.Generic.List<T>.Sort(int, int, System.Collections.Generic.IComparer<T>)"] = "",
            ["System.Array.Sort(T[], int, int)"] = "",
            ["System.Array.Sort(T[], int, int, System.Collections.Generic.IComparer<T>)"] = "",
            ["System.Collections.Generic.List<T>.Sort(System.Comparison<T>)"] = "$sort({this}, $notNull({0}, \"comparison\"))",
            ["string.CompareOrdinal(string, string)"] = "$ordinal({0}, {1})",
            ["System.Collections.Generic.List<T>.RemoveAt(int)"] = "$removeAt({this}, {0})",
            ["System.Collections.Generic.List<T>.ToArray()"] = "[...{this}]",
            ["System.Collections.Generic.List<T>.Reverse()"] = "$bump({this}).reverse()",
            ["System.Array.IndexOf(T[], T)"] = "$indexOf($notNull({0}, \"array\"), {1})",
            ["System.Array.Empty()"] = "[]",
            ["char.IsDigit(char)"] = "/^\\p{Nd}$/u.test({0})",
            ["char.IsDigit(string, int)"] = "/^\\p{Nd}$/u.test($charAt({0}, {1}))",
            ["char.IsLetter(char)"] = "/^\\p{L}$/u.test({0})",
            ["char.IsLetter(string, int)"] = "/^\\p{L}$/u.test($charAt({0}, {1}))",
            ["char.IsLetterOrDigit(char)"] = "/^[\\p{L}\\p{Nd}]$/u.test({0})",
            ["char.IsLetterOrDigit(string, int)"] = "/^[\\p{L}\\p{Nd}]$/u.test($charAt({0}, {1}))",
            ["char.IsUpper(char)"] = "/^\\p{Lu}$/u.test({0})",
            ["char.IsUpper(string, int)"] = "/^\\p{Lu}$/u.test($charAt({0}, {1}))",
            ["char.IsLower(char)"] = "/^\\p{Ll}$/u.test({0})",
            ["char.IsLower(string, int)"] = "/^\\p{Ll}$/u.test($charAt({0}, {1}))",
            ["char.IsNumber(char)"] = "/^\\p{N}$/u.test({0})",
            ["char.IsNumber(string, int)"] = "/^\\p{N}$/u.test($charAt({0}, {1}))",
            ["char.IsPunctuation(char)"] = "/^\\p{P}$/u.test({0})",
            ["char.IsPunctuation(string, int)"] = "/^\\p{P}$/u.test($charAt({0}, {1}))",
            ["char.IsSymbol(char)"] = "/^\\p{S}$/u.test({0})",
            ["char.IsSymbol(string, int)"] = "/^\\p{S}$/u.test($charAt({0}, {1}))",
            ["char.IsSeparator(char)"] = "/^\\p{Z}$/u.test({0})",
            ["char.IsSeparator(string, int)"] = "/^\\p{Z}$/u.test($charAt({0}, {1}))",
            ["char.IsControl(char)"] = "/^\\p{Cc}$/u.test({0})",
            ["char.IsControl(string, int)"] = "/^\\p{Cc}$/u.test($charAt({0}, {1}))",
            ["char.IsWhiteSpace(char)"] = "$wsOne.test({0})",
            ["char.IsWhiteSpace(string, int)"] = "$wsOne.test($charAt({0}, {1}))",
            ["char.IsSurrogate(char)"] = "/^[\\ud800-\\udfff]$/.test({0})",
            ["char.IsSurrogate(string, int)"] = "/^[\\ud800-\\udfff]$/.test($charAt({0}, {1}))",
            ["char.IsHighSurrogate(char)"] = "/^[\\ud800-\\udbff]$/.test({0})",
            ["char.IsHighSurrogate(string, int)"] = "/^[\\ud800-\\udbff]$/.test($charAt({0}, {1}))",
            ["char.IsLowSurrogate(char)"] = "/^[\\udc00-\\udfff]$/.test({0})",
            ["char.IsLowSurrogate(string, int)"] = "/^[\\udc00-\\udfff]$/.test($charAt({0}, {1}))",
            ["char.IsAscii(char)"] = "/^[\\0-\\x7f]$/.test({0})",
            ["char.IsAsciiDigit(char)"] = "/^[0-9]$/.test({0})",
            ["char.IsAsciiLetter(char)"] = "/^[A-Za-z]$/.test({0})",
            ["char.IsAsciiLetterLower(char)"] = "/^[a-z]$/.test({0})",
            ["char.IsAsciiLetterUpper(char)"] = "/^[A-Z]$/.test({0})",
            ["char.IsAsciiLetterOrDigit(char)"] = "/^[A-Za-z0-9]$/.test({0})",
            ["char.IsAsciiHexDigit(char)"] = "/^[0-9A-Fa-f]$/.test({0})",
            ["char.IsAsciiHexDigitLower(char)"] = "/^[0-9a-f]$/.test({0})",
            ["char.IsAsciiHexDigitUpper(char)"] = "/^[0-9A-F]$/.test({0})",
            // A culture is whether it's the invariant one, else the browser's.
            ["System.Globalization.CultureInfo.InvariantCulture"] = "true",
            ["System.Globalization.NumberFormatInfo.InvariantInfo"] = "true",
            ["System.Globalization.CultureInfo.CurrentCulture"] = "false",
            ["System.Globalization.CultureInfo.CurrentUICulture"] = "false",
            ["System.Globalization.NumberFormatInfo.CurrentInfo"] = "false",
            ["System.Environment.NewLine"] = "\"\\n\"",
            ["char.IsBetween(char, char, char)"] = "(($c, $a, $b) => ($c.charCodeAt() - $a.charCodeAt() >>> 0) <= ($b.charCodeAt() - $a.charCodeAt() >>> 0))({0}, {1}, {2})",
            ["char.ToUpper(char)"] = "$case({0}, true)",
            ["char.ToLower(char)"] = "$case({0}, false)",
            ["char.ToUpperInvariant(char)"] = "$case({0}, true, true)",
            ["char.ToLowerInvariant(char)"] = "$case({0}, false, true)",
            ["System.Uri.EscapeDataString(string)"] = "$escData({0})",
            ["string.IndexOf(char, int)"] = "$indexFrom({this}, {0}, {1})",
            ["string.IndexOf(char, int, int)"] = "$indexFrom({this}, {0}, {1}, {2})",
            ["string.LastIndexOf(char, int)"] = "$lastIndexFrom({this}, {0}, {1})",
            ["string.LastIndexOf(char, int, int)"] = "$lastIndexFrom({this}, {0}, {1}, {2})",
            ["string.IndexOfAny(char[])"] = "$indexAny({this}, {0})",
            ["string.LastIndexOfAny(char[])"] = "$indexAny({this}, {0}, true)",
            ["string.Split(char, int, System.StringSplitOptions)"] = "$split({this}, [{0}], {1}, {2})",
            ["string.Split(char[], int)"] = "$split({this}, {0}, {1}, 0)",
            ["string.Split(char[], int, System.StringSplitOptions)"] = "$split({this}, {0}, {1}, {2})",
            ["string.Split(string, int, System.StringSplitOptions)"] = "$split({this}, [{0}], {1}, {2}, true)",
            ["string.Split(string[], System.StringSplitOptions)"] = "$split({this}, {0}, 2147483647, {1}, true)",
            ["string.Split(string[], int, System.StringSplitOptions)"] = "$split({this}, {0}, {1}, {2}, true)",
            // {default}: T's default; {copy}: a struct item's copy, or undefined; {copies}: a struct list's items copied.
            ["System.Collections.Generic.List<T>.Find(System.Predicate<T>)"] = "$find({this}, {0}, 0, {default}, {copy})",
            ["System.Collections.Generic.List<T>.FindLast(System.Predicate<T>)"] = "$find({this}, {0}, 1, {default}, {copy})",
            ["System.Collections.Generic.List<T>.FindIndex(System.Predicate<T>)"] = "$find({this}, {0}, 2, undefined, {copy})",
            ["System.Collections.Generic.List<T>.FindIndex(int, System.Predicate<T>)"] = "$find({this}, {1}, 2, undefined, {copy}, {0})",
            ["System.Collections.Generic.List<T>.FindLastIndex(System.Predicate<T>)"] = "$find({this}, {0}, 3, undefined, {copy})",
            ["System.Collections.Generic.List<T>.Exists(System.Predicate<T>)"] = "($find({this}, {0}, 2, undefined, {copy}) >= 0)",
            ["System.Collections.Generic.List<T>.TrueForAll(System.Predicate<T>)"] = "$trueForAll({this}, {0}, {copy})",
            ["System.Collections.Generic.List<T>.FindAll(System.Predicate<T>)"] = "$newList($findAll({this}, {0}, {copy}){copies})",
            ["System.Collections.Generic.List<T>.RemoveAll(System.Predicate<T>)"] = "$removeAll({this}, {0}, {copy})",
            ["System.Collections.Generic.List<T>.ForEach(System.Action<T>)"] = "$forEach({this}, {0}, {copy})",
            ["System.Collections.Generic.List<T>.ConvertAll(System.Converter<T, TOutput>)"] = "$newList($convertAll({this}, {0}, {copy}))",
            ["System.Collections.Generic.List<T>.GetRange(int, int)"] = "$getRange({this}, {0}, {1}){copies}",
            ["System.Collections.Generic.List<T>.Slice(int, int)"] = "$getRange({this}, {0}, {1}){copies}",
            ["System.Collections.Generic.List<T>.RemoveRange(int, int)"] = "$removeRange({this}, {0}, {1})",
            ["System.Collections.Generic.List<T>.InsertRange(int, System.Collections.Generic.IEnumerable<T>)"] = "$insertRange({this}, {0}, {1}, {copy})",
            ["System.Collections.Generic.List<T>.LastIndexOf(T)"] = "$lastIndexOf({this}, {0})",
            ["System.Array.Find(T[], System.Predicate<T>)"] = "$find($notNull({0}, \"array\"), {1}, 0, {default}, {copy})",
            ["System.Array.FindLast(T[], System.Predicate<T>)"] = "$find($notNull({0}, \"array\"), {1}, 1, {default}, {copy})",
            ["System.Array.FindIndex(T[], System.Predicate<T>)"] = "$find($notNull({0}, \"array\"), {1}, 2, undefined, {copy})",
            ["System.Array.FindLastIndex(T[], System.Predicate<T>)"] = "$find($notNull({0}, \"array\"), {1}, 3, undefined, {copy})",
            ["System.Array.Exists(T[], System.Predicate<T>)"] = "($find($notNull({0}, \"array\"), {1}, 2, undefined, {copy}) >= 0)",
            ["System.Array.TrueForAll(T[], System.Predicate<T>)"] = "$trueForAll($notNull({0}, \"array\"), {1}, {copy})",
            ["System.Array.FindAll(T[], System.Predicate<T>)"] = "$findAll($notNull({0}, \"array\"), {1}, {copy}){copies}",
            ["System.Array.ConvertAll(TInput[], System.Converter<TInput, TOutput>)"] = "$convertAll($notNull({0}, \"array\"), {1}, {copy})",
            ["System.Array.LastIndexOf(T[], T)"] = "$lastIndexOf($notNull({0}, \"array\"), {1})",
            ["System.Random.Shared"] = "Math",
            ["System.Random.NextDouble()"] = "$self({this}).random()",
            ["System.Random.Next()"] = "$random({this}, 0, 2147483647)",
            ["System.Random.Next(int)"] = "$random({this}, null, {0})",
            ["System.Random.Next(int, int)"] = "$random({this}, {0}, {1})",
            ["System.Array.Reverse(T[], int, int)"] = "$turnPart($notNull({0}, \"array\"), {1}, {2})",
            ["System.Array.Reverse(T[])"] = "$notNull({0}, \"array\").reverse()",
            ["System.Array.Fill(T[], T, int, int)"] = "$fillPart({0}, {1}, {2}, {3})",
            ["System.Array.Fill(T[], T)"] = "$notNull({0}, \"array\").fill({1})",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.ContainsKey(TKey)"] = "{this}.has({0})",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.Keys"] = "{this}.view()",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.Values"] = "{this}.view(1)",
            ["System.Collections.Generic.IDictionary<TKey, TValue>.ContainsKey(TKey)"] = "{this}.has({0})",
            ["System.Collections.Generic.IDictionary<TKey, TValue>.Keys"] = "{this}.view()",
            ["System.Collections.Generic.IDictionary<TKey, TValue>.Values"] = "{this}.view(1)",
            ["System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>.ContainsKey(TKey)"] = "{this}.has({0})",
            ["System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>.Keys"] = "{this}.view()",
            ["System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>.Values"] = "{this}.view(1)",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.Add(TKey, TValue)"] = "{this}.put({0}, {1}, 1)",
            ["System.Collections.Generic.IDictionary<TKey, TValue>.Add(TKey, TValue)"] = "{this}.put({0}, {1}, 1)",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.TryAdd(TKey, TValue)"] = "{this}.put({0}, {1}, 2)",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.Remove(TKey)"] = "{this}.del({0})",
            ["System.Collections.Generic.IDictionary<TKey, TValue>.Remove(TKey)"] = "{this}.del({0})",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.ContainsValue(TValue)"] = "{this}.hasValue({0})",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.Clear()"] = "{this}.clear()",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.Count"] = "{this}.length",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.KeyCollection.Count"] = "{this}.length",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.KeyCollection.Contains(TKey)"] = "{this}.has({0})",
            ["System.Collections.Generic.Dictionary<TKey, TValue>.ValueCollection.Count"] = "{this}.length",
            ["System.Collections.Generic.KeyValuePair<TKey, TValue>.Key"] = "{this}.key",
            ["System.Collections.Generic.KeyValuePair<TKey, TValue>.Value"] = "{this}.value",
            ["System.Linq.IGrouping<TKey, TElement>.Key"] = "{this}.Key",
            ["System.Linq.ILookup<TKey, TElement>.Count"] = "{this}.length",
            ["System.Linq.ILookup<TKey, TElement>.Contains(TKey)"] = "{this}.has({0})",
            ["System.Collections.Generic.HashSet<T>.Add(T)"] = "{this}.put({0}, undefined, 2)",
            ["System.Collections.Generic.HashSet<T>.Remove(T)"] = "{this}.del({0})",
            ["System.Collections.Generic.HashSet<T>.Contains(T)"] = "{this}.has({0})",
            ["System.Collections.Generic.HashSet<T>.Clear()"] = "{this}.clear()",
            ["System.Collections.Generic.HashSet<T>.Count"] = "{this}.length",
            ["System.Collections.Generic.HashSet<T>.UnionWith(System.Collections.Generic.IEnumerable<T>)"] = "$setWith({this}, {0}, 0)",
            ["System.Collections.Generic.HashSet<T>.ExceptWith(System.Collections.Generic.IEnumerable<T>)"] = "$setWith({this}, {0}, 1)",
            ["System.Collections.Generic.HashSet<T>.IntersectWith(System.Collections.Generic.IEnumerable<T>)"] = "$setWith({this}, {0}, 2)",
            ["System.Collections.Generic.HashSet<T>.SymmetricExceptWith(System.Collections.Generic.IEnumerable<T>)"] = "$setWith({this}, {0}, 3)",
            ["System.Collections.Generic.HashSet<T>.Overlaps(System.Collections.Generic.IEnumerable<T>)"] = "$setIs({this}, {0}, 0)",
            ["System.Collections.Generic.HashSet<T>.SetEquals(System.Collections.Generic.IEnumerable<T>)"] = "$setIs({this}, {0}, 1)",
            ["System.Collections.Generic.HashSet<T>.IsSubsetOf(System.Collections.Generic.IEnumerable<T>)"] = "$setIs({this}, {0}, 2)",
            ["System.Collections.Generic.HashSet<T>.IsSupersetOf(System.Collections.Generic.IEnumerable<T>)"] = "$setIs({this}, {0}, 3)",
            ["System.Collections.Generic.HashSet<T>.IsProperSubsetOf(System.Collections.Generic.IEnumerable<T>)"] = "$setIs({this}, {0}, 4)",
            ["System.Collections.Generic.HashSet<T>.IsProperSupersetOf(System.Collections.Generic.IEnumerable<T>)"] = "$setIs({this}, {0}, 5)",
            ["System.Collections.Generic.HashSet<T>.RemoveWhere(System.Predicate<T>)"] = "$removeWhere({this}, {0})",
            ["System.Collections.Generic.CollectionExtensions.GetValueOrDefault(System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>, TKey)"] = "$notNull({0}, \"dictionary\").getOr({1}, {vdefault})",
            ["System.Collections.Generic.CollectionExtensions.GetValueOrDefault(System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>, TKey, TValue)"] = "$notNull({0}, \"dictionary\").getOr({1}, {2})",
            ["System.Collections.Generic.CollectionExtensions.TryAdd(System.Collections.Generic.IDictionary<TKey, TValue>, TKey, TValue)"] = "$notNull({0}, \"dictionary\").put({1}, {2}, 2)",
        };

        // .NET's culture-sensitive searches: they follow ICU's collation (ignorable characters, canonical equivalence),
        // which JavaScript can't search with.
        private static readonly Dictionary<string, string> CultureFinds = new(StringComparer.Ordinal) { ["IndexOf"] = "0", ["LastIndexOf"] = "1", ["StartsWith"] = "2", ["EndsWith"] = "3" };
        private static readonly HashSet<string> CultureSearch = new(StringComparer.Ordinal)
        {
            "string.StartsWith(string)", "string.EndsWith(string)", "string.IndexOf(string)", "string.LastIndexOf(string)",
            "string.IndexOf(string, int)", "string.IndexOf(string, int, int)", "string.LastIndexOf(string, int)", "string.LastIndexOf(string, int, int)",
        };

        // The members that take a StringComparison (the last argument), as JavaScript writes them for Ordinal and for
        // OrdinalIgnoreCase. Ignoring case is comparing the invariant upper case, one char for one, as .NET does.
        private static readonly Dictionary<string, (string Ordinal, string IgnoreCase)> Comparisons = new(StringComparer.Ordinal)
        {
            // A null string to find throws (ArgumentNullException), as does Equals on a null string.
            ["string.StartsWith(string, System.StringComparison)"] = ("{this}.startsWith($notNull({0}, \"value\"))", "$ci({this}).startsWith($ci($notNull({0}, \"value\")))"),
            ["string.EndsWith(string, System.StringComparison)"] = ("{this}.endsWith($notNull({0}, \"value\"))", "$ci({this}).endsWith($ci($notNull({0}, \"value\")))"),
            ["string.IndexOf(string, System.StringComparison)"] = ("{this}.indexOf($notNull({0}, \"value\"))", "$ci({this}).indexOf($ci($notNull({0}, \"value\")))"),
            ["string.IndexOf(string, int, System.StringComparison)"] = ("$indexFrom({this}, $notNull({0}, \"value\"), {1})", "$indexFrom({this}, $notNull({0}, \"value\"), {1}, undefined, true)"),
            ["string.IndexOf(string, int, int, System.StringComparison)"] = ("$indexFrom({this}, $notNull({0}, \"value\"), {1}, {2})", "$indexFrom({this}, $notNull({0}, \"value\"), {1}, {2}, true)"),
            ["string.IndexOf(char, System.StringComparison)"] = ("{this}.indexOf({0})", "$ci({this}).indexOf($ci({0}))"),
            ["string.LastIndexOf(string, System.StringComparison)"] = ("{this}.lastIndexOf($notNull({0}, \"value\"))", "$ci({this}).lastIndexOf($ci($notNull({0}, \"value\")))"),
            ["string.Contains(string, System.StringComparison)"] = ("{this}.includes($notNull({0}, \"value\"))", "$ci({this}).includes($ci($notNull({0}, \"value\")))"),
            ["string.Contains(char, System.StringComparison)"] = ("{this}.includes({0})", "$ci({this}).includes($ci({0}))"),
            ["string.Replace(string, string, System.StringComparison)"] = ("{this}.split($nonEmpty({0}, \"oldValue\")).join({1} ?? \"\")", "$replaceCi($self({this}), {0}, {1})"),
            ["string.Equals(string, System.StringComparison)"] = ("$eq($self({this}), {0})", "$eq($self({this}), {0}, true)"),
            ["string.Compare(string, string, System.StringComparison)"] = ("$ordinal({0}, {1})", "$ordinal({0}, {1}, true)"),
            ["string.Equals(string, string, System.StringComparison)"] = ("$eq({0}, {1})", "$eq({0}, {1}, true)"),
        };

        // Builtins whose other arguments must be left out (or 0): the JavaScript has no equivalent of them.
        private static readonly Dictionary<string, int[]> DefaultOnly = new()
        {
        };

        private static string Key(IMethodSymbol m) =>
            TypeKey(m.ContainingType.OriginalDefinition) + "." + m.Name + "(" + string.Join(", ", m.Parameters.Select(p => TypeKey(p.Type))) + ")";

        private static string TypeKey(ITypeSymbol t) => t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "");

        // ---------------------------------------------------------------- types

        public static bool IsClientOnly(INamedTypeSymbol? t) => t is not null && (t.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == ClientOnlyAttributeName));

        public static bool IsBrowserType(ITypeSymbol? t)
        {
            for (var x = t; x is not null; x = x.BaseType)
                if (x.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == BrowserTypeAttributeName)) return true;
            return false;
        }

        private static bool IsException(ITypeSymbol? t)
        {
            for (var x = t; x is not null; x = x.BaseType)
                if (x.ToDisplayString() == "System.Exception") return true;
            return false;
        }

        private static bool IsList(ITypeSymbol? t) => t is INamedTypeSymbol n && n.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.List<T>";

        private static bool IsListLike(ITypeSymbol t) =>
            t.SpecialType == SpecialType.System_String || t is IArrayTypeSymbol || IsSpan(t)
            || t is INamedTypeSymbol n && n.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.List<T>" or "System.Collections.Generic.IList<T>"
                or "System.Collections.Generic.IReadOnlyList<T>" or "System.Collections.Generic.ICollection<T>" or "System.Collections.Generic.IReadOnlyCollection<T>"
                or "System.Collections.ObjectModel.ReadOnlyCollection<T>"; // (a view of the list: the list, with nothing here that would change it)

        // Dictionary<TKey, TValue> and HashSet<T>: $Hash in the runtime, as .NET orders and compares their keys.
        private static bool IsPair(ITypeSymbol? t) => t is INamedTypeSymbol { IsGenericType: true, Name: "KeyValuePair" } && t.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.KeyValuePair<TKey, TValue>";

        private static bool IsHash(ITypeSymbol? t) => t?.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.Dictionary<TKey, TValue>" or "System.Collections.Generic.HashSet<T>";

        // Why a dictionary of this type can't be used here; null when it can. JSON's objects are read as dictionaries of
        // string keys only (.NET's own conversions of other keys aren't done), and only the framework's dictionaries are.
        private static string? UnreadDictionary(ITypeSymbol t)
        {
            var dictionary = t is INamedTypeSymbol { TypeArguments.Length: 2 } n && n.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.Dictionary<TKey, TValue>"
                or "System.Collections.Generic.IDictionary<TKey, TValue>" or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>" ? n : null;
            if (dictionary is null) return "only Dictionary<TKey, TValue>, IDictionary<TKey, TValue> and IReadOnlyDictionary<TKey, TValue> are supported";
            return null;
        }

        // Why a dictionary's keys can't be read from or written to JSON; null when they can: strings and integers.
        private static string? JsonKeyed(INamedTypeSymbol map) =>
            IsString(map.TypeArguments[0]) || (IntRange(map.TypeArguments[0]) is not null || IsWide(map.TypeArguments[0]) && !IsDecimalType(map.TypeArguments[0])) && !IsNullable(map.TypeArguments[0]) && map.TypeArguments[0].TypeKind != TypeKind.Enum ? null
                : $"a dictionary of {map.TypeArguments[0].ToDisplayString()} keys isn't read from JSON or written to it here; use string or integer keys";

        private static bool IsDictionary(ITypeSymbol t) =>
            t.AllInterfaces.Concat(t is INamedTypeSymbol self ? new[] { self } : Array.Empty<INamedTypeSymbol>())
                .Any(i => i.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IDictionary<TKey, TValue>" or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>");

        // A property JSON carries as a value: settable, init-only, a record's positional one, or an auto-property. A getter
        // with a body computes its value in .NET. Compiled types don't show the difference, so their get-only properties count.
        private bool IsData(IPropertySymbol p)
        {
            if (InsideItself(p) || Coded(p)) return false;
            if (p.SetMethod is not null || p.ContainingType.IsAnonymousType) return true;
            if (p.ContainingType.IsRecord && p.ContainingType.InstanceConstructors.Any(c => c.Parameters.Any(x => x.Name == p.Name))) return true;
            return Source(p).Length == 0
                ? RecordedScript(p.ContainingType, ComputedKey(p)) is null // (recorded by a project with Blazor.AutoGen)
                : !RunsCode(p, _ct);
        }

        // A struct's property that would hold the struct itself, directly or through others: a value can't, so its getter
        // computes it (Money.Negated). One compiled in a package shows only the property.
        private static bool InsideItself(IPropertySymbol p)
        {
            if (!p.ContainingType.IsValueType || p.IsStatic || p.OriginalDefinition.Type is ITypeParameterSymbol || Underlying(p.Type) is not INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } first) return false;
            var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            var pending = new Stack<INamedTypeSymbol>();
            pending.Push(first);
            while (pending.Count > 0)
            {
                // (Pair<int, Pair<int, int>> holds another type. One that never ends, S<S<S<...>>>, can't be held.)
                var t = pending.Pop();
                if (SymbolEqualityComparer.Default.Equals(t, p.ContainingType) || seen.Count > 100) return true;
                if (!seen.Add(t) || IsFramework(t.ContainingNamespace?.ToDisplayString())) continue;
                foreach (var inner in t.GetMembers().OfType<IPropertySymbol>())
                    if (!inner.IsStatic && Underlying(inner.Type) is INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } s) pending.Push(s);
            }
            return false;
        }

        // A type whose constructors and getters its project records: data, methods beside it or not (it can be read from
        // JSON and derived from all the same), but not a service: a class with no property at all, or a [Remote] one.
        internal static bool IsRecordedData(INamedTypeSymbol type) =>
            !type.AllInterfaces.Any(IsRemoteInterface) && (IsPlainData(type) || Properties(type).Any() || type.TypeKind == TypeKind.Struct
                || type.GetMembers().Any(m => m is IFieldSymbol { IsStatic: false, IsImplicitlyDeclared: false, DeclaredAccessibility: Accessibility.Public }));

        /// <summary>Also a class without properties that the browser's code of its project names, or something it derives from: what it keeps is needed there.</summary>
        internal static bool IsRecordedData(INamedTypeSymbol type, Compilation compilation, CancellationToken ct) =>
            IsRecordedData(type) || !type.AllInterfaces.Any(IsRemoteInterface) && new JsTranslator(compilation, ct).InTheBrowser() is { Count: > 0 } named
                && Bases(type).Concat(type.AllInterfaces).Any(b => named.Contains(MetadataName(b.OriginalDefinition)));

        internal static bool IsPlainData(INamedTypeSymbol type) => Behaviour(type) is null;

        // What a type has besides data (a [Remote] interface, or methods), or null for plain data.
        private static string? Behaviour(INamedTypeSymbol type)
        {
            if (type.AllInterfaces.Any(IsRemoteInterface)) return "it implements a [Remote] interface";
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                foreach (var m in t.GetMembers().OfType<IMethodSymbol>())
                    // (A record compiled elsewhere shows the members the compiler wrote for it: Equals(R), <Clone>$.)
                    if (m.MethodKind == MethodKind.Ordinary && !m.IsStatic && !m.IsImplicitlyDeclared && !m.IsOverride && m.CanBeReferencedByName
                        && m.DeclaredAccessibility == Accessibility.Public && m.Name != "Deconstruct"
                        // (A record struct compiled elsewhere doesn't even show it's a record: Equals(Rs) is its IEquatable.)
                        && !(m.Name == "Equals" && m.DeclaringSyntaxReferences.Length == 0
                             && (t.IsRecord || m.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, t))))
                        return $"it has methods ({m.Name})";
            return null;
        }

        // An exception class of the app's whose code is here: made and used as its data types are, on a JavaScript Error that has
        // its properties and fields as symbols (nothing of JavaScript's is in their way). In what a project records for others, and
        // for one compiled without its source, only what ExceptionMessage reads of it.
        private bool IsOwnException(INamedTypeSymbol t) => CanOwn && IsException(t) && IsAppCode(t) && Source(t).Length > 0;

        // A type the app sends as JSON: its own classes, records and structs (and anonymous types). (And its exceptions, which JSON doesn't.)
        private bool IsDto(INamedTypeSymbol t)
        {
            if (t.IsAnonymousType) return true;
            if (t.TypeKind is not (TypeKind.Class or TypeKind.Struct) || t.IsStatic || t.SpecialType != SpecialType.None) return false;
            if (IsBrowserType(t) || IsClientOnly(t) || IsException(t) && !IsOwnException(t) || t.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T) return false;
            var ns = t.ContainingNamespace?.ToDisplayString() ?? "";
            return !(ns == "System" || ns.StartsWith("System.", StringComparison.Ordinal) || ns == "Microsoft" || ns.StartsWith("Microsoft.", StringComparison.Ordinal)) && !(t.TypeKind == TypeKind.Struct && HoldsItself(t)) || WrittenAgain(t);
        }

        // struct A { A Next; }: an error of the compiler's, which reports it after the generators have run; its zeros have no end.
        private bool HoldsItself(INamedTypeSymbol t)
        {
            if (_endless.TryGetValue(t, out var known)) return known;
            var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            var left = 1000;
            return _endless[t] = Holds(t);

            bool Holds(INamedTypeSymbol of)
            {
                if (--left < 0 || Depth(of) > 30) return true;
                foreach (var f in of.GetMembers().OfType<IFieldSymbol>())
                    if (!f.IsStatic && f.Type is INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } held
                        && (SymbolEqualityComparer.Default.Equals(held, t) || seen.Add(held) && Holds(held))) return true;
                return false;
            }
        }

        private readonly Dictionary<ISymbol, bool> _endless = new(SymbolEqualityComparer.Default);

        // A data object's properties in JavaScript: public, instance, not indexers, base types' first. (JSON reads and
        // writes fewer: not the [JsonIgnore]d ones; see JsonShape and JsonWrite.)
        private static IEnumerable<IPropertySymbol> Properties(INamedTypeSymbol type)
        {
            var chain = new List<INamedTypeSymbol>();
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object && t.ToDisplayString() != "System.ValueType"; t = t.BaseType) chain.Insert(0, t);
            // In the base's place, but the most derived one: an override (its initializer, its attributes).
            var found = new List<IPropertySymbol>();
            var at = new Dictionary<string, int>();
            foreach (var t in chain)
                foreach (var p in t.GetMembers().OfType<IPropertySymbol>())
                    if (!p.IsStatic && !p.IsIndexer && p.DeclaredAccessibility == Accessibility.Public && p.GetMethod is not null && p.Name != "EqualityContract" && !Hidden(p))
                    {
                        if (at.TryGetValue(p.Name, out var i)) found[i] = p;
                        else
                        {
                            at[p.Name] = found.Count;
                            found.Add(p);
                        }
                    }
            return found;
        }

        // Its other properties too: the type's own code, and code that can see an internal one, reads and sets them. JSON
        // doesn't, and each has a name of its own on the object (ObjectName): a base's private V isn't a derived type's V.
        // (Those of a type compiled elsewhere that aren't in its metadata are set by its recorded constructor.)
        private IEnumerable<IPropertySymbol> Members(INamedTypeSymbol type)
        {
            var found = Properties(type).ToList();
            var at = new Dictionary<string, int>();
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
                foreach (var p in t.GetMembers().OfType<IPropertySymbol>())
                    if (Hidden(p) && p.GetMethod is not null && !(IsException(t) && !IsAppCode(t)) && !Unused(p) && !at.ContainsKey(ObjectName(p))) // the most derived override first
                    {
                        at[ObjectName(p)] = found.Count;
                        found.Add(p);
                    }
            return found;
        }

        // Whether code in the browser may call a data type's method: a [ClientOnly] class names it, or a method one names does; an
        // operator, an override or an interface's method always may, as nothing names those.
        private bool MayBeCalled(BaseMethodDeclarationSyntax method)
        {
            if (method is not MethodDeclarationSyntax named || named.ExplicitInterfaceSpecifier is not null) return method is not DestructorDeclarationSyntax;
            if (Model(method.SyntaxTree).GetDeclaredSymbol(method, _ct) is not IMethodSymbol m) return true;
            m = m.PartialDefinitionPart ?? m;
            if (CalledUnnamed(m)) return true;
            var names = OfAll(Named, NamedMethods);
            return names.Contains(m.OriginalDefinition);
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, HashSet<ISymbol>> Named = new();

        /// <summary>What translating asked about all [ClientOnly] classes, and not only the class it's for (see ClientInput).</summary>
        internal enum Asks { Nothing, Types, Everything }

        [ThreadStatic] internal static Asks Asked;

        // What all [ClientOnly] classes of a compilation do: found out once for them, whichever asks first.
        private T OfAll<T>(System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, T> known, Func<Compilation, T> find, Asks asks = Asks.Everything) where T : class
        {
            if (asks > Asked) Asked = asks;
            if (known.TryGetValue(_compilation, out var found)) return found;
            lock (SharedModels.GetValue(_compilation, static _ => new())) return known.TryGetValue(_compilation, out found) ? found : known.GetValue(_compilation, c => find(c));
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SyntaxTree, HashSet<string>> DeclaredNames = new();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, HashSet<string>> AllDeclared = new();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IAssemblySymbol, HashSet<string>> MemberNames = new();

        // The names in a node that may be of a type or a member that this compilation has the code of: what a name means takes far longer to
        // find out than whether anything here is called so.
        private static IEnumerable<SimpleNameSyntax> OurNames(Compilation compilation, IEnumerable<SyntaxNode> nodes, bool theirs = false)
        {
            var ours = AllDeclared.GetValue(compilation, static c => { var all = new HashSet<string>(StringComparer.Ordinal) { "var" }; foreach (var t in c.SyntaxTrees) all.UnionWith(DeclaredNames.GetValue(t, Read)); return all; });
            // (And of the projects it references.)
            var more = theirs ? compilation.SourceModule.ReferencedAssemblySymbols.Where(IsAppAssembly).Select(a => MemberNames.GetValue(a, static x => new HashSet<string>(AllTypes(x.GlobalNamespace).SelectMany(t => t.MemberNames.Append(t.Name)), StringComparer.Ordinal))).ToList() : new List<HashSet<string>>();
            return nodes.OfType<SimpleNameSyntax>().Where(n => ours.Contains(n.Identifier.ValueText) || more.Any(m => m.Contains(n.Identifier.ValueText)) || n.Parent is AttributeSyntax or QualifiedNameSyntax { Parent: AttributeSyntax });

            static HashSet<string> Read(SyntaxTree tree)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var node in tree.GetRoot().DescendantNodes(n => n is not (BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax)))
                    if (node switch
                        {
                            BaseTypeDeclarationSyntax t => t.Identifier,
                            DelegateDeclarationSyntax d => d.Identifier,
                            MethodDeclarationSyntax m => m.Identifier,
                            PropertyDeclarationSyntax p => p.Identifier,
                            EventDeclarationSyntax e => e.Identifier,
                            VariableDeclaratorSyntax v => v.Identifier,
                            EnumMemberDeclarationSyntax e => e.Identifier,
                            ParameterSyntax { Parent.Parent: TypeDeclarationSyntax } p => p.Identifier, // (a record's properties)
                            UsingDirectiveSyntax { Alias: { } alias } => alias.Name.Identifier,
                            _ => default,
                        } is { RawKind: not 0 } name) names.Add(name.ValueText);
                return names;
            }
        }

        // The methods the [ClientOnly] classes of a compilation name, and those they name in turn: also by a type they name, whose
        // constructors, initializers, properties, operators and overrides run with nothing naming them.
        private HashSet<ISymbol> NamedMethods(Compilation compilation)
        {
            var found = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            var pending = new Stack<SyntaxNode>(compilation.SyntaxTrees.SelectMany(t => t.GetRoot(_ct).DescendantNodes(n => n is not StatementSyntax).OfType<ClassDeclarationSyntax>())
                .Where(ClientOnlyClass));
            var models = new Dictionary<SyntaxTree, SemanticModel>();
            while (pending.Count > 0)
            {
                _ct.ThrowIfCancellationRequested();
                var node = pending.Pop();
                if (!models.TryGetValue(node.SyntaxTree, out var model)) models[node.SyntaxTree] = model = ModelIn(compilation, node.SyntaxTree);
                var code = node is TypeDeclarationSyntax type && !ClientOnlyClass(type)
                    ? type.DescendantNodes(n => n == type || n is not (BaseTypeDeclarationSyntax or MethodDeclarationSyntax) || n is MethodDeclarationSyntax m && Unnamed(m, model)) : node.DescendantNodes();
                foreach (var name in OurNames(compilation, code))
                {
                    if (model.GetSymbolInfo(name, _ct).Symbol is not { } s || s is not (INamedTypeSymbol or IPropertySymbol or IFieldSymbol or IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ReducedExtension })) continue;
                    var symbol = ((s as IMethodSymbol)?.ReducedFrom ?? s).OriginalDefinition;
                    Reach(symbol);
                    if (symbol is not INamedTypeSymbol && symbol.ContainingType is { } owner) Reach(owner.OriginalDefinition);
                }
            }
            return found;

            void Reach(ISymbol symbol)
            {
                if (symbol.DeclaringSyntaxReferences.Length == 0 || !found.Add((symbol as IMethodSymbol)?.PartialDefinitionPart ?? symbol)) return;
                foreach (var r in ((symbol as IMethodSymbol)?.PartialImplementationPart ?? symbol).DeclaringSyntaxReferences) pending.Push(r.GetSyntax(_ct));
            }

            bool Unnamed(MethodDeclarationSyntax m, SemanticModel model) => m.ExplicitInterfaceSpecifier is not null || model.GetDeclaredSymbol(m, _ct) is IMethodSymbol s && CalledUnnamed(s);
        }

        // A method that runs without code naming it: an override, an interface's, or one C# calls itself (var (a, b) = p; new Bag { 1, 2 }).
        private static bool CalledUnnamed(IMethodSymbol m) => m.IsVirtual || m.IsAbstract || m.IsOverride || m.Name is "Deconstruct" or "Add" || m.ContainingType.AllInterfaces.SelectMany(i => i.GetMembers(m.Name)).Any();

        private static bool ClientOnlyClass(TypeDeclarationSyntax c) =>
            c.AttributeLists.SelectMany(l => l.Attributes).Any(a => a.Name.ToString() is var n && (n.EndsWith("ClientOnly", StringComparison.Ordinal) || n.EndsWith("ClientOnlyAttribute", StringComparison.Ordinal)));

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, System.Collections.Concurrent.ConcurrentDictionary<SyntaxTree, SemanticModel>> SharedModels = new();

        /// <summary>A file's model: one for all that's asked of a compilation, since each finds out again what the code in it means.</summary>
        internal static SemanticModel ModelIn(Compilation compilation, SyntaxTree tree) =>
            SharedModels.GetValue(compilation, static _ => new()).GetOrAdd(tree, t => compilation.GetSemanticModel(t));

        /// <summary>Lets go of what was found out about a compilation, once its scripts are made: the compilation itself may be kept for long.</summary>
        internal static void Forget(Compilation compilation)
        {
            SharedModels.Remove(compilation);
            Mistakes.Remove(compilation);
            Named.Remove(compilation);
            Reached.Remove(compilation);
            MadeAnywhere.Remove(compilation);
        }

        private SemanticModel Model(SyntaxTree tree) => _models.TryGetValue(tree, out var m) ? m : _models[tree] = ModelIn(_compilation, tree);

        // A private property no code that runs here uses, if any does, with a constant for its initial value or none: no
        // code here reads it, and what it holds has no business in a script anyone can read.
        private bool Unused(IPropertySymbol p)
        {
            if (p.DeclaredAccessibility != Accessibility.Private || Source(p).Length == 0) return false;
            var key = AsClosed(p);
            if (_unused.TryGetValue(key, out var known)) return known;
            var own = Source(p).Select(r => r.GetSyntax(_ct)).ToList();
            return _unused[key] = (Initializer(p) is not { } init || Model(init.SyntaxTree).GetConstantValue(init.Value, _ct).HasValue)
                && !UsedByCode(p, own);
        }

        private readonly Dictionary<ISymbol, bool> _unused = new(SymbolEqualityComparer.Default);

        internal static bool Hidden(IPropertySymbol p) =>
            !p.IsStatic && !p.IsIndexer && (p.DeclaredAccessibility != Accessibility.Public || IsException(p.ContainingType)) && p.Name != "EqualityContract" && p.ExplicitInterfaceImplementations.Length == 0;

        // A property's name on the JavaScript object, as an expression: its JSON name, or for one JSON doesn't have a symbol
        // (of the type that first declares it), which copies keep and JSON.stringify and the browser's libraries don't see.
        private static string ObjectName(IPropertySymbol p)
        {
            if (!Hidden(p)) return Str(JsonName(p));
            var first = p;
            while (first.OverriddenProperty is { } overridden) first = overridden;
            if (p.Name == "Message" && IsException(first.ContainingType) && !IsAppCode(first.ContainingType)) return "\"message\""; // an Error's own
            return "Symbol.for(" + Str(MetadataName(first.ContainingType) + "." + p.Name) + ")";
        }

        // .name, ["my-name"], [Symbol.for("Type.Name")]
        private static string Access(IPropertySymbol p)
        {
            var key = PropertyKey(p);
            return key[0] == '[' ? key : key[0] == '"' ? "[" + key + "]" : "." + key;
        }

        // Whether its initializer is one that can't be translated.
        private bool Untranslated(IPropertySymbol p)
        {
            if (Initializer(p) is not { } init) return false;
            var saved = _model;
            Use(init.SyntaxTree);
            var failed = false;
            Closing((INamedTypeSymbol)Closed(p.ContainingType), null, () => { Trial("property " + Closed(p.ContainingType).ToDisplayString() + "." + p.Name, () => InitialValue(p, init) ?? "", _ => failed = true); return true; });
            _model = saved;
            return failed;
        }

        // A property's name in JSON: its [JsonPropertyName], or its name in camelCase.
        private static string JsonName(IPropertySymbol p) =>
            p.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonPropertyNameAttribute")
                ?.ConstructorArguments.FirstOrDefault().Value as string ?? Camel(p.Name);

        // Its name in an object literal.
        private static string PropertyKey(IPropertySymbol p) => Hidden(p) ? "[" + ObjectName(p) + "]" : Key(JsonName(p));

        private static string Key(string name) => Regex.IsMatch(name, "^[A-Za-z_$][A-Za-z0-9_$]*$") ? name : Str(name);

        // A property's value when the code doesn't set it: its initializer, or the type's default.
        // A property's value when nothing sets it: its initializer (from source, or for a type compiled elsewhere the one its
        // assembly recorded, see ClientDefaultAttribute), a record's constructor parameter default, or the type's default.
        private string Default(IPropertySymbol p)
        {
            if (Initializer(p) is { } init && !(Hidden(p) && Untranslated(p)))
            {
                var saved = _model;
                Use(init.SyntaxTree);
                var code = Closing((INamedTypeSymbol)Closed(p.ContainingType), null, () => InitialValue(p, init));
                _model = saved;
                if (code is not null) return code;
            }
            if (Recorded(p) is { } script) return script;
            if (p.ContainingType.IsRecord && p.ContainingType.InstanceConstructors.SelectMany(c => c.Parameters)
                    .FirstOrDefault(x => x.Name == p.Name && x.HasExplicitDefaultValue) is { } parameter)
                return DefaultArgument(parameter, null);
            return Default(p.Type, null);
        }

        // An initializer's value. '= default' (or 'default!') is the property's own type's default, which for a generic
        // type's T is what T is where the type is used (Page<int>: 0).
        // Null for a T not known here (a generic type's script recorded for other projects): the object's zeros, made
        // where T is known, already hold it.
        private string? InitialValue(IPropertySymbol p, EqualsValueClauseSyntax init)
        {
            var value = init.Value;
            while (value is PostfixUnaryExpressionSyntax u && u.IsKind(SyntaxKind.SuppressNullableWarningExpression) || value is ParenthesizedExpressionSyntax)
                value = value is PostfixUnaryExpressionSyntax s ? s.Operand : ((ParenthesizedExpressionSyntax)value).Expression;
            if (IsDefault(value, p.Type))
                return Underlying(p.Type) is ITypeParameterSymbol ? null : Default(p.Type, null);
            return UnusedValue(p.Type, value) ?? Value(init.Value);
        }

        // An expression compared with null.
        private string NullTested(ExpressionSyntax e)
        {
            // a?.Total, a?.B.Total: the types on the way to the property are only looked through.
            if (UnwrapParens(e) is not ConditionalAccessExpressionSyntax ca) return Expr(e);
            for (ExpressionSyntax last = ca; ; last = ((ConditionalAccessExpressionSyntax)last).WhenNotNull)
            {
                _nullTested.Add(last);
                if (last is not ConditionalAccessExpressionSyntax) break;
            }
            return Expr(ca);
        }

        private readonly HashSet<ExpressionSyntax> _nullTested = new();

        // A value given to a data type's property or constructor.
        private string DataValue(ITypeSymbol type, ExpressionSyntax value) => UnusedValue(type, value) ?? Value(value);

        // The usual initial values of properties the methods can't use but JSON reads (see Kind): a long or decimal
        // constant, Guid.Empty and Guid.NewGuid(), a date's MinValue and now, an empty dictionary, and in the type's
        // constructor its parameter as it is; for a long or decimal, an int, a char or another data object's property too. Null for others.
        private string? UnusedValue(ITypeSymbol property, ExpressionSyntax value)
        {
            var t = Underlying(property)!;
            var known = TextDefault(t) is not null;
            while (value is ParenthesizedExpressionSyntax inside) value = inside.Expression;
            // (Of its own type: for x ??= default, a decimal? x's is 0, not null.)
            if (known && value.IsKind(SyntaxKind.DefaultLiteralExpression)) return Default(_model.GetTypeInfo(value, _ct).ConvertedType ?? property, null);
            if (known && value is DefaultExpressionSyntax) return Default(_model.GetTypeInfo(value, _ct).Type, null);
            if (known && value is IdentifierNameSyntax && _model.GetSymbolInfo(value, _ct).Symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } } given
                && SymbolEqualityComparer.Default.Equals(Underlying(given.Type), t))
                return Name(given.Name);
            if (IsDictionary(t) && IsFramework(t.ContainingNamespace?.ToDisplayString()) && ((INamedTypeSymbol)Closed(t)).TypeArguments is { Length: 2 } held && (IsString(held[0]) || ByValue(held[0]) is not null))
                return value is CollectionExpressionSyntax { Elements.Count: 0 }
                       || value is BaseObjectCreationExpressionSyntax { Initializer: null or { Expressions.Count: 0 } } made && (made.ArgumentList?.Arguments ?? default).All(a =>
                           _model.GetSymbolInfo(a.Expression, _ct).Symbol is IPropertySymbol { IsStatic: true, ContainingType: { } comparer } && comparer.ToDisplayString() == "System.StringComparer")
                    ? "new $Hash(" + (value is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } compared }
                                      && _model.GetSymbolInfo(compared[0].Expression, _ct).Symbol is IPropertySymbol { Name: var named } && named.EndsWith("IgnoreCase", StringComparison.Ordinal) ? "$ci" : "false") + ")"
                    : null;
            if (TextDefault(t) is not { } zero) return null;
            if (value is BaseObjectCreationExpressionSyntax { ArgumentList: null or { Arguments.Count: 0 } }) return Str(zero);
            var symbol = _model.GetSymbolInfo(value, _ct).Symbol;
            if (symbol is null || !symbol.IsStatic || symbol.ContainingType?.ToDisplayString() is not { } owner || TextDefault(symbol.ContainingType) is null) return null;
            return (owner, symbol.Name) switch
            {
                ("System.Guid", "Empty") or ("System.TimeSpan", "Zero") or (_, "MinValue") when owner != "System.TimeSpan" || symbol.Name == "Zero" => Str(TextDefault(symbol.ContainingType)!),
                ("System.Guid", "NewGuid") when symbol is IMethodSymbol { Parameters.Length: 0 } => "$newGuid()",
                _ => null,
            };
        }

        private EqualsValueClauseSyntax? Initializer(IPropertySymbol p) =>
            Source(p).Select(r => r.GetSyntax(_ct)).OfType<PropertyDeclarationSyntax>().Select(d => d.Initializer).FirstOrDefault(i => i is not null);

        // The initializers an assembly recorded for its types (ClientDefaultAttribute), by "type|property".
        private readonly Dictionary<IAssemblySymbol, Dictionary<string, string>> _recorded = new(SymbolEqualityComparer.Default);

        // ("!" and why: an initializer its project couldn't translate, which Layout reports.)
        private string? Recorded(IPropertySymbol p) =>
            Source(p).Length > 0 || RecordedScript(p.ContainingType, p.Name) is not { } script || script.StartsWith("!", StringComparison.Ordinal) ? null : script;

        // What a type's assembly recorded under this member ("Prop", ".ctor(System.Int32)").
        private string? RecordedScript(INamedTypeSymbol type, string member)
        {
            var assembly = type.ContainingAssembly;
            if (assembly is null || Source(type).Length > 0) return null;
            var records = Records(assembly);
            if (!records.TryGetValue(MetadataName(type) + "|" + member, out var script)) return null;
            return script.StartsWith("!", StringComparison.Ordinal) || records.TryGetValue("|" + ClientOnly.FormatKey, out var format) && format == ClientOnly.Format || ReadsAlike(type, member, script) ? script
                : $"!'{assembly.Name}' was built with another version of Blazor.AutoGen, which wrote it in a way this one doesn't read: build it with this version";
        }

        // Whether a record of an older version means the same now: it calls no helper, and what it sets isn't of a type whose values
        // are written another way since (a long, a decimal, a date, a dictionary).
        private static bool ReadsAlike(INamedTypeSymbol type, string member, string script)
        {
            if (member == JsonConstructorKey) return true; // (which names the constructor, whose own record is checked)
            if (Regex.Matches(script, @"\$\w+").Cast<Match>().Any(m => m.Value != "$this")) return false;
            var properties = Bases(type).SelectMany(b => b.GetMembers().OfType<IPropertySymbol>()).Where(p => !p.IsStatic && !p.IsIndexer && p.Name != "EqualityContract").ToList();
            return (properties.Where(p => p.Name == member).ToList() is { Count: > 0 } one ? one : properties).All(p => Alike(p.Type));

            static bool Alike(ITypeSymbol t) => t switch
            {
                IArrayTypeSymbol a => Alike(a.ElementType),
                INamedTypeSymbol { TypeKind: TypeKind.Enum } => true,
                INamedTypeSymbol n when IsNullable(n) || IsList(n) => Alike(n.TypeArguments[0]),
                INamedTypeSymbol n when n.ContainingNamespace?.ToDisplayString() is { } ns && (ns == "System" || ns.StartsWith("System.", StringComparison.Ordinal)) =>
                    n.SpecialType is SpecialType.System_String or SpecialType.System_Boolean or SpecialType.System_Char || IsNumeric(n) && !IsWide(n) || n.ToDisplayString() == "System.Guid",
                _ => true,
            };
        }

        private Dictionary<string, string> Records(IAssemblySymbol assembly)
        {
            if (!_recorded.TryGetValue(assembly, out var scripts))
                _recorded[assembly] = scripts = ClientOnly.Carried(assembly, ClientOnly.DefaultsType)
                    .Where(a => a.AttributeClass?.ToDisplayString() == ClientDefaultAttributeName && a.ConstructorArguments.Length == 3)
                    .Select(a => (Key: a.ConstructorArguments[0].Value + "|" + a.ConstructorArguments[1].Value, Script: a.ConstructorArguments[2].Value as string))
                    .Where(x => x.Script is not null)
                    .GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.First().Script!, StringComparer.Ordinal);
            return scripts;
        }

        // Whether a type compiled elsewhere comes from a project that turned its records off
        // (<BlazorAutoGenRecordClientData>false</BlazorAutoGenRecordClientData>, recorded as type "" and property ""):
        // its initializers, constructors and getters aren't known here.
        private bool Unrecorded(INamedTypeSymbol type) =>
            Source(type).Length == 0 && type.ContainingAssembly is { } assembly && Records(assembly).ContainsKey("|");

        internal const string ClientDefaultAttributeName = "Blazor.AutoGen.ClientDefaultAttribute";

        // A type's name as .NET's Type.FullName writes it: Namespace.Outer+Inner.
        internal static string MetadataName(INamedTypeSymbol t)
        {
            var name = t.MetadataName;
            for (var outer = t.ContainingType; outer is not null; outer = outer.ContainingType) name = outer.MetadataName + "+" + name;
            return t.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + name : name;
        }

        // Translates without reporting: null when the code can't be translated (its problems are then nobody's: a value
        // only filled in when JSON lacks it).
        private string? Quietly(Func<string> translate, Action<string?>? failed = null)
        {
            var (count, reported) = (_diagnostics.Count, new HashSet<(string, Microsoft.CodeAnalysis.Text.TextSpan, string)>(_reported));
            var code = translate();
            // (Nor what a type of .NET's that isn't here yet solves: the error has it added, see ClientOnly.)
            if (_diagnostics.Count == count || CanOwn && Addable(count)) return code;
            var reason = _diagnostics[count].Arguments.ElementAtOrDefault(1);
            _diagnostics.RemoveRange(count, _diagnostics.Count - count);
            _reported.Clear();
            _reported.UnionWith(reported);
            failed?.Invoke(reason);
            return null;
        }

        /// <summary>
        /// A property initializer of a data type, as JavaScript, for its assembly to record (ClientDefaultAttribute); null
        /// when it has none, or one that can't be translated.
        /// </summary>
        public static string? RecordedDefault(IPropertySymbol p, Compilation compilation, CancellationToken ct)
        {
            var t = new JsTranslator(compilation, ct) { _record = true, _forEachT = Open(p.ContainingType) };
            if (t.Initializer(p) is not { } init) return null;
            t.Use(init.SyntaxTree);
            // = "", = 0, = true: most of them, and this runs for each one on every edit.
            if (t._model.GetConstantValue(init.Value, ct) is { HasValue: true, Value: { } simple }
                && (simple is string && p.Type.SpecialType == SpecialType.System_String || simple is bool && p.Type.SpecialType == SpecialType.System_Boolean
                    || simple is int && p.Type.SpecialType is SpecialType.System_Int32 or SpecialType.System_Double || simple is double && p.Type.SpecialType == SpecialType.System_Double))
                return JsMinifier.Minify(t.Literal(simple, init.Value));
            // One that reads a primary constructor's parameter is in the constructor's record (RecordedConstructorScript).
            if (p.ContainingType.InstanceConstructors.FirstOrDefault(c => c.DeclaringSyntaxReferences.Any(r => r.GetSyntax(ct) is TypeDeclarationSyntax)) is { } primary && t.ReadsParameter(init, primary)) return null;
            // default (default!, default(T)): the type's default, which the app knows for the type it uses (Page<int>).
            var value = init.Value;
            while (value is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } bang) value = bang.Operand;
            if (t.IsDefault(value, p.Type)) return null;
            var why = "";
            try { return t.Quietly(() => t.UnusedValue(p.Type, value) ?? t.Expr(init.Value), reason => why = ": " + reason) is { } code ? JsMinifier.Minify(code) : UntranslatedInitializer + why; }
            catch (InsufficientExecutionStackException) { return UntranslatedInitializer; }
        }

        internal const string UntranslatedInitializer = "!its initializer can't run in the browser";

        /// <summary>
        /// A constructor of a data type that runs code (see Plain), as a JavaScript function ($this, ...parameters) that
        /// does what it does to $this, for its assembly to record (ClientDefaultAttribute); "!" and why when it can't be
        /// translated; null when it only gives the properties their initial values, which the initializers record.
        /// </summary>
        /// <param name="always">Even when it only does that: a constructor other projects can't see.</param>
        /// <param name="at">Where to report, for a constructor the compiler writes.</param>
        public static string? RecordedConstructorScript(IMethodSymbol ctor, Compilation compilation, CancellationToken ct, bool always = false, SyntaxNode? at = null)
        {
            var t = new JsTranslator(compilation, ct) { _recording = true, _record = true, _forEachT = Open(ctor.ContainingType) };
            var type = ctor.ContainingType;
            var node = ctor.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).FirstOrDefault() ?? at;
            always |= t.HasHidden(type);
            // (A record struct's primary constructor even when plain: compiled, it doesn't show it's a record, whose
            // parameters are its properties.)
            if (node is null || !always && t.Plain(type, ctor) && !(type.IsRecord && type.IsValueType && node is TypeDeclarationSyntax)) return null;
            t.Use(node.SyntaxTree);
            var w = new Writer(1);
            bool ok;
            try { ok = t.Constructor(type, ctor, w, node); }
            catch (InsufficientExecutionStackException) { return "!" + TooDeep; }
            if (!ok || t._diagnostics.Count > 0)
                return "!" + (t._diagnostics.FirstOrDefault()?.Arguments.ElementAtOrDefault(1) ?? "it can't be translated");
            // $skip: the properties the object being made overrides (see Skips).
            var parameters = new[] { "$this", "$skip" }.Concat(ctor.Parameters.Select(p => Name(p.Name)));
            return JsMinifier.Minify("(" + string.Join(", ", parameters) + ") => {\n" + w + "}");
        }

        /// <summary>Whether a base's constructor that code runs through isn't one other projects see: a derived type's is recorded for it.</summary>
        internal static bool HasUnseenBase(INamedTypeSymbol type)
        {
            for (var b = type.BaseType; b is not null && b.SpecialType != SpecialType.System_Object; b = b.BaseType)
                if ((Parameterless(b) ?? b.InstanceConstructors.FirstOrDefault(c => c.Parameters.All(p => p.IsOptional || p.IsParams))) is { DeclaredAccessibility: Accessibility.Internal or Accessibility.ProtectedAndInternal or Accessibility.Private }) return true;
            return false;
        }

        // Properties other projects don't see: its constructors, even plain ones, are recorded for what they give them.
        private bool HasHidden(INamedTypeSymbol type) => type.GetMembers().OfType<IPropertySymbol>().Any(p => Hidden(p) && p.GetMethod is not null && !Unused(p)) || OwnSlots(type).Any();

        /// <summary>An optional parameter's default, as JavaScript, for its assembly to record.</summary>
        public static string RecordedArgument(IParameterSymbol p, Compilation compilation, CancellationToken ct) =>
            JsMinifier.Minify(new JsTranslator(compilation, ct).DefaultArgument(p, null));

        private string Default(ITypeSymbol? t, SyntaxNode? node)
        {
            t = t is null ? null : Closed(t);
            if (_forEachT && t is { IsReferenceType: false } && Open(t) && !IsNullable(t)) return Error(node ?? _model.SyntaxTree.GetRoot(_ct), ItDependsOnT);
            if (t is null || t.IsReferenceType || t.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T) return "null";
            if (IsView(t)) return "[]";
            if (IsBool(t)) return "false";
            if (WideEnum(t) is not null) return "0n";
            if (IsNumeric(t) || t.TypeKind == TypeKind.Enum) return "0";
            if (IsChar(t)) return "\"\\0\"";
            if (t is INamedTypeSymbol n && IsDto(n)) return AsTagged(n, Zeros(n, node)); // default(T) runs no constructor
            if (IsTuple(t)) return "{ " + string.Join(", ", Elements(t).Select(f => ItemName(f) + ": " + Default(f.Type, node))) + " }";
            // A property's, which the methods can't use but JSON (and a JsObject) shows.
            if (TextDefault(t) is { } text) return Str(text);
            if (IsWide(t)) return Zero(t);
            if (IsTime(t)) return TimeZero(TimeOf(t));
            // (Any JSON: a method can't use it, only hold it.)
            if (t.ToDisplayString() == "System.Text.Json.JsonElement") return "null";
            if (t.ToDisplayString() == "System.Threading.CancellationToken") return "$noToken";
            if (t.ToDisplayString() == "System.Threading.Tasks.ValueTask") return "$done";
            if (t is INamedTypeSymbol { TypeArguments.Length: 1 } made && IsTask(t)) return "$finish(Promise.resolve(), " + Default(made.TypeArguments[0], node) + ")";
            if (t.ToDisplayString() == "System.Threading.CancellationTokenRegistration") return "null";
            if (IsIndex(t)) return "0";
            if (IsRange(t)) return "{ Start: 0, End: 0 }";
            if (t is INamedTypeSymbol pair && t.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.KeyValuePair<TKey, TValue>")
                return "{ key: " + Default(pair.TypeArguments[0], node) + ", value: " + Default(pair.TypeArguments[1], node) + " }";
            return node is null ? "null" : Error(node, $"'{t.ToDisplayString()}' has no default in JavaScript");
        }

        private void CheckType(ITypeSymbol type, SyntaxNode node, string? what)
        {
            var t = type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ? ((INamedTypeSymbol)type).TypeArguments[0] : type;
            if (t.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr)
                Error(node, $"{what ?? "the value"} is {t.ToDisplayString()}, whose size is the machine's; use int or long");
            else if (t.ToDisplayString() is "System.Half" or "System.Int128" or "System.UInt128" or "System.Numerics.BigInteger" or "System.Numerics.Complex" && !(t is INamedTypeSymbol number && WrittenAgain(number)))
                Error(node, $"{what ?? "the value"} is {t.ToDisplayString()}, which JavaScript numbers don't hold as .NET does; use int or double");
            else if (IsTask(t) && t is INamedTypeSymbol { TypeArguments.Length: 1 } outer && IsTask(outer.TypeArguments[0]) && node.Parent is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Unwrap" })
                Error(node, $"{what ?? "the value"} is a task of a task, which JavaScript's promises make one: awaiting it would await both");
            else if (t.TypeKind == TypeKind.Dynamic)
                Error(node, "dynamic isn't supported");
            else if (t.TypeKind == TypeKind.Pointer)
                Error(node, "pointers aren't supported");
        }

        private static bool IsTask(ITypeSymbol t) =>
            t.OriginalDefinition.ToDisplayString() is "System.Threading.Tasks.Task" or "System.Threading.Tasks.Task<TResult>"
                or "System.Threading.Tasks.ValueTask" or "System.Threading.Tasks.ValueTask<TResult>";

        private static bool IsString(ITypeSymbol? t) => t?.SpecialType == SpecialType.System_String;

        // double or float itself (not double?, which .NET sorts by its comparer, without moving NaNs first).
        private static bool IsFloatingPoint(ITypeSymbol? t) => t?.SpecialType is SpecialType.System_Double or SpecialType.System_Single;

        private static bool IsFloat(ITypeSymbol? t) => Underlying(t)?.SpecialType == SpecialType.System_Single;

        // The runtime function that writes a number as .NET does: a float has fewer digits (0.1f is "0.1").
        // An integer's text needs only the culture's minus sign: not $num's NaN, infinity and E+ forms (a smaller script).
        private static string NumberText(ITypeSymbol? t) =>
            IsDecimalType(t) ? "$numD" : IsWide(Underlying(t)) ? "$numI" : IsFloat(t) ? "$numF" : IntRange(t) is not null && Underlying(t)?.TypeKind != TypeKind.Enum ? "$numI" : "$num";

        private static bool IsChar(ITypeSymbol? t) => Underlying(t)?.SpecialType == SpecialType.System_Char;

        private static bool IsBool(ITypeSymbol? t) => Underlying(t)?.SpecialType == SpecialType.System_Boolean;

        private static bool IsRecord(ITypeSymbol? t) => t is { IsRecord: true, IsReferenceType: true };

        private static bool IsIntegral(ITypeSymbol? t) => Underlying(t)?.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int16
            or SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_UInt16 or SpecialType.System_UInt32;

        private static bool IsNumeric(ITypeSymbol? t) => IsIntegral(t) || Underlying(t)?.SpecialType is SpecialType.System_Double or SpecialType.System_Single;

        // (Without the ? of a var's IDisposable?, which would be another name.)
        private static ITypeSymbol? Underlying(ITypeSymbol? t) =>
            t is not null && t.TypeKind > TypeKind.FunctionPointer ? t : // (an extension block's, which has no annotation)
            (t is INamedTypeSymbol n && n.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ? n.TypeArguments[0] : t)?.WithNullableAnnotation(NullableAnnotation.None);

        private bool IsNaN(ExpressionSyntax e) => _model.GetConstantValue(e, _ct).Value is double d && double.IsNaN(d) || _model.GetConstantValue(e, _ct).Value is float f && float.IsNaN(f);

        private bool IsNullLiteral(ExpressionSyntax e) => e.IsKind(SyntaxKind.NullLiteralExpression)
                                                          || _model.GetConstantValue(e, _ct) is { HasValue: true, Value: null };

        private static string? Attribute(ISymbol symbol, string name) =>
            symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == name)?.ConstructorArguments.FirstOrDefault().Value as string;

        // ---------------------------------------------------------------- text

        private void Use(SyntaxTree tree)
        {
            if (!_models.TryGetValue(tree, out var model)) _models[tree] = model = ModelIn(_compilation, tree);
            _model = model;
        }

        private string Error(SyntaxNode node, string reason)
        {
            var text = node.ToString().Replace("\r", "").Replace("\n", " ");
            if (text.Length > 60) text = text.Substring(0, 57) + "...";
            var (location, at) = (node.GetLocation(), node);
            if (InstanceOf(node.SyntaxTree) is { } instance) reason += " (with " + instance.With + ")";
            if (ClientSources.ProjectOf(node.SyntaxTree) is { } project && _asked is not null)
            {
                var member = node.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault(m => m is not BaseTypeDeclarationSyntax);
                reason = "in '" + project + "', " + (member is null ? "" : "'" + Model(node.SyntaxTree).GetDeclaredSymbol(member is BaseFieldDeclarationSyntax f ? f.Declaration.Variables[0] : member, _ct)?.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat) + "': ") + (reason.StartsWith("'" + text, StringComparison.Ordinal) ? "" : "'" + text + "' ") + reason;
                text = _asked.ToString().Replace("\r", "").Replace("\n", " ");
                if (text.Length > 60) text = text.Substring(0, 57) + "...";
                (node, location) = (_asked, _asked.GetLocation());
            }
            if ((reason.EndsWith(Unresolved, StringComparison.Ordinal) || reason.EndsWith("is unknown here", StringComparison.Ordinal)) && (ClientSources.IsNewer(at.SyntaxTree) ?? (reason == Unresolved ? _compilation.SyntaxTrees.Select(ClientSources.IsNewer).FirstOrDefault(n => n is not null) : null)) is { } newer) reason += " (" + newer + ")";
            else if (reason.EndsWith(Unresolved, StringComparison.Ordinal) && ClientSources.ProjectOf(at.SyntaxTree) is { } from && ClientSources.FileLocal(_compilation, from, at) is { } local) reason = reason.Substring(0, reason.Length - Unresolved.Length) + "'" + local + "' " + FileLocal;
            // Some code is translated twice (as a value, then as text): its problems are reported once.
            if (!_reported.Add((node.SyntaxTree.FilePath, location.SourceSpan, reason))) return "undefined";
            _diagnostics.Add(new DiagnosticInfo(Diagnostics.NotTranslatable.Id,
                At(node),
                new EquatableArray<string>(new[] { text, reason, Near(at) })));
            return "undefined";
        }

        // .NET's types in what can't be translated, which the message needn't name: list[0], d["a"] (see ClientFramework.Named; not shown).
        private string Near(SyntaxNode node)
        {
            if (ClientSources.Original(_compilation) is not null || !_compilation.ContainsSyntaxTree(node.SyntaxTree) || node is not ExpressionSyntax) return "";
            var model = ModelOf(node);
            return string.Join(" ", node.DescendantNodesAndSelf().OfType<ExpressionSyntax>().Take(60).Select(e => model.GetTypeInfo(e, _ct).Type).OfType<INamedTypeSymbol>().Where(t => !IsAppCode(t)).Select(t => "'" + t.OriginalDefinition.ToDisplayString()).Distinct());
        }

        // What a translation gives, or null when it has problems, which aren't reported (but for what the framework's types, once here, solve).
        private string? Quietly(Func<string?> translate)
        {
            var (before, reported) = (_diagnostics.Count, new HashSet<(string, Microsoft.CodeAnalysis.Text.TextSpan, string)>(_reported));
            var made = translate();
            if (_diagnostics.Count == before || ClientSources.Original(_compilation) is null && ClientFramework.Named(_diagnostics.Skip(before).SelectMany(d => d.Arguments)).Any()) return made;
            _diagnostics.RemoveRange(before, _diagnostics.Count - before);
            _reported.Clear();
            _reported.UnionWith(reported);
            return null;
        }

        private LocationInfo At(SyntaxNode node)
        {
            if (InstanceOf(node.SyntaxTree) is { } instance && Origin(node, instance) is { } origin) return origin;
            var location = node.GetLocation();
            return new LocationInfo(node.SyntaxTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);
        }

        private string Literal(object? value, SyntaxNode? node) => value switch
        {
            null => "null",
            string s => Str(s),
            char c => Str(c.ToString()),
            bool b => b ? "true" : "false",
            double d => Number(d),
            float f => Number(f), // its exact value, 0.10000000149011612 for 0.1f, so arithmetic rounds as .NET's does; $numF writes "0.1"
            decimal or long or ulong => WideText(value),
            IFormattable n => n.ToString(null, CultureInfo.InvariantCulture),
            _ => node is null ? "null" : Error(node, "unsupported constant"),
        };

        private static string Number(double d) =>
            double.IsNaN(d) ? "NaN" : double.IsPositiveInfinity(d) ? "Infinity" : double.IsNegativeInfinity(d) ? "-Infinity" : d.ToString("R", CultureInfo.InvariantCulture);

        // Surrogates as \uXXXX: the script is served as UTF-8, where a lone one would become U+FFFD.
        private static string Surrogates(string s)
        {
            if (!s.Any(char.IsSurrogate)) return s;
            var sb = new StringBuilder(s.Length + 16);
            foreach (var c in s)
                if (char.IsSurrogate(c)) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            return sb.ToString();
        }
        public static string Str(string s)
        {
            var sb = new StringBuilder(s.Length + 2).Append('"');
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ' || c == (char)0x7f || c == (char)0x2028 || c == (char)0x2029 || c == '<' || char.IsSurrogate(c)) // a lone surrogate survives no UTF-8
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
        {
            "arguments", "await", "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "do",
            "else", "enum", "eval", "export", "extends", "false", "finally", "for", "function", "if", "implements", "import", "in",
            "instanceof", "interface", "let", "new", "null", "package", "private", "protected", "public", "return", "static",
            "super", "switch", "this", "throw", "true", "try", "typeof", "var", "void", "while", "with", "yield", "undefined",
            "NaN", "Infinity", "of", "async",
            // globals the templates use
            "document", "window", "navigator", "location", "history", "localStorage", "sessionStorage", "console", "fetch",
            "JSON", "Math", "Number", "String", "Error", "Array", "Object", "Promise", "setTimeout", "clearTimeout",
            "setInterval", "clearInterval", "globalThis", "Set",
        };

        private static string Name(string name) => Reserved.Contains(name) ? name + "$" : name;

        /// <summary>System.Text.Json's camelCase (JsonNamingPolicy.CamelCase): "URLValue" is "urlValue".</summary>
        public static string Camel(string name)
        {
            if (name.Length == 0 || !char.IsUpper(name[0])) return name;
            var chars = name.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (i == 1 && !char.IsUpper(chars[i])) break;
                var hasNext = i + 1 < chars.Length;
                if (i > 0 && hasNext && !char.IsUpper(chars[i + 1]))
                {
                    if (chars[i + 1] == ' ') chars[i] = char.ToLowerInvariant(chars[i]);
                    break;
                }
                chars[i] = char.ToLowerInvariant(chars[i]);
            }
            return new string(chars);
        }

        // Code that can be used as an operand or receiver without parentheses: a name, a call, a member, a literal...
        internal static string Wrap(string code) => IsAtomic(code) ? code : "(" + code + ")";

        private static bool IsAtomic(string code)
        {
            if (code.Length == 0 || char.IsDigit(code[0]) || code[0] == '{' || code[0] == Binding) return code.Length > 0 && code[0] == Binding;
            var depth = 0;
            char quote = '\0';
            var holes = new Stack<int>(); // the depth each open ${ of a template literal started at
            for (var i = 0; i < code.Length; i++)
            {
                var c = code[i];
                if (quote == '`')
                {
                    // In a template literal: ${ opens code (with its own strings, braces, templates) until its }.
                    if (c == '\\') i++;
                    else if (c == '`') quote = '\0';
                    else if (c == '$' && i + 1 < code.Length && code[i + 1] == '{')
                    {
                        holes.Push(depth++);
                        quote = '\0';
                        i++;
                    }
                    continue;
                }
                if (quote != '\0')
                {
                    if (c == '\\') i++;
                    else if (c == quote) quote = '\0';
                    continue;
                }
                switch (c)
                {
                    case '"': case '\'': case '`': quote = c; break;
                    case '(': case '[': case '{': depth++; break;
                    case ')': case ']': depth--; break;
                    case '}':
                        depth--;
                        if (holes.Count > 0 && holes.Peek() == depth)
                        {
                            holes.Pop();
                            quote = '`'; // back in the template literal
                        }
                        break;
                    case '?' when i + 1 < code.Length && code[i + 1] == '.' && depth == 0: i++; break;
                    default:
                        if (depth == 0 && (char.IsWhiteSpace(c) || "+-*/%<>=!&|^?:,~".IndexOf(c) >= 0)) return false;
                        break;
                }
            }
            return true;
        }

        // Code that reads the same value twice: a name or a chain of members, without calls (a.b, a?.b, a["my-prop"]), or
        // one with a constant default, as a DTO's value-type property reads ((a.b ?? 0)).
        private static bool IsSimple(string code) => SimpleCode.IsMatch(code);

        // A literal the translator writes: a number, a string, true, false, null.
        private static bool IsLiteralCode(string code) => Regex.IsMatch(code, @"^(-?[\d.]+(E[+-]?\d+)?|NaN|-?Infinity|true|false|null|""(?:[^""\\]|\\.)*"")$");

        private const string Chain = @"[A-Za-z_$][\w$]*(\??\.[A-Za-z_$][\w$]*|(\?\.)?\[""(?:[^""\\]|\\.)*""\]|(\?\.)?\[Symbol\.for\(""(?:[^""\\]|\\.)*""\)\])*";

        private static readonly Regex SimpleCode = new(
            "^(" + Chain + @"|\(" + Chain + @" \?\? (-?[\d.]+(E[+-]?\d+)?|NaN|-?Infinity|true|false|null|""(?:[^""\\]|\\.)*"")\))$", RegexOptions.CultureInvariant);

        private sealed class Writer
        {
            private readonly StringBuilder _sb = new();
            public int Indent;

            public Writer(int indent) => Indent = indent;

            public void Line(string text) => _sb.Append(' ', Indent * 2).Append(text).Append('\n');

            public void Append(string lines) => _sb.Append(lines);

            public override string ToString() => _sb.ToString();
        }
    }
}
