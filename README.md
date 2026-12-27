# Payment Integration SDK

Payment provider clients for .NET 8, shared by Roya Pajoohesh projects. The package is `RoyaPaymentServices`.

| Provider | What it does | State |
|---|---|---|
| Mercado Pago | Checkout Pro, seller connect (OAuth), refunds, payment lookup, webhook reading, credential test | In use |
| Nequi | Push payments, status, cancel, reverse | Needs merchant onboarding with Nequi Conecta; see [Nequi](#nequi) |

The library talks to providers and nothing else. Orders, receipts, databases and pages stay in each app.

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

## Use it

```csharp
builder.Services.AddRoyaPaymentServices(builder.Configuration);
```

```csharp
public sealed class Checkout(PaymentClients clients)
{
    public async Task<string> StartAsync(string sellerToken, CancellationToken ct)
    {
        var result = await clients.MercadoPago().CreateCheckoutAsync(
            new MpCheckoutRequest("Haircut", 25000, "appointment-1", "https://example.com/ok", "https://example.com/failed"),
            sellerToken, ct);
        return result.RedirectUrl;
    }
}
```

An app that keeps credentials in its own encrypted table passes them itself: `clients.MercadoPago(options)`.

**Never trust the return page or a webhook alone.** Anyone can open those addresses. Fetch the payment with
`GetPaymentAsync`, then compare its amount and reference with your own record before marking anything paid.

## QA and production

Both credential sets stay saved, and one setting picks which is in use. The default is QA.

```json
{ "Payments": { "Environment": "Qa" } }
```

[`appsettings.example.json`](appsettings.example.json) lists every setting. `PaymentOptions.Problems()` names what is
missing for the environment in use, without showing any value.

### Credentials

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

## Nequi

Nequi Conecta gives these values during onboarding. Until then, these parts are assumptions and must be confirmed in QA:

- the addresses of the sandbox and production servers;
- the field names for status, cancel and reverse.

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
