using System;

#pragma warning disable CA1822 // members are templates for JavaScript, never called
namespace Blazor.AutoGen.Browser
{
    /// <summary>The page's document, for <see cref="ClientOnlyAttribute"/> methods.</summary>
    public static class Dom
    {
        /// <summary>The element with this id, or null (<c>document.getElementById</c>).</summary>
        [JsTemplate("document.getElementById({0})")]
        public static Element? GetById(string id) => throw Browser.Only();

        /// <summary>The first element the CSS selector matches, or null (<c>document.querySelector</c>).</summary>
        [JsTemplate("document.querySelector({0})")]
        public static Element? Query(string selector) => throw Browser.Only();

        /// <summary>Every element the CSS selector matches (<c>document.querySelectorAll</c>, as an array).</summary>
        [JsTemplate("[...document.querySelectorAll({0})]")]
        public static Element[] QueryAll(string selector) => throw Browser.Only();

        /// <summary>A new element (<c>document.createElement</c>).</summary>
        [JsTemplate("document.createElement({0})")]
        public static Element CreateElement(string tagName) => throw Browser.Only();

        /// <summary>The <c>&lt;body&gt;</c> element.</summary>
        public static Element Body { [JsTemplate("document.body")] get => throw Browser.Only(); }

        /// <summary>The <c>&lt;html&gt;</c> element (<c>document.documentElement</c>), where themes usually go.</summary>
        public static Element Root { [JsTemplate("document.documentElement")] get => throw Browser.Only(); }

        /// <summary>The element that has the focus, or null.</summary>
        public static Element? ActiveElement { [JsTemplate("document.activeElement")] get => throw Browser.Only(); }

        /// <summary>The page's title.</summary>
        [JsTemplate("document.title")]
        public static string Title { get => throw Browser.Only(); set => throw Browser.Only(); }
    }

    /// <summary>A file the user picked: see <see cref="Element.Files"/>.</summary>
    [BrowserType]
    public sealed class BrowserFile
    {
        private BrowserFile() { }

        /// <summary>The file's name, without a path.</summary>
        public string Name => throw Browser.Only();

        /// <summary>The size in bytes.</summary>
        [JsTemplate("BigInt({this}.size)")]
        public long Size => throw Browser.Only();

        /// <summary>The media type the browser takes it for (<c>image/png</c>), or an empty string.</summary>
        [JsTemplate("{this}.type")]
        public string ContentType => throw Browser.Only();

        /// <summary>
        /// The file's bytes, all in memory. For a <c>[Remote]</c> method that takes a <see cref="System.IO.Stream"/>:
        /// <c>new MemoryStream(await file.ReadAsync())</c>.
        /// </summary>
        [JsTemplate("{this}.arrayBuffer().then(b => Array.from(new Uint8Array(b)))")]
        public System.Threading.Tasks.Task<byte[]> ReadAsync() => throw Browser.Only();

        /// <summary>The file's text, read as UTF-8.</summary>
        [JsTemplate("{this}.text()")]
        public System.Threading.Tasks.Task<string> ReadTextAsync() => throw Browser.Only();
    }

    /// <summary>An HTML element. Members use the DOM's names in camelCase.</summary>
    [BrowserType]
    public sealed class Element
    {
        private Element() { }

