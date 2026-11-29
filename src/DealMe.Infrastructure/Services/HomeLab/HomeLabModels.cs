namespace DealMe.Infrastructure.Services.HomeLab;

public sealed record PiholeStatus(bool BlockingEnabled, int? SecondsUntilReEnable);

public sealed record PoolUsage(
    string Name,
    string Status,
    bool Healthy,
    long SizeBytes,
    long UsedBytes,
    long FreeBytes)
{
    public double UsedPercent => SizeBytes <= 0 ? 0 : Math.Round(100.0 * UsedBytes / SizeBytes, 1);
}

public sealed record DatasetUsage(string Id, string Pool, long UsedBytes, long AvailableBytes)
{
    public long TotalBytes => UsedBytes + AvailableBytes;
    public double UsedPercent => TotalBytes <= 0 ? 0 : Math.Round(100.0 * UsedBytes / TotalBytes, 1);
}

public sealed record SystemSummary(
    string Hostname,
    string Version,
    long PhysicalMemoryBytes,
    long UptimeSeconds,
    double[] LoadAverage);

public sealed record TrueNasAlert(string Level, string Message, bool Dismissed);

public sealed record TrueNasApp(string Name, string State, string? Version);

public sealed record StorageReport(IReadOnlyList<PoolUsage> Pools, IReadOnlyList<DatasetUsage> Datasets);
