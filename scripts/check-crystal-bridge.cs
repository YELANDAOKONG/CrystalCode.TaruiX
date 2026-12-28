#:property PublishAot=false
#:project ../backend/TauriApplication/TauriApplication.csproj

using System.Text.Json;
using Bridge;
using Bridge.Contracts;
using CrystalCode.Engine.Home;
using CrystalCode.Engine.Launch;
using CrystalCode.Engine.Plugins;
using CrystalCode.Server.Endpoints;
using CrystalCode.Server.Wire;
using TauriApplication;

var root = Directory.CreateTempSubdirectory("crystal-bridge-");
var workspace = root.CreateSubdirectory("workspace").FullName;
Environment.SetEnvironmentVariable(CrystalHome.EnvironmentVariableName, root.CreateSubdirectory("home").FullName);
Environment.SetEnvironmentVariable("DEEPSEEK_API_KEY", "local-test-only");
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var router = new BridgeRouter();
var module = new TauriApplicationModule();
module.Register(router);

var exercised = new HashSet<string> { "crystal.events" };
async Task<JsonElement> Call(string method, object? args = null, int? expectedError = null)
{
    var request = new BridgeFrame
    {
        Type = "request", Id = Guid.NewGuid().ToString(), Method = "crystal." + method,
        Params = JsonSerializer.SerializeToElement(args ?? new {})
    };
    BridgeFrame? reply = null;
    await router.DispatchAsync(request, (frame, _) =>
    {
        reply = frame;
        return ValueTask.CompletedTask;
    }, timeout.Token);
    exercised.Add(request.Method);
    if (expectedError is not null)
    {
        Require(reply?.Error?.Message.StartsWith($"{expectedError} ", StringComparison.Ordinal) == true,
            $"{method} expected {expectedError}, got {reply?.Error?.Message}");
        return default;
    }

    if (reply?.Result is not { } result)
    {
        throw new InvalidOperationException($"{method} failed  {reply?.Error?.Message}");
    }

    return result;
}

void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

