using Bridge;
using Bridge.Codecs;
using Bridge.Contracts;
using Bridge.Modules;

namespace TaruiApplication;

public sealed class TaruiApplicationModule : IBridgeModule
{
    private readonly Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask> _sendAsync;
    private readonly IBridgeCodec _codec;

    public TaruiApplicationModule(
        Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask> sendAsync,
        IBridgeCodec codec)
    {
        ArgumentNullException.ThrowIfNull(sendAsync);
        ArgumentNullException.ThrowIfNull(codec);
        _sendAsync = sendAsync;
        _codec = codec;
    }

    public void Register(BridgeRouter router)
    {
        // No routes yet; the CrystalCode integration registers the first ones here.
    }

    private ValueTask SendFrameAsync(BridgeFrame frame, CancellationToken cancellationToken)
    {
        return _sendAsync(_codec.Encode(frame), cancellationToken);
    }
}