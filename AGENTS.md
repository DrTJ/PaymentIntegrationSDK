# Guide for coding agents

Read this before adding `RoyaPaymentServices` to a project. It says what to ask the owner, what the library does and does
not do, and when the work is finished. The step-by-step setup, with code, is in [README.md](README.md).

If you are here to change the library itself, go to [Changing this library](#changing-this-library).

## 1. Look in the project first

Answer these yourself before asking anyone:

- Is it .NET 8 or later? The library does not support older versions.
- Does it already take payments, or call Mercado Pago or Nequi directly? Replace that code; do not run both.
- Where are orders or bookings stored, and what is their unique id? That id is the payment reference.
- Where does the project keep secrets, and how is it deployed?
- Does `nuget.config` already exist? Merge into it; do not overwrite it.

## 2. Ask the owner

Ask only what the project does not answer. Do not guess these.

| Question | Why it matters |
|---|---|
| Which provider: Mercado Pago, Nequi or both? | Nequi is not ready without onboarding; see [Limits](#5-limits) |
| Which country is the Mercado Pago account in? | It decides `Currency`: COP, ARS, BRL, MXN, CLP, PEN or UYU. A wrong one makes checkout fail |
| Who receives the money: the app, or each seller in their own account? | It decides which token every call uses, and whether sellers must connect |
| If sellers receive it, does the app keep a commission? How much? | `MarketplaceFee`, an amount of money and not a percentage |
| Are refunds needed? Full, partial, and who may make them? | The library sends the refund; the app must control who can ask for it |
| What happens to an order whose payment is pending, rejected or abandoned? | Pending payments are normal with cash and bank transfer |
| What are the public HTTPS addresses for testing and for production? | Return pages, the webhook and the seller connection need them |
| Are the QA credentials saved, and under which setting names? | See the README, step 3 |
| Is `GITHUB_PACKAGES_TOKEN` set on this computer, in CI and on the server? | The package cannot be downloaded without it |

**Never ask for a secret in chat, and never print, log or commit one.** Ask the owner to save it, and give the exact
command or setting name. To see whether settings are missing, call `Options.Problems()`, which never shows a value.

## 3. Rules

1. Work in QA. Set `Environment` to `Production` only when the owner says so.
2. Save the order, with its reference and amount, before creating the checkout.
3. Mark an order paid only after `GetPaymentAsync` says `Approved` **and** the reference, amount and currency match your
   record. The return page and the webhook are only hints.
4. Make that step safe to repeat. The return page and several webhooks can arrive together.
5. Use the token of the account that received the money, for lookups and for refunds. Save with each order which account
   that was.
6. Store sellers' access and refresh tokens encrypted.
7. Do not set `MercadoPagoConfig.AccessToken`. It is shared by the whole process and can send money to the wrong seller.
8. Do not copy this source into the project.

## 4. What the library offers

Namespaces: `RoyaPaymentServices.Configuration`, `RoyaPaymentServices.MercadoPago`, `RoyaPaymentServices.Nequi`. Every
async method also takes an optional `CancellationToken` last.

### Getting a client

| Call | Result |
|---|---|
| `services.AddRoyaPaymentServices(configuration)` | Registers `PaymentClients` as a singleton and reads the `Payments` section |
| `clients.Options.Problems()` | The settings that are missing, by name. A provider with nothing filled in is off and is not listed |
| `clients.Options.ActiveMercadoPago.AccessToken` | The app's own token for the current environment. Can be null |
| `clients.MercadoPago()`, `clients.Nequi()` | A client with the credentials of the current environment |
| `clients.MercadoPago(new MercadoPagoOptions { ... })`, `clients.Nequi(new NequiOptions { ... })` | A client with credentials the app keeps itself. **Set `Currency`**: here its default is ARS, not COP |

### Mercado Pago

| Method of `MercadoPagoClient` | Returns | When it fails |
|---|---|---|
| `CreateCheckoutAsync(MpCheckoutRequest, accessToken)` | `MpCheckoutResult(RedirectUrl, PreferenceId)` | Throws |
| `GetPaymentAsync(paymentId, accessToken)` | `(MpPaymentDetails? Payment, HttpStatusCode? StatusCode)` | `Payment` is null and `StatusCode` says why; throws if there is no connection |
| `TryGetPaymentAsync(paymentId, accessToken)` | `MpPaymentLookup?`, without the amount. Prefer `GetPaymentAsync` | Null |
| `CreateRefundAsync(paymentId, amount, accessToken)` | `(string? RefundId, string? Error)` | `Error` is set; does not throw |
| `BuildAuthorizeUrl(state, redirectUri)` | The page where a seller connects | Null when `ClientId` or `ClientSecret` is missing |
| `ExchangeCodeAsync(code, redirectUri)` | `MpOAuthResult(Success, MercadoPagoUserId, AccessToken, RefreshToken, Error)` | `Success` is false |
| `TestConnectionAsync(accessToken)` | `MpConnectionTest`: `Token` and `Client` are `NotSet`, `Works`, `Refused` or `Unreachable`; also `CurrencyMismatch` | Does not throw for a refused or unreachable provider |
| `MercadoPagoClient.CurrencyForSite(siteId)` | The currency of a country, such as `MCO` → `COP` | Null when unknown |

- `MpCheckoutRequest(Title, Amount, ExternalReference, SuccessUrl, FailureUrl, PayerEmail?, MarketplaceFee?)`
- `MpPaymentDetails(PaymentId, Status, Amount, Currency, ExternalReference)`, and `Approved`
- `MpNotification.Read(queryId, queryTopic, body)` gives `PaymentId` and `UserId`, the account the payment belongs to.
  Both can be null.

### Nequi

No method throws for a refused request: check `Success`, then `ErrorCode` and `ErrorMessage`.

| Method of `NequiClient` | Returns |
|---|---|
| `RequestPushPaymentAsync(NequiPushPaymentRequest)` | `NequiPushPaymentResult(Success, TransactionId, ErrorCode, ErrorMessage)` |
| `GetPaymentStatusAsync(transactionId, phoneNumber)` | `NequiPaymentStatusResult(Success, State, RawStatus, ErrorCode, ErrorMessage)` |
| `CancelPushPaymentAsync(transactionId, phoneNumber)` | `NequiResult(Success, ErrorCode, ErrorMessage)` |
| `ReverseTransactionAsync(transactionId)` | `NequiResult`. Reverses the whole payment |

- `NequiPushPaymentRequest(PhoneNumber, Value, Reference1, Reference2?, Reference3?)`. References are cut at 45 characters
  and must not have special characters. The customer sees `Reference1`.
- `State` is `Pending`, `Approved`, `Rejected`, `Cancelled` or `Unknown`. Only `Approved` means paid. Treat `Unknown` as
  not decided, and log `RawStatus`.
- `ErrorCode` is `not_configured`, `no_token`, `http_error` or `no_transaction_id`. After `http_error` the customer may
  still have received the request, so do not send another without checking.

## 5. Limits

The library does **not** do these. Handle them in the app, or tell the owner.

- **Refreshing seller tokens.** A seller's token expires, and the library saves neither its expiry date nor renews it. The
  app must renew it with Mercado Pago's `/oauth/token` and `refresh_token`, or ask the seller to connect again. When a
  seller's lookup answers 401, this is the likely cause.
- **Checking the webhook signature.** `MpNotification` does not check Mercado Pago's `x-signature`. Rule 3 is what keeps
  a false notification from marking an order paid.
- **Setting the webhook address.** It is not sent with the checkout. Set it in the Mercado Pago panel, for payments only.
- **`merchant_order` notifications.** `Read` lets them through, but the id is an order's and not a payment's, so
  `GetPaymentAsync` does not find it. Answer 200 and wait for the payment notification.
- **Retrying a refund safely.** Every call to `CreateRefundAsync` is a new refund. If it fails without a clear answer,
  check the payment in Mercado Pago before calling again, or the customer could be refunded twice.
- **A page for pending payments.** Mercado Pago sends the customer to `FailureUrl` for pending ones too. That page must
  look the payment up and not say it failed.
- **More than one line per checkout.** Send one title and the total.
- **Other Mercado Pago products**, such as subscriptions, card forms and terminals.
- **Nequi in production.** Its server addresses and the messages for status, cancel and reverse are assumptions until
  Nequi Conecta confirms them. Do not go live with Nequi before testing all of them in QA with real merchant values.

## 6. Finished when

- [ ] The project restores and builds with the package, and no source of this library was copied.
- [ ] `Problems()` returns nothing in QA.
- [ ] `TestConnectionAsync` says `Works` and `CurrencyMismatch` is false.
- [ ] In QA, an approved, a rejected and a pending payment each leave the order in the right state.
- [ ] The same webhook sent twice changes the order once.
- [ ] A payment with another amount or reference does not mark the order paid.
- [ ] A refund works, if the project needs refunds.
- [ ] With several sellers, two charges at the same moment reach the right accounts.
- [ ] No credential is in the code, the logs or git.
- [ ] The owner was told what was not tested, and which steps are theirs: credentials, panel settings and going live.

## Changing this library

- Run `dotnet test`. Tests use fake HTTP and must never contact a provider.
- This repository is public: no credentials, customer data or real payment ids, not even in tests.
- Pass access tokens to each call. Never keep one in a static or shared setting.
- Keep app matters out: orders, databases and pages belong to each project.
- When a public method, a setting or a limit changes, update this file, the README and its **Changes** list.
- Raise `Version` in the `.csproj`. Publish only when the owner asks, with the **Publish** workflow.
