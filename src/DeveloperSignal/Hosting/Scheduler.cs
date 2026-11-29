namespace DeveloperSignal.Hosting;

// The engine has no cron primitive, so serve is a host loop that starts one
// workflow instance per schedule window. Instance ids carry the window, so a
// restart inside a window resumes (or finds AlreadyCompleted) instead of
// duplicating the run.
public sealed class Scheduler(AppServices services, TextWriter log)
{
    public async Task RunAsync(CancellationToken ct)
    {
        log.WriteLine("serve: hn hourly, github every 2h, rss every 3h, digest daily");
        while (!ct.IsCancellationRequested)
        {
            var now = DateTimeOffset.UtcNow;
            await TryCollect("hn", now, TimeSpan.FromHours(1), ct);
            await TryCollect("github", now, TimeSpan.FromHours(2), ct);
            await TryCollect("rss", now, TimeSpan.FromHours(3), ct);
            await TryDigest(now, ct);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task TryCollect(string source, DateTimeOffset now, TimeSpan interval, CancellationToken ct)
    {
        string bucket = Bucket(now, interval);
        string instanceId = $"collect-{source}-{bucket}";
        try
        {
            var result = await services.RunCollectorAsync(source, instanceId, bucket);
            if (result is not null)
            {
                log.WriteLine($"{instanceId}: fetched {result.Fetched}, inserted {result.Inserted}, duplicates {result.Duplicates}");
                var cluster = await services.RunClusterAsync($"cluster-{bucket}", instanceId);
                if (cluster is not null)
                    log.WriteLine($"cluster-{bucket}: {cluster.StoriesTouched} stories touched, {cluster.Enriched} enriched");
            }
        }
        catch (Exception ex)
        {
            log.WriteLine($"{instanceId}: FAILED {ex.GetType().Name}: {ex.Message} (replay with: replay {instanceId})");
        }
    }

    private async Task TryDigest(DateTimeOffset now, CancellationToken ct)
    {
        if (!TimeOnly.TryParse(services.Config.DigestTime, out var digestTime))
            digestTime = new TimeOnly(7, 0);
        var local = now.ToLocalTime();
        if (local.TimeOfDay < digestTime.ToTimeSpan())
            return;
        string instanceId = $"digest-{now:yyyyMMdd}";
        try
        {
            var entries = await services.RunDigestAsync(instanceId,
                services.Config.DigestTopics, services.Config.DigestWindowHours);
            if (entries is not null)
                log.WriteLine($"{instanceId}: {entries.Count} entries for topics {string.Join(", ", services.Config.DigestTopics)}");
        }
        catch (Exception ex)
        {
            log.WriteLine($"{instanceId}: FAILED {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static string Bucket(DateTimeOffset now, TimeSpan interval)
    {
        long ticks = now.UtcTicks - now.UtcTicks % interval.Ticks;
        return new DateTimeOffset(ticks, TimeSpan.Zero).ToString("yyyyMMddTHHmm");
    }
}
