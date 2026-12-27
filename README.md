# Payment Integration SDK

Payment provider clients for .NET 8, shared by Roya Pajoohesh projects. The package is `RoyaPaymentServices`.

| Provider | What it does | State |
|---|---|---|
| Mercado Pago | Checkout Pro, seller connect (OAuth), refunds, payment lookup, webhook reading, credential test | In use |
| Nequi | Push payments, status, cancel, reverse | Needs merchant onboarding with Nequi Conecta; see [Nequi](#nequi) |

The library talks to providers and nothing else. Orders, receipts, databases and pages stay in each app.

**Coding agents: read [AGENTS.md](https://github.com/DrTJ/PaymentIntegrationSDK/blob/main/AGENTS.md) first.** It has the
questions to ask the owner, every method, the limits and the finish checklist.

## Install it

The package is in GitHub Packages, which asks for a token even to read.

1. Copy [`nuget.config.example`](nuget.config.example) to the project's root folder as `nuget.config`. If the project
   already has one, add the `github-drtj` parts to it.
2. Set the environment variable `GITHUB_PACKAGES_TOKEN` to a GitHub personal access token (classic) that has only the
   `read:packages` permission. Never write the token in a file of the project.
3. Add the package:

```bash
dotnet add package RoyaPaymentServices --version 0.2.0
```

In a GitHub Actions workflow of this account, no personal token is needed. Give the job `packages: read`, set
`GITHUB_PACKAGES_TOKEN: ${{ secrets.GITHUB_TOKEN }}` and, if the package is private, allow that repository in the
package's settings under **Manage Actions access**.

**For coding agents:** add the package as above and do not copy this source into a project. Fix the library here, raise
its version and publish it. If the restore fails with 401 or 403, the token is missing: ask the owner for it.

## Integrate it, step by step

You need a .NET 8 project and an account with at least one provider. Start in QA.

### 1. Install the package

See [Install it](#install-it).

### 2. Add the settings

Copy the `Payments` section of [`appsettings.example.json`](appsettings.example.json) into the project's
`appsettings.json` and leave the credentials empty there. Both credential sets stay saved, and `Environment` alone picks
the one in use. The default is `Qa`.

```json
{ "Payments": { "Environment": "Qa", "MercadoPago": { "Currency": "COP" } } }
```

### 3. Add the credentials, outside the code

Never commit them. On a developer's computer use user secrets:

```bash
dotnet user-secrets set "Payments:MercadoPago:Qa:AccessToken" "<test access token>"
```

On a server use environment variables, with two underscores between levels:

```bash
Payments__Environment=Production
Payments__MercadoPago__Production__AccessToken=...
```

| Setting, under `Payments:MercadoPago:Qa` or `:Production` | Needed for |
|---|---|
| `AccessToken` | Charges the app itself receives |
| `ClientId`, `ClientSecret` | Letting sellers connect their own accounts |

They come from your application in the Mercado Pago developer panel, which keeps test and production credentials apart.
`Payments:MercadoPago:Currency` must be the currency of the account's country.

| Setting, under `Payments:Nequi:Qa` or `:Production` | What it is |
|---|---|
| `ClientId`, `ClientSecret` | OAuth credentials |
| `ApiKey` | The `x-api-key` header of every payment call |
| `MerchantCode` | The merchant's document type and number |
| `Channel`, `HeaderClientId`, `ServiceRegion`, `ServiceVersion` | Message headers Nequi assigns to each merchant |
| `OAuthBaseUrl`, `PaymentsBaseUrl` | Optional: only if Nequi gives other addresses |

### 4. Register the library

In `Program.cs`:

<!-- sample: program -->
```csharp
using RoyaPaymentServices.Configuration;

builder.Services.AddRoyaPaymentServices(builder.Configuration);
```

After `builder.Build()`, log what is missing. It names settings and never shows a value:

<!-- sample: problems -->
```csharp
foreach (var problem in app.Services.GetRequiredService<PaymentClients>().Options.Problems())
    app.Logger.LogWarning("Payments: {Problem}", problem);
```

Then inject `PaymentClients` wherever you need it. The other types are in `RoyaPaymentServices.MercadoPago` and
`RoyaPaymentServices.Nequi`. An app that keeps credentials in its own encrypted table passes them
itself: `clients.MercadoPago(options)`.

### 5. Take a payment with Mercado Pago

Save your own record first, with a unique reference and the amount. Then send the customer to the page you get back.

<!-- sample: checkout -->
```csharp
public async Task<string> StartAsync(PaymentClients clients, string reference, decimal amount, CancellationToken ct)
{
    // The app's own account receives this one. To charge for a seller, pass the seller's token.
    var token = clients.Options.ActiveMercadoPago.AccessToken!;
    var checkout = await clients.MercadoPago().CreateCheckoutAsync(new MpCheckoutRequest(
        Title: "Haircut",
        Amount: amount,
        ExternalReference: reference,
        SuccessUrl: "https://example.com/payments/return",
        FailureUrl: "https://example.com/payments/failed"), token, ct);
    return checkout.RedirectUrl;
}
```

### 6. Confirm it

**Never trust the return page or a webhook alone.** Anyone can open those addresses. Fetch the payment and compare it
with your own record. Use the same method for the return page and the webhook:

<!-- sample: confirm -->
```csharp
public async Task<bool> IsPaidAsync(PaymentClients clients, string paymentId, string token, string reference, decimal amount, CancellationToken ct)
{
    var (payment, _) = await clients.MercadoPago().GetPaymentAsync(paymentId, token, ct);
    return payment is { Approved: true } && payment.ExternalReference == reference && payment.Amount == amount
        && payment.Currency == clients.Options.MercadoPago.Currency;
}
```

- **Return page:** Mercado Pago adds `payment_id` to the address. Customers with a pending payment arrive at `FailureUrl`,
  so look the payment up there too.
- **Webhook:** in the Mercado Pago panel, point payment notifications at a POST address of your app, and read them with
  `MpNotification`. Answer 200 quickly, and expect the same notification more than once.

<!-- sample: webhook -->
```csharp
app.MapPost("/payments/webhook", async (HttpRequest request, string? topic, string? id) =>
{
    using var reader = new StreamReader(request.Body);
    var note = MpNotification.Read(id, topic, await reader.ReadToEndAsync());
    if (note.PaymentId is not null)
    {
        // note.UserId is the seller's account: use that seller's token, then confirm as above.
    }
    return Results.Ok();
});
```

Mark the record paid only once, even if the return page and the webhook arrive together.

### 7. Let sellers connect their accounts (optional)

Needs `ClientId` and `ClientSecret`, and the return address saved in the Mercado Pago panel. Send the seller to
`BuildAuthorizeUrl(state, redirectUri)`, with a random `state` that you check on return. Then exchange the code:

<!-- sample: connect -->
```csharp
public async Task<MpOAuthResult> ConnectAsync(PaymentClients clients, string code, string redirectUri, CancellationToken ct)
{
    var result = await clients.MercadoPago().ExchangeCodeAsync(code, redirectUri, ct);
    // When result.Success, store AccessToken, RefreshToken and MercadoPagoUserId encrypted, with the seller.
    return result;
}
```

To keep a commission, set `MarketplaceFee` in the checkout. It is an amount, not a percentage.

Sellers' tokens expire and the library does not renew them; see the limits in
[AGENTS.md](https://github.com/DrTJ/PaymentIntegrationSDK/blob/main/AGENTS.md#5-limits).

### 8. Refund

<!-- sample: refund -->
```csharp
public async Task<string?> RefundAsync(PaymentClients clients, string paymentId, decimal amount, string token, CancellationToken ct)
{
    var (refundId, error) = await clients.MercadoPago().CreateRefundAsync(paymentId, amount, token, ct);
    if (error is not null) throw new InvalidOperationException(error);
    return refundId;
}
```

Use the token of the account that received the payment. Every call is a new refund: if one fails without a clear answer,
check the payment in Mercado Pago before trying again.

### 9. Test in QA

1. Run `TestConnectionAsync(token)`: it checks the credentials without charging anything.
2. Pay with a Mercado Pago test buyer and test card, once approved and once rejected.
3. Check that the webhook arrives, that a second delivery changes nothing, and that a refund works.

### 10. Go live

- [ ] Production credentials are on the server, in environment variables or an encrypted store.
- [ ] `Payments__Environment=Production` is set there.
- [ ] `Problems()` returns nothing.
- [ ] The webhook address and the seller return address are the production ones.
- [ ] One small real payment was made and refunded.

## Nequi

Nequi Conecta gives these values during onboarding. Until then, these parts are assumptions and must be confirmed in QA:

- the addresses of the sandbox and production servers;
- the field names for status, cancel and reverse.

Nequi has no payment page. The customer approves a notification on their phone:

<!-- sample: nequi -->
```csharp
public async Task<NequiPaymentState> ChargeAsync(PaymentClients clients, string phone, decimal amount, CancellationToken ct)
{
    var nequi = clients.Nequi();
    var push = await nequi.RequestPushPaymentAsync(new NequiPushPaymentRequest(phone, amount, "Haircut"), ct);
    if (!push.Success) throw new InvalidOperationException(push.ErrorMessage);
    // Save push.TransactionId, show a waiting page, and ask again every few seconds.
    return (await nequi.GetPaymentStatusAsync(push.TransactionId!, phone, ct)).State;
}
```

## When something fails

| What you see | Likely cause |
|---|---|
| 401 or 403 while restoring the package | `GITHUB_PACKAGES_TOKEN` is missing, expired, or lacks `read:packages` |
| `CreateCheckoutAsync` throws | Wrong access token, or `Currency` is not the one of the account's country. `TestConnectionAsync` tells which |
| `GetPaymentAsync` returns no payment | The token belongs to another account: a seller's payment needs that seller's token |
| Nequi answers `no_token` | Wrong client id or secret, or QA credentials used in production |

## Build and release

```bash
dotnet test
dotnet pack src/RoyaPaymentServices -c Release -o artifacts
```

Raise `Version` in `src/RoyaPaymentServices/RoyaPaymentServices.csproj` for every release. The tests never contact a
provider.

To publish, run the **Publish** workflow from the Actions tab. It puts the package in GitHub Packages.

## Changes

### 0.2.0

- **Fixed:** the access token of a checkout was kept in a setting shared by the whole process. Two sellers charging at the
  same moment could have a payment created on the wrong account. Each call now carries its own token.
- **Fixed:** Nequi QA and production could share a cached token when they had the same client id.
- **Fixed:** Nequi messages were sent with field names in the wrong case (`requestMessage` for `RequestMessage`).
- Refunds send an idempotency key.
- Added QA and production settings, `AddRoyaPaymentServices`, `GetPaymentAsync`, `TestConnectionAsync` and
  `MpNotification`.
- The source of 0.1.0 was lost. It was recovered from the published package.
