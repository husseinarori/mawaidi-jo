# دليل بناء وتثبيت تطبيق مواعيدي (Mawaidi) على الآيفون (iOS) عبر GitHub Actions وWindows

هذا الدليل العملي يشرح لك خطوة بخطوة كيفية بناء تطبيق **مواعيدي (Mawaidi)** لنظام **iOS** باستخدام **GitHub Actions (macOS Runner)** من جهاز **Windows** دون الحاجة لشراء Mac أو اشتراك Apple Developer المدفوع، ثم توقيع ملف `.ipa` مجاناً وتثبيته على هاتفك **iPhone 15 Pro Max** عبر حساب Apple مجاني (Personal Team).

---

## 1. كيف يعمل المشروع الحالي مع مستودع Git

- مشروع Flutter موجود داخل المجلد: `mawaidi_mobile_app/`.
- يتشارك التطبيق نفس الواجهات والمنطق والربط البرمجي مع نسخة Android دون أي تعديل على تجربة المستخدم أو الخادم الخلفي `.NET 8`.
- المستودع الحالي مربوط على GitHub بالمسار: `origin -> https://github.com/husseinarori/mawaidi-jo.git` والفرع الرئيسي هو `main`.
- **هام:** لم يتم حفظ أي كلمات مرور أو شهادات Apple أو ملفات قواعد بيانات أو مفاتيح سرية داخل GitHub؛ يتم البناء في السحابة **بدون توقيع (`--no-codesign`)** ثم توقّع التطبيق محلياً على جهازك باستخدام حساب Apple المجاني الخاص بك فقط.

---

## 2. كيف تمت تهيئة مشروع iOS

تمت تهيئة مجلد `mawaidi_mobile_app/ios/` مع الحفاظ التام على `lib/` و`android/`:
- **اسم التطبيق الظاهر:** `Mawaidi`
- **معرّف الحزمة (Bundle Identifier):** `jo.mawaidi.mawaidiMobileApp`
- **أقل إصدار مدعوم للنظام:** `iOS 13.0` (`Podfile` و`project.pbxproj`) ليتوافق بسلاسة مع جميع الحزم (مثل التخزين الآمن `Keychain` والإشعارات المحلية والروابط).
- **الإشعارات المحلية والتخزين الآمن:** تم ربط `UNUserNotificationCenter.delegate` في `AppDelegate.swift` وإعداد `IOSOptions` لحفظ الرموز الأمنية في Keychain دون مزامنتها على iCloud، وإضافة مخططات الاتصال والخرائط (`tel`, `comgooglemaps`, `maps`) في `Info.plist`.
- **أمان الاتصال السحابي (ATS):** نظراً لأن الخادم الاختباري الحالي يعمل على `http://178.104.126.99:3951/api/v1` (HTTP فقط)، تم الإبقاء على حماية **App Transport Security** مفعّلة بالكامل، مع استثناء مؤقت ومحصور **بالمضيف `178.104.126.99` وحده فقط** لحين تفعيل HTTPS.

---

## 3. كيف يعمل GitHub Actions لبناء نسخة iOS السحابية

تم إنشاء ملف سير العمل: `.github/workflows/ios-build.yml`.
عند تشغيله على خادم **macOS** من GitHub:
1. يسحب الكود من المستودع.
2. يثبّت Flutter SDK الإصدار `3.24.5` (`stable`).
3. ينفّذ `flutter pub get` و`flutter analyze` و`flutter test`.
4. يثبّت حزم CocoaPods الخاصة بـ iOS (`pod install --repo-update`).
5. يبني نسخة Release بدون توقيع بالأمر:
   `flutter build ios --release --no-codesign --dart-define=API_BASE_URL=...`
6. يتحقق من وجود `build/ios/iphoneos/Runner.app` ثم يضغطها داخل مجلد `Payload/Runner.app` في ملف باسم:
   **`Mawaidi-iOS-Unsigned.ipa`**
7. يرفع المخرجات وسجلات البناء كـ Artifact باسم **`Mawaidi-iOS-IPA`** (تبقى صالحة للتحميل لمدة 30 يوماً).

> [!IMPORTANT]
> **ملاحظة حول رصيد GitHub Actions وخصوصية المستودع:**
> خوادم `macos-latest` تستهلك دقائق أكبر مقارنة بـ Linux (عادةً بمضاعف x10 في المستودعات الخاصة). المستودع الحالي ظاهرياً على حالته ولم يتم تغيير خصوصيته، وإذا قمت بتحويله لمستودع خاص (Private) فتأكّد من رصيد الدقائق المجانية الشهرية لديك في إعدادات GitHub Billing قبل التشغيل المتكرر.

---

## 4. كيف تدفع التعديلات وتشغّل البناء يدوياً على GitHub

