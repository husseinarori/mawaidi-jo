# MAWAIDI — CLOUD API CONFIGURATION & ANDROID RELEASE BUILD REPORT

**Date:** 2026-12-12  
**Flutter Project:** `C:\Users\haror\OneDrive\Desktop\Mawaidi\mawaidi_mobile_app`  
**Backend Project:** `C:\Users\haror\OneDrive\Desktop\Mawaidi\MawaidiClinics.Api`  
**Target Cloud Endpoint (Temporary HTTP):** `http://178.104.126.99:3951/api/v1`

> [!WARNING]
> **NOT PRODUCTION-READY FOR STORE DISTRIBUTION:** Both generated Android artifacts (`app-release.apk` and `app-release.aab`) target an unencrypted `http://` cloud endpoint (`178.104.126.99:3951`) and are signed with the Android Debug fallback key (`CN=Android Debug`, via `ORG_GRADLE_PROJECT_DEV_ALLOW_DEBUG_SIGNING=true`) because `android/key.properties` and TLS/HTTPS termination are not yet provisioned. Do **not** distribute unencrypted HTTP builds for production patient data or upload debug-signed bundles to Google Play.

---

## 1. Files Modified

| File | Summary of Change |
|---|---|
| [api_config.dart](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/lib/core/config/api_config.dart) | Replaced development defaults (`localhost:5190`, `10.0.2.2:5190`) with centralized `defaultBaseUrl = 'http://178.104.126.99:3951/api/v1'`; added `--dart-define=API_BASE_URL` support, `normalizeBaseUrl()`, `buildEndpointUri()` (preventing duplicated `/api/v1` and slashes), `serverOrigin`, `resolveMediaUrl()`, `isSecureTransport`, and `isTemporaryCleartextCloudHost`. |
| [api_client.dart](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/lib/data/services/api_client.dart) | Updated `_uri()` to construct URLs via `ApiConfig.buildEndpointUri(...)`, preserving Bearer headers, single-flight refresh rotation, and localized error mapping. |
| [network_security_config.xml](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/app/src/main/res/xml/network_security_config.xml) | Kept `<base-config cleartextTrafficPermitted="false" />` disabled globally while scoping temporary HTTP access solely to `<domain includeSubdomains="false">178.104.126.99</domain>` (`cleartextTrafficPermitted="true"`). |
| [phase6_security_hardening_test.dart](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/test/phase6_security_hardening_test.dart) | Added assertions covering cloud default `baseUrl`/`serverOrigin`, duplicated `/api/v1` & slash normalization, release HTTPS enforcement for untrusted hosts, and relative/absolute media resolution. |
| [RELEASE_BUILD_REPORT.md](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/docs/RELEASE_BUILD_REPORT.md) | Created this build, connectivity, signing, and deployment readiness report. |

*(Unmodified by design: `android/settings.gradle` AGP `8.6.0` / Kotlin `2.1.0`, `android/gradle/wrapper/gradle-wrapper.properties` Gradle `8.7`, `android/build.gradle` `compileSdkVersion 36` & isolated plugin config without BOM, `android/app/build.gradle` fail-closed `key.properties` guard, `android/app/src/main/AndroidManifest.xml`, and `MawaidiClinics.Api` backend files.)*

---

## 2. API Configuration Changes

- **Single Centralized Endpoint Source:** `ApiConfig.defaultBaseUrl` is now `http://178.104.126.99:3951/api/v1`. No development hosts (`localhost`, `127.0.0.1`, `10.0.2.2`, `192.168.*`) remain anywhere under `mawaidi_mobile_app/lib`.
- **`--dart-define` Override & Normalization:**
  - `ApiConfig.normalizeBaseUrl()` strips trailing slashes, collapses duplicate slashes, prevents duplicated `/api/v1/api/v1`, appends `/api/v1` when omitted, and rejects credentials in URLs (`userInfo`).
  - Release builds continue rejecting arbitrary `http://` URLs with a `StateError` unless `ALLOW_CLEARTEXT_LAN=true` is explicitly supplied or the host matches the documented temporary cloud test IP `_temporaryHttpCloudHost` (`178.104.126.99`).
- **Path & Media Resolution:**
  - `ApiConfig.serverOrigin` resolves cleanly to `http://178.104.126.99:3951`.
  - `ApiConfig.buildEndpointUri()` removes redundant `/api/v1` prefixes and duplicate `/` characters when assembling endpoint paths for `ApiClient`.
  - `ApiConfig.resolveMediaUrl()` resolves `/uploads/...` and `uploads/...` relative paths cleanly against `serverOrigin` (`http://178.104.126.99:3951/uploads/...`), permits same-origin HTTP media and HTTPS media, and blocks `//...`, `..`, `\`, `javascript:`, and untrusted external `http://` URLs.

