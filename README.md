# PC Health Booster

Windows 10/11 (x64) utility that checks drive and battery health, removes unneeded files, manages startup apps, and adjusts power and virtual memory settings. C#, WPF, .NET 10.

Copyright (c) 2026 Sayvtech Solutions. All rights reserved. This is proprietary software: being able to read this code gives no right to use, copy or distribute it. See `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt`.

## Build and test

Needs Windows and the .NET 10 SDK.

```powershell
./build.ps1 -TestOnly          # build and tests
./build.ps1 -Version 1.0.0     # everything: tests, self-test, screenshots of every page, portable zip
```

The app needs administrator rights, so the full build asks for approval when it starts the app. Results go to `artifacts/`.

## Release

CI runs the same script on every push, builds the installer, then installs, upgrades, runs and uninstalls it. To publish a release:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

Tags with a hyphen, such as `v1.0.0-rc.1`, become pre-releases.

## How it is organised

- `Services/`: everything that touches Windows. Decisions (`StorageAssessment`, `HealthEvaluator`, parsers, validation) are pure and unit-tested.
- `ViewModels/`, `Views/`: one pair per page.
- `tests/`: unit tests, plus integration tests against the real machine. Tests that change system settings run only when `PCHB_SYSTEM_TESTS=1`, which CI sets.

## Rules to keep

- Cleanup never follows links, never cleans a folder that fails `CleanupService.IsSafeRoot`, and never deletes without confirmation.
- Startup apps are switched off the way Task Manager does it, never deleted.
- Unknown health is shown as unknown, never as good.

## Known limits

- The installer is not code-signed, so Windows SmartScreen warns about it.
- If a standard user approves with a different administrator account, per-user items (temporary files, startup apps) are those of the administrator.
- USB enclosures often hide drive health data.
