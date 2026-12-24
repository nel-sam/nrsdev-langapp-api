// After the Dart test.
//   node after.mjs check <tokens file>            exits 1 if Clerk still has the user
//   node after.mjs cleanup <tokens file> <api url>  deletes what a failed run left
import { readFileSync } from 'node:fs';
import { deleteUser, isUserGone } from './clerk.mjs';

const [command, file, apiUrl] = process.argv.slice(2);
const tokens = JSON.parse(readFileSync(file, 'utf8'));

if (command === 'check') {
  if (!(await isUserGone(tokens.userId))) {
    console.error(`Clerk still has ${tokens.userId} after the account was deleted.`);
    process.exit(1);
  }
  console.log(`Clerk no longer has ${tokens.userId}.`);
} else if (command === 'cleanup') {
  // The API's rows first: deleting the account there deletes everything.
  try {
    const response = await fetch(`${apiUrl}/api/me`, {
      method: 'DELETE',
      headers: { Authorization: `Bearer ${tokens.accessToken}` },
    });
    console.log(`DELETE /api/me: ${response.status}`);
  } catch (error) {
    console.error(`DELETE /api/me failed: ${error.message}`);
  }
  await deleteUser(tokens.userId);
  console.log(`Deleted ${tokens.userId} from Clerk.`);
} else {
  throw new Error(`Unknown command ${command}`);
}