---

## 3. Android Configuration Changes

- **Preserved Toolchain Versions:**
  - AGP: `8.6.0` ([settings.gradle](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/settings.gradle))
  - Kotlin: `2.1.0` ([settings.gradle](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/settings.gradle))
  - Gradle Wrapper: `gradle-8.7-all.zip` ([gradle-wrapper.properties](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/gradle/wrapper/gradle-wrapper.properties))
  - `compileSdk = 36`, `targetSdk = 36`, `minSdk = 23` ([build.gradle](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/app/build.gradle), [android/build.gradle](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/build.gradle)) with isolated `mawaidiPluginFlutterConfig` and no BOM changes.
- **Manifest & Network Security:**
  - [AndroidManifest.xml](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/app/src/main/AndroidManifest.xml) preserves `android:allowBackup="false"` and `android:usesCleartextTraffic="${usesCleartextTraffic}"` (resolves to `false` in release APK — verified via `aapt2 dump xmltree`).
  - [network_security_config.xml](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/app/src/main/res/xml/network_security_config.xml) retains `<base-config cleartextTrafficPermitted="false" />` and adds a single-IP `<domain-config cleartextTrafficPermitted="true">` exception strictly for `178.104.126.99` so temporary HTTP testing succeeds without exposing unrestricted cleartext traffic or disabling TLS certificate validation.

---

## 4. Backend Connectivity & Configuration Findings

### Live Cloud Server Probing (`178.104.126.99`)
Executed live HTTP/HTTPS requests from the build environment against the cloud server:

| Probe | Result | Observations |
|---|---|---|
| `GET http://178.104.126.99:3951/api/v1/health/db` | **200 OK** (`74` bytes) | Returned `{"status":"healthy","provider":"Oracle.EntityFrameworkCore","database":""}`. Note: indicates the live server on `:3951` runs an Oracle-backed build rather than the newer SQL Server hardened build in this repo. |
| `GET http://178.104.126.99:3951/api/v1/clinics` | **200 OK** (`2` bytes) | Returned `[]` (no clinics currently seeded in the cloud database). |
| `GET http://178.104.126.99:3951/api/v1/specialties` | **200 OK** (`2` bytes) | Returned `[]`. |
| `GET http://178.104.126.99:3951/api/v1/locations` | **200 OK** (`2` bytes) | Returned `[]`. |
| `POST http://178.104.126.99:3951/api/v1/patient/auth/login` (invalid test payload) | **401 Unauthorized** | Returned valid localized JSON `{"message":"رقم الهاتف أو كلمة المرور غير صحيحة"}`. |
| `GET http://178.104.126.99:3951/clinic-portal.html` | **200 OK** (`68,473` bytes) | Clinic Portal page externally reachable. |
| `GET http://178.104.126.99:3951/super-admin.html` | **200 OK** (`67,560` bytes) | Super Admin Portal page externally reachable. |
| `GET http://178.104.126.99:3951/api/v1/clinics` with `Origin: https://evil.example` | **CORS header absent** | No `Access-Control-Allow-Origin` returned for untrusted origin (`AllowAnyOrigin()` not active). |
| Response security headers on `:3951` | **Verified** | `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy: camera=(), microphone=(), geolocation=()`, `X-Permitted-Cross-Domain-Policies: none`, `Server: Kestrel`. *(CSP header not present on this remote deployment.)* |
| `GET https://178.104.126.99:3951/api/v1/health/db` | **FAILED** (TLS closed) | Port `3951` serves plain **HTTP only** — no TLS/HTTPS listener on `:3951`. |
| `GET https://178.104.126.99/api/v1/health/db` | **FAILED** (TLS trust error) | `Could not establish trust relationship for the SSL/TLS secure channel`. |

### Local Repository Backend (`MawaidiClinics.Api/Program.cs` & `appsettings.json`)
- Confirmed `MawaidiCors` restricts production cross-origin browser requests strictly to `Cors:AllowedOrigins` (denies all cross-origin browser calls by default when unset; `AllowAnyOrigin()` is absent).
- Confirmed `UseForwardedHeaders()`, `UseHttpsRedirection()` (in `Production`), `UseHsts()` (non-Development), `Content-Security-Policy`, `Cache-Control: no-store` on API routes, strict JWT session validation, rate limiting, and minimal `/api/v1/health/db` output are intact with zero backend modifications needed.

---

## 5. Environment Configuration & `flutter doctor -v`

- **Session Variables Used:**
  - `ANDROID_HOME=D:\Android\Sdk`
  - `GRADLE_USER_HOME=D:\GradleCache`
  - `JAVA_HOME=D:\Java\jdk-17.0.21.1+2`
  - `ORG_GRADLE_PROJECT_DEV_ALLOW_DEBUG_SIGNING=true` *(explicit temporary fallback for APK/AAB builds because `android/key.properties` is absent)*
