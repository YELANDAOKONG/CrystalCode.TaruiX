using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using CrystalCode.Engine.Configuration;
using CrystalCode.Server.Endpoints;
using CrystalCode.Server.Hosting;
using CrystalCode.Server.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;

namespace TaruiApplication;

/// <summary>
/// Reuses Crystal Code's request delegates as ordinary in-process functions.
/// Only the listed Bridge methods can select a handler. No host or listener is created.
/// </summary>
internal sealed class CrystalOperations : IEndpointRouteBuilder
{
    public const string Client = "desktop";

    // Parameters in braces come directly from Bridge params, without URL encoding.
    public static readonly IReadOnlyDictionary<string, string> Methods = new Dictionary<string, string>
    {
        ["crystal.info"] = "GET /info",
        ["crystal.snapshot"] = "GET /snapshot",
        ["crystal.session.stats"] = "GET /session/stats",
        ["crystal.stats"] = "GET /stats",
        ["crystal.input"] = "POST /input",
        ["crystal.interrupt"] = "POST /interrupt",
        ["crystal.queue.retract"] = "POST /queue/retract",
        ["crystal.mode"] = "POST /mode",
        ["crystal.verbose"] = "POST /verbose",
        ["crystal.draft"] = "PUT /draft",
        ["crystal.resources.upload"] = "POST /resources/{kind}",
        ["crystal.resources.get"] = "GET /resources/{kind}/{number}",
        ["crystal.quickPrompts"] = "GET /quick-prompts",
        ["crystal.quickPrompts.send"] = "POST /quick-prompts/{name}/send",
        ["crystal.side.cancel"] = "POST /side/cancel",
        ["crystal.side.clear"] = "POST /side/clear",
        ["crystal.children"] = "GET /children",
        ["crystal.children.get"] = "GET /children/{id}",
        ["crystal.export"] = "GET /export",
        ["crystal.interactions"] = "GET /interactions",
        ["crystal.interactions.resolve"] = "POST /interactions/{id}",
        ["crystal.sessions"] = "GET /sessions",
        ["crystal.sessions.category"] = "PUT /sessions/{id}/category",
        ["crystal.models"] = "GET /models",
        ["crystal.options"] = "GET /options",
        ["crystal.options.set"] = "PUT /options/{id}",
        ["crystal.agents"] = "GET /agents",
        ["crystal.skills"] = "GET /skills",
        ["crystal.mcp"] = "GET /mcp",
        ["crystal.plugins"] = "GET /plugins",
        ["crystal.bash.previews"] = "GET /bash/previews",
        ["crystal.tasks"] = "GET /tasks",
        ["crystal.tasks.logs"] = "GET /tasks/{id}/logs",
        ["crystal.estimators"] = "GET /estimators",
        ["crystal.estimator"] = "GET /estimator",
        ["crystal.estimator.set"] = "PUT /estimator",
        ["crystal.estimator.estimate"] = "POST /estimator/estimate",
        ["crystal.estimator.statistics"] = "GET /estimator/statistics",
        ["crystal.estimator.reset"] = "DELETE /estimator/statistics",
        ["crystal.pursue"] = "GET /pursue",
        ["crystal.pursue.checks"] = "GET /pursue/checks",
        ["crystal.pursue.checks.get"] = "GET /pursue/checks/{id}",
        ["crystal.pursue.configuration"] = "GET /pursue/configuration",
        ["crystal.pursue.limits.set"] = "PUT /pursue/limits/{name}"
    };

    private readonly Dictionary<string, RouteEndpoint> _handlers = new(StringComparer.Ordinal);

    public ServerSession Session { get; }
    public ClientRegistry Clients { get; } = new();
    public IServiceProvider ServiceProvider { get; }
    public ICollection<EndpointDataSource> DataSources { get; } = [];

    public IApplicationBuilder CreateApplicationBuilder() => new ApplicationBuilder(ServiceProvider);

    public CrystalOperations(ServerOptions options, ServerRuntime runtime, IServiceProvider services)
    {
        ServiceProvider = services;
        Session = new ServerSession(options, runtime);
        Clients.Disconnected += Session.Broker.Disconnected;
        Session.Broker.BindConnections(Clients.IsConnected);

        ServerEndpoints.Map(this, new ServerContext(options, runtime, Session, null, Clients, new RequestLedger(),
            () => throw new InvalidOperationException("Use crystal.close to stop the session.")));
        var endpoints = DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToDictionary(endpoint => $"{Verb(endpoint)} {endpoint.RoutePattern.RawText}", StringComparer.Ordinal);
        foreach (var (method, operation) in Methods)
        {
            _handlers.Add(method, endpoints[operation]);
        }
    }

