# passX

An offline-first cross-platform password manager built with .NET and Avalonia UI.

## Repository Structure

- `src/Core/` (`passX.Core`, `net8.0`) — Vault encryption (Argon2id + AES-256-GCM), password generator/rule parser, hygiene checks, and integration helpers.
- `src/UI/` (`passX`, `net10.0`) — Shared Avalonia UI views, view models, styles, and vault/theme preference services.
- `src/Desktop/` (`passX.Desktop`, `net10.0-windows`) — Windows desktop host, tray lifecycle, Windows UIA quick-assist overlay, and browser native-messaging bridge.
- `mobile/passX.Android/` (`net10.0-android`) — Android application project.
- `mobile/passX.iOS/` — iOS application project.
- `extras/BrowserExtension/` — Chromium browser extension and `install-native-host.ps1` native-messaging registration script.
- `tests/passX.Tests/` — Unit test suite for `passX.Core`.
- `design/` — UI mockups and brand logo assets.

> Local user data (`Vaults/*.passx`, `Vaults/settings.json`) and compiled release binaries (`/passX.exe`, `/passX.apk`) are excluded via `.gitignore` so personal vaults and large build artifacts are not committed to Git history. Attach compiled binaries to **GitHub Releases** instead.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (plus the Android workload `dotnet workload install android` if building the APK)

## Build & Test

```powershell
# Restore and build the solution
dotnet build passX.slnx

# Run unit tests
dotnet test tests/passX.Tests/passX.Tests.csproj
```

## Publish Release Binaries

### Windows (`passX.exe`)

```powershell
dotnet publish src/Desktop/passX.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .publish-tmp
```

### Android (`passX.apk`)

```powershell
dotnet publish mobile/passX.Android/passX.Android.csproj -c Release -f net10.0-android
```

## Browser Extension (Windows)

1. Load `extras/BrowserExtension` as an unpacked extension in Chrome, Edge, or Brave (`chrome://extensions` with **Developer mode** enabled) and copy its Extension ID.
2. Run the native messaging installer script pointing to your built `passX.exe`:

```powershell
.\extras\BrowserExtension\install-native-host.ps1 -ExtensionId "<your-extension-id>"
```
