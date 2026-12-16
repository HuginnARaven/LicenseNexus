using System.Text;
using System.Text.Json;
using LicenseNexus.LoadTests.Helpers;
using NBomber.Contracts;
using NBomber.CSharp;
using NBomber.Http.CSharp;

namespace LicenseNexus.LoadTests.Scenarios;

public class PatchUpdateScenarioBuilder
{
    public static ScenarioProps Build(
        HttpClient httpClient, 
        string baseUrl, 
        int concurrentUsers, 
        TimeSpan warmUpDuration, 
        TimeSpan loadDuration)
    {
        return Scenario.Create("patch_update_scenario", async context => 
            {
                var productId = PayloadGenerator.GetRandomProductId();
                var patchPayload = PayloadGenerator.GetRandomPartialPatch();
                var url = $"{baseUrl}/api/product/{productId}";
            
                var jsonPayload = JsonSerializer.Serialize(patchPayload);
                var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
        
                var request = Http.CreateRequest("PATCH", url)
                    .WithHeader("Accept", "application/json")
                    .WithBody(content);
        
                return await Http.Send(httpClient, request);
            })
            .WithWarmUpSimulations(Simulation.RampingConstant(copies: concurrentUsers, during: warmUpDuration))
            .WithLoadSimulations(Simulation.KeepConstant(copies: concurrentUsers, during: loadDuration));
    }
}