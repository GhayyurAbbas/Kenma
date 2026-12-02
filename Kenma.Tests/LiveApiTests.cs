using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kenma.Engines;
using Xunit;
using Xunit.Abstractions;

namespace Kenma.Tests
{
    /// <summary>
    /// Live checks against real cloud APIs. Opt-in: they run only when a key is supplied through an environment
    /// variable for that test run (e.g. KENMA_LIVE_GEMINI_KEY), and are skipped otherwise. Keys are never logged.
    /// </summary>
    public class LiveApiTests
    {
        readonly ITestOutputHelper _out;
        public LiveApiTests(ITestOutputHelper output) => _out = output;

        [Fact]
        public async Task Gemini_streams_a_real_enhancement()
        {
            var key = Environment.GetEnvironmentVariable("KENMA_LIVE_GEMINI_KEY");
            if (string.IsNullOrWhiteSpace(key)) { _out.WriteLine("Skipped: KENMA_LIVE_GEMINI_KEY not set."); return; }

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var models = await new GeminiEngine(key, "").ListModelsAsync(cts.Token);
            var model = Environment.GetEnvironmentVariable("KENMA_LIVE_GEMINI_MODEL") is { Length: > 0 } m ? m
                : models.FirstOrDefault(x => x.Contains("flash") && !x.Contains("lite") && !x.Contains("preview") && !x.Contains("image") && !x.Contains("tts"))
                  ?? models.First();
            _out.WriteLine($"{models.Count} models available; using {model}");

            var engine = new GeminiEngine(key, model);
            var partials = new List<(TimeSpan At, int Length)>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var text = await engine.EnhanceStreamingAsync("fix the login bug, users keep getting logged out",
                t => partials.Add((sw.Elapsed, t.Length)), cts.Token);

            _out.WriteLine($"{partials.Count} updates; first text after {partials[0].At.TotalSeconds:0.0} s, done after {sw.Elapsed.TotalSeconds:0.0} s, {text.Length} chars");
            _out.WriteLine(text.Length > 600 ? text[..600] + "…" : text);
            Assert.True(partials.Count > 1, "expected the reply to arrive in several pieces");
            Assert.Equal(text.Length, partials[^1].Length);
            Assert.Contains("logged out", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
