using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Kenma
{
    /// <summary>The app's version and the project links shown in Settings and update notices.</summary>
    static class AppInfo
    {
        public const string RepoUrl = "https://github.com/GhayyurAbbas/Kenma";
        public const string ReleasesUrl = RepoUrl + "/releases";
        public const string BugReportUrl = RepoUrl + "/issues/new?template=bug_report.yml";
        public const string LicenseUrl = RepoUrl + "/blob/main/LICENSE";
        public const string LatestReleaseApi = "https://api.github.com/repos/GhayyurAbbas/Kenma/releases/latest";

        /// <summary>Major.minor.patch of this build, from the assembly version set at build time.</summary>
        public static readonly Version Version = Normalize(Assembly.GetExecutingAssembly().GetName().Version);

        public static string VersionText => Version.ToString(3);

        static Version Normalize(Version? v) => v == null ? new Version(0, 0, 0) : new Version(v.Major, v.Minor, Math.Max(0, v.Build));

        /// <summary>Version, Windows build and the engine in use, for bug reports. Never includes prompts or keys.</summary>
        public static string Diagnostics(string engine) =>
            $"Kenma {VersionText}\n" +
            $"Windows {Environment.OSVersion.Version} ({RuntimeInformation.OSArchitecture})\n" +
            $".NET {Environment.Version}\n" +
            $"Engine: {engine}";

        public static void Open(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error("Couldn't open link", ex); }
        }
    }
}
