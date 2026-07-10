# AgentQuota Windows Rules

## Purpose

This project is an independent Windows port inspired by
`robinebers/openusage`. It provides a native desktop dashboard, system-tray
entry, and draggable quota widget for AI coding subscriptions.

It is not an official OpenUsage release. Do not use the upstream name or logo
as the Windows product identity.

## Source And License

- Upstream reference code may be kept locally under `vendor/openusage-macos/`
  for review, but `vendor/` is not committed to the public repository.
- Preserve the upstream MIT license and attribution for reused code.
- Keep Windows-specific implementation outside `vendor/`.
- Do not modify a local upstream checkout unless a porting note requires it.

## Security And Privacy

- Read credentials only from documented local provider stores.
- Never print, persist, upload, or expose access tokens, cookies, API keys, or
  authorization headers.
- Never import browser cookies or inspect browser profiles.
- Claude Desktop quota may be read from its non-secret local usage history or
  from Windows accessibility values. A refresh may invoke only the existing
  Claude `Usage` button on an already running, accessible window, read the
  resulting quota labels, and restore the prior popover state. Never launch,
  activate, restore, type into, or otherwise navigate Claude; never touch login
  controls, inspect its session store, or read its cookies.
- Provider requests may only target the provider's documented first-party API.
- Bind local HTTP endpoints only to `127.0.0.1`; default to no HTTP server.
- Store settings locally under `%LOCALAPPDATA%\AgentQuotaWindows`.
- Telemetry, analytics, crash uploads, and automatic remote logging are
  forbidden.
- Launch-at-login must be opt-in and removable from inside the app.

## Product Behavior

- Show remaining quota percentages as the primary value.
- Label unavailable quota as `N/A`; never substitute spend or token counts.
- Distinguish 5-hour/session, weekly, credits, and billing-cycle windows.
- The compact widget must be draggable, always-on-top, and closable from its
  context menu.
- The tray menu must provide refresh, dashboard, widget toggle, settings, and
  exit actions.
- Cached values may display immediately but must include freshness state.

## Architecture

- Target Windows 10 19041 or newer on x64.
- Use a native Windows desktop stack; avoid Electron and browser-hosted UI.
- Keep provider clients behind a small normalized snapshot interface.
- Use typed JSON parsing and `HttpClient`; do not parse structured data with
  regular expressions.
- Use async I/O and cancellation for all provider refreshes.
- Keep dependencies minimal and pin their versions.

## Verification

Before delivery:

- Build a release artifact from a clean restore.
- Run unit tests for quota normalization and credential redaction.
- Verify no secret-like values appear in logs or UI payloads.
- Verify the application starts without a terminal window.
- Verify tray, dashboard, widget drag, refresh, and exit on Windows.
- Verify uninstall removes launch-at-login and app-owned files only.

## Releases

- Public binaries are published only from `v*` Git tags through GitHub Actions.
- Every release must include a direct Windows EXE, a portable ZIP, and
  `SHA256SUMS.txt`.
- Release notes and the README must state when binaries are not code-signed.
- Never commit release binaries or build artifacts to Git.
