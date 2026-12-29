# QBWallet user manual

## 1. Before you start

QBWallet is currently a **test-only preview**, not a service for real money or real cryptocurrency. Do not send real funds to any address shown, enter a real wallet recovery phrase, upload sensitive files, or depend on a listing or drawing as a real transaction.

The app has three main areas: **Wallet**, **Marketplace**, and **Lottery**. Use the navigation at the top to move between them. The marketplace stores test stores and listings; the cart exists only while its page is open. Lotteries and practice-credit balances are saved.

| What you want to do | Current availability |
|---|---|
| Sign up and sign in | Google or Facebook sign-in; a new account is created on first successful sign-in. |
| Create or recover a wallet | Bitcoin **regtest** only, if the test node and Vault are available. |
| View balance or add funds in the app | Not available. |
| Send crypto or pay a merchant | Not available. |
| Create a store, list products, and place orders | Test mode; orders are recorded but no payment or delivery occurs. |
| Upload a listing file | One private, owner-only test file per listing; no buyer delivery. |
| Convert currencies | A manually entered BTC-to-USD estimate only; no conversion or live quote. |
| Play lottery | Shared pools on practice credits that have no value; no money or crypto. |

## 2. Create an account and sign in

You need a Google or Facebook account and an authenticator app that produces six-digit time-based codes. There is no separate QBWallet email/password registration form.

1. Open the QBWallet site supplied by your test administrator.
2. Select **Continue with Google** or **Continue with Facebook** and complete that provider's sign-in and consent screens.
3. If this provider identity has not been used here before, QBWallet creates a test account automatically. Otherwise it signs you into the existing linked account.
4. Complete the authenticator step below. You cannot access the wallet, marketplace, or lottery until it succeeds.

Continue using the same provider for this account. If another provider returns an email already associated with an account, the app may reject the new login and tell you to use the provider already linked. There is no account-linking screen.

### Set up your authenticator

1. On **Verify your authenticator**, if **Set up an authenticator** appears, add an account manually in your authenticator app using the displayed secret. **Show setup URI** provides the same setup information in URI form.
2. Keep the secret and setup URI private. Never send either to support or include them in screenshots or tickets.
3. Enter the current six-digit code and select **Verify and continue**. The wallet page opens on success.
4. On subsequent sign-ins, use the code from the authenticator already enrolled.

If a code fails, check that the authenticator device's time is synchronized and use a current code. An invalid-code response can return you to sign-in; if so, sign in again before retrying. Too many attempts may require waiting about a minute. If you lose your authenticator, restore it using your authenticator provider's own backup if available. QBWallet currently has no self-service MFA reset or recovery-code flow; contact support for escalation rather than sharing secrets.

### Session and sign-out

Select **Sign out** in the top navigation. The access token is kept in browser memory, not as a persistent login: refreshing the page or opening a new tab may require sign-in again. Sessions also expire; sign in and complete MFA again when prompted. Signing out clears this browser's session; it does not provide a server-side session-revocation or account-deletion screen.

### "QBWallet is offline"

A required service is down and nothing can be done in the app until it returns. Leave the page open: it reconnects by itself, or select **Try again**. Anything you were typing is cleared. Afterwards, check whether your last action was saved before repeating it.

## 3. Use a regtest wallet

Regtest is an isolated Bitcoin testing network. Its coins have no real value. Wallet creation and recovery require a connected regtest node and working Vault service; the buttons are disabled if node status is unavailable.

### Create a wallet

1. Open **Wallet** and check **Bitcoin regtest node** shows a connection.
2. Under **Bitcoin wallets**, select **Create regtest**, read the test-only warning, and select **Create wallet**.
3. The app displays a new 24-word English test recovery phrase once. Save it securely in an approved test-secret store if you will test recovery. Anyone with the phrase can control that test wallet.
4. Select **I have saved the phrase** and confirm the prompt. The wallet's regtest address and protection version appear in the list. The phrase is not shown again by the app.

