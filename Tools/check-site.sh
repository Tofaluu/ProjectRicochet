#!/usr/bin/env bash
# Is the live game up? Checks the page, the game file it loads and the game server; fails after ~2 minutes of trouble,
# so a deploy's restart doesn't raise an alarm. Run every 10 minutes by .github/workflows/site-check.yml.
#   Tools/check-site.sh [address] [seconds between tries]
set -uo pipefail

SITE="${1:-https://ricochet.thomasliu.dev}"
WAIT="${2:-40}"

check() {
  local page release code
  page="$(curl -fsS -m 20 "$SITE/")" || { echo "The page doesn't load"; return 1; }
  release="$(grep -oE 'releases/[0-9a-f]+' <<< "$page" | head -1)"
  [ -n "$release" ] || { echo "The page has no game in it"; return 1; }
  code="$(grep -oE 'Build/[A-Za-z.]+\.wasm\.(br|gz)' <<< "$page" | head -1)"
  [ -n "$code" ] || { echo "The page has no game code in it"; return 1; }
  curl -fsS -m 20 -I -o /dev/null "$SITE/$release/$code" || { echo "The game's files don't load"; return 1; }
  curl -fsS -m 20 -X POST -d '' "$SITE/gamehub/negotiate?negotiateVersion=1" | grep -q connectionToken \
    || { echo "The game server doesn't answer"; return 1; }
}

for try in 1 2 3 4; do
  if check; then
    echo "Up"
    exit 0
  fi
  [ "$try" = 4 ] || sleep "$WAIT"
done
echo "Down: $SITE"
exit 1
