using System;
using System.Threading.Tasks;

namespace Blazor.AutoGen.Browser
{
    /// <summary>The browser window, for <see cref="ClientOnlyAttribute"/> methods.</summary>
    public static class Window
    {
        /// <summary>Opens the print dialog.</summary>
        [JsTemplate("window.print()")]
        public static void Print() => throw Browser.Only();

        /// <summary>Shows a message box.</summary>
        [JsTemplate("window.alert({0})")]
        public static void Alert(string message) => throw Browser.Only();

        /// <summary>Asks OK or Cancel; true for OK.</summary>
        [JsTemplate("window.confirm({0})")]
        public static bool Confirm(string message) => throw Browser.Only();

        /// <summary>Asks for a line of text; null when cancelled.</summary>
        [JsTemplate("window.prompt({0}, {1})")]
        public static string? Prompt(string message, string defaultValue = "") => throw Browser.Only();

        /// <summary>Opens a URL, in a new tab by default.</summary>
        [JsTemplate("window.open({0}, {1})")]
        public static void Open(string url, string target = "_blank") => throw Browser.Only();

        /// <summary>Scrolls the page to a position.</summary>
        [JsTemplate("window.scrollTo({ left: {0}, top: {1}, behavior: \"smooth\" })")]
        public static void ScrollTo(double x, double y) => throw Browser.Only();

        /// <summary>Waits, without blocking the page, as Task.Delay does (-1 waits for ever, below that throws).</summary>
        [JsTemplate("$delay({0})")]
        public static Task Delay(int milliseconds) => throw Browser.Only();

        /// <summary>Runs <paramref name="action"/> once, later; returns an id for <see cref="ClearTimeout"/>.</summary>
        [JsTemplate("setTimeout({0}, {1})")]
        public static int SetTimeout(Action action, int milliseconds) => throw Browser.Only();

        /// <summary>Cancels a <see cref="SetTimeout"/>.</summary>
        [JsTemplate("clearTimeout({0})")]
        public static void ClearTimeout(int id) => throw Browser.Only();

        /// <summary>Runs <paramref name="action"/> repeatedly; returns an id for <see cref="ClearInterval"/>.</summary>
        [JsTemplate("setInterval({0}, {1})")]
        public static int SetInterval(Action action, int milliseconds) => throw Browser.Only();

        /// <summary>Stops a <see cref="SetInterval"/>.</summary>
        [JsTemplate("clearInterval({0})")]
        public static void ClearInterval(int id) => throw Browser.Only();

        /// <summary>Whether a CSS media query matches, such as <c>"(prefers-color-scheme: dark)"</c>.</summary>
        [JsTemplate("window.matchMedia({0}).matches")]
        public static bool Matches(string mediaQuery) => throw Browser.Only();

        /// <summary>The viewport's width.</summary>
        public static double InnerWidth { [JsTemplate("window.innerWidth")] get => throw Browser.Only(); }

        /// <summary>The viewport's height.</summary>
        public static double InnerHeight { [JsTemplate("window.innerHeight")] get => throw Browser.Only(); }

        /// <summary>The page's address. Setting it navigates (a full page load).</summary>
        [JsTemplate("location.href")]
        public static string Location { get => throw Browser.Only(); set => throw Browser.Only(); }

        /// <summary>Reloads the page.</summary>
        [JsTemplate("location.reload()")]
        public static void Reload() => throw Browser.Only();

        /// <summary>Goes back in the history.</summary>
        [JsTemplate("history.back()")]
        public static void Back() => throw Browser.Only();
    }

    /// <summary>The clipboard (<c>navigator.clipboard</c>). Browsers allow it on HTTPS pages, in response to a click.</summary>
    public static class Clipboard
    {
        /// <summary>Copies text.</summary>
        [JsTemplate("navigator.clipboard.writeText({0})")]
        public static Task WriteText(string text) => throw Browser.Only();

        /// <summary>Reads the copied text (the browser may ask the user).</summary>
        [JsTemplate("navigator.clipboard.readText()")]
        public static Task<string> ReadText() => throw Browser.Only();
    }

    /// <summary>Strings kept in this browser for this site, across visits (<c>localStorage</c>).</summary>
    public static class LocalStorage
    {
        /// <summary>The value, or null.</summary>
        [JsTemplate("localStorage.getItem({0})")]
        public static string? Get(string key) => throw Browser.Only();

        /// <summary>Stores a value.</summary>
        [JsTemplate("localStorage.setItem({0}, {1})")]
        public static void Set(string key, string value) => throw Browser.Only();

        /// <summary>Removes a value.</summary>
        [JsTemplate("localStorage.removeItem({0})")]
        public static void Remove(string key) => throw Browser.Only();

        /// <summary>Removes every value.</summary>
        [JsTemplate("localStorage.clear()")]
        public static void Clear() => throw Browser.Only();
    }

    /// <summary>Strings kept for this tab until it closes (<c>sessionStorage</c>).</summary>
    public static class SessionStorage
    {
        /// <summary>The value, or null.</summary>
        [JsTemplate("sessionStorage.getItem({0})")]
        public static string? Get(string key) => throw Browser.Only();

        /// <summary>Stores a value.</summary>
        [JsTemplate("sessionStorage.setItem({0}, {1})")]
        public static void Set(string key, string value) => throw Browser.Only();

        /// <summary>Removes a value.</summary>
        [JsTemplate("sessionStorage.removeItem({0})")]
        public static void Remove(string key) => throw Browser.Only();

