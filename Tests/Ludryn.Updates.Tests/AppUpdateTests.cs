using System.ComponentModel;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Ludryn.Services;
using Xunit;

public sealed class AppUpdateTests : IDisposable
{
    private const string Name = "Ludryn-Setup-1.0.10.0.exe";
    private const string Download = $"https://github.com/Sllinter/Ludryn/releases/download/v1.0.10.0/{Name}";
    private static readonly byte[] Installer = [1, 2, 3, 4];
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private readonly FakeGitHub _github = new();
    private readonly HttpClient _http;
    private int _starts;

    public AppUpdateTests() => _http = new HttpClient(_github);

    private AppUpdateService CreateService(string installed = "1.0.9.0", Func<string, Task>? start = null) =>
        new(Version.Parse(installed), new GitHubReleaseClient(_http), _folder, start ?? (path =>
        {
            Assert.Equal(Installer, File.ReadAllBytes(path));
            _starts++;
            return Task.CompletedTask;
        }));

    [Fact]
    public async Task ChecksBeforeDownloadingAndRunsOnlyAfterUserAction()
    {
        var service = CreateService();
        await service.CheckAsync();
        Assert.Equal(new Version("1.0.10.0"), service.Available?.Version);
        Assert.Equal(0, _github.Downloads);
        Assert.Equal(0, _starts);
        await service.InstallAsync();
        Assert.Equal(1, _starts);
        Assert.Equal(1, _github.Downloads);
        Assert.False(service.IsBusy);
        Assert.Empty(Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("1.0.10.0")]
    [InlineData("1.0.10.1")]
    [InlineData("2.0.0.0")]
    public async Task DoesNotReinstallOrDowngrade(string installed)
    {
        var service = CreateService(installed);
        await service.CheckAsync();
        await service.InstallAsync();
        Assert.Null(service.Available);
        Assert.Contains("atualizado", service.Status);
        Assert.Equal(0, _github.Downloads);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("prerelease")]
    [InlineData("invalid-tag")]
    [InlineData("wrong-url")]
    [InlineData("without-digest")]
    [InlineData("missing-installer")]
    [InlineData("offline")]
    public async Task RejectsUnavailableOrUnsafeReleases(string fault)
    {
        _github.Fault = fault;
        var service = CreateService();
        await service.CheckAsync();
        await service.InstallAsync();
        Assert.Null(service.Available);
        Assert.False(service.IsBusy);
        Assert.DoesNotContain("está atualizado", service.Status);
        Assert.Equal(0, _github.Downloads);
    }

    [Fact]
    public async Task DoesNotOfferStaleInstallerAfterReleaseIsWithdrawn()
    {
        var service = CreateService();
        await service.CheckAsync();
        Assert.NotNull(service.Available);
        _github.Fault = "missing-installer";
        await service.CheckAsync();
        await service.InstallAsync();
        Assert.Null(service.Available);
        Assert.Equal(0, _github.Downloads);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task RejectsCorruptDownloadsAndAllowsRetry(int length)
    {
        var service = CreateService();
        await service.CheckAsync();
        _github.Content = new byte[length];
        await service.InstallAsync();
        Assert.Contains("integridade", service.Status);
        Assert.Equal(0, _starts);
        Assert.Empty(Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories));
        _github.Content = Installer;
        await service.InstallAsync();
        Assert.Equal(1, _starts);
    }

    [Fact]
    public async Task CancellationAndRepeatedActionsDoNotStartAnotherInstaller()
    {
        var opened = new TaskCompletionSource();
        var cancel = new TaskCompletionSource();
        var service = CreateService(start: async _ =>
        {
            opened.TrySetResult();
            await cancel.Task;
            throw new Win32Exception(1223);
        });
        await service.CheckAsync();
        var installation = service.InstallAsync();
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(service.IsBusy);
        await service.InstallAsync();
        await service.CheckAsync();
        Assert.Equal(1, _github.Downloads);
        Assert.Equal(1, _github.Checks);
        cancel.SetResult();
        await installation;
        Assert.False(service.IsBusy);
        Assert.Contains("cancelada", service.Status);
        Assert.NotNull(service.Available);
    }

    public void Dispose()
    {
        _http.Dispose();
        Directory.Delete(_folder, true);
    }

    private sealed class FakeGitHub : HttpMessageHandler
    {
        public string? Fault { get; set; }
        public byte[] Content { get; set; } = Installer;
        public int Checks { get; private set; }
        public int Downloads { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsoluteUri == Download)
            {
                Downloads++;
                return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(Content) });
            }

            Checks++;
            Assert.Equal("https://api.github.com/repos/Sllinter/Ludryn/releases/latest", request.RequestUri?.AbsoluteUri);
            if (Fault == "offline")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }

            var asset = new
            {
                name = Name,
                size = Installer.Length,
                digest = Fault == "without-digest" ? null : "sha256:" + Convert.ToHexString(SHA256.HashData(Installer)).ToLowerInvariant(),
                browser_download_url = Fault == "wrong-url" ? "https://example.org/setup.exe" : Download
            };
            return Task.FromResult(new HttpResponseMessage
            {
                Content = JsonContent.Create(new
                {
                    tag_name = Fault == "invalid-tag" ? "v1.0.10-beta" : "v1.0.10.0",
                    draft = Fault == "draft",
                    prerelease = Fault == "prerelease",
                    assets = new[] { asset }.Take(Fault == "missing-installer" ? 0 : 1)
                })
            });
        }
    }
}
