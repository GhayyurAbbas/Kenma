using System;
using System.IO;
using System.Reflection;

namespace Kenma
{
    /// <summary>
    /// Recognizes the error a framework-dependent Kenma hits when Windows updates .NET while Kenma is running:
    /// the update removes the runtime folder Kenma started from, so the next .NET file Kenma needs for the first
    /// time can't be loaded. Only a restart helps. The self-contained builds carry their own .NET and never hit it.
    /// </summary>
    static class RuntimeCheck
    {
        // Microsoft's keys for .NET's own assemblies.
        static readonly string[] FrameworkKeys = { "b03f5f7f11d50a3a", "31bf3856ad364e35", "cc7b13ffcd2ddd51", "7cec85d7bea7798e" };

        /// <summary>True if <paramref name="ex"/> (or an exception inside it) is a .NET file missing from the runtime folder.</summary>
        public static bool IsRuntimeGone(Exception? ex) =>
            IsRuntimeGone(ex, System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), File.Exists);

        internal static bool IsRuntimeGone(Exception? ex, string runtimeDirectory, Func<string, bool> fileExists)
        {
            for (int depth = 0; ex != null && depth < 10; ex = ex.InnerException ?? (ex as AggregateException)?.InnerExceptions[0], depth++)
            {
                string? fileName = ex switch
                {
                    FileNotFoundException f => f.FileName,
                    FileLoadException l => l.FileName,
                    _ => null,
                };
                if (fileName == null || !IsFrameworkAssembly(fileName, out string name)) continue;
                return !fileExists(Path.Combine(runtimeDirectory, name + ".dll"));
            }
            return false;
        }

        static bool IsFrameworkAssembly(string fileName, out string name)
        {
            name = "";
            try
            {
                var assembly = new AssemblyName(fileName);
                name = assembly.Name ?? "";
                var token = assembly.GetPublicKeyToken();
                if (name.Length == 0 || token == null || token.Length == 0) return false;
                return Array.IndexOf(FrameworkKeys, Convert.ToHexString(token).ToLowerInvariant()) >= 0;
            }
            catch (Exception e) when (e is ArgumentException or FileLoadException) { return false; }
        }
    }
}
