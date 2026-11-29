namespace DeveloperSignal.Domain;

public sealed record RawItem(
    string Source,
    string ExternalId,
    string Url,
    string Title,
    DateTimeOffset PublishedAt,
    string? Description);

public sealed record StoredItem(
    long Id,
    string Source,
    string ExternalId,
    string CanonicalUrl,
    string Title,
    DateTimeOffset PublishedAt,
    DateTimeOffset FetchedAt,
    string? Description);

public sealed record StoreResult(int Inserted, int Duplicates);

public sealed record ItemFetchResult(long Id, RawItem? Item);

public sealed record FeedResult(string FeedUrl, List<RawItem> Items, string? Error);

public sealed record Story(long Id, DateTimeOffset CreatedAt, List<StoredItem> Items);

public sealed record StoryEnrichment(
    long StoryId,
    string Headline,
    string Summary,
    string WhyItMatters,
    string MemberHash,
    bool Uncertain,
    DateTimeOffset EnrichedAt);

public sealed record DigestEntry(
    long StoryId,
    string Headline,
    string Url,
    double Score,
    double Relevance,
    double Recency,
    double SourceDiversity,
    int ItemCount,
    DateTimeOffset LatestPublishedAt);
