using System;
using System.Collections.Generic;
using System.Linq;

namespace Hush
{
    /// Where well-known keys are made, and how they start.
    static class Known
    {
        public sealed class Service
        {
            public string Page;
            public string[] Starts;
        }

        static Service At(string page, params string[] starts) { return new Service { Page = page, Starts = starts }; }

        static readonly Dictionary<string, Service> services = new Dictionary<string, Service>(StringComparer.OrdinalIgnoreCase)
        {
            { "ANTHROPIC_API_KEY", At("https://platform.claude.com/settings/keys", "sk-ant-") },
            { "OPENAI_API_KEY", At("https://platform.openai.com/api-keys", "sk-") },
            { "OPENROUTER_API_KEY", At("https://openrouter.ai/keys", "sk-or-") },
            { "GEMINI_API_KEY", At("https://aistudio.google.com/apikey") },
            { "GROQ_API_KEY", At("https://console.groq.com/keys", "gsk_") },
            { "HF_TOKEN", At("https://huggingface.co/settings/tokens", "hf_") },
            { "REPLICATE_API_TOKEN", At("https://replicate.com/account/api-tokens", "r8_") },
            { "STRIPE_SECRET_KEY", At("https://dashboard.stripe.com/apikeys", "sk_", "rk_") },
            { "STRIPE_WEBHOOK_SECRET", At("https://dashboard.stripe.com/webhooks", "whsec_") },
            { "GITHUB_TOKEN", At("https://github.com/settings/tokens", "ghp_", "github_pat_", "gho_", "ghs_", "ghu_") },
            { "RESEND_API_KEY", At("https://resend.com/api-keys", "re_") },
            { "SENDGRID_API_KEY", At("https://app.sendgrid.com/settings/api_keys", "SG.") },
            { "VERCEL_TOKEN", At("https://vercel.com/account/settings/tokens") },
            { "CLOUDFLARE_API_TOKEN", At("https://dash.cloudflare.com/profile/api-tokens") },
        };

        public static Service Find(string name)
        {
            Service service;
            return services.TryGetValue(name, out service) ? service : null;
        }

        /// False once a value can no longer turn into one of this service's keys.
        public static bool Fits(Service service, string value)
        {
            return service == null || service.Starts.Length == 0
                || service.Starts.Any(s => value.StartsWith(s, StringComparison.Ordinal) || s.StartsWith(value, StringComparison.Ordinal));
        }
    }
}
