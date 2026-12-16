# OxPay Payment Plugin for nopCommerce 4.70 / 4.80

Official native ASP.NET Core / C# payment plugin (`Nop.Plugin.Payments.OxPay`) for **OxPay by OxWallet / OxLabs** ([https://oxwallet.app/oxpay](https://oxwallet.app/oxpay)).

Repository: `https://github.com/Oxchanger/oxpay-nopcommerce`

## Features

- Native nopCommerce 4.70 and 4.80 `IPaymentMethod` implementation (`Payments.OxPay`).
- Creates OxPay hosted invoices via `POST {api_url}/v1/pay/invoices` (`X-OxPay-Key`).
- Syncs invoice state on return via `GET {api_url}/v1/pay/invoices/{invoiceCode}`.
- Constant-time `HMACSHA256` webhook signature verification using `CryptographicOperations.FixedTimeEquals`.
- Responds to `webhook.test` with HTTP `200` `{"ok": true, "message": "OxPay nopCommerce webhook verified"}`.
- Idempotently marks orders paid on `PAID` / `OVERPAID` (recording `txHash` in `CaptureTransactionId`), adds partial payment notes on `PARTIALLY_PAID`, and cancels pending orders on `EXPIRED` / `FAILED`.

## Installation

1. Place this directory under `Plugins/Nop.Plugin.Payments.OxPay` in your nopCommerce source tree.
2. Build the plugin project (`dotnet build Nop.Plugin.Payments.OxPay.csproj -c Release`).
3. In nopCommerce Admin, navigate to **Configuration -> Local plugins**, reload plugins, and install **OxPay Crypto Checkout**.

## Configuration

1. Open **Configuration -> Payment methods -> OxPay Crypto Checkout -> Configure**.
2. Set:
   - **OxPay API Base URL**: `https://oxwallet.app`
   - **OxPay API Key**: Merchant API key.
   - **OxPay Webhook Secret**: Merchant HMAC-SHA256 webhook secret.
   - **Custody Mode**: Merchant Default (`""`), `non_custodial`, or `custodial`.
3. Register the webhook URL in OxPay Dashboard:
   `https://<your-store-domain>/Plugins/PaymentOxPay/Webhook`

<!-- oxpay-seo-links-v1 -->
## Merchant Resources & Comparisons

- **Founding 50 Offer (0% up to $10K, then 0.5% flat):** [OxPay Merchant Hub](https://oxwallet.app/oxpay?utm_source=github&utm_campaign=plugin_nopcommerce)
- **Migrating from Custodial Gateways:** [OxPay vs Cryptomus & NOWPayments (No-KYC Comparison)](https://oxwallet.app/cryptomus-alternative?utm_source=github&utm_campaign=plugin_nopcommerce)
- **No-Code Invoices & Telegram Billing:** [Hosted Crypto Payment Links (`/paylink`)](https://oxwallet.app/crypto-payment-links?utm_source=github&utm_campaign=plugin_nopcommerce)
- **Instant Multi-Chain Swaps (USDT, BTC, XMR, TON, SOL):** [No-KYC Crypto Swap](https://oxwallet.app/no-kyc-crypto-swap?utm_source=github&utm_campaign=plugin_nopcommerce)
- **All 25 Official MIT Plugins:** [Oxchanger/oxpay-plugins](https://github.com/Oxchanger/oxpay-plugins)

## License

MIT License. Copyright (c) 2026 OxWallet / OxLabs.
