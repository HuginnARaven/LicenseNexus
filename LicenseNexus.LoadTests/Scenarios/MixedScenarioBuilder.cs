using NBomber.Contracts;
using NBomber.CSharp;
using NBomber.Http.CSharp;
using LicenseNexus.LoadTests.Helpers;
using System.Text.Json;
using System.Text;

namespace LicenseNexus.LoadTests.Scenarios;

public class MixedScenarioBuilder
{
    public static ScenarioProps[] Build(
        HttpClient httpClient,
        string baseUrl,
        int targetRps,
        TimeSpan warmUpDuration,
        TimeSpan loadDuration)
    {
        int readCopies = (int)Math.Round(targetRps * 0.8);
        int writeCopies = targetRps - readCopies;
        
        var readScenario = Scenario.Create("mixed_read_scenario", async context =>
        {
            var queryString = PayloadGenerator.GetRandomPreGeneratedUrl();
            var url = $"{baseUrl}/api/product/catalog?{queryString}";
            
            var request = Http.CreateRequest("GET", url)
                .WithHeader("Accept", "application/json");
            
            return await Http.Send(httpClient, request);
        })
        .WithWarmUpSimulations(Simulation.RampingInject(rate: readCopies, interval: TimeSpan.FromSeconds(1), during: warmUpDuration))
        .WithLoadSimulations(Simulation.Inject(rate: readCopies, interval: TimeSpan.FromSeconds(1), during: loadDuration));
        
        var writeScenario = Scenario.Create("mixed_write_scenario", async context =>
        {
            var productId = PayloadGenerator.GetRandomProductId();
            var patchPayload = PayloadGenerator.GetRandomPatch();
            var url = $"{baseUrl}/api/product/{productId}";
            
            var jsonPayload = JsonSerializer.Serialize(patchPayload);
            var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

            var request = Http.CreateRequest("PATCH", url)
                .WithHeader("Accept", "application/json")
                .WithBody(content);

            return await Http.Send(httpClient, request);
        })
        .WithWarmUpSimulations(Simulation.RampingInject(rate: writeCopies, interval: TimeSpan.FromSeconds(1), during: warmUpDuration))
        .WithLoadSimulations(Simulation.Inject(rate: writeCopies, interval: TimeSpan.FromSeconds(1), during: loadDuration));
        
        return new[] { readScenario, writeScenario };
    }
}