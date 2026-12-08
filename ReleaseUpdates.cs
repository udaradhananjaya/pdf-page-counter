using System;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;

internal static class ReleaseUpdates
{
    private const string LatestRelease = "https://api.github.com/repos/udaradhananjaya/pdf-page-counter/releases/latest";
    private const string DownloadRoot = "https://github.com/udaradhananjaya/pdf-page-counter/releases/download/";
    private const string AssetName = "PDF-Page-Counter.exe";

    internal static async Task<Uri> CheckAsync(Version current)
    {
        using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) })
            return await CheckAsync(http, current).ConfigureAwait(false);
    }

    internal static async Task<Uri> CheckAsync(HttpClient http, Version current)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease))
        {
            request.Headers.UserAgent.ParseAdd("PDF-Page-Counter/" + current.ToString(3));
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            try
            {
                using (var response = await http.SendAsync(request).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return null;
                    using (var json = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        var release = (GitHubRelease)new DataContractJsonSerializer(typeof(GitHubRelease)).ReadObject(json);
                        return DownloadFor(release, current);
                    }
                }
            }
            catch (HttpRequestException) { return null; }
            catch (TaskCanceledException) { return null; }
            catch (SerializationException) { return null; }
        }
    }

    private static Uri DownloadFor(GitHubRelease release, Version current)
    {
        Version latest;
        if (release == null || release.Draft || release.Prerelease || string.IsNullOrEmpty(release.Tag) ||
            !release.Tag.StartsWith("v", StringComparison.Ordinal) ||
            !Version.TryParse(release.Tag.Substring(1), out latest) || latest.Build < 0 || latest.Revision >= 0 ||
            latest <= new Version(current.Major, current.Minor, current.Build) || release.Assets == null)
            return null;

        string expectedUrl = DownloadRoot + "v" + latest.ToString(3) + "/" + AssetName;
        foreach (ReleaseAsset asset in release.Assets)
            if (asset != null && asset.Name == AssetName && asset.Url == expectedUrl)
                return new Uri(expectedUrl);
        return null;
    }

    internal static void OpenDownload(Uri url)
    {
        Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
    }

    [DataContract]
    private sealed class GitHubRelease
    {
        [DataMember(Name = "tag_name")] public string Tag { get; set; }
        [DataMember(Name = "draft")] public bool Draft { get; set; }
        [DataMember(Name = "prerelease")] public bool Prerelease { get; set; }
        [DataMember(Name = "assets")] public ReleaseAsset[] Assets { get; set; }
    }

    [DataContract]
    private sealed class ReleaseAsset
    {
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "browser_download_url")] public string Url { get; set; }
    }
}
