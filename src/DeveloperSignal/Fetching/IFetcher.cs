namespace DeveloperSignal.Fetching;

// Worth retrying: HTTP 429/5xx, network errors, timeouts.
public sealed class TransientFetchException : Exception
{
    public TransientFetchException(string message, Exception? inner = null) : base(message, inner) { }
}

// Not worth retrying: other 4xx responses.
public sealed class PermanentFetchException : Exception
{
    public PermanentFetchException(string message, Exception? inner = null) : base(message, inner) { }
}

public interface IFetcher
{
    Task<string> GetStringAsync(string url, CancellationToken ct = default);
}