try
{
    Require(PluginRegistry.CreateBuiltIn().FindIntegration("chatgpt") is not null,
        "The desktop host must register ChatGPT before opening a workspace.");
    var store = SessionLauncher.OpenSessionStore(new SessionLaunchOptions());
    var savedId = SessionStore.NewId();
    store.Save(new SessionDocument
    {
        Id = savedId,
        Workspace = workspace,
        Topic = "Desktop history",
        Items = [new SessionItemDocument { Kind = "message", Role = "user", Text = "Saved input" }]
    });
    // Ensure an old project stays reachable behind several newer workspaces
    // and more than one page of newer conversations.
    for (var index = 0; index < 301; index++)
    {
        store.Save(new SessionDocument
        {
            Id = SessionStore.NewId(),
            Workspace = Path.Combine(workspace, $"sample-{index % 8}"),
            Items = [new SessionItemDocument { Kind = "message", Role = "user", Text = $"message {index}" }]
        });
    }

    foreach (var category in new string?[] { "automation", "archived", null })
    {
        await Call("history.move", new { id = savedId, category });
        var history = await Call("history");
        Require(history.GetArrayLength() == 302, "Desktop history skipped older sessions.");
        var saved = history.EnumerateArray().Single(item => item.GetProperty("id").GetString() == savedId);
        Require(saved.GetProperty("category").GetString() == (category ?? "interactive"), "Session category did not persist.");
    }
    var first = await Call("history", new { limit = 20 });
    Require(first.GetProperty("projects").GetArrayLength() == 9 && first.GetProperty("total").GetInt32() == 302
        && first.GetProperty("rows").GetArrayLength() == 20, "History page must retain all project and category counts.");
    foreach (var limit in new[] { 200, 300, 500 })
    {
        var page = await Call("history", new { limit });
        Require(page.GetProperty("rows").GetArrayLength() == Math.Min(limit, 302), $"Wrong page size for {limit}.");
    }
    var unlimited = await Call("history", new { limit = -1 });
    Require(unlimited.GetProperty("rows").GetArrayLength() == 302, "Load all stopped at the page limit.");
    var filtered = await Call("history", new { limit = -1, query = savedId });
    Require(filtered.GetProperty("rows").GetArrayLength() == 1, "Load all ignored the query.");
    var last = await Call("history", new { limit = 20, offset = 300 });
    Require(last.GetProperty("rows").GetArrayLength() == 2, "Wrong last page.");
    Require(store.TryLock(savedId, out var held), "Could not lock saved session.");
    using (held)
    {
        var locks = await Call("history", new { lockIds = new[] { savedId } });
        Require(locks.GetArrayLength() == 1 && locks[0].GetString() == savedId, "Lock refresh missed a held session.");
        var locked = await Call("history", new { limit = 1, query = savedId });
        Require(locked.GetProperty("rows")[0].GetProperty("locked").GetBoolean(), "Home missed another session lock.");
    }
    var released = await Call("history", new { limit = 1, workspace, category = "interactive" });
    Require(released.GetProperty("total").GetInt32() == 1 && !released.GetProperty("rows")[0].GetProperty("locked").GetBoolean(),
        "Home did not clear a released lock.");
    await Call("open", new { workspace });
    var info = await Call("info");
    var methods = info.GetProperty("operations").EnumerateArray().Select(item => item.GetString()!).ToHashSet();
    var desktop = ServerEndpoints.Operations.Where(op => !op.Contains(" /auth/", StringComparison.Ordinal));
    Require(methods.Count == desktop.Count() + 5, "Check the desktop operation list against ServerEndpoints.");
    var types = info.GetProperty("eventTypes").EnumerateArray().Select(item => item.GetString()!).ToHashSet();
    var expectedTypes = WireEvents.SessionTypes.Values.Where(type => type != "stream")
        .Concat(WireEvents.StreamTypes.Values)
        .Concat(ServerEndpoints.ServerEventTypes);
    Require(types.SetEquals(expectedTypes), "Event catalog differs from Crystal Code.");
    Require(methods.All(method => method.StartsWith("crystal.", StringComparison.Ordinal)), "Invalid Bridge method.");
    var snapshot = await Call("snapshot");
    var after = snapshot.GetProperty("lastSeq").GetInt64();
    var events = new List<string>();
    var sequence = after;
    var stream = router.DispatchAsync(new BridgeFrame
    {
        Type = "stream", Id = "events", Method = "crystal.events",
        Params = JsonSerializer.SerializeToElement(new { after })
    }, (frame, _) =>
    {
        if (frame.Params is { } item)
        {
            var next = item.GetProperty("seq").GetInt64();
            Require(next > sequence, "Non-increasing event sequence.");
            sequence = next;
            events.Add(item.GetProperty("type").GetString()!);
        }
        else
        {
            events.Add(frame.Type);
        }
        return ValueTask.CompletedTask;
    }, timeout.Token);

    while (true)
    {
        var status = await Call("status");
        if (status.GetProperty("state").GetString() == "ready")
        {
            break;
        }

        Require(status.GetProperty("state").GetString() != "failed", status.ToString());
        var pending = (await Call("interactions")).GetProperty("interactions");
        foreach (var item in pending.EnumerateArray())
        {
            Require(item.GetProperty("kind").GetString() == "trust", "Unexpected startup interaction.");
            await Call("answer", new { id = item.GetProperty("id"), answer = new { trust = true } });
        }

        await Task.Delay(25, timeout.Token);
    }

    foreach (var name in new[] { "session.stats", "stats", "sessions", "models", "options", "agents", "skills",
        "mcp", "plugins", "tasks", "quickPrompts", "children", "bash.previews", "estimators", "estimator",
        "estimator.statistics", "pursue", "pursue.configuration", "pursue.checks" })
    {
        await Call(name);
    }

    var unknown = new { id = "missing" };
    await Call("quickPrompts.send", new { name = "missing" }, 404);
    await Call("children.get", unknown, 404);
    await Call("tasks.logs", new { id = "missing", offset = 0, limit = 50 }, 404);
    await Call("pursue.checks.get", unknown, 404);
    await Call("sessions.category", new { id = "missing", category = "archived" }, 409);
    await Call("options.set", new { id = "missing", value = false }, 404);
    await Call("interactions.resolve", new { id = "missing", answer = new {} }, 409);
    await Call("option", new { id = "missing", value = "off" });
    await Call("estimator.reset", null, 409);
    var stats = await Call("stats", new { scope = "session", limit = 1 });
    Require(stats.ValueKind == JsonValueKind.Object, "Invalid statistics.");
    var active = (await Call("estimator")).GetProperty("active");
    await Call("estimator.set", active);
    await Call("mode", new { action = "cycle" });
    await Call("mode", new { action = "set", name = "work" });
    await Call("verbose", new { target = "tools", enabled = false });
    await Call("pursue.limits.set", new { name = "model-calls", value = 5 });
    await Call("queue.retract");
    await Call("side.cancel");
    await Call("side.clear");
    await Call("interrupt");
    await Call("recall");

    const string png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";
    var upload = new { kind = "image", name = "test.png", base64 = png, clientRequestId = "attachment-1" };
    var resource = await Call("resources.upload", upload);
    var number = resource.GetProperty("number").GetInt32();
    var retry = await Call("resources.upload", upload);
    Require(retry.GetProperty("number").GetInt32() == number, "Duplicate upload.");
    var retrieved = await Call("resources.get", new { kind = "image", number });
    Require(retrieved.GetProperty("base64").GetString() == png, "Attachment bytes changed.");
    await Call("draft", new { content = new object[] {
        new { type = "text", text = "test" }, new { type = "attachment", kind = "image", number }
    } });
    await Call("draft", new { content = Array.Empty<object>() });
    await Call("input", new { content = Array.Empty<object>() });
    var help = new { text = "/help", clientRequestId = "help-1" };
    await Call("input", help);
    await Call("input", help);
    await Call("estimator.estimate", new { text = "sample" });
    var export = await Call("export", new { format = "json" });
    Require(export.GetProperty("text").GetString()!.Length > 0, "Empty export.");
    Require(export.GetProperty("fileName").GetString()!.Length > 0, "Missing export name.");
    var reply = await Call("input", new { text = "/status" });
    Require(reply.GetProperty("accepted").GetBoolean(), "Text command failed.");
    await Call("close");
    await stream;
    Require(events.SkipLast(1).All(types.Contains), "Received an unadvertised event.");
    Require(events.Count(item => item == "report.help") == 1, "Expected one help response.");
    Require(events.Contains("server.closing") && events.Last() == "stream_end", "Event stream did not close.");
    var resync = new List<string>();
    await Call("open", new { workspace });
    await router.DispatchAsync(new BridgeFrame
    {
        Type = "stream", Id = "expired", Method = "crystal.events",
        Params = JsonSerializer.SerializeToElement(new { after = -1 })
    }, (frame, _) =>
    {
        resync.Add(frame.Params?.GetProperty("type").GetString() ?? frame.Type);
        return ValueTask.CompletedTask;
    }, timeout.Token);
    Require(resync.SequenceEqual(["resync", "stream_end"]), "Expired cursor did not request a snapshot.");
    var cancelled = new TaskCompletionSource<BridgeFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
    var subscription = router.DispatchAsync(new BridgeFrame
    {
        Type = "stream", Id = "live", Method = "crystal.events",
        Params = JsonSerializer.SerializeToElement(new { after = 0 })
    }, (frame, _) =>
    {
        if (frame.Error is not null)
        {
            cancelled.TrySetResult(frame);
        }
        return ValueTask.CompletedTask;
    }, timeout.Token);
    await router.DispatchAsync(new BridgeFrame { Type = "cancel", Id = "live" },
        (_, _) => ValueTask.CompletedTask, timeout.Token);
    await subscription;
    Require((await cancelled.Task.WaitAsync(timeout.Token)).Error?.Code == "cancelled", "Stream cancellation failed.");
    await Call("close");
    Require(exercised.SetEquals(methods), $"Untested methods  {string.Join(", ", methods.Except(exercised))}");
    Console.WriteLine($"Checked {methods.Count} Bridge methods and {events.Count} frames.");
}
finally
{
    await module.DisposeAsync();
    root.Delete(recursive: true);
}
