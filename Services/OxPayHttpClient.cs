using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nop.Plugin.Payments.OxPay.Services
{
    public class OxPayCreateInvoiceRequest
    {
        [JsonPropertyName("amount")]
        public string Amount { get; set; } = string.Empty;

        [JsonPropertyName("currency")]
        public string Currency { get; set; } = "USD";

        [JsonPropertyName("orderId")]
        public string OrderId { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("custodyMode")]
        public string CustodyMode { get; set; } = string.Empty;

        [JsonPropertyName("returnUrl")]
        public string ReturnUrl { get; set; } = string.Empty;

        [JsonPropertyName("cancelUrl")]
        public string CancelUrl { get; set; } = string.Empty;

        [JsonPropertyName("webhookUrl")]
        public string WebhookUrl { get; set; } = string.Empty;

        [JsonPropertyName("customer")]
        public OxPayCustomer Customer { get; set; } = new();

        [JsonPropertyName("metadata")]
        public OxPayMetadata Metadata { get; set; } = new();
    }

    public class OxPayCustomer
    {
        [JsonPropertyName("email")]
        public string Email { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
    }

    public class OxPayMetadata
    {
        [JsonPropertyName("platform")]
        public string Platform { get; set; } = OxPayPaymentSettings.PlatformId;

        [JsonPropertyName("pluginVersion")]
        public string PluginVersion { get; set; } = OxPayPaymentSettings.PluginVersion;
    }

    public class OxPayInvoiceResponse
    {
        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }

        [JsonPropertyName("invoice")]
        public OxPayInvoice? Invoice { get; set; }
    }

    public class OxPayInvoice
    {
        [JsonPropertyName("invoiceCode")]
        public string InvoiceCode { get; set; } = string.Empty;

        [JsonPropertyName("checkoutUrl")]
        public string CheckoutUrl { get; set; } = string.Empty;

        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;

        [JsonPropertyName("orderId")]
        public string? OrderId { get; set; }

        [JsonPropertyName("amount")]
        public string? Amount { get; set; }

        [JsonPropertyName("currency")]
        public string? Currency { get; set; }

        [JsonPropertyName("txHash")]
        public string? TxHash { get; set; }

        [JsonPropertyName("transactionHash")]
        public string? TransactionHash { get; set; }
    }

    public class OxPayWebhookPayload
    {
        [JsonPropertyName("event")]
        public string? Event { get; set; }

        [JsonPropertyName("txHash")]
        public string? TxHash { get; set; }

        [JsonPropertyName("invoice")]
        public OxPayInvoice? Invoice { get; set; }
    }

    /// <summary>
    /// HTTP client and cryptographic webhook verifier for the canonical OxPay API.
    /// </summary>
    public class OxPayHttpClient
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;

        public OxPayHttpClient(HttpClient httpClient)
        {
            _httpClient = httpClient;
            _httpClient.Timeout = TimeSpan.FromSeconds(25);
        }

        public static string NormalizeBaseUrl(string? apiUrl)
        {
            var url = string.IsNullOrWhiteSpace(apiUrl) ? OxPayPaymentSettings.DefaultApiUrl : apiUrl.Trim();
            return url.TrimEnd('/');
        }

        public async Task<OxPayInvoice> CreateInvoiceAsync(
            OxPayPaymentSettings settings,
            OxPayCreateInvoiceRequest payload,
            CancellationToken cancellationToken = default)
        {
            var endpoint = $"{NormalizeBaseUrl(settings.ApiUrl)}/v1/pay/invoices";
            var json = JsonSerializer.Serialize(payload, JsonOptions);

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Add("X-OxPay-Key", (settings.ApiKey ?? string.Empty).Trim());

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"OxPay Create Invoice failed with HTTP {(int)response.StatusCode}: {body}");
            }

            var parsed = JsonSerializer.Deserialize<OxPayInvoiceResponse>(body, JsonOptions);
            if (parsed is null || !parsed.Ok || parsed.Invoice is null || string.IsNullOrWhiteSpace(parsed.Invoice.CheckoutUrl))
            {
                var err = parsed?.Error ?? parsed?.Message ?? "Invalid response from OxPay API.";
                throw new InvalidOperationException($"OxPay API error: {err}");
            }

            return parsed.Invoice;
        }

        public async Task<OxPayInvoice> GetInvoiceAsync(
            OxPayPaymentSettings settings,
            string invoiceCode,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(invoiceCode))
                throw new ArgumentException("Invoice code must not be empty.", nameof(invoiceCode));

            var endpoint = $"{NormalizeBaseUrl(settings.ApiUrl)}/v1/pay/invoices/{Uri.EscapeDataString(invoiceCode.Trim())}";
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Add("X-OxPay-Key", (settings.ApiKey ?? string.Empty).Trim());

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"OxPay Get Invoice failed with HTTP {(int)response.StatusCode}: {body}");
            }

            var parsed = JsonSerializer.Deserialize<OxPayInvoiceResponse>(body, JsonOptions);
            if (parsed is null || !parsed.Ok || parsed.Invoice is null)
            {
                var err = parsed?.Error ?? parsed?.Message ?? "Invalid response from OxPay API.";
                throw new InvalidOperationException($"OxPay API error: {err}");
            }

            return parsed.Invoice;
        }

        /// <summary>
        /// Verifies the X-OxPay-Signature header using HMAC-SHA256 and CryptographicOperations.FixedTimeEquals.
        /// Signature format: HMAC-SHA256(webhook_secret, $"{timestamp}.{rawBody}").ToLowerInvariant()
        /// </summary>
        public static bool VerifyWebhookSignature(string? webhookSecret, string? timestamp, string rawBody, string? signature)
        {
            if (string.IsNullOrWhiteSpace(webhookSecret) ||
                string.IsNullOrWhiteSpace(timestamp) ||
                string.IsNullOrWhiteSpace(signature))
            {
                return false;
            }

            var keyBytes = Encoding.UTF8.GetBytes(webhookSecret.Trim());
            var payloadBytes = Encoding.UTF8.GetBytes($"{timestamp.Trim()}.{rawBody}");

            using var hmac = new HMACSHA256(keyBytes);
            var computedHash = hmac.ComputeHash(payloadBytes);
            var expectedHex = Convert.ToHexString(computedHash).ToLowerInvariant();
            var providedHex = signature.Trim().ToLowerInvariant();

            var expectedBytes = Encoding.UTF8.GetBytes(expectedHex);
            var providedBytes = Encoding.UTF8.GetBytes(providedHex);

            if (expectedBytes.Length != providedBytes.Length)
                return false;

            return CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
        }
    }
}
