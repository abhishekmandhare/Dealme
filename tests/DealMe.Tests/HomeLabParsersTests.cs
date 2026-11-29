namespace DealMe.Tests;

using System.Text.Json.Nodes;
using DealMe.Infrastructure.Services.HomeLab;
using Xunit;

public class HomeLabParsersTests
{
    [Fact]
    public void ParseBlocking_disabled_with_timer()
    {
        var s = HomeLabParsers.ParseBlocking(JsonNode.Parse("""{"blocking":"disabled","timer":299.6,"took":0.01}""")!);
        Assert.False(s.BlockingEnabled);
        Assert.Equal(300, s.SecondsUntilReEnable);
    }

    [Fact]
    public void ParseBlocking_enabled_without_timer()
    {
        var s = HomeLabParsers.ParseBlocking(JsonNode.Parse("""{"blocking":"enabled","timer":null}""")!);
        Assert.True(s.BlockingEnabled);
        Assert.Null(s.SecondsUntilReEnable);
    }

    [Fact]
    public void ParseSessionId_returns_null_when_invalid()
    {
        Assert.Null(HomeLabParsers.ParseSessionId(JsonNode.Parse("""{"session":{"valid":false,"sid":null}}""")!));
        Assert.Equal("abc", HomeLabParsers.ParseSessionId(JsonNode.Parse("""{"session":{"valid":true,"sid":"abc"}}""")!));
    }

    [Fact]
    public void TryGetRpcResult_skips_other_ids_and_throws_on_error()
    {
        Assert.False(HomeLabParsers.TryGetRpcResult("""{"jsonrpc":"2.0","method":"collection_update","params":{}}""", 1, out _));
        Assert.False(HomeLabParsers.TryGetRpcResult("""{"jsonrpc":"2.0","id":2,"result":true}""", 1, out _));
        Assert.True(HomeLabParsers.TryGetRpcResult("""{"jsonrpc":"2.0","id":1,"result":true}""", 1, out var r));
        Assert.True(r!.GetValue<bool>());
        Assert.Throws<TrueNasRpcException>(() =>
            HomeLabParsers.TryGetRpcResult("""{"jsonrpc":"2.0","id":1,"error":{"code":-32601,"message":"Method not found"}}""", 1, out _));
    }

    [Fact]
    public void BuildRpcRequest_shape()
    {
        var json = JsonNode.Parse(HomeLabParsers.BuildRpcRequest(7, "pool.query", null))!;
        Assert.Equal("2.0", json["jsonrpc"]!.GetValue<string>());
        Assert.Equal(7, json["id"]!.GetValue<int>());
        Assert.Equal("pool.query", json["method"]!.GetValue<string>());
        Assert.Empty(json["params"]!.AsArray());
    }

    [Fact]
    public void ParsePools_computes_used_percent()
    {
        var pools = HomeLabParsers.ParsePools(JsonNode.Parse(
            """[{"name":"tank","status":"ONLINE","healthy":true,"size":4000,"allocated":1000,"free":3000}]""")!);
        var p = Assert.Single(pools);
        Assert.Equal("tank", p.Name);
        Assert.Equal(25.0, p.UsedPercent);
        Assert.Equal(3000, p.FreeBytes);
    }

    private const string Datasets = """
    [
      {"id":"tank","pool":"tank","used":{"parsed":900},"available":{"parsed":100}},
      {"id":"tank/media","pool":"tank","used":{"parsed":600,"rawvalue":"600"},"available":{"parsed":400}},
      {"id":"tank/media/movies","pool":"tank","used":{"parsed":500},"available":{"parsed":400}},
      {"id":"tank/ix-apps","pool":"tank","used":{"parsed":50},"available":{"parsed":400}},
      {"id":"tank/.system","pool":"tank","used":{"parsed":5},"available":{"parsed":400}}
    ]
    """;

    [Fact]
    public void ParseDatasets_defaults_to_first_level_user_datasets()
    {
        var ds = HomeLabParsers.ParseDatasets(JsonNode.Parse(Datasets)!, []);
        var d = Assert.Single(ds);
        Assert.Equal("tank/media", d.Id);
        Assert.Equal(1000, d.TotalBytes);
        Assert.Equal(60.0, d.UsedPercent);
    }

    [Fact]
    public void ParseDatasets_honours_explicit_list()
    {
        var ds = HomeLabParsers.ParseDatasets(JsonNode.Parse(Datasets)!, ["tank/media/movies"]);
        Assert.Equal("tank/media/movies", Assert.Single(ds).Id);
    }

    [Fact]
    public void ParseSystemInfo_maps_fields()
    {
        var s = HomeLabParsers.ParseSystemInfo(JsonNode.Parse(
            """{"hostname":"truenas","version":"25.04.2","physmem":34359738368,"uptime_seconds":3600.5,"loadavg":[0.123,0.5,1]}""")!);
        Assert.Equal("truenas", s.Hostname);
        Assert.Equal(34359738368, s.PhysicalMemoryBytes);
        Assert.Equal(3600, s.UptimeSeconds);
        Assert.Equal([0.12, 0.5, 1], s.LoadAverage);
    }

    [Fact]
    public void ParseApps_and_alerts()
    {
        var apps = HomeLabParsers.ParseApps(JsonNode.Parse("""[{"name":"pihole","state":"RUNNING","version":"1.2.3"}]""")!);
        Assert.Equal("RUNNING", Assert.Single(apps).State);
        var alerts = HomeLabParsers.ParseAlerts(JsonNode.Parse("""[{"level":"WARNING","formatted":"Pool tank is 85% full","dismissed":false}]""")!);
        Assert.Equal("Pool tank is 85% full", Assert.Single(alerts).Message);
    }
}
