# Payment Integration SDK

Payment provider clients for .NET 8, shared by Roya Pajoohesh projects. The package is `RoyaPaymentServices`.

| Provider | What it does | State |
|---|---|---|
| Mercado Pago | Checkout Pro, seller connect (OAuth), refunds, payment lookup, webhooks and their signature, credential test | In use |
| Wompi (Colombia) | Payment page (Web Checkout), saved cards, transaction lookup, voids, signed events, credential test | Written from Wompi's documentation; not tried with a real account yet |
| Nequi | Push payments, status, cancel, reverse | Needs merchant onboarding with Nequi Conecta; see [Nequi](#nequi) |
| dLocal | Hosted payment page (redirect flow), payment lookup, full and partial refunds, signed notifications | Written from dLocal's documentation; not tried with a real account yet. See [dLocal](#dlocal) |

The library talks to providers and nothing else. Orders, receipts, databases and pages stay in each app.

**Coding agents: read [AGENTS.md](https://github.com/DrTJ/PaymentIntegrationSDK/blob/main/AGENTS.md) first.** It has the
questions to ask the owner, every method, the limits and the finish checklist.

**Every project also needs the super admin payment dashboard** described in
[ADMIN_DASHBOARD.md](https://github.com/DrTJ/PaymentIntegrationSDK/blob/main/ADMIN_DASHBOARD.md): credentials, test and production
switch, payments, refunds, seller balances and more.

## Install it

The package is in GitHub Packages, which asks for a token even to read. The token lives in a `nuget.config` that git
ignores, next to the solution, on every machine that builds (the owner's computer, the server, a Docker build).

Do these steps without asking the owner anything but the token:

1. Copy [`nuget.config.template`](nuget.config.template) to the solution's folder twice: once as
   `nuget.config.template` (committed) and once as `nuget.config` (not committed). If the project already has a
   `nuget.config`, add the `github-drtj` source, mapping and credentials to it instead.
2. Add `nuget.config` to the project's `.gitignore`, and check `git status` does not list it.
3. Add the package:

   ```bash
   dotnet add package RoyaPaymentServices --version 0.5.0
   ```

4. Make the file required: copy [`nuget-config-check.targets`](nuget-config-check.targets) into the solution's folder
   as `Directory.Build.targets` (or merge its target into an existing one) and commit it. Every build and restore then
   stops with a clear message when `nuget.config` is missing or still holds the placeholder, instead of a bare 401.
5. Tell the owner the one thing only they can do, and nothing else:
   *"Create a GitHub token (classic) with only `read:packages`: GitHub → profile picture → Settings → Developer
   settings → Personal access tokens → Tokens (classic) → Generate new token (classic). Paste it in `nuget.config`
   in place of `PASTE_READ_PACKAGES_TOKEN_HERE`, on this computer and on the server."*
   One token works for every project of this account, so if the owner already has one, reuse it.
6. Never read, print, log or commit the token. To check it is filled in without seeing it, run
   `grep -c PASTE_READ_PACKAGES_TOKEN_HERE nuget.config`; `0` means it was replaced.

**Deploy scripts:** a script that copies the project to a server and builds there must stop before it connects when
the file is missing, because the server's build would fail and the app would break. Add this near the top:

```bash
NUGET_CONFIG="path/to/solution/nuget.config"
if [[ ! -f "$NUGET_CONFIG" ]] || grep -q PASTE_READ_PACKAGES_TOKEN_HERE "$NUGET_CONFIG"; then
  echo "ERROR: $NUGET_CONFIG is missing or has no token, so GitHub Packages is not set up." >&2
  echo "The build on the server would fail and the app would break. Copy nuget.config.template and paste a read:packages token." >&2
  exit 1
fi
```

Make sure the copy step does not exclude `nuget.config`.

**Docker:** if the image is built with `COPY` of the solution folder, the `nuget.config` copy goes into the build
stage. Use a multi-stage build so the final image, which only takes the published output, does not contain it.

**Environment variable instead of a file:** put `%GITHUB_PACKAGES_TOKEN%` as the `ClearTextPassword` value and set
that variable on each machine.

In a GitHub Actions workflow of this account, no personal token is needed. Give the job `packages: read`, set
`GITHUB_PACKAGES_TOKEN: ${{ secrets.GITHUB_TOKEN }}` with `%GITHUB_PACKAGES_TOKEN%` in the config, and, if the package is
private, allow that repository in the package's settings under **Manage Actions access**.

**For coding agents:** add the package as above and do not copy this source into a project. Fix the library here, raise
its version and publish it. If the restore fails with 401 or 403, the token is missing or still the placeholder.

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

| Setting, under `Payments:Wompi:Qa` or `:Production` | How it starts, in QA and production |
|---|---|
| `PublicKey` | `pub_test_`, `pub_prod_` |
| `PrivateKey` | `prv_test_`, `prv_prod_` |
| `EventsSecret` | `test_events_`, `prod_events_` |
| `IntegritySecret` | `test_integrity_`, `prod_integrity_` |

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

Then inject `PaymentClients` wherever you need it. The other types are in `RoyaPaymentServices.MercadoPago`,
`RoyaPaymentServices.Wompi` and `RoyaPaymentServices.Nequi`. An app that keeps credentials in its own encrypted table passes them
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

For an order that cannot wait, `MpCheckoutRequest` also takes `ExpiresAt`, `NotificationUrl` and `ExcludedPaymentTypes`
(`ticket` and `atm` are cash, which can take days). `CloseCheckoutAsync` closes the page early.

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

Check the signature too, with the webhook secret of the panel. It keeps strangers from making your app ask Mercado Pago
again and again; the lookup above is still what decides:

<!-- sample: signature -->
```csharp
static bool IsFromMercadoPago(HttpRequest request, string webhookSecret) =>
    MpSignature.IsValid(request.Headers["x-signature"], request.Headers["x-request-id"], request.Query["data.id"], webhookSecret);
```

If a notification may have been lost, `FindPaymentsAsync(reference, token)` lists the payments with your reference.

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
public async Task<string?> RefundAsync(PaymentClients clients, string paymentId, decimal amount, string token, string refundKey, CancellationToken ct)
{
    // Save your own refund first and use its id as the key: sent again, the money goes back once.
    var refund = await clients.MercadoPago().RefundAsync(paymentId, amount, token, refundKey, ct);
    if (refund.Success) return refund.RefundId;
    throw new InvalidOperationException(refund.Refused ? "Mercado Pago refused the refund." : "No clear answer: try again with the same key.");
}
```

Use the token of the account that received the payment. The older `CreateRefundAsync` makes a new refund with every call.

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

## Wompi

Wompi has a payment page too. Every try needs a new reference, also after a rejection.

<!-- sample: wompi -->
```csharp
public string WompiPage(PaymentClients clients, string reference, decimal amount) =>
    clients.Wompi().BuildCheckoutUrl(new WompiCheckoutRequest(reference, amount, DateTimeOffset.UtcNow.AddMinutes(15), "https://example.com/payments/return"));

public async Task<bool> IsPaidWithWompiAsync(PaymentClients clients, string eventBody, string reference, decimal amount, CancellationToken ct)
{
    var news = WompiEvent.Read(eventBody, clients.Options.ActiveWompi.EventsSecret); // Null: not signed by Wompi, answer 401
    if (news?.TransactionId is not { } id) return false;
    var (payment, _) = await clients.Wompi().GetTransactionAsync(id, ct);
    return payment is { Approved: true, Currency: "COP" } && payment.Reference == reference && payment.Amount == amount;
}
```

- In Wompi's panel, set the events address once for QA and once for production.
- The customer returns with `id`, the transaction, in the address. Look it up the same way.
- Saved cards: Wompi's widget takes the card and gives a token, `SaveCardAsync` keeps it, and `ChargeSavedCardAsync` charges it. The steps are
  in [AGENTS.md](AGENTS.md#wompi).
- `VoidAsync` gives back a whole card payment. Other methods, and a part of a payment, only in Wompi's panel.

## dLocal

For payments across Latin America through dLocal's hosted page. Written from dLocal's documentation and tested with fake
answers only: try it in dLocal's sandbox first. The sandbox only accepts requests from IP addresses registered with dLocal.

```csharp
var dlocal = clients.DLocal();
var created = await dlocal.CreatePaymentAsync(new DLocalPaymentRequest(350000, "COP", "CO", order.Id.ToString(), payer.Name, payer.Email)
{
    NotificationUrl = "https://api.example.com/payments/dlocal",
    CallbackUrl = "https://app.example.com/paid",
    IdempotencyKey = order.Id.ToString("N")
});
if (created.Success) return Redirect(created.Payment!.RedirectUrl!);
```

- Settings: `Payments:DLocal:Qa:Login`, `TransKey` and `SecretKey`, and the same under `Production`.
- A notification is real only if `dlocal.IsValidNotification(authorizationHeader, xDateHeader, rawBody)` is true. Then look the
  payment up with `GetPaymentAsync` and compare the amount and `OrderId` with your record. Only `PAID` means paid.
- `RefundAsync(paymentId, amount, currency, idempotencyKey)` gives back all or a part. `PENDING` is normal for cash and bank
  transfers: the result comes later by notification.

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
| 401 or 403 while restoring the package | The token in `nuget.config` is missing, still the placeholder, expired, or lacks `read:packages` |
| `CreateCheckoutAsync` throws | Wrong access token, or `Currency` is not the one of the account's country. `TestConnectionAsync` tells which |
| `GetPaymentAsync` returns no payment | The token belongs to another account: a seller's payment needs that seller's token |
| Wompi's page says that the signature is wrong | The integrity secret is of the other environment, or the address was changed after it was made |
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

### Unreleased (docs only)

- `nuget.config.template` (was `nuget.config.example`) keeps the token in a git-ignored `nuget.config`;
  `nuget-config-check.targets` makes every build require it; "Install it" lists the steps for agents.

### 0.5.0

- Wompi saved cards: `GetAgreementsAsync`, `SaveCardAsync` and `ChargeSavedCardAsync`.
- **Wompi's `TestConnectionAsync` works again.** Wompi closed the address it used on 31 October 2026, so good keys looked wrong.

### 0.4.0

- dLocal: `DLocalClient` with `CreatePaymentAsync` (hosted page), `GetPaymentAsync`, `RefundAsync` and `IsValidNotification`;
  `DLocalSignature`; settings under `Payments:DLocal`; `PaymentClients.DLocal()`.
- Mercado Pago checkout: optional `PendingUrl`, `IdempotencyKey`, `Metadata` and `Currency` on `MpCheckoutRequest`. Without
  them nothing changes.
- `MpSignature.IsValid` lowers an id with letters before checking it, as Mercado Pago signs it.

### 0.3.1

- Mercado Pago gets whole amounts without decimals (35000, not 35000.0), as countries without cents expect. Amounts with
  cents stay as they are: round them in your own app if the country has none.

### 0.3.0

Nothing that existed changed its signature.

- Added Wompi Colombia: `WompiClient`, `WompiEvent` and the `Payments:Wompi` settings.
- Added `RefundAsync`, which can be sent again without giving the money back twice.
- Added `MpSignature`, `FindPaymentsAsync` and `CloseCheckoutAsync`.
- `MpCheckoutRequest` takes an expiry, a notification address and payment types to leave out. A blank `SuccessUrl` sends no
  return addresses.
- `MpPaymentDetails` has `RefundedAmount` and `Method`.
- Checkouts go through the app's `HttpClient`, like every other call, so its timeout applies. Before, they used one shared by
  the whole process.

### 0.2.0

- **Fixed:** the access token of a checkout was kept in a setting shared by the whole process. Two sellers charging at the
  same moment could have a payment created on the wrong account. Each call now carries its own token.
- **Fixed:** Nequi QA and production could share a cached token when they had the same client id.
- **Fixed:** Nequi messages were sent with field names in the wrong case (`requestMessage` for `RequestMessage`).
- Refunds send an idempotency key.
- Added QA and production settings, `AddRoyaPaymentServices`, `GetPaymentAsync`, `TestConnectionAsync` and
  `MpNotification`.
- The source of 0.1.0 was lost. It was recovered from the published package.
