using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Kenma.Engines
{
    /// <summary>Shared HTTP plumbing: one client, JSON in/out, and consistent user-facing error messages.</summary>
    static class HttpJson
    {
        // Timeouts come from the caller's CancellationToken so cancel and timeout behave the same way.
        public static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

        public static HttpRequestMessage Post(string url, JsonNode body) => new(HttpMethod.Post, url)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };

        public static HttpRequestMessage Get(string url) => new(HttpMethod.Get, url);

        public static async Task<JsonNode> SendAsync(HttpRequestMessage req, string provider, bool isLocal, CancellationToken ct)
        {
            using var res = await ConnectAsync(req, provider, isLocal, HttpCompletionOption.ResponseContentRead, ct);
            var text = await res.Content.ReadAsStringAsync(ct);
            JsonNode? node = null;
            try { node = JsonNode.Parse(text); } catch (JsonException) { }
            if (!res.IsSuccessStatusCode) throw StatusError(provider, (int)res.StatusCode, node);
            return node ?? throw new EnhanceException($"{provider} sent a response Kenma couldn't read.");
        }

        /// <summary>
        /// Sends a request whose response is a server-sent event stream and reads it as it arrives.
        /// <paramref name="extract"/> returns the new text in one event's JSON, or null if it has none.
        /// </summary>
        /// <returns>The complete text.</returns>
        public static async Task<string> StreamAsync(HttpRequestMessage req, string provider, bool isLocal,
            Func<JsonNode, string?> extract, Action<string> onText, CancellationToken ct)
        {
            using var res = await ConnectAsync(req, provider, isLocal, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!res.IsSuccessStatusCode)
            {
                JsonNode? errorNode = null;
                try { errorNode = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct)); } catch (JsonException) { }
                throw StatusError(provider, (int)res.StatusCode, errorNode);
            }

            var sb = new StringBuilder();
            try
            {
                using var stream = await res.Content.ReadAsStreamAsync(ct);
                using var reader = new System.IO.StreamReader(stream, Encoding.UTF8);
                while (await reader.ReadLineAsync(ct) is { } line)
                {
                    // SSE: only "data:" lines carry content; "event:", ids and ": comments" are skipped.
                    if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    var data = line.AsSpan(5).Trim();
                    if (data.Length == 0 || data.SequenceEqual("[DONE]")) continue;

                    JsonNode? node;
                    try { node = JsonNode.Parse(data.ToString()); }
                    catch (JsonException) { continue; }
                    if (node == null) continue;

                    if (ErrorMessage(node) is { } error) // some providers report failures inside the stream
                    {
                        Log.Warn($"{provider} reported an error mid-stream: {error}");
                        throw new EnhanceException($"{provider}: {error}");
                    }
                    if (extract(node) is { Length: > 0 } piece)
                    {
                        sb.Append(piece);
                        onText(sb.ToString());
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or System.IO.IOException)
            {
                ct.ThrowIfCancellationRequested(); // a cancelled read can surface as an I/O error; report it as the cancel it is
                Log.Warn($"{provider} stream broke: {ex.Message}");
                throw new EnhanceException($"The connection to {provider} was interrupted. Try again.");
            }
            return Required(sb.ToString(), provider);
        }

        static async Task<HttpResponseMessage> ConnectAsync(HttpRequestMessage req, string provider, bool isLocal,
            HttpCompletionOption completion, CancellationToken ct)
        {
            try { return await Client.SendAsync(req, completion, ct); }
            catch (HttpRequestException ex)
            {
                Log.Warn($"{provider} unreachable: {ex.Message}");
                throw new EnhanceException(isLocal
                    ? $"Couldn't connect to {provider}. Make sure it's running."
                    : $"Couldn't reach {provider}. Check your internet connection.");
            }
        }

        static EnhanceException StatusError(string provider, int code, JsonNode? node)
        {
            var detail = ErrorMessage(node);
            Log.Warn($"{provider} returned HTTP {code}: {detail}");
            return new EnhanceException(code switch
            {
                401 or 403 => $"{provider} rejected the API key. Check it in Settings.",
                404 => $"{provider} couldn't find that model. Pick another in Settings." + (detail != null ? $" ({detail})" : ""),
                429 => $"{provider} rate limit or quota reached. Try again shortly.",
                >= 500 => $"{provider} is having trouble right now. Try again shortly.",
                _ => detail != null ? $"{provider}: {detail}" : $"{provider} returned HTTP {code}."
            });
        }

        static string? ErrorMessage(JsonNode? node)
        {
            try
            {
                var err = node?["error"];
                if (err is JsonValue v) return v.GetValue<string>();   // Ollama: { "error": "..." }
                return err?["message"]?.GetValue<string>();           // OpenAI / Anthropic / Gemini
            }
            catch { return null; }
        }

        public static string Required(string? text, string provider)
        {
            text = text?.Trim();
            if (string.IsNullOrEmpty(text)) throw new EnhanceException($"{provider} returned an empty response. Try again.");
            return text;
        }
    }
}
