# MAWAIDI — iOS PREPARATION & CLOUD CI REPORT

**Date:** 2026-12-12  
**Repository:** `C:\Users\haror\OneDrive\Desktop\Mawaidi` (`main`, `origin: https://github.com/husseinarori/mawaidi-jo.git`)  
**Flutter App:** `C:\Users\haror\OneDrive\Desktop\Mawaidi\mawaidi_mobile_app`  
**Backend API:** `C:\Users\haror\OneDrive\Desktop\Mawaidi\MawaidiClinics.Api` *(unchanged)*

---

## 1. Work Completed

All six preparation phases were executed autonomously on the existing Mawaidi Flutter codebase without altering product branding, existing screens, real backend API data integration, Android configuration, or the .NET 8 backend:

1. **Full Technical & Dependency Audit:** Verified Flutter `3.24.5` / Dart `3.5.4`, `.metadata`, `pubspec.yaml`, all plugins' Darwin podspecs, `PrivacyInfo.xcprivacy` compliance, API configuration, and storage/notification behavior ([IOS_TECHNICAL_AUDIT.md](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/docs/ios/IOS_TECHNICAL_AUDIT.md)).
2. **Real iOS Platform Project Generation & Configuration:** Generated `mawaidi_mobile_app/ios/` cleanly via `flutter create --platforms=ios --org jo.mawaidi .`, created `Podfile` (`platform :ios, '13.0'`), set `IPHONEOS_DEPLOYMENT_TARGET = 13.0`, configured `Info.plist` (`CFBundleDisplayName = Mawaidi`, `ITSAppUsesNonExemptEncryption = false`, `LSApplicationQueriesSchemes`, scoped ATS exception), updated `AppDelegate.swift` for `UNUserNotificationCenter.delegate`, styled `LaunchScreen.storyboard`, and generated 15 opaque Mawaidi-branded `AppIcon` PNGs + 3 `LaunchImage` PNGs.
3. **iOS Plugin & API Compatibility Fixes:** Hardened Keychain storage (`IOSOptions`), Darwin foreground notification alerts (`DarwinNotificationDetails`), and iPad-safe share sheet popover anchor (`sharePositionOrigin`).
4. **Automated GitHub Actions macOS Cloud Workflow:** Authored [.github/workflows/ios-build.yml](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/.github/workflows/ios-build.yml) to build `Runner.app` (`flutter build ios --release --no-codesign`), package `Payload/Runner.app` into `Mawaidi-iOS-Unsigned.ipa`, and upload artifact `Mawaidi-iOS-IPA`.
5. **Documentation & Verification:** Authored Arabic user installation guide ([IOS_BUILD_GUIDE.md](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/docs/ios/IOS_BUILD_GUIDE.md)), checklist ([IOS_BUILD_CHECKLIST.md](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/docs/ios/IOS_BUILD_CHECKLIST.md)), and ran local verification (`flutter doctor -v`, `flutter pub get`, `flutter analyze`, `flutter test`, XML/plist parsing, secret scanning).

---

## 2. Files Created

- [.github/workflows/ios-build.yml](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/.github/workflows/ios-build.yml)
- `mawaidi_mobile_app/ios/**` (generated `Runner.xcodeproj`, `Runner.xcworkspace`, `Runner/Info.plist`, `Runner/AppDelegate.swift`, `Runner/Base.lproj/LaunchScreen.storyboard`, `LaunchImage.imageset/*`, `AppIcon.appiconset/*`, `Flutter/AppFrameworkInfo.plist`, `Podfile`, `.gitignore`, `RunnerTests/`)
- [docs/ios/IOS_TECHNICAL_AUDIT.md](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/docs/ios/IOS_TECHNICAL_AUDIT.md)
- [docs/ios/IOS_BUILD_GUIDE.md](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/docs/ios/IOS_BUILD_GUIDE.md)
- [docs/ios/IOS_PREPARATION_REPORT.md](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/docs/ios/IOS_PREPARATION_REPORT.md)
- [docs/ios/IOS_BUILD_CHECKLIST.md](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/docs/ios/IOS_BUILD_CHECKLIST.md)

## 3. Files Modified

- [session_service.dart](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/lib/data/services/session_service.dart) — Added `IOSOptions(accessibility: KeychainAccessibility.first_unlock_this_device, synchronizable: false)` on `FlutterSecureStorage`.
- [local_notification_service.dart](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/lib/data/services/local_notification_service.dart) — Configured explicit foreground presentation options on `DarwinInitializationSettings` and `DarwinNotificationDetails`.
- [external_actions.dart](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/lib/core/services/external_actions.dart) — Added safe `sharePositionOrigin` calculation to `ShareParams(...)` in `shareTextWithFallback`.
- [mawaidi_mobile_app/.metadata](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/.metadata) — Updated cleanly by `flutter create --platforms=ios` to track `ios`.
- [.gitignore](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/.gitignore) — Added `*.ipa`, `*.mobileprovision`, `*.cer`, and `ios-build-artifacts/` exclusions.

*(Verified `android/` build files were NOT altered by any iOS step; `.NET` backend files were untouched.)*

---

## 4. Dependencies & iOS Compatibility Results

