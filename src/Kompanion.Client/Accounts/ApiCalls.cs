using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kompanion.Core.Contracts;

namespace Kompanion.Client.Accounts;

public static class ApiCalls
{
    private record Problem(string? Detail);

    public static async Task<(T? Result, string? Error)> SendAsync<T>(this HttpClient http, HttpMethod method, string path, object? body = null)
        where T : class
    {
        try
        {
            using var response = await SendCoreAsync(http, method, path, body);
            return response.IsSuccessStatusCode
                ? (await response.Content.ReadFromJsonAsync<T>(), null)
                : (null, await DescribeAsync(response));
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            return (null, "Could not reach the Kompanion. Check your connection and try again.");
        }
    }

    public static async Task<string?> SendAsync(this HttpClient http, HttpMethod method, string path, object? body = null)
    {
        try
        {
            using var response = await SendCoreAsync(http, method, path, body);
            return response.IsSuccessStatusCode ? null : await DescribeAsync(response);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            return "Could not reach the Kompanion. Check your connection and try again.";
        }
    }

    /// <returns>Null when the Kompanion did not answer.</returns>
    public static async Task<StatusResponse?> GetStatusAsync(this HttpClient http)
    {
        try
        {
            return await http.GetFromJsonAsync<StatusResponse>("api/status");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            return null;
        }
    }

    private static async Task<HttpResponseMessage> SendCoreAsync(HttpClient http, HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, body.GetType()) };
        return await http.SendAsync(request);
    }

    private static async Task<string> DescribeAsync(HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json"
            && (await response.Content.ReadFromJsonAsync<Problem>())?.Detail is { } detail)
        {
            return detail;
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "You have been signed out. Sign in again.",
            HttpStatusCode.TooManyRequests => "The Kompanion is busy. Wait a moment and try again.",
            _ => "That did not work. Try again.",
        };
    }
}
