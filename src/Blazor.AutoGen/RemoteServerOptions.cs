#if NET8_0_OR_GREATER
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Blazor.AutoGen
{
    /// <summary>
    /// Settings for the generated remote endpoints, set in the server's
    /// <c>builder.Services.AddRemoteServices(o => ...)</c>.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddRemoteServices(o =>
    /// {
    ///     WireJson.Configure(o.Json);   // the same method the client passes to AddRemoteClients(configureJson: ...)
    ///     o.CompressResponses = true;
    /// });
    /// </code>
    /// </example>
    public sealed class RemoteServerOptions
    {
        /// <summary>
        /// The wire JSON options. Starts with the minimal API defaults (web settings, no escaping of non-ASCII text).
        /// The endpoints deliberately ignore the app-wide ConfigureHttpJsonOptions / MVC (Newtonsoft) settings: make the
        /// same changes the client makes in AddRemoteClients(configureJson: ...). For NativeAOT, or with reflection
        /// turned off, add your source-generated context: <c>o.Json.TypeInfoResolverChain.Add(AppJsonContext.Default)</c>.
        /// </summary>
        public JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        /// <summary>
        /// Compresses remote endpoint responses of 1 KB or more with Brotli (or gzip, when that's all the client
        /// accepts), for clients that send Accept-Encoding. Only these endpoints are affected, over HTTPS too. Default:
        /// false. Over HTTPS, compressing a response that contains both a secret and text an attacker controls can leak
        /// the secret (BREACH). See the README's "Smaller responses" section.
        /// </summary>
        public bool CompressResponses { get; set; }

        /// <summary>
        /// GET and DELETE endpoints answer 403 to a request the browser marks as cross-site that lacks the
        /// X-Blazor-AutoGen header the generated client sends (a link, form, img, script or plain fetch on another site),
        /// so another site can't make a signed-in user's browser call them (CSRF). Default: true. Turn it off only if other sites must reach these endpoints with plain links or embeds,
        /// and no GET or DELETE method changes data.
        /// </summary>
        public bool RefuseCrossSiteRequests { get; set; } = true;

        /// <summary>
        /// Checks <c>[Authorize]</c> (on the interface method, the implementation class or method) for in-process calls
        /// too: prerendering and Interactive Server call the service directly, without the endpoint. A user the policy
        /// refuses gets <see cref="System.UnauthorizedAccessException"/>. The user is the AuthenticationStateProvider's;
        /// outside a render or circuit (a background job), the request's when IHttpContextAccessor is registered, else
        /// nobody. Applies to the registrations made before or by AddRemoteServices(), except singletons. Default: true.
        /// Route group conventions (<c>MapRemoteServices().RequireAuthorization()</c>) and the fallback policy still
        /// protect only the endpoints.
        /// </summary>
        public bool AuthorizeInProcessCalls { get; set; } = true;

        /// <summary>
        /// Fails at startup, with <see cref="System.InvalidOperationException"/>, instead of logging a warning, when the
        /// <c>[Authorize]</c> rules of a remote interface can't all be verified: its implementation is registered with a
        /// factory (the endpoint can't read the class's attributes, so this fails even when no <c>[Authorize]</c> is
        /// visible), or, with <see cref="AuthorizeInProcessCalls"/>, it has <c>[Authorize]</c> and is registered as a
        /// singleton or after <c>AddRemoteServices()</c> (its in-process calls aren't checked). Singletons registered
        /// before it fail in <c>AddRemoteServices()</c>; the other cases are found by <c>MapRemoteServices()</c>, so an
        /// app that never calls it (Interactive Server only) isn't checked for them. Default: false.
        /// </summary>
        public bool StrictAuthorization { get; set; }

        /// <summary>
        /// Validates every request with DataAnnotations before the service is called: attributes such as
        /// <c>[Required]</c> or <c>[Range]</c> on the interface method's parameters, and the attributes and
        /// <c>IValidatableObject</c> of the DTOs they carry, nested objects and collection items included. A request that
        /// fails gets 400 with validation problem details (an <c>errors</c> object keyed by the JSON path, such as
        /// <c>order.lines[0].quantity</c>), and the client's exception message lists them. In-process calls (prerendering,
        /// Interactive Server) aren't validated: the caller is your own code. Default: true.
        /// </summary>
        public bool ValidateRequests { get; set; } = true;

        /// <summary>
        /// With <see cref="ValidateRequests"/>, the most objects (DTOs, collections, boxed structs) one request's
        /// validation walks. A request with more gets 400: what isn't walked isn't validated. Raise it for bulk
        /// endpoints. Must be at least 1. Default: 100000.
        /// </summary>
        public int MaxValidatedObjects
        {
            get => _maxValidatedObjects;
            set => _maxValidatedObjects = value >= 1 ? value
                : throw new System.ArgumentOutOfRangeException(nameof(value), value, "MaxValidatedObjects must be at least 1; to skip validation, set ValidateRequests to false.");
        }

        private int _maxValidatedObjects = 100000;

        /// <summary>
        /// Lists the remote endpoints in ApiExplorer, so OpenAPI documents (<c>AddOpenApi()</c>, Swashbuckle, NSwag)
        /// describe them as they travel: route and query parameters, the JSON body (one object with a property per
        /// parameter), multipart uploads, and the result. Needs <c>AddEndpointsApiExplorer()</c> (or an OpenAPI package
        /// that adds it). Default: false, which keeps them out of the document.
        /// </summary>
        public bool DescribeEndpoints { get; set; }
    }
}
#endif
