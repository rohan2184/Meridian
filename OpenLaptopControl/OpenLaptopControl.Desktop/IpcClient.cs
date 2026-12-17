using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using OpenLaptopControl.Core.Ipc;

namespace OpenLaptopControl.Desktop;

/// <summary>
/// Named Pipe client connecting to \\.\pipe\OpenLaptopControl.Ipc.
/// </summary>
public sealed class IpcClient
{
    public Task<IpcResponse?> QueryAllAsync(CancellationToken ct = default) =>
        SendAsync(new IpcRequest(IpcCommand.GetAll), ct);

    public Task<IpcResponse?> SetSmartFanModeAsync(int targetMode, CancellationToken ct = default) =>
        SendAsync(new IpcRequest(IpcCommand.SetSmartFanMode, TargetMode: targetMode), ct);

    public Task<IpcResponse?> SetConservationModeAsync(bool enableConservation, CancellationToken ct = default) =>
        SendAsync(new IpcRequest(IpcCommand.SetConservationMode, EnableConservation: enableConservation), ct);

    private static async Task<IpcResponse?> SendAsync(IpcRequest request, CancellationToken ct)
    {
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

        var line = await reader.ReadLineAsync(ct);
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        return JsonSerializer.Deserialize<IpcResponse>(line, IpcJson.Options);
    }
}
