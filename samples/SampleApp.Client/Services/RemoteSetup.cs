// Method names choose the HTTP method for every [Remote] interface, with nothing to set up:
// Get/Find/List/Search/Count/Fetch/Load -> GET (when every parameter fits in a query string),
// Delete/Remove -> DELETE, Update/Replace -> PUT, Patch -> PATCH, anything else -> POST.
// A Method on [Remote] always wins. A method named like a read must not change data, because another site can make
// a browser send a GET; give such a method [Remote(Method = RemoteHttpMethod.Post)].
//
// To make every method POST unless it says otherwise, as before 0.1.0-preview.9:
// [assembly: Blazor.AutoGen.RemoteConvention(HttpMethodInference = Blazor.AutoGen.RemoteHttpMethodInference.AlwaysPost)]