- **`flutter doctor -v` Verification:**
  - `[√]` Flutter `3.24.5` (`channel stable`, Dart `3.5.4`) at `C:\flutter`
  - `[√]` Windows Version (`10.0.26300.9974`)
  - `[√]` Android toolchain (`D:\Android\Sdk`, Platform `android-36`, Build-Tools `34.0.0`, Java `OpenJDK 17.0.21.1+2-LTS`, **all Android licenses accepted**)
  - `[√]` Chrome (`158.0.8127.108`), Android Studio (`2026.2.2`)
  - `[!]` Visual Studio missing C++ Desktop workload *(affects Windows desktop C++ builds only; does not affect Android APK/AAB builds)*
  - **Attached Mobile Devices (`adb devices -l`):** Empty (no physical device attached, no AVD `emulator.exe` installed in `D:\Android\Sdk`).

---

## 6. Flutter Analyze Results

Command: `flutter analyze` (after `flutter clean` and `flutter pub get`):
- **Result:** `No issues found! (ran in 5.4s)` — **Exit code `0`**.
- Static scan across `lib/*.dart` for development URLs (`localhost:5190`, `10.0.2.2`, `192.168`), `badCertificateCallback`, and `print`/`debugPrint` secret leaks returned **0 hits**.

---

## 7. Flutter Test Results

Command: `flutter test --reporter expanded`:
- **Result:** **24/24 passed, 0 failed, 0 skipped** — **Exit code `0`**.

---

## 8. APK Build Result

Command:
```powershell
flutter build apk --release --dart-define=API_BASE_URL=http://178.104.126.99:3951/api/v1
```
*(with `ORG_GRADLE_PROJECT_DEV_ALLOW_DEBUG_SIGNING=true`)*
- **Exit Code:** `0` (`APK_EXIT=0`)
- **Output Path:** `C:\Users\haror\OneDrive\Desktop\Mawaidi\mawaidi_mobile_app\build\app\outputs\flutter-apk\app-release.apk`
- **Build Timestamp:** `12/12/2026 5:36:05 PM`
- **Package Name:** `jo.mawaidi.mawaidi_mobile_app`
- **Version Name / Version Code:** `1.0.0` / `1` (`compileSdkVersion='36'`, `platformBuildVersionCode=36`)

---

## 9. AAB Build Result

Command:
```powershell
flutter build appbundle --release --dart-define=API_BASE_URL=http://178.104.126.99:3951/api/v1
```
*(with `ORG_GRADLE_PROJECT_DEV_ALLOW_DEBUG_SIGNING=true`)*
- **Exit Code:** `0` (`AAB_EXIT=0`)
- **Output Path:** `C:\Users\haror\OneDrive\Desktop\Mawaidi\mawaidi_mobile_app\build\app\outputs\bundle\release\app-release.aab`
- **Build Timestamp:** `12/12/2026 5:36:26 PM`

---

## 10. APK & AAB File Sizes

| Artifact | Path | Size (Bytes) | Reported Size |
|---|---|---|---|
| **APK** | `mawaidi_mobile_app\build\app\outputs\flutter-apk\app-release.apk` | `53,741,374` bytes | `51.3 MB` (`51.25 MiB`) |
| **AAB** | `mawaidi_mobile_app\build\app\outputs\bundle\release\app-release.aab` | `25,836,138` bytes | `24.6 MB` (`24.64 MiB`) |

---

## 11. Signing & Structural Verification

- **Signing Status:** **NOT signed with a production Google Play upload key.** `android/key.properties` and a release `.jks`/`.keystore` file were not present in the workspace, so both artifacts were signed using the local Android Debug fallback certificate via `ORG_GRADLE_PROJECT_DEV_ALLOW_DEBUG_SIGNING=true`. (`build.gradle` remains fail-closed if `key.properties` is missing and this temporary flag is not set.)
- **`apksigner verify --verbose --print-certs` (APK):**
  - Exit Code: `0` (`Verifies`)
  - v1 Scheme: `true` | v2 Scheme: `true` | v3/v4: `false`
  - Signer Certificate DN: `C=US, O=Android, CN=Android Debug` (RSA 2048-bit)
  - SHA-256 Digest: `107c2abd1dea3db8e72fabb1e04b37defc014f6b8031789e5594ba8cb7bd7e54`
