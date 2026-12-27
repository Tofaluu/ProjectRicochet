#!/usr/bin/env bash
# Compresses the browser build (Builds/WebGL, see Tools/build-web.sh) harder and uploads it to the cloud server, where Caddy
# serves it at https://ricochet.thomasliu.dev. Run from Git Bash (Windows) or a Mac/Linux shell.
#   Tools/deploy-web.sh [path to the server's SSH key, default ~/.ssh/ricochet.pem]
set -euo pipefail

KEY="${1:-$HOME/.ssh/ricochet.pem}"
HOST="ubuntu@ricochet.thomasliu.dev"
TOOLS="$(cd "$(dirname "$0")" && pwd)"
BUILD="$TOOLS/../Builds/WebGL"

[ -f "$BUILD/index.html" ] || { echo "No browser build in $BUILD (run Tools/build-web.sh first)"; exit 1; }
[ -f "$KEY" ] || { echo "SSH key not found: $KEY"; exit 1; }

node "$TOOLS/compress-web.cjs"
BUILD="$TOOLS/../Builds/WebGL-live"

echo "Uploading $(du -sh "$BUILD" | cut -f1) to $HOST..."
printf -v publish_command 'bash -c %q' "$(cat "$TOOLS/publish-web-release.sh")"
tar -C "$BUILD" -czf - . | ssh -i "$KEY" "$HOST" "$publish_command"
echo "Done: https://ricochet.thomasliu.dev"
