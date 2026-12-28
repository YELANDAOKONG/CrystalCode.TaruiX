using System.Runtime.CompilerServices;
using System.Text.Json;

using Bridge;
using Bridge.Modules;

using CrystalCode.Authentication;
using CrystalCode.Connections;
using CrystalCode.Engine.Home;
using CrystalCode.Engine.Launch;
using CrystalCode.Engine.Plugins;
using CrystalCode.Engine.Sessions;
using CrystalCode.Engine.Version;
using CrystalCode.Server.Hosting;
using CrystalCode.Searching.Interfaces;
using CrystalCode.Searching.Providers;

using Microsoft.Extensions.DependencyInjection;

namespace TauriApplication;

public sealed class TauriApplicationModule : IBridgeModule, IAsyncDisposable
{
    private const string Client = CrystalOperations.Client;

    internal static readonly string[] NativeMethods =
    [
        "crystal.open", "crystal.close", "crystal.status", "crystal.events", "crystal.history", "crystal.history.move",
        "crystal.answer", "crystal.recall", "crystal.option"
    ];

    private readonly ServiceProvider _services = new ServiceCollection()
        .AddLogging().AddRouting().BuildServiceProvider();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _lifecycle = new(1);
    private bool _disposed;
    private CrystalOperations? _operations;
    private CancellationTokenSource? _stop;
    private Task? _run;

    public void Register(BridgeRouter router)
    {
        ConnectionsHost.Register();
        AuthenticationHost.Register();
        router.RegisterRequest("crystal.history", HistoryAsync);
        router.RegisterRequest("crystal.history.move", MoveHistoryAsync);
        router.RegisterRequest("crystal.open", OpenAsync);
        router.RegisterRequest("crystal.close", CloseAsync);
        router.RegisterRequest("crystal.status", (_, _) => Result(Status(Current)));
        router.RegisterStream("crystal.events", Events);
        router.RegisterRequest("crystal.answer", Answer);
        router.RegisterRequest("crystal.recall", (_, _) =>
            Result(Element(new { recalled = Runner.Session.TryRecall(Client) })));
        router.RegisterRequest("crystal.option", SetOptionAsync);
        foreach (var method in CrystalOperations.Methods.Keys)
        {
            router.RegisterRequest(method, (args, token) => InvokeAsync(method, args, token));
        }
    }

    private async ValueTask<JsonElement> InvokeAsync(string method, JsonElement args, CancellationToken token)
    {
        // Preserve the original text-only reply, including the queued flag.
        if (method == "crystal.input" && args.ValueKind == JsonValueKind.Object
            && !args.TryGetProperty("content", out _) && !args.TryGetProperty("clientRequestId", out _)
            && args.TryGetProperty("text", out var value) && value.GetString() is { } text)
        {
            var command = text.Replace(AttachmentMarkerText.Prefix.ToString(), string.Empty, StringComparison.Ordinal);
            var runner = Runner;
            var submission = SessionCommand.TryParse(command.Trim(), out _) || string.IsNullOrWhiteSpace(command)
                ? runner.SubmitAsync(command, Client)
                : runner.SubmitAsync(SessionContent.Literal(text.Trim()), Client);
            return Element(await submission.WaitAsync(token));
        }

        return await Operations.InvokeAsync(method, args, token);
    }

    private ValueTask<JsonElement> Answer(JsonElement body, CancellationToken token)
    {
        var id = body.GetProperty("id").GetString() ?? throw new ArgumentException("id is required.");
        var answer = body.GetProperty("answer");
        if (!Current.Broker.TryAnswer(id, answer, Client, out _, out var error))
        {
            throw new InvalidOperationException(error);
        }

        return Result(Element(new { answered = true }));
    }

    private async ValueTask<JsonElement> SetOptionAsync(JsonElement body, CancellationToken token)
    {
        var id = body.GetProperty("id").GetString() ?? throw new ArgumentException("id is required.");
        var value = body.GetProperty("value").GetString() ?? throw new ArgumentException("value is required.");
        return Element(await Runner.SetOptionAsync(id, value, Client).WaitAsync(token));
    }

    private CrystalOperations Operations => Volatile.Read(ref _operations)
        ?? throw new InvalidOperationException("Open a Crystal Code session first.");

    private ServerSession Current => Operations.Session;

    private SessionRunner Runner => Current is { State: ServerState.Ready, Runner: { } runner }
        ? runner : throw new InvalidOperationException("The session is not ready.");

    // Trust storage selection only from the native host, including for batched requests.
    private readonly SessionLaunchOptions _storage = new();

    public TauriApplicationModule(params string[] arguments)
    {
        for (var i = 0; i < arguments.Length; i++)
        {
            var pair = arguments[i].Split('=', 2);
            if (pair[0] is not ("--home" or "--session-storage" or "--search-all-session-storages")) continue;
            var value = pair.Length == 2 ? pair[1] : arguments.ElementAtOrDefault(++i);
            _storage = pair[0] switch
            {
                "--home" => _storage with { Home = value },
                "--session-storage" => _storage with { SessionStorage = value },
                _ => _storage with { SearchAllSessionStorages = value }
            };
        }
    }

