using System.Text.Json;
using DeveloperSignal;
using DeveloperSignal.Config;
using DeveloperSignal.Domain;
using DeveloperSignal.Fetching;
using DeveloperSignal.Hosting;
using DeveloperSignal.Workflows;

var argv = new List<string>(args);
string dataDir = TakeOption(argv, "--data")
    ?? Environment.GetEnvironmentVariable("DEVELOPER_SIGNAL_DATA")
    ?? Path.Combine(Directory.GetCurrentDirectory(), "data");
string? configPath = TakeOption(argv, "--config");

if (argv.Count == 0)
{
    PrintUsage();
    return 1;
}

var config = AppConfig.Load(configPath);
var services = AppServices.Create(dataDir, config, new HttpFetcher());
string command = argv[0];

try
{
    switch (command)
    {
        case "collect":
            return await CollectCommand(argv);
        case "serve":
            return await ServeCommand();
        case "items":
            return ItemsCommand(argv);
        case "story":
            return StoryCommand(argv);
        case "digest":
            return await DigestCommand(argv);
        case "runs":
            return RunsCommand(argv);
        case "replay":
            return await ReplayCommand(argv);
        default:
            Console.Error.WriteLine($"unknown command '{command}'");
            PrintUsage();
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"error: {ex.GetType().Name}: {ex.Message}");
    return 1;
}

async Task<int> CollectCommand(List<string> argv)
{
    string target = argv.Count > 1 ? argv[1] : "all";
    var sources = target == "all" ? new[] { "hn", "github", "rss" } : new[] { target };
    string stamp = DateTimeOffset.UtcNow.ToString("yyyyMMddTHHmmss");
    foreach (string source in sources)
    {
        string instanceId = $"collect-{source}-{stamp}";
        var result = await services.RunCollectorAsync(source, instanceId, stamp);
        if (result is null)
        {
            Console.WriteLine($"{source}: already completed ({instanceId})");
            continue;
        }
        Console.WriteLine($"{source}: fetched {result.Fetched}, inserted {result.Inserted}, duplicates {result.Duplicates}");
        if (result.Feeds is not null)
        {
            foreach (var feed in result.Feeds.Where(f => f.Error is not null))
                Console.WriteLine($"{source}: feed skipped: {feed.FeedUrl} — {feed.Error}");
        }
    }
    var cluster = await services.RunClusterAsync($"cluster-{stamp}", $"collect-{stamp}");
    if (cluster is not null)
        Console.WriteLine($"cluster: {cluster.StoriesTouched} stories touched, {cluster.Enriched} enriched, {cluster.EnrichmentSkipped} unchanged");
    return 0;
}

async Task<int> ServeCommand()
{
    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        cts.Cancel();
    };
    await new Scheduler(services, Console.Out).RunAsync(cts.Token);
    return 0;
}

int ItemsCommand(List<string> argv)
{
    int limit = 20;
    string? limitText = TakeOption(argv, "--limit");
    if (limitText is not null)
        limit = int.Parse(limitText);
    foreach (var item in services.Items.Recent(limit))
        Console.WriteLine($"#{item.Id} [{item.Source}] {item.PublishedAt:yyyy-MM-dd HH:mm} {item.Title}\n    {item.CanonicalUrl}");
    return 0;
}

int StoryCommand(List<string> argv)
{
    if (argv.Count < 2 || !long.TryParse(argv[1], out long id))
    {
        Console.Error.WriteLine("usage: story <id>");
        return 1;
    }
    var story = services.Stories.GetStory(id);
    if (story is null)
    {
        Console.Error.WriteLine($"story {id} not found");
        return 1;
    }
    var enrichment = services.Stories.GetEnrichment(id);
    Console.WriteLine(enrichment is not null ? enrichment.Headline : story.Items.FirstOrDefault()?.Title ?? $"Story {id}");
    if (enrichment is not null)
    {
        Console.WriteLine();
        Console.WriteLine(enrichment.Summary);
        Console.WriteLine();
        Console.WriteLine($"Why it matters: {enrichment.WhyItMatters}");
        if (enrichment.Uncertain)
            Console.WriteLine("Flagged uncertain: single source or weak cluster confidence.");
    }
    Console.WriteLine();
    Console.WriteLine($"Items ({story.Items.Count}):");
    foreach (var item in story.Items)
        Console.WriteLine($"- [#{item.Id}] [{item.Source}] {item.Title}\n  {item.CanonicalUrl}");
    return 0;
}

