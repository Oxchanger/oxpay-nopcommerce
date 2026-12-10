using Nop.Core.Configuration;

namespace Nop.Plugin.Payments.OxPay
{
    /// <summary>
    /// Represents configuration settings for the OxPay payment plugin.
    /// </summary>
    public class OxPayPaymentSettings : ISettings
    {
        public const string DefaultApiUrl = "https://oxwallet.app";
        public const string PluginVersion = "1.0.0";
        public const string PlatformId = "nopcommerce";

        /// <summary>
        /// Gets or sets the OxPay API base URL (default: https://oxwallet.app).
        /// </summary>
        public string ApiUrl { get; set; } = DefaultApiUrl;

        /// <summary>
        /// Gets or sets the merchant secret API key sent via X-OxPay-Key.
        /// </summary>
        public string ApiKey { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the shared HMAC-SHA256 webhook verification secret.
        /// </summary>
        public string WebhookSecret { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the custody mode: "", "non_custodial", or "custodial".
        /// </summary>
        public string CustodyMode { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets an optional additional handling fee.
        /// </summary>
        public decimal AdditionalFee { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether AdditionalFee is a percentage.
        /// </summary>
        public bool AdditionalFeePercentage { get; set; }
    }
}