- **`jarsigner -verify -certs` & `keytool -printcert -jarfile` (AAB):**
  - Exit Code: `0` (`jar verified.`)
  - Owner / Issuer: `C=US, O=Android, CN=Android Debug` (Valid `Mon Dec 07 07:33:32 EET 2026` until `Wed Nov 29 07:33:32 EET 2056`)
  - SHA-256 Digest: `10:7C:2A:BD:1D:EA:3D:B8:E7:2F:AB:B1:E0:4B:37:DE:FC:01:4F:6B:80:31:78:9E:55:94:BA:8C:B7:BD:7E:54`
- **APK Manifest & Resource Tree Verification (`aapt2 dump`):**
  - `allowBackup=false`
  - `usesCleartextTraffic=false`
  - `networkSecurityConfig=@0x7f100002` (`resource 0x7f100002 xml/network_security_config` present as `res/8G.xml`)

---

## 12. Runtime Connectivity & Smoke Test Results

- **Independent Cloud API Connectivity (Verified directly over HTTP):**
  - Confirmed live responses from `http://178.104.126.99:3951/api/v1` for `/health/db` (`200`), `/clinics` (`200`, `[]`), `/specialties` (`200`, `[]`), `/locations` (`200`, `[]`), `/patient/auth/login` (`401` JSON error on invalid test credentials), and static portals (`/clinic-portal.html`, `/super-admin.html`).
- **On-Device / Emulator APK Runtime Smoke Test (Blocked — Not Executed):**
  - No physical Android device (`adb devices -l` returned empty) and no Android Emulator (`D:\Android\Sdk\emulator\emulator.exe` absent) are available on this host.
  - Furthermore, the cloud `/api/v1/clinics` catalog currently returns `[]` (no seeded clinics, doctors, images, or test patient accounts).
  - Therefore, steps 1–12 of live APK installation, UI rendering, clinic image loading, slot selection, booking creation, cancellation, and token persistence **could not be executed on a live Android runtime** and are **not claimed as tested at runtime** beyond unit/widget tests (`24/24`) and direct server HTTP endpoint probes.

---

## 13. Remaining Production Deployment Requirements

1. **Provision HTTPS / TLS Termination on the Cloud Server:**
   - Configure a valid domain name and trusted TLS certificate (e.g., NGINX/Caddy/reverse proxy on `:443` forwarding to Kestrel with `KnownProxies` and `Cors:AllowedOrigins` configured).
   - Remove the `<domain-config cleartextTrafficPermitted="true">` block for `178.104.126.99` from [network_security_config.xml](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/app/src/main/res/xml/network_security_config.xml) and update `defaultBaseUrl` / rebuild with `--dart-define=API_BASE_URL=https://<your-api-domain>/api/v1`.
2. **Provision Android Upload Signing Keystore:**
   - Create/place the production `.jks` keystore outside Git and configure `mawaidi_mobile_app/android/key.properties` (`storeFile`, `storePassword`, `keyAlias`, `keyPassword`), then rebuild APK/AAB cleanly without `ORG_GRADLE_PROJECT_DEV_ALLOW_DEBUG_SIGNING`.
3. **Cloud Data Seeding & On-Device QA:**
   - Seed clinics, doctors, schedules, and a dedicated test patient account on the cloud API, then execute full Phase 9 E2E smoke tests on a real Android device over HTTPS before store submission.
4. **Optional Toolchain Cleanup:**
   - Updating `ndkVersion = "26.1.10909125"` in [build.gradle](file:///C:/Users/haror/OneDrive/Desktop/Mawaidi/mawaidi_mobile_app/android/app/build.gradle) eliminates the plugin NDK `25.1` vs `26.1` build warning (ensure NDK 26 is installed under `D:\Android\Sdk\ndk` before changing).

---

## 14. Unresolved Blockers & Build Observations

- **Blocker 1 — No Cloud TLS/HTTPS:** `https://178.104.126.99:3951` fails TLS handshake; `https://178.104.126.99` fails certificate trust. Scoped temporary HTTP exception prevents this build from being production-secure.
- **Blocker 2 — Missing Release Keystore (`android/key.properties`):** Artifacts could only be generated via `ORG_GRADLE_PROJECT_DEV_ALLOW_DEBUG_SIGNING=true` fallback (`CN=Android Debug`), not a store upload key.
- **Blocker 3 — No Android Emulator/Device & Empty Cloud Catalog:** End-to-end APK runtime smoke tests (login, clinic listing/images, slot fetch, booking, cancellation, logout) could not run locally.
- **Non-Blocking Build Warnings Observed:** Android Gradle plugins warn that `ndkVersion = "25.1.8937393"` is lower than `26.1.10909125`, and Kotlin daemon incremental compilation logged a transient `shared_preferences_android` `dirty-sources.txt` lock exception before falling back cleanly and completing `assembleRelease` (`APK_EXIT=0`) and `bundleRelease` (`AAB_EXIT=0`).
