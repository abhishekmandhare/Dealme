namespace DealMe.Infrastructure.Services.HomeLab;

using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

/// <summary>
/// TrueNAS SCALE JSON-RPC 2.0 client over WebSocket (wss://host/api/current, TrueNAS 25.04+).
/// Config:
///   TRUENAS_URL        e.g. https://192.168.1.179 (must be https — TrueNAS revokes API keys used over plain http)
///   TRUENAS_API_KEY    API key from TrueNAS UI → user menu → API Keys
///   TRUENAS_VERIFY_TLS false to accept TrueNAS's default self-signed certificate (default: true)
///   TRUENAS_DATASETS   optional comma list of datasets to report (e.g. tank/media,tank/backups)
/// Each operation opens a short-lived connection: single-user app, low call volume, no reconnect logic needed.
/// </summary>
public sealed class TrueNasClient
{
    private readonly ILogger<TrueNasClient> _logger;
    private readonly Uri? _wsUri;
    private readonly string _apiKey;
    private readonly bool _verifyTls;
    private readonly string[] _datasets;

    public TrueNasClient(IConfiguration config, ILogger<TrueNasClient> logger)
    {
        _logger = logger;
        _apiKey = config["TRUENAS_API_KEY"] ?? "";
        _verifyTls = !string.Equals(config["TRUENAS_VERIFY_TLS"], "false", StringComparison.OrdinalIgnoreCase);
        _datasets = (config["TRUENAS_DATASETS"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var url = config["TRUENAS_URL"]?.TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(url))
        {
            var b = new UriBuilder(url) { Path = "/api/current" };
            b.Scheme = b.Scheme == "http" ? "ws" : "wss";
            b.Port = b.Uri.IsDefaultPort ? -1 : b.Port;
            _wsUri = b.Uri;
        }
    }

    public bool IsConfigured => _wsUri is not null && !string.IsNullOrEmpty(_apiKey);

    public Task<StorageReport> GetStorageAsync(CancellationToken ct) => WithSessionAsync(async s =>
    {
        var pools = HomeLabParsers.ParsePools(await s.CallAsync("pool.query", null, ct));
        var dsOptions = new JsonObject
        {
            ["extra"] = new JsonObject
            {
                ["flat"] = true,
                ["retrieve_children"] = true,
                ["properties"] = new JsonArray("used", "available")
            }
        };
        var datasets = HomeLabParsers.ParseDatasets(
            await s.CallAsync("pool.dataset.query", new JsonArray(new JsonArray(), dsOptions), ct), _datasets);
        return new StorageReport(pools, datasets);
    }, ct);

    public Task<SystemSummary> GetSystemInfoAsync(CancellationToken ct) => WithSessionAsync(async s =>
        HomeLabParsers.ParseSystemInfo(await s.CallAsync("system.info", null, ct)), ct);

    public Task<IReadOnlyList<TrueNasAlert>> GetAlertsAsync(CancellationToken ct) => WithSessionAsync(async s =>
        HomeLabParsers.ParseAlerts(await s.CallAsync("alert.list", null, ct)), ct);

    public Task<IReadOnlyList<TrueNasApp>> GetAppsAsync(CancellationToken ct) => WithSessionAsync(async s =>
        HomeLabParsers.ParseApps(await s.CallAsync("app.query", null, ct)), ct);

    /// <summary>Starts or stops a TrueNAS app. Both are background jobs on TrueNAS; we return once queued.</summary>
    public Task SetAppRunningAsync(string appName, bool running, CancellationToken ct) => WithSessionAsync(async s =>
    {
        await s.CallAsync(running ? "app.start" : "app.stop", new JsonArray(appName), ct);
        return true;
    }, ct);

    private async Task<T> WithSessionAsync<T>(Func<Session, Task<T>> action, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("TRUENAS_URL / TRUENAS_API_KEY are not configured.");

        using var ws = new ClientWebSocket();
        if (!_verifyTls)
            ws.Options.RemoteCertificateValidationCallback = (_, _, _, _) => true;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await ws.ConnectAsync(_wsUri!, timeout.Token);

        var session = new Session(ws);
        var ok = await session.CallAsync("auth.login_with_api_key", new JsonArray(_apiKey), timeout.Token);
        if (ok is not JsonValue v || !v.TryGetValue<bool>(out var authed) || !authed)
            throw new TrueNasRpcException("TrueNAS rejected the API key.");

        try
        {
            return await action(session);
        }
        finally
        {
            try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); }
            catch (Exception ex) { _logger.LogDebug(ex, "TrueNAS websocket close failed"); }
        }
    }

    private sealed class Session(ClientWebSocket ws)
    {
        private int _nextId;

        public async Task<JsonNode> CallAsync(string method, JsonArray? parameters, CancellationToken ct)
        {
            var id = Interlocked.Increment(ref _nextId);
            var payload = Encoding.UTF8.GetBytes(HomeLabParsers.BuildRpcRequest(id, method, parameters));
            await ws.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, ct);

            while (true)
            {
                var message = await ReceiveAsync(ct);
                // Skip server notifications / responses to other ids.
                if (HomeLabParsers.TryGetRpcResult(message, id, out var result))
                    return result ?? JsonValue.Create(false)!;
            }
        }

        private async Task<string> ReceiveAsync(CancellationToken ct)
        {
            var buffer = new byte[16 * 1024];
            using var ms = new MemoryStream();
            while (true)
            {
                var r = await ws.ReceiveAsync(buffer, ct);
                if (r.MessageType == WebSocketMessageType.Close)
                    throw new TrueNasRpcException($"TrueNAS closed the connection: {r.CloseStatusDescription}");
                ms.Write(buffer, 0, r.Count);
                if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.ToArray());
            }
        }
    }
}
