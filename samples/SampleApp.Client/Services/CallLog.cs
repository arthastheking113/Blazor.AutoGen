using Blazor.AutoGen;

namespace SampleApp.Client.Services;

/// <summary>The remote calls this user made, newest first. Only WebAssembly calls go over HTTP, so only they show up.</summary>
public sealed class CallLog
{
    private readonly List<string> _entries = [];

    public event Action? Changed;

    public IReadOnlyList<string> Entries => _entries;

    public void Add(string entry)
    {
        _entries.Insert(0, entry);
        if (_entries.Count > 12) _entries.RemoveAt(_entries.Count - 1);
        Changed?.Invoke();
    }
}

/// <summary>An IRemoteCallFilter: sees every call the generated proxies make, here to log its HTTP method.</summary>
public sealed class CallLogFilter(CallLog log) : IRemoteCallFilter
{
    public async Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
    {
        var arguments = string.Join(", ", context.ParameterNames.Select((name, i) => $"{name}={Show(context.Arguments[i])}"));
        try
        {
            var result = await next(context);
            log.Add($"{context.Request.Method} {context.Request.RequestUri} ({arguments}) -> OK");
            return result;
        }
        catch (HttpRequestException e)
        {
            log.Add($"{context.Request.Method} {context.Request.RequestUri} ({arguments}) -> {(int?)e.StatusCode} {e.StatusCode}");
            throw;
        }
    }

    private static string Show(object? value) => value switch
    {
        null => "null",
        string s => $"\"{s}\"",
        System.Collections.IEnumerable items => "[" + string.Join(", ", items.Cast<object?>().Select(Show)) + "]",
        _ => value.ToString() ?? "",
    };
}
