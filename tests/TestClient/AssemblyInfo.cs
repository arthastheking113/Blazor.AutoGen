using Blazor.AutoGen;

// These contracts test POST behaviour (bodies, raw POST requests, routes), so they keep every method POST unless it
// says otherwise. Method names picking the HTTP method (the default) is tested by TestNamedContracts.
[assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)]
