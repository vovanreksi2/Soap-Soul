# Testing

How the tests are built and run. The rules for writing them (names, no network, never skip or weaken a test) are in
[`CLAUDE.md`](../CLAUDE.md).

## Commands

```bash
dotnet test                                    # Domain + API + UI tests
pwsh tests/SoapAndSoul.UI.Tests/bin/Debug/net10.0/playwright.ps1 install chromium   # once, after a build
```

Where `pwsh` is not installed (the cloud sessions), install Chromium for the UI tests, after a build, with the node
that ships with Playwright:

```bash
tests/SoapAndSoul.UI.Tests/bin/Debug/net10.0/.playwright/node/linux-x64/node tests/SoapAndSoul.UI.Tests/bin/Debug/net10.0/.playwright/package/cli.js install chromium
```

## Test infrastructure

Model changes need a migration; `MigrationTests` fails otherwise.

Tests: `ApiFactory` hosts the app on a throwaway SQLite file in production's journal mode, `DELETE` (`InMemoryDatabase`, real migrations; not shared-cache memory, where a read that meets a write fails at once with «database table is locked»). `DatabaseStartupTests` covers the startup steps and production's `unix-dotfile` lock (skipped on Windows, which has no such VFS);
tests share a database per class, so use `TestCatalog.Unique` names. Tests never reach the network: `ApiFactory` replaces the supplier reader's handler with `FakeSite`; the UI tests of a full price refresh (`PriceRefreshTests`, `RefreshUiTest`) run in their own collection and app, because a refresh adds products and marks packs all over the line. Test methods are named `When_<condition>_Then_<outcome>`. `SoapAndSoul.UI.Tests` reuses that factory
on a Kestrel port and drives Chromium via Playwright (`HEADED=1` to watch); it links the shared files from the API tests.
