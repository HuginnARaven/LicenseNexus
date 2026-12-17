using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LicenseNexus.LoadTests.Helpers;

public sealed class PrometheusMetricsExporter
{
    private readonly string _prometheusBaseUrl;
    private readonly string _cadvisorInstance;
    private readonly string _rateWindow;
    private readonly int _stepSeconds;

    private DateTimeOffset? _startTimeUtc;

    public PrometheusMetricsExporter(
        string prometheusBaseUrl = "http://localhost:9090",
        string cadvisorInstance = "cadvisor:8080",
        string rateWindow = "10s",
        int stepSeconds = 2)
    {
        _prometheusBaseUrl = prometheusBaseUrl.TrimEnd('/');
        _cadvisorInstance = cadvisorInstance;
        _rateWindow = rateWindow;
        _stepSeconds = stepSeconds;
    }

    public void Start()
    {
        _startTimeUtc = DateTimeOffset.UtcNow;
        Console.WriteLine($"\n[PrometheusExporter] Marked test start time: {_startTimeUtc.Value.ToLocalTime():HH:mm:ss} (local).");
    }

    public async Task ExportAsync(
        TargetArchitecture architecture,
        string outputDirectory,
        string filePrefix,
        TimeSpan? coolDownDuration = null)
    {
        if (_startTimeUtc is null)
        {
            Console.WriteLine("[PrometheusExporter] Export skipped: Start() was not called.");
            return;
        }

        if (coolDownDuration is { TotalSeconds: > 0 } coolDown)
        {
            Console.WriteLine($"\n[PrometheusExporter] Cooling down for {coolDown.TotalSeconds:0}s to capture resource release...");
            await Task.Delay(coolDown);
        }

        var endTimeUtc = DateTimeOffset.UtcNow;

        // Wait briefly so Prometheus finishes scraping the final data point at endTimeUtc (scrape_interval = 2s)
        var scrapeFlushDelay = TimeSpan.FromSeconds(Math.Max(3, _stepSeconds + 1));
        await Task.Delay(scrapeFlushDelay);

        Directory.CreateDirectory(outputDirectory);

        var startUnix = _startTimeUtc.Value.ToUnixTimeSeconds();
        var endUnix = endTimeUtc.ToUnixTimeSeconds();

        var targets = GetTargetContainers(architecture);

        using var httpClient = new HttpClient();
        httpClient.Timeout = TimeSpan.FromSeconds(20);

        Console.WriteLine($"[PrometheusExporter] Exporting {targets.Length * 2} CSV files ({architecture} architecture) for window {_startTimeUtc.Value.ToLocalTime():HH:mm:ss} .. {endTimeUtc.ToLocalTime():HH:mm:ss}...");

        foreach (var (shortName, containerName) in targets)
        {
            var cpuQuery = $"sum(rate(container_cpu_usage_seconds_total{{instance=\"{_cadvisorInstance}\",name=\"{containerName}\"}}[{_rateWindow}])) by (name) * 100";
            var cpuPoints = await QueryRangeAsync(httpClient, cpuQuery, startUnix, endUnix);
            var cpuFilePath = Path.Combine(outputDirectory, $"{filePrefix}_{shortName}_cpu.csv");
            await WriteCpuCsvAsync(cpuFilePath, containerName, startUnix, endUnix, cpuPoints);

            var ramQuery = $"sum(container_memory_rss{{instance=\"{_cadvisorInstance}\",name=\"{containerName}\"}}) by (name)";
            var ramPoints = await QueryRangeAsync(httpClient, ramQuery, startUnix, endUnix);
            var ramFilePath = Path.Combine(outputDirectory, $"{filePrefix}_{shortName}_ram.csv");
            await WriteRamCsvAsync(ramFilePath, containerName, startUnix, endUnix, ramPoints);
        }

        Console.WriteLine($"[PrometheusExporter] Hardware metrics saved to: {outputDirectory}\n");
    }

