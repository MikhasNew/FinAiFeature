# Android Build, Deployment, and Troubleshooting

This guide covers deploying the MAUI Android app to a locally connected device and diagnosing startup issues. Keep device output and diagnostics local; see [project instructions](../.github/copilot-instructions.md) for sensitive-data handling requirements.

## Prerequisites

- Install the .NET MAUI Android workload and Android SDK.
- Enable Developer options and USB debugging on the device, connect it, and approve the computer's debugging prompt.
- Find `adb.exe` in the installed Android SDK's `platform-tools` folder. On the development machine used for this project it is:

  ```powershell
  $adb = 'C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe'
  ```

  If that path differs, locate `adb.exe` in Android SDK Manager or add its `platform-tools` directory to `PATH`. Do not assume `adb` is already on `PATH`.

## Build and install

Run commands from the repository root:

```powershell
$adb = 'C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe'
& $adb devices -l
dotnet workload list
dotnet restore MauiWithMudBlazorUi\MauiAppWithMudBlazor.csproj
dotnet clean MauiWithMudBlazorUi\MauiAppWithMudBlazor.csproj -c Release -f net9.0-android
dotnet build MauiWithMudBlazorUi\MauiAppWithMudBlazor.csproj -c Release -f net9.0-android --no-restore
```

Confirm the intended device appears with state `device`. This project's Android target uses `android-arm64`; the signed release APK is under:

```text
MauiWithMudBlazorUi\bin\Release\net9.0-android\android-arm64\com.companyname.mauiappwithmudblazor-Signed.apk
```

Install or update an app signed with the same signing identity:

```powershell
& $adb install -r -d 'MauiWithMudBlazorUi\bin\Release\net9.0-android\android-arm64\com.companyname.mauiappwithmudblazor-Signed.apk'
& $adb shell monkey -p com.companyname.mauiappwithmudblazor -c android.intent.category.LAUNCHER 1
```

Always check the APK path and `LastWriteTime` before installing. A clean build may place the current ARM64 APK under the `android-arm64` subdirectory while a stale APK remains in the parent `net9.0-android` directory.

If Android reports `INSTALL_FAILED_UPDATE_INCOMPATIBLE`, the installed app and APK have different signing certificates. Prefer building/signing with the same key as the installed app. Uninstalling first deletes the app's local database and other private data; do not uninstall or clear app data unless the user explicitly approves the data loss.

## Verify the app

- Check that the process is running:

  ```powershell
  & $adb shell pidof com.companyname.mauiappwithmudblazor
  ```

- Check SMS permission status without dumping unrelated device data:

  ```powershell
  & $adb shell dumpsys package com.companyname.mauiappwithmudblazor | Select-String 'READ_SMS: granted|RECEIVE_SMS: granted'
  ```

- On first run, grant SMS access when Android prompts. If it was denied, enable it in the app's Android permission settings and restart or use the in-app refresh.
- Verify the home screen appears and no blocking startup dialog remains.

## Troubleshooting

### `adb` is not recognized

Use the full path to `adb.exe` shown above or add the SDK `platform-tools` directory to `PATH`, then run `adb devices -l` again.

### APK is missing or appears unchanged

Inspect the build result and APK timestamp. Build output can contain stale packages in multiple folders; install the signed APK from the exact ARM64 path above, not a similarly named APK in a parent or `Debug` directory. If in doubt, clean and rebuild before installing.

### Android rejects the package because of a signature mismatch

Do not immediately uninstall. A replacement must use the same signing key to preserve app data. If that key is unavailable, explain that uninstalling removes local app data and obtain explicit user approval before proceeding.

### Startup shows an error dialog or the app closes

1. Capture the exact dialog text or the app's crash-buffer entry, without collecting SMS bodies or unrelated device logs.
2. Check for the first exception and its stack trace; do not treat later warnings (for example, missing optional localized resource assemblies) as the root cause without evidence.
3. Check permissions, configured sender IDs and regexes, then reproduce with redacted or synthetic messages.
4. After a fix, run tests, perform a clean Android release build, verify the APK timestamp/path, install it, and check the visible screen and crash buffer again.

Example focused crash-buffer query:

```powershell
& $adb logcat -d -b crash -v brief
```

### SMS are not imported

- Confirm `READ_SMS` is granted and the sender ID matches a configured bank source.
- Confirm the corresponding parsing rule matches the message shape using synthetic or redacted input.
- Pull-to-refresh and the app-bar refresh both trigger SMS scanning; a successful scan still depends on permission and matching source rules.
- Unknown operation types should be represented as `UNREACHABLE`, not allowed to abort app startup.

## Handling screenshots, UI dumps, and logs

Screenshots, accessibility/UI dumps, and logs can expose account names, transaction details, message text, notification contents, or device identifiers. Capture only the minimum needed, keep artifacts in a local temporary location, redact before sharing, and delete temporary captures when no longer needed. Never commit device captures, SMS exports, databases, or raw diagnostic logs.
