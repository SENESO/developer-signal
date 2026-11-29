using DeveloperSignal.Fetching;
using DurableExecution.Execution;

namespace DeveloperSignal.Tests;

public class GateTests
{
    [Fact]
    public async Task Gate_LimitsConcurrency()
    {
        var gate = new ApiGate(new Dictionary<string, int> { ["hn"] = 3 }, defaultLimit: 3);
        int inFlight = 0, maxInFlight = 0;

        var tasks = Enumerable.Range(0, 12).Select(async _ =>
        {
            using (await gate.AcquireAsync("hn"))
            {
                int current = Interlocked.Increment(ref inFlight);
                int observed;
                while ((observed = maxInFlight) < current)
                    Interlocked.CompareExchange(ref maxInFlight, current, observed);
                await Task.Delay(30);
                Interlocked.Decrement(ref inFlight);
            }
        });
        await Task.WhenAll(tasks);

        Assert.True(maxInFlight <= 3, $"limit 3 exceeded: {maxInFlight}");
        Assert.True(maxInFlight >= 2, $"expected concurrency, got {maxInFlight}");
    }

    [Fact]
    public void RetryPolicy_DelaysGrowExponentially()
    {
        var policy = new RetryPolicy(4, TimeSpan.FromMilliseconds(100), 2.0, TimeSpan.FromSeconds(10));
        Assert.Equal(TimeSpan.FromMilliseconds(100), policy.DelayAfterFailedAttempt(1));
        Assert.Equal(TimeSpan.FromMilliseconds(200), policy.DelayAfterFailedAttempt(2));
        Assert.Equal(TimeSpan.FromMilliseconds(400), policy.DelayAfterFailedAttempt(3));
    }
}