### الخطوة أ: مراجعة ورفع تعديلات iOS والـ Workflow إلى GitHub
تأكّد أولاً في Git أن التعديلات الجاهزة لا تحتوي على أسرار ثم ادفع التغييرات إلى فرع `main` (أو الفرع الذي تختاره):
```powershell
cd C:\Users\haror\OneDrive\Desktop\Mawaidi
git status
# تأكد من مراجعة الملفات قبل الإضافة:
git add .github/workflows/ios-build.yml .gitignore mawaidi_mobile_app/ios mawaidi_mobile_app/lib mawaidi_mobile_app/test mawaidi_mobile_app/.metadata docs/ios
git commit -m "Prepare iOS project, compatibility fixes, and macOS CI unsigned IPA build"
git push origin main
```
*(ملاحظة: بمجرد الـ Push إلى `main` سيعمل البناء تلقائياً لأن المسارات ضمن `paths` محددة، أو يمكنك تشغيله يدوياً متى شئت.)*

### الخطوة ب: تشغيل البناء يدوياً (`workflow_dispatch`)
1. افتح مستودعك على GitHub في المتصفح: `https://github.com/husseinarori/mawaidi-jo`
2. اضغط على تبويب **Actions** من الأعلى.
3. من القائمة الجانبية اختر **Mawaidi iOS Build (Unsigned IPA)**.
4. اضغط على زر **Run workflow**.
5. تأكّد من الفرع `main`، ويمكنك ترك حقل **`api_base_url`** على القيمة الافتراضية `http://178.104.126.99:3951/api/v1` أو إدخال رابط `https://...` لاحقاً عند تفعيل TLS، ثم اضغط **Run workflow**.

---

## 5. كيف تراقب البناء

1. بعد الثواني الأولى ستظهر عملية جديدة (باللون الأصفر) في تبويب **Actions**.
2. اضغط على اسم التشغيل ثم على وظيفة **Build Mawaidi iOS (Unsigned IPA)** لمتابعة خطوات `flutter analyze` و`flutter test` و`pod install` و`flutter build ios --release --no-codesign` وتغليف الـ IPA مباشرة.
3. عند نجاح جميع الخطوات ستتحول العلامة إلى اللون الأخضر `✓`.
4. في حال فشل أي خطوة، ستبقى ملفات السجلات (`pod-install.log`, `flutter-build-ios.log`) مرفوعة في نفس الصفحة لمراجعتها.

---

## 6. كيف تحمّل ملف الـ IPA إلى جهاز Windows

1. في صفحة التشغيل المكتمل في GitHub Actions، انزل إلى قسم **Artifacts** في الأسفل.
2. اضغط على **`Mawaidi-iOS-IPA`** لتحميل الملف المضغوط (`.zip`).
3. فك الضغط على جهاز Windows لتجد بالداخل:
   - **`Mawaidi-iOS-Unsigned.ipa`** (ملف التطبيق غير الموقّع — لا يمكن تثبيته مباشرة على الآيفون قبل التوقيع).
   - `BUILD_INFO.txt` (تفاصيل الإصدار والمعرّف ووقت البناء).

---

## 7. كيف توقّع الـ IPA مجاناً على Windows وتثبّته على iPhone 15 Pro Max

بما أن الملف الناتج **Unsigned** (غير موقّع)، تحتاج إلى أداة مجانية مثل **Sideloadly** على Windows لتوقيعه بشهادة Apple المجانية (Personal Team) وإرساله للهاتف:

### التحضير على Windows:
1. تأكد من تثبيت **iTunes (النسخة الكلاسيكية من موقع Apple أو برامج التعريف، وليس من Microsoft Store فقط إذا لم يتعرف على الجهاز)** + **iCloud** على Windows (حتى يتعرف نظام Windows على اتصال USB بالآيفون).
2. حمّل وثبّت أداة **Sideloadly** الرسمية من موقعها (`https://sideloadly.io/`).

### خطوات التوقيع والتثبيت:
1. وصّل **iPhone 15 Pro Max** بجهاز Windows عبر كابل USB-C واضغط على **وثوق (Trust This Computer)** على شاشة الآيفون وأدخل رمز القفل.
2. افتح برنامج **Sideloadly** على Windows.
3. تأكد أن هاتفك **iPhone 15 Pro Max** ظاهر في خانة **iDevice**.
4. اسحب ملف **`Mawaidi-iOS-Unsigned.ipa`** وأفلته على أيقونة **IPA** في البرنامج.
5. أدخل بريدك في **Apple Account** في الحقل المخصص. *(لن يُرسل البريد لأي جهة خارج خدمات Apple الرسمية؛ أدخل بياناتك داخل Sideloadly فقط).*
6. اضغط **Start**، وعند الطلب أدخل كلمة مرور حساب Apple ورمز التحقق الثنائي (2FA).
7. انتظر رسالة **Done** — سيظهر تطبيق **Mawaidi** مباشرة على شاشة الآيفون الرئيسية.

---

