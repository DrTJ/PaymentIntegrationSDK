# Super admin payment dashboard

Every project that uses `RoyaPaymentServices` must give its super admins the controls below. They come from TuTurno, the
first project built with this library, so that a super admin has the same control in every project. The owner requires it:
taking payments without this dashboard is not finished work.

The library has no pages. Build them in the project, with its own design, languages and admin area. TuTurno's code is
private; this file is everything you need.

**What may be left out:** only a part whose subject the project does not have, for example seller balances where nobody
sells but the app. Tell the owner which parts you leave out and why, before you start.

## 1. The screens

| Screen | Needed when |
|---|---|
| [Payment settings](#payment-settings) | Always |
| [Payments](#payments) | Always |
| [Orders and refunds](#orders-and-refunds) | Always |
| [Revenue](#revenue) | Always |
| [Providers by country](#providers-by-country) | The project works in several countries, or has several providers |
| [Payment options](#payment-options) | Sellers receive customers' payments |
| [Seller balances](#seller-balances) | The app receives money that belongs to a seller |
| [Disputes](#disputes) | Customers can complain about an order |

Only the super admin role opens them, checked on the server for every page and every action. Put them together in the
admin menu.

### Payment settings

One tab for each provider. A super admin sets up and switches a provider here, without a developer or a new release.

- **A Production switch.** On: real payments. Off: test mode. Always show which one is live. It takes effect when saved, with
  no restart.
- **Two sets of credentials, side by side:** production and test. Both stay saved, so switching never means copying keys.
  Mark the one in use.
- **Secret fields never show their value.** They say only "configured". Leaving one blank keeps the saved value.
- **State at a glance:** ready or not ready, for the app's own charges and for connecting sellers. For Mercado Pago, the
  first needs `AccessToken`; the second needs `ClientId` and `ClientSecret`.
- **Currency**, for Mercado Pago, chosen from the ones the library knows.
- **Test connection.** Checks the saved credentials of the live set and charges nothing. Say what happened to each one: works,
  not set, refused (copy it again) or provider not reachable. Show the account and country, and warn when the currency
  is not the country's.
- **Make a test payment.** Opens the provider's page for a small amount. **Refuse it in production mode**, on the server
  too. Its reference must match no order, so nothing is marked paid. On return, look the payment up and show the result;
  do not trust the address.
- **A step-by-step guide** inside the dashboard: where each value is in the provider's panel and which field it goes in, in
  the provider's own words. Show this site's webhook address and seller return address, each with a copy button.

| Provider | Fields of each set | Test buttons |
|---|---|---|
| Mercado Pago | Client ID, Client Secret, Access Token, webhook secret | `TestConnectionAsync(token)`; test payment with `CreateCheckoutAsync` |
| Wompi | Public key, private key, events secret, integrity secret | `TestConnectionAsync()`, which checks only the public key: say so. Test payment with `BuildCheckoutUrl` |
| Nequi | Client ID, Client Secret, API key, merchant code, channel, header client id, service region, service version | `GetAccessTokenAsync()`: null means refused. Show "waiting for Nequi" while the last four are empty |
| dLocal | Login, trans key, secret key | No credential check exists without a payment: say so. Test payment with `CreatePaymentAsync` in the sandbox |

Show a tab only for the providers the project uses.

### Payments

Every payment, newest first: number, what it was for, amount and currency, status, provider, reference and date. Filter by
status and by purpose.

A super admin can also add, correct or delete a record by hand, for cases the provider cannot tell. Ask for confirmation
before a delete. Record who changed it, when, the old values and the reason. Say on the page that a manual change moves no
money: giving money back is a refund.

### Orders and refunds

Orders of every seller, filtered by seller and status. The page of an order shows its payment and has a **Refund** button.

- Ask for confirmation, with the amount and who gets it.
- Refund with the token of the account that received the payment.
- Save the refund first and use its id as the key of `RefundAsync`. Then a second click or a retry gives the money back
  once.
- Only after `Success`: mark the order refunded, restore the stock or free the booking, and tell the customer.
- `Refused`: show the reason and change nothing. Neither of the two: say it is not certain, and offer to try again with
  the same key.
- Wompi can only give back a whole card payment (`VoidAsync`). For the rest, send the admin to Wompi's panel.

### Revenue

Totals of approved payments by kind (for example subscriptions, orders, commission), and for a period and a seller. Never
add different currencies together, and never count test payments.

### Providers by country

For each country and provider, two switches: **for sellers' charges** and **for the app's own charges**. Checkout offers only
what is on. In TuTurno, Mercado Pago is on where nothing was saved, and Nequi is off until someone turns it on. Do the same:
a new provider starts off.

### Payment options

The ways a customer can pay a seller. TuTurno has two:

- **On the seller's account:** the seller connected their own Mercado Pago and gets the money directly.
- **Through the app:** the app's account gets the money, and the amount is added to the seller's balance.

For each option the super admin sets the default, **on** or **off**, and whether **sellers can change it**. For one seller,
the super admin can choose **always on**, **always off** or **no override**. Show the default, the seller's choice and the
result together. The order of decision is:

1. the super admin's choice for that seller;
2. the seller's own choice, only while sellers can change that option;
3. the default.

An option that is on but cannot work, because the seller connected no account, is not offered to customers.

### Seller balances

What the app owes each seller, with a ledger under it: date, seller, amount, reason, note and who did it.

- An approved payment through the app adds a line. A refund of it takes the same amount away.
- **Record payout** takes an amount and a note, and subtracts it. It only writes down a transfer made elsewhere: say so on
  the page. Refuse zero, negative amounts and more than is owed.
- The balance is always the sum of its lines. Correct a mistake with a new line; never edit or delete one.

### Disputes

A list filtered by state, and a page with the order, what the customer sent as evidence, a note from the admin and the new
state. The admin can refund from here, under the same rules as above. Tell the customer and the seller about the note.

## 2. How to build it

### Where the credentials live

In the project's database, encrypted, and not in `appsettings.json`: super admins must be able to change them. Use ASP.NET
Core Data Protection or what the project already uses. **Keep the encryption keys outside the container and in the backup.**
If they are lost with a new release, no saved credential can be read again.

Keep one settings row with, for each provider, the Production switch and both sets. Read it for each request, or clear the
cache on save. Turn it into the library's own settings, and the library picks the right set:

<!-- sample: dashboard -->
```csharp
// MpRow stands for your own settings row. Open() decrypts; it returns null for an empty field.
public static PaymentOptions ToPaymentOptions(MpRow row, Func<string?, string?> open) => new()
{
    Environment = row.Production ? PaymentEnvironment.Production : PaymentEnvironment.Qa,
    MercadoPago = new MercadoPagoSettings
    {
        Currency = row.Currency,
        Production = new() { AccessToken = open(row.AccessToken), ClientId = row.ClientId, ClientSecret = open(row.ClientSecret) },
        Qa = new() { AccessToken = open(row.TestAccessToken), ClientId = row.TestClientId, ClientSecret = open(row.TestClientSecret) }
    }
};

public static async Task<MpConnectionTest> TestAsync(PaymentClients clients, PaymentOptions saved, CancellationToken ct)
{
    var active = saved.ActiveMercadoPago;
    var client = clients.MercadoPago(active.ToOptions(saved.MercadoPago.Currency));
    return await client.TestConnectionAsync(active.AccessToken, ct);
}
```

Then:

- Everything that pays uses these saved settings: checkout, webhook, refund, lookup and seller connection. With this
  dashboard, `clients.MercadoPago()` without arguments is wrong, because it reads `appsettings.json`. So is `clients.Options`.
- `saved.Problems()` gives what is missing in the live set, by name and without values. Show it in the settings.
- Each provider has its own switch, so make one `PaymentOptions` for each provider.
- Save with every payment whether it was a test and which account received it. After the switch changes, older payments are
  still looked up and refunded with the set and the account they were made with.

### One place that marks things paid

Before sending the customer away, save a payment intent: reference (unique), amount, currency, provider, what it is for,
the seller, which account receives it, and test or real. The return page, the webhook and any waiting page all call the same
method, which:

1. finds the intent by its reference;
2. looks the payment up at the provider with the right token;
3. checks approved, reference, amount and currency;
4. in one database transaction, checks that the intent is not confirmed yet, marks it, and applies what was bought.

The dashboard reads what this method wrote. A webhook alone never changes anything.

### Rules for every action

- Use POST with an anti-forgery token, and ask for confirmation when money moves or a record is deleted.
- Write to a log who did what and when: credentials changed (never the value), the Production switch, manual payment
  changes, refunds, payouts and overrides.
- Turning Production on asks for confirmation, and says which credentials are missing.
- Never put a secret, or an answer that contains one, on a page or in a log.
- Show dates in the admin's time zone and amounts with their currency.

## 3. Finished when

- [ ] Every screen marked "Always", and every other one that applies, exists and is in the admin menu.
- [ ] Someone who is not a super admin gets nothing from any of these addresses, also when sending the form directly.
- [ ] A super admin can go from nothing to a working test payment with only the dashboard and its guide.
- [ ] Switching between test and production needs no copying, no release and no restart.
- [ ] A saved secret appears nowhere: not on the page, in its source, or in the logs. Saving with a blank field keeps it.
- [ ] Saved credentials still work after a new release.
- [ ] The test payment is refused in production mode, and marks nothing paid.
- [ ] Clicking Refund twice gives the money back once.
- [ ] The balance of every seller equals the sum of its lines, also after a refund and a payout.
- [ ] A super admin's choice for one seller wins over the seller's own.
- [ ] Automatic tests cover access, blank secrets, refunds, balances and the order of decision.
- [ ] The owner got a list of what was left out and what was not tested.
