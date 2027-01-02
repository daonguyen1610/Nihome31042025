using System.Net.Http.Json;

namespace NihomeBackend.IntegrationTests.Infrastructure;

internal static class DesignProjectCreateFixture
{
    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, object payload, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/design-projects")
        {
            Content = JsonContent.Create(payload),
        };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await client.SendAsync(request);
    }
}
