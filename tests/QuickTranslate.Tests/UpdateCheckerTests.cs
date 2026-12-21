using System.Net;
using System.Security.Cryptography;
using System.Text;
using QuickTranslate.Core.Updates;
using QuickTranslate.Tests.Helpers;

namespace QuickTranslate.Tests;

public class UpdateCheckerTests : IDisposable
{
    private readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static string Manifest(string version, string sha, string url = "https://example.com/setup.exe") =>
        $$"""{ "version": "{{version}}", "url": "{{url}}", "sha256": "{{sha}}", "size": 5, "notes": "novidades" }""";

    private static UpdateChecker Checker(StubHandler handler, string? feed = "https://example.com/update.json") =>
        new(new HttpClient(handler), () => feed);

    private static readonly string AnyHash = new('a', 64);

    [Fact]
    public async Task Without_a_feed_nothing_is_requested()
    {
        var handler = new StubHandler(_ => Json("{}"));
        var result = await Checker(handler, "  ").CheckAsync("0.4.0", default);

        Assert.Equal(UpdateStatus.NotConfigured, result.Status);
        Assert.Empty(handler.Calls);
    }

    [Theory]
    [InlineData("http://example.com/update.json")]
    [InlineData("ftp://example.com/update.json")]
    [InlineData("nao-e-url")]
    public async Task Non_https_feeds_are_refused_without_any_request(string feed)
    {
        var handler = new StubHandler(_ => Json("{}"));
        var result = await Checker(handler, feed).CheckAsync("0.4.0", default);

        Assert.Equal(UpdateStatus.Failed, result.Status);
        Assert.Empty(handler.Calls);
    }

    [Theory]
    [InlineData("0.4.1", UpdateStatus.Available)]
    [InlineData("0.10.0", UpdateStatus.Available)]
    [InlineData("v1.0.0", UpdateStatus.Available)]
    [InlineData("0.4.0", UpdateStatus.UpToDate)]
    [InlineData("0.3.9", UpdateStatus.UpToDate)]
    public async Task Compares_semantic_versions_numerically(string latest, UpdateStatus expected)
    {
        var handler = new StubHandler(_ => Json(Manifest(latest, AnyHash)));
        var result = await Checker(handler).CheckAsync("0.4.0", default);

        Assert.Equal(expected, result.Status);
        Assert.Single(handler.Calls);
    }

    [Fact]
    public async Task Current_version_with_build_metadata_is_understood()
    {
        var handler = new StubHandler(_ => Json(Manifest("0.4.1", AnyHash)));
        Assert.Equal(UpdateStatus.Available, (await Checker(handler).CheckAsync("0.4.0+abc123", default)).Status);
    }

    [Theory]
    [InlineData("""{ "version": "0.5.0", "url": "https://x.com/a.exe" }""")]                                   // sem hash
    [InlineData("""{ "version": "0.5.0", "url": "https://x.com/a.exe", "sha256": "curto" }""")]                 // hash inválido
    [InlineData("""{ "version": "0.5.0", "url": "http://x.com/a.exe", "sha256": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" }""")] // http
    [InlineData("""{ "version": "lixo", "url": "https://x.com/a.exe", "sha256": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" }""")]
    [InlineData("não é json")]
    public async Task Invalid_manifests_fail_safely(string body)
    {
        var result = await Checker(new StubHandler(_ => Json(body))).CheckAsync("0.4.0", default);
        Assert.Equal(UpdateStatus.Failed, result.Status);
        Assert.Null(result.Manifest);
    }

    [Fact]
    public async Task Server_errors_and_network_failures_are_reported_without_throwing()
    {
        Assert.Equal(UpdateStatus.Failed, (await Checker(new StubHandler(_ => Json("", HttpStatusCode.NotFound))).CheckAsync("0.4.0", default)).Status);
        Assert.Equal(UpdateStatus.Failed, (await Checker(new StubHandler(_ => throw new HttpRequestException())).CheckAsync("0.4.0", default)).Status);
    }