        /// <summary>The <c>id</c>.</summary>
        public string Id { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The tag name, in upper case for HTML elements.</summary>
        public string TagName => throw Browser.Only();

        /// <summary>The text of the element and its descendants.</summary>
        public string TextContent { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The rendered text.</summary>
        public string InnerText { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The HTML inside the element. Never set it to text you didn't write: that's how script injection happens.</summary>
        [JsTemplate("{this}.innerHTML")]
        public string InnerHtml { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The <c>class</c> attribute.</summary>
        public string ClassName { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The classes, to add, remove or toggle one.</summary>
        public ClassList ClassList => throw Browser.Only();

        /// <summary>The inline style.</summary>
        public Style Style => throw Browser.Only();

        /// <summary>An input's, select's or textarea's value.</summary>
        public string Value { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>Whether a checkbox or radio button is checked.</summary>
        public bool Checked { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The files picked in an <c>&lt;input type="file"&gt;</c>; empty for other elements.</summary>
        [JsTemplate("[...({this}.files ?? [])]")]
        public BrowserFile[] Files => throw Browser.Only();

        /// <summary>Whether a control is disabled.</summary>
        public bool Disabled { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The <c>hidden</c> attribute.</summary>
        public bool Hidden { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The vertical scroll position.</summary>
        public double ScrollTop { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The parent element, or null.</summary>
        [JsTemplate("{this}.parentElement")]
        public Element? Parent => throw Browser.Only();

        /// <summary>The child elements.</summary>
        [JsTemplate("[...{this}.children]")]
        public Element[] Children => throw Browser.Only();

        /// <summary>An attribute's value, or null.</summary>
        public string? GetAttribute(string name) => throw Browser.Only();

        /// <summary>Sets an attribute.</summary>
        public void SetAttribute(string name, string value) => throw Browser.Only();

        /// <summary>Removes an attribute.</summary>
        public void RemoveAttribute(string name) => throw Browser.Only();

        /// <summary>Whether the element has the attribute.</summary>
        public bool HasAttribute(string name) => throw Browser.Only();

        /// <summary>Adds the attribute if it's missing, removes it otherwise; returns whether it's there now.</summary>
        public bool ToggleAttribute(string name) => throw Browser.Only();

        /// <summary>A <c>data-*</c> value: <c>GetData("userId")</c> reads <c>data-user-id</c>.</summary>
        [JsTemplate("({this}.dataset[{0}] ?? null)")]
        public string? GetData(string name) => throw Browser.Only();

        /// <summary>Sets a <c>data-*</c> value: <c>SetData("userId", "7")</c> sets <c>data-user-id</c>.</summary>
        [JsTemplate("{this}.dataset[{0}] = {1}")]
        public void SetData(string name, string value) => throw Browser.Only();

        /// <summary>The first descendant the CSS selector matches, or null.</summary>
        [JsTemplate("{this}.querySelector({0})")]
        public Element? Query(string selector) => throw Browser.Only();

        /// <summary>Every descendant the CSS selector matches.</summary>
        [JsTemplate("[...{this}.querySelectorAll({0})]")]
        public Element[] QueryAll(string selector) => throw Browser.Only();

        /// <summary>The element itself or its nearest ancestor the CSS selector matches, or null.</summary>
        public Element? Closest(string selector) => throw Browser.Only();

        /// <summary>Whether the CSS selector matches the element.</summary>
        public bool Matches(string selector) => throw Browser.Only();

        /// <summary>Adds a child at the end.</summary>
        public void AppendChild(Element child) => throw Browser.Only();

        /// <summary>Removes the element from the page.</summary>
        public void Remove() => throw Browser.Only();

        /// <summary>Gives the element the focus.</summary>
        public void Focus() => throw Browser.Only();

        /// <summary>Takes the focus away.</summary>
        public void Blur() => throw Browser.Only();

        /// <summary>Clicks it.</summary>
        public void Click() => throw Browser.Only();

        /// <summary>Scrolls it into view, smoothly.</summary>
        [JsTemplate("{this}.scrollIntoView({ behavior: \"smooth\" })")]
        public void ScrollIntoView() => throw Browser.Only();

        /// <summary>Shows it full screen.</summary>
        public System.Threading.Tasks.Task RequestFullscreen() => throw Browser.Only();

        /// <summary>Runs <paramref name="handler"/> on each event of this type (<c>"click"</c>, <c>"input"</c>...).</summary>
        public void AddEventListener(string type, Action<Event> handler) => throw Browser.Only();

        /// <summary>
        /// Stops a handler <see cref="AddEventListener"/> added. Give it the same handler: a method's name
        /// (<c>Ui.OnKey</c>), or the variable that holds the lambda. A lambda written again is another handler.
        /// </summary>
        public void RemoveEventListener(string type, Action<Event> handler) => throw Browser.Only();
    }

    /// <summary>An element's classes.</summary>
    [BrowserType]
    public sealed class ClassList
    {
        private ClassList() { }

        /// <summary>Adds the classes.</summary>
        [JsTemplate("{this}.add(...{0})")]
        public void Add(params string[] names) => throw Browser.Only();

        /// <summary>Removes the classes.</summary>
        [JsTemplate("{this}.remove(...{0})")]
        public void Remove(params string[] names) => throw Browser.Only();

        /// <summary>Adds the class if it's missing, removes it otherwise; returns whether it's there now.</summary>
        public bool Toggle(string name) => throw Browser.Only();

        /// <summary>Adds the class when <paramref name="force"/> is true, removes it otherwise.</summary>
        public bool Toggle(string name, bool force) => throw Browser.Only();

        /// <summary>Whether the element has the class.</summary>
        public bool Contains(string name) => throw Browser.Only();

        /// <summary>Replaces a class with another.</summary>
        public bool Replace(string oldName, string newName) => throw Browser.Only();
    }

    /// <summary>An element's inline style.</summary>
    [BrowserType]
    public sealed class Style
    {
        private Style() { }

        /// <summary>The <c>display</c> property.</summary>
        public string Display { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The <c>color</c> property.</summary>
        public string Color { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The <c>background-color</c> property.</summary>
        public string BackgroundColor { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The <c>width</c> property.</summary>
        public string Width { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>The <c>height</c> property.</summary>
        public string Height { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>A property by its CSS name (<c>"max-height"</c>, <c>"--accent"</c>), or "".</summary>
        public string GetPropertyValue(string name) => throw Browser.Only();

        /// <summary>Sets a property by its CSS name.</summary>
        public void SetProperty(string name, string value) => throw Browser.Only();

        /// <summary>Removes a property by its CSS name.</summary>
        public string RemoveProperty(string name) => throw Browser.Only();
    }

    /// <summary>A DOM event. A <see cref="ClientOnlyAttribute"/> method parameter of this type receives the event that runs it.</summary>
    [BrowserType]
    public sealed class Event
    {
        private Event() { }

        /// <summary>The event type, such as <c>"click"</c>.</summary>
        public string Type => throw Browser.Only();

        /// <summary>The key, for keyboard events (<c>"Enter"</c>, <c>"a"</c>).</summary>
        public string Key => throw Browser.Only();

        /// <summary>The element the event happened on.</summary>
        public Element Target => throw Browser.Only();

        /// <summary>The element whose handler is running. Read it before the first <c>await</c>: the browser clears it when the handler returns.</summary>
        public Element CurrentTarget => throw Browser.Only();

        /// <summary>Whether Ctrl was down.</summary>
        public bool CtrlKey => throw Browser.Only();

        /// <summary>Whether Shift was down.</summary>
        public bool ShiftKey => throw Browser.Only();

        /// <summary>Whether Alt was down.</summary>
        public bool AltKey => throw Browser.Only();

        /// <summary>Whether the Meta (Windows, Command) key was down.</summary>
        public bool MetaKey => throw Browser.Only();

        /// <summary>The pointer's horizontal position in the viewport.</summary>
        public double ClientX => throw Browser.Only();

        /// <summary>The pointer's vertical position in the viewport.</summary>
        public double ClientY => throw Browser.Only();

        /// <summary>Stops the browser's default action (following a link, submitting a form).</summary>
        public void PreventDefault() => throw Browser.Only();

        /// <summary>Stops the event from reaching the parent elements.</summary>
        public void StopPropagation() => throw Browser.Only();
    }
}
