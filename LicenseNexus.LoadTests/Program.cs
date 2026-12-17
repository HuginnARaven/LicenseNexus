using NBomber.CSharp;
using LicenseNexus.LoadTests.Helpers;
using LicenseNexus.LoadTests.Scenarios;
using System.Runtime;
using System.Text.Json;
using NBomber.Contracts.Stats;
using LicenseNexus.Domain.Models;
using NBomber.Contracts;
using NBomber.Sinks.OpenTelemetry;
using OpenTelemetry;
using OpenTelemetry.Exporter;

Environment.SetEnvironmentVariable("OTEL_DOTNET_EXPERIMENTAL_OTLP_EMIT_EXCEPTION_LOG", "true");
using var httpClient = new HttpClient(new SocketsHttpHandler
{
    UseCookies = false,
    UseProxy = false,
    MaxConnectionsPerServer = 1024,
    PooledConnectionIdleTimeout = TimeSpan.FromMinutes(5)
});

var otelSink = new OpenTelemetrySink(new OtlpExporterOptions {
    Endpoint = new Uri("http://127.0.0.1:9090/api/v1/otlp/v1/metrics"),
    Protocol = OtlpExportProtocol.HttpProtobuf,
    //TimeoutMilliseconds = 10000
});

// Configuration
var targetArchitecture = TargetArchitecture.Redis; // TargetArchitecture.Mongo, TargetArchitecture.Redis або TargetArchitecture.Sql
var runLabel = "100000"; // додатковий тег прогону, напр. "1000", "100000", "test"
var prometheusUrl = "http://localhost:9090";
var baseUrl = "http://localhost:5000"; 
var warmUpDuration = TimeSpan.FromSeconds(30);
var loadDuration = TimeSpan.FromMinutes(2);
var coolDownDuration = TimeSpan.FromSeconds(30);
var concurrentUsers = 100; // for closed model

var validScenarios = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "read", "write", "mixed", "consistency", "checkout", "textsearch", "put", "patch"
};

var targetScenario = args.Length > 0 ? args[0].ToLowerInvariant() : "read";
if (!validScenarios.Contains(targetScenario))
{
    Console.WriteLine($"Scenario '{targetScenario}' not found. Valid scenarios: {string.Join(", ", validScenarios)}");
    return;
}

if (args.Length > 1 && Enum.TryParse<TargetArchitecture>(args[1], ignoreCase: true, out var cliArchitecture))
{
    targetArchitecture = cliArchitecture;
}

var requiresProductsPayload = targetScenario != "read";
await InitializePayloadsAsync(httpClient, baseUrl, requiresProductsPayload);

async Task InitializePayloadsAsync(HttpClient client, string apiBaseUrl, bool fetchAllProducts)
{
    var products = fetchAllProducts
        ? await FetchProductsAsync(client, $"{apiBaseUrl}/api/product")
        : [];
    var vendorIds = await FetchIdsAsync(client, $"{apiBaseUrl}/api/vendor");
    var groupIds = await FetchIdsAsync(client, $"{apiBaseUrl}/api/productgroup");
    var typeIds = await FetchIdsAsync(client, $"{apiBaseUrl}/api/producttype");
    var unitMeasureIds = await FetchIdsAsync(client, $"{apiBaseUrl}/api/unitmeasure");
    var currencyIds = await FetchIdsAsync(client, $"{apiBaseUrl}/api/currency");
    var customerIds = await FetchIdsAsync(client, $"{apiBaseUrl}/api/customer");
    var orderStatusIds = await FetchIdsAsync(client, $"{apiBaseUrl}/api/orderstatus");
    var terms = fetchAllProducts
        ? products
            .Select(p => p.Title)
            .Where(x => !string.IsNullOrEmpty(x))
            .SelectMany(x => x!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(x => x.Length > 3) // taking 3+ letter word TODO: mb change later
            .Distinct()
            .ToArray()
        : [];
    var tagsNames = await FetchPropertyStringValuesAsync(client, $"{apiBaseUrl}/api/tag", "name");

    PayloadGenerator.Initialize(products, vendorIds, groupIds, typeIds, unitMeasureIds, currencyIds, customerIds, orderStatusIds, terms, tagsNames);

    products.Clear();
    products.TrimExcess();
}

async Task<int[]> FetchIdsAsync(HttpClient client, string url)
{
    try
    {
        var response = await client.GetAsync(url);
        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"Error loading from {url}: {response.StatusCode}");
            return Array.Empty<int>();
        }

        var jsonString = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(jsonString);
        
        return document.RootElement
            .EnumerateArray()
            .Select(x => x.GetProperty("id").GetInt32())
            .ToArray();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Parsing error {url}: {ex.Message}");
        return Array.Empty<int>();
    }
}