## 8. تفعيل وضع المطور والثقة بالشهادة على iPhone 15 Pro Max

عند محاولة فتح التطبيق لأول مرة على iOS 16/17/18 قد تظهر رسالة تفيد بأن المطور غير موثوق أو أن وضع المطور مطلوب:

1. **الوثوق بملف المطور:**
   - افتح **الإعدادات (Settings)** ← **عام (General)** ← **VPN وإدارة الجهاز (VPN & Device Management)**.
   - ضمن **Developer App** اضغط على بريد حسابك في Apple.
   - اضغط **الوثوق بـ "..." (Trust)** ثم أكد الاختيار (يتطلب اتصال الهاتف بالإنترنت).
2. **تفعيل وضع المطور (Developer Mode):**
   - افتح **الإعدادات (Settings)** ← **الخصوصية والأمان (Privacy & Security)** ← انزل للأسفل إلى **وضع المطور (Developer Mode)**.
   - فعّل الخيار وأعد تشغيل الهاتف وعند إعادة التشغيل اختر **Turn On** وأدخل رمز القفل.
3. افتح تطبيق **Mawaidi** واختبر تسجيل الدخول والعيادات والمواعيد.

---

## 9. انتهاء صلاحية الشهادة المجانية (كل 7 أيام) والتجديد

- يفرض حساب Apple المجاني (**Personal Team**) قيداً أمنياً يجعل صلاحية توقيع التطبيق تنتهي بعد **7 أيام** من التثبيت، بالإضافة إلى حد أقصى غالباً لا يتجاوز **3 تطبيقات** موقعة مجاناً في الوقت نفسه على الجهاز.
- **عند انتهاء الـ 7 أيام** سيتوقف التطبيق عن الفتح وظهور رسالة عدم توفره.
- **طريقة التجديد:**
  1. وصّل الآيفون مجدداً بالكمبيوتر (أو فعّل خيار Wi-Fi Sideloading في Sideloadly).
  2. أعد اختيار نفس ملف `Mawaidi-iOS-Unsigned.ipa` واضغط **Start** في Sideloadly باستخدام نفس الـ Apple ID.
  3. **ملاحظة:** إعادة التثبيت فوق التطبيق الحالي بالمعرّف نفسه تحافظ غالباً على بيانات الجلسة دون حذفها.

---

## 10. كيفية إعادة البناء بعد أي تعديل مستقبلي على التطبيق

1. عدّل الكود محلياً على Windows وتحقق منه عبر:
   ```powershell
   cd C:\Users\haror\OneDrive\Desktop\Mawaidi\mawaidi_mobile_app
   flutter analyze
   flutter test
   ```
2. ارفع التعديلات إلى GitHub على فرع `main`:
   ```powershell
   git add ...
   git commit -m "Update Mawaidi app"
   git push origin main
   ```
3. سينطلق مسار **Mawaidi iOS Build (Unsigned IPA)** تلقائياً، أو يمكنك تشغيله يدوياً من تبويب **Actions**، ثم تحميل الـ IPA الجديد وتوقيعه في Sideloadly.

---

## 11. تشخيص وحل المشاكل الشائعة

| المشكلة | السبب المحتمل | الحل |
|---|---|---|
| خطأ `Unable to install` أو `ApplicationVerificationFailed` في Sideloadly | وصول الجهاز إلى حد 3 تطبيقات موقّعة بحساب مجاني، أو تعارض مع معرّف سابق | احذف تطبيقات أخرى مثبتة عبر Sideloadly أو أعد المحاولة بعد التحقق من مساحة التوقيع المجانية (3 slots). |
| رسالة `Untrusted Developer` عند فتح التطبيق | عدم تفعيل الثقة لشهادة حسابك | اذهب إلى Settings ← General ← VPN & Device Management واختر **Trust**. |
| التطبيق يتعطل عند الإقلاع أو لا يتصل بالخادم | عنوان API غير متاح، أو أن الهاتف متصل بشبكة تمنع المنفذ `3951`، أو تغيّر رابط الخادم | تأكد من وصول الهاتف إلى `http://178.104.126.99:3951/api/v1/health/db` في Safari. وعند التحويل إلى HTTPS مستقبلاً مرّر الرابط الجديد في `api_base_url`. |
| فشل `pod install` في GitHub Actions | تحديث عابر في CocoaPods specs أو توافق إصدار | شغّل `workflow_dispatch` مجدداً أو راجع ملف `pod-install.log` المرفق في Artifact لنفس التشغيل. |
| تحذير الأمان حول HTTP | الخادم الاختباري الحالي يستخدم `http://` غير مشفر | التثبيت مخصص للاختبار الشخصي فقط. قبل نشر التطبيق في App Store يجب تفعيل شهادة HTTPS/TLS على الخادم وإزالة الاستثناء المؤقت لـ `178.104.126.99` من `ios/Runner/Info.plist`. |
