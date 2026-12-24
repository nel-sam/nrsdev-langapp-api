// Clerk dev instance helpers for the e2e test. Reads CLERK_SECRET_KEY
// (the instance's sk_test_ key) from the environment; never prints it.

export const frontendApi =
  process.env.CLERK_FRONTEND_API ?? 'https://usable-toucan-5530.clerk.accounts.dev';

const backendApi = 'https://api.clerk.com/v1';

function secretKey() {
  const key = process.env.CLERK_SECRET_KEY;
  if (!key?.startsWith('sk_test_')) {
    throw new Error('CLERK_SECRET_KEY must be the dev instance key (sk_test_…).');
  }
  return key;
}

async function backend(method, path, body) {
  const response = await fetch(`${backendApi}${path}`, {
    method,
    headers: {
      Authorization: `Bearer ${secretKey()}`,
      'Content-Type': 'application/json',
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  return { status: response.status, json: text ? JSON.parse(text) : null };
}

/// A new dev user. The +clerk_test address signs in with code 424242 and
/// gets no real email.
export async function createTestUser() {
  const id = crypto.randomUUID().slice(0, 8);
  const email = `e2e-${id}+clerk_test@example.com`;
  const password = `E2e-${crypto.randomUUID()}`;
  const { status, json } = await backend('POST', '/users', {
    email_address: [email],
    password,
    skip_password_checks: true,
    first_name: 'E2E',
    last_name: id,
  });
  if (status !== 200) {
    throw new Error(`Creating the test user failed with ${status}: ${JSON.stringify(json?.errors?.map((e) => e.long_message ?? e.message))}`);
  }
  return { id: json.id, email, password };
}

/// True when Clerk no longer has the user.
export async function isUserGone(userId) {
  const { status } = await backend('GET', `/users/${userId}`);
  if (status === 404) return true;
  if (status === 200) return false;
  throw new Error(`Reading the test user failed with ${status}`);
}

/// Deletes the user; already gone is fine.
export async function deleteUser(userId) {
  const { status } = await backend('DELETE', `/users/${userId}`);
  if (status !== 200 && status !== 404) {
    throw new Error(`Deleting the test user failed with ${status}`);
  }
}

/// Ids of every user this test created, e.g. left over by a failed run.
export async function listTestUsers() {
  const { status, json } = await backend('GET', '/users?query=e2e-&limit=100');
  if (status !== 200) throw new Error(`Listing users failed with ${status}`);
  return json
    .filter((user) => user.email_addresses.some((e) => /^e2e-.*\+clerk_test@example\.com$/.test(e.email_address)))
    .map((user) => user.id);
}
