#!/usr/bin/env bash
# End-to-end test of login, history sync and account deletion, against the
# Clerk dev instance, the local API and the database it uses (Neon dev).
#
# 1. login.mjs creates a throwaway e2e-…+clerk_test user and signs it in
#    through Clerk's real OAuth page, in a headless browser.
# 2. The Dart test in nrs-flutter-lib/test/e2e runs the real sync code
#    with its tokens: upload, restore on a new device, clear, delete account.
# 3. after.mjs checks that Clerk no longer has the user. If anything
#    failed, it deletes the user and its rows instead.
#
# Uses the API at E2E_API_URL (default http://localhost:5030), and starts
# it when nothing answers there. The Clerk secret key comes from the API's
# user secrets (AccountDeletion:ClerkSecretKey) and is never printed.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
api_project="$(dirname "$here")/nrsdev-langapp-api"
# nrs-flutter-lib sits next to this repo, in the langapps folder.
flutter_lib="${E2E_FLUTTER_LIB:-$(dirname "$(dirname "$here")")/nrs-flutter-lib}"
api_url="${E2E_API_URL:-http://localhost:5030}"

cd "$here"
[ -d node_modules ] || { npm install && npx playwright install chromium; }

api_pid=""
if ! curl -sf "$api_url/api/config" >/dev/null; then
  echo "Starting the API…"
  dotnet run --project "$api_project" --launch-profile http >"$here/api.log" 2>&1 &
  api_pid=$!
  for _ in $(seq 60); do
    curl -sf "$api_url/api/config" >/dev/null && break
    sleep 1
  done
  curl -sf "$api_url/api/config" >/dev/null || { echo "The API did not start; see e2e/api.log"; exit 1; }
fi

tokens="$(mktemp)"
cleanup() {
  rm -f "$tokens"
  if [ -n "$api_pid" ]; then kill "$api_pid" 2>/dev/null || true; fi
}
trap cleanup EXIT

CLERK_SECRET_KEY="$(cd "$api_project" && dotnet user-secrets list | sed -n 's/^AccountDeletion:ClerkSecretKey = //p')"
export CLERK_SECRET_KEY
[ -n "$CLERK_SECRET_KEY" ] || { echo "Set AccountDeletion:ClerkSecretKey in the API's user secrets."; exit 1; }

node login.mjs "$tokens"

status=0
(cd "$flutter_lib" &&
  E2E_TOKENS_FILE="$tokens" E2E_API_URL="$api_url" flutter test test/e2e) || status=$?

if [ "$status" -eq 0 ]; then
  node after.mjs check "$tokens" || status=$?
fi
if [ "$status" -ne 0 ]; then
  node after.mjs cleanup "$tokens" "$api_url" || true
  echo "E2E FAILED"
  exit "$status"
fi
echo "E2E PASSED"
