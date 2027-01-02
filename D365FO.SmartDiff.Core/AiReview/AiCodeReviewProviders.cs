using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace D365FO.SmartDiff.Core.AiReview
{
    /// <summary>
    /// Base HTTP helper for built-in AI Code Review providers with strict URL validation,
    /// sanitized error messages (never leaking API keys), and injectable <see cref="HttpMessageHandler"/> for testing.
    /// </summary>
    public abstract class HttpAiCodeReviewProviderBase : IAiCodeReviewProvider
    {
        private readonly Func<HttpMessageHandler> _handlerFactory;

        protected HttpAiCodeReviewProviderBase(Func<HttpMessageHandler> handlerFactory = null)
        {
            _handlerFactory = handlerFactory;
        }

        public abstract AiReviewProviderKind ProviderKind { get; }
        public abstract string DisplayName { get; }

        public async Task<AiReviewResult> ReviewAsync(AiReviewRequest request, AiReviewConfiguration config, CancellationToken cancellationToken)
        {
            var sw = Stopwatch.StartNew();
            if (request == null || config == null || !config.IsConfigured())
            {
                return new AiReviewResult
                {
                    Success = false,
                    ProviderDisplayName = DisplayName,
                    ErrorMessage = D365Localization.Get("AiReviewNotConfigured")
                };
            }

            string endpoint = BuildRequestUrl(config);
            if (!TryValidateEndpointUrl(endpoint, out Uri requestUri, out string urlError))
            {
                return new AiReviewResult
                {
                    Success = false,
                    ProviderDisplayName = DisplayName,
                    ModelName = config.GetEffectiveModelLabel(),
                    ErrorMessage = urlError
                };
            }

            string systemPrompt = AiReviewPromptBuilder.BuildSystemPrompt(config, request.ResponseLanguage);
            string userPrompt = AiReviewPromptBuilder.BuildUserPrompt(request, config.MaxDiffChars, out bool wasTruncated);
            string jsonBody = BuildJsonPayload(config, systemPrompt, userPrompt);

            int timeoutSec = Math.Max(15, Math.Min(300, config.TimeoutSeconds));
            using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

                HttpMessageHandler customHandler = _handlerFactory != null ? _handlerFactory() : null;
                using (var client = customHandler != null ? new HttpClient(customHandler, disposeHandler: true) : new HttpClient())
                {
                    client.Timeout = Timeout.InfiniteTimeSpan;
                    using (var httpReq = new HttpRequestMessage(HttpMethod.Post, requestUri))
                    {
                        httpReq.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                        ApplyHeaders(httpReq, config);

                        try
                        {
                            using (var httpResp = await client.SendAsync(httpReq, timeoutCts.Token).ConfigureAwait(false))
                            {
                                string respBody = await httpResp.Content.ReadAsStringAsync().ConfigureAwait(false);
                                if (!httpResp.IsSuccessStatusCode)
                                {
                                    string snippet = ExtractSafeErrorMessage(respBody, (int)httpResp.StatusCode, httpResp.ReasonPhrase);
                                    return new AiReviewResult
                                    {
                                        Success = false,
                                        ProviderDisplayName = DisplayName,
                                        ModelName = config.GetEffectiveModelLabel(),
                                        ErrorMessage = snippet,
                                        ElapsedMilliseconds = sw.ElapsedMilliseconds
                                    };
                                }

                                string contentText = ExtractResponseText(respBody);
                                var parsed = AiReviewPromptBuilder.ParseModelResponse(contentText, DisplayName, config.GetEffectiveModelLabel(), wasTruncated);
                                parsed.ElapsedMilliseconds = sw.ElapsedMilliseconds;
                                return parsed;
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            if (cancellationToken.IsCancellationRequested)
                            {
                                throw;
                            }

                            return new AiReviewResult
                            {
                                Success = false,
                                ProviderDisplayName = DisplayName,
                                ModelName = config.GetEffectiveModelLabel(),
                                ErrorMessage = D365Localization.Format("AiReviewTimeoutFormat", timeoutSec),
                                ElapsedMilliseconds = sw.ElapsedMilliseconds
                            };
                        }
                        catch (Exception ex)
                        {
                            return new AiReviewResult
                            {
                                Success = false,
                                ProviderDisplayName = DisplayName,
                                ModelName = config.GetEffectiveModelLabel(),
                                ErrorMessage = SanitizeError(ex.Message, config.ApiKey),
                                ElapsedMilliseconds = sw.ElapsedMilliseconds
                            };
                        }
                    }
                }
            }
        }

        protected abstract string BuildRequestUrl(AiReviewConfiguration config);
        protected abstract void ApplyHeaders(HttpRequestMessage request, AiReviewConfiguration config);
        protected abstract string BuildJsonPayload(AiReviewConfiguration config, string systemPrompt, string userPrompt);
        protected abstract string ExtractResponseText(string responseBody);

        protected static string FormatTemperature(double temperature)
        {
            double clamped = Math.Max(0.0, Math.Min(2.0, temperature));
            return clamped.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static bool TryValidateEndpointUrl(string url, out Uri uri, out string error)
        {
            uri = null;
            error = null;
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri))
            {
                error = D365Localization.Get("AiReviewInvalidEndpoint");
                return false;
            }

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
            {
                error = D365Localization.Get("AiReviewInvalidEndpoint");
                return false;
            }

            return true;
        }

        private static string ExtractSafeErrorMessage(string responseBody, int statusCode, string reasonPhrase)
        {
            try
            {
                var root = MinimalJson.Parse(responseBody) as Dictionary<string, object>;
                if (root != null)
                {
                    var errObj = MinimalJson.GetObject(root, "error");
                    if (errObj != null)
                    {
                        string msg = MinimalJson.GetString(errObj, "message");
                        if (!string.IsNullOrWhiteSpace(msg))
                        {
                            return string.Format(CultureInfo.InvariantCulture, "HTTP {0}: {1}", statusCode, msg);
                        }
                    }

                    string directError = MinimalJson.GetString(root, "error");
                    if (!string.IsNullOrWhiteSpace(directError))
                    {
                        return string.Format(CultureInfo.InvariantCulture, "HTTP {0}: {1}", statusCode, directError);
                    }
                }
            }
            catch
            {
            }

            return string.Format(CultureInfo.InvariantCulture, "HTTP {0} {1}", statusCode, reasonPhrase ?? string.Empty).Trim();
        }

        private static string SanitizeError(string message, string apiKey)
        {
            if (string.IsNullOrEmpty(message))
            {
                return "Unknown AI provider error.";
            }

            if (!string.IsNullOrEmpty(apiKey) && message.IndexOf(apiKey, StringComparison.Ordinal) >= 0)
            {
                return message.Replace(apiKey, "***");
            }

            return message;
        }
    }

    /// <summary>
    /// OpenAI and OpenAI-compatible gateways (OpenAI, GitHub Models, DeepSeek, Groq, vLLM, LiteLLM, etc.).
    /// </summary>
    public sealed class OpenAiCompatibleAiReviewProvider : HttpAiCodeReviewProviderBase
    {
        public OpenAiCompatibleAiReviewProvider(Func<HttpMessageHandler> handlerFactory = null) : base(handlerFactory) { }

        public override AiReviewProviderKind ProviderKind { get { return AiReviewProviderKind.OpenAiCompatible; } }
        public override string DisplayName { get { return "OpenAI Compatible"; } }

        protected override string BuildRequestUrl(AiReviewConfiguration config)
        {
            string baseUrl = config.GetEffectiveEndpointUrl().TrimEnd('/');
            if (baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                return baseUrl;
            }
            return baseUrl + "/chat/completions";
        }

        protected override void ApplyHeaders(HttpRequestMessage request, AiReviewConfiguration config)
        {
            if (!string.IsNullOrWhiteSpace(config.ApiKey))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey.Trim());
            }
        }

        protected override string BuildJsonPayload(AiReviewConfiguration config, string systemPrompt, string userPrompt)
        {
            var sb = new StringBuilder();
            sb.Append("{\"model\":").Append(MinimalJson.EscapeString(config.ModelName.Trim()))
              .Append(",\"temperature\":").Append(FormatTemperature(config.Temperature))
              .Append(",\"messages\":[")
              .Append("{\"role\":\"system\",\"content\":").Append(MinimalJson.EscapeString(systemPrompt)).Append("},")
              .Append("{\"role\":\"user\",\"content\":").Append(MinimalJson.EscapeString(userPrompt)).Append("}")
              .Append("]}");
            return sb.ToString();
        }

        protected override string ExtractResponseText(string responseBody)
        {
            var root = MinimalJson.Parse(responseBody) as Dictionary<string, object>;
            var choices = MinimalJson.GetList(root, "choices");
            if (choices != null && choices.Count > 0)
            {
                var first = choices[0] as Dictionary<string, object>;
                var msg = MinimalJson.GetObject(first, "message");
                return MinimalJson.GetString(msg, "content");
            }
            return string.Empty;
        }
    }

    /// <summary>
    /// Azure OpenAI Service provider using deployment endpoint + api-key header.
    /// </summary>
    public sealed class AzureOpenAiAiReviewProvider : HttpAiCodeReviewProviderBase
    {
        public AzureOpenAiAiReviewProvider(Func<HttpMessageHandler> handlerFactory = null) : base(handlerFactory) { }

        public override AiReviewProviderKind ProviderKind { get { return AiReviewProviderKind.AzureOpenAi; } }
        public override string DisplayName { get { return "Azure OpenAI"; } }

        protected override string BuildRequestUrl(AiReviewConfiguration config)
        {
            string baseUrl = (config.EndpointUrl ?? string.Empty).Trim().TrimEnd('/');
            if (baseUrl.IndexOf("/chat/completions", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return baseUrl;
            }

            string deployment = Uri.EscapeDataString((config.AzureDeploymentName ?? string.Empty).Trim());
            string apiVersion = string.IsNullOrWhiteSpace(config.AzureApiVersion) ? "2024-10-21" : config.AzureApiVersion.Trim();
            return string.Format(CultureInfo.InvariantCulture,
                "{0}/openai/deployments/{1}/chat/completions?api-version={2}",
                baseUrl, deployment, Uri.EscapeDataString(apiVersion));
        }

        protected override void ApplyHeaders(HttpRequestMessage request, AiReviewConfiguration config)
        {
            if (!string.IsNullOrWhiteSpace(config.ApiKey))
            {
                request.Headers.TryAddWithoutValidation("api-key", config.ApiKey.Trim());
            }
        }

        protected override string BuildJsonPayload(AiReviewConfiguration config, string systemPrompt, string userPrompt)
        {
            var sb = new StringBuilder();
            sb.Append("{\"temperature\":").Append(FormatTemperature(config.Temperature))
              .Append(",\"messages\":[")
              .Append("{\"role\":\"system\",\"content\":").Append(MinimalJson.EscapeString(systemPrompt)).Append("},")
              .Append("{\"role\":\"user\",\"content\":").Append(MinimalJson.EscapeString(userPrompt)).Append("}")
              .Append("]}");
            return sb.ToString();
        }

        protected override string ExtractResponseText(string responseBody)
        {
            var root = MinimalJson.Parse(responseBody) as Dictionary<string, object>;
            var choices = MinimalJson.GetList(root, "choices");
            if (choices != null && choices.Count > 0)
            {
                var first = choices[0] as Dictionary<string, object>;
                var msg = MinimalJson.GetObject(first, "message");
                return MinimalJson.GetString(msg, "content");
            }
            return string.Empty;
        }
    }

    /// <summary>
    /// Anthropic Messages API provider (Claude models).
    /// </summary>
    public sealed class AnthropicAiReviewProvider : HttpAiCodeReviewProviderBase
    {
        public AnthropicAiReviewProvider(Func<HttpMessageHandler> handlerFactory = null) : base(handlerFactory) { }

        public override AiReviewProviderKind ProviderKind { get { return AiReviewProviderKind.Anthropic; } }
        public override string DisplayName { get { return "Anthropic Claude"; } }

        protected override string BuildRequestUrl(AiReviewConfiguration config)
        {
            string baseUrl = config.GetEffectiveEndpointUrl().TrimEnd('/');
            if (baseUrl.EndsWith("/messages", StringComparison.OrdinalIgnoreCase))
            {
                return baseUrl;
            }
            if (baseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            {
                return baseUrl + "/messages";
            }
            return baseUrl + "/v1/messages";
        }

        protected override void ApplyHeaders(HttpRequestMessage request, AiReviewConfiguration config)
        {
            if (!string.IsNullOrWhiteSpace(config.ApiKey))
            {
                request.Headers.TryAddWithoutValidation("x-api-key", config.ApiKey.Trim());
            }
            request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        }

        protected override string BuildJsonPayload(AiReviewConfiguration config, string systemPrompt, string userPrompt)
        {
            var sb = new StringBuilder();
            sb.Append("{\"model\":").Append(MinimalJson.EscapeString(config.ModelName.Trim()))
              .Append(",\"max_tokens\":4096")
              .Append(",\"temperature\":").Append(FormatTemperature(config.Temperature))
              .Append(",\"system\":").Append(MinimalJson.EscapeString(systemPrompt))
              .Append(",\"messages\":[{\"role\":\"user\",\"content\":").Append(MinimalJson.EscapeString(userPrompt)).Append("}]")
              .Append("}");
            return sb.ToString();
        }

        protected override string ExtractResponseText(string responseBody)
        {
            var root = MinimalJson.Parse(responseBody) as Dictionary<string, object>;
            var contentBlocks = MinimalJson.GetList(root, "content");
            if (contentBlocks == null || contentBlocks.Count == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            foreach (var blockObj in contentBlocks)
            {
                var block = blockObj as Dictionary<string, object>;
                if (block == null) continue;
                string text = MinimalJson.GetString(block, "text");
                if (!string.IsNullOrEmpty(text))
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append(text);
                }
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Local Ollama provider (default http://localhost:11434/api/chat, no API key required).
    /// </summary>
    public sealed class OllamaAiReviewProvider : HttpAiCodeReviewProviderBase
    {
        public OllamaAiReviewProvider(Func<HttpMessageHandler> handlerFactory = null) : base(handlerFactory) { }

        public override AiReviewProviderKind ProviderKind { get { return AiReviewProviderKind.Ollama; } }
        public override string DisplayName { get { return "Ollama (Local)"; } }

        protected override string BuildRequestUrl(AiReviewConfiguration config)
        {
            string baseUrl = config.GetEffectiveEndpointUrl().TrimEnd('/');
            if (baseUrl.EndsWith("/api/chat", StringComparison.OrdinalIgnoreCase))
            {
                return baseUrl;
            }
            return baseUrl + "/api/chat";
        }

        protected override void ApplyHeaders(HttpRequestMessage request, AiReviewConfiguration config)
        {
            if (!string.IsNullOrWhiteSpace(config.ApiKey))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey.Trim());
            }
        }

        protected override string BuildJsonPayload(AiReviewConfiguration config, string systemPrompt, string userPrompt)
        {
            var sb = new StringBuilder();
            sb.Append("{\"model\":").Append(MinimalJson.EscapeString(config.ModelName.Trim()))
              .Append(",\"stream\":false")
              .Append(",\"options\":{\"temperature\":").Append(FormatTemperature(config.Temperature)).Append("}")
              .Append(",\"messages\":[")
              .Append("{\"role\":\"system\",\"content\":").Append(MinimalJson.EscapeString(systemPrompt)).Append("},")
              .Append("{\"role\":\"user\",\"content\":").Append(MinimalJson.EscapeString(userPrompt)).Append("}")
              .Append("]}");
            return sb.ToString();
        }

        protected override string ExtractResponseText(string responseBody)
        {
            var root = MinimalJson.Parse(responseBody) as Dictionary<string, object>;
            var msg = MinimalJson.GetObject(root, "message");
            if (msg != null)
            {
                return MinimalJson.GetString(msg, "content");
            }
            return MinimalJson.GetString(root, "response");
        }
    }
}
