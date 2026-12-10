using System.Globalization;
using Microsoft.AspNetCore.Http;
using Nop.Core;
using Nop.Core.Domain.Orders;
using Nop.Core.Domain.Payments;
using Nop.Plugin.Payments.OxPay.Components;
using Nop.Plugin.Payments.OxPay.Services;
using Nop.Services.Common;
using Nop.Services.Configuration;
using Nop.Services.Directory;
using Nop.Services.Localization;
using Nop.Services.Logging;
using Nop.Services.Orders;
using Nop.Services.Payments;
using Nop.Services.Plugins;

namespace Nop.Plugin.Payments.OxPay
{
    /// <summary>
    /// Native nopCommerce 4.70 / 4.80 payment processor for OxPay by OxWallet / OxLabs.
    /// </summary>
    public class OxPayPaymentProcessor : BasePlugin, IPaymentMethod
    {
        private readonly IAddressService _addressService;
        private readonly ICurrencyService _currencyService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly ILocalizationService _localizationService;
        private readonly ILogger _logger;
        private readonly IOrderService _orderService;
        private readonly IPaymentService _paymentService;
        private readonly ISettingService _settingService;
        private readonly IStoreContext _storeContext;
        private readonly IWebHelper _webHelper;
        private readonly OxPayHttpClient _oxPayHttpClient;
        private readonly OxPayPaymentSettings _oxPayPaymentSettings;

        public OxPayPaymentProcessor(
            IAddressService addressService,
            ICurrencyService currencyService,
            IHttpContextAccessor httpContextAccessor,
            ILocalizationService localizationService,
            ILogger logger,
            IOrderService orderService,
            IPaymentService paymentService,
            ISettingService settingService,
            IStoreContext storeContext,
            IWebHelper webHelper,
            OxPayHttpClient oxPayHttpClient,
            OxPayPaymentSettings oxPayPaymentSettings)
        {
            _addressService = addressService;
            _currencyService = currencyService;
            _httpContextAccessor = httpContextAccessor;
            _localizationService = localizationService;
            _logger = logger;
            _orderService = orderService;
            _paymentService = paymentService;
            _settingService = settingService;
            _storeContext = storeContext;
            _webHelper = webHelper;
            _oxPayHttpClient = oxPayHttpClient;
            _oxPayPaymentSettings = oxPayPaymentSettings;
        }

        public bool SupportCapture => false;
        public bool SupportPartiallyRefund => false;
        public bool SupportRefund => false;
        public bool SupportVoid => false;
        public RecurringPaymentType RecurringPaymentType => RecurringPaymentType.NotSupported;
        public PaymentMethodType PaymentMethodType => PaymentMethodType.Redirection;
        public bool SkipPaymentInfo => false;

        public Task<ProcessPaymentResult> ProcessPaymentAsync(ProcessPaymentRequest processPaymentRequest)
        {
            return Task.FromResult(new ProcessPaymentResult
            {
                NewPaymentStatus = PaymentStatus.Pending
            });
        }

        public async Task PostProcessPaymentAsync(PostProcessPaymentRequest postProcessPaymentRequest)
        {
            var order = postProcessPaymentRequest.Order;
            var storeLocation = _webHelper.GetStoreLocation();
            var currencyCode = string.IsNullOrWhiteSpace(order.CustomerCurrencyCode)
                ? "USD"
                : order.CustomerCurrencyCode.Trim().ToUpperInvariant();

            var billingAddress = await _addressService.GetAddressByIdAsync(order.BillingAddressId);
            var customerEmail = billingAddress?.Email ?? string.Empty;
            var customerName = billingAddress is not null
                ? $"{billingAddress.FirstName} {billingAddress.LastName}".Trim()
                : string.Empty;

            var amount = order.OrderTotal.ToString("0.00", CultureInfo.InvariantCulture);
            var orderRef = order.CustomOrderNumber ?? order.Id.ToString(CultureInfo.InvariantCulture);

            var createRequest = new OxPayCreateInvoiceRequest
            {
                Amount = amount,
                Currency = currencyCode,
                OrderId = order.OrderGuid.ToString(),
                Title = $"Order #{orderRef}",
                CustodyMode = _oxPayPaymentSettings.CustodyMode ?? string.Empty,
                ReturnUrl = $"{storeLocation}Plugins/PaymentOxPay/Return?orderGuid={order.OrderGuid}",
                CancelUrl = $"{storeLocation}Plugins/PaymentOxPay/Return?orderGuid={order.OrderGuid}&cancelled=true",
                WebhookUrl = $"{storeLocation}Plugins/PaymentOxPay/Webhook",
                Customer = new OxPayCustomer
                {
                    Email = customerEmail,
                    Name = customerName
                },
                Metadata = new OxPayMetadata
                {
                    Platform = OxPayPaymentSettings.PlatformId,
                    PluginVersion = OxPayPaymentSettings.PluginVersion
                }
            };

            try
            {
                var invoice = await _oxPayHttpClient.CreateInvoiceAsync(_oxPayPaymentSettings, createRequest);

                order.AuthorizationTransactionId = invoice.InvoiceCode;
                order.AuthorizationTransactionCode = invoice.Status;
                await _orderService.UpdateOrderAsync(order);

                await _orderService.InsertOrderNoteAsync(new OrderNote
                {
                    OrderId = order.Id,
                    Note = $"OxPay invoice created: {invoice.InvoiceCode} (status: {invoice.Status}).",
                    DisplayToCustomer = false,
                    CreatedOnUtc = DateTime.UtcNow
                });

                _httpContextAccessor.HttpContext?.Response.Redirect(invoice.CheckoutUrl);
            }
            catch (Exception ex)
            {
                await _logger.ErrorAsync($"OxPay PostProcessPaymentAsync failed for order #{order.Id}: {ex.Message}", ex);
                throw;
            }
        }

