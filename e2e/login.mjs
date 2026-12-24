// Creates a throwaway Clerk dev user, signs it in through Clerk's real
// OAuth page in a headless browser (as the app's in-app browser would), and
// writes the user id and tokens to the file given as the first argument.
//
//   CLERK_SECRET_KEY=sk_test_… node login.mjs /tmp/tokens.json
import { createHash, randomBytes } from 'node:crypto';
import { writeFileSync } from 'node:fs';
import { chromium } from 'playwright';
import { clerkSetup, setupClerkTestingToken } from '@clerk/testing/playwright';
import { createTestUser, deleteUser, frontendApi } from './clerk.mjs';

const out = process.argv[2];
if (!out) throw new Error('Usage: node login.mjs <tokens file>');

// nalelu's OAuth app; the API accepts tokens from any of the three.
const clientId = process.env.CLERK_CLIENT_ID ?? 'MXZOtIZgZtMe2fIl';
const redirectUri = process.env.CLERK_REDIRECT_URI ?? 'nalelu://auth/';
const scopes = 'openid profile email offline_access';

const base64url = (buffer) => buffer.toString('base64url');

async function discover() {
  const response = await fetch(`${frontendApi}/.well-known/openid-configuration`);
  if (!response.ok) throw new Error(`Discovery failed with ${response.status}`);
  return response.json();
}

/// Types the test code. Clerk refuses a code typed before it has sent one;
/// then it asks to resend, so resend and type again.
async function enterCode(page, code) {
  const notSent = page.getByText(/send a verification code before/i);
  for (let attempt = 0; attempt < 3; attempt++) {
    await page.getByText(/resend \(\d+\)/i).waitFor({ timeout: 10000 }).catch(() => {});
    await code.pressSequentially('424242');
    const refused = await notSent.waitFor({ timeout: 4000 }).then(() => true, () => false);
    if (!refused) return;
    await page.getByText(/resend/i).click();
  }
}

/// Signs in on whatever Clerk shows: email, then password or code, then
/// the consent screen if there is one. Resolves to the authorization code.
async function signIn(page, user, authorizeUrl, state) {
  let resolveCode;
  const codePromise = new Promise((resolve) => (resolveCode = resolve));
  const check = (url) => {
    if (url?.startsWith(redirectUri)) {
      const params = new URL(url).searchParams;
      if (params.get('state') !== state) throw new Error('OAuth state mismatch');
      resolveCode(params.get('code'));
    }
  };
  // The last step redirects to the app's scheme, which the browser can't
  // open: make that request here and read where it redirects.
  await page.route(/\/oauth\/authorize/, async (route) => {
    const response = await route.fetch({ maxRedirects: 0 });
    const location = response.headers()['location'];
    if (location?.startsWith(redirectUri)) {
      check(location);
      await route.fulfill({ body: 'Signed in.', contentType: 'text/plain' });
    } else {
      await route.fulfill({ response });
    }
  });
  if (process.env.E2E_DEBUG) {
    page.on('response', (r) => {
      if (r.url().includes('/oauth/')) {
        console.log('oauth response', r.status(), r.url().slice(0, 90), r.headers()['location']?.slice(0, 60));
      }
    });
    page.on('console', (m) => console.log('console', m.text().slice(0, 200)));
    page.on('requestfailed', (r) => console.log('failed', r.url().slice(0, 80), r.failure()?.errorText));
    page.on('request', (r) => {
      if (r.isNavigationRequest()) console.log('navigate', r.url().slice(0, 120));
    });
  }

  await page.goto(authorizeUrl);
  await page.locator('input[name="identifier"]').fill(user.email);
  await page.getByRole('button', { name: /^continue$/i }).click();

  const password = page.locator('input[name="password"]');
  const code = page.locator('input[autocomplete="one-time-code"], input[name="code"]').first();
  const allow = page.getByRole('button', { name: /^(allow|approve|authorize)$/i });

  // Password, then possibly an emailed code for a new device (424242 for
  // +clerk_test addresses), then possibly a consent screen.
  const steps = (async () => {
    for (let step = 0; step < 4; step++) {
      const next = await Promise.race([
        password.waitFor({ state: 'visible' }).then(() => 'password'),
        code.waitFor({ state: 'visible' }).then(() => 'code'),
        allow.waitFor({ state: 'visible' }).then(() => 'allow'),
        codePromise.then(() => 'done'),
      ]).catch((error) => {
        if (process.env.E2E_DEBUG) console.log('step wait ended:', error.message.split('\n')[0]);
        return 'done';
      });
      if (process.env.E2E_DEBUG) console.log('sign-in step:', next, page.url());
      if (next === 'done') return;
      const field = { password, code, allow }[next];
      if (next === 'password') {
        await password.fill(user.password);
        await page.getByRole('button', { name: /^continue$/i }).click();
      } else if (next === 'code') {
        // Typing before the code is sent is refused; the resend countdown
        // shows once it is.
        await enterCode(page, code);
      } else {
        await allow.click();
      }
      // On to the next page before looking again.
      await field.waitFor({ state: 'hidden', timeout: 15000 });
    }
  })().catch((error) => {
    // The browser closes once the code is in; a step still waiting fails.
    if (!signedIn) console.error('Sign-in step failed:', error.message);
  });

  let signedIn = false;
  codePromise.then(() => (signedIn = true));
  const result = await Promise.race([
    codePromise,
    page.waitForTimeout(45000).then(() => null),
  ]);
  void steps;
  if (!result) {
    await page.screenshot({ path: 'login-failure.png', fullPage: true });
    if (process.env.E2E_DEBUG) {
      console.log(await page.locator('input').evaluateAll((inputs) =>
        inputs.map((i) => i.outerHTML)));
    }
    throw new Error(`No authorization code; stopped at ${page.url()} (see login-failure.png)`);
  }
  return result;
}

const user = await createTestUser();
const browser = await chromium.launch();
try {
  const config = await discover();
  const verifier = base64url(randomBytes(32));
  const challenge = base64url(createHash('sha256').update(verifier).digest());
  const state = base64url(randomBytes(16));
  const authorizeUrl = new URL(config.authorization_endpoint);
  authorizeUrl.search = new URLSearchParams({
    response_type: 'code',
    client_id: clientId,
    redirect_uri: redirectUri,
    scope: scopes,
    state,
    code_challenge: challenge,
    code_challenge_method: 'S256',
  }).toString();

  // Lets the automated browser past Clerk's bot protection.
  process.env.CLERK_PUBLISHABLE_KEY ??=
    `pk_test_${Buffer.from(`${new URL(frontendApi).host}$`).toString('base64')}`;
  await clerkSetup();
  const page = await browser.newPage();
  await setupClerkTestingToken({ page });

  const code = await signIn(page, user, authorizeUrl.toString(), state);

  const response = await fetch(config.token_endpoint, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      grant_type: 'authorization_code',
      code,
      redirect_uri: redirectUri,
      client_id: clientId,
      code_verifier: verifier,
    }),
  });
  const tokens = await response.json();
  if (!response.ok) throw new Error(`Token exchange failed with ${response.status}: ${tokens.error}`);

  writeFileSync(out, JSON.stringify({
    userId: user.id,
    email: user.email,
    accessToken: tokens.access_token,
    refreshToken: tokens.refresh_token,
    idToken: tokens.id_token,
    expiresAt: new Date(Date.now() + tokens.expires_in * 1000).toISOString(),
  }), { mode: 0o600 });
  console.log(`Signed in ${user.email} (${user.id}).`);
} catch (error) {
  await deleteUser(user.id).catch(() => {});
  throw error;
} finally {
  await browser.close();
}
