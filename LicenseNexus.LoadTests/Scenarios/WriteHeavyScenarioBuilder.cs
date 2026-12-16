using NBomber.Contracts;
using NBomber.CSharp;
using NBomber.Http.CSharp;
using LicenseNexus.LoadTests.Helpers;
using System.Text.Json;
using System.Text;

namespace LicenseNexus.LoadTests.Scenarios;

public class WriteHeavyScenarioBuilder
{
    public static ScenarioProps[] Build(
        HttpClient httpClient,
        string baseUrl,
        int targetRps,
        TimeSpan warmUpDuration,
        TimeSpan loadDuration)
    {
        int patchCopies = (int)Math.Round(targetRps * 0.8);
        int postCopies = targetRps - patchCopies;
        
        var patchScenario = Scenario.Create("write_heavy_patch", async context => 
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
            .WithWarmUpSimulations(Simulation.RampingInject(rate: patchCopies, interval: TimeSpan.FromSeconds(1), during: warmUpDuration))
            .WithLoadSimulations(Simulation.Inject(rate: patchCopies, interval: TimeSpan.FromSeconds(1), during: loadDuration));
        
        var postScenario = Scenario.Create("write_heavy_post", async context => 
            {
                var newProductPayload = PayloadGenerator.GetRandomNewProduct(); 
                var url = $"{baseUrl}/api/product";
                
                var jsonPayload = JsonSerializer.Serialize(newProductPayload);
                var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                var request = Http.CreateRequest("POST", url)
                    .WithHeader("Accept", "application/json")
                    .WithBody(content);

                var response = await Http.Send(httpClient, request);

                if (response.StatusCode == "OK" || response.StatusCode == "Created") 
                    return Response.Ok();

                return Response.Fail(statusCode: response.StatusCode);
            })
            .WithWarmUpSimulations(Simulation.RampingInject(rate: postCopies, interval: TimeSpan.FromSeconds(1), during: warmUpDuration))
            .WithLoadSimulations(Simulation.Inject(rate: postCopies, interval: TimeSpan.FromSeconds(1), during: loadDuration));
        
        return new[] { patchScenario, postScenario };
    }
}