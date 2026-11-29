using System.Net;

namespace DeveloperSignal.Fetching;

public sealed class HttpFetcher : IFetcher
{
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeveloperSignal/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json, application/rss+xml, application/atom+xml, application/xml, text/xml, */*");
        return client;
    }

    public async Task<string> GetStringAsync(string url, CancellationToken ct = default)
    {
        HttpResponseMessage response;
        try
        {
            response = await Client.GetAsync(url, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new TransientFetchException($"network error fetching {url}: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new TransientFetchException($"timeout fetching {url}", ex);
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadAsStringAsync(ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests ||
                (int)response.StatusCode >= 500)
                throw new TransientFetchException($"HTTP {(int)response.StatusCode} fetching {url}");
            throw new PermanentFetchException($"HTTP {(int)response.StatusCode} fetching {url}");
        }
    }
}