        /// <summary>Removes every value.</summary>
        [JsTemplate("sessionStorage.clear()")]
        public static void Clear() => throw Browser.Only();
    }

    /// <summary>The browser's developer console.</summary>
    public static class JsConsole
    {
        /// <summary>Logs a value.</summary>
        [JsTemplate("console.log({0})")]
        public static void Log(object? value) => throw Browser.Only();

        /// <summary>Logs a warning.</summary>
        [JsTemplate("console.warn({0})")]
        public static void Warn(object? value) => throw Browser.Only();

        /// <summary>Logs an error.</summary>
        [JsTemplate("console.error({0})")]
        public static void Error(object? value) => throw Browser.Only();
    }

    /// <summary>
    /// HTTP from the browser (<c>fetch</c>), with the browser's cookies. JSON is read and written as System.Text.Json
    /// does it with its web defaults: camelCase names, values checked against their types.
    /// </summary>
    public static class Http
    {
        /// <summary>GETs JSON; throws when the status isn't a success.</summary>
        [JsTemplate("fetch({0}, { headers: { \"Accept\": \"application/json\", \"X-Blazor-AutoGen\": \"1\" } }).then($r => { if (!$r.ok) throw new Error(\"HTTP \" + $r.status); return $r.status === 204 ? null : $r.json(); })")]
        public static Task<T> GetJson<T>(string url) => throw Browser.Only();

        /// <summary>POSTs <paramref name="body"/> as JSON and reads JSON back; throws when the status isn't a success.</summary>
        [JsTemplate("fetch({0}, { method: \"POST\", headers: { \"Content-Type\": \"application/json\", \"Accept\": \"application/json\", \"X-Blazor-AutoGen\": \"1\" }, body: JSON.stringify({1}) }).then($r => { if (!$r.ok) throw new Error(\"HTTP \" + $r.status); return $r.status === 204 ? null : $r.json(); })")]
        public static Task<T> PostJson<T>(string url, object? body) => throw Browser.Only();

        /// <summary>POSTs <paramref name="body"/> as JSON; throws when the status isn't a success.</summary>
        [JsTemplate("fetch({0}, { method: \"POST\", headers: { \"Content-Type\": \"application/json\", \"X-Blazor-AutoGen\": \"1\" }, body: JSON.stringify({1}) }).then($r => { if (!$r.ok) throw new Error(\"HTTP \" + $r.status); })")]
        public static Task PostJson(string url, object? body) => throw Browser.Only();

        /// <summary>Sends a GET and returns the response, whatever its status.</summary>
        [JsTemplate("fetch({0})")]
        public static Task<Response> Fetch(string url) => throw Browser.Only();
    }

    /// <summary>A <c>fetch</c> response.</summary>
    [BrowserType]
    public sealed class Response
    {
        private Response() { }

        /// <summary>Whether the status is 200-299.</summary>
        public bool Ok => throw Browser.Only();

        /// <summary>The status code.</summary>
        public int Status => throw Browser.Only();

        /// <summary>The body as text.</summary>
        public Task<string> Text() => throw Browser.Only();

        /// <summary>The body as JSON.</summary>
        [JsTemplate("{this}.json()")]
        public Task<T> Json<T>() => throw Browser.Only();
    }

    /// <summary>
    /// Any JavaScript value, for libraries and APIs the other browser types don't cover:
    /// <c>JsObject.Global("html2canvas").InvokeAsync&lt;JsObject&gt;(Dom.Body)</c>.
    /// </summary>
    [BrowserType]
    public sealed class JsObject
    {
        private JsObject() { }

        /// <summary>A global variable (<c>globalThis[name]</c>).</summary>
        [JsTemplate("(globalThis[{0}] ?? null)")]
        public static JsObject Global(string name) => throw Browser.Only();

        /// <summary>Any value, as a JsObject.</summary>
        [JsTemplate("{0}")]
        public static JsObject From(object? value) => throw Browser.Only();

        /// <summary>A property's value.</summary>
        [JsTemplate("({this}[{0}] ?? null)")]
        public T Get<T>(string name) => throw Browser.Only();

        /// <summary>Sets a property.</summary>
        [JsTemplate("{this}[{0}] = {1}")]
        public void Set(string name, object? value) => throw Browser.Only();

        /// <summary>Calls a method.</summary>
        [JsTemplate("$ext({this}, {0}, {1})")]
        public void Call(string name, params object?[] args) => throw Browser.Only();

        /// <summary>Calls a method and returns its result.</summary>
        [JsTemplate("$ext({this}, {0}, {1})")]
        public T Call<T>(string name, params object?[] args) => throw Browser.Only();

        /// <summary>Calls a method that returns a promise, to await.</summary>
        [JsTemplate("$extAsync({this}, {0}, {1})")]
        public Task<T> CallAsync<T>(string name, params object?[] args) => throw Browser.Only();

        /// <summary>Calls this value as a function.</summary>
        [JsTemplate("$ext({this}, null, {0})")]
        public T Invoke<T>(params object?[] args) => throw Browser.Only();

        /// <summary>Calls this value as a function that returns a promise, to await.</summary>
        [JsTemplate("$extAsync({this}, null, {0})")]
        public Task<T> InvokeAsync<T>(params object?[] args) => throw Browser.Only();

        /// <summary>The same value, as another type.</summary>
        [JsTemplate("{this}")]
        public T As<T>() => throw Browser.Only();
    }
}
