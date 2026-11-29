using System.Text.Json.Serialization;
using DeveloperSignal.Collectors;
using DeveloperSignal.Data;
using DeveloperSignal.Domain;
using DeveloperSignal.Fetching;
using DurableExecution.Execution;

namespace DeveloperSignal.Workflows;

public sealed record CollectInput(string Source, string Window);

public sealed record ClusterInput(string Trigger);

public sealed record DigestInput(string[] Topics, int WindowHours);

public sealed record CollectResult(
    string Source,
    int Fetched,
    int Inserted,
    int Duplicates,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<FeedResult>? Feeds = null);

public sealed class CollectWorkflows(
    HackerNewsCollector hn,
    GitHubReleasesCollector github,
    RssCollector rss,
    ItemStore items,
    ClusterActivity cluster,
    EnrichActivity enrich,
    StoryStore stories,
    DigestActivity digest,
    RetryPolicy retryPolicy)
{
    public const string HnDefinition = "collect-hn/v1";
    public const string GitHubDefinition = "collect-github/v1";
    public const string RssDefinition = "collect-rss/v1";
    public const string ClusterDefinition = "cluster/v1";
    public const string DigestDefinition = "digest/v1";

    public Func<WorkflowContext, Task<object?>> HnBody(CollectInput input) => async ctx =>
    {
        var ids = await ctx.CallActivityAsync("hn.top-ids", input.Window,
            _ => hn.GetTopIdsAsync(), retryPolicy);

        var calls = ids.Select(id => new ActivityCall<ItemFetchResult>(
            "hn.fetch-item", id, _ => hn.GetItemAsync(id))
        { RetryPolicy = retryPolicy }).ToList();
        var fetched = await ctx.CallAllAsync(calls);

        var list = fetched.Where(f => f.Item is not null).Select(f => f.Item!).ToList();
        var stored = await StoreItems(ctx, list);
        return new CollectResult("hn", list.Count, stored.Inserted, stored.Duplicates);
    };

    public Func<WorkflowContext, Task<object?>> GitHubBody(CollectInput input, IReadOnlyList<string> repos) => async ctx =>
    {
        var calls = repos.Select(repo => new ActivityCall<List<RawItem>>(
            "github.releases", repo, _ => github.GetReleasesAsync(repo))
        { RetryPolicy = retryPolicy }).ToList();
        var perRepo = await ctx.CallAllAsync(calls);

        var list = perRepo.SelectMany(r => r).ToList();
        var stored = await StoreItems(ctx, list);
        return new CollectResult("github", list.Count, stored.Inserted, stored.Duplicates);
    };

    public Func<WorkflowContext, Task<object?>> RssBody(CollectInput input, IReadOnlyList<string> feeds) => async ctx =>
    {
        var results = new List<FeedResult>();
        foreach (string feed in feeds)
        {
            try
            {
                var result = await ctx.CallActivityAsync("rss.fetch-feed", feed, async _ =>
                {
                    try
                    {
                        return await rss.GetFeedAsync(feed);
                    }
                    catch (PermanentFetchException ex)
                    {
                        return new FeedResult(feed, new List<RawItem>(), ex.Message);
                    }
                }, retryPolicy);
                results.Add(result);
            }
            catch (ActivityFailedException ex)
            {
                results.Add(new FeedResult(feed, new List<RawItem>(),
                    $"skipped after retries: {ex.Message}"));
            }
        }

        var list = results.SelectMany(r => r.Items).ToList();
        var stored = await StoreItems(ctx, list);
        return new CollectResult("rss", list.Count, stored.Inserted, stored.Duplicates, results);
    };

    public Func<WorkflowContext, Task<object?>> ClusterBody(ClusterInput input) => async ctx =>
    {
        var touched = await ctx.CallActivityAsync("stories.cluster", input.Trigger,
            _ => Task.FromResult(cluster.Run()));

        var calls = touched.Select(id => new ActivityCall<StoryEnrichment?>(
            "stories.enrich", id, _ => Task.FromResult(enrich.Enrich(id)))).ToList();
        var enrichments = await ctx.CallAllAsync(calls);

        var toSave = enrichments.Where(e => e is not null).Select(e => e!).ToList();
        if (toSave.Count > 0)
        {
            await ctx.CallActivityAsync("stories.save-enrichments", toSave.Count, _ =>
            {
                stories.SaveEnrichments(toSave);
                return Task.FromResult(toSave.Count);
            });
        }
        return new ClusterResult(touched.Count, toSave.Count, touched.Count - toSave.Count);
    };

    public Func<WorkflowContext, Task<object?>> DigestBody(DigestInput input) => async ctx =>
    {
        var entries = await ctx.CallActivityAsync("digest.build", input,
            _ => Task.FromResult(digest.Build(input.Topics, input.WindowHours, DateTimeOffset.UtcNow)));
        return entries;
    };

    private Task<StoreResult> StoreItems(WorkflowContext ctx, List<RawItem> list) =>
        ctx.CallActivityAsync("items.store", list.Count,
            actx => Task.FromResult(items.InsertItems(list, DateTimeOffset.UtcNow)));
}

public sealed record ClusterResult(int StoriesTouched, int Enriched, int EnrichmentSkipped);
