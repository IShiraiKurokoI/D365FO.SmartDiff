using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace D365FO.SmartDiff.Core.AiReview
{
    /// <summary>
    /// Facade &amp; registry coordinating <see cref="IAiCodeReviewProvider"/> implementations.
    /// Guarantees zero outbound traffic unless AI review is explicitly enabled and properly configured.
    /// </summary>
    public sealed class AiCodeReviewService
    {
        private readonly ConcurrentDictionary<AiReviewProviderKind, IAiCodeReviewProvider> _providers =
            new ConcurrentDictionary<AiReviewProviderKind, IAiCodeReviewProvider>();

        public static readonly AiCodeReviewService Default = new AiCodeReviewService();

        public AiCodeReviewService(Func<System.Net.Http.HttpMessageHandler> handlerFactory = null)
        {
            RegisterProvider(new OpenAiCompatibleAiReviewProvider(handlerFactory));
            RegisterProvider(new AzureOpenAiAiReviewProvider(handlerFactory));
            RegisterProvider(new AnthropicAiReviewProvider(handlerFactory));
            RegisterProvider(new OllamaAiReviewProvider(handlerFactory));
        }

        public void RegisterProvider(IAiCodeReviewProvider provider)
        {
            if (provider == null)
            {
                throw new ArgumentNullException(nameof(provider));
            }

            _providers[provider.ProviderKind] = provider;
        }

        public IAiCodeReviewProvider GetProvider(AiReviewProviderKind kind)
        {
            IAiCodeReviewProvider provider;
            return _providers.TryGetValue(kind, out provider) ? provider : null;
        }

        public Task<AiReviewResult> ReviewAsync(AiReviewRequest request, AiReviewConfiguration config, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (config == null || !config.Enabled)
            {
                return Task.FromResult(new AiReviewResult
                {
                    Success = false,
                    ErrorMessage = D365Localization.Get("AiReviewDisabled")
                });
            }

            if (!config.IsConfigured())
            {
                return Task.FromResult(new AiReviewResult
                {
                    Success = false,
                    ErrorMessage = D365Localization.Get("AiReviewNotConfigured")
                });
            }

            IAiCodeReviewProvider provider = GetProvider(config.Provider);
            if (provider == null)
            {
                return Task.FromResult(new AiReviewResult
                {
                    Success = false,
                    ErrorMessage = D365Localization.Get("AiReviewNotConfigured")
                });
            }

            return provider.ReviewAsync(request, config, cancellationToken);
        }
    }
}
