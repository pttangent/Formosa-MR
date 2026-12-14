#!/usr/bin/env bash
# Deploys the MR Control relay (Cloudflare Worker) with the current MR Control Web page.
# Needs: npm i -g wrangler && wrangler login
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
mkdir -p "$ROOT/relay/public"
cp "$ROOT/Assets/Resources/ControlWeb/index.html" "$ROOT/relay/public/index.html"
cd "$ROOT/relay" && WRANGLER_HIDE_BANNER=true wrangler deploy "$@"
