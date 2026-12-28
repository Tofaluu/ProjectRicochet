#!/usr/bin/env bash
# Runs on the web server. Reads the built WebGL directory as a gzipped tar stream on stdin.
set -euo pipefail
umask 022

web_root="${1:-$HOME/ricochet/web}"
mkdir -p "$web_root/releases"
stage="$(mktemp -d "$(dirname "$web_root")/.web-release.XXXXXX")"
trap 'rm -rf -- "$stage"' EXIT
bundle="$stage/bundle"
mkdir "$bundle"
tar -xzf - -C "$bundle"

for file in index.html privacy.html about.html move.html carry.js sw.js manifest.webmanifest icon-192.png icon-512.png preview.png Build/WebGL.loader.js Build/WebGL.framework.js.br Build/WebGL.data.br Build/WebGL.wasm.br; do
    if [[ ! -s "$bundle/$file" ]]; then
        echo "Missing build file: $file" >&2
        exit 1
    fi
done

# Include both paths and contents, so a rebuilt commit can never overwrite an existing release.
fingerprint="$(cd "$bundle" && find . -type f -print0 | LC_ALL=C sort -z | xargs -0 sha256sum | sha256sum)"
release_id="${fingerprint%% *}"
release="$web_root/releases/$release_id"
release_url="/releases/$release_id/"

# Keep the address in the browser at /, /privacy.html or /about.html. Relative assets come from this release.
# Unity resolves StreamingAssets against document.URL, which ignores the HTML base element.
sed -e "s#<head>#<head><base href=\"$release_url\">#" \
    -e "s#streamingAssetsUrl: \"StreamingAssets\"#streamingAssetsUrl: \"${release_url}StreamingAssets\"#" \
    "$bundle/index.html" > "$stage/index.html"
for page in privacy.html about.html; do
    sed -e "s#<head>#<head><base href=\"$release_url\">#" \
        -e 's#href="\./"#href="/"#g' -e 's#href="privacy\.html"#href="/privacy.html"#g' "$bundle/$page" > "$stage/$page"
done
for page in index.html privacy.html about.html; do
    if ! grep -Fq "<base href=\"$release_url\">" "$stage/$page"; then
        echo "Could not set release URL in $page" >&2
        exit 1
    fi
done

# Publish the complete release first. An old page can continue loading its own release after the switch.
if [[ ! -d "$release" ]]; then
    mv -T -- "$bundle" "$release" || [[ -d "$release" ]]
fi
# The notifications' service worker only reaches the whole site from its root; the manifest and its icons go with it.
# Shared links find their picture there too, and the old address its page (move.html).
for file in move.html carry.js sw.js manifest.webmanifest icon-192.png icon-512.png preview.png; do
    cp -- "$release/$file" "$stage/$file"
    mv -fT -- "$stage/$file" "$web_root/$file"
done
mv -fT -- "$stage/privacy.html" "$web_root/privacy.html"
mv -fT -- "$stage/about.html" "$web_root/about.html"
mv -fT -- "$stage/index.html" "$web_root/index.html"
echo "Web release: $release_url"