Do not post even a test phrase in tickets, chat, logs, screenshots, or recordings. If you did not save it, the interface cannot redisplay it; ask the test administrator to provision a new test wallet.

### Recover a test wallet

1. Open **Wallet** and select **Recover regtest**.
2. Enter a valid English BIP-39 phrase **created for testing only**, without an additional passphrase, and select **Recover wallet**.
3. A successful recovery adds the derived regtest address to the current account. An invalid phrase is rejected. Recovering a wallet already registered to the same account reports a duplicate.

Recovery derives the first native SegWit regtest address using the app's fixed derivation path. It does not import a transaction history or make any real assets available. A supported phrase used in another test account can derive the same address; this is not a transfer between users.

### Receive, balance, history, and sending

- **Receive** shows registered regtest addresses and a warning. A separate, isolated regtest node may send test coins to such an address for node-level testing, but the app does not show the resulting balance or automatically index the transaction. Never send real coins.
- **Total balance** shows a dash because balance indexing is not implemented. There is no in-app deposit, card funding, bank transfer, or faucet.
- **Transaction history** shows only records already stored for the selected wallet. It is not a live or verified blockchain history.
- **Send** opens an explanation that construction, fees, signing, and broadcast are unavailable. It does not send anything.

### Change stored wallet protection

Under **Upgrade encryption**, choose a wallet and a target algorithm, select **Upgrade protection**, and confirm. On success the listed algorithm and key version change; the wallet's public address remains the same. This re-encrypts the stored test wallet material; it is not a transfer or a new Bitcoin address. If a conflict occurs, refresh, sign in again if required, and retry after checking the current wallet details. Contact support if it fails.

## 4. Browse the marketplace and try the cart

1. Select **Marketplace**. The **Storefront** lists test products and their USD prices and stock.
2. Use **Refresh**, **Previous products**, and **Next products** to browse. An out-of-stock item's **Add to cart** button is disabled.
3. Select **Add to cart** for an available listing. Use **+**, **−**, or **Remove** in **Shopping cart**. The per-product quantity is limited to the displayed stock and 99.
4. The estimated total is displayed in USD. Select **Place test order (no payment)**. One order is created per store and stock is reduced. No money or crypto is taken and nothing is shipped or delivered. You cannot order from your own store.
5. Under **Test orders > My purchases**, check the status or select **Cancel order** while it is still **Placed**; cancelling returns the stock.

If a price or stock level changed, remove the item and add it again. If the order could not be confirmed because of a connection problem, select the button again without changing the cart; it is not ordered twice. Check **My purchases** if you are unsure.

Cart entries reflect the product details loaded when they were added; prices or stock may change elsewhere. The cart is not saved and is cleared when you leave or refresh the marketplace page. A listing is not proof of an actual sale.

### Purchase or pay using crypto

There is **no payment, crypto-payment, or buyer-delivery flow**; a test order is not a purchase. Do not send crypto outside the app in response to a preview listing. Contact support if a user or listing asks for real payment.

## 5. Create and manage a test store

1. On **Marketplace**, find **Your store and inventory**.
2. If you do not have a store, enter a nonblank **Store name** of up to 100 characters and an optional **Description** of up to 2,000 characters, then select **Create store**. Each account can create one store.
3. Under **Add product**, enter a nonblank name (up to 120 characters), a USD price from `0.01` to `9999999.99` with at most two decimal places, a whole-number stock from `0` to `1000000`, and an optional description of up to 4,000 characters.
4. Select **Add product**. Your listing appears in inventory and in the test storefront. Stock `0` makes it unavailable to add to a cart.
5. In **Inventory**, use **Edit** and **Save changes** or **Cancel edit**. Use **Remove** and confirm to delete a product and its private file. Use **Refresh inventory** and the inventory paging controls as needed.

Store and product changes persist in the test database. Store editing/deletion and multiple stores per account are not available in the interface. If the app says a product changed elsewhere, refresh inventory, review the latest details, and retry rather than overwriting another edit.

