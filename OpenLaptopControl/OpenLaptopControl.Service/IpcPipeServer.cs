using System.IO.Pipes;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenLaptopControl.Core.Ipc;
using OpenLaptopControl.Hardware;

namespace OpenLaptopControl.Service;

/// <summary>
/// Background service hosting a hardened Named Pipe server at \\.\pipe\OpenLaptopControl.Ipc.
/// Tightens pipe ACL to the configured/launching user SID + SYSTEM + Administrators,
/// verifies the client SID server-side after connect, enforces a 4 KB max request and strict command allowlist
/// (GetAll, GetVersion, SetSmartFanMode, SetConservationMode), and records audit entries via Serilog.
/// </summary>
public sealed class IpcPipeServer : BackgroundService
{
    private static readonly string ServiceVersion =
        typeof(IpcPipeServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(IpcPipeServer).Assembly.GetName().Version?.ToString()
        ?? "0.9.0";

    private readonly HardwareWriteGuard _guard;
    private readonly CapabilityProbeService _probeService;
    private readonly PowerModeWriteService _powerModeWriteService;
    private readonly BatteryConservationWriteService _conservationWriteService;
    private readonly ILogger<IpcPipeServer> _logger;
    private readonly SecurityIdentifier _allowedClientSid;
    private readonly SecurityIdentifier _systemSid = new(WellKnownSidType.LocalSystemSid, null);

    public IpcPipeServer(
        HardwareWriteGuard guard,
        CapabilityProbeService probeService,
        PowerModeWriteService powerModeWriteService,
        BatteryConservationWriteService conservationWriteService,
        IConfiguration configuration,
        ILogger<IpcPipeServer> logger)
    {
        _guard = guard;
        _probeService = probeService;
        _powerModeWriteService = powerModeWriteService;
        _conservationWriteService = conservationWriteService;
        _logger = logger;

        var configuredSid = configuration["Ipc:AllowedClientSid"];
        _allowedClientSid = !string.IsNullOrWhiteSpace(configuredSid)
            ? new SecurityIdentifier(configuredSid.Trim())
            : WindowsIdentity.GetCurrent().User
              ?? throw new InvalidOperationException("Unable to determine current user SID for IPC ACL.");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var elevated = CapabilityProbeService.IsProcessElevated();
        _logger.LogInformation(
            "OpenLaptopControl.Service started on {PipePath} (Elevated={Elevated}, AllowedSid={AllowedSid}).",
            IpcConstants.FullPipePath,
            elevated,
            _allowedClientSid.Value);

        // Retain handlers so a graceful shutdown waits for committed writes and read-back.
        var clients = new List<Task>(MaxClients);
        while (!stoppingToken.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                clients.RemoveAll(client => client.IsCompletedSuccessfully);
                if (clients.Count >= MaxClients)
                {
                    var completed = await Task.WhenAny(clients);
                    clients.Remove(completed);
                    await completed;
                }
                pipe = CreatePipeServer(_allowedClientSid, _systemSid, elevated);
                await pipe.WaitForConnectionAsync(stoppingToken);

                if (elevated)
                {
                    // Elevated server has FullControl via Administrators, allowing concurrent instances.
                    clients.Add(HandleClientAsync(pipe, stoppingToken));
                }
                else
                {
                    // Non-elevated server lacks Administrators token; dispose each instance before creating the next.
                    await HandleClientAsync(pipe, stoppingToken);
                }
                pipe = null;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                pipe?.Dispose();
                break;
            }
            catch (Exception ex)
            {
                pipe?.Dispose();
                _logger.LogError(ex, "Error accepting Named Pipe client connection.");
                await Task.Delay(500, CancellationToken.None);
            }
        }

        await Task.WhenAll(clients);
    }

    private const int MaxClients = 8;

