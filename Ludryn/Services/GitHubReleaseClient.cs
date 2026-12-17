using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Ludryn.Services;

internal sealed record AppUpdate(Version Version, Uri DownloadUrl, long Size, string Sha256);

internal sealed class GitHubReleaseClient(HttpClient http)
{
    private const string DigestPrefix = "sha256:";
    private const string Repository = "Sllinter/Ludryn";
    private const string LatestRelease = $"https://api.github.com/repos/{Repository}/releases/latest";

    public async Task<AppUpdate?> FindUpdateAsync(Version installedVersion)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var release = await http.GetFromJsonAsync<Release>(LatestRelease, timeout.Token);
        if (release is null || release.Draft || release.Prerelease ||
            release.Tag is not ['v', ..] || !Version.TryParse(release.Tag[1..], out var version) ||
            version.Revision < 0 || release.Tag != $"v{version}")
        {
            throw new InvalidDataException("Versão inválida no GitHub Releases.");
        }

        if (version <= installedVersion)
        {
            return null;
        }

        var name = $"Ludryn-Setup-{version}.exe";
        var url = new Uri($"https://github.com/{Repository}/releases/download/{release.Tag}/{name}");
        var asset = release.Assets?.SingleOrDefault(item => item.Name == name);
        if (asset is null || asset.Url != url.AbsoluteUri || asset.Size <= 0 ||
            asset.Digest is not { } digest || !digest.StartsWith(DigestPrefix, StringComparison.Ordinal) ||
            digest.Length != DigestPrefix.Length + 64 || !digest[DigestPrefix.Length..].All(Uri.IsHexDigit))
        {
            throw new InvalidDataException("Instalador ou SHA-256 indisponível.");
        }

        return new AppUpdate(version, url, asset.Size, digest[DigestPrefix.Length..]);
    }

    public async Task DownloadAsync(AppUpdate update, string path, Action<int> reportProgress)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        var token = timeout.Token;
        using var response = await http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(token);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        var buffer = new byte[81920];
        long received = 0;
        var lastPercent = -1;
        int count;
        while ((count = await source.ReadAsync(buffer, token)) > 0)
        {
            received += count;
            if (received > update.Size)
            {
                throw new InvalidDataException("O download excedeu o tamanho esperado.");
            }

            await file.WriteAsync(buffer.AsMemory(0, count), token);
            var percent = (int)(100 * received / update.Size);
            if (percent != lastPercent)
            {
                lastPercent = percent;
                reportProgress(percent);
            }
        }

        if (received != update.Size)
        {
            throw new InvalidDataException("Download incompleto.");
        }
    }

    private sealed record Release(
        [property: JsonPropertyName("tag_name")] string Tag,
        bool Draft, bool Prerelease, Asset[] Assets);

    private sealed record Asset(string Name, long Size, string? Digest,
        [property: JsonPropertyName("browser_download_url")] string Url);
}
