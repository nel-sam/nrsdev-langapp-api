# Introduction
The backend API for my suite of Language apps; [nalelu](https://github.com/nel-sam/nalelu) (Japanese), [HanDrills](https://github.com/nel-sam/handrills) (Korean), and [Navika](https://github.com/nel-sam/navika) (Serbian/Croatian). This API is in its infancy and thus I have purposely chosen lightweight tech and design options. As the project grows and the need presents itself, I will upgrade to bigger options. The API is currently powered by the following technologies:
1.	ASP .Net Core 10
2.	PostgreSQL with pgvector, hosted on Neon (see Database below)
3.	Dapper
4.	Clerk (OAuth 2.0 / OIDC), with email, Google and Apple sign-in
5.	Azure Foundry and Azure OpenAI: LLM is used for the Coach feature which analyzes quiz results and provides input (currently only on the nalelu app). RAG implementation (WIP) to look at the users history in the app and provide context when coaching the user on next steps in the language.

## Database

Production runs on **Neon** (https://neon.tech), free tier: serverless Postgres with the pgvector extension. It scales to zero when idle, so the first request after a quiet period waits about a second while it wakes up.

- Neon account: signed in with the account email; project `nrsdev_langapps_pgdb` (id `tiny-star-52928816`), Postgres 18, region `aws-eu-central-1` (Frankfurt). Branches: `production` (App Service) and `dev` (local user secrets and the DB tests).
- The App Service reads the connection string from the application setting `ConnectionStrings__Postgres`. Use Neon's **pooled** connection string (host contains `-pooler`) with `SSL Mode=Require`.
- The schema is created and upgraded at startup by DbUp from the scripts in `Data/Migrations` (embedded in the assembly). DbUp records what ran in the `schemaversions` table. Never edit a script that has run in production: add a new, higher-numbered one.
- Moving off Neon later (paid plan, or Azure Database for PostgreSQL Flexible Server) is a `pg_dump` / `pg_restore` and a new connection string. No code changes.

Local development uses Postgres with pgvector, matching `appsettings.Development.json`:

```sh
docker run -d --name langapps-db -p 5432:5432 -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=langapps pgvector/pgvector:pg17
```

The repository tests in `nrsdev-langapp-api.Tests/PostgresRepositoryTests.cs` run only when `LANGAPP_TEST_POSTGRES` holds a connection string to such a database. Each test creates and drops its own schema.

## Accounts, history and limits

- `Features:AuthEnabled` is the kill switch for accounts. When `false`, the API ignores bearer tokens, `/api/config` returns `enableAuth: false`, the apps run as Free, and the account, history and billing routes return 503.
- `Features:RequireProForHistory`: when `true`, only users with Pro in the calling app keep history on the server (drill sync, saved coach answers, coaching that uses them). Others keep it on the phone.
- Accounts are in **Clerk**, application `nrsdev-langapps`, shared by all three apps so one person is one user everywhere. Each app is an OAuth application in it (public client, PKCE) and signs in through the browser with flutter_appauth.
- `Authentication:Authority` is the Clerk instance's Frontend API URL. Dev: `https://usable-toucan-5530.clerk.accounts.dev` (in `appsettings.Development.json`). Production: `https://clerk.nelsonsamayoa.com`, set as the App Service setting `Authentication__Authority`. The apps use the production instance unless run with `--dart-define=CLERK_DEV=true`, which goes with a local API. The API accepts only OAuth access tokens (`typ: at+jwt`).
- Users are keyed by the Clerk user id (the token's `sub`). Pro is bought per app (table `user_pro`): Pro in nalelu doesn't unlock HanDrills or Navika. `GET /api/me?app=` returns Pro and `historySync` for that app. A new user's email and name are read once from Clerk's `/oauth/userinfo`, with the caller's own token.
- `Llm:*` sets the coach's cost limits: daily analyses per Free, Pro and anonymous user, anonymous calls per IP per hour, and a global daily token budget.
- Each app has its own RevenueCat project. Each project's webhook posts to `POST /api/billing/revenuecat/{app}` (`nalelu`, `handrills`, `navika`), with the Authorization header `Billing:RevenueCatWebhookAuth`, the same value in all three projects. Pro bought before logging in reaches the webhook under an anonymous RevenueCat id, which the API skips; after the login the app calls `POST /api/me/pro/refresh?app=`, which reads the customer's active entitlements through RevenueCat's v2 API (the same project id and secret key as account deletion) and saves Pro.
- `AccountDeletion:ClerkSecretKey` is the Clerk secret key (`sk_...`), used by `DELETE /api/me` to delete the Clerk user. `AccountDeletion:RevenueCatSecretKeys:{app}` holds each project's RevenueCat v2 secret key (`sk_...`) with only "Customers: Read & Write", to delete the customer from every project through the v2 API (App Service: `AccountDeletion__RevenueCatSecretKeys__nalelu`, …). Each project's id (`proj...`) goes in `AccountDeletion:RevenueCatProjectIds:{app}` in `appsettings.json`; it is not a secret. The Clerk and RevenueCat keys are secrets: user secrets locally, App Service settings in production.

## End-to-end test

`e2e/run.sh` (repo root) tests login, history sync and account deletion against the Clerk dev instance, this API and its database. It needs Node, Flutter, and `nrs-flutter-lib` next to this repo (or `E2E_FLUTTER_LIB`). It starts the API when nothing answers at `E2E_API_URL` (default `http://localhost:5030`) and reads the `sk_test_` key from `AccountDeletion:ClerkSecretKey` in user secrets.

Each run creates a throwaway `e2e-…+clerk_test@example.com` user, signs it in through Clerk's real OAuth page in a headless browser, runs `nrs-flutter-lib/test/e2e` with its tokens, and checks that deleting the account removed it from Clerk. A failed run deletes the user and its rows. `node e2e/cleanup.mjs` deletes any `e2e-` users left over.

## History and why I built the language apps

The projects started about 6 years but after starting at my last company I essentially abandoned my apps for about 4 years, and have just recently restarted developing them. 

I originally created the apps because I love learning languages but found that existing apps tried to hard to make it fun and easy to learn languages, but rarely produces results.  

From my experience, especially at the beginning, language learning kind of has to be repetitive and sometimes a little boring. For me, the biggest leaps in progress in language learning were after an hour or so of drilling very specific grammar points or vocab. The repetition makes the concepts second nature, and that was the original goal of the 3 apps. As I started become more interested in AI integration I thought of ways in which AI could improve the user experience in my apps without getting in the way. I have a few ideas in mind that I will be implementing over time but first my goal is to learn the tech, this I've created the Coach feature as a POC of the tech and as a way to get the foundation laid for what will become a much improved UI/UX on my apps.

## The future of the projects

Now that I'm back at developing the suite of apps, I have some goals for the projects

1. Improved and modernized UI/UX. While I worked with a designer for the menus and navigation, the exercises themselves I created back when my sense for aesthetics and UI/UX were still unrefined. Improving the UI/UX of the drill exercises is an area I plan to focus on.
2. Tasteful additions of AI features. The Coach feature currently in progress is part "../api"POC part "../api"possible useful feature, but in the future I see AI serving as a tool to help explain the grammar you drill in the exercises. Nothing revolutionary, nothing world-changing, but definitely something I would have appreciated when first learning the languages the apps teach.
3. Mini-games. When I was first learning Japanese I found some online mini games that helped me learn the alphabets and vocab. I see my apps incorporating games where it makes sense.