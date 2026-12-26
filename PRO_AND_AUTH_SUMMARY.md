# Accounts, cloud history and Pro: what it took

## The goal

Three language apps (nalelu, HanDrills and Navika) were to get:

- One account that works in all three apps.
- Practice history saved online, so progress survives a new phone and the AI coach can learn from it.
- A paid "Pro" upgrade in each app that removes ads and unlocks the extras.
- A way for users to wipe their data or delete their account, which both app stores require.

That sounds like one feature. It turned out to be about ten separate systems, owned by different companies, that all have to agree with each other before a single purchase can go through.

## Why it took so long

### Every piece lives in a different place

- Each app exists twice: once on the App Store and once on Google Play. Three apps means six store listings, each set up by hand.
- Logins, payments, the database, the server and the AI coach are each run by a different company, with its own website, account, settings and rules.
- None of these services set each other up. The same information (app names, IDs, web addresses, keys) has to be copied between them, and one typo breaks the chain.

### Logging in

- The first login system (Microsoft's) could not easily give one account across three apps. It was replaced with a different provider, which meant redoing the login work.
- "Sign in with Google" needs its own setup in Google's developer console, and Google asks for proof that you own your website before it shows your app's name and logo. That proof takes about a day to be recognized, then several more days to be reviewed.
- Apple requires any app that offers Google sign-in to also offer "Sign in with Apple". That is a second setup in Apple's developer portal, with its own keys and its own website registration.
- Several of these keys can be downloaded only once. Lose one and you start that step over.

### Selling a subscription

- The App Store and Google Play each need to know exactly which subscription options exist (here, monthly and yearly, for each app).
- Each store sets the prices, country by country, so prices can differ between platforms. Each store also needs its own description, legal text and review screenshots for every option.
- Apple won't review a first subscription on its own: it has to go with a new version of the app. So the subscriptions can't be approved until the apps are ready to release.
- Apple wants a screenshot of the purchase screen before it reviews the subscription, but the purchase screen only works once the subscriptions are set up. Each side waits on the other.
- RevenueCat handles the purchase flow (the page in the app where you pick a plan and pay), but it has to be designed by hand to look like each app, in each language.
- RevenueCat imports the subscription options from the stores, but it doesn't set any prices. It also needs its own special access to each store, which is another set of keys and permissions to create.
- One mistyped app name in one of those connections showed up only as a vague "server error". Finding it took a while.
- Halfway through, we decided Pro should be bought per app instead of once for all three. That meant three separate RevenueCat projects instead of one, and reworking the parts already built.
- We also wanted people to be able to buy Pro before making an account, and still keep it once they make one. That added another round of work on the server and in the apps.

### Saving history online

- Practice results used to live only on the phone. They now go to an online database, and the apps have to merge the phone's history with the online history without losing or doubling anything.
- The AI coach now reads that history to give personal advice, which needed its own rework and cost limits so the AI bill can't run away.
- Deleting an account must remove the person everywhere: our database, the login provider, and the payment records in each app's RevenueCat project. That's four separate deletions that all have to succeed.

### Server and hosting

- The new server crashed on its first deploy because one setting was written in a format it didn't accept. While crashing, it used up the free hosting plan's daily allowance, so the site was locked until the next day and the fix couldn't even be tested until then.
- A switch keeps cloud history free for everyone until Pro can actually be bought in all three apps, so no user loses a feature while the stores are still reviewing.

### Legal, tax and paperwork

- Selling from Spain raised VAT questions. The stores collect and pay the VAT on each sale, but there are still registrations and filings to do locally, which need a tax advisor.
- The old privacy policy said the apps collect no data. It was rewritten to cover accounts, cloud history, the AI coach, payments and how to delete your data.
- Paid subscriptions need Terms of Use. Apple's standard terms are used rather than writing our own.
- Each store has paid-app agreements, banking and tax forms to complete before it will sell anything.

### Privacy forms and store review

- Both stores make you declare, item by item, every kind of data the app collects (email, name, practice history, coach answers, purchases), what it's used for, and whether it's tied to the person. The two stores use different forms with different categories and wording, so the same answers have to be translated twice for each of the three apps.
- The ad library collects data too (device identifiers, approximate location, usage and crash data). That has to be declared even though we never see it.
- Google also requires a web page where people can ask to delete their account without opening the app.
- Because part of the app sits behind a login, both stores' reviewers need a working test account. Reviewers often try "Delete account", which deletes that test account, so it has to exist again before every submission. A small script now recreates it automatically.

## Where it stands

Everything is built and tested: login across all three apps, cloud history, the AI coach with history, Pro purchases, and data deletion. What remains is release work:

- final server settings
- submitting the three app versions together with their subscriptions for store review
- a test purchase on a real phone
- turning on "history for Pro only" once all three apps can sell Pro
