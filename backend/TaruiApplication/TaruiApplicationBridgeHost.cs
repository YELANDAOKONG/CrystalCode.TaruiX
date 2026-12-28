using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Bridge;
using Bridge.Codecs;

namespace TaruiApplication;

public static class TaruiApplicationBridgeHost
{
    private static readonly object Gate = new();
    private static TaruiApplicationModule? _module;
    private static IBridgeCodec? _codec;
    private static nint _sendToHost;
    private static nint _context;
    private static BridgeRouter? _router;

    [UnmanagedCallersOnly(EntryPoint = "BridgeInitialize", CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe int Initialize(int codecKind, nint sendToHost, nint context, byte* args, nuint length)
    {
        if (sendToHost == 0 || !Enum.IsDefined((BridgeCodecKind)codecKind))
        {
            return -1;
        }

        lock (Gate)
        {
            if (_router is not null)
            {
                return -1;
            }

            _sendToHost = sendToHost;
            _context = context;
            var codec = BridgeCodecFactory.Create((BridgeCodecKind)codecKind);
            if (args == null || length > int.MaxValue) return -1;
            try
            {
                var arguments = System.Text.Json.JsonSerializer.Deserialize<string[]>(new ReadOnlySpan<byte>(args, (int)length));
                _module = new TaruiApplicationModule(arguments ?? []);
            }
            catch (System.Text.Json.JsonException)
            {
                return -1;
            }
            var router = new BridgeRouter();
            _module.Register(router);
            _codec = codec;
            _router = router;
        }

        return 0;
    }

    [UnmanagedCallersOnly(EntryPoint = "BridgeDispatch", CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe int Dispatch(byte* payload, int payloadLength)
    {
        if (payload is null || payloadLength <= 0)
        {
            return -1;
        }

        var frame = new byte[payloadLength];
        new ReadOnlySpan<byte>(payload, payloadLength).CopyTo(frame);
        lock (Gate)
        {
            if (_router is not { } router || _codec is not { } codec)
            {
                return -1;
            }

            _ = Task.Run(() => DispatchFrameAsync(frame, router, codec));
        }

        return 0;
    }

    [UnmanagedCallersOnly(EntryPoint = "BridgeShutdown", CallConvs = [typeof(CallConvCdecl)])]
    public static int Shutdown()
    {
        TaruiApplicationModule? module;
        lock (Gate)
        {
            module = _module;
            _module = null;
            _router = null;
            _codec = null;
            _sendToHost = 0;
            _context = 0;
        }

        try
        {
            module?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Failed to close Crystal Code: {error.Message}");
            return -1;
        }
    }

    private static async Task DispatchFrameAsync(byte[] frame, BridgeRouter router, IBridgeCodec codec)
    {
        try
        {
            await router.DispatchPayloadAsync(frame, codec, (bytes, token) => SendBytesAsync(router, bytes, token)).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Failed to dispatch bridge frame: {error}");
        }
    }

    private static unsafe ValueTask SendBytesAsync(BridgeRouter router, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (Gate)
        {
            if (_router != router)
            {
                return ValueTask.FromException(new OperationCanceledException("The bridge host is shutting down."));
            }

            var sendToHost = (delegate* unmanaged[Cdecl]<nint, byte*, int, int>)_sendToHost;
            fixed (byte* bytes = payload.Span)
            {
                var status = sendToHost(_context, bytes, payload.Length);
                return status == 0
                    ? ValueTask.CompletedTask
                    : ValueTask.FromException(new IOException($"Tauri bridge callback failed with status {status}."));
            }
        }
    }
}
