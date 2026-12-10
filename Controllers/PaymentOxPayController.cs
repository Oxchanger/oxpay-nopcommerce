using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Nop.Core;
using Nop.Core.Domain.Orders;
using Nop.Core.Domain.Payments;
using Nop.Plugin.Payments.OxPay.Models;
using Nop.Plugin.Payments.OxPay.Services;
using Nop.Services.Configuration;
using Nop.Services.Localization;
using Nop.Services.Logging;
using Nop.Services.Messages;
using Nop.Services.Orders;
using Nop.Services.Security;
using Nop.Web.Framework;
using Nop.Web.Framework.Controllers;
using Nop.Web.Framework.Mvc.Filters;

namespace Nop.Plugin.Payments.OxPay.Controllers
{
    public class PaymentOxPayController : BasePaymentController
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly ILocalizationService _localizationService;
        private readonly ILogger _logger;
        private readonly INotificationService _notificationService;
        private readonly IOrderProcessingService _orderProcessingService;
        private readonly IOrderService _orderService;
        private readonly IPermissionService _permissionService;
        private readonly ISettingService _settingService;
        private readonly IStoreContext _storeContext;
        private readonly IWebHelper _webHelper;
        private readonly OxPayHttpClient _oxPayHttpClient;

        public PaymentOxPayController(
            ILocalizationService localizationService,
            ILogger logger,
            INotificationService notificationService,
            IOrderProcessingService orderProcessingService,
            IOrderService orderService,
            IPermissionService permissionService,
            ISettingService settingService,
            IStoreContext storeContext,
            IWebHelper webHelper,
            OxPayHttpClient oxPayHttpClient)
        {
            _localizationService = localizationService;
            _logger = logger;
            _notificationService = notificationService;
            _orderProcessingService = orderProcessingService;
            _orderService = orderService;
            _permissionService = permissionService;
            _settingService = settingService;
            _storeContext = storeContext;
            _webHelper = webHelper;
            _oxPayHttpClient = oxPayHttpClient;
        }

        [AuthorizeAdmin]
        [Area(AreaNames.Admin)]
        [Route("Admin/PaymentOxPay/Configure")]
        public async Task<IActionResult> Configure()
        {
            if (!await _permissionService.AuthorizeAsync(StandardPermissionProvider.ManagePaymentMethods))
                return AccessDeniedView();

            var storeScope = await _storeContext.GetActiveStoreScopeConfigurationAsync();
            var settings = await _settingService.LoadSettingAsync<OxPayPaymentSettings>(storeScope);

            var model = new ConfigurationModel
            {
                ApiUrl = string.IsNullOrWhiteSpace(settings.ApiUrl) ? OxPayPaymentSettings.DefaultApiUrl : settings.ApiUrl,
                ApiKey = settings.ApiKey,
                WebhookSecret = settings.WebhookSecret,
                CustodyMode = settings.CustodyMode ?? string.Empty,
                AdditionalFee = settings.AdditionalFee,
                AdditionalFeePercentage = settings.AdditionalFeePercentage,
                WebhookEndpointUrl = $"{_webHelper.GetStoreLocation()}Plugins/PaymentOxPay/Webhook",
                ActiveStoreScopeConfiguration = storeScope,
                AvailableCustodyModes = BuildCustodyModeOptions(settings.CustodyMode)
            };

            if (storeScope > 0)
            {
                model.ApiUrl_OverrideForStore = await _settingService.SettingExistsAsync(settings, x => x.ApiUrl, storeScope);
                model.ApiKey_OverrideForStore = await _settingService.SettingExistsAsync(settings, x => x.ApiKey, storeScope);
                model.WebhookSecret_OverrideForStore = await _settingService.SettingExistsAsync(settings, x => x.WebhookSecret, storeScope);
                model.CustodyMode_OverrideForStore = await _settingService.SettingExistsAsync(settings, x => x.CustodyMode, storeScope);
                model.AdditionalFee_OverrideForStore = await _settingService.SettingExistsAsync(settings, x => x.AdditionalFee, storeScope);
                model.AdditionalFeePercentage_OverrideForStore = await _settingService.SettingExistsAsync(settings, x => x.AdditionalFeePercentage, storeScope);
            }

            return View("~/Plugins/Payments.OxPay/Views/Configure.cshtml", model);
        }

