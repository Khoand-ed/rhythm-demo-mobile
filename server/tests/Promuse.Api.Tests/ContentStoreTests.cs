using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Promuse.Api.Content;
using Promuse.Contracts.Content;

namespace Promuse.Api.Tests;

/// <summary>The files on the disk, and how they are configured, without a host.</summary>
public sealed class ContentStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "promuse-store-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private ContentStore Store(long maxFileBytes = 1024) =>
        new(Options.Create(new ContentOptions { Directory = _root, MaxFileBytes = maxFileBytes }), new Env());

    /// <summary>
    /// A CDN put in front has to be the first address, and the only one when it is alone: .NET's binder adds
    /// to an array that has a default instead of replacing it.
    /// </summary>
    [Fact]
    public void ConfiguredAddresses_ReplaceThisServers()
    {
        ContentOptions options = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Content:BaseUrls:0"] = "https://cdn.example/" })
            .Build().GetSection("Content").Get<ContentOptions>()!;

        Assert.Equal(["https://cdn.example/"], options.BaseUrls);
    }

    // 关掉就要真的关 / "off" has to mean off: it is how a deployment that once had a CDN stops using it.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("off")]
    [InlineData(" OFF ")]
    public void WithoutACdn_ADeviceFetchesFromThisServer(string? cdn)
    {
        var options = new ContentOptions { CdnUrl = cdn };

        Assert.Equal(["/content/"], options.Addresses());
        Assert.True(options.CdnUrlIsUsable());
    }

    [Theory]
    [InlineData("https://promuse.b-cdn.net/content/")]
    [InlineData("https://promuse.b-cdn.net/content")]
    public void ACdn_GoesFirst_AndThisServerStaysBehindIt(string cdn)
    {
        var options = new ContentOptions { CdnUrl = cdn };

        Assert.Equal(["https://promuse.b-cdn.net/content/", "/content/"], options.Addresses());
        Assert.True(options.CdnUrlIsUsable());
    }

    [Theory]
    [InlineData("http://cdn.example/content/")]
    [InlineData("cdn.example/content/")]
    [InlineData("/content/")]
    [InlineData("https://cdn.example/content/?token=1")]
    public void ACdnAddressNoPhoneCouldUse_IsLeftOut(string cdn)
    {
        var options = new ContentOptions { CdnUrl = cdn };

        Assert.False(options.CdnUrlIsUsable());
        Assert.Equal(["/content/"], options.Addresses());
    }

    [Fact]
    public async Task AFileOverTheLimit_IsRefused_AndLeavesNothing()
    {
        byte[] bytes = new byte[2000];

        string? wrong = await Store().SaveFileAsync("android", ContentHash.Of(bytes), new MemoryStream(bytes), default);

        Assert.StartsWith("At most", wrong);
        Assert.Empty(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void OnlyWhatWasLeftLongAgo_IsCleared()
    {
        string tmp = Directory.CreateDirectory(Path.Combine(_root, "tmp")).FullName;
        string old = Path.Combine(tmp, "old"), going = Path.Combine(tmp, "going");
        File.WriteAllText(old, "x");
        File.WriteAllText(going, "x");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));

        Assert.Equal(1, Store().RemoveAbandoned(DateTimeOffset.UtcNow));

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(going));
    }

    private sealed class Env : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "";
    }
}
