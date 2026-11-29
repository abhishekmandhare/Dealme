namespace DealMe.Infrastructure.Services.HomeLab;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

/// <summary>
/// Pi-hole v6 REST API client (/api/auth, /api/dns/blocking).
/// Config: PIHOLE_URL (e.g. http://192.168.1.179:8080), PIHOLE_PASSWORD (an app password is recommended;
/// leave empty if the Pi-hole has no password).
/// Singleton: caches the session id so we don't exhaust Pi-hole's session slots.
/// </summary>
public sealed class PiholeClient
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<PiholeClient> _logger;
    private readonly string? _baseUrl;
    private readonly string _password;
    private readonly SemaphoreSlim _authLock = new(1, 1);
    private string? _sid;

    public PiholeClient(IHttpClientFactory httpFactory, IConfiguration config, ILogger<PiholeClient> logger)
    {
        _httpFactory = httpFactory;
        _logger = logger;
        _baseUrl = config["PIHOLE_URL"]?.TrimEnd('/');
        _password = config["PIHOLE_PASSWORD"] ?? "";
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_baseUrl);

    public Task<PiholeStatus> GetStatusAsync(CancellationToken ct) =>
        SendAsync(HttpMethod.Get, null, ct);

    /// <param name="enabled">true = blocking on, false = blocking off.</param>
    /// <param name="minutes">When disabling, re-enable automatically after this many minutes (null = indefinitely).</param>
    public Task<PiholeStatus> SetBlockingAsync(bool enabled, int? minutes, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["blocking"] = enabled,
            ["timer"] = !enabled && minutes is > 0 ? minutes * 60 : null
        };
        return SendAsync(HttpMethod.Post, body, ct);
    }

    private async Task<PiholeStatus> SendAsync(HttpMethod method, JsonObject? body, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("PIHOLE_URL is not configured.");

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var sid = await GetSessionAsync(forceRefresh: attempt > 0, ct);
            using var req = new HttpRequestMessage(method, $"{_baseUrl}/api/dns/blocking");
            if (sid is not null) req.Headers.Add("X-FTL-SID", sid);
            if (body is not null) req.Content = Json(body);

            using var resp = await Http().SendAsync(req, ct);
            if (resp.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                _logger.LogInformation("Pi-hole session expired, re-authenticating");
                continue;
            }
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadFromJsonAsync<JsonNode>(ct)
                ?? throw new InvalidOperationException("Empty response from Pi-hole.");
            return HomeLabParsers.ParseBlocking(json);
        }
        throw new InvalidOperationException("Pi-hole rejected authentication.");
    }

    private async Task<string?> GetSessionAsync(bool forceRefresh, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(_password)) return null;
        if (_sid is not null && !forceRefresh) return _sid;

        await _authLock.WaitAsync(ct);
        try
        {
            if (_sid is not null && !forceRefresh) return _sid;
            using var resp = await Http().PostAsync($"{_baseUrl}/api/auth", Json(new JsonObject { ["password"] = _password }), ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadFromJsonAsync<JsonNode>(ct);
            _sid = (json is null ? null : HomeLabParsers.ParseSessionId(json))
                ?? throw new InvalidOperationException("Pi-hole login failed — check PIHOLE_PASSWORD.");
            return _sid;
        }
        finally
        {
            _authLock.Release();
        }
    }

    // Buffered StringContent sends Content-Length; Pi-hole's embedded web server doesn't handle chunked bodies well.
    private static StringContent Json(JsonObject body) =>
        new(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");

    private HttpClient Http() => _httpFactory.CreateClient(nameof(PiholeClient));
}
