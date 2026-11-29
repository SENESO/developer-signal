using DeveloperSignal.Domain;

namespace DeveloperSignal.Tests;

public class CanonicalizerTests
{
    [Fact]
    public void StripsUtmAndRefParameters()
    {
        string result = UrlCanonicalizer.Canonicalize(
            "https://example.com/post?utm_source=news&utm_medium=email&ref=hn&id=42");
        Assert.Equal("https://example.com/post?id=42", result);
    }

    [Fact]
    public void UtmVariantMatchesCleanUrl()
    {
        string withUtm = UrlCanonicalizer.Canonicalize("https://blog.example/post?utm_source=test");
        string clean = UrlCanonicalizer.Canonicalize("https://blog.example/post");
        Assert.Equal(clean, withUtm);
    }

    [Fact]
    public void NormalisesCaseFragmentPortAndTrailingSlash()
    {
        string result = UrlCanonicalizer.Canonicalize("HTTPS://Example.COM:443/Post/#comments");
        Assert.Equal("https://example.com/Post", result);
    }

    [Fact]
    public void SortsRemainingQueryParameters()
    {
        string result = UrlCanonicalizer.Canonicalize("https://example.com/p?b=2&a=1");
        Assert.Equal("https://example.com/p?a=1&b=2", result);
    }

    [Fact]
    public void KeepsNonDefaultPort()
    {
        string result = UrlCanonicalizer.Canonicalize("http://example.com:8080/p");
        Assert.Equal("http://example.com:8080/p", result);
    }
}
