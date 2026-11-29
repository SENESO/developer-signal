namespace DeveloperSignal.Domain;

public static class UrlCanonicalizer
{
    private static readonly HashSet<string> TrackingParams = new(StringComparer.OrdinalIgnoreCase)
    {
        "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "utm_id",
        "ref", "ref_src", "fbclid", "gclid", "dclid", "mc_cid", "mc_eid", "igshid", "spm"
    };

    public static string Canonicalize(string url)
    {
        url = url.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return url;

        var builder = new UriBuilder(uri)
        {
            Scheme = uri.Scheme.ToLowerInvariant(),
            Host = uri.Host.ToLowerInvariant(),
            Fragment = string.Empty
        };
        if ((uri.Scheme == "http" && uri.Port == 80) || (uri.Scheme == "https" && uri.Port == 443))
            builder.Port = -1;
        if (builder.Path.Length > 1 && builder.Path.EndsWith('/'))
            builder.Path = builder.Path.TrimEnd('/');

        var kept = new List<KeyValuePair<string, string>>();
        foreach (var pair in ParseQuery(uri.Query))
        {
            if (!TrackingParams.Contains(pair.Key))
                kept.Add(pair);
        }
        kept.Sort((a, b) =>
        {
            int byKey = string.Compare(a.Key, b.Key, StringComparison.Ordinal);
            return byKey != 0 ? byKey : string.Compare(a.Value, b.Value, StringComparison.Ordinal);
        });
        builder.Query = string.Join("&", kept.Select(p =>
            Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));
        return builder.ToString();
    }

    private static IEnumerable<KeyValuePair<string, string>> ParseQuery(string query)
    {
        if (string.IsNullOrEmpty(query))
            yield break;
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            string key = eq < 0 ? part : part[..eq];
            string value = eq < 0 ? string.Empty : part[(eq + 1)..];
            yield return new KeyValuePair<string, string>(
                Uri.UnescapeDataString(key), Uri.UnescapeDataString(value));
        }
    }
}
