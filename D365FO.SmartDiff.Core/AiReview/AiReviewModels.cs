using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace D365FO.SmartDiff.Core.AiReview
{
    public enum AiReviewProviderKind
    {
        None = 0,
        OpenAiCompatible = 1,
        AzureOpenAi = 2,
        Anthropic = 3,
        Ollama = 4
    }

    public enum AiReviewFindingSeverity
    {
        Info = 0,
        Suggestion = 1,
        Warning = 2,
        Critical = 3
    }

    /// <summary>
    /// Runtime configuration snapshot passed to an <see cref="IAiCodeReviewProvider"/>.
    /// AI Code Review is strictly opt-in (default <see cref="Enabled"/> = false) and never performs
    /// any outbound network call unless explicitly configured and triggered by the user.
    /// </summary>
    public sealed class AiReviewConfiguration
    {
        public bool Enabled { get; set; } = false;
        public AiReviewProviderKind Provider { get; set; } = AiReviewProviderKind.None;
        public string EndpointUrl { get; set; } = string.Empty;
        public string ModelName { get; set; } = string.Empty;
        public string AzureDeploymentName { get; set; } = string.Empty;
        public string AzureApiVersion { get; set; } = "2024-10-21";
        public string ApiKey { get; set; } = string.Empty;
        public string CustomSystemPrompt { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; } = 90;
        public int MaxDiffChars { get; set; } = 48000;
        public double Temperature { get; set; } = 0.2;

        /// <summary>
        /// Returns true when AI review is explicitly enabled and all required fields for the selected provider are populated.
        /// </summary>
        public bool IsConfigured()
        {
            if (!Enabled || Provider == AiReviewProviderKind.None)
            {
                return false;
            }

            switch (Provider)
            {
                case AiReviewProviderKind.OpenAiCompatible:
                    return !string.IsNullOrWhiteSpace(GetEffectiveEndpointUrl()) &&
                           !string.IsNullOrWhiteSpace(ModelName) &&
                           !string.IsNullOrWhiteSpace(ApiKey);

                case AiReviewProviderKind.AzureOpenAi:
                    return !string.IsNullOrWhiteSpace(EndpointUrl) &&
                           !string.IsNullOrWhiteSpace(AzureDeploymentName) &&
                           !string.IsNullOrWhiteSpace(ApiKey);

                case AiReviewProviderKind.Anthropic:
                    return !string.IsNullOrWhiteSpace(GetEffectiveEndpointUrl()) &&
                           !string.IsNullOrWhiteSpace(ModelName) &&
                           !string.IsNullOrWhiteSpace(ApiKey);

                case AiReviewProviderKind.Ollama:
                    return !string.IsNullOrWhiteSpace(GetEffectiveEndpointUrl()) &&
                           !string.IsNullOrWhiteSpace(ModelName);

                default:
                    return false;
            }
        }

        public string GetEffectiveEndpointUrl()
        {
            string trimmed = (EndpointUrl ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(trimmed))
            {
                return trimmed;
            }

            switch (Provider)
            {
                case AiReviewProviderKind.OpenAiCompatible:
                    return "https://api.openai.com/v1";
                case AiReviewProviderKind.Anthropic:
                    return "https://api.anthropic.com";
                case AiReviewProviderKind.Ollama:
                    return "http://localhost:11434";
                default:
                    return string.Empty;
            }
        }

        public string GetEffectiveModelLabel()
        {
            if (Provider == AiReviewProviderKind.AzureOpenAi)
            {
                return !string.IsNullOrWhiteSpace(AzureDeploymentName) ? AzureDeploymentName.Trim() : (ModelName ?? string.Empty).Trim();
            }

            return (ModelName ?? string.Empty).Trim();
        }
    }

    public sealed class AiReviewRequest
    {
        public string SessionTitle { get; set; }
        public List<D365ReviewFileModel> Files { get; set; } = new List<D365ReviewFileModel>();
        public D365UiLanguage ResponseLanguage { get; set; } = D365Localization.CurrentLanguage;
        public bool IsSingleFileReview { get; set; }
    }

    public sealed class AiReviewFinding
    {
        public AiReviewFindingSeverity Severity { get; set; } = AiReviewFindingSeverity.Info;
        public string Category { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public string Suggestion { get; set; } = string.Empty;
    }

    public sealed class AiReviewResult
    {
        public bool Success { get; set; }
        public string ProviderDisplayName { get; set; } = string.Empty;
        public string ModelName { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public List<AiReviewFinding> Findings { get; set; } = new List<AiReviewFinding>();
        public string RawMarkdown { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
        public long ElapsedMilliseconds { get; set; }
        public bool PromptWasTruncated { get; set; }
    }

    /// <summary>
    /// Extensible provider contract for D365 F&amp;O AI Code Review backends.
    /// Built-in implementations cover OpenAI-compatible APIs, Azure OpenAI, Anthropic Claude, and local Ollama.
    /// Custom enterprise providers can be registered via <see cref="AiCodeReviewService.RegisterProvider"/>.
    /// </summary>
    public interface IAiCodeReviewProvider
    {
        AiReviewProviderKind ProviderKind { get; }
        string DisplayName { get; }
        Task<AiReviewResult> ReviewAsync(AiReviewRequest request, AiReviewConfiguration config, CancellationToken cancellationToken);
    }
}
