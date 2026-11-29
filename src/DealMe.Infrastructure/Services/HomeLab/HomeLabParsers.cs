namespace DealMe.Infrastructure.Services.HomeLab;

using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>
/// Pure JSON → model mapping for the TrueNAS and Pi-hole APIs. Kept free of I/O so it is unit-testable.
/// </summary>
internal static class HomeLabParsers
{
    // ---------- Pi-hole v6 ----------

    /// <summary>Parses GET/POST /api/dns/blocking: { "blocking": "enabled"|"disabled"|..., "timer": 123|null }.</summary>
    public static PiholeStatus ParseBlocking(JsonNode json)
    {
        var blocking = json["blocking"]?.GetValue<string>() ?? "unknown";
        int? timer = json["timer"] is JsonValue t && t.TryGetValue<double>(out var secs) ? (int)Math.Ceiling(secs) : null;
        return new PiholeStatus(string.Equals(blocking, "enabled", StringComparison.OrdinalIgnoreCase), timer);
    }

    /// <summary>Parses POST /api/auth: { "session": { "valid": true, "sid": "..." } }. Returns null when invalid.</summary>
    public static string? ParseSessionId(JsonNode json)
    {
        var session = json["session"];
        if (session?["valid"]?.GetValue<bool>() != true) return null;
        return session["sid"]?.GetValue<string>();
    }

    // ---------- TrueNAS JSON-RPC ----------

    public static string BuildRpcRequest(int id, string method, JsonArray? parameters) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = method,
            ["params"] = parameters ?? new JsonArray()
        }.ToJsonString();

    /// <summary>
    /// Returns the "result" of a JSON-RPC response with the given id, or null if the message is
    /// for another id (e.g. a server notification). Throws on an RPC error.
    /// </summary>
    public static bool TryGetRpcResult(string message, int id, out JsonNode? result)
    {
        result = null;
        var node = JsonNode.Parse(message);
        if (node?["id"] is not JsonValue idVal || !idVal.TryGetValue<int>(out var msgId) || msgId != id)
            return false;

        if (node["error"] is JsonNode error)
        {
            var msg = error["message"]?.ToString() ?? error.ToJsonString();
            throw new TrueNasRpcException(msg);
        }

        result = node["result"];
        return true;
    }

    public static IReadOnlyList<PoolUsage> ParsePools(JsonNode json) =>
        json.AsArray().Where(p => p is not null).Select(p => new PoolUsage(
            Name: p!["name"]?.GetValue<string>() ?? "?",
            Status: p["status"]?.GetValue<string>() ?? "UNKNOWN",
            Healthy: p["healthy"]?.GetValue<bool>() ?? false,
            SizeBytes: ReadLong(p["size"]),
            UsedBytes: ReadLong(p["allocated"]),
            FreeBytes: ReadLong(p["free"]))).ToList();

    /// <summary>
    /// Maps pool.dataset.query (flat) output. When <paramref name="wanted"/> is empty, keeps datasets
    /// at most one level below the pool root and hides system/app internals (ix-*, .system, ix-apps).
    /// </summary>
    public static IReadOnlyList<DatasetUsage> ParseDatasets(JsonNode json, IReadOnlyCollection<string> wanted)
    {
        var all = json.AsArray().Where(d => d is not null).Select(d => new DatasetUsage(
            Id: d!["id"]?.GetValue<string>() ?? "?",
            Pool: d["pool"]?.GetValue<string>() ?? "?",
            UsedBytes: ReadParsed(d["used"]),
            AvailableBytes: ReadParsed(d["available"])));

        if (wanted.Count > 0)
            return all.Where(d => wanted.Contains(d.Id, StringComparer.OrdinalIgnoreCase)).ToList();

        return all.Where(d =>
        {
            var parts = d.Id.Split('/');
            if (parts.Length != 2) return false; // pool root or deeper — pools already cover the root
            var leaf = parts[1];
            return !leaf.StartsWith("ix-", StringComparison.OrdinalIgnoreCase) && !leaf.StartsWith('.');
        }).ToList();
    }

    public static SystemSummary ParseSystemInfo(JsonNode json) => new(
        Hostname: json["hostname"]?.GetValue<string>() ?? "?",
        Version: json["version"]?.GetValue<string>() ?? "?",
        PhysicalMemoryBytes: ReadLong(json["physmem"]),
        UptimeSeconds: (long)(json["uptime_seconds"] is JsonValue u && u.TryGetValue<double>(out var up) ? up : 0),
        LoadAverage: json["loadavg"] is JsonArray la
            ? la.Select(x => x is JsonValue v && v.TryGetValue<double>(out var d) ? Math.Round(d, 2) : 0).ToArray()
            : []);

    public static IReadOnlyList<TrueNasAlert> ParseAlerts(JsonNode json) =>
        json.AsArray().Where(a => a is not null).Select(a => new TrueNasAlert(
            Level: a!["level"]?.GetValue<string>() ?? "INFO",
            Message: a["formatted"]?.ToString() ?? a["text"]?.ToString() ?? "",
            Dismissed: a["dismissed"]?.GetValue<bool>() ?? false)).ToList();

    public static IReadOnlyList<TrueNasApp> ParseApps(JsonNode json) =>
        json.AsArray().Where(a => a is not null).Select(a => new TrueNasApp(
            Name: a!["name"]?.GetValue<string>() ?? a["id"]?.GetValue<string>() ?? "?",
            State: a["state"]?.GetValue<string>() ?? "UNKNOWN",
            Version: a["version"]?.ToString())).ToList();

    // TrueNAS returns sizes either as raw numbers or as { "parsed": 123, "rawvalue": "123", ... }.
    private static long ReadParsed(JsonNode? node) =>
        node is JsonObject obj ? ReadLong(obj["parsed"]) : ReadLong(node);

    private static long ReadLong(JsonNode? node)
    {
        if (node is not JsonValue v) return 0;
        if (v.TryGetValue<long>(out var l)) return l;
        if (v.TryGetValue<double>(out var d)) return (long)d;
        if (v.TryGetValue<string>(out var s) && long.TryParse(s, out var p)) return p;
        return 0;
    }
}

public sealed class TrueNasRpcException(string message) : Exception(message);