async Task<int> DigestCommand(List<string> argv)
{
    string topicsText = TakeOption(argv, "--topics")
        ?? string.Join(",", config.DigestTopics);
    var topics = topicsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    int window = config.DigestWindowHours;
    string? windowText = TakeOption(argv, "--window");
    if (windowText is not null)
        window = int.Parse(windowText);

    string stamp = DateTimeOffset.UtcNow.ToString("yyyyMMddTHHmmss");
    var entries = await services.RunDigestAsync($"digest-{stamp}", topics, window);
    if (entries is null)
    {
        Console.WriteLine("digest already produced for this instance");
        return 0;
    }
    Console.WriteLine("# Developer Signal digest");
    Console.WriteLine($"{DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC — topics: {string.Join(", ", topics)} — window: {window}h");
    Console.WriteLine();
    if (entries.Count == 0)
        Console.WriteLine("No stories in the window yet. Run `collect all` first.");
    int rank = 1;
    foreach (var entry in entries)
    {
        Console.WriteLine($"{rank}. {entry.Headline} (score {entry.Score:F2})");
        Console.WriteLine($"   relevance {entry.Relevance:F2} · recency {entry.Recency:F2} · source diversity {entry.SourceDiversity:F2} · {entry.ItemCount} item(s) · latest {entry.LatestPublishedAt:yyyy-MM-dd HH:mm} UTC");
        Console.WriteLine($"   {entry.Url}");
        rank++;
    }
    return 0;
}

int RunsCommand(List<string> argv)
{
    int limit = 20;
    string? limitText = TakeOption(argv, "--limit");
    if (limitText is not null)
        limit = int.Parse(limitText);
    foreach (var run in services.Runs.Recent(limit))
    {
        string finished = run.FinishedAt?.ToString("HH:mm:ss") ?? "-";
        Console.WriteLine($"{run.StartedAt:yyyy-MM-dd HH:mm:ss} {run.InstanceId} [{run.Definition}] {run.Status} (finished {finished})");
        if (run.Error is not null)
            Console.WriteLine($"    error: {run.Error}");
    }
    return 0;
}

async Task<int> ReplayCommand(List<string> argv)
{
    if (argv.Count < 2)
    {
        Console.Error.WriteLine("usage: replay <instance-id>");
        return 1;
    }
    var run = services.Runs.GetRun(argv[1]);
    if (run is null)
    {
        Console.Error.WriteLine($"run '{argv[1]}' not found");
        return 1;
    }
    string stamp = DateTimeOffset.UtcNow.ToString("HHmmss");
    string newId = $"{run.InstanceId}-replay-{stamp}";
    switch (run.Definition)
    {
        case CollectWorkflows.HnDefinition:
        case CollectWorkflows.GitHubDefinition:
        case CollectWorkflows.RssDefinition:
        {
            var input = JsonSerializer.Deserialize<CollectInput>(run.InputJson)!;
            string source = run.Definition switch
            {
                CollectWorkflows.HnDefinition => "hn",
                CollectWorkflows.GitHubDefinition => "github",
                _ => "rss"
            };
            var result = await services.RunCollectorAsync(source, newId, input.Window);
            Console.WriteLine(result is null
                ? $"{newId}: already completed"
                : $"{newId}: fetched {result.Fetched}, inserted {result.Inserted}, duplicates {result.Duplicates}");
            return 0;
        }
        case CollectWorkflows.ClusterDefinition:
        {
            var input = JsonSerializer.Deserialize<ClusterInput>(run.InputJson)!;
            var result = await services.RunClusterAsync(newId, input.Trigger);
            Console.WriteLine(result is null
                ? $"{newId}: already completed"
                : $"{newId}: {result.StoriesTouched} stories touched, {result.Enriched} enriched");
            return 0;
        }
        case CollectWorkflows.DigestDefinition:
        {
            var input = JsonSerializer.Deserialize<DigestInput>(run.InputJson)!;
            var entries = await services.RunDigestAsync(newId, input.Topics, input.WindowHours);
            Console.WriteLine(entries is null ? $"{newId}: already completed" : $"{newId}: {entries.Count} entries");
            return 0;
        }
        default:
            Console.Error.WriteLine($"don't know how to replay definition '{run.Definition}'");
            return 1;
    }
}

static string? TakeOption(List<string> argv, string name)
{
    int index = argv.IndexOf(name);
    if (index < 0 || index + 1 >= argv.Count)
        return null;
    string value = argv[index + 1];
    argv.RemoveAt(index + 1);
    argv.RemoveAt(index);
    return value;
}

static void PrintUsage()
{
    Console.WriteLine("""
        DeveloperSignal — scheduled story collection, clustering and digest on the durable execution engine.

        Commands:
          collect hn|github|rss|all   run one collector (or all), then cluster + enrich
          serve                       run the schedules (hn 1h, github 2h, rss 3h, digest daily) until Ctrl-C
          items [--limit n]           list recent items
          story <id>                  show a story with its member items
          digest [--topics "a,b,c"] [--window hours]
          runs [--limit n]            list workflow runs from the registry
          replay <instance-id>        start a fresh run with the same input as an earlier run

        Options:
          --data <dir>                data directory (default ./data, or DEVELOPER_SIGNAL_DATA)
          --config <path>             appsettings.json path
        """);
}