async Task<string[]> FetchPropertyStringValuesAsync(HttpClient client, string url, string propertyName)
{
    try
    {
        var response = await client.GetAsync(url);
        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"Error loading from {url}: {response.StatusCode}");
            return Array.Empty<string>();
        }

        var jsonString = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(jsonString);
        
        return document.RootElement
            .EnumerateArray()
            .Select(x => x.GetProperty(propertyName).ToString())
            .ToArray();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Parsing error {url}: {ex.Message}");
        return Array.Empty<string>();
    }
}

async Task<List<ProductModel>> FetchProductsAsync(HttpClient client, string url, int batchSize = 5000)
{
    var allProducts = new List<ProductModel>();
    var afterId = 0;
    var options = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true
    };

    try
    {
        while (true)
        {
            var batchUrl = $"{url}?afterId={afterId}&limit={batchSize}";
            var response = await client.GetAsync(batchUrl);
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"Error loading from {batchUrl}: {response.StatusCode}");
                break;
            }

            await using var stream = await response.Content.ReadAsStreamAsync();
            var batch = await JsonSerializer.DeserializeAsync<List<ProductModel>>(stream, options);
            if (batch == null || batch.Count == 0)
            {
                break;
            }

            var lastId = batch[^1].Id;
            if (lastId <= afterId)
            {
                break;
            }

            allProducts.AddRange(batch);
            afterId = lastId;

            if (batch.Count < batchSize)
            {
                break;
            }
        }

        Console.WriteLine($"Loaded {allProducts.Count} products in batches (batchSize={batchSize}).");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Parsing error {url}: {ex.Message}");
    }

    return allProducts;
}

// Read-Heavy Scenario (Product Search & Pagination)
var readScenario = ReadHeavyScenarioBuilder.Build(httpClient, baseUrl, concurrentUsers, warmUpDuration, loadDuration);

// Write-Heavy Scenario (80% PATCH, 20% POST)
var writeScenario = WriteHeavyScenarioBuilder.Build(httpClient, baseUrl, 600, warmUpDuration, loadDuration);

// Mixed Scenario (80% Read, 20% PATCH)
var mixedScenario = MixedScenarioBuilder.Build(httpClient, baseUrl, 1000, warmUpDuration, loadDuration);

var consistencyScenario = ConsistencyTestScenarioBuilder.Build(httpClient, baseUrl);

var checkoutScenario = CheckoutScenarioBuilder.Build(httpClient, baseUrl, concurrentUsers, warmUpDuration, loadDuration);

var textSearchScenario = TextSearchScenarioBuilder.Build(httpClient, baseUrl, concurrentUsers, warmUpDuration, loadDuration);

var putUpdateScenarioBuilder = PutUpdateScenarioBuilder.Build(httpClient, baseUrl, concurrentUsers, warmUpDuration, loadDuration);
var patchUpdateScenarioBuilder = PatchUpdateScenarioBuilder.Build(httpClient, baseUrl, concurrentUsers, warmUpDuration, loadDuration);

var scenarioDict = new Dictionary<string, ScenarioProps[]>
{
    { "read", [readScenario] },
    { "write", writeScenario },
    { "mixed", mixedScenario },
    { "consistency", consistencyScenario },
    { "checkout", [checkoutScenario] },
    { "textsearch", [textSearchScenario] },
    { "put", [putUpdateScenarioBuilder] },
    { "patch", [patchUpdateScenarioBuilder] },
};

var archPrefix = targetArchitecture.ToString().ToLowerInvariant();
var prefix = string.IsNullOrWhiteSpace(runLabel) ? archPrefix : $"{archPrefix}_{runLabel}";

var selectedScenario = scenarioDict[targetScenario];
var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
var reportFolder = $"./reports/{timestamp}_{prefix}_{targetScenario}";
Directory.CreateDirectory(reportFolder);

GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
GC.WaitForPendingFinalizers();
GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

var metricsExporter = new PrometheusMetricsExporter(prometheusBaseUrl: prometheusUrl);
metricsExporter.Start();

//HardwareMonitor.Start($"{reportFolder}/{prefix}_{targetScenario}_load_test_metrics.csv");

NBomberRunner
    .RegisterScenarios(selectedScenario)
    .WithReportFileName($"{prefix}_{targetScenario}_load_test_report")
    .WithReportFolder(reportFolder)
    .WithReportFormats(ReportFormat.Html, ReportFormat.Md)
    .WithReportingSinks(otelSink).Run();
//HardwareMonitor.Stop();

await metricsExporter.ExportAsync(
    architecture: targetArchitecture,
    outputDirectory: Path.Combine(reportFolder, "metrics"),
    filePrefix: $"{prefix}_{targetScenario}",
    coolDownDuration: coolDownDuration);