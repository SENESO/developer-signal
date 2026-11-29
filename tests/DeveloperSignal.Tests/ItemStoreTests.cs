using DeveloperSignal.Domain;

namespace DeveloperSignal.Tests;

public class ItemStoreTests
{
    private static RawItem Item(string source, string externalId, string url, string title) =>
        new(source, externalId, url, title, DateTimeOffset.UtcNow.AddHours(-1), null);

    [Fact]
    public void SameItemTwice_CountsSecondAsDuplicate()
    {
        using var app = new TestApp();
        var store = app.Services.Items;
        var item = Item("hn", "101", "https://example.com/a", "A story");

        var first = store.InsertItems(new[] { item }, DateTimeOffset.UtcNow);
        var second = store.InsertItems(new[] { item }, DateTimeOffset.UtcNow);

        Assert.Equal(1, first.Inserted);
        Assert.Equal(0, first.Duplicates);
        Assert.Equal(0, second.Inserted);
        Assert.Equal(1, second.Duplicates);
        Assert.Equal(1, store.Count());
    }

    [Fact]
    public void SameWindowTwice_IdenticalRowCount()
    {
        using var app = new TestApp();
        var store = app.Services.Items;
        var window = new[]
        {
            Item("hn", "1", "https://example.com/1", "One"),
            Item("hn", "2", "https://example.com/2", "Two"),
            Item("rss", "g1", "https://blog.example/1", "Three")
        };

        store.InsertItems(window, DateTimeOffset.UtcNow);
        int afterFirst = store.Count();
        var second = store.InsertItems(window, DateTimeOffset.UtcNow);

        Assert.Equal(3, afterFirst);
        Assert.Equal(afterFirst, store.Count());
        Assert.Equal(0, second.Inserted);
        Assert.Equal(3, second.Duplicates);
    }

    [Fact]
    public void UtmVariant_IsDuplicateByCanonicalUrl()
    {
        using var app = new TestApp();
        var store = app.Services.Items;
        store.InsertItems(new[] { Item("rss", "g1", "https://blog.example/post?utm_source=news", "Post") },
            DateTimeOffset.UtcNow);

        var result = store.InsertItems(new[] { Item("rss", "g2", "https://blog.example/post", "Post") },
            DateTimeOffset.UtcNow);

        Assert.Equal(0, result.Inserted);
        Assert.Equal(1, result.Duplicates);
        Assert.Equal(1, store.Count());
    }
}
