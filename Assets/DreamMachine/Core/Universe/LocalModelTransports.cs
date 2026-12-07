using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using DreamMachine.Libraries;
using DreamMachine.Util;

namespace DreamMachine.Universe
{
    /// <summary>
    /// Concrete local HTTP client for Library I expression transport (Ollama / llama.cpp compatible)
    /// with strict localhost timeout and safe automatic offline fallback.
    /// External model outputs remain tagged LearnerVerified = false.
    /// </summary>
    public sealed class LocalHttpExpressionTransport : ILocalExpressionTransport
    {
        public string EndpointUrl { get; }
        public string ProbeUrl { get; }
        public string ModelVersion { get; }
        public int TimeoutMs { get; }
        public bool IsAvailable { get; private set; }
        public string LastError { get; private set; } = "";

        public LocalHttpExpressionTransport(
            string endpointUrl = "http://127.0.0.1:11434/api/generate",
            string modelVersion = "llama3.2:latest",
            int timeoutMs = 1200)
        {
            EndpointUrl = string.IsNullOrWhiteSpace(endpointUrl) ? "http://127.0.0.1:11434/api/generate" : endpointUrl;
            ModelVersion = string.IsNullOrWhiteSpace(modelVersion) ? "local-llm" : modelVersion;
            TimeoutMs = Math.Clamp(timeoutMs, 150, 10000);
            var uri = new Uri(EndpointUrl);
            ProbeUrl = $"{uri.Scheme}://{uri.Authority}/api/tags";
        }

        public bool ProbeAvailability()
        {
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(Math.Min(600, TimeoutMs)) })
                {
                    using (HttpResponseMessage resp = client.GetAsync(ProbeUrl).GetAwaiter().GetResult())
                    {
                        IsAvailable = resp.IsSuccessStatusCode;
                        LastError = IsAvailable ? "" : "HTTP " + (int)resp.StatusCode;
                        return IsAvailable;
                    }
                }
            }
            catch (Exception ex)
            {
                IsAvailable = false;
                LastError = ex.GetBaseException().Message;
                return false;
            }
        }

        public bool TrySuggestExpression(string query, string topic, out string suggestion, out float priorProbability)
        {
            suggestion = null;
            priorProbability = 0.5f;
            if (!ProbeAvailability()) return false;

            try
            {
                string prompt = $"Domain topic: {topic}. Query: {query}. Give a concise grounded summary.";
                string body = MiniJson.Stringify(new Dictionary<string, object>
                {
                    { "model", ModelVersion },
                    { "prompt", prompt },
                    { "stream", false }
                });
                using (var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(TimeoutMs) })
                using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
                using (HttpResponseMessage resp = client.PostAsync(EndpointUrl, content).GetAwaiter().GetResult())
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        IsAvailable = false;
                        LastError = "HTTP " + (int)resp.StatusCode;
                        return false;
                    }
                    string raw = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    Dictionary<string, object> parsed = MiniJson.AsObject(MiniJson.Parse(raw));
                    suggestion = parsed.TryGetValue("response", out object r) ? MiniJson.AsString(r) : "";
                    priorProbability = 0.55f;
                    return !string.IsNullOrWhiteSpace(suggestion);
                }
            }
            catch (Exception ex)
            {
                IsAvailable = false;
                LastError = ex.GetBaseException().Message;
                return false;
            }
        }
    }

    /// <summary>
    /// Concrete local HTTP translator implementing ITextToSpecTransport for SceneDirectorSpec,
    /// falling back safely to deterministic offline translation when no local model server is active.
    /// </summary>
    public sealed class LocalHttpTextToSpecTransport : ITextToSpecTransport
    {
        public string EndpointUrl { get; }
        public string ProbeUrl { get; }
        public string ModelName { get; }
        public int TimeoutMs { get; }
        public bool IsAvailable { get; private set; }
        public string LastError { get; private set; } = "";

        public LocalHttpTextToSpecTransport(
            string endpointUrl = "http://127.0.0.1:11434/api/generate",
            string modelName = "llama3.2:latest",
            int timeoutMs = 1500)
        {
            EndpointUrl = string.IsNullOrWhiteSpace(endpointUrl) ? "http://127.0.0.1:11434/api/generate" : endpointUrl;
            ModelName = string.IsNullOrWhiteSpace(modelName) ? "local-llm" : modelName;
            TimeoutMs = Math.Clamp(timeoutMs, 150, 15000);
            var uri = new Uri(EndpointUrl);
            ProbeUrl = $"{uri.Scheme}://{uri.Authority}/api/tags";
        }

        public bool ProbeAvailability()
        {
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(Math.Min(600, TimeoutMs)) })
                using (HttpResponseMessage resp = client.GetAsync(ProbeUrl).GetAwaiter().GetResult())
                {
                    IsAvailable = resp.IsSuccessStatusCode;
                    LastError = IsAvailable ? "" : "HTTP " + (int)resp.StatusCode;
                    return IsAvailable;
                }
            }
            catch (Exception ex)
            {
                IsAvailable = false;
                LastError = ex.GetBaseException().Message;
                return false;
            }
        }

        public bool TryTranslateToJsonSpec(string naturalLanguagePrompt, out string specJson)
        {
            specJson = null;
            if (!ProbeAvailability()) return false;

            try
            {
                string prompt = "Return valid SceneDirectorSpec JSON only for: " + (naturalLanguagePrompt ?? "");
                string body = MiniJson.Stringify(new Dictionary<string, object>
                {
                    { "model", ModelName },
                    { "prompt", prompt },
                    { "format", "json" },
                    { "stream", false }
                });
                using (var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(TimeoutMs) })
                using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
                using (HttpResponseMessage resp = client.PostAsync(EndpointUrl, content).GetAwaiter().GetResult())
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        IsAvailable = false;
                        LastError = "HTTP " + (int)resp.StatusCode;
                        return false;
                    }
                    string raw = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    Dictionary<string, object> parsed = MiniJson.AsObject(MiniJson.Parse(raw));
                    specJson = parsed.TryGetValue("response", out object r) ? MiniJson.AsString(r) : "";
                    return !string.IsNullOrWhiteSpace(specJson);
                }
            }
            catch (Exception ex)
            {
                IsAvailable = false;
                LastError = ex.GetBaseException().Message;
                return false;
            }
        }
    }
}
