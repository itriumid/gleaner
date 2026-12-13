#!/usr/bin/env bash
# Renders Art/preview.html into About/Preview.png, the Steam Workshop preview image (1280 by 720).
#
#   scripts/render-preview.sh
#
# Needs Playwright with its Chromium (npm install -g playwright && npx playwright install chromium).
set -euo pipefail
repository="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# Wherever Playwright is installed (Homebrew, nvm, ...), run it with the Node beside it.
playwright_command=$(command -v playwright) || { echo "error: Playwright isn't installed; see the top of this script." >&2; exit 2; }
playwright_cli=$(realpath "$playwright_command")
modules=$(dirname "$(dirname "$playwright_cli")")
node_binary="$(dirname "$playwright_command")/node"
[ -x "$node_binary" ] || node_binary=node
NODE_PATH="$modules" "$node_binary" -e '
const { chromium } = require("playwright");
const [page, out] = process.argv.slice(1);
(async () => {
  const browser = await chromium.launch();
  const tab = await browser.newPage({ viewport: { width: 1280, height: 720 } });
  await tab.goto("file://" + page);
  await tab.evaluate(() => document.fonts.ready);
  await tab.screenshot({ path: out });
  await browser.close();
})();
' "$repository/Art/preview.html" "$repository/About/Preview.png"
echo "Wrote About/Preview.png ($(du -k "$repository/About/Preview.png" | cut -f1) KB)"
