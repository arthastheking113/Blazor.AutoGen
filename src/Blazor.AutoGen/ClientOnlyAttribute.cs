using System;
using System.ComponentModel;

namespace Blazor.AutoGen
{
    /// <summary>
    /// Runs this class's methods in the browser, as JavaScript, without the server: no SignalR message, no circuit, no
    /// WebAssembly. The generator translates each method body (a subset of C#: see the README) to JavaScript, which
    /// <c>MapRemoteServices()</c> serves at <c>_blazor-autogen/client.js</c>, and adds a nested <c>Js</c> class whose
    /// methods return the JavaScript that calls them, for HTML event attributes. The class must be a non-nested,
    /// non-generic <c>static partial</c> class holding only methods and constants. Use the browser through the types in
    /// <c>Blazor.AutoGen.Browser</c> (Dom, Element, Clipboard, LocalStorage, Http...). Called from .NET, a method runs its
    /// C#, and those types' members throw <see cref="NotSupportedException"/>.
    /// </summary>
    /// <example>
    /// <code>
    /// [ClientOnly]
    /// public static partial class Ui
    /// {
    ///     public static void ToggleMenu(string id) => Dom.GetById(id)!.ClassList.Toggle("open");
    /// }
    ///
    /// &lt;!-- in a component: runs in the browser, in every render mode, static SSR included --&gt;
    /// &lt;button onclick="@(Ui.Js.ToggleMenu("menu"))"&gt;Menu&lt;/button&gt;
    ///
    /// &lt;!-- in App.razor, after blazor.web.js --&gt;
    /// &lt;script src="@BlazorAutoGenScripts.Src"&gt;&lt;/script&gt;
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class ClientOnlyAttribute : Attribute
    {
    }

    /// <summary>
    /// The JavaScript translated from a <see cref="ClientOnlyAttribute"/> class. Written by the generator into the
    /// assembly that declares the class (on a type it adds, <c>Blazor.AutoGen.Generated.ClientScripts</c>), so the server
    /// project that references it can serve it. Not for your code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class ClientScriptAttribute : Attribute
    {
        /// <param name="name">The class's full name, the key of its methods in <c>globalThis.BlazorAutoGen</c>.</param>
        /// <param name="script">The JavaScript.</param>
        public ClientScriptAttribute(string name, string script)
        {
            Name = name;
            Script = script;
        }

        /// <summary>The class's full name, the key of its methods in <c>globalThis.BlazorAutoGen</c>.</summary>
        public string Name { get; }

        /// <summary>The JavaScript.</summary>
        public string Script { get; }

        /// <summary>Which types of objects the script tells apart, for the projects that call it: it knows none of theirs.</summary>
        public string? Kinds { get; set; }
    }

    /// <summary>
    /// A data type's property initializer, or a constructor that runs code, translated to JavaScript. Written by the
    /// generator into the assembly that declares the type (on a type it adds, <c>Blazor.AutoGen.Generated.ClientDefaults</c>),
    /// because compiled code doesn't keep them: a
    /// <see cref="ClientOnlyAttribute"/> method in a project that references it makes the type, and reads it from JSON,
    /// as .NET does. Not for your code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class ClientDefaultAttribute : Attribute
    {
        /// <param name="type">The type's metadata name (<c>Namespace.Outer+Inner</c>).</param>
        /// <param name="property">The property's name, or the constructor's (<c>.ctor(System.Int32)</c>).</param>
        /// <param name="script">The JavaScript of its initializer, or the constructor as a function of the object and its
        /// parameters (<c>!</c> and why, when it can't be translated). Type and property empty: the project doesn't record its types.</param>
        public ClientDefaultAttribute(string type, string property, string script)
        {
            Type = type;
            Property = property;
            Script = script;
        }

        /// <summary>The type's metadata name (<c>Namespace.Outer+Inner</c>).</summary>
        public string Type { get; }

        /// <summary>The property's name, or the constructor's (<c>.ctor(System.Int32)</c>).</summary>
        public string Property { get; }

        /// <summary>The JavaScript of its initializer, or of the constructor.</summary>
        public string Script { get; }
    }
}
