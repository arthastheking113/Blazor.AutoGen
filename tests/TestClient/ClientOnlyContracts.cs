using Blazor.AutoGen;
using Blazor.AutoGen.Browser;

namespace TestClient;

/// <summary>Runs in the browser only: the server project of the tests serves its script.</summary>
[ClientOnly]
public static partial class Ui
{
    public const string OpenClass = "open";

    public static void ToggleMenu(string id) => Dom.GetById(id)!.ClassList.Toggle(OpenClass);

    public static async Task CopyText(Element self, string sourceId)
    {
        await Clipboard.WriteText(Dom.GetById(sourceId)?.TextContent ?? "");
        self.TextContent = "Copied!";
    }

    public static void Remember(string key, int count, bool flag = true) => LocalStorage.Set(key, $"{count}:{flag}");
}