        public Task<bool> HidePaymentMethodAsync(IList<ShoppingCartItem> cart)
        {
            var isConfigured = !string.IsNullOrWhiteSpace(_oxPayPaymentSettings.ApiKey);
            return Task.FromResult(!isConfigured);
        }

        public async Task<decimal> GetAdditionalHandlingFeeAsync(IList<ShoppingCartItem> cart)
        {
            return await _paymentService.CalculateAdditionalFeeAsync(
                cart,
                _oxPayPaymentSettings.AdditionalFee,
                _oxPayPaymentSettings.AdditionalFeePercentage);
        }

        public Task<CapturePaymentResult> CaptureAsync(CapturePaymentRequest capturePaymentRequest)
        {
            return Task.FromResult(new CapturePaymentResult { Errors = new[] { "Capture method not supported" } });
        }

        public Task<RefundPaymentResult> RefundAsync(RefundPaymentRequest refundPaymentRequest)
        {
            return Task.FromResult(new RefundPaymentResult { Errors = new[] { "Refund method not supported" } });
        }

        public Task<VoidPaymentResult> VoidAsync(VoidPaymentRequest voidPaymentRequest)
        {
            return Task.FromResult(new VoidPaymentResult { Errors = new[] { "Void method not supported" } });
        }

        public Task<ProcessPaymentResult> ProcessRecurringPaymentAsync(ProcessPaymentRequest processPaymentRequest)
        {
            return Task.FromResult(new ProcessPaymentResult { Errors = new[] { "Recurring payment not supported" } });
        }

        public Task<CancelRecurringPaymentResult> CancelRecurringPaymentAsync(CancelRecurringPaymentRequest cancelPaymentRequest)
        {
            return Task.FromResult(new CancelRecurringPaymentResult { Errors = new[] { "Recurring payment not supported" } });
        }

        public Task<bool> CanRePostProcessPaymentAsync(Order order)
        {
            if (order == null)
                throw new ArgumentNullException(nameof(order));

            if ((DateTime.UtcNow - order.CreatedOnUtc).TotalSeconds < 5)
                return Task.FromResult(false);

            return Task.FromResult(order.PaymentStatus == PaymentStatus.Pending);
        }

        public Task<IList<string>> ValidatePaymentFormAsync(IFormCollection form)
        {
            return Task.FromResult<IList<string>>(new List<string>());
        }

        public Task<ProcessPaymentRequest> GetPaymentInfoAsync(IFormCollection form)
        {
            return Task.FromResult(new ProcessPaymentRequest());
        }

        public override string GetConfigurationPageUrl()
        {
            return $"{_webHelper.GetStoreLocation()}Admin/PaymentOxPay/Configure";
        }

        public Type GetPublicViewComponent()
        {
            return typeof(PaymentOxPayViewComponent);
        }

        public async Task<string> GetPaymentMethodDescriptionAsync()
        {
            return await _localizationService.GetResourceAsync("Plugins.Payments.OxPay.PaymentMethodDescription");
        }

        public override async Task InstallAsync()
        {
            await _settingService.SaveSettingAsync(new OxPayPaymentSettings
            {
                ApiUrl = OxPayPaymentSettings.DefaultApiUrl,
                CustodyMode = string.Empty,
                AdditionalFee = 0,
                AdditionalFeePercentage = false
            });

            await _localizationService.AddOrUpdateLocaleResourceAsync(new Dictionary<string, string>
            {
                ["Plugins.Payments.OxPay.Fields.ApiUrl"] = "OxPay API Base URL",
                ["Plugins.Payments.OxPay.Fields.ApiUrl.Hint"] = "Base URL of the OxPay API server (default: https://oxwallet.app).",
                ["Plugins.Payments.OxPay.Fields.ApiKey"] = "OxPay API Key",
                ["Plugins.Payments.OxPay.Fields.ApiKey.Hint"] = "Merchant secret key sent in the X-OxPay-Key request header.",
                ["Plugins.Payments.OxPay.Fields.WebhookSecret"] = "OxPay Webhook Secret",
                ["Plugins.Payments.OxPay.Fields.WebhookSecret.Hint"] = "HMAC-SHA256 secret used to verify incoming X-OxPay-Signature headers.",
                ["Plugins.Payments.OxPay.Fields.CustodyMode"] = "Custody Mode",
                ["Plugins.Payments.OxPay.Fields.CustodyMode.Hint"] = "Choose Merchant Default, Non-Custodial, or Custodial settlement.",
                ["Plugins.Payments.OxPay.Fields.AdditionalFee"] = "Additional fee",
                ["Plugins.Payments.OxPay.Fields.AdditionalFee.Hint"] = "Enter additional fee to charge your customers.",
                ["Plugins.Payments.OxPay.Fields.AdditionalFeePercentage"] = "Additional fee. Use percentage",
                ["Plugins.Payments.OxPay.Fields.AdditionalFeePercentage.Hint"] = "Determines whether to apply a percentage additional fee to the order total.",
                ["Plugins.Payments.OxPay.Fields.RedirectionTip"] = "You will be redirected to OxPay secure crypto checkout to complete your payment.",
                ["Plugins.Payments.OxPay.PaymentMethodDescription"] = "Pay with cryptocurrency via OxPay by OxWallet / OxLabs"
            });

            await base.InstallAsync();
        }

        public override async Task UninstallAsync()
        {
            await _settingService.DeleteSettingAsync<OxPayPaymentSettings>();
            await _localizationService.DeleteLocaleResourcesAsync("Plugins.Payments.OxPay");
            await base.UninstallAsync();
        }
    }
}