        [HttpPost]
        [AuthorizeAdmin]
        [Area(AreaNames.Admin)]
        [Route("Admin/PaymentOxPay/Configure")]
        public async Task<IActionResult> Configure(ConfigurationModel model)
        {
            if (!await _permissionService.AuthorizeAsync(StandardPermissionProvider.ManagePaymentMethods))
                return AccessDeniedView();

            if (!ModelState.IsValid)
                return await Configure();

            var storeScope = await _storeContext.GetActiveStoreScopeConfigurationAsync();
            var settings = await _settingService.LoadSettingAsync<OxPayPaymentSettings>(storeScope);

            settings.ApiUrl = OxPayHttpClient.NormalizeBaseUrl(model.ApiUrl);
            settings.ApiKey = (model.ApiKey ?? string.Empty).Trim();
            settings.WebhookSecret = (model.WebhookSecret ?? string.Empty).Trim();
            settings.CustodyMode = (model.CustodyMode ?? string.Empty).Trim();
            settings.AdditionalFee = model.AdditionalFee;
            settings.AdditionalFeePercentage = model.AdditionalFeePercentage;

            await _settingService.SaveSettingOverridablePerStoreAsync(settings, x => x.ApiUrl, model.ApiUrl_OverrideForStore, storeScope, false);
            await _settingService.SaveSettingOverridablePerStoreAsync(settings, x => x.ApiKey, model.ApiKey_OverrideForStore, storeScope, false);
            await _settingService.SaveSettingOverridablePerStoreAsync(settings, x => x.WebhookSecret, model.WebhookSecret_OverrideForStore, storeScope, false);
            await _settingService.SaveSettingOverridablePerStoreAsync(settings, x => x.CustodyMode, model.CustodyMode_OverrideForStore, storeScope, false);
            await _settingService.SaveSettingOverridablePerStoreAsync(settings, x => x.AdditionalFee, model.AdditionalFee_OverrideForStore, storeScope, false);
            await _settingService.SaveSettingOverridablePerStoreAsync(settings, x => x.AdditionalFeePercentage, model.AdditionalFeePercentage_OverrideForStore, storeScope, false);

            await _settingService.ClearCacheAsync();

            _notificationService.SuccessNotification(await _localizationService.GetResourceAsync("Admin.Plugins.Saved"));

            return await Configure();
        }

        [HttpPost]
        [IgnoreAntiforgeryToken]
        [Route("Plugins/PaymentOxPay/Webhook")]
        public async Task<IActionResult> Webhook()
        {
            using var reader = new StreamReader(Request.Body, Encoding.UTF8);
            var rawBody = await reader.ReadToEndAsync();

            var headerEvent = Request.Headers["X-OxPay-Event"].FirstOrDefault() ?? string.Empty;
            var timestamp = Request.Headers["X-OxPay-Timestamp"].FirstOrDefault() ?? string.Empty;
            var signature = Request.Headers["X-OxPay-Signature"].FirstOrDefault() ?? string.Empty;

            var store = await _storeContext.GetCurrentStoreAsync();
            var settings = await _settingService.LoadSettingAsync<OxPayPaymentSettings>(store.Id);

            if (!OxPayHttpClient.VerifyWebhookSignature(settings.WebhookSecret, timestamp, rawBody, signature))
            {
                await _logger.WarningAsync("OxPay webhook rejected: invalid HMAC-SHA256 signature.");
                return Unauthorized(new { ok = false, error = "Invalid OxPay webhook signature" });
            }

            OxPayWebhookPayload? payload;
            try
            {
                payload = JsonSerializer.Deserialize<OxPayWebhookPayload>(rawBody, JsonOptions);
            }
            catch (JsonException ex)
            {
                await _logger.WarningAsync($"OxPay webhook rejected: invalid JSON payload ({ex.Message}).");
                return BadRequest(new { ok = false, error = "Invalid JSON payload" });
            }

            var eventName = !string.IsNullOrWhiteSpace(headerEvent)
                ? headerEvent.Trim()
                : (payload?.Event ?? string.Empty).Trim();

            if (string.Equals(eventName, "webhook.test", StringComparison.OrdinalIgnoreCase))
            {
                return Ok(new { ok = true, message = "OxPay nopCommerce webhook verified" });
            }

            var invoice = payload?.Invoice;
            if (invoice is null || string.IsNullOrWhiteSpace(invoice.OrderId))
            {
                return BadRequest(new { ok = false, error = "Missing invoice or orderId" });
            }

            var order = await FindOrderAsync(invoice.OrderId);
            if (order is null)
            {
                await _logger.WarningAsync($"OxPay webhook: order not found for orderId={invoice.OrderId}.");
                return NotFound(new { ok = false, error = "Order not found" });
            }

            var txHash = invoice.TxHash ?? invoice.TransactionHash ?? payload?.TxHash ?? string.Empty;
            await ApplyInvoiceStatusToOrderAsync(order, invoice, txHash);

            return Ok(new { ok = true });
        }

