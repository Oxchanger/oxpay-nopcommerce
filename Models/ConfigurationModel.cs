using Microsoft.AspNetCore.Mvc.Rendering;
using Nop.Web.Framework.Models;
using Nop.Web.Framework.Mvc.ModelBinding;

namespace Nop.Plugin.Payments.OxPay.Models
{
    public record ConfigurationModel : BaseNopModel
    {
        public int ActiveStoreScopeConfiguration { get; set; }

        [NopResourceDisplayName("Plugins.Payments.OxPay.Fields.ApiUrl")]
        public string ApiUrl { get; set; } = OxPayPaymentSettings.DefaultApiUrl;
        public bool ApiUrl_OverrideForStore { get; set; }

        [NopResourceDisplayName("Plugins.Payments.OxPay.Fields.ApiKey")]
        public string ApiKey { get; set; } = string.Empty;
        public bool ApiKey_OverrideForStore { get; set; }

        [NopResourceDisplayName("Plugins.Payments.OxPay.Fields.WebhookSecret")]
        public string WebhookSecret { get; set; } = string.Empty;
        public bool WebhookSecret_OverrideForStore { get; set; }

        [NopResourceDisplayName("Plugins.Payments.OxPay.Fields.CustodyMode")]
        public string CustodyMode { get; set; } = string.Empty;
        public bool CustodyMode_OverrideForStore { get; set; }

        [NopResourceDisplayName("Plugins.Payments.OxPay.Fields.AdditionalFee")]
        public decimal AdditionalFee { get; set; }
        public bool AdditionalFee_OverrideForStore { get; set; }

        [NopResourceDisplayName("Plugins.Payments.OxPay.Fields.AdditionalFeePercentage")]
        public bool AdditionalFeePercentage { get; set; }
        public bool AdditionalFeePercentage_OverrideForStore { get; set; }

        public string WebhookEndpointUrl { get; set; } = string.Empty;

        public IList<SelectListItem> AvailableCustodyModes { get; set; } = new List<SelectListItem>();
    }
}
