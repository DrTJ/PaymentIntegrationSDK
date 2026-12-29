# Guide for coding agents

Read this before adding `RoyaPaymentServices` to a project. It says what to ask the owner, what the library does and does
not do, and when the work is finished. The step-by-step setup, with code, is in [README.md](README.md).

**The project must also get the super admin payment dashboard described in [ADMIN_DASHBOARD.md](ADMIN_DASHBOARD.md).** It is
part of the integration and not an extra. Read it before you plan the work: it decides where credentials are kept.

If you are here to change the library itself, go to [Changing this library](#changing-this-library).

## 1. Look in the project first

Answer these yourself before asking anyone:

- Is it .NET 8 or later? The library does not support older versions.
- Does it already take payments, or call Mercado Pago, Wompi or Nequi directly? Replace that code; do not run both.
- Where are orders or bookings stored, and what is their unique id? That id is the payment reference.
- Where does the project keep secrets, and how is it deployed?
- Is there a super admin role and an admin area? The payment dashboard goes there.
- Does `nuget.config` already exist? Merge into it; do not overwrite it.

## 2. Ask the owner

Ask only what the project does not answer. Do not guess these.

| Question | Why it matters |
|---|---|
| Which provider: Mercado Pago, Wompi, Nequi, dLocal or several? | Wompi is only for Colombia. Nequi is not ready without onboarding. dLocal is untested with a real account; see [Limits](#5-limits) |
| Which country is the Mercado Pago account in? | It decides `Currency`: COP, ARS, BRL, MXN, CLP, PEN or UYU. A wrong one makes checkout fail |
| Who receives the money: the app, or each seller in their own account? | It decides which token every call uses, and whether sellers must connect |
| If sellers receive it, does the app keep a commission? How much? | `MarketplaceFee`, an amount of money and not a percentage |
| Are refunds needed? Full, partial, and who may make them? | The library sends the refund; the app must control who can ask for it |
| What happens to an order whose payment is pending, rejected or abandoned? | Pending payments are normal with cash and bank transfer |
| What are the public HTTPS addresses for testing and for production? | Return pages, the webhook and the seller connection need them |
| Are the QA credentials saved, and under which setting names? | See the README, step 3 |
| Only the token. Set up the git-ignored `nuget.config` from [`nuget.config.template`](nuget.config.template) yourself (README, "Install it"), then ask the owner to paste a `read:packages` token into it | The package cannot be downloaded without it |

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
9. Build the super admin dashboard of [ADMIN_DASHBOARD.md](ADMIN_DASHBOARD.md). With it, credentials and the environment come
   from the dashboard's saved settings. The `appsettings.json` way in the README is only for trying the library out.

## 4. What the library offers

Namespaces: `RoyaPaymentServices.Configuration`, `RoyaPaymentServices.MercadoPago`, `RoyaPaymentServices.Wompi`,
`RoyaPaymentServices.Nequi`, `RoyaPaymentServices.DLocal`. Every
async method also takes an optional `CancellationToken` last.

### Getting a client

| Call | Result |
|---|---|
| `services.AddRoyaPaymentServices(configuration)` | Registers `PaymentClients` as a singleton and reads the `Payments` section |
| `clients.Options.Problems()` | The settings that are missing, by name. A provider with nothing filled in is off and is not listed |
| `clients.Options.ActiveMercadoPago.AccessToken` | The app's own token for the current environment. Can be null |
| `clients.MercadoPago()`, `clients.Wompi()`, `clients.Nequi()`, `clients.DLocal()` | A client with the credentials of the current environment |
| `clients.MercadoPago(new MercadoPagoOptions { ... })`, `clients.Wompi(new WompiOptions { ... })`, `clients.Nequi(new NequiOptions { ... })` | A client with credentials the app keeps itself. **Set `Currency`** for Mercado Pago: here its default is ARS, not COP. **Set `UseSandbox`** for Wompi and Nequi |

### Mercado Pago

| Method of `MercadoPagoClient` | Returns | When it fails |
|---|---|---|
| `CreateCheckoutAsync(MpCheckoutRequest, accessToken)` | `MpCheckoutResult(RedirectUrl, PreferenceId)` | Throws `MercadoPagoApiException` for a refusal and `MercadoPagoException` without a connection. Neither is a kind of the other: catch both |
| `CloseCheckoutAsync(preferenceId, accessToken)` | Nothing. The page takes no more payments | Throws, like the one above |
| `GetPaymentAsync(paymentId, accessToken)` | `(MpPaymentDetails? Payment, HttpStatusCode? StatusCode)` | `Payment` is null and `StatusCode` says why; throws if there is no connection |
| `TryGetPaymentAsync(paymentId, accessToken)` | `MpPaymentLookup?`, without the amount. Prefer `GetPaymentAsync` | Null |
| `FindPaymentsAsync(externalReference, accessToken)` | `(IReadOnlyList<MpPaymentDetails>? Payments, HttpStatusCode StatusCode)`, newest first | `Payments` is null; throws if there is no connection |
| `RefundAsync(paymentId, amount, accessToken, idempotencyKey)` | `MpRefundResult(RefundId, StatusCode, Error)` with `Success` and `Refused` | Does not throw. Neither `Success` nor `Refused`: send it again with the same key |
| `CreateRefundAsync(paymentId, amount, accessToken)`, older | `(string? RefundId, string? Error)` | `Error` is set; does not throw |
| `BuildAuthorizeUrl(state, redirectUri)` | The page where a seller connects | Null when `ClientId` or `ClientSecret` is missing |
| `ExchangeCodeAsync(code, redirectUri)` | `MpOAuthResult(Success, MercadoPagoUserId, AccessToken, RefreshToken, Error)` | `Success` is false |
| `TestConnectionAsync(accessToken)` | `MpConnectionTest`: `Token` and `Client` are `NotSet`, `Works`, `Refused` or `Unreachable`; also `CurrencyMismatch` | Does not throw for a refused or unreachable provider |
| `MercadoPagoClient.CurrencyForSite(siteId)` | The currency of a country, such as `MCO` → `COP` | Null when unknown |

- `MpCheckoutRequest(Title, Amount, ExternalReference, SuccessUrl, FailureUrl, PayerEmail?, MarketplaceFee?)`, and the optional
  `ExpiresAt`, `NotificationUrl`, `ExcludedPaymentTypes`, `PendingUrl` (else `FailureUrl`), `IdempotencyKey`, `Metadata` and
  `Currency` (else the client's). Whole amounts are sent as 35000, not 35000.0. The library never
  rounds: in a country without cents, round the total in the app first
- `MpPaymentDetails(PaymentId, Status, Amount, Currency, ExternalReference)`, and `Approved`, `RefundedAmount`, `Method`
- `MpNotification.Read(queryId, queryTopic, body)` gives `PaymentId` and `UserId`, the account the payment belongs to.
  Both can be null.
- `MpSignature.IsValid(xSignature, xRequestId, queryDataId, webhookSecret)` says whether Mercado Pago sent it. Use `data.id`
  from the address, not from the body. The secret is not one of the settings: the app keeps it.

### Wompi

| Method of `WompiClient` | Returns | When it fails |
|---|---|---|
| `BuildCheckoutUrl(WompiCheckoutRequest)` | The address of the payment page. Nothing is sent | Throws for a missing key or an amount with more than two decimals |
| `GetTransactionAsync(transactionId)` | `(WompiTransaction? Transaction, HttpStatusCode? StatusCode)` | `Transaction` is null; throws if there is no connection |
| `VoidAsync(transactionId)` | `WompiVoidResult(Success, StatusCode, Error)` and `Refused` | Does not throw. Not certain: read the transaction |
| `GetAgreementsAsync()` | `WompiAgreements?`: the two documents that a customer accepts before a card is saved | Null when the public key is refused; throws if there is no connection |
| `SaveCardAsync(WompiSaveCardRequest)` | `WompiSaveCardResult(Card, StatusCode, Error)`, `Success` and `Refused` | Does not throw |
| `ChargeSavedCardAsync(WompiCardCharge)` | `WompiChargeResult(Transaction, StatusCode, Error)` and `Refused` | Does not throw. No transaction and not refused: the card may be charged, so wait for the event |
| `TestConnectionAsync()` | `WompiConnectionTest(PublicKey, MerchantName)`. Only the public key can be checked | Does not throw |

- `WompiCheckoutRequest(Reference, Amount, ExpiresAt?, RedirectUrl?)`. A new reference for every try.
- **Saved cards.** Put Wompi's widget with `data-widget-operation="tokenize"` in a form of the app's own page: it posts
  `payment_source_token`. The app never sees the card number. Show both documents of `GetAgreementsAsync` with a box to tick,
  then call `SaveCardAsync`. Keep only `Card.Id`, the brand, the last four and the expiry, on the server.
- `WompiCardCharge(Reference, Amount, SavedCardId, CustomerEmail, Installments = 1, Recurring = false)`. The answer is often
  PENDING: read the transaction again or wait for the event before marking the order paid.
- `WompiTransaction(Id, Status, Amount, Currency, Reference, Method)`, and `Approved`, `Voided`. Amounts are in pesos.
- `WompiEvent.Read(body, eventsSecret)` gives `Name` and `TransactionId`, or null when Wompi did not sign it. Use the body
  exactly as it came in.

### dLocal

| Method of `DLocalClient` | Returns | When it fails |
|---|---|---|
| `CreatePaymentAsync(DLocalPaymentRequest)` | `DLocalPaymentResult(Success, Payment, StatusCode, Error)` and `Refused`; the page is `Payment.RedirectUrl` | Does not throw. Neither `Success` nor `Refused`: look the payment up before trying again |
| `GetPaymentAsync(paymentId)` | `(DLocalPayment? Payment, HttpStatusCode? StatusCode)` | `Payment` is null; throws if there is no connection |
| `RefundAsync(paymentId, amount, currency, idempotencyKey, notificationUrl?)` | `DLocalRefundResult(RefundId, Status, StatusCode, Error)` with `Success` and `Refused` | Does not throw. Neither: send it again with the same key |
| `IsValidNotification(authorization, xDate, body)` | Whether dLocal signed it | False |

- `DLocalPaymentRequest(Amount, Currency, Country, OrderId, PayerName, PayerEmail)`, and the optional `PayerDocument`,
  `NotificationUrl`, `CallbackUrl`, `PaymentMethodId`, `Description` and `IdempotencyKey` (42 characters at most).
- `DLocalPayment(Id, Status, Amount, Currency, OrderId)`, and `StatusDetail`, `RedirectUrl`, `Paid`. Only `PAID` means paid.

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
- **Checking the webhook signature by itself.** `MpNotification` does not do it: call `MpSignature` first. Rule 3 is still
  what keeps a false notification from marking an order paid.
- **Setting the webhook address.** Send `NotificationUrl` with the checkout, or set it in the Mercado Pago panel, for
  payments only. Wompi's is only set in its panel.
- **Finding a Wompi payment by reference.** Wompi does not document a search. The transaction id comes with the event or
  with the customer who returns.
- **Deleting a saved card at Wompi.** Wompi documents it only for DaviPlata and Bancolombia. Forget its id in the app: without it
  nobody can charge the card.
- **Refunding a part with Wompi**, or anything that was not a card. Do it in Wompi's panel.
- **Wompi with real keys.** It was written from the documentation and tested with fake answers. Try it in QA first.
- **`merchant_order` notifications.** `Read` lets them through, but the id is an order's and not a payment's, so
  `GetPaymentAsync` does not find it. Answer 200 and wait for the payment notification.
- **Retrying `CreateRefundAsync`.** Every call is a new refund, so a retry could refund the customer twice. Use
  `RefundAsync`.
- **A page for pending payments.** Mercado Pago sends the customer to `FailureUrl` for pending ones too. That page must
  look the payment up and not say it failed.
- **More than one line per checkout.** Send one title and the total.
- **Other Mercado Pago products**, such as subscriptions, card forms and terminals.
- **dLocal with real keys.** It was written from the documentation and tested with fake answers. Its sandbox only accepts
  registered IP addresses. Try it in QA first.
- **Nequi in production.** Its server addresses and the messages for status, cancel and reverse are assumptions until
  Nequi Conecta confirms them. Do not go live with Nequi before testing all of them in QA with real merchant values.

## 6. Finished when

- [ ] The project restores and builds with the package, and no source of this library was copied.
- [ ] The super admin dashboard passes its own checklist in [ADMIN_DASHBOARD.md](ADMIN_DASHBOARD.md#3-finished-when).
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
- When a public method, a setting or a limit changes, update this file, the README and its **Changes** list. A new provider
  also needs its row in `ADMIN_DASHBOARD.md`.
- Raise `Version` in the `.csproj`. Publish only when the owner asks, with the **Publish** workflow.