    private static (string ShortName, string ContainerName)[] GetTargetContainers(TargetArchitecture architecture)
    {
        return architecture switch
        {
            TargetArchitecture.Redis =>
            [
                ("redis", "licensenexus_redis"),
                ("mssql", "licensenexus_mssql"),
                ("api", "licensenexus_api")
            ],
            TargetArchitecture.Mongo =>
            [
                ("mongo", "licensenexus_mongo"),
                ("mssql", "licensenexus_mssql"),
                ("api", "licensenexus_api")
            ],
            TargetArchitecture.Sql =>
            [
                ("mssql", "licensenexus_mssql"),
                ("api", "licensenexus_api")
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(architecture), architecture, "Unsupported target architecture.")
        };
    }

    private async Task<Dictionary<long, double>> QueryRangeAsync(
        HttpClient httpClient,
        string promQl,
        long startUnix,
        long endUnix)
    {
        var points = new Dictionary<long, double>();
        var url = string.Create(
            CultureInfo.InvariantCulture,
            $"{_prometheusBaseUrl}/api/v1/query_range?query={Uri.EscapeDataString(promQl)}&start={startUnix}&end={endUnix}&step={_stepSeconds}s");

        try
        {
            using var response = await httpClient.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"[PrometheusExporter] HTTP {(int)response.StatusCode} from Prometheus for query: {promQl}");
                return points;
            }

            await using var stream = await response.Content.ReadAsStreamAsync();
            using var doc = await JsonDocument.ParseAsync(stream);

            var root = doc.RootElement;
            if (!root.TryGetProperty("status", out var statusProp) || statusProp.GetString() != "success")
            {
                Console.WriteLine($"[PrometheusExporter] Non-success response from Prometheus for query: {promQl}");
                return points;
            }

            var results = root.GetProperty("data").GetProperty("result");
            if (results.GetArrayLength() == 0)
            {
                Console.WriteLine($"[PrometheusExporter] Warning: empty series returned for query: {promQl}");
                return points;
            }

            var values = results[0].GetProperty("values");
            foreach (var pair in values.EnumerateArray())
            {
                var ts = (long)Math.Round(pair[0].GetDouble());
                var rawValue = pair[1].GetString();

                if (rawValue is not null
                    && double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                    && double.IsFinite(parsed))
                {
                    points[ts] = parsed;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PrometheusExporter] Failed querying Prometheus ({promQl}): {ex.Message}");
        }

        return points;
    }

    private async Task WriteCpuCsvAsync(
        string filePath,
        string containerName,
        long startUnix,
        long endUnix,
        Dictionary<long, double> points)
    {
        var sb = new StringBuilder();
        sb.AppendLine("ElapsedSeconds,TimestampUtc,LocalTime,Container,CpuPercent");

        for (var ts = startUnix; ts <= endUnix; ts += _stepSeconds)
        {
            var elapsed = ts - startUnix;
            var dto = DateTimeOffset.FromUnixTimeSeconds(ts);
            var utcIso = dto.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            var localTime = dto.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

            var cpuFormatted = points.TryGetValue(ts, out var val)
                ? val.ToString("F2", CultureInfo.InvariantCulture)
                : string.Empty;

            sb.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{elapsed},{utcIso},{localTime},{containerName},{cpuFormatted}"));
        }

        await File.WriteAllTextAsync(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private async Task WriteRamCsvAsync(
        string filePath,
        string containerName,
        long startUnix,
        long endUnix,
        Dictionary<long, double> points)
    {
        var sb = new StringBuilder();
        sb.AppendLine("ElapsedSeconds,TimestampUtc,LocalTime,Container,MemoryRssBytes,MemoryRssMiB");

        for (var ts = startUnix; ts <= endUnix; ts += _stepSeconds)
        {
            var elapsed = ts - startUnix;
            var dto = DateTimeOffset.FromUnixTimeSeconds(ts);
            var utcIso = dto.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            var localTime = dto.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

            if (points.TryGetValue(ts, out var bytes))
            {
                var bytesFormatted = Math.Round(bytes).ToString("F0", CultureInfo.InvariantCulture);
                var mibFormatted = (bytes / (1024.0 * 1024.0)).ToString("F2", CultureInfo.InvariantCulture);

                sb.AppendLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{elapsed},{utcIso},{localTime},{containerName},{bytesFormatted},{mibFormatted}"));
            }
            else
            {
                sb.AppendLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{elapsed},{utcIso},{localTime},{containerName},,"));
            }
        }

        await File.WriteAllTextAsync(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
