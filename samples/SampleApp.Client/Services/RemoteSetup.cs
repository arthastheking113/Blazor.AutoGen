using Blazor.AutoGen;

// Method names choose the HTTP method for every [Remote] interface in this project:
// Get/Find/List/Search/Count/Fetch/Load -> GET (when every parameter fits in a query string),
// Delete/Remove -> DELETE, Update/Replace -> PUT, Patch -> PATCH, anything else -> POST.
// A Method on [Remote] always wins. Before turning this on in your app, read the README's warning:
// a method named like a read must not change data, because another site can make a browser send a GET.
[assembly: RemoteConvention(HttpMethods = RemoteHttpMethods.FromName)]
