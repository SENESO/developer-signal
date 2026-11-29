using DeveloperSignal.Collectors;
using DeveloperSignal.Config;
using DeveloperSignal.Data;
using DeveloperSignal.Domain;
using DeveloperSignal.Enrichment;
using DeveloperSignal.Fetching;
using DeveloperSignal.Workflows;
using DurableExecution.Execution;

namespace DeveloperSignal;

public sealed class AppServices
{
    public required AppConfig Config { get; init; }
    public required string DataDirectory { get; init; }
    public required ItemStore Items { get; init; }
    public required StoryStore Stories { get; init; }
    public required RunRegistry Runs { get; init; }
    public required CollectWorkflows Workflows { get; init; }
    public required WorkflowRunner Runner { get; init; }
    public required RetryPolicy RetryPolicy { get; init; }

    public static AppServices Create(string dataDirectory, AppConfig config, IFetcher fetcher, IStorySummarizer? summarizer = null)
    {
        var db = new AppDb(dataDirectory);
        var items = new ItemStore(db);
        var stories = new StoryStore(db);
        var runs = new RunRegistry(db);
        var gate = new ApiGate(config.ConcurrencyLimits, config.DefaultConcurrency);
        var hn = new HackerNewsCollector(fetcher, gate, config.HnMaxItems);
        var github = new GitHubReleasesCollector(fetcher, gate, config.GitHubSkipPrereleases);
        var rss = new RssCollector(fetcher, gate);
        var cluster = new ClusterActivity(items, stories, config.ClusterThreshold);
        var enrich = new EnrichActivity(stories, summarizer ?? new LocalStorySummarizer());
        var digest = new DigestActivity(stories);
        var retry = new RetryPolicy(
            config.RetryMaxAttempts,
            TimeSpan.FromMilliseconds(config.RetryInitialDelayMs),
            2.0,
            TimeSpan.FromSeconds(10));
        var workflows = new CollectWorkflows(hn, github, rss, items, cluster, enrich, stories, digest, retry);
        var runner = new WorkflowRunner(runs, Path.Combine(dataDirectory, "history"));
        return new AppServices
        {
            Config = config,
            DataDirectory = dataDirectory,
            Items = items,
            Stories = stories,
            Runs = runs,
            Workflows = workflows,
            Runner = runner,
            RetryPolicy = retry
        };
    }

    public async Task<CollectResult?> RunCollectorAsync(string source, string instanceId, string window)
    {
        var input = new CollectInput(source, window);
        CollectResult? result = null;
        Func<WorkflowContext, Task<object?>> body = source switch
        {
            "hn" => Workflows.HnBody(input),
            "github" => Workflows.GitHubBody(input, Config.GitHubRepos),
            "rss" => Workflows.RssBody(input, Config.RssFeeds),
            _ => throw new ArgumentException($"unknown source '{source}'")
        };
        string definition = source switch
        {
            "hn" => CollectWorkflows.HnDefinition,
            "github" => CollectWorkflows.GitHubDefinition,
            "rss" => CollectWorkflows.RssDefinition,
            _ => throw new ArgumentException($"unknown source '{source}'")
        };
        var outcome = await Runner.RunAsync(definition, instanceId, input, async ctx =>
        {
            var value = await body(ctx);
            result = value as CollectResult;
            return value;
        });
        return outcome == WorkflowRunOutcome.AlreadyCompleted ? null : result;
    }

    public async Task<ClusterResult?> RunClusterAsync(string instanceId, string trigger)
    {
        var input = new ClusterInput(trigger);
        ClusterResult? result = null;
        var body = Workflows.ClusterBody(input);
        var outcome = await Runner.RunAsync(CollectWorkflows.ClusterDefinition, instanceId, input, async ctx =>
        {
            var value = await body(ctx);
            result = value as ClusterResult;
            return value;
        });
        return outcome == WorkflowRunOutcome.AlreadyCompleted ? null : result;
    }

    public async Task<List<DigestEntry>?> RunDigestAsync(string instanceId, IReadOnlyList<string> topics, int windowHours)
    {
        var input = new DigestInput(topics.ToArray(), windowHours);
        List<DigestEntry>? result = null;
        var body = Workflows.DigestBody(input);
        var outcome = await Runner.RunAsync(CollectWorkflows.DigestDefinition, instanceId, input, async ctx =>
        {
            var value = await body(ctx);
            result = value as List<DigestEntry>;
            return value;
        });
        return outcome == WorkflowRunOutcome.AlreadyCompleted ? null : result;
    }
}
