#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:?usage: package.sh <version>}"
ROOT="$(cd "$(dirname "$0")" && pwd)"
DIST="$ROOT/dist"
STAGE="$DIST/stage"

rm -rf "$DIST"
mkdir -p "$STAGE/BepInEx/plugins/ServerAuthority"

# Build release
dotnet build "$ROOT/src/ServerAuthority/" -c Release -v minimal

cp "$ROOT/src/ServerAuthority/bin/Release/netstandard2.1/ServerAuthority.dll" \
   "$STAGE/BepInEx/plugins/ServerAuthority/"

cp "$ROOT/thunderstore/manifest.json" "$STAGE/"
cp "$ROOT/thunderstore/icon.png"      "$STAGE/"
cp "$ROOT/thunderstore/README.md"     "$STAGE/"
cp "$ROOT/CHANGELOG.md"               "$STAGE/"

# Sanity check version pin
if ! grep -q "\"version_number\": \"$VERSION\"" "$STAGE/manifest.json"; then
  echo "ERROR: manifest.json version_number does not match $VERSION" >&2
  exit 1
fi

cd "$DIST"
zip -r "ServerAuthority-v${VERSION}.zip" stage/
mv "ServerAuthority-v${VERSION}.zip" "$ROOT/"

echo "Built: $ROOT/ServerAuthority-v${VERSION}.zip"