    [Fact]
    public async Task Download_verifies_the_hash_and_uses_a_fixed_file_name()
    {
        var payload = Encoding.UTF8.GetBytes("instalador-falso");
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) });
        var manifest = new UpdateManifest("0.4.1", "https://example.com/../../evil.exe", Sha(payload).ToUpperInvariant());

        var path = await Checker(handler).DownloadAsync(manifest, _dir.File("updates"), null, default);

        Assert.Equal(_dir.File("updates"), Path.GetDirectoryName(path));
        Assert.Equal("QuickTranslate-Setup-0.4.1.exe", Path.GetFileName(path));
        Assert.Equal(payload, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".part"));
    }

    [Fact]
    public async Task Hash_mismatch_deletes_the_file_and_throws()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 1, 2, 3 }) });
        var manifest = new UpdateManifest("0.4.1", "https://example.com/setup.exe", AnyHash);

        await Assert.ThrowsAsync<InvalidDataException>(() => Checker(handler).DownloadAsync(manifest, _dir.File("updates"), null, default));

        Assert.Empty(Directory.GetFiles(_dir.File("updates")));
    }

    [Fact]
    public async Task Download_refuses_invalid_manifests_and_http_errors()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Checker(handler).DownloadAsync(new UpdateManifest("0.4.1", "http://example.com/a.exe", AnyHash), _dir.File("u"), null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Checker(handler).DownloadAsync(new UpdateManifest("0.4.1", "https://example.com/a.exe", "xyz"), _dir.File("u"), null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Checker(handler).DownloadAsync(new UpdateManifest("0.4.1", "https://example.com/a.exe", AnyHash), _dir.File("u"), null, default));
    }

    [Fact]
    public async Task Download_reports_progress()
    {
        var payload = new byte[200_000];
        new Random(1).NextBytes(payload);
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) });
        var values = new List<double>();

        await Checker(handler).DownloadAsync(new UpdateManifest("1.0.0", "https://example.com/a.exe", Sha(payload)), _dir.File("u"), new SyncProgress(values), default);

        Assert.Contains(values, v => v > 0.99);
        Assert.Equal(values.OrderBy(v => v), values); // progresso nunca recua
    }

    /// <summary>Relator síncrono: <see cref="Progress{T}"/> entrega em paralelo no pool, o que torna a coleta instável.</summary>
    private sealed class SyncProgress(List<double> sink) : IProgress<double>
    {
        public void Report(double value) => sink.Add(value);
    }

    [Theory]
    [InlineData("1.2.3", 1, 2, 3)]
    [InlineData("v1.2", 1, 2, 0)]
    [InlineData("1.2.3-beta.1", 1, 2, 3)]
    [InlineData("1.2.3+sha", 1, 2, 3)]
    public void Parses_versions(string text, int major, int minor, int patch)
    {
        Assert.True(UpdateChecker.TryParseVersion(text, out var v));
        Assert.Equal((major, minor, patch), (v.Major, v.Minor, v.Build));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData(null)]
    public void Rejects_bad_versions(string? text) => Assert.False(UpdateChecker.TryParseVersion(text, out _));
}

public class UpdateFeedDefaultTests
{
    [Fact]
    public void New_settings_default_to_the_official_feed_over_https()
    {
        var settings = new QuickTranslate.Core.Settings.AppSettings();
        settings.Normalize();

        Assert.Equal(QuickTranslate.Core.Settings.UpdateSettings.DefaultFeedUrl, settings.Updates.FeedUrl);
        Assert.True(UpdateChecker.IsAllowedUrl(settings.Updates.FeedUrl));
        Assert.EndsWith("/releases/latest/download/update.json", settings.Updates.FeedUrl);
    }

    [Fact]
    public void Old_settings_with_an_empty_feed_receive_the_default_once()
    {
        var old = new QuickTranslate.Core.Settings.AppSettings { SchemaVersion = 1 };
        old.Updates.FeedUrl = "";
        old.Normalize();

        Assert.Equal(QuickTranslate.Core.Settings.UpdateSettings.DefaultFeedUrl, old.Updates.FeedUrl);
        Assert.Equal(QuickTranslate.Core.Settings.AppSettings.CurrentSchemaVersion, old.SchemaVersion);
    }

    [Fact]
    public void Clearing_the_feed_disables_updates_and_is_kept_after_migration()
    {
        var current = new QuickTranslate.Core.Settings.AppSettings();
        current.Updates.FeedUrl = "   ";
        current.Normalize();
        Assert.Equal("", current.Updates.FeedUrl);

        var custom = new QuickTranslate.Core.Settings.AppSettings { SchemaVersion = 1 };
        custom.Updates.FeedUrl = "https://example.com/meu.json";
        custom.Normalize();
        Assert.Equal("https://example.com/meu.json", custom.Updates.FeedUrl);
    }
}
