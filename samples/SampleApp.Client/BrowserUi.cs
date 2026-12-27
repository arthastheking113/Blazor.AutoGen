using Blazor.AutoGen;
using Blazor.AutoGen.Browser;
using SampleApp.Client.Services;

namespace SampleApp.Client;

// Runs in the browser only. The generator translates these methods to JavaScript, MapRemoteServices() serves it, and
// BrowserUi.Js writes the onclick attributes that call them: no SignalR message, no circuit, no WebAssembly download.
[ClientOnly]
public static partial class BrowserUi
{
    public static void TogglePanel(Element self, string panelId)
    {
        var panel = Dom.GetById(panelId);
        if (panel is null) return;
        panel.Hidden = !panel.Hidden;
        self.TextContent = panel.Hidden ? "Show details" : "Hide details";
        self.SetAttribute("aria-expanded", panel.Hidden ? "false" : "true");
    }

    public static async Task Copy(Element self, string sourceId)
    {
        await Clipboard.WriteText(Dom.GetById(sourceId)?.TextContent ?? "");
        self.TextContent = "Copied!";
        await Window.Delay(1500);
        self.TextContent = "Copy";
    }

    public static void Print() => Window.Print();

    public static void ToggleTheme(string statusId)
    {
        var theme = LocalStorage.Get("theme") == "dark" ? "light" : "dark";
        LocalStorage.Set("theme", theme);
        Dom.Root.SetAttribute("data-bs-theme", theme);
        Show(statusId, $"Theme: {theme} (kept in localStorage)");
    }

    public static void Tally(Element self)
    {
        var count = int.Parse(self.GetData("count") ?? "0") + 1;
        self.SetData("count", count.ToString());
        self.TextContent = $"Clicked {count} time{(count == 1 ? "" : "s")}";
    }

    // IProductService is the [Remote] interface the pages use: here a call on it is a fetch to its endpoint.
    public static async Task CountProducts(Element self, IProductService products, string statusId)
    {
        self.Disabled = true;
        try
        {
            var count = await products.CountAsync();
            Show(statusId, $"{count} products, fetched by the browser itself");
        }
        catch (Exception e)
        {
            Show(statusId, "Failed: " + e.Message);
        }
        finally
        {
            self.Disabled = false;
        }
    }

    private static void Show(string id, string text)
    {
        var status = Dom.GetById(id);
        if (status is not null) status.TextContent = text;
    }
}
