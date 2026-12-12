# MAWAIDI — iOS PREPARATION & BUILD CHECKLIST

**Date:** 2026-12-12  
**Verification Environment:** Windows build host (`Flutter 3.24.5`, `Dart 3.5.4`)  
**Legend:** `PASS` | `FAIL` | `BLOCKED` | `NOT TESTED`

---

| # | Phase | Requirement / Check | Status | Verification Notes |
|---|---|---|---|---|
| 1 | Phase 1 | Inspect Git status, branch (`main`), remote (`origin`), and preserve uncommitted work | **PASS** | Verified via `git branch`, `git remote -v`, `git status --short`. No uncommitted files discarded. |
| 2 | Phase 1 | Audit `pubspec.yaml`, all plugins, permissions, notifications, storage, maps, and ATS needs | **PASS** | Verified Darwin podspecs in Pub cache; documented in `docs/ios/IOS_TECHNICAL_AUDIT.md`. |
| 3 | Phase 2 | Generate `mawaidi_mobile_app/ios/` via Flutter without overwriting `lib/` or `android/` | **PASS** | `flutter create --platforms=ios --org jo.mawaidi .` exited `0`; Android changes unchanged. |
| 4 | Phase 2 | Configure Bundle ID (`jo.mawaidi.mawaidiMobileApp`), Display Name (`Mawaidi`), iOS `13.0` deployment target | **PASS** | Set in `project.pbxproj`, `Info.plist`, `AppFrameworkInfo.plist`, and created `ios/Podfile`. |
| 5 | Phase 2 | Configure branded `LaunchScreen.storyboard` & 24-bit opaque `AppIcon` PNGs (no Team ID or certs) | **PASS** | Generated 15 opaque `AppIcon` PNGs + 3 `LaunchImage` PNGs; confirmed no `DEVELOPMENT_TEAM`. |
| 6 | Phase 2 | Parse-check all iOS XML/Plist files (`Info.plist`, `AppFrameworkInfo.plist`, storyboards) | **PASS** | All 4 XML/Plist files parsed cleanly via PowerShell `[xml]`. |
| 7 | Phase 3 | Add iOS Keychain options (`first_unlock_this_device`, `synchronizable: false`) | **PASS** | Updated `lib/data/services/session_service.dart`. |
| 8 | Phase 3 | Configure `AppDelegate.swift` notification delegate & Darwin banner details | **PASS** | Updated `ios/Runner/AppDelegate.swift` and `local_notification_service.dart`. |
| 9 | Phase 3 | Add `LSApplicationQueriesSchemes` & iPad-safe `sharePositionOrigin` | **PASS** | Updated `Info.plist` and `lib/core/services/external_actions.dart`. |
| 10 | Phase 3 | Preserve `--dart-define=API_BASE_URL` & scope ATS exception solely to `178.104.126.99` | **PASS** | Verified no global `NSAllowsArbitraryLoads` in `Info.plist`; HTTP limitation documented. |
| 11 | Phase 4 | Create `.github/workflows/ios-build.yml` (`macos-latest`, `workflow_dispatch`, `push: main`) | **PASS** | Created workflow with `--no-codesign`, `Runner.app` check, `Mawaidi-iOS-Unsigned.ipa`, and `Mawaidi-iOS-IPA` upload. |
| 12 | Phase 4 | Validate workflow YAML syntax with external parser (`PyYAML` / `actionlint`) | **NOT TESTED** | Python `yaml` (`PyYAML`) not installed on host; reviewed formatting (`0` tab chars) cleanly. |
| 13 | Phase 4 | Verify zero secrets, Apple credentials, `.p12`, or `.mobileprovision` files in Git | **PASS** | Secret scan across `.github/workflows` & `ios/` returned `0` hits; `.gitignore` hardened. |
| 14 | Phase 6 | Run `flutter doctor -v`, `flutter pub get`, `flutter analyze`, and `flutter test` locally | **PASS** | `flutter analyze`: **0 issues** (`8.4s`); `flutter test`: **24/24 passed** (`0` failed). |
| 15 | Phase 4 | Execute macOS cloud build (`pod install`, `xcodebuild`, generate `Mawaidi-iOS-Unsigned.ipa`) | **BLOCKED** | Requires pushing commits to `origin/main` & triggering GitHub Actions macOS runner (local workspace has pre-existing uncommitted work left unpushed per Git workflow rules). |
| 16 | Phase 5 | Sign IPA on Windows via Sideloadly & run E2E smoke test on **iPhone 15 Pro Max** | **NOT TESTED** | Blocked pending completion of Step 15 (`Mawaidi-iOS-Unsigned.ipa` artifact download) and manual Apple Account signing by device owner. |
| 17 | Phase 6 | Provision HTTPS/TLS backend & paid/App Store release signing | **BLOCKED** | External cloud TLS certificate and Apple Developer enrollment out of scope for free personal testing. |
