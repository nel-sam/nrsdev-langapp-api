-- Accounts moved from Entra External ID to Clerk. Users are keyed by the Clerk
-- user id (the token's sub), which is the same in every app.
ALTER TABLE users RENAME COLUMN entra_oid TO auth_user_id;