    private SessionLaunchOptions ReadOptions(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("options", out var options)
            || options.ValueKind != JsonValueKind.Object) return _storage;

        var launch = options.Deserialize<SessionLaunchOptions>(Json) ?? new SessionLaunchOptions();
        if (launch.Home != null || launch.SessionStorage != null || launch.SearchAllSessionStorages != null)
        {
            throw new ArgumentException("Home and session storage are process-only options.");
        }

        return launch with
        {
            Home = _storage.Home,
            SessionStorage = _storage.SessionStorage,
            SearchAllSessionStorages = _storage.SearchAllSessionStorages
        };
    }

    // Home only reads saved metadata. Opening a session (and any trust prompt)
    // is deferred until the operator chooses a workspace or conversation.
    private async ValueTask<JsonElement> HistoryAsync(JsonElement body, CancellationToken token)
    {
        return await Task.Run(() =>
        {
            var store = SessionLauncher.OpenSessionStore(ReadOptions(body));
            if (body.ValueKind == JsonValueKind.Object && body.TryGetProperty("lockIds", out var ids))
            {
                var locked = ids.EnumerateArray().Select(id => id.GetString())
                    .Where(id => !string.IsNullOrWhiteSpace(id) && store.IsLocked(id));
                return Element(locked);
            }

            var local = body.ValueKind == JsonValueKind.Object && body.TryGetProperty("local", out var scope) && scope.GetBoolean();
            var workspace = body.ValueKind == JsonValueKind.Object && body.TryGetProperty("workspace", out var root) ? root.GetString() : null;
            var history = store.List(local ? workspace : null);
            object Row(SessionSummary item)
            {
                token.ThrowIfCancellationRequested();
                return new
                {
                    item.Id,
                    item.Workspace,
                    title = item.Title.Length > 256 ? item.Title[..256] : item.Title,
                    item.UpdatedUtc,
                    category = item.Category.ToString().ToLowerInvariant(),
                    defaultCategory = item.DefaultCategory.ToString().ToLowerInvariant(),
                    locked = store.IsLocked(item.Id)
                };
            }

            if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("limit", out var size))
            {
                return Element(history.Select(Row));
            }

            // Search the summary index, but only probe locks and serialize titles for the visible page.
            var requested = size.GetInt32();
            var limit = requested == -1 ? history.Count : Math.Clamp(requested, 1, 500);
            var offset = body.TryGetProperty("offset", out var skip) ? Math.Max(0, skip.GetInt32()) : 0;
            var space = OperatorSpace.Resolve(CrystalHome.Resolve(_storage.Home));
            var hidden = body.TryGetProperty("hidden", out var paths)
                ? paths.Deserialize<HashSet<string>>() ?? [] : new HashSet<string>();
            hidden.Remove(space);
            var query = body.TryGetProperty("query", out var search) ? search.GetString()?.Trim() : null;
            var category = body.TryGetProperty("category", out var group) ? SessionSummary.ParseCategory(group.GetString()) : null;
            var projects = new HashSet<string>();
            var counts = new Dictionary<string, int> { ["any"] = 0, ["interactive"] = 0, ["automation"] = 0, ["archived"] = 0 };
            var rows = new List<object>();
            var total = 0;
            foreach (var item in history)
            {
                token.ThrowIfCancellationRequested();
                if (hidden.Contains(item.Workspace)) continue;
                projects.Add(item.Workspace);
                if (!local && !string.IsNullOrEmpty(workspace) && item.Workspace != workspace) continue;
                if (!string.IsNullOrEmpty(query) && !item.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !item.Preview.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !item.Workspace.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !item.Id.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;

                counts["any"]++;
                counts[item.Category.ToString().ToLowerInvariant()]++;
                if (category.HasValue && item.Category != category) continue;
                if (total >= offset && rows.Count < limit) rows.Add(Row(item));
                total++;
            }

            return Element(new { space, projects = projects.ToArray(), counts, total, rows });
        }, token);
    }

    private async ValueTask<JsonElement> MoveHistoryAsync(JsonElement body, CancellationToken token)
    {
        var id = body.GetProperty("id").GetString() ?? throw new ArgumentException("id is required.");
        var value = body.GetProperty("category");
        var category = value.ValueKind == JsonValueKind.String ? SessionSummary.ParseCategory(value.GetString()) : null;
        if (category is null && value.ValueKind != JsonValueKind.Null)
        {
            throw new ArgumentException("Invalid session category.");
        }

        return await Task.Run(() =>
        {
            var store = SessionLauncher.OpenSessionStore(ReadOptions(body));
            if (store.Move(id, category) is { } error)
            {
                throw new InvalidOperationException(error);
            }

            return Element(new { moved = true });
        }, token);
    }

    private async ValueTask<JsonElement> OpenAsync(JsonElement body, CancellationToken token)
    {
        var workspace = body.GetProperty("workspace").GetString();
        var home = CrystalHome.Resolve(_storage.Home);
        if (workspace == OperatorSpace.Resolve(home))
        {
            workspace = OperatorSpace.EnsureCreated(home);
        }
        else if (string.IsNullOrWhiteSpace(workspace) || !Path.IsPathFullyQualified(workspace) || !Directory.Exists(workspace))
        {
            throw new ArgumentException("workspace must be an existing absolute directory.");
        }

        var resume = body.TryGetProperty("resume", out var target) ? target.GetString() : null;
        if (resume is not null && string.IsNullOrWhiteSpace(resume))
        {
            throw new ArgumentException("resume must be a saved session ID.");
        }

        // Process-only launch overrides, mirroring the crystal CLI flags. An
        // absent or null options keeps the saved configuration; unknown fields
        // are ignored, so a newer front end stays compatible.
        var launch = ReadOptions(body);
        var serverOptions = new ServerOptions
        {
            Launch = new SessionLaunchRequest(launch, workspace, workspace,
                Resume: resume is not null, ResumeTarget: resume)
            {
                CreateSearchBackends = CreateSearchBackends
            },
            WriteDiscovery = false
        };
        var runtime = new ServerRuntime(TextWriter.Null, Console.Error, PluginRegistry.CreateBuiltIn(),
            BuildIdentityReader.Read(typeof(TauriApplicationModule).Assembly, Environment.Version.ToString()));

        await _lifecycle.WaitAsync(token);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_run is { IsCompleted: false })
            {
                throw new InvalidOperationException("Close the current session before opening another.");
            }

            await StopAsync();
            var operations = new CrystalOperations(serverOptions, runtime, _services);
            var session = operations.Session;
            _stop = new CancellationTokenSource();
            var lifetime = _stop.Token;
            Volatile.Write(ref _operations, operations);
            // Startup may need an answer from the very client opening the session.
            _run = Task.Run(() => RunAsync(session, lifetime));
            return Status(session);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    private static IReadOnlyList<IWebSearchBackend> CreateSearchBackends()
    {
        var search = new SearchProviders();
        return
        [
            search.CreateParallel(), search.CreateExa(), search.CreateTavily(), search.CreateBocha(),
            search.CreatePerplexity(), search.CreateJina(), search.CreateFirecrawl()
        ];
    }

    private static async Task RunAsync(ServerSession session, CancellationToken token)
    {
        try
        {
            await session.RunAsync(token);
        }
        finally
        {
            session.Hub.CompleteAll();
        }
    }

    private async ValueTask<JsonElement> CloseAsync(JsonElement body, CancellationToken token)
    {
        await CloseSessionAsync(false, token);
        return Element(new { closed = true });
    }

    public async ValueTask DisposeAsync()
    {
        await CloseSessionAsync(true, CancellationToken.None);
        await _services.DisposeAsync();
    }

    private async ValueTask CloseSessionAsync(bool dispose, CancellationToken token)
    {
        await _lifecycle.WaitAsync(token);
        try
        {
            _disposed |= dispose;
            await StopAsync();
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    private async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _operations, null) is not { } operations)
        {
            return;
        }

        var session = operations.Session;
        using var stop = _stop!;
        var run = _run!;
        _stop = null;
        _run = null;
        if (!run.IsCompleted)
        {
            session.RequestStop(ServerStopReason.Request);
            await stop.CancelAsync();
        }

        await run;
    }

    private static JsonElement Status(ServerSession session) =>
        Element(new { session.State, session.StartedUtc, error = session.Failure });

    private async IAsyncEnumerable<JsonElement> Events(JsonElement body, [EnumeratorCancellation] CancellationToken token)
    {
        var after = body.TryGetProperty("after", out var cursor) ? cursor.GetInt64() : 0;
        var operations = Operations;
        var session = operations.Session;
        using var subscription = session.Hub.Subscribe(after, Client);
        if (subscription is null)
        {
            yield return Element(new { type = "resync" });
            yield break;
        }

        using var connection = operations.Clients.Connect(Client);
        // CompleteAll only closes readers already subscribed when the session ended.
        if (session.Closed.IsCompleted)
        {
            while (subscription.Reader.TryRead(out var buffered))
            {
                token.ThrowIfCancellationRequested();
                yield return JsonElement.Parse(buffered.Json);
            }

            yield break;
        }

        await foreach (var item in subscription.Reader.ReadAllAsync(token))
        {
            yield return JsonElement.Parse(item.Json);
        }
    }

    private static JsonElement Element<T>(T value) => JsonSerializer.SerializeToElement(value, Json);

    private static ValueTask<JsonElement> Result(JsonElement value) => ValueTask.FromResult(value);
}