        [HttpGet]
        [Route("Plugins/PaymentOxPay/Return")]
        public async Task<IActionResult> Return(string? orderGuid, bool cancelled = false)
        {
            var order = await FindOrderAsync(orderGuid);
            if (order is null)
                return RedirectToRoute("Homepage");

            if (!string.IsNullOrWhiteSpace(order.AuthorizationTransactionId))
            {
                try
                {
                    var store = await _storeContext.GetCurrentStoreAsync();
                    var settings = await _settingService.LoadSettingAsync<OxPayPaymentSettings>(store.Id);
                    var invoice = await _oxPayHttpClient.GetInvoiceAsync(settings, order.AuthorizationTransactionId);
                    var txHash = invoice.TxHash ?? invoice.TransactionHash ?? string.Empty;
                    await ApplyInvoiceStatusToOrderAsync(order, invoice, txHash);
                }
                catch (Exception ex)
                {
                    await _logger.WarningAsync($"OxPay return status sync failed for order #{order.Id}: {ex.Message}");
                }
            }
            else if (cancelled && order.PaymentStatus == PaymentStatus.Pending)
            {
                await _orderService.InsertOrderNoteAsync(new OrderNote
                {
                    OrderId = order.Id,
                    Note = "Customer returned from OxPay checkout after cancellation.",
                    DisplayToCustomer = false,
                    CreatedOnUtc = DateTime.UtcNow
                });
            }

            return RedirectToRoute("CheckoutCompleted", new { orderId = order.Id });
        }

        private async Task<Order?> FindOrderAsync(string? orderId)
        {
            if (string.IsNullOrWhiteSpace(orderId))
                return null;

            if (Guid.TryParse(orderId, out var guid))
            {
                var byGuid = await _orderService.GetOrderByGuidAsync(guid);
                if (byGuid is not null)
                    return byGuid;
            }

            if (int.TryParse(orderId, out var numericId))
            {
                return await _orderService.GetOrderByIdAsync(numericId);
            }

            return await _orderService.GetOrderByCustomOrderNumberAsync(orderId);
        }

        private async Task ApplyInvoiceStatusToOrderAsync(Order order, OxPayInvoice invoice, string txHash)
        {
            var status = (invoice.Status ?? string.Empty).Trim().ToUpperInvariant();

            if (!string.IsNullOrWhiteSpace(invoice.InvoiceCode))
                order.AuthorizationTransactionId = invoice.InvoiceCode;

            if (!string.IsNullOrWhiteSpace(txHash))
                order.CaptureTransactionId = txHash;

            order.AuthorizationTransactionCode = status;
            await _orderService.UpdateOrderAsync(order);

            if (status is "PAID" or "OVERPAID")
            {
                if (order.PaymentStatus != PaymentStatus.Paid && _orderProcessingService.CanMarkOrderAsPaid(order))
                {
                    await _orderProcessingService.MarkOrderAsPaidAsync(order);
                    await _orderService.InsertOrderNoteAsync(new OrderNote
                    {
                        OrderId = order.Id,
                        Note = $"OxPay payment confirmed ({status}). Invoice: {invoice.InvoiceCode}, TxHash: {(string.IsNullOrWhiteSpace(txHash) ? "n/a" : txHash)}.",
                        DisplayToCustomer = false,
                        CreatedOnUtc = DateTime.UtcNow
                    });
                }
            }
            else if (status == "PARTIALLY_PAID")
            {
                await _orderService.InsertOrderNoteAsync(new OrderNote
                {
                    OrderId = order.Id,
                    Note = $"OxPay invoice {invoice.InvoiceCode} is PARTIALLY_PAID. Waiting for remaining balance.",
                    DisplayToCustomer = false,
                    CreatedOnUtc = DateTime.UtcNow
                });
            }
            else if (status is "EXPIRED" or "FAILED")
            {
                if (order.PaymentStatus == PaymentStatus.Pending)
                {
                    await _orderService.InsertOrderNoteAsync(new OrderNote
                    {
                        OrderId = order.Id,
                        Note = $"OxPay invoice {invoice.InvoiceCode} ended with status {status}.",
                        DisplayToCustomer = false,
                        CreatedOnUtc = DateTime.UtcNow
                    });

                    if (_orderProcessingService.CanCancelOrder(order))
                    {
                        await _orderProcessingService.CancelOrderAsync(order, notifyCustomer: false);
                    }
                }
            }
        }

        private static IList<SelectListItem> BuildCustodyModeOptions(string? selectedValue)
        {
            var current = selectedValue ?? string.Empty;
            return new List<SelectListItem>
            {
                new("Merchant Default", string.Empty, current == string.Empty),
                new("Non-Custodial (Direct Merchant Wallet)", "non_custodial", current == "non_custodial"),
                new("Custodial (OxWallet Settlement)", "custodial", current == "custodial")
            };
        }
    }
}
