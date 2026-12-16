# PhoeCord Local

An independent Windows fork of [Nanda070/phoecord](https://github.com/Nanda070/phoecord), based on version 1.3.4 at `0b9c435`. Credit goes to Nanda070, Cheterin Group, the PhoeCord contributors and the Vencord plugin authors. The GitHub fork relationship preserves attribution. The app has no self-update feed.

## Desktop app

**The tray app monitors Discord clients and prepares a local preference file.** It works separately from the native PhoeCord runtime. It does not install the runtime, inject code, intercept Discord traffic, install certificates or modify Vencord. Running the monitor alone does not enable in-client Phoenix plugins.

On Windows x64 with the .NET Framework 4.8 compiler, run from the repository root in PowerShell.

```powershell
# Build and run the desktop tests without installing
.\desktop\build.ps1
.\desktop\bin\Check.exe --scan

# Optional per-user installation with a Start menu shortcut and sign-in enabled
.\desktop\install.ps1
```

Open **PhoeCord Local** from Start or its tray icon. Click **Sync now** for a manual refresh. Close or minimize to hide the dashboard. Right-click the tray icon and choose **Quit** to exit. Clear **Start in the system tray at sign-in** to remove the login shortcut. To uninstall, turn off sign-in, quit, and remove the Start menu shortcut and the installed folder `%LOCALAPPDATA%\PhoeCordLocal`. The sync file is separate from the app.

The monitor checks every six seconds. It uses running executable paths to distinguish Classic and Phoenix. It checks standard Stable, Canary, PTB, Development and standalone Phoenix locations and recognizes some custom paths when running. An installed Phoenix build or a launcher preference alone never counts as running. A custom or inaccessible process can be unknown or absent.

## Plugin preferences

The monitor reads `%APPDATA%\Vencord\settings\settings.json` and writes `%APPDATA%\PhoeCordLocal\sync.json` only when its content changes. It compares saved choices with [the supported names and settings](desktop/plugins.tsv). The saved list may include plugins that are no longer installed. Only switches, selected booleans, bounded numbers and specific enum values are copied. Private lists, account maps, API keys and free text are excluded. MessageLogger stays off if a private exclusion list cannot be mirrored.

The separate Windows runtime reads the profile on normal launch with its default config. Custom config paths and portable mode skip it. An enabled mapping does not guarantee compatibility with a particular Phoenix build. The native runtime is supplied as source for review. The upstream binary lacks these changes.

Two new built-ins use PhoeCord’s plugin API.

- **FriendsSince** adds a user context-menu action. It displays the friendship date supplied by Discord for the current account, or an unavailable message. It keeps dates in memory and has no lookup service.
- **GameActivityToggle** adds a chat-bar button. Hiding Playing activities takes effect on the next presence update from this client. The switch preserves listening and custom statuses and leaves Discord’s own account privacy setting alone. It does not immediately clear an already published activity.

## Changes to the native fork

- Removed self-updates, release keys, pending installer execution, update checks, automatic relaunches, the splash helper, inherited GitHub Actions and the remote package catalog.
- Disabled automatic WebAssembly package loading and rejected extra DLL requests through the launcher. Limited proxy listeners to loopback addresses.
- Added Phoenix detection for Canary and PTB and isolated the default Windows configuration and data directories from upstream.
- Kept the bundled compatibility manifest local. Explicit Discord installation or update commands can still contact Discord. Discord’s own updater is independent.
- Kept the monitor's sign-in preference separate from Discord and native runtime startup.

## Security limits

The optional native installer can trust a certificate authority. The native proxy can read Discord traffic, and the loader can run code inside Discord. Some built-in plugins contact third-party services. The modified client may be subject to Discord restrictions. The original documentation and packaging scripts describe upstream behavior and may contain external links.

These changes do not constitute a complete security audit. Review code and security fixes manually. See [terms](TERMS.md) and [license notices](NOTICE).

## Verification without running Discord

Run these commands from this directory with Node.js and a Rust toolchain. Cargo requires cached dependencies for offline mode and executes build scripts during compilation.

```powershell
node scripts/check-local.mjs
cargo test --locked --offline -p phoecord-core --test local_plugins
cargo check --locked --offline -p phoecord-cli -p phoecord-installer-gui -p phoecord-loader -p phoecord-installer -p phoecord-catalog -p phoecord-plugins --tests
rustc --edition 2024 --test -O scripts/bench_marks.rs -o "$env:TEMP\marks-tests.exe"
& "$env:TEMP\marks-tests.exe"
rustc --edition 2024 -O scripts/bench_marks.rs -o "$env:TEMP\marks-bench.exe"
& "$env:TEMP\marks-bench.exe"
```

The static check flags known upstream URLs, updater components and changes to selected local-only controls. It includes four negative controls. The local plugin tests use simulated events and the core Host interface. The standalone benchmark tests exercise the message ordering data structure, including 20,000 operations compared with a simple reference model.

## MessageLogger performance

Changed marks no longer require scanning all IDs under the lock. Each mark keeps its queue position, an edit invalidates one slot, and occasional compaction bounds the queue. This uses extra per-entry memory. The benchmark compares the old and new algorithms with synthetic integer values and 8,192 live entries, checking final order and values. Two independent batches of five runs gave these median timings.

| 20,000 operations | Original | Local |
| --- | ---: | ---: |
| Replace existing marks, batch 1 | 260.18 ms | 0.62 ms |
| Replace existing marks, batch 2 | 330.90 ms | 1.56 ms |
| Insert new marks and evict oldest, batch 1 | 0.96 ms | 0.89 ms |
| Insert new marks and evict oldest, batch 2 | 1.41 ms | 1.86 ms |

Timing varies by run. The small insert difference may be noise. These timings exclude Discord, network activity, message parsing, rendering and real message contents. They do not measure overall CPU, RAM or frame rate.

## Attribution

Copyright 2026 Cheterin Group and upstream contributors. Modifications dated 16 December 2026. Distributed under [GPL-3.0-or-later](LICENSE) with the exceptions in [NOTICE](NOTICE) and [LICENSES](LICENSES). Thanks to the original PhoeCord, Vencord and platform contributors.