### Manage your sales

Under **Test orders > My sales**, see the current platform commission, active orders, gross sales, platform fees and net to you. For a **Placed** order, select **Mark fulfilled** or **Cancel order**; cancelling returns the stock. These figures are test records, not money owed to you.

### Attach a private file

1. In the product's inventory row, select **Upload file** and choose a nonempty file of at most **2,000,000 bytes**. Only one file is stored per product; uploading another replaces it.
2. The owner can use **Download private file** or **Remove private file**. Removal requires confirmation. Buyers cannot access this file, and it is not delivered as part of a purchase.
3. Uploads are limited to five per minute per account. If an upload fails, check size, wait if rate-limited, refresh inventory, and retry.

Files are not malware-scanned. Use harmless, non-sensitive test files only and follow your organization's file-handling rules. A filename must be valid and at most 120 characters after sanitization.

## 6. Estimate a BTC-to-USD amount

At the bottom of **Marketplace**, find **Manual BTC conversion estimate**.

1. Enter a Bitcoin amount from `0` through `21000000`, using at most eight decimal places.
2. Enter a positive **USD per BTC** rate up to `999999999.99`, using at most two decimal places. Enter numbers without currency symbols or commas. Supply your own rate; the app does not retrieve one.
3. The app shows an estimate rounded to the nearest US cent. For example, `0.00000001` BTC at `500000` USD per BTC displays `$0.01`.

This calculator does not change any balance, trade BTC for USD, convert one cryptocurrency into another, quote fees, or execute an exchange.

## 7. Play a pooled lottery (practice credits)

Practice credits have no cash or cryptocurrency value and cannot be bought or withdrawn. You start with 1,000 (your administrator can change this).

Select **Lottery**, read the disclaimer, and tick **I am 18 or older and I accept this disclaimer**. Buying and creating stay disabled until you do.

### Join a pool

1. Under **Open lotteries**, check the pool, ticket price, tickets sold, per-player limit, prizes and commission.
2. Enter the number of **Tickets** and select **Buy for …**. Your ticket numbers appear on the card. Tickets cannot be returned individually.

### Start a pool

1. Under **Start a lottery**, enter a title, ticket price, number of tickets (2 to 1,000) and maximum tickets per player. The pool is price × tickets and cannot exceed the maximum shown.
2. Choose a **Prize structure**: winner takes all, 70/30, 60/30/10, or **Custom**. Type one percentage per place, up to 10 places, totalling 100. The page previews each prize.
3. Select **Create lottery**. You do not get a ticket automatically. You can have five open lotteries.

### The draw

The pool draws by itself when the last ticket is sold. Each winning ticket wins one prize; if you hold several tickets you can win more than one. The platform's commission is deducted from each prize and the rest is added to your credits. Select **Refresh** to see changes made by other players, then find results under **My finished lotteries**.

Select **Verify draw** to check the winning tickets against the seed. The seed hash is shown before the draw, so you can note it and compare.

### Cancel and refund

The creator can select **Cancel and refund** before a pool fills. If a pool is still open after its expiry period (30 days by default), any ticket holder can cancel it. All tickets are refunded in full.

## 8. Get help safely

Tell support the page, action, approximate time, exact error text, browser/device, and whether the issue is repeatable. Redact personal data and use only approved support channels. **Never send recovery phrases, MFA codes or secrets, setup URIs, access tokens, passwords, Vault credentials, private files, or screenshots containing them.**

If sign-in fails, retry the same identity provider. If wallet creation is disabled, ask support to check the regtest node. If marketplace content fails to load, report it rather than repeatedly submitting changes. If you lose your authenticator or see that your account is suspended, contact support: an administrator can reset your authenticator after checking your identity. A banner under the menu carries announcements and notices about paused features. Support cannot complete a real payment, recover a missing phrase, or turn practice credits into money or crypto.
