using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kenma.Engines;
using Xunit;

namespace Kenma.Tests
{
    /// <summary>A local server that answers every POST with a fixed server-sent event stream (or an error status).</summary>
    sealed class SseServer : IDisposable
    {
        readonly HttpListener _listener = new();
        readonly string _events;
        readonly int _status;
        public readonly List<(string Path, string Body)> Requests = new();
        public string BaseUrl { get; }

        public SseServer(string events, int status = 200)
        {
            _events = events;
            _status = status;
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            BaseUrl = $"http://localhost:{port}/v1";
            _listener.Prefixes.Add($"http://localhost:{port}/");
            _listener.Start();
            _ = Task.Run(Loop);
        }

        async Task Loop()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); } catch { return; }
                using (var r = new StreamReader(ctx.Request.InputStream))
                {
                    var body = await r.ReadToEndAsync();
                    lock (Requests) Requests.Add((ctx.Request.Url!.PathAndQuery, body));
                }
                ctx.Response.StatusCode = _status;
                ctx.Response.ContentType = _status == 200 ? "text/event-stream" : "application/json";
                var bytes = Encoding.UTF8.GetBytes(_status == 200 ? _events : "{\"error\":{\"message\":\"bad key\"}}");
                await ctx.Response.OutputStream.WriteAsync(bytes);
                ctx.Response.Close();
            }
        }

        public void Dispose() { _listener.Stop(); _listener.Close(); }
    }

    public class StreamingEngineTests
    {
        static string Sse(params string[] data) => string.Concat(data.Select(d => $"data: {d}\n\n"));

        [Fact]
        public async Task OpenAI_compatible_streams_deltas_and_returns_full_text()
        {
            using var server = new SseServer(
                ": keep-alive comment\n\n" +
                Sse("{\"choices\":[{\"delta\":{\"role\":\"assistant\"}}]}",
                    "{\"choices\":[{\"delta\":{\"content\":\"Hel\"}}]}",
                    "{\"choices\":[{\"delta\":{\"content\":\"lo!\"}}]}",
                    "[DONE]"));
            var engine = new OpenAiCompatibleEngine("openai", "OpenAI API", server.BaseUrl, "sk-test", "gpt-x", local: false);
            var partials = new List<string>();

            var text = await engine.EnhanceStreamingAsync("my prompt", partials.Add, CancellationToken.None);

            Assert.Equal("Hello!", text);
            Assert.Equal(new[] { "Hel", "Hello!" }, partials);
            Assert.Contains("\"stream\":true", server.Requests.Single().Body);
            Assert.EndsWith("/chat/completions", server.Requests.Single().Path);
        }

        [Fact]
        public async Task Anthropic_streams_text_deltas_only()
        {
            using var server = new SseServer(
                "event: message_start\n" + Sse("{\"type\":\"message_start\",\"message\":{}}") +
                "event: content_block_start\n" + Sse("{\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"text\",\"text\":\"\"}}") +
                "event: content_block_delta\n" + Sse("{\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"Task: \"}}") +
                "event: ping\n" + Sse("{\"type\":\"ping\"}") +
                "event: content_block_delta\n" + Sse("{\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"rewrite it\"}}") +
                "event: message_stop\n" + Sse("{\"type\":\"message_stop\"}"));
            var engine = new AnthropicEngine("key", "claude-test", server.BaseUrl);
            var partials = new List<string>();

            var text = await engine.EnhanceStreamingAsync("p", partials.Add, CancellationToken.None);

            Assert.Equal("Task: rewrite it", text);
            Assert.Equal(new[] { "Task: ", "Task: rewrite it" }, partials);
            Assert.Contains("\"stream\":true", server.Requests.Single().Body);
        }

        [Fact]
        public async Task Anthropic_error_event_mid_stream_becomes_a_friendly_error()
        {
            using var server = new SseServer(
                Sse("{\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":\"Par\"}}",
                    "{\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"Overloaded\"}}"));
            var engine = new AnthropicEngine("key", "claude-test", server.BaseUrl);
            var ex = await Assert.ThrowsAsync<EnhanceException>(() => engine.EnhanceStreamingAsync("p", _ => { }, CancellationToken.None));
            Assert.Contains("Overloaded", ex.Message);
        }

        [Fact]
        public async Task Gemini_uses_the_streaming_endpoint_and_joins_chunks()
        {
            using var server = new SseServer(Sse(
                "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"One \"}]}}]}",
                "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"two\"}]}}]}"));
            var engine = new GeminiEngine("key", "models/gemini-test", server.BaseUrl);

            var text = await engine.EnhanceStreamingAsync("p", _ => { }, CancellationToken.None);

            Assert.Equal("One two", text);
            Assert.Contains("/models/gemini-test:streamGenerateContent?alt=sse", server.Requests.Single().Path);
        }

        [Fact]
        public async Task Stream_with_error_status_maps_to_the_usual_message()
        {
            using var server = new SseServer("", status: 401);
            var engine = new OpenAiCompatibleEngine("openai", "OpenAI API", server.BaseUrl, "sk-wrong", "gpt-x", local: false);
            var ex = await Assert.ThrowsAsync<EnhanceException>(() => engine.EnhanceStreamingAsync("p", _ => { }, CancellationToken.None));
            Assert.Contains("rejected the API key", ex.Message);
        }

        [Fact]
        public async Task Empty_stream_is_reported_as_an_empty_response()
        {
            using var server = new SseServer(Sse("[DONE]"));
            var engine = new OpenAiCompatibleEngine("openai", "OpenAI API", server.BaseUrl, "sk", "gpt-x", local: false);
            var ex = await Assert.ThrowsAsync<EnhanceException>(() => engine.EnhanceStreamingAsync("p", _ => { }, CancellationToken.None));
            Assert.Contains("empty response", ex.Message);
        }
    }

    /// <summary>A streaming engine that sends some pieces, then either finishes or fails.</summary>
    sealed class FakeStreamingEngine : IStreamingEngine
    {
        readonly string[] _pieces;
        readonly bool _failAfter;
        public FakeStreamingEngine(string name, bool failAfter, params string[] pieces) { Name = name; _failAfter = failAfter; _pieces = pieces; }
        public string Id => Name;
        public string Name { get; }
        public string Detail => "";
        public bool IsAi => true;
        public Task<string?> CheckAsync(CancellationToken ct) => Task.FromResult<string?>(null);
        public Task<string> EnhanceAsync(string raw, CancellationToken ct) => Task.FromResult(string.Concat(_pieces));

        public Task<string> EnhanceStreamingAsync(string raw, Action<string> onText, CancellationToken ct)
        {
            var sb = new StringBuilder();
            foreach (var p in _pieces) { sb.Append(p); onText(sb.ToString()); }
            if (_failAfter) throw new EnhanceException("connection dropped");
            return Task.FromResult(sb.ToString());
        }
    }

    public class StreamingChainTests
    {
        static readonly TimeSpan Timeout1s = TimeSpan.FromSeconds(1);

        [Fact]
        public async Task Partial_text_is_cleared_when_a_streaming_engine_fails_and_the_next_takes_over()
        {
            var events = new List<(string Engine, string Text)>();
            var r = await EngineChain.RunAsync(
                new IEngine[] { new FakeStreamingEngine("A", failAfter: true, "half"), new FakeStreamingEngine("B", failAfter: false, "fu", "ll") },
                "p", Timeout1s, CancellationToken.None, (e, t) => events.Add((e.Name, t)));

            Assert.Equal("full", r.Text);
            Assert.Equal("B", r.Engine.Name);
            Assert.Equal(new[] { ("A", "half"), ("A", ""), ("B", "fu"), ("B", "full") }, events);
            Assert.Equal(new[] { "A: connection dropped" }, r.Skipped);
        }

        [Fact]
        public async Task Non_streaming_engines_work_unchanged_when_a_callback_is_given()
        {
            int calls = 0;
            var r = await EngineChain.RunAsync(new[] { FakeEngine.Ok("A", "done") }, "p", Timeout1s, CancellationToken.None, (_, _) => calls++);
            Assert.Equal("done", r.Text);
            Assert.Equal(0, calls);
        }

        [Fact]
        public async Task Without_a_callback_streaming_engines_use_the_plain_request()
        {
            var r = await EngineChain.RunAsync(new IEngine[] { new FakeStreamingEngine("A", failAfter: true, "x") }, "p", Timeout1s, CancellationToken.None);
            Assert.Equal("x", r.Text); // EnhanceAsync was used, so the streaming failure path never ran
        }
    }

    public class UpdateCheckerTests
    {
        [Theory]
        [InlineData("v1.2.0", "1.2.0")]
        [InlineData("1.2", "1.2.0")]
        [InlineData("V2.0.1", "2.0.1")]
        public void Parses_release_tags(string tag, string expected) =>
            Assert.Equal(Version.Parse(expected), UpdateChecker.ParseTag(tag));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("v2.0.0-beta")]
        [InlineData("latest")]
        public void Ignores_prereleases_and_junk(string? tag) => Assert.Null(UpdateChecker.ParseTag(tag));

        [Fact]
        public void Reports_only_newer_versions()
        {
            var current = new Version(1, 1, 0);
            Assert.Null(UpdateChecker.Newer("v1.1.0", "u", current));
            Assert.Null(UpdateChecker.Newer("v1.0.9", "u", current));
            var n = UpdateChecker.Newer("v1.2.0", "https://example.com/r", current);
            Assert.NotNull(n);
            Assert.Equal(new Version(1, 2, 0), n!.Version);
            Assert.Equal("https://example.com/r", n.Url);
        }

        [Fact]
        public void Falls_back_to_the_releases_page_without_a_url() =>
            Assert.Equal(AppInfo.ReleasesUrl, UpdateChecker.Newer("v9.0.0", null, new Version(1, 0, 0))!.Url);

        [Fact]
        public void Diagnostics_contain_version_and_engine_only()
        {
            var d = AppInfo.Diagnostics("Ollama (local)");
            Assert.Contains("Kenma " + AppInfo.VersionText, d);
            Assert.Contains("Engine: Ollama (local)", d);
            Assert.Equal(4, d.Split('\n').Length);
        }
    }
}
