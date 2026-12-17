using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using OpenLaptopControl.Core.Ipc;

namespace OpenLaptopControl.Desktop;

/// <summary>
/// Named Pipe client connecting to \\.\pipe\OpenLaptopControl.Ipc.
/// </summary>
public sealed class IpcClient : IIpcClient
{
    public Task<IpcResponse?> QueryAllAsync(CancellationToken ct = default) =>
        SendAsync(new IpcRequest(IpcCommand.GetAll), ct);

    public Task<IpcResponse?> SetSmartFanModeAsync(int targetMode, CancellationToken ct = default) =>
        SendAsync(new IpcRequest(IpcCommand.SetSmartFanMode, TargetMode: targetMode), ct);

    public Task<IpcResponse?> SetConservationModeAsync(bool enableConservation, CancellationToken ct = default) =>
        SendAsync(new IpcRequest(IpcCommand.SetConservationMode, EnableConservation: enableConservation), ct);

    private static async Task<IpcResponse?> SendAsync(IpcRequest request, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(6));
        ct = deadline.Token;
        using var pipe = new NamedPipeClientStream(
            ".",
            IpcConstants.PipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);

        await pipe.ConnectAsync(2000, ct);

        using var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
        await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true)
        {
            AutoFlush = true
        };

        var requestJson = JsonSerializer.Serialize(request, IpcJson.Options);
        await writer.WriteLineAsync(requestJson.AsMemory(), ct);

        var line = await ReadResponseAsync(reader, ct);
        return JsonSerializer.Deserialize<IpcResponse>(line, IpcJson.Options);
    }

    public static async Task<string> ReadResponseAsync(TextReader reader, CancellationToken ct)
    {
        const int limit = 256 * 1024;
        var text = new StringBuilder();
        var buffer = new char[4096];
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(), ct);
            if (read == 0) throw new EndOfStreamException("Incomplete broker response.");
            int end = Array.IndexOf(buffer, '\n', 0, read);
            text.Append(buffer, 0, end < 0 ? read : end);
            if (text.Length > limit) throw new InvalidDataException("Broker response too large.");
            if (end >= 0) return text.ToString().TrimEnd('\r');
        }
    }
}

public interface IIpcClient
{
    Task<IpcResponse?> QueryAllAsync(CancellationToken ct = default);
    Task<IpcResponse?> SetSmartFanModeAsync(int targetMode, CancellationToken ct = default);
    Task<IpcResponse?> SetConservationModeAsync(bool enableConservation, CancellationToken ct = default);
}