    private static NamedPipeServerStream CreatePipeServer(
        SecurityIdentifier allowedClientSid,
        SecurityIdentifier systemSid,
        bool elevated)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Deny));

        // Allow only the installing/launching user SID (same SID for elevated & non-elevated tokens),
        // plus Administrators and LocalSystem (service identity). No BuiltinUsersSid.
        security.AddAccessRule(new PipeAccessRule(
            allowedClientSid,
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));

        var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        security.AddAccessRule(new PipeAccessRule(
            adminsSid,
            PipeAccessRights.FullControl,
            AccessControlType.Allow));

        security.AddAccessRule(new PipeAccessRule(
            systemSid,
            PipeAccessRights.FullControl,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            IpcConstants.PipeName,
            PipeDirection.InOut,
            elevated ? MaxClients : 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: IpcConstants.MaxRequestBytes,
            outBufferSize: 65536,
            security);
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        await using (pipe)
        {
            var clientSidValue = "Unknown";
            var loggedCommand = "<none>";

            using var clientCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            clientCts.CancelAfter(TimeSpan.FromSeconds(5));
            var clientCt = clientCts.Token;

            try
            {
                // Windows ImpersonateNamedPipeClient (RunAsClient) requires at least 1 byte read from the pipe first.
                var (requestLine, tooLarge, bytesRead) = await ReadBoundedLineAsync(pipe, IpcConstants.MaxRequestBytes, clientCt);

                if (bytesRead == 0)
                {
                    AuditLog(clientSidValue, "<empty>", "Rejected_EmptyRequest");
                    return;
                }

                SecurityIdentifier? clientSid = null;
                try
                {
                    pipe.RunAsClient(() =>
                    {
                        using var identity = WindowsIdentity.GetCurrent(ifImpersonating: true);
                        clientSid = identity?.User;
                    });
                }
                catch (Exception ex)
                {
                    AuditLog(clientSidValue, loggedCommand, "Rejected_ClientIdentityError");
                    _logger.LogWarning(ex, "Failed to verify connected pipe client SID.");
                    await WriteResponseAsync(pipe, ErrorResponse("Client identity verification failed."), clientCt);
                    return;
                }

                clientSidValue = clientSid?.Value ?? "Unknown";
                if (!IsClientSidAuthorized(clientSid, _allowedClientSid, _systemSid))
                {
                    AuditLog(clientSidValue, loggedCommand, "Rejected_UnauthorizedSid");
                    await WriteResponseAsync(pipe, ErrorResponse("Unauthorized client SID."), clientCt);
                    return;
                }

                if (tooLarge)
                {
                    AuditLog(clientSidValue, "<oversized>", "Rejected_TooLarge");
                    await WriteResponseAsync(pipe, ErrorResponse($"Request exceeds {IpcConstants.MaxRequestBytes}-byte limit."), clientCt);
                    return;
                }

                if (string.IsNullOrWhiteSpace(requestLine))
                {
                    AuditLog(clientSidValue, "<empty>", "Rejected_MalformedJson");
                    await WriteResponseAsync(pipe, ErrorResponse("Empty IPC request."), clientCt);
                    return;
                }

                IpcRequest? request;
                try
                {
                    request = IpcJson.ParseRequest(requestLine);
                }
                catch (JsonException)
                {
                    AuditLog(clientSidValue, "<invalid-json>", "Rejected_MalformedJson");
                    await WriteResponseAsync(pipe, ErrorResponse("Malformed IPC request JSON."), clientCt);
                    return;
                }

                if (request is null || string.IsNullOrWhiteSpace(request.Command))
                {
                    AuditLog(clientSidValue, "<missing-command>", "Rejected_MalformedJson");
                    await WriteResponseAsync(pipe, ErrorResponse("Missing 'command' field in IPC request."), clientCt);
                    return;
                }

                loggedCommand = IpcCommand.IsAllowed(request.Command) ? request.Command : "<unknown>";

                if (!IpcCommand.IsAllowed(request.Command))
                {
                    AuditLog(clientSidValue, loggedCommand, "Rejected_UnknownCommand");
                    await WriteResponseAsync(pipe, ErrorResponse("Command is not in the allowlist."), clientCt);
                    return;
                }

                if (string.Equals(request.Command, IpcCommand.SetSmartFanMode, StringComparison.Ordinal))
                {
                    var writeResult = await _powerModeWriteService.SetSmartFanModeAsync(request.TargetMode, clientCt);
                    AuditPowerModeWrite(clientSidValue, writeResult);

                    var writeResponse = new IpcResponse
                    {
                        Success = writeResult.Success,
                        Error = writeResult.Error,
                        Version = ServiceVersion,
                        IsServiceElevated = CapabilityProbeService.IsProcessElevated(),
                        TimestampUtc = DateTimeOffset.UtcNow,
                        SetSmartFanModeResult = writeResult
                    };

                    await WriteResponseAsync(pipe, writeResponse, clientCt);
                    return;
                }

                if (string.Equals(request.Command, IpcCommand.SetConservationMode, StringComparison.Ordinal))
                {
                    var writeResult = await _conservationWriteService.SetConservationModeAsync(request.EnableConservation, clientCt);
                    AuditConservationModeWrite(clientSidValue, writeResult);

                    var writeResponse = new IpcResponse
                    {
                        Success = writeResult.Success,
                        Error = writeResult.Error,
                        Version = ServiceVersion,
                        IsServiceElevated = CapabilityProbeService.IsProcessElevated(),
                        TimestampUtc = DateTimeOffset.UtcNow,
                        SetConservationModeResult = writeResult
                    };

                    await WriteResponseAsync(pipe, writeResponse, clientCt);
                    return;
                }

                var (response, resultCode) = BuildAllowedResponse(request.Command);
                AuditLog(clientSidValue, loggedCommand, resultCode);
                await WriteResponseAsync(pipe, response, clientCt);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Normal shutdown.
            }
            catch (Exception ex)
            {
                AuditLog(clientSidValue, loggedCommand, "Error");
                _logger.LogWarning(ex, "Failed handling Named Pipe client request.");
            }
        }
    }

    public static bool IsClientSidAuthorized(
        SecurityIdentifier? clientSid,
        SecurityIdentifier allowedClientSid,
        SecurityIdentifier systemSid) =>
        clientSid is not null &&
        (clientSid.Equals(allowedClientSid) || clientSid.Equals(systemSid));

    private static async Task<(string? Line, bool TooLarge, int BytesRead)> ReadBoundedLineAsync(
        Stream stream,
        int maxBytes,
        CancellationToken ct)
    {
        var buffer = new byte[1];
        using var ms = new MemoryStream(capacity: Math.Min(maxBytes, 512));
        var totalRead = 0;

        while (true)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, 1), ct);
            if (read == 0)
            {
                return (null, false, totalRead);
            }

            totalRead += read;
            var b = buffer[0];
            if (b == (byte)'\n')
            {
                break;
            }

            if (ms.Length >= maxBytes)
            {
                return (null, true, totalRead);
            }

            ms.WriteByte(b);
        }

        try
        {
            var line = new UTF8Encoding(false, true).GetString(ms.GetBuffer(), 0, (int)ms.Length);
            return (line.TrimEnd('\r'), false, totalRead);
        }
        catch (DecoderFallbackException)
        {
            return (null, false, totalRead);
        }
    }

    private (IpcResponse Response, string ResultCode) BuildAllowedResponse(string command)
    {
        try
        {
            var elevated = CapabilityProbeService.IsProcessElevated();

            if (string.Equals(command, IpcCommand.GetVersion, StringComparison.Ordinal))
            {
                return (new IpcResponse
                {
                    Success = true,
                    Version = ServiceVersion,
                    IsServiceElevated = elevated,
                    TimestampUtc = DateTimeOffset.UtcNow
                }, "OK");
            }

            var (snapshot, capabilities) = _probeService.Probe();
            var reason = elevated ? _guard.ReadOnlyReason() : "Requires administrator";
            return (new IpcResponse
            {
                Success = true,
                Version = ServiceVersion,
                IsServiceElevated = elevated,
                TimestampUtc = snapshot.TimestampUtc,
                WritesAllowed = reason is null,
                ReadOnlyReason = reason,
                Telemetry = snapshot,
                Capabilities = capabilities
            }, "OK");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Probe failed while building IPC response.");
            return (ErrorResponse("Hardware probe failed."), "Error");
        }
    }

    private static IpcResponse ErrorResponse(string error) => new()
    {
        Success = false,
        Error = error,
        IsServiceElevated = CapabilityProbeService.IsProcessElevated(),
        TimestampUtc = DateTimeOffset.UtcNow
    };

    private static async Task WriteResponseAsync(Stream pipe, IpcResponse response, CancellationToken ct)
    {
        await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true)
        {
            AutoFlush = true
        };
        var json = JsonSerializer.Serialize(response, IpcJson.Options);
        await writer.WriteLineAsync(json.AsMemory(), ct);
    }

    private void AuditLog(string clientSid, string command, string resultCode) =>
        _logger.LogInformation(
            "IPC Audit | ClientSid={ClientSid} | Command={Command} | ResultCode={ResultCode}",
            clientSid,
            command,
            resultCode);

    private void AuditPowerModeWrite(string clientSid, SetSmartFanModeResult result) =>
        _logger.LogInformation(
            "IPC Audit | ClientSid={ClientSid} | Command={Command} | PreviousMode={PreviousMode} | RequestedMode={RequestedMode} | ObservedMode={ObservedMode} | ResultCode={ResultCode}",
            clientSid,
            IpcCommand.SetSmartFanMode,
            result.PreviousMode,
            result.RequestedMode,
            result.ObservedSmartFanMode,
            result.ResultCode);

    private void AuditConservationModeWrite(string clientSid, SetConservationModeResult result) =>
        _logger.LogInformation(
            "IPC Audit | ClientSid={ClientSid} | Command={Command} | PreviousEnabled={PreviousEnabled} | RequestedEnabled={RequestedEnabled} | ObservedEnabled={ObservedEnabled} | PreviousRawUint={PreviousRawUint} | ObservedRawUint={ObservedRawUint} | ResultCode={ResultCode}",
            clientSid,
            IpcCommand.SetConservationMode,
            result.PreviousEnabled,
            result.RequestedEnabled,
            result.ObservedEnabled,
            result.PreviousRawUint is { } prevRaw ? $"0x{prevRaw:X8}" : "null",
            result.ObservedRawUint is { } obsRaw ? $"0x{obsRaw:X8}" : "null",
            result.ResultCode);
}
