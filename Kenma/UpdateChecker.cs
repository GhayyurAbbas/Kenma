using System;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Kenma.Engines;

namespace Kenma
{
    public sealed record UpdateInfo(Version Version, string Url);

    /// <summary>
    /// Asks GitHub for the latest published release. Only a plain request to GitHub's public API is made:
    /// nothing about the user, their prompts or their settings is sent.
    /// </summary>
    static class UpdateChecker
    {
        public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

        /// <returns>The newer release, or null if there is none or the check couldn't run.</returns>
        public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct)
        {
            if (!Connectivity.IsOnline) return null;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                using var req = new HttpRequestMessage(HttpMethod.Get, AppInfo.LatestReleaseApi);
                req.Headers.UserAgent.ParseAdd($"Kenma/{AppInfo.VersionText}"); // GitHub's API requires a User-Agent
                req.Headers.Accept.ParseAdd("application/vnd.github+json");
                using var res = await HttpJson.Client.SendAsync(req, timeout.Token);
                if (!res.IsSuccessStatusCode) { Log.Warn($"Update check: GitHub returned HTTP {(int)res.StatusCode}"); return null; }
                var node = JsonNode.Parse(await res.Content.ReadAsStringAsync(timeout.Token));
                return Newer(node?["tag_name"]?.GetValue<string>(), node?["html_url"]?.GetValue<string>(), AppInfo.Version);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { Log.Warn("Update check timed out"); }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException)
            {
                Log.Warn($"Update check failed: {ex.Message}");
            }
            return null;
        }

        /// <summary>The release described by <paramref name="tag"/> if it's newer than <paramref name="current"/>.</summary>
        internal static UpdateInfo? Newer(string? tag, string? url, Version current)
        {
            if (ParseTag(tag) is not { } latest || latest <= current) return null;
            return new UpdateInfo(latest, string.IsNullOrWhiteSpace(url) ? AppInfo.ReleasesUrl : url);
        }

        /// <summary>"v1.2.0" or "1.2" → 1.2.0. Pre-release tags such as "v2.0.0-beta" are ignored.</summary>
        internal static Version? ParseTag(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            var s = tag.Trim().TrimStart('v', 'V');
            if (s.Contains('-') || !Version.TryParse(s, out var v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }
}