    private static string Verb(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods.Single();

    public async ValueTask<JsonElement> InvokeAsync(string method, JsonElement args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var endpoint = _handlers[method];
        var context = new DefaultHttpContext { RequestServices = ServiceProvider, RequestAborted = token };
        context.Items[AccessGuard.ClientItem] = Client;
        context.Items[AccessGuard.ScopeItem] = ServerScope.Admin;
        Bind(context.Request, endpoint, method, args);
        using var body = context.Request.Body;
        using var output = new MemoryStream();
        context.Response.Body = output;
        await endpoint.RequestDelegate!(context);
        return ReadResult(method, context.Response, output.GetBuffer().AsSpan(0, checked((int)output.Length)));
    }

    private static void Bind(HttpRequest request, RouteEndpoint endpoint, string method, JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Bridge params must be an object.");
        }

        request.Method = Verb(endpoint);
        foreach (var parameter in endpoint.RoutePattern.Parameters)
        {
            if (!args.TryGetProperty(parameter.Name, out var field)
                || field.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)
                || string.IsNullOrWhiteSpace(field.ToString()))
            {
                throw new ArgumentException($"{parameter.Name} is required.");
            }

            request.RouteValues[parameter.Name] = field.ToString();
        }

        var upload = method == "crystal.resources.upload";
        if (HttpMethods.IsGet(request.Method) || upload)
        {
            var query = new Dictionary<string, StringValues>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in args.EnumerateObject())
            {
                if (property.Name != "base64" && property.Value.ValueKind != JsonValueKind.Null)
                {
                    query[property.Name] = property.Value.ToString();
                }
            }

            request.Query = new QueryCollection(query);
        }

        if (HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method))
        {
            var body = method == "crystal.interactions.resolve" ? args.GetProperty("answer") : args;
            var bytes = upload ? ReadUpload(args) : JsonSerializer.SerializeToUtf8Bytes(body);
            request.Body = new MemoryStream(bytes, writable: false);
            request.ContentLength = bytes.Length;
            request.ContentType = upload ? "application/octet-stream" : "application/json";
        }
    }

    private static byte[] ReadUpload(JsonElement args)
    {
        var encoded = args.GetProperty("base64");
        var limit = args.GetProperty("kind").GetString() == "image"
            ? ResourceKinds.MaximumAttachmentBytes : ResourceKinds.MaximumSessionUploadBytes;
        if (encoded.GetString() is not { } text || text.Length > ((limit + 2) / 3) * 4)
        {
            throw new ArgumentException($"Expected base64 data for an attachment up to {limit} bytes.");
        }

        return encoded.GetBytesFromBase64();
    }

    private static JsonElement ReadResult(string method, HttpResponse response, ReadOnlySpan<byte> payload)
    {
        if (response.StatusCode >= 400)
        {
            var problem = JsonElement.Parse(payload);
            var detail = problem.TryGetProperty("detail", out var message) ? message.GetString() : "Request failed.";
            throw new InvalidOperationException($"{response.StatusCode} {detail}");
        }

        if (method == "crystal.export")
        {
            var disposition = response.GetTypedHeaders().ContentDisposition;
            var fileName = (disposition?.FileNameStar.Value ?? disposition?.FileName.Value)?.Trim('"');
            return JsonSerializer.SerializeToElement(new
            {
                fileName,
                mimeType = response.ContentType,
                text = Encoding.UTF8.GetString(payload)
            });
        }

        if (method == "crystal.resources.get"
            && response.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) != true)
        {
            var disposition = response.GetTypedHeaders().ContentDisposition;
            return JsonSerializer.SerializeToElement(new
            {
                fileName = (disposition?.FileNameStar.Value ?? disposition?.FileName.Value)?.Trim('"'),
                mimeType = response.ContentType,
                base64 = Convert.ToBase64String(payload)
            });
        }

        if (method == "crystal.info")
        {
            var info = JsonNode.Parse(payload)!.AsObject();
            var routes = Methods.ToDictionary(pair => pair.Value, pair => pair.Key);
            routes["GET /health"] = "crystal.status";
            routes["POST /recall"] = "crystal.recall";
            info["bridgeRoutes"] = JsonSerializer.SerializeToNode(routes);
            info["operations"] = JsonSerializer.SerializeToNode(Methods.Keys.Concat(TaruiApplicationModule.NativeMethods));
            return JsonSerializer.SerializeToElement(info);
        }

        return JsonElement.Parse(payload);
    }
}
