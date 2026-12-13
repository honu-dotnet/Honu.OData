using System.Net;
using System.Text;
using System.Text.Json;

namespace Honu.OData.Tests;

internal static class HttpTestHelpers
{
    public static async Task<JsonElement> GetJsonAsync(this HttpClient client, string url, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"GET {url}: {(int)response.StatusCode} {body}");
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<(HttpStatusCode Status, JsonElement Body)> SendJsonAsync(this HttpClient client, HttpMethod method, string url, object? payload = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (payload != null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        }

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        var json = body.TrimStart().StartsWith('{') ? JsonDocument.Parse(body).RootElement.Clone() : default;
        return (response.StatusCode, json);
    }

    public static int Count(this JsonElement collection) => collection.GetProperty("value").GetArrayLength();

    public static void AssertSuccess(HttpStatusCode status)
        => Assert.True(status is HttpStatusCode.OK or HttpStatusCode.NoContent or HttpStatusCode.Created, status.ToString());
}
