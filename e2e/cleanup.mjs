// Deletes every e2e-…+clerk_test user from the Clerk dev instance, and
// prints their ids so the API's rows can be deleted too.
import { deleteUser, listTestUsers } from './clerk.mjs';

const ids = await listTestUsers();
for (const id of ids) await deleteUser(id);
console.log(ids.join('\n'));
