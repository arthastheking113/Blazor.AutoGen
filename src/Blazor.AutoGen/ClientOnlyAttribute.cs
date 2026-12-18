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
    /// <c>Blazor.AutoGen.Browser</c> (Dom, Element, Clipboard, LocalStorage, Http...); calling these methods from .NET
    /// throws.
    /// </summary>
    /// <example>
    /// <code>
    /// [ClientOnly]
    /// public static partial class Ui
    /// {
    ///     public static void ToggleMenu(string id) => Dom.GetById(id).ClassList.Toggle("open");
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
    /// assembly that declares the class, so the server project that references it can serve it. Not for your code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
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
    }

    /// <summary>
    /// A data type's property initializer, translated to JavaScript. Written by the generator into the assembly that
    /// declares the type, because compiled code doesn't keep initializers: a <see cref="ClientOnlyAttribute"/> method in
    /// a project that references it gives a property missing from JSON this value, as System.Text.Json does. Not for your
    /// code.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class ClientDefaultAttribute : Attribute
    {
        /// <param name="type">The type's metadata name (<c>Namespace.Outer+Inner</c>).</param>
        /// <param name="property">The property's name.</param>
        /// <param name="script">The JavaScript of its initializer.</param>
        public ClientDefaultAttribute(string type, string property, string script)
        {
            Type = type;
            Property = property;
            Script = script;
        }

        /// <summary>The type's metadata name (<c>Namespace.Outer+Inner</c>).</summary>
        public string Type { get; }

        /// <summary>The property's name.</summary>
        public string Property { get; }

        /// <summary>The JavaScript of its initializer.</summary>
        public string Script { get; }
    }
}