| Package | iOS Pod Target | Action / Result |
|---|---|---|
| `cupertino_icons ^1.0.8` | Asset font | Compatible (`no native change required`). |
| `http ^1.6.0` | Foundation / `dart:io` | Compatible; governed by scoped ATS domain config. |
| `shared_preferences ^2.5.3` | `shared_preferences_foundation` (`12.0`) | Compatible (`PrivacyInfo.xcprivacy` included). |
| `flutter_secure_storage ^10.3.4` | `flutter_secure_storage_darwin` (`12.0`) | Updated with non-synchronizable `first_unlock_this_device` Keychain options. |
| `flutter_local_notifications ^19.5.0` | `flutter_local_notifications` (`11.0`) | Updated `AppDelegate.swift` (`UNUserNotificationCenter` delegate) + Darwin banner details. |
| `url_launcher ^6.3.1` | `url_launcher_ios` (`12.0`) | Added `tel`, `comgooglemaps`, `maps` in `Info.plist` `LSApplicationQueriesSchemes`. |
| `share_plus ^12.0.2` | `share_plus` (`12.0`) | Added `sharePositionOrigin` fallback for large/iPad viewports. |
| `path_provider_foundation` | `path_provider_foundation` (`12.0`) | Compatible. |

---

## 5. API Configuration & ATS Findings

- **Endpoint Mechanism:** Preserved centralized `ApiConfig.defaultBaseUrl = 'http://178.104.126.99:3951/api/v1'` with full `--dart-define=API_BASE_URL` override support (passed into `flutter build ios --release --no-codesign` in GitHub Actions).
- **ATS Configuration:** `NSAllowsArbitraryLoads` was **never** set globally. `Info.plist` scopes `NSExceptionAllowsInsecureHTTPLoads = true` strictly to `178.104.126.99` (`NSIncludesSubdomains = false`) so testing can reach the current HTTP-only server.
- **No Sensitive Leakage:** `ApiConfig`, `ApiClient`, `AppState`, `SessionService`, and `LocalNotificationService` do not print JWTs or patient PII to logs.

---

## 6. GitHub Actions & IPA Packaging Configuration

- **Workflow File:** [.github/workflows/ios-build.yml](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/.github/workflows/ios-build.yml)
- **Runner:** `macos-latest` (`45m` timeout, `permissions: contents: read`)
- **Triggers:** `workflow_dispatch` (with `api_base_url` input) + automatic `push` to `main` touching Flutter/iOS paths
- **Build Command:** `flutter build ios --release --no-codesign --dart-define=API_BASE_URL="$TARGET_API_URL"`
- **Packaging & Verification:** Verifies `build/ios/iphoneos/Runner.app` and `Info.plist`, copies into `Payload/Runner.app`, zips into `Mawaidi-iOS-Unsigned.ipa`, verifies archive integrity (`unzip -tq`) and non-zero size, and uploads artifact `Mawaidi-iOS-IPA` (`30` days retention, `if: always()` so logs upload even on error).

---

## 7. Security Limitations & Remaining Manual Actions

### Verified Cloud Run & Packaged IPA Evidence
- **GitHub Actions Run:** [`49016279806`](https://github.com/husseinarori/mawaidi-jo/actions/runs/49016279806) on `main` (Commit `07f6f9f2b585723e4f9a213cff4ff1c8ba9edb78`)
- **Cloud Build Environment:** `macOS 26.7.3`, `Xcode 26.6 (17F113)`, `Flutter 3.24.5`, duration `2m34s`, exit `0`
- **Generated Artifact:** `Mawaidi-iOS-IPA` -> downloaded to `ios-build-artifacts/Mawaidi-iOS-Unsigned.ipa` (`8,456,586` bytes, `99` ZIP entries containing `Payload/Runner.app/Runner`, `Info.plist`, `Assets.car`, `LaunchScreen.storyboardc/`, `Flutter.framework/`)
- **Embedded Metadata (`BUILD_INFO.txt`):** `CFBundleIdentifier=jo.mawaidi.mawaidiMobileApp`, `CFBundleDisplayName=Mawaidi`, `Version=1.0.0 (1)`, `API_BASE_URL=http://178.104.126.99:3951/api/v1`

### Limitations
1. **Unencrypted HTTP Server:** `http://178.104.126.99:3951/api/v1` is not production-safe for medical/patient data. Provision HTTPS/TLS on the backend, remove the `178.104.126.99` ATS exception in `Info.plist`, and build with `--dart-define=API_BASE_URL=https://...` before public distribution.
2. **Unsigned IPA:** No Apple Developer certificate or provisioning profile is in Git. `Mawaidi-iOS-Unsigned.ipa` cannot be installed directly on an iPhone until signed locally via Sideloadly/AltStore with your free Apple Account.
3. **7-Day Free Personal Team Expiration:** Apps signed with a free Apple Account expire every **7 days** (and iOS typically allows up to **3** active free-signed apps per device), requiring periodic re-signing/re-install via Sideloadly.
4. **On-Device iPhone Smoke Test Pending:** Live Sideloadly signing and testing on iPhone 15 Pro Max remain manual actions for the device owner.
5. **macOS Runner Billing Note:** GitHub repository `husseinarori/mawaidi-jo` was preserved with its existing visibility (`public`); if converted to `private` later, macOS runners consume quota faster than Linux runners.

### Exact Commands for Future Builds
- **Push updates & trigger CI build:**
  ```powershell
  cd C:\Users\haror\OneDrive\Desktop\Mawaidi
  git status
  git add .github/workflows/ios-build.yml .gitignore mawaidi_mobile_app/ios mawaidi_mobile_app/lib mawaidi_mobile_app/test mawaidi_mobile_app/.metadata docs/ios
  git commit -m "Add iOS project setup, compatibility hardening, and macOS IPA workflow"
  git push origin main
  ```
- **Direct macOS CLI build (for future CI or Mac hosts):**
  ```bash
  cd mawaidi_mobile_app
  flutter pub get
  flutter analyze --no-pub
  flutter test --reporter expanded
  flutter precache --ios
  (cd ios && pod install --repo-update)
  flutter build ios --release --no-codesign --dart-define=API_BASE_URL=http://178.104.126.99:3951/api/v1
  ```
