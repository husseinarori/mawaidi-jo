/* ==========================================================================
   Mawaidi Clinics — Clinic Portal Application (Sprint 1)
   Connected directly to real /api/v1/portal & /api/v1/auth endpoints
   ========================================================================== */

function resolvePortalServerOrigin() {
  const defaultOrigin = window.location.protocol === "file:" ? "http://localhost:5190" : window.location.origin;
  const allowOrigin = (raw) => {
    try {
      const u = new URL(String(raw || "").trim());
      if (u.protocol === "https:") return u.origin;
      if (u.protocol === "http:" && (u.hostname === "localhost" || u.hostname === "127.0.0.1" || u.origin === "http://178.104.126.99:3951")) {
        return u.origin;
      }
    } catch (_) {}
    return "";
  };
  try {
    const qp = new URLSearchParams(window.location.search).get("apiBase");
    if (qp) {
      const clean = allowOrigin(qp);
      if (clean) {
        sessionStorage.setItem("mawaidi_api_origin", clean);
        return clean;
      }
    }
    const stored = allowOrigin(sessionStorage.getItem("mawaidi_api_origin"));
    if (stored) return stored;
  } catch (_) {}
  return defaultOrigin;
}

const SERVER_ORIGIN = resolvePortalServerOrigin();
const API_ROOT = `${SERVER_ORIGIN}/api/v1`;

let allAppointments = [];
let portalDoctors = [];
let portalSpecialties = [];
let portalStaff = [];
let portalBlockedPatients = [];
let dashboardData = null;
let currentClinicId = null;
let currentClinicUser = null;
let currentView = "dashboard";
let portalSyncTimer = null;
let isSyncingPortal = false;
let hasLoadedOnce = false;
let lastLoadError = false;
let lastAutoApprove = null;
let activeDrawerApptId = null;
let refreshInFlightPromise = null;
let portalNotificationEvents = null;
const inFlightPortalActions = new Set();

// Appointments pagination
let apptPage = 1;
const APPT_PAGE_SIZE = 10;

function formatTelUri(rawPhone) {
  const cleaned = String(rawPhone || "").replace(/[^\d+]/g, "").trim();
  return cleaned ? `tel:${cleaned}` : "";
}

function copyPhoneNumber(rawPhone) {
  const val = String(rawPhone || "").trim();
  if (!val) return;
  if (navigator.clipboard?.writeText) {
    navigator.clipboard.writeText(val).then(() => {
      MawaidiUI.toast(MawaidiUI.getLang() === "en" ? "Phone copied" : "تم نسخ رقم الهاتف", "ok");
    }).catch(() => {});
  }
}

function renderPhoneLinkHtml(rawPhone, extraStyle = "") {
  const display = MawaidiUI.escapeHtml(rawPhone || "");
  const telHref = formatTelUri(rawPhone);
  if (!telHref) return `<span class="mwd-num">${display || "—"}</span>`;
  const callTitle = MawaidiUI.getLang() === "en" ? "Call patient" : "اتصال مباشر بالمريض";
  const copyTitle = MawaidiUI.getLang() === "en" ? "Copy phone number" : "نسخ رقم الهاتف";
  return `
    <span class="mwd-phone-wrap js-stop-prop" style="${extraStyle}">
      <a href="${MawaidiUI.escapeHtml(telHref)}" class="mwd-phone-link mwd-num js-stop-prop" title="${MawaidiUI.escapeHtml(callTitle)}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M22 16.92v3a2 2 0 0 1-2.18 2 19.79 19.79 0 0 1-8.63-3.07 19.5 19.5 0 0 1-6-6 19.79 19.79 0 0 1-3.07-8.67A2 2 0 0 1 4.11 2h3a2 2 0 0 1 2 1.72 12.84 12.84 0 0 0 .7 2.81 2 2 0 0 1-.45 2.11L8.09 9.91a16 16 0 0 0 6 6l1.27-1.27a2 2 0 0 1 2.11-.45 12.84 12.84 0 0 0 2.81.7A2 2 0 0 1 22 16.92z"/></svg>
        <span>${display}</span>
      </a>
      <button type="button" class="mwd-copy-mini-btn js-copy-phone" data-copy-phone="${display}" title="${MawaidiUI.escapeHtml(copyTitle)}" aria-label="${MawaidiUI.escapeHtml(copyTitle)}">
        <svg viewBox="0 0 24 24" width="12" height="12" fill="none" stroke="currentColor" stroke-width="2"><rect x="9" y="9" width="13" height="13" rx="2"/><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/></svg>
      </button>
    </span>
  `;
}

document.addEventListener("click", (e) => {
  const stopEl = e.target.closest(".js-stop-prop");
  if (stopEl) e.stopPropagation();
  const copyBtn = e.target.closest(".js-copy-phone");
  if (copyBtn) {
    e.stopPropagation();
    copyPhoneNumber(copyBtn.dataset.copyPhone || "");
  }
  const unblockBtn = e.target.closest(".js-unblock-phone");
  if (unblockBtn) {
    unblockPatientPhone(unblockBtn.dataset.unblockPhone || "");
  }
});

document.addEventListener("error", (e) => {
  const target = e.target;
  if (target && target.tagName === "IMG" && target.dataset.avatarFallback && target.parentElement) {
    target.parentElement.textContent = target.dataset.avatarFallback;
  }
}, true);

const MAWAIDI_LEGAL_TEXTS = {
  termsTitle: "شروط الاستخدام (شروط والأحكام)",
  privacyTitle: "الخصوصية وحماية البيانات",
  termsBody: `أولاً: سياسة الاستخدام (شروط والأحكام) — تطبيق مواعيدي
آخر تحديث: ديسمبر 2026
مرحباً بك في تطبيق مواعيدي (Mawaidi). باستخدامك للتطبيق أو إنشاء حساب فيه، فإنك توافق على الالتزام بشروط وأحكام الاستخدام التالية:
1. طبيعة الخدمة ونطاقها
- مواعيدي هو منصة تقنية تعمل كوسيط لتنظيم وحجز المواعيد الطبية بين المرضى والعيادات والمراكز الطبية المعتمدة داخل المملكة الأردنية الهاشمية.
- التطبيق لا يقدم استشارات أو تشخيصات أو خدمات طبية مباشرة، ولا يُعد بديلاً عن الرعاية الطبية الطارئة؛ في الحالات الطارئة يرجى التوجه فوراً إلى أقرب قسم طوارئ أو الاتصال بالدفاع المدني الأردني (911).
2. التسجيل وأمان الحساب
- يجب أن تكون البيانات المدخلة عند إنشاء الحساب (الاسم الكامل، رقم الهاتف الأردني، والبريد الإلكتروني إن وُجد) صحيحة ودقيقة ومحدّثة.
- يتحمل المستخدم المسؤولية الكاملة عن الحفاظ على سرية كلمة المرور وبيانات الدخول الخاصة بحسابه، وعن جميع الأنشطة التي تتم من خلاله.
- يحق لإدارة التطبيق إيقاف أو حظر أي حساب يثبت استخدامه لبيانات وهمية، أو إساءة استخدام نظام الحجز، أو تكرار الحجوزات الوهمية.
3. قواعد حجز المواعيد وتعديلها وإلغاؤها
- يخضع تأكيد الموعد لسياسة كل عيادة (سواء بالتأكيد التلقائي الفوري أو بعد مراجعة وموافقة إدارة العيادة).
- يلتزم المريض بالحضور في الموعد المحدد، وفي حال تعذّر الحضور يجب إلغاء الموعد أو طلب تعديله عبر التطبيق قبل وقت كافٍ لإتاحة الفرصة لمرضى آخرين.
- يحتفظ التطبيق والعيادات بحق اقتراح موعد بديل أو إلغاء الموعد في حال طرأ ظرف طارئ لدى الطبيب، مع إشعار المريض بذلك عبر التطبيق أو وسائل التواصل المسجلة.
- تكرار التغيب عن المواعيد المؤكدة دون إلغاء مسبق (No-Show) قد يعرّض الحساب للقيود أو الحظر المؤقت أو الدائم لحماية انتظام عمل العيادات.
4. حدود المسؤولية
- البيانات المعروضة لكل عيادة (أوقات الدوام، التخصصات، العنوان، رسوم الكشفية إن وُجدت) تُدار وتُحدّث من قِبل إدارة العيادة المعنية.
- لا يتحمل تطبيق مواعيدي أي مسؤولية قانونية أو طبية عن جودة الخدمات الطبية المقدمة داخل العيادات أو أي خلافات مالية أو طبية تنشأ بين المريض والعيادة.
5. الملكية الفكرية
- جميع حقوق الملكية الفكرية المتعلقة بتطبيق مواعيدي، بما في ذلك الاسم التجاري، الشعار، التصميم، البرمجيات، وقواعد البيانات، محفوظة ومملوكة لإدارة التطبيق، ويُحظر نسخها أو إعادة هندستها أو استغلالها دون إذن خطي مسبق.
6. التعديلات والقانون الواجب التطبيق
- يحق لإدارة التطبيق تحديث هذه الشروط من وقت لآخر، ويُعد استمرار استخدامك للتطبيق بعد التحديث موافقةً ضمنية على النسخة المعدّلة.
- تخضع هذه الشروط وتُفسّر وفقاً للقوانين والأنظمة المعمول بها في المملكة الأردنية الهاشمية.`,
  privacyBody: `ثانياً: سياسة الخصوصية — تطبيق مواعيدي
آخر تحديث: ديسمبر 2026
تلتزم إدارة تطبيق مواعيدي (Mawaidi) بحماية خصوصية مستخدميها وأمن بياناتهم الشخصية وفقاً لأفضل الممارسات الأمنية والتشريعات النافذة في المملكة الأردنية الهاشمية. توضح هذه السياسة كيفية جمع بياناتك واستخدامها وحمايتها.
1. البيانات التي نجمعها
عند استخدامك لتطبيق مواعيدي، قد نقوم بجمع البيانات التالية بالقدر اللازم لتقديم الخدمة فقط:
- بيانات الحساب والهوية: الاسم الكامل، رقم الهاتف الأردني (077 / 078 / 079)، والبريد الإلكتروني (اختياري).
- بيانات المواعيد: العيادة المختارة، التاريخ والوقت، حالة الحجز، وأي ملاحظات طبية أو إدارية يختار المريض إرفاقها للعيادة عند الحجز.
- البيانات التقنية والأمنية: نوع الجهاز، نظام التشغيل، عنوان بروتوكول الإنترنت (IP)، وسجلات الجلسات الأمنية لمنع الاختراق والوصول غير المصرح به.
2. كيفية استخدام البيانات
نستخدم البيانات المجمعة للأغراض التالية حصراً:
- إنشاء وإدارة حساب المريض وتوثيق الدخول الآمن.
- إتمام حجوزات المواعيد الطبية ومشاركتها مع العيادة التي اختارها المريض فقط.
- إرسال الإشعارات والتنبيهات المتعلقة بحالة الموعد (تأكيد، تعديل، إلغاء، أو تذكير قبل الموعد).
- تحسين أداء التطبيق ومنع الاحتيال والحجوزات الوهمية.
3. مشاركة البيانات مع أطراف ثالثة
- نحن لا نبيع ولا نؤجر بياناتك الشخصية لأي جهة إعلانية أو تسويقية تحت أي ظرف.
- تتم مشاركة بيانات الحجز الأساسية (الاسم، رقم الهاتف، تفاصيل الموعد وملاحظاته) فقط مع العيادة الطبية التي قمت بالحجز لديها لتمكينها من إدارة المعد واستقبالك.
- قد نستخدم مزودي بنية تحتية تقنية موثوقين (مثل خدمات الاستضافة أو إرسال الإشعارات) ضمن ضوابط سرية وأمان صارمة.
4. أمن البيانات وتخزينها
- نطبّق معايير حماية متقدمة لحماية بياناتك، تشمل تشفير كلمات المرور باستخدام خوارزميات تشفير أحادية الاتجاه (BCrypt)، وتأمين جلسات الدخول برموز موثقة (JWT وRefresh Tokens)، وعزل بيانات كل عيادة عن الأخرى (Multi-Tenant Isolation)، وتسجيل عمليات التدقيق الأمني.
- تُخزّن رموز الجلسات على هاتفك داخل مساحة التخزين الآمنة المشفرة (Secure Storage).
5. حقوق المستخدم وحذف الحساب
يحق لك في أي وقت:
- الاطلاع على بياناتك الشخصية وتعديلها من خلال صفحة الملف الشخصي في التطبيق.
- تغيير كلمة المرور وإبطال جميع الجلسات النشطة على الأجهزة الأخرى.
- طلب حذف حسابك وبياناتك الشخصية المرتبطة به عبر إعدادات التطبيق أو التواصل مع فريق الدعم الفني، مع مراعاة الاحتفاظ بالسجلات الأساسية التي يتطلبها القانون أو توثيق المعاملات الطبية السابقة للعيادات.`
};

function openLegalModal(kind) {
  const modal = document.getElementById("legalModal");
  const titleEl = document.getElementById("legalModalTitle");
  const bodyEl = document.getElementById("legalModalBody");
  if (!modal || !titleEl || !bodyEl) return;
  const isPrivacy = kind === "privacy";
  titleEl.textContent = isPrivacy ? MAWAIDI_LEGAL_TEXTS.privacyTitle : MAWAIDI_LEGAL_TEXTS.termsTitle;
  bodyEl.textContent = isPrivacy ? MAWAIDI_LEGAL_TEXTS.privacyBody : MAWAIDI_LEGAL_TEXTS.termsBody;
  modal.classList.add("open");
}

function closeLegalModal() {
  document.getElementById("legalModal")?.classList.remove("open");
}

// Calendar state — always anchored to Jordan (Asia/Amman) calendar date
function formatLocalIso(d) {
  try {
    return new Intl.DateTimeFormat("en-CA", {
      timeZone: "Asia/Amman",
      year: "numeric",
      month: "2-digit",
      day: "2-digit"
    }).format(d);
  } catch {
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, "0");
    const day = String(d.getDate()).padStart(2, "0");
    return `${y}-${m}-${day}`;
  }
}

let calMode = "day";
let calCursorDate = formatLocalIso(new Date());

function getToken() { return sessionStorage.getItem("mwd_clinic_token") || ""; }
function setToken(t) {
  if (t) sessionStorage.setItem("mwd_clinic_token", t);
  else sessionStorage.removeItem("mwd_clinic_token");
}
function getRefreshToken() { return sessionStorage.getItem("mwd_clinic_refresh") || ""; }
function setRefreshToken(rt) {
  if (rt) sessionStorage.setItem("mwd_clinic_refresh", rt);
  else sessionStorage.removeItem("mwd_clinic_refresh");
}

function getStoredUser() {
  if (currentClinicUser) return currentClinicUser;
  try {
    const raw = sessionStorage.getItem("mwd_clinic_user");
    if (raw) {
      currentClinicUser = JSON.parse(raw);
      return currentClinicUser;
    }
  } catch (_) {}
  const p = decodeJwtPayload();
  if (p) {
    currentClinicUser = {
      id: Number(p.clinicUserId || 0),
      fullName: p.fullName || p.clinicNameAr || p.clinicCode || "Clinic User",
      usernameOrEmail: p.name || "",
      role: p["http://schemas.microsoft.com/ws/2008/06/identity/claims/role"] || p.role || "ClinicOwner"
    };
  }
  return currentClinicUser;
}

function setStoredUser(user) {
  currentClinicUser = user || null;
  if (user) {
    sessionStorage.setItem("mwd_clinic_user", JSON.stringify(user));
  } else {
    sessionStorage.removeItem("mwd_clinic_user");
  }
}

function decodeJwtPayload() {
  const tok = getToken();
  if (!tok || tok.split(".").length !== 3) return null;
  try {
    return JSON.parse(atob(tok.split(".")[1].replace(/-/g, "+").replace(/_/g, "/")));
  } catch (_) {
    return null;
  }
}

function isClinicOwner() {
  const u = getStoredUser();
  const role = String(u?.role || "");
  return role === "ClinicOwner" || role === "ClinicAdmin";
}

function getRoleLabel(roleOverride = null) {
  const u = getStoredUser();
  const role = String(roleOverride || u?.role || "ClinicOwner");
  return role === "Receptionist" ? MawaidiUI.t("roleReceptionist") : MawaidiUI.t("roleOwner");
}

function applyRoleVisibility() {
  const owner = isClinicOwner();
  document.querySelectorAll('[data-owner-only="true"]:not(.mwd-view)').forEach(el => {
    el.classList.toggle("hidden", !owner);
  });

  const navDocsLabel = document.getElementById("navDoctorsLabel");
  const docsTitle = document.getElementById("doctorsViewTitle");
  const docsSub = document.getElementById("doctorsViewSubtitle");
  if (navDocsLabel) navDocsLabel.textContent = MawaidiUI.t(owner ? "tabDoctors" : "tabDoctorsReadOnly");
  if (docsTitle) docsTitle.textContent = MawaidiUI.t(owner ? "tabDoctors" : "tabDoctorsReadOnly");
  if (docsSub) docsSub.textContent = MawaidiUI.t(owner ? "subDoctors" : "subDoctorsReadOnly");

  const u = getStoredUser();
  const fullName = u?.fullName || dashboardData?.clinicNameAr || "Clinic User";
  const isRec = String(u?.role || "") === "Receptionist";
  const roleText = getRoleLabel();

  const el = id => document.getElementById(id);
  if (el("sidebarUserName")) el("sidebarUserName").textContent = fullName;
  if (el("sidebarRoleBadge")) {
    el("sidebarRoleBadge").textContent = roleText;
    el("sidebarRoleBadge").className = `mwd-role-pill ${isRec ? "receptionist" : "owner"}`;
  }
  if (el("headerUserDisplay")) el("headerUserDisplay").textContent = fullName;
  if (el("headerRoleBadge")) {
    el("headerRoleBadge").textContent = roleText;
    el("headerRoleBadge").className = `mwd-badge ${isRec ? "info" : "ok"}`;
  }
  if (el("profileUserName")) el("profileUserName").textContent = fullName;
  if (el("profileRoleBadge")) {
    el("profileRoleBadge").textContent = roleText;
    el("profileRoleBadge").className = `mwd-badge ${isRec ? "info" : "ok"}`;
  }

  if (!owner && (currentView === "staff" || currentView === "settings")) {
    switchView("dashboard");
  }
}

function authHeaders(isFormData = false) {
  const h = { "Authorization": "Bearer " + getToken() };
  if (!isFormData) h["Content-Type"] = "application/json";
  return h;
}

async function refreshPortalSession() {
  if (refreshInFlightPromise) return refreshInFlightPromise;

  refreshInFlightPromise = (async () => {
    const rt = getRefreshToken();
    if (!rt) return false;
    try {
      const res = await fetch(`${API_ROOT}/auth/refresh`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ refreshToken: rt })
      });
      if (!res.ok) return false;
      const d = await res.json().catch(() => ({}));
      const newTok = d.token || d.Token || "";
      const newRt = d.refreshToken || d.RefreshToken || "";
      if (!newTok) return false;
      setToken(newTok);
      if (newRt) setRefreshToken(newRt);
      return true;
    } catch (_) {
      return false;
    } finally {
      refreshInFlightPromise = null;
    }
  })();

  return refreshInFlightPromise;
}

async function portalFetch(url, opts = {}, retryOn401 = true) {
  const isFormData = typeof FormData !== "undefined" && opts.body instanceof FormData;
  const headers = { ...authHeaders(isFormData), ...(opts.headers || {}) };
  const res = await fetch(url, { ...opts, headers });

  const isRefreshOrLogin = url.includes("/auth/refresh") || url.includes("/portal/login");
  if (res.status === 401 && retryOn401 && !isRefreshOrLogin) {
    const refreshed = await refreshPortalSession();
    if (refreshed) {
      return portalFetch(url, opts, false);
    }
    logout(true);
    return res;
  }

  if (res.status === 401) {
    logout(true);
    return res;
  }

  if (res.status === 403) {
    MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  } else if (res.status === 429) {
    MawaidiUI.toast(
      MawaidiUI.getLang() === "en"
        ? "Too many requests. Please wait a moment."
        : "تم إرسال طلبات كثيرة خلال وقت قصير، يرجى الانتظار قليلاً.",
      "err"
    );
  }

  return res;
}

function applyTranslations() {
  const lang = MawaidiUI.getLang();
  document.querySelectorAll("[data-lang-btn]").forEach(btn => {
    btn.classList.toggle("active", btn.getAttribute("data-lang-btn") === lang);
  });
  document.querySelectorAll("[data-i18n]").forEach(el => {
    el.textContent = MawaidiUI.t(el.getAttribute("data-i18n"));
  });
  document.querySelectorAll("[data-i18n-ph]").forEach(el => {
    el.placeholder = MawaidiUI.t(el.getAttribute("data-i18n-ph"));
  });
  updateHeaderTitle();
  updateAutoApproveChip();
  if (getToken()) applyRoleVisibility();
  if (getToken() && hasLoadedOnce) {
    renderDashboard();
    renderAppointments();
    renderCalendar();
    renderDoctorsDirectory();
    renderStaffList();
    renderBlockedPatients();
    if (activeDrawerApptId) openDetailsDrawer(activeDrawerApptId, true);
  }
}

function changeLang(lang) {
  MawaidiUI.setLang(lang, () => applyTranslations());
}

function showBanner(elId, text, type = "ok") {
  const el = document.getElementById(elId);
  if (!el) return;
  el.textContent = text;
  el.className = `mwd-banner ${type}`;
}

function clearBanner(elId) {
  const el = document.getElementById(elId);
  if (!el) return;
  el.className = "mwd-banner hidden";
  el.textContent = "";
}

/* ==========================================================================
   Sidebar, Header Popovers & Navigation
   ========================================================================== */
function openMobileSidebar() {
  document.getElementById("portalSidebar").classList.add("is-open");
  document.getElementById("sidebarBackdrop").classList.add("is-open");
}

function closeMobileSidebar() {
  document.getElementById("portalSidebar").classList.remove("is-open");
  document.getElementById("sidebarBackdrop").classList.remove("is-open");
}

function toggleSidebarCollapse() {
  document.getElementById("portalSidebar").classList.toggle("is-collapsed");
}

function mwdToggleMenu(id, event) {
  if (event) event.stopPropagation();
  const target = document.getElementById(id);
  const wasOpen = target.classList.contains("open");
  closePopovers();
  if (!wasOpen) target.classList.add("open");
}

function closePopovers() {
  document.querySelectorAll(".mwd-popover.open").forEach(el => el.classList.remove("open"));
}

document.addEventListener("click", (e) => {
  if (!e.target.closest(".mwd-popover-wrap")) {
    closePopovers();
  }
});

function updateHeaderTitle() {
  const owner = isClinicOwner();
  const map = {
    dashboard: "tabDashboard",
    appts: "tabAppts",
    calendar: "tabCalendar",
    doctors: owner ? "tabDoctors" : "tabDoctorsReadOnly",
    staff: "tabStaff",
    blocked: "tabBlocked",
    manual: "tabManual",
    settings: "tabSettings"
  };
  const label = MawaidiUI.t(map[currentView] || "tabDashboard");
  const titleEl = document.getElementById("headerPageTitle");
  const crumbEl = document.getElementById("breadcrumbCurrent");
  if (titleEl) titleEl.textContent = label;
  if (crumbEl) crumbEl.textContent = label;
}

function updateAutoApproveChip() {
  const chip = document.getElementById("autoApproveChip");
  const pChip = document.getElementById("profileAutoChip");
  if (lastAutoApprove === null) return;
  const cls = `mwd-badge ${lastAutoApprove ? "ok" : "warn"}`;
  const txt = MawaidiUI.t(lastAutoApprove ? "autoApproveOn" : "autoApproveOff");
  if (chip) { chip.className = cls; chip.textContent = txt; }
  if (pChip) { pChip.className = cls; pChip.textContent = txt; }
}

function switchView(view) {
  if (!isClinicOwner() && (view === "staff" || view === "settings")) {
    MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
    view = "dashboard";
  }
  currentView = view;
  const views = ["dashboard", "appts", "calendar", "doctors", "staff", "blocked", "manual", "settings"];
  views.forEach(v => {
    const viewEl = document.getElementById(v + "View");
    if (viewEl) viewEl.classList.toggle("hidden", v !== view);
    const navBtn = document.getElementById("nav" + v.charAt(0).toUpperCase() + v.slice(1) + "Btn");
    if (navBtn) navBtn.classList.toggle("active", v === view);
  });
  updateHeaderTitle();
  closeMobileSidebar();
  if (view === "calendar") renderCalendar();
  if (view === "doctors") renderDoctorsDirectory();
  if (view === "staff") loadStaffList();
  if (view === "blocked") loadBlockedPatients();
}

function jumpToSearch(query) {
  const q = String(query || "").trim();
  document.getElementById("apptSearchInput").value = q;
  apptPage = 1;
  switchView("appts");
  renderAppointments();
}

function filterPendingAndOpen() {
  document.getElementById("filterStatus").value = "0";
  apptPage = 1;
  switchView("appts");
  renderAppointments();
}

/* ==========================================================================
   Authentication
   ========================================================================== */
async function loginClinic() {
  clearBanner("loginMsg");
  const loginIdentifier = document.getElementById("loginCode").value.trim();
  const password = document.getElementById("loginPassword").value;
  if (!loginIdentifier || !password) {
    return showBanner("loginMsg", MawaidiUI.t("loginRequiredErr"), "err");
  }

  const btn = document.getElementById("loginSubmitBtn");
  btn.disabled = true;
  btn.querySelector("span").textContent = MawaidiUI.t("loggingIn");

  try {
    const res = await fetch(`${API_ROOT}/portal/login`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        usernameOrEmail: loginIdentifier,
        clinicCode: loginIdentifier,
        password
      })
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok) {
      return showBanner("loginMsg", data.message || MawaidiUI.t("loginFailed"), "err");
    }

    const token = data.token || data.Token || "";
    const refreshTok = data.refreshToken || data.RefreshToken || "";
    setToken(token);
    if (refreshTok) sessionStorage.setItem("mwd_clinic_refresh", refreshTok);
    setStoredUser({
      id: data.clinicUserId || data.ClinicUserId || 0,
      fullName: data.fullName || data.FullName || data.nameAr || loginIdentifier,
      usernameOrEmail: data.usernameOrEmail || data.UsernameOrEmail || loginIdentifier,
      role: data.role || data.Role || "ClinicOwner"
    });
    currentClinicId = data.clinicId || data.ClinicId;
    setClinicMeta(data.nameAr || data.NameAr || loginIdentifier, data.clinicCode || data.ClinicCode || "");
    applyRoleVisibility();
    enterPortal();
  } catch (err) {
    showBanner("loginMsg", MawaidiUI.t("errorDesc"), "err");
  } finally {
    btn.disabled = false;
    btn.querySelector("span").textContent = MawaidiUI.t("loginBtn");
  }
}

function setClinicMeta(name, code) {
  const safeName = name || "Clinic";
  const u = getStoredUser();
  const initialSource = (u?.fullName || safeName).trim();
  const initial = initialSource.charAt(0) || "م";
  const el = id => document.getElementById(id);
  if (el("sidebarClinicName")) el("sidebarClinicName").textContent = safeName;
  if (el("sidebarClinicCode")) el("sidebarClinicCode").textContent = code || "";
  if (el("clinicAvatar")) el("clinicAvatar").textContent = safeName.trim().charAt(0) || "م";
  if (el("headerProfileAvatar")) el("headerProfileAvatar").textContent = initial;
  if (el("headerProfileCode")) el("headerProfileCode").textContent = code || "CLN";
  if (el("profileClinicName")) el("profileClinicName").textContent = safeName;
}

function logout(sessionExpired = false) {
  const activeTok = getToken();
  const activeRef = getRefreshToken();
  setToken("");
  setRefreshToken("");
  refreshInFlightPromise = null;
  portalNotificationEvents = null;
  if (!sessionExpired && activeTok) {
    fetch(`${API_ROOT}/auth/logout`, {
      method: "POST",
      headers: { "Content-Type": "application/json", "Authorization": `Bearer ${activeTok}` },
      body: JSON.stringify({ refreshToken: activeRef || null })
    }).catch(() => {});
  }
  setStoredUser(null);
  if (portalSyncTimer) clearInterval(portalSyncTimer);
  hasLoadedOnce = false;
  allAppointments = [];
  portalDoctors = [];
  portalStaff = [];
  portalBlockedPatients = [];
  dashboardData = null;
  currentClinicId = null;
  closeDetailsDrawer();
  closeDoctorModal();
  closeScheduleLeavesModal();
  document.getElementById("portalSection").classList.add("hidden");
  document.getElementById("loginSection").classList.remove("hidden");
  if (sessionExpired === true) {
    showBanner(
      "loginMsg",
      MawaidiUI.getLang() === "en"
        ? "Your session has expired. Please log in again."
        : "انتهت صلاحية الجلسة، يرجى تسجيل الدخول مجدداً.",
      "err"
    );
  }
}

function enterPortal() {
  document.getElementById("loginSection").classList.add("hidden");
  document.getElementById("portalSection").classList.remove("hidden");
  const tomorrow = formatLocalIso(new Date(Date.now() + 86400000));
  if (!document.getElementById("manualDate").value) document.getElementById("manualDate").value = tomorrow;
  if (!document.getElementById("propDate").value) document.getElementById("propDate").value = tomorrow;
  if (!document.getElementById("leaveDateInput").value) document.getElementById("leaveDateInput").value = tomorrow;
  applyRoleVisibility();
  switchView(currentView || "dashboard");
  loadPortalData(false, true);
  if (isClinicOwner()) loadSpecialties();
  loadDoctorsForManual();
  startPortalAutoSync();
}

/* ==========================================================================
   Data Synchronization (Dashboard + Appointments + Doctors)
   ========================================================================== */
async function loadPortalData(silent = false, showSkeleton = false) {
  if (!getToken() || isSyncingPortal) return;
  isSyncingPortal = true;
  lastLoadError = false;
  if (!silent) clearBanner("portalMsg");

  if (showSkeleton || !hasLoadedOnce) {
    document.getElementById("upcomingBody").innerHTML = MawaidiUI.renderTableSkeleton(5, 4);
    document.getElementById("recentBody").innerHTML = MawaidiUI.renderTableSkeleton(4, 4);
    document.getElementById("appointmentsBody").innerHTML = MawaidiUI.renderTableSkeleton(9, 5);
  }

  try {
    const t = Date.now();
    const [dashRes, apptsRes, eventsRes] = await Promise.all([
      portalFetch(`${API_ROOT}/portal/dashboard?_t=${t}`, { cache: "no-store" }),
      portalFetch(`${API_ROOT}/portal/appointments?_t=${t}`, { cache: "no-store" }),
      portalFetch(`${API_ROOT}/portal/notifications/events?_t=${t}`, { cache: "no-store" }).catch(() => null)
    ]);

    if (dashRes.status === 401 || apptsRes.status === 401) {
      isSyncingPortal = false;
      return;
    }

    if (!dashRes.ok || !apptsRes.ok) {
      throw new Error("Portal API returned error status");
    }

    dashboardData = await dashRes.json();
    allAppointments = await apptsRes.json();
    if (eventsRes && eventsRes.ok) {
      portalNotificationEvents = await eventsRes.json().catch(() => null);
    }
    currentClinicId = dashboardData.clinicId;
    if (dashboardData.currentUser) {
      setStoredUser({
        id: dashboardData.currentUser.id,
        fullName: dashboardData.currentUser.fullName,
        usernameOrEmail: getStoredUser()?.usernameOrEmail || "",
        role: dashboardData.currentUser.role
      });
    }
    if (dashboardData.todayDate && !hasLoadedOnce) {
      calCursorDate = dashboardData.todayDate;
    }
    setClinicMeta(dashboardData.clinicNameAr, dashboardData.clinicCode);
    applyRoleVisibility();

    lastAutoApprove = !!dashboardData.autoApproveBookings;
    updateAutoApproveChip();

    if (!silent) {
      document.getElementById("setAutoApprove").checked = !!dashboardData.autoApproveBookings;
      const maxHrEl = document.getElementById("setMaxPerHour");
      if (maxHrEl) maxHrEl.value = String(dashboardData.maxPatientsPerHour ?? 4);
      document.getElementById("setMapsUrl").value = dashboardData.googleMapsUrl || "";
      document.getElementById("setWebhookUrl").value = dashboardData.webhookUrl || "";
    }

    hasLoadedOnce = true;
    renderDashboard();
    renderNotificationsPopover();
    renderAppointments();
    if (currentView === "calendar") renderCalendar();
  } catch (err) {
    console.error("Portal sync error:", err);
    lastLoadError = true;
    if (!silent) {
      const errRow = (cols) => `<tr><td colspan="${cols}">${MawaidiUI.renderError(MawaidiUI.t("errorTitle"), MawaidiUI.t("errorDesc"), 'onclick="loadPortalData(false, true)"')}</td></tr>`;
      document.getElementById("upcomingBody").innerHTML = errRow(5);
      document.getElementById("recentBody").innerHTML = errRow(4);
      document.getElementById("appointmentsBody").innerHTML = errRow(9);
    }
  } finally {
    isSyncingPortal = false;
  }
}

function startPortalAutoSync() {
  if (portalSyncTimer) clearInterval(portalSyncTimer);
  portalSyncTimer = setInterval(() => {
    if (!getToken() || document.hidden) return;
    const anyModalOpen = document.querySelector(".mwd-modal-backdrop.open") !== null;
    const activeId = document.activeElement?.id || "";
    const isTyping = activeId.startsWith("manual") || activeId.startsWith("prop") || activeId.startsWith("set") || activeId.startsWith("reject") || activeId.startsWith("cancel") || activeId.startsWith("resched") || activeId.startsWith("doc") || activeId.startsWith("sched") || activeId.startsWith("leave") || activeId.startsWith("staff") || activeId.startsWith("block") || activeId === "apptSearchInput" || activeId === "headerSearchInput";
    if (anyModalOpen || isTyping) return;
    loadPortalData(true, false);
  }, 5000);
}

document.addEventListener("visibilitychange", () => {
  if (!document.hidden && getToken()) loadPortalData(true, false);
});

async function loadSpecialties() {
  if (!getToken()) return;
  try {
    const res = await portalFetch(`${API_ROOT}/portal/specialties`, { cache: "no-store" });
    if (!res.ok) return;
    portalSpecialties = await res.json();
    populateSpecialtySelect();
  } catch (_) {}
}

function populateSpecialtySelect(selectedId = null) {
  const sel = document.getElementById("docSpecialtyId");
  if (!sel) return;
  const isEn = MawaidiUI.getLang() === "en";
  sel.innerHTML = portalSpecialties.map(s =>
    `<option value="${Number(s.id)}">${MawaidiUI.escapeHtml(isEn && s.nameEn ? s.nameEn : s.nameAr)}</option>`
  ).join("");
  if (selectedId) sel.value = String(selectedId);
}

async function loadDoctorsForManual(clinicIdOverride = null) {
  let targetClinicId = Number(clinicIdOverride || currentClinicId || 0);
  if (!targetClinicId) {
    const payload = decodeJwtPayload();
    if (payload) {
      targetClinicId = Number(payload.clinicId || payload.ClinicId || 0);
    }
  }
  if (!targetClinicId) return;
  currentClinicId = targetClinicId;

  const manualSel = document.getElementById("manualDoctorId");
  try {
    const res = await portalFetch(`${API_ROOT}/portal/doctors?_t=${Date.now()}`, { cache: "no-store" });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    portalDoctors = await res.json();

    const activeDoctors = portalDoctors.filter(d => d.isActive !== false);
    const docOptions = activeDoctors.map(d =>
      `<option value="${Number(d.id)}">${MawaidiUI.escapeHtml(d.fullNameAr)} (${Number(d.consultationFeeJod).toFixed(0)} JOD)</option>`
    ).join("");
    manualSel.innerHTML = activeDoctors.length ? docOptions : `<option value="">--</option>`;

    const filterSel = document.getElementById("filterDoctor");
    const calFilterSel = document.getElementById("calDoctorFilter");
    const prevFilter = filterSel.value;
    const prevCalFilter = calFilterSel.value;
    const allOpt = `<option value="all">${MawaidiUI.escapeHtml(MawaidiUI.t("allDoctors"))}</option>`;
    const simpleOpts = portalDoctors.map(d =>
      `<option value="${Number(d.id)}">${MawaidiUI.escapeHtml(d.fullNameAr)}</option>`
    ).join("");
    filterSel.innerHTML = allOpt + simpleOpts;
    calFilterSel.innerHTML = allOpt + simpleOpts;
    if (prevFilter) filterSel.value = prevFilter;
    if (prevCalFilter) calFilterSel.value = prevCalFilter;

    renderDoctorsDirectory();
  } catch (err) {
    manualSel.innerHTML = `<option value="">Error</option>`;
  }
}

/* ==========================================================================
   Dashboard Rendering
   ========================================================================== */
function renderDashboard() {
  if (!dashboardData || lastLoadError) return;
  const d = dashboardData;

  document.getElementById("statTotalAll").textContent = d.allTimeTotalCount ?? d.totalTodayCount ?? 0;
  document.getElementById("statTodayTotal").textContent = d.todayAppointmentsCount ?? 0;
  document.getElementById("statPending").textContent = d.pendingApprovalCount ?? 0;
  document.getElementById("statConfirmed").textContent = d.confirmedTodayCount ?? 0;
  document.getElementById("statCompleted").textContent = d.completedTodayCount ?? 0;
  document.getElementById("statCancelled").textContent = d.cancelledTodayCount ?? 0;

  const pCount = Number(d.pendingApprovalCount || 0);
  const pendingBadge = document.getElementById("navPendingBadge");
  pendingBadge.textContent = pCount;
  pendingBadge.classList.toggle("hidden", pCount <= 0);

  document.getElementById("trendsChartWrap").innerHTML = MawaidiUI.renderTrendsChart(d.trendDays || []);

  // Doctors Overview
  const docsWrap = document.getElementById("doctorsOverviewBody");
  const docs = d.doctorsOverview || [];
  if (!docs.length) {
    docsWrap.innerHTML = MawaidiUI.renderEmpty(MawaidiUI.t("emptyTitle"), MawaidiUI.t("emptyActivity"));
  } else {
    docsWrap.innerHTML = docs.map(doc => `
      <div class="mwd-doctor-row">
        <div style="display:flex;align-items:center;gap:12px;min-width:0;">
          <div class="mwd-doctor-avatar">${MawaidiUI.escapeHtml(String(doc.fullNameAr || "د").charAt(0))}</div>
          <div style="min-width:0;">
            <div style="font-weight:700;font-size:13.5px;">${MawaidiUI.escapeHtml(doc.fullNameAr)}</div>
            <div style="font-size:12px;color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(doc.specialtyNameAr)} &bull; <span class="mwd-num">${Number(doc.consultationFeeJod).toFixed(0)} JOD</span></div>
          </div>
        </div>
        <div style="display:flex;gap:8px;flex-shrink:0;">
          <span class="mwd-badge info mwd-num">${Number(doc.todayCount || 0)}</span>
          <span class="mwd-badge neutral mwd-num">${Number(doc.totalCount || 0)}</span>
        </div>
      </div>
    `).join("");
  }

  // Upcoming Appointments
  const upBody = document.getElementById("upcomingBody");
  const upcoming = d.upcomingAppointments || [];
  upBody.innerHTML = upcoming.length
    ? upcoming.map(a => `
        <tr style="cursor:pointer;" onclick="openDetailsDrawer(${Number(a.id)})">
          <td style="white-space:nowrap;"><strong class="mwd-num">${MawaidiUI.escapeHtml(a.bookingReference)}</strong></td>
          <td>${MawaidiUI.escapeHtml(a.patientName)}</td>
          <td>${MawaidiUI.escapeHtml(a.doctorNameAr)}</td>
          <td class="mwd-num" style="white-space:nowrap;">${MawaidiUI.escapeHtml(a.appointmentDate)} ${MawaidiUI.escapeHtml(a.startTime)}</td>
          <td>${MawaidiUI.statusBadge(a.status, a.statusLabelAr)}</td>
        </tr>
      `).join("")
    : `<tr><td colspan="5">${MawaidiUI.renderEmpty(MawaidiUI.t("emptyTitle"), MawaidiUI.t("emptyDesc"))}</td></tr>`;

  // Recent Appointments
  const recBody = document.getElementById("recentBody");
  const recent = d.recentAppointments || [];
  recBody.innerHTML = recent.length
    ? recent.map(a => `
        <tr style="cursor:pointer;" onclick="openDetailsDrawer(${Number(a.id)})">
          <td style="white-space:nowrap;"><strong class="mwd-num">${MawaidiUI.escapeHtml(a.bookingReference)}</strong></td>
          <td>${MawaidiUI.escapeHtml(a.patientName)}</td>
          <td class="mwd-num" style="white-space:nowrap;">${MawaidiUI.escapeHtml(a.appointmentDate)} ${MawaidiUI.escapeHtml(a.startTime)}</td>
          <td>${MawaidiUI.statusBadge(a.status, a.statusLabelAr)}</td>
        </tr>
      `).join("")
    : `<tr><td colspan="4">${MawaidiUI.renderEmpty(MawaidiUI.t("emptyTitle"), MawaidiUI.t("emptyDesc"))}</td></tr>`;

  // Daily Activity
  const actWrap = document.getElementById("dailyActivityBody");
  const acts = d.recentActivity || [];
  actWrap.innerHTML = acts.length
    ? acts.map(ev => `
        <div class="mwd-activity-item" style="cursor:pointer;" onclick="openDetailsDrawer(${Number(ev.appointmentId)})">
          <span class="mwd-activity-dot"></span>
          <div style="flex:1;min-width:0;">
            <div style="display:flex;justify-content:space-between;gap:8px;flex-wrap:wrap;">
              <span><strong class="mwd-num">${MawaidiUI.escapeHtml(ev.bookingReference)}</strong> &mdash; ${MawaidiUI.escapeHtml(ev.patientName)}</span>
              <span class="mwd-num" style="font-size:11.5px;color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(MawaidiUI.formatDateTimeIso(ev.changedAt))}</span>
            </div>
            <div style="margin-top:4px;display:flex;align-items:center;gap:6px;flex-wrap:wrap;">
              ${MawaidiUI.statusBadge(ev.newStatus)}
              <span style="font-size:12px;color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(ev.reason || ev.changedBy)}</span>
            </div>
          </div>
        </div>
      `).join("")
    : MawaidiUI.renderEmpty(MawaidiUI.t("dailyActivityTitle"), MawaidiUI.t("emptyActivity"));
}

function renderNotificationsPopover() {
  if (!dashboardData) return;
  const acts = dashboardData.recentActivity || [];
  const pendingCount = Number(dashboardData.pendingApprovalCount || 0);
  const dot = document.getElementById("headerNotifDot");
  const pill = document.getElementById("notifCountPill");
  const list = document.getElementById("notifPopoverList");

  dot.classList.toggle("hidden", pendingCount === 0 && acts.length === 0);
  pill.textContent = pendingCount;

  if (!acts.length && pendingCount === 0) {
    list.innerHTML = `<div style="padding:18px;text-align:center;color:var(--mwd-text-muted);font-size:13px;">${MawaidiUI.escapeHtml(MawaidiUI.t("noNotifications"))}</div>`;
    return;
  }

  let html = "";
  if (pendingCount > 0) {
    html += `
      <button type="button" class="mwd-popover-item" style="background:var(--mwd-warn-bg);" onclick="closePopovers();filterPendingAndOpen();">
        <strong>${pendingCount} ${MawaidiUI.escapeHtml(MawaidiUI.t("statPending"))}</strong>
        <span style="color:var(--mwd-warn-fg);">${MawaidiUI.escapeHtml(MawaidiUI.t("reviewPendingBtn"))}</span>
      </button>
    `;
  }
  html += acts.slice(0, 5).map(ev => `
    <button type="button" class="mwd-popover-item" onclick="closePopovers();openDetailsDrawer(${Number(ev.appointmentId)});">
      <div style="display:flex;justify-content:space-between;gap:8px;width:100%;">
        <strong class="mwd-num">${MawaidiUI.escapeHtml(ev.bookingReference)}</strong>
        <span class="mwd-num" style="color:var(--mwd-text-muted);font-size:11px;">${MawaidiUI.escapeHtml(MawaidiUI.formatDateTimeIso(ev.changedAt))}</span>
      </div>
      <span>${MawaidiUI.escapeHtml(ev.patientName)} &bull; ${MawaidiUI.escapeHtml(MawaidiUI.statusText(ev.newStatus))}</span>
    </button>
  `).join("");

  const outboxEvs = portalNotificationEvents?.outboxEvents || [];
  if (outboxEvs.length) {
    html += `<div style="padding:6px 12px;font-size:11px;font-weight:700;color:var(--mwd-text-muted);border-top:1px solid var(--mwd-border);background:var(--mwd-surface-subtle);">Outbox &amp; Webhook Events</div>`;
    html += outboxEvs.slice(0, 4).map(ev => {
      const badgeCls = ev.status === "Processed" ? "ok" : (ev.status === "Failed" ? "bad" : "warn");
      return `
        <div class="mwd-popover-item" style="cursor:default;">
          <div style="display:flex;justify-content:space-between;gap:8px;width:100%;align-items:center;">
            <strong class="mwd-num">${MawaidiUI.escapeHtml(ev.eventType)}</strong>
            <span class="mwd-badge ${badgeCls}">${MawaidiUI.escapeHtml(ev.status)}</span>
          </div>
          <span class="mwd-num" style="font-size:11px;color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(ev.correlationId || "")}</span>
        </div>
      `;
    }).join("");
  }

  list.innerHTML = html;
}

/* ==========================================================================
   Appointments Management (Search, Filters, Sort, Pagination, Lifecycle)
   ========================================================================== */
function resetAppointmentFilters() {
  document.getElementById("apptSearchInput").value = "";
  document.getElementById("filterDateFrom").value = "";
  document.getElementById("filterDateTo").value = "";
  document.getElementById("filterDoctor").value = "all";
  document.getElementById("filterStatus").value = "all";
  document.getElementById("sortAppts").value = "date_desc";
  apptPage = 1;
  renderAppointments();
}

function getFilteredSortedAppointments() {
  const search = document.getElementById("apptSearchInput").value.trim().toLowerCase();
  const fromDate = document.getElementById("filterDateFrom").value;
  const toDate = document.getElementById("filterDateTo").value;
  const doctorId = document.getElementById("filterDoctor").value;
  const stFilter = document.getElementById("filterStatus").value;
  const sortMode = document.getElementById("sortAppts").value;

  const filtered = allAppointments.filter(a => {
    if (stFilter !== "all" && String(a.status) !== stFilter) return false;
    if (doctorId !== "all" && String(a.doctorId) !== doctorId) return false;
    if (fromDate && a.appointmentDate < fromDate) return false;
    if (toDate && a.appointmentDate > toDate) return false;
    if (search) {
      const hay = `${a.bookingReference} ${a.patientName} ${a.patientPhone} ${a.doctorNameAr} ${a.specialtyNameAr || ""}`.toLowerCase();
      if (!hay.includes(search)) return false;
    }
    return true;
  });

  filtered.sort((a, b) => {
    if (sortMode === "patient_asc") {
      return String(a.patientName).localeCompare(String(b.patientName), "ar");
    }
    const cmp = `${a.appointmentDate} ${a.startTime}`.localeCompare(`${b.appointmentDate} ${b.startTime}`);
    return sortMode === "date_asc" ? cmp : -cmp;
  });

  return filtered;
}

function buildRowActions(a) {
  const id = Number(a.id);
  const st = Number(a.status);
  const canDecide = st === 0 || st === 8;
  const canOperate = st === 1 || st === 2;
  const canCancelOrResched = st === 0 || st === 1 || st === 2 || st === 8;

  return `
    <div class="mwd-actions">
      <button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" onclick="openDetailsDrawer(${id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnView"))}</button>
      ${canDecide ? `<button type="button" class="mwd-btn mwd-btn-ok mwd-btn-sm" onclick="approveAppt(${id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnApprove"))}</button>` : ""}
      ${canDecide ? `<button type="button" class="mwd-btn mwd-btn-bad mwd-btn-sm" onclick="openRejectModal(${id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnReject"))}</button>` : ""}
      ${canDecide ? `<button type="button" class="mwd-btn mwd-btn-warn mwd-btn-sm" onclick="openRescheduleModal(${id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnPropose"))}</button>` : ""}
      ${canOperate && !a.isCheckedIn ? `<button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" onclick="checkInAppt(${id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnCheckIn"))}</button>` : ""}
      ${canOperate ? `<button type="button" class="mwd-btn mwd-btn-ok mwd-btn-sm" onclick="completeAppt(${id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnComplete"))}</button>` : ""}
      ${canOperate ? `<button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" onclick="noShowAppt(${id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnNoShow"))}</button>` : ""}
      ${canCancelOrResched ? `<button type="button" class="mwd-btn mwd-btn-ghost mwd-btn-sm" onclick="openClinicRescheduleModal(${id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnReschedule"))}</button>` : ""}
      ${canCancelOrResched ? `<button type="button" class="mwd-btn mwd-btn-ghost mwd-btn-sm" style="color:var(--mwd-bad-fg);" onclick="openCancelModal(${id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnCancel"))}</button>` : ""}
    </div>
  `;
}

function renderAppointments() {
  if (lastLoadError) return;
  const rows = getFilteredSortedAppointments();
  const tbody = document.getElementById("appointmentsBody");
  const pagEl = document.getElementById("appointmentsPagination");

  if (!rows.length) {
    tbody.innerHTML = `<tr><td colspan="9">${MawaidiUI.renderEmpty(MawaidiUI.t("emptyTitle"), MawaidiUI.t("emptyDesc"))}</td></tr>`;
    pagEl.innerHTML = "";
    return;
  }

  const totalPages = Math.max(1, Math.ceil(rows.length / APPT_PAGE_SIZE));
  if (apptPage > totalPages) apptPage = totalPages;
  const startIdx = (apptPage - 1) * APPT_PAGE_SIZE;
  const pageRows = rows.slice(startIdx, startIdx + APPT_PAGE_SIZE);

  tbody.innerHTML = pageRows.map(a => `
    <tr>
      <td><button type="button" class="mwd-btn mwd-btn-ghost mwd-btn-sm mwd-num" style="padding:2px 6px;color:var(--mwd-primary);font-weight:800;" onclick="openDetailsDrawer(${Number(a.id)})">${MawaidiUI.escapeHtml(a.bookingReference)}</button></td>
      <td>
        <div style="font-weight:700;">${MawaidiUI.escapeHtml(a.patientName)}</div>
        <div style="margin-top:2px;">${renderPhoneLinkHtml(a.patientPhone, "font-size:12px;")}</div>
      </td>
      <td>${MawaidiUI.escapeHtml(a.doctorNameAr)}</td>
      <td>
        <div>${MawaidiUI.escapeHtml(a.specialtyNameAr || a.visitTypeLabelAr)}</div>
        <div style="font-size:11.5px;color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(a.visitTypeLabelAr)}</div>
      </td>
      <td class="mwd-num">${MawaidiUI.escapeHtml(a.appointmentDate)}</td>
      <td class="mwd-num">${MawaidiUI.escapeHtml(a.startTime)} - ${MawaidiUI.escapeHtml(a.endTime)}</td>
      <td>
        <div style="display:flex;flex-direction:column;gap:4px;align-items:flex-start;">
          ${MawaidiUI.statusBadge(a.status, a.statusLabelAr)}
          ${a.isCheckedIn ? `<span class="mwd-badge info">${MawaidiUI.escapeHtml(MawaidiUI.t("checkedInBadge"))}</span>` : ""}
        </div>
      </td>
      <td><span style="font-size:12px;color:var(--mwd-text-secondary);">${MawaidiUI.escapeHtml(MawaidiUI.sourceLabel(a.bookingSource))}</span></td>
      <td>${buildRowActions(a)}</td>
    </tr>
  `).join("");

  pagEl.innerHTML = `
    <div>
      ${MawaidiUI.escapeHtml(MawaidiUI.t("showingLabel"))}
      <strong class="mwd-num">${startIdx + 1}-${Math.min(startIdx + APPT_PAGE_SIZE, rows.length)}</strong>
      ${MawaidiUI.escapeHtml(MawaidiUI.t("ofLabel"))}
      <strong class="mwd-num">${rows.length}</strong>
    </div>
    <div class="mwd-page-btns">
      <button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" ${apptPage <= 1 ? "disabled" : ""} onclick="apptPage--;renderAppointments()">${MawaidiUI.escapeHtml(MawaidiUI.t("pagePrev"))}</button>
      <span class="mwd-num" style="padding:0 8px;font-weight:700;">${apptPage} / ${totalPages}</span>
      <button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" ${apptPage >= totalPages ? "disabled" : ""} onclick="apptPage++;renderAppointments()">${MawaidiUI.escapeHtml(MawaidiUI.t("pageNext"))}</button>
    </div>
  `;
}

/* ==========================================================================
   Appointment Details Slide-Over Drawer
   ========================================================================== */
async function openDetailsDrawer(id, silentRefresh = false) {
  activeDrawerApptId = Number(id);
  const backdrop = document.getElementById("detailsDrawerBackdrop");
  const body = document.getElementById("drawerBody");
  const footer = document.getElementById("drawerFooter");
  const refEl = document.getElementById("drawerBookingRef");
  backdrop.classList.add("open");

  if (!silentRefresh) {
    refEl.textContent = "...";
    footer.innerHTML = "";
    body.innerHTML = `
      <div class="mwd-skeleton" style="height:80px;width:100%;"></div>
      <div class="mwd-skeleton" style="height:120px;width:100%;"></div>
      <div class="mwd-skeleton" style="height:160px;width:100%;"></div>
    `;
  }

  try {
    const res = await portalFetch(`${API_ROOT}/portal/appointments/${id}?_t=${Date.now()}`, {
      cache: "no-store"
    });
    if (res.status === 401) return;
    if (!res.ok) throw new Error(`HTTP ${res.status}`);

    const d = await res.json();
    refEl.textContent = d.bookingReference || "";

    const historyHtml = (d.statusHistory && d.statusHistory.length)
      ? `<div class="mwd-timeline">
          ${d.statusHistory.map(h => `
            <div class="mwd-timeline-item">
              <div style="display:flex;justify-content:space-between;gap:8px;flex-wrap:wrap;">
                <span>${MawaidiUI.statusBadge(h.newStatus, h.newStatusLabelAr)}</span>
                <span class="mwd-num" style="font-size:11.5px;color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(MawaidiUI.formatDateTimeIso(h.changedAt))}</span>
              </div>
              <div style="margin-top:6px;font-weight:600;">${MawaidiUI.escapeHtml(h.reason || "-")} &bull; <span style="color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(h.changedBy)}</span></div>
              ${h.notes ? `<div style="margin-top:3px;color:var(--mwd-text-secondary);">${MawaidiUI.escapeHtml(h.notes)}</div>` : ""}
            </div>
          `).join("")}
         </div>`
      : `<div style="color:var(--mwd-text-muted);font-size:13px;">${MawaidiUI.escapeHtml(MawaidiUI.t("detailsNoHistory"))}</div>`;

    body.innerHTML = `
      <div style="display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:8px;">
        <div class="mwd-actions">
          ${MawaidiUI.statusBadge(d.status, d.statusLabelAr)}
          ${d.isCheckedIn ? `<span class="mwd-badge info">${MawaidiUI.escapeHtml(MawaidiUI.t("checkedInBadge"))}</span>` : ""}
        </div>
        ${MawaidiUI.integrationBadge(d.integrationStatus)}
      </div>

      <div class="mwd-detail-grid">
        <div class="mwd-detail-box">
          <div class="mwd-detail-label">${MawaidiUI.escapeHtml(MawaidiUI.t("detailsPatientInfo"))}</div>
          <div class="mwd-detail-value">${MawaidiUI.escapeHtml(d.patientName)}</div>
          <div style="margin-top:4px;">${renderPhoneLinkHtml(d.patientPhone, "font-size:12.5px;")}</div>
        </div>
        <div class="mwd-detail-box">
          <div class="mwd-detail-label">${MawaidiUI.escapeHtml(MawaidiUI.t("detailsDoctorService"))}</div>
          <div class="mwd-detail-value">${MawaidiUI.escapeHtml(d.doctorNameAr)}</div>
          <div style="font-size:12.5px;color:var(--mwd-text-secondary);margin-top:2px;">${MawaidiUI.escapeHtml(d.specialtyNameAr)} &bull; ${MawaidiUI.escapeHtml(d.visitTypeLabelAr)} (${Number(d.consultationFeeJod).toFixed(0)} JOD)</div>
        </div>
        <div class="mwd-detail-box">
          <div class="mwd-detail-label">${MawaidiUI.escapeHtml(MawaidiUI.t("detailsScheduleInfo"))}</div>
          <div class="mwd-detail-value mwd-num">${MawaidiUI.escapeHtml(d.appointmentDate)}</div>
          <div class="mwd-num" style="font-size:12.5px;color:var(--mwd-text-secondary);margin-top:2px;">${MawaidiUI.escapeHtml(d.startTime)} - ${MawaidiUI.escapeHtml(d.endTime)}</div>
        </div>
        <div class="mwd-detail-box">
          <div class="mwd-detail-label">${MawaidiUI.escapeHtml(MawaidiUI.t("detailsIntegration"))}</div>
          <div class="mwd-detail-value">${MawaidiUI.escapeHtml(MawaidiUI.sourceLabel(d.bookingSource))}</div>
          <div class="mwd-num" style="font-size:12px;color:var(--mwd-text-muted);margin-top:2px;">${MawaidiUI.escapeHtml(MawaidiUI.t("detailsExternalRef"))}: ${MawaidiUI.escapeHtml(d.externalClinicAppointmentId || "—")}</div>
        </div>
      </div>

      ${d.patientNotes ? `<div class="mwd-detail-box"><div class="mwd-detail-label">${MawaidiUI.escapeHtml(MawaidiUI.t("detailsPatientNotes"))}</div><div class="mwd-detail-value" style="font-weight:500;">${MawaidiUI.escapeHtml(d.patientNotes)}</div></div>` : ""}
      ${d.clinicDecisionNote ? `<div class="mwd-detail-box"><div class="mwd-detail-label">${MawaidiUI.escapeHtml(MawaidiUI.t("detailsDecisionNote"))}</div><div class="mwd-detail-value" style="font-weight:500;">${MawaidiUI.escapeHtml(d.clinicDecisionNote)}</div></div>` : ""}

      <div>
        <h4 style="margin:0 0 10px;font-size:14px;font-weight:700;">${MawaidiUI.escapeHtml(MawaidiUI.t("detailsHistoryTitle"))}</h4>
        ${historyHtml}
      </div>
    `;

    const st = Number(d.status);
    const canDecide = st === 0 || st === 8;
    const canOperate = st === 1 || st === 2;
    const canCancelOrResched = st === 0 || st === 1 || st === 2 || st === 8;
    footer.innerHTML = `
      ${canDecide ? `<button type="button" class="mwd-btn mwd-btn-ok mwd-btn-sm" onclick="approveAppt(${d.id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnApprove"))}</button>` : ""}
      ${canDecide ? `<button type="button" class="mwd-btn mwd-btn-bad mwd-btn-sm" onclick="openRejectModal(${d.id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnReject"))}</button>` : ""}
      ${canDecide ? `<button type="button" class="mwd-btn mwd-btn-warn mwd-btn-sm" onclick="openRescheduleModal(${d.id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnPropose"))}</button>` : ""}
      ${canOperate && !d.isCheckedIn ? `<button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" onclick="checkInAppt(${d.id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnCheckIn"))}</button>` : ""}
      ${canOperate ? `<button type="button" class="mwd-btn mwd-btn-ok mwd-btn-sm" onclick="completeAppt(${d.id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnComplete"))}</button>` : ""}
      ${canOperate ? `<button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" onclick="noShowAppt(${d.id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnNoShow"))}</button>` : ""}
      ${canCancelOrResched ? `<button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" onclick="openClinicRescheduleModal(${d.id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnReschedule"))}</button>` : ""}
      ${canCancelOrResched ? `<button type="button" class="mwd-btn mwd-btn-bad mwd-btn-sm" onclick="openCancelModal(${d.id})">${MawaidiUI.escapeHtml(MawaidiUI.t("btnCancel"))}</button>` : ""}
    `;
  } catch (err) {
    body.innerHTML = MawaidiUI.renderError(MawaidiUI.t("errorTitle"), MawaidiUI.t("errorDesc"), `onclick="openDetailsDrawer(${Number(id)})"`);
  }
}

function closeDetailsDrawer() {
  activeDrawerApptId = null;
  document.getElementById("detailsDrawerBackdrop").classList.remove("open");
}

/* ==========================================================================
   Interactive Calendar (Day / Week / Month)
   ========================================================================== */
function setCalendarMode(mode) {
  calMode = mode;
  ["day", "week", "month"].forEach(m => {
    document.getElementById("calMode" + m.charAt(0).toUpperCase() + m.slice(1)).classList.toggle("active", m === mode);
  });
  renderCalendar();
}

function addDaysIso(dateStr, days) {
  const [y, m, d] = dateStr.split("-").map(Number);
  const dt = new Date(y, m - 1, d + days);
  return formatLocalIso(dt);
}

function shiftCalendar(dir) {
  if (calMode === "day") calCursorDate = addDaysIso(calCursorDate, dir);
  else if (calMode === "week") calCursorDate = addDaysIso(calCursorDate, dir * 7);
  else {
    const [y, m, d] = calCursorDate.split("-").map(Number);
    const dt = new Date(y, m - 1 + dir, Math.min(d, 28));
    calCursorDate = formatLocalIso(dt);
  }
  renderCalendar();
}

function goCalendarToday() {
  calCursorDate = (dashboardData && dashboardData.todayDate) || formatLocalIso(new Date());
  renderCalendar();
}

function prefillManualFromCalendar(dateStr, timeStr) {
  if (dateStr) document.getElementById("manualDate").value = dateStr;
  if (timeStr) document.getElementById("manualStartTime").value = timeStr;
  const docFilter = document.getElementById("calDoctorFilter").value;
  if (docFilter && docFilter !== "all") {
    document.getElementById("manualDoctorId").value = docFilter;
  }
  switchView("manual");
}

function getCalendarEvents() {
  const docId = document.getElementById("calDoctorFilter").value;
  const st = document.getElementById("calStatusFilter").value;
  return allAppointments.filter(a => {
    if (docId !== "all" && String(a.doctorId) !== docId) return false;
    if (st !== "all" && String(a.status) !== st) return false;
    return true;
  });
}

function eventChipHtml(a) {
  return `
    <button type="button" class="mwd-cal-event-chip ${MawaidiUI.statusTone(a.status)}" onclick="openDetailsDrawer(${Number(a.id)})">
      <strong class="mwd-num">${MawaidiUI.escapeHtml(a.startTime)} &bull; ${MawaidiUI.escapeHtml(a.patientName)}</strong>
      <span style="color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(a.doctorNameAr)}</span>
    </button>
  `;
}

function renderCalendar() {
  const canvas = document.getElementById("calendarCanvas");
  const titleEl = document.getElementById("calRangeTitle");
  if (!canvas || !titleEl) return;

  const events = getCalendarEvents();
  const todayIso = (dashboardData && dashboardData.todayDate) || formatLocalIso(new Date());
  const dayNames = MawaidiUI.getLang() === "en"
    ? ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"]
    : ["الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];

  if (calMode === "day") {
    titleEl.textContent = calCursorDate;
    const dayEvents = events.filter(e => e.appointmentDate === calCursorDate);
    let html = `<div class="mwd-cal-day-grid">`;
    for (let h = 8; h <= 19; h++) {
      const hh = String(h).padStart(2, "0");
      const slotEvents = dayEvents.filter(e => String(e.startTime || "").startsWith(hh + ":"));
      html += `
        <div class="mwd-cal-hour-row">
          <div class="mwd-cal-hour-label mwd-num">${hh}:00</div>
          <div class="mwd-cal-hour-slot">
            ${slotEvents.map(eventChipHtml).join("")}
            <button type="button" class="mwd-btn mwd-btn-ghost mwd-btn-sm js-cal-prefill" style="font-size:11.5px;color:var(--mwd-primary);" data-cal-date="${MawaidiUI.escapeHtml(calCursorDate)}" data-cal-slot="${hh}:00">${MawaidiUI.escapeHtml(MawaidiUI.t("calAddSlot"))}</button>
          </div>
        </div>
      `;
    }
    html += `</div>`;
    canvas.innerHTML = html;
    return;
  }

  if (calMode === "week") {
    const [cy, cm, cd] = calCursorDate.split("-").map(Number);
    const cursorObj = new Date(cy, cm - 1, cd);
    const sundayOffset = -cursorObj.getDay();
    const weekDates = Array.from({ length: 7 }, (_, i) => addDaysIso(calCursorDate, sundayOffset + i));
    titleEl.textContent = `${weekDates[0]} → ${weekDates[6]}`;

    canvas.innerHTML = `
      <div class="mwd-cal-week-grid">
        ${weekDates.map((dStr, idx) => {
          const dayItems = events.filter(e => e.appointmentDate === dStr);
          const isToday = dStr === todayIso;
          return `
            <div class="mwd-cal-week-col">
              <div class="mwd-cal-week-head ${isToday ? "is-today" : ""} js-cal-jump" style="cursor:pointer;" data-cal-jump="${MawaidiUI.escapeHtml(dStr)}">
                <div>${dayNames[idx]}</div>
                <div class="mwd-num" style="font-size:11.5px;opacity:0.85;">${dStr.slice(5)}</div>
              </div>
              <div class="mwd-cal-week-body">
                ${dayItems.length ? dayItems.map(eventChipHtml).join("") : `<div style="font-size:11.5px;color:var(--mwd-text-muted);text-align:center;margin-top:14px;">—</div>`}
              </div>
            </div>
          `;
        }).join("")}
      </div>
    `;
    return;
  }

  // Month view
  const [my, mm, md] = calCursorDate.split("-").map(Number);
  const year = my;
  const month = mm - 1;
  titleEl.textContent = `${year}-${String(month + 1).padStart(2, "0")}`;
  const firstDay = new Date(year, month, 1);
  const startGridDate = new Date(year, month, 1 - firstDay.getDay());

  let cellsHtml = dayNames.map(n => `<div class="mwd-cal-month-head">${n}</div>`).join("");
  for (let i = 0; i < 42; i++) {
    const cellDate = new Date(startGridDate.getFullYear(), startGridDate.getMonth(), startGridDate.getDate() + i);
    const iso = formatLocalIso(cellDate);
    const isOther = cellDate.getMonth() !== month;
    const isToday = iso === todayIso;
    const dayItems = events.filter(e => e.appointmentDate === iso);

    cellsHtml += `
      <div class="mwd-cal-month-cell ${isOther ? "is-other" : ""} ${isToday ? "is-today" : ""}">
        <div style="display:flex;justify-content:space-between;align-items:center;">
          <button type="button" class="mwd-btn mwd-btn-ghost mwd-btn-sm mwd-num js-cal-jump" style="padding:2px 6px;font-weight:800;" data-cal-jump="${MawaidiUI.escapeHtml(iso)}">${cellDate.getDate()}</button>
          ${dayItems.length ? `<span class="mwd-badge info mwd-num" style="padding:1px 6px;font-size:10.5px;">${dayItems.length}</span>` : ""}
        </div>
        ${dayItems.slice(0, 2).map(eventChipHtml).join("")}
        ${dayItems.length > 2 ? `<div style="font-size:11px;color:var(--mwd-primary);font-weight:700;">+${dayItems.length - 2}</div>` : ""}
      </div>
    `;
  }
  canvas.innerHTML = `<div class="mwd-cal-month-grid">${cellsHtml}</div>`;
}

/* ==========================================================================
   Doctors Directory, CRUD, Weekly Schedules & Leaves
   ========================================================================== */
function renderDoctorsDirectory() {
  const wrap = document.getElementById("doctorsDirectoryBody");
  if (!wrap) return;
  if (!portalDoctors.length) {
    wrap.innerHTML = MawaidiUI.renderEmpty(MawaidiUI.t("tabDoctors"), MawaidiUI.t("emptyActivity"));
    return;
  }
  const owner = isClinicOwner();
  const isEn = MawaidiUI.getLang() === "en";
  const dayNames = isEn
    ? ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"]
    : ["الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];

  wrap.innerHTML = portalDoctors.map(d => {
    const active = d.isActive !== false;
    const specLabel = isEn && d.specialtyNameEn ? d.specialtyNameEn : d.specialtyNameAr;
    const leaves = d.upcomingLeaves || [];
    const workingDays = (d.schedules || []).filter(s => s.isWorkingDay);

    return `
      <div class="mwd-card" style="padding:18px;display:flex;flex-direction:column;justify-content:space-between;">
        <div>
          <div class="mwd-doctor-card-head">
            <div style="display:flex;align-items:center;gap:12px;min-width:0;">
              <div class="mwd-doctor-avatar">${renderDoctorAvatarInner(d.photoUrl, d.fullNameAr)}</div>
              <div style="min-width:0;">
                <div style="font-weight:800;font-size:15px;">${MawaidiUI.escapeHtml(d.fullNameAr)}</div>
                <div style="font-size:12.5px;color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(d.titleAr || specLabel)}</div>
              </div>
            </div>
            <span class="mwd-badge ${active ? "ok" : "bad"}">${MawaidiUI.escapeHtml(MawaidiUI.t(active ? "statusActive" : "statusInactive"))}</span>
          </div>

          <div style="display:flex;gap:6px;flex-wrap:wrap;margin-bottom:10px;">
            <span class="mwd-badge info">${MawaidiUI.escapeHtml(specLabel)}</span>
            <span class="mwd-badge neutral mwd-num">${Number(d.consultationFeeJod).toFixed(0)} JOD</span>
            <span class="mwd-badge neutral mwd-num">${Number(d.slotDurationMinutes)} min</span>
            ${d.experienceYears ? `<span class="mwd-badge neutral mwd-num">${Number(d.experienceYears)} ${MawaidiUI.escapeHtml(MawaidiUI.t("expYearsUnit"))}</span>` : ""}
            ${leaves.length ? `<span class="mwd-badge warn mwd-num">${leaves.length} ${MawaidiUI.escapeHtml(MawaidiUI.t("upcomingLeavesTag"))}</span>` : ""}
          </div>

          ${d.bioAr ? `<p style="margin:0 0 10px;font-size:12.5px;color:var(--mwd-text-secondary);line-height:1.45;">${MawaidiUI.escapeHtml(d.bioAr)}</p>` : ""}

          <div style="display:flex;flex-direction:column;gap:4px;font-size:12px;color:var(--mwd-text-secondary);">
            ${workingDays.length
              ? workingDays.map(s => `
                  <div style="display:flex;justify-content:space-between;gap:8px;">
                    <span>${dayNames[Number(s.dayOfWeek)] || s.dayOfWeek}</span>
                    <span class="mwd-num">${MawaidiUI.escapeHtml(s.startTime)} - ${MawaidiUI.escapeHtml(s.endTime)}${s.breakStart && s.breakEnd ? ` (${MawaidiUI.escapeHtml(s.breakStart)}–${MawaidiUI.escapeHtml(s.breakEnd)})` : ""}</span>
                  </div>
                `).join("")
              : `<div style="color:var(--mwd-text-muted);">—</div>`}
          </div>
        </div>

        ${owner ? `
          <div class="mwd-doctor-card-actions">
            <button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" onclick="openEditDoctorModal(${Number(d.id)})">${MawaidiUI.escapeHtml(MawaidiUI.t("editDoctorBtn"))}</button>
            <button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" onclick="openScheduleLeavesModal(${Number(d.id)})">${MawaidiUI.escapeHtml(MawaidiUI.t("scheduleLeavesBtn"))}</button>
            <button type="button" class="mwd-btn ${active ? "mwd-btn-warn" : "mwd-btn-ok"} mwd-btn-sm" onclick="toggleDoctorStatus(${Number(d.id)}, ${!active})">${MawaidiUI.escapeHtml(MawaidiUI.t(active ? "deactivateBtn" : "activateBtn"))}</button>
          </div>
        ` : ""}
      </div>
    `;
  }).join("");
}

function normalizeTimeSpanStr(val) {
  const v = String(val || "").trim();
  if (!v) return null;
  return /^\d{2}:\d{2}$/.test(v) ? `${v}:00` : v;
}

function resolveMediaUrl(url) {
  const v = String(url || "").trim();
  if (!v) return "";
  if (v.startsWith("https://") || v.startsWith("http://") || v.startsWith("blob:") || /^data:image\/(png|jpeg|jpg|webp);base64,/i.test(v)) return v;
  if (/^[a-zA-Z][a-zA-Z0-9+.-]*:/.test(v)) return "";
  return SERVER_ORIGIN + (v.startsWith("/") ? v : "/" + v);
}

function renderDoctorAvatarInner(photoUrl, fullName) {
  const fallback = MawaidiUI.escapeHtml(String(fullName || "د").trim().charAt(0) || "د");
  const resolved = resolveMediaUrl(photoUrl);
  if (!resolved) return fallback;
  return `<img src="${MawaidiUI.escapeHtml(resolved)}" alt="" data-avatar-fallback="${fallback}" />`;
}

function renderDoctorPhotoPreview(photoUrl, fullName = "د") {
  const box = document.getElementById("docPhotoPreview");
  const clearBtn = document.getElementById("docPhotoClearBtn");
  const statusEl = document.getElementById("docPhotoStatus");
  const hasUrl = !!String(photoUrl || "").trim();
  if (box) box.innerHTML = renderDoctorAvatarInner(photoUrl, fullName);
  if (clearBtn) clearBtn.classList.toggle("hidden", !hasUrl);
  if (statusEl) {
    statusEl.textContent = hasUrl ? MawaidiUI.t("docPhotoUploaded") : MawaidiUI.t("docPhotoHint");
    statusEl.style.color = hasUrl ? "var(--mwd-ok-fg)" : "var(--mwd-text-muted)";
  }
}

function clearDoctorPhoto() {
  const urlEl = document.getElementById("docPhotoUrl");
  const fileEl = document.getElementById("docPhotoFile");
  if (urlEl) urlEl.value = "";
  if (fileEl) fileEl.value = "";
  const fullName = document.getElementById("docFullNameAr")?.value || "د";
  renderDoctorPhotoPreview("", fullName);
}

async function handleDoctorPhotoSelected(input) {
  const file = input?.files?.[0];
  if (!file) return;
  if (file.size > 5 * 1024 * 1024) {
    MawaidiUI.toast("الحد الأقصى لحجم الصورة 5 ميجابايت", "err");
    input.value = "";
    return;
  }

  const box = document.getElementById("docPhotoPreview");
  const statusEl = document.getElementById("docPhotoStatus");
  const saveBtn = document.getElementById("saveDoctorBtn");
  const pickBtn = document.getElementById("docPhotoPickBtn");
  const localPreview = URL.createObjectURL(file);
  if (box) box.innerHTML = `<img src="${localPreview}" alt="" />`;
  if (statusEl) {
    statusEl.textContent = MawaidiUI.t("docPhotoUploading");
    statusEl.style.color = "var(--mwd-text-muted)";
  }
  if (saveBtn) saveBtn.disabled = true;
  if (pickBtn) pickBtn.disabled = true;

  try {
    const fd = new FormData();
    fd.append("file", file);
    const res = await portalFetch(`${API_ROOT}/portal/doctors/upload-photo`, {
      method: "POST",
      body: fd
    });
    const d = await res.json().catch(() => ({}));
    if (!res.ok || !d.photoUrl) {
      MawaidiUI.toast(d.message || "فشل رفع الصورة", "err");
      clearDoctorPhoto();
      return;
    }
    document.getElementById("docPhotoUrl").value = d.photoUrl;
    renderDoctorPhotoPreview(d.photoUrl, document.getElementById("docFullNameAr")?.value || "د");
    MawaidiUI.toast(d.message || MawaidiUI.t("docPhotoUploaded"), "ok");
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
    clearDoctorPhoto();
  } finally {
    URL.revokeObjectURL(localPreview);
    if (saveBtn) saveBtn.disabled = false;
    if (pickBtn) pickBtn.disabled = false;
  }
}

async function openAddDoctorModal() {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  if (!portalSpecialties.length) await loadSpecialties();

  document.getElementById("docModalId").value = "";
  document.getElementById("doctorModalTitle").textContent = MawaidiUI.t("docModalAddTitle");
  document.getElementById("saveDoctorBtn").textContent = MawaidiUI.t("saveDoctorBtn");
  document.getElementById("docFullNameAr").value = "";
  document.getElementById("docTitleAr").value = "";
  populateSpecialtySelect(portalSpecialties[0]?.id || 1);
  document.getElementById("docFeeJod").value = "25";
  document.getElementById("docSlotDuration").value = "30";
  document.getElementById("docExperienceYears").value = "5";
  document.getElementById("docPhotoUrl").value = "";
  if (document.getElementById("docPhotoFile")) document.getElementById("docPhotoFile").value = "";
  renderDoctorPhotoPreview("", "د");
  document.getElementById("docBioAr").value = "";
  document.getElementById("docIsActive").checked = true;
  document.getElementById("doctorModal").classList.add("open");
}

async function openEditDoctorModal(doctorId) {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  if (!portalSpecialties.length) await loadSpecialties();
  const doc = portalDoctors.find(x => Number(x.id) === Number(doctorId));
  if (!doc) return;

  document.getElementById("docModalId").value = String(doc.id);
  document.getElementById("doctorModalTitle").textContent = MawaidiUI.t("docModalEditTitle");
  document.getElementById("saveDoctorBtn").textContent = MawaidiUI.t("saveChangesBtn");
  document.getElementById("docFullNameAr").value = doc.fullNameAr || "";
  document.getElementById("docTitleAr").value = doc.titleAr || "";
  populateSpecialtySelect(doc.specialtyId);
  document.getElementById("docFeeJod").value = String(doc.consultationFeeJod ?? 25);
  document.getElementById("docSlotDuration").value = String(doc.slotDurationMinutes ?? 30);
  document.getElementById("docExperienceYears").value = String(doc.experienceYears ?? 0);
  document.getElementById("docPhotoUrl").value = doc.photoUrl || "";
  if (document.getElementById("docPhotoFile")) document.getElementById("docPhotoFile").value = "";
  renderDoctorPhotoPreview(doc.photoUrl || "", doc.fullNameAr || "د");
  document.getElementById("docBioAr").value = doc.bioAr || "";
  document.getElementById("docIsActive").checked = (doc.isActive !== false);
  document.getElementById("doctorModal").classList.add("open");
}

function closeDoctorModal() {
  document.getElementById("doctorModal")?.classList.remove("open");
}

async function submitDoctorModal() {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  const doctorId = document.getElementById("docModalId").value.trim();
  const fullNameAr = document.getElementById("docFullNameAr").value.trim();
  const specialtyId = Number(document.getElementById("docSpecialtyId").value);
  const consultationFeeJod = Number(document.getElementById("docFeeJod").value);
  const slotDurationMinutes = Number(document.getElementById("docSlotDuration").value);
  const expRaw = document.getElementById("docExperienceYears").value;

  if (!fullNameAr) {
    return MawaidiUI.toast("يرجى إدخال اسم الطبيب", "err");
  }

  const payload = {
    specialtyId,
    fullNameAr,
    titleAr: document.getElementById("docTitleAr").value.trim() || null,
    consultationFeeJod,
    slotDurationMinutes,
    experienceYears: expRaw !== "" ? Number(expRaw) : null,
    photoUrl: document.getElementById("docPhotoUrl").value.trim() || null,
    bioAr: document.getElementById("docBioAr").value.trim() || null,
    isActive: !!document.getElementById("docIsActive").checked
  };

  const btn = document.getElementById("saveDoctorBtn");
  btn.disabled = true;
  try {
    const isEdit = !!doctorId;
    const url = isEdit ? `${API_ROOT}/portal/doctors/${doctorId}` : `${API_ROOT}/portal/doctors`;
    const res = await portalFetch(url, {
      method: isEdit ? "PUT" : "POST",
      body: JSON.stringify(payload)
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || (res.ok ? "تم الحفظ" : "Error"), res.ok ? "ok" : "err");
    if (res.ok) {
      closeDoctorModal();
      await loadDoctorsForManual();
      await loadPortalData(true, false);
    }
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    btn.disabled = false;
  }
}

async function toggleDoctorStatus(doctorId, nextIsActive) {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  const key = `doc-status:${doctorId}`;
  if (inFlightPortalActions.has(key)) return;
  inFlightPortalActions.add(key);
  try {
    const res = await portalFetch(`${API_ROOT}/portal/doctors/${doctorId}/status`, {
      method: "PATCH",
      body: JSON.stringify({ isActive: nextIsActive })
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Updated", res.ok ? "ok" : "err");
    if (res.ok) {
      await loadDoctorsForManual();
      await loadPortalData(true, false);
    }
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    inFlightPortalActions.delete(key);
  }
}

function openScheduleLeavesModal(doctorId) {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  const doc = portalDoctors.find(x => Number(x.id) === Number(doctorId));
  if (!doc) return;

  document.getElementById("schedDoctorId").value = String(doc.id);
  document.getElementById("schedDoctorSubtitle").textContent = `${doc.fullNameAr} — ${doc.specialtyNameAr}`;
  document.getElementById("leaveStartInput").value = "";
  document.getElementById("leaveEndInput").value = "";
  document.getElementById("leaveReasonInput").value = "";
  if (!document.getElementById("leaveDateInput").value) {
    document.getElementById("leaveDateInput").value = formatLocalIso(new Date(Date.now() + 86400000));
  }

  renderScheduleEditorGrid(doc);
  renderDoctorLeavesList(doc);
  document.getElementById("doctorScheduleModal").classList.add("open");
}

function closeScheduleLeavesModal() {
  document.getElementById("doctorScheduleModal")?.classList.remove("open");
}

function renderScheduleEditorGrid(doc) {
  const isEn = MawaidiUI.getLang() === "en";
  const dayNames = isEn
    ? ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"]
    : ["الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];
  const schedByDay = new Map((doc.schedules || []).map(s => [Number(s.dayOfWeek), s]));
  const grid = document.getElementById("schedWeeklyGrid");

  grid.innerHTML = [0, 1, 2, 3, 4, 5, 6].map(dow => {
    const row = schedByDay.get(dow);
    const working = row ? !!row.isWorkingDay : (dow !== 5);
    const startVal = row?.startTime ? String(row.startTime).slice(0, 5) : "09:00";
    const endVal = row?.endTime ? String(row.endTime).slice(0, 5) : "17:00";
    const breakStartVal = row?.breakStart ? String(row.breakStart).slice(0, 5) : "";
    const breakEndVal = row?.breakEnd ? String(row.breakEnd).slice(0, 5) : "";

    return `
      <div class="mwd-sched-row ${working ? "" : "is-off"}" data-sched-day="${dow}">
        <label class="mwd-sched-day-check">
          <input id="schedWorking_${dow}" type="checkbox" ${working ? "checked" : ""} onchange="this.closest('.mwd-sched-row').classList.toggle('is-off', !this.checked)" />
          <span>${dayNames[dow]}</span>
        </label>
        <div class="mwd-field">
          <label class="mwd-label" style="font-size:11px;" for="schedStart_${dow}">${MawaidiUI.escapeHtml(MawaidiUI.t("startTimeLabel"))}</label>
          <input id="schedStart_${dow}" class="mwd-input mwd-num" type="time" value="${startVal}" />
        </div>
        <div class="mwd-field">
          <label class="mwd-label" style="font-size:11px;" for="schedEnd_${dow}">${MawaidiUI.escapeHtml(MawaidiUI.t("endTimeLabel"))}</label>
          <input id="schedEnd_${dow}" class="mwd-input mwd-num" type="time" value="${endVal}" />
        </div>
        <div class="mwd-field">
          <label class="mwd-label" style="font-size:11px;" for="schedBreakStart_${dow}">${MawaidiUI.escapeHtml(MawaidiUI.t("breakStartLabel"))}</label>
          <input id="schedBreakStart_${dow}" class="mwd-input mwd-num" type="time" value="${breakStartVal}" />
        </div>
        <div class="mwd-field">
          <label class="mwd-label" style="font-size:11px;" for="schedBreakEnd_${dow}">${MawaidiUI.escapeHtml(MawaidiUI.t("breakEndLabel"))}</label>
          <input id="schedBreakEnd_${dow}" class="mwd-input mwd-num" type="time" value="${breakEndVal}" />
        </div>
      </div>
    `;
  }).join("");
}

function renderDoctorLeavesList(doc) {
  const listEl = document.getElementById("docLeavesList");
  if (!listEl) return;
  const leaves = doc?.upcomingLeaves || [];
  if (!leaves.length) {
    listEl.innerHTML = `<div style="font-size:13px;color:var(--mwd-text-muted);">${MawaidiUI.escapeHtml(MawaidiUI.t("noLeaves"))}</div>`;
    return;
  }

  listEl.innerHTML = leaves.map(lv => {
    const timeRange = (lv.startTime && lv.endTime)
      ? `${lv.startTime} - ${lv.endTime}`
      : MawaidiUI.t("fullDayLabel");
    return `
      <div class="mwd-leave-item">
        <div>
          <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap;">
            <strong class="mwd-num">${MawaidiUI.escapeHtml(lv.date)}</strong>
            <span class="mwd-badge warn mwd-num">${MawaidiUI.escapeHtml(timeRange)}</span>
          </div>
          <div style="font-size:12.5px;color:var(--mwd-text-secondary);margin-top:2px;">${MawaidiUI.escapeHtml(lv.reasonAr || "-")}</div>
        </div>
        <button type="button" class="mwd-btn mwd-btn-bad mwd-btn-sm" onclick="deleteDoctorLeave(${Number(doc.id)}, ${Number(lv.id)})">${MawaidiUI.escapeHtml(MawaidiUI.t("deleteLeaveBtn"))}</button>
      </div>
    `;
  }).join("");
}

async function saveDoctorSchedules() {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  const doctorId = Number(document.getElementById("schedDoctorId").value);
  const schedules = [];
  for (let dow = 0; dow <= 6; dow++) {
    const isWorkingDay = !!document.getElementById(`schedWorking_${dow}`)?.checked;
    const startTime = normalizeTimeSpanStr(document.getElementById(`schedStart_${dow}`)?.value) || "09:00:00";
    const endTime = normalizeTimeSpanStr(document.getElementById(`schedEnd_${dow}`)?.value) || "17:00:00";
    const breakStart = normalizeTimeSpanStr(document.getElementById(`schedBreakStart_${dow}`)?.value);
    const breakEnd = normalizeTimeSpanStr(document.getElementById(`schedBreakEnd_${dow}`)?.value);
    schedules.push({ dayOfWeek: dow, startTime, endTime, breakStart, breakEnd, isWorkingDay });
  }

  const btn = document.getElementById("saveScheduleBtn");
  btn.disabled = true;
  try {
    const res = await portalFetch(`${API_ROOT}/portal/doctors/${doctorId}/schedules`, {
      method: "PUT",
      body: JSON.stringify({ schedules })
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Saved", res.ok ? "ok" : "err");
    if (res.ok) {
      await loadDoctorsForManual();
      const updated = portalDoctors.find(x => Number(x.id) === doctorId);
      if (updated) renderScheduleEditorGrid(updated);
    }
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    btn.disabled = false;
  }
}

async function addDoctorLeave() {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  const doctorId = Number(document.getElementById("schedDoctorId").value);
  const date = document.getElementById("leaveDateInput").value;
  if (!date) return MawaidiUI.toast("يرجى اختيار تاريخ الإجازة", "err");

  const startTime = normalizeTimeSpanStr(document.getElementById("leaveStartInput").value);
  const endTime = normalizeTimeSpanStr(document.getElementById("leaveEndInput").value);
  const reasonAr = document.getElementById("leaveReasonInput").value.trim() || null;

  const btn = document.getElementById("addLeaveBtn");
  btn.disabled = true;
  try {
    const res = await portalFetch(`${API_ROOT}/portal/doctors/${doctorId}/leaves`, {
      method: "POST",
      body: JSON.stringify({ date, startTime, endTime, reasonAr })
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Added", res.ok ? "ok" : "err");
    if (res.ok) {
      document.getElementById("leaveStartInput").value = "";
      document.getElementById("leaveEndInput").value = "";
      document.getElementById("leaveReasonInput").value = "";
      await loadDoctorsForManual();
      const updated = portalDoctors.find(x => Number(x.id) === doctorId);
      if (updated) renderDoctorLeavesList(updated);
    }
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    btn.disabled = false;
  }
}

async function deleteDoctorLeave(doctorId, leaveId) {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  const key = `leave-del:${doctorId}:${leaveId}`;
  if (inFlightPortalActions.has(key)) return;
  inFlightPortalActions.add(key);
  try {
    const res = await portalFetch(`${API_ROOT}/portal/doctors/${doctorId}/leaves/${leaveId}`, {
      method: "DELETE"
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Deleted", res.ok ? "ok" : "err");
    if (res.ok) {
      await loadDoctorsForManual();
      const updated = portalDoctors.find(x => Number(x.id) === Number(doctorId));
      if (updated) renderDoctorLeavesList(updated);
    }
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    inFlightPortalActions.delete(key);
  }
}

/* ==========================================================================
   Lifecycle Actions & Modals
   ========================================================================== */
async function postLifecycleAction(id, endpoint, bodyObj = null) {
  const key = `appt:${id}:${endpoint}`;
  if (inFlightPortalActions.has(key)) return false;
  inFlightPortalActions.add(key);
  try {
    const res = await portalFetch(`${API_ROOT}/portal/appointments/${id}/${endpoint}`, {
      method: "POST",
      body: bodyObj ? JSON.stringify(bodyObj) : undefined
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Updated", res.ok ? "ok" : "err");
    if (res.ok) {
      await loadPortalData(false, false);
      if (activeDrawerApptId === Number(id)) {
        await openDetailsDrawer(id, true);
      }
    }
    return res.ok;
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
    return false;
  } finally {
    inFlightPortalActions.delete(key);
  }
}

function approveAppt(id) { return postLifecycleAction(id, "approve"); }
function checkInAppt(id) { return postLifecycleAction(id, "check-in"); }
function completeAppt(id) { return postLifecycleAction(id, "complete"); }
function noShowAppt(id) { return postLifecycleAction(id, "no-show"); }

function openRejectModal(id) {
  document.getElementById("rejectApptId").value = id;
  document.getElementById("rejectReasonInput").value = "";
  document.getElementById("rejectModal").classList.add("open");
}
function closeRejectModal() { document.getElementById("rejectModal").classList.remove("open"); }
async function submitRejectAppt() {
  const id = document.getElementById("rejectApptId").value;
  const reasonAr = document.getElementById("rejectReasonInput").value.trim();
  closeRejectModal();
  await postLifecycleAction(id, "reject", { reasonAr });
}

function openCancelModal(id) {
  document.getElementById("cancelApptId").value = id;
  document.getElementById("cancelReasonInput").value = "";
  document.getElementById("cancelModal").classList.add("open");
}
function closeCancelModal() { document.getElementById("cancelModal").classList.remove("open"); }
async function submitCancelAppt() {
  const id = document.getElementById("cancelApptId").value;
  const reasonAr = document.getElementById("cancelReasonInput").value.trim();
  closeCancelModal();
  await postLifecycleAction(id, "cancel", { reasonAr });
}

function openRescheduleModal(id) {
  const appt = allAppointments.find(x => Number(x.id) === Number(id));
  document.getElementById("propApptId").value = id;
  if (appt?.appointmentDate) document.getElementById("propDate").value = appt.appointmentDate;
  if (appt?.startTime) document.getElementById("propTime").value = String(appt.startTime).slice(0, 5);
  document.getElementById("propNote").value = "";
  document.getElementById("rescheduleModal").classList.add("open");
}
function closeRescheduleModal() { document.getElementById("rescheduleModal").classList.remove("open"); }
async function submitProposeReschedule() {
  const id = document.getElementById("propApptId").value;
  const proposedDate = document.getElementById("propDate").value;
  let t = document.getElementById("propTime").value;
  if (t.length === 5) t += ":00";
  const noteAr = document.getElementById("propNote").value.trim();
  closeRescheduleModal();
  await postLifecycleAction(id, "propose-reschedule", { proposedDate, proposedStartTime: t, noteAr });
}

function openClinicRescheduleModal(id) {
  const appt = allAppointments.find(x => Number(x.id) === Number(id));
  document.getElementById("reschedApptId").value = id;
  if (appt?.appointmentDate) document.getElementById("reschedDate").value = appt.appointmentDate;
  if (appt?.startTime) document.getElementById("reschedTime").value = String(appt.startTime).slice(0, 5);
  document.getElementById("reschedNote").value = "";
  document.getElementById("clinicRescheduleModal").classList.add("open");
}
function closeClinicRescheduleModal() { document.getElementById("clinicRescheduleModal").classList.remove("open"); }
async function submitClinicReschedule() {
  const id = document.getElementById("reschedApptId").value;
  const newDate = document.getElementById("reschedDate").value;
  let t = document.getElementById("reschedTime").value;
  if (t.length === 5) t += ":00";
  const noteAr = document.getElementById("reschedNote").value.trim();
  const ok = await postLifecycleAction(id, "reschedule", { newDate, newStartTime: t, noteAr });
  if (ok) closeClinicRescheduleModal();
}

/* ==========================================================================
   Manual Booking & Clinic Settings
   ========================================================================== */
async function createManualAppointment() {
  const doctorId = Number(document.getElementById("manualDoctorId").value);
  if (!doctorId) return MawaidiUI.toast("يرجى اختيار طبيب أولاً", "err");
  let startTime = document.getElementById("manualStartTime").value;
  if (!startTime) return MawaidiUI.toast("يرجى تحديد وقت البداية", "err");
  if (/^\d{2}:\d{2}$/.test(startTime)) startTime += ":00";

  const payload = {
    doctorId,
    patientName: document.getElementById("manualPatientName").value.trim(),
    patientPhone: document.getElementById("manualPatientPhone").value.trim(),
    visitType: Number(document.getElementById("manualVisitType").value),
    appointmentDate: document.getElementById("manualDate").value,
    startTime,
    patientNotes: document.getElementById("manualNotes").value.trim() || null
  };

  const btn = document.getElementById("manualSubmitBtn");
  if (btn.disabled) return;
  btn.disabled = true;
  try {
    const res = await portalFetch(`${API_ROOT}/portal/appointments/manual`, {
      method: "POST",
      body: JSON.stringify(payload)
    });
    const d = await res.json().catch(() => ({}));
    const errText = d.message || d.title || (d.errors ? JSON.stringify(d.errors) : "Error");
    MawaidiUI.toast(res.ok ? (d.message || "Success") : errText, res.ok ? "ok" : "err");
    if (res.ok) {
      document.getElementById("manualPatientName").value = "";
      document.getElementById("manualPatientPhone").value = "";
      document.getElementById("manualNotes").value = "";
      await loadPortalData(false, false);
      switchView("appts");
    }
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    btn.disabled = false;
  }
}

async function saveSettings() {
  const btn = document.getElementById("saveSettingsBtn");
  btn.disabled = true;
  const maxPerHourVal = Number(document.getElementById("setMaxPerHour")?.value || 4);
  const payload = {
    autoApproveBookings: document.getElementById("setAutoApprove").checked,
    maxPatientsPerHour: Number.isFinite(maxPerHourVal) ? Math.min(12, Math.max(1, maxPerHourVal)) : 4,
    googleMapsUrl: document.getElementById("setMapsUrl").value.trim() || null,
    webhookUrl: document.getElementById("setWebhookUrl").value.trim() || null
  };
  try {
    const res = await portalFetch(`${API_ROOT}/portal/settings`, {
      method: "PUT",
      body: JSON.stringify(payload)
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Saved", res.ok ? "ok" : "err");
    if (res.ok) await loadPortalData(false, false);
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    btn.disabled = false;
  }
}

function openChangePasswordModal() {
  document.getElementById("cpCurrentPwd").value = "";
  document.getElementById("cpNewPwd").value = "";
  document.getElementById("cpConfirmPwd").value = "";
  document.getElementById("changePasswordModal")?.classList.add("open");
}

function closeChangePasswordModal() {
  document.getElementById("changePasswordModal")?.classList.remove("open");
}

async function submitChangePassword() {
  const cur = document.getElementById("cpCurrentPwd").value;
  const next = document.getElementById("cpNewPwd").value;
  const conf = document.getElementById("cpConfirmPwd").value;
  if (!cur || !next) return MawaidiUI.toast(MawaidiUI.t("loginRequiredErr"), "err");
  if (next !== conf) return MawaidiUI.toast(MawaidiUI.t("passwordMismatchErr"), "err");

  const btn = document.getElementById("cpSubmitBtn");
  if (btn) btn.disabled = true;
  try {
    const res = await portalFetch(`${API_ROOT}/auth/change-password`, {
      method: "POST",
      body: JSON.stringify({ currentPassword: cur, newPassword: next })
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || (res.ok ? "Updated" : "Error"), res.ok ? "ok" : "err");
    if (res.ok) {
      closeChangePasswordModal();
      logout(true);
    }
  } catch (_) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    if (btn) btn.disabled = false;
  }
}

async function logoutAllSessions() {
  try {
    const res = await portalFetch(`${API_ROOT}/auth/logout-all`, { method: "POST" });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Logged out all sessions", res.ok ? "ok" : "err");
  } catch (_) {}
  logout(false);
}

document.getElementById("calendarCanvas")?.addEventListener("click", (e) => {
  const prefillBtn = e.target.closest(".js-cal-prefill");
  if (prefillBtn) {
    prefillManualFromCalendar(prefillBtn.dataset.calDate || "", prefillBtn.dataset.calSlot || "");
    return;
  }
  const jumpEl = e.target.closest(".js-cal-jump");
  if (jumpEl && jumpEl.dataset.calJump) {
    calCursorDate = jumpEl.dataset.calJump;
    setCalendarMode("day");
  }
});

/* ==========================================================================
   Staff Management (ClinicOwner Only) & Blocked Patients (Both Roles)
   ========================================================================== */
async function loadStaffList() {
  if (!getToken() || !isClinicOwner()) return;
  const tbody = document.getElementById("staffTableBody");
  if (tbody) tbody.innerHTML = MawaidiUI.renderTableSkeleton(6, 3);
  try {
    const res = await portalFetch(`${API_ROOT}/portal/staff?_t=${Date.now()}`, { cache: "no-store" });
    if (res.status === 401) return;
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    portalStaff = await res.json();
    renderStaffList();
  } catch (err) {
    if (tbody) tbody.innerHTML = `<tr><td colspan="6">${MawaidiUI.renderError(MawaidiUI.t("errorTitle"), MawaidiUI.t("errorDesc"))}</td></tr>`;
  }
}

function renderStaffList() {
  const tbody = document.getElementById("staffTableBody");
  if (!tbody) return;
  if (!portalStaff.length) {
    tbody.innerHTML = `<tr><td colspan="6">${MawaidiUI.renderEmpty(MawaidiUI.t("staffListTitle"), MawaidiUI.t("noStaff"))}</td></tr>`;
    return;
  }
  const currentId = Number(getStoredUser()?.id || 0);
  tbody.innerHTML = portalStaff.map(u => {
    const isSelf = currentId > 0 && Number(u.id) === currentId;
    const isRec = String(u.role) === "Receptionist";
    const active = !!u.isActive;
    return `
      <tr>
        <td><strong>${MawaidiUI.escapeHtml(u.fullName)}</strong></td>
        <td class="mwd-num">${MawaidiUI.escapeHtml(u.usernameOrEmail)}</td>
        <td><span class="mwd-badge ${isRec ? "info" : "ok"}">${MawaidiUI.escapeHtml(getRoleLabel(u.role))}</span></td>
        <td><span class="mwd-badge ${active ? "ok" : "bad"}">${MawaidiUI.escapeHtml(MawaidiUI.t(active ? "statusActive" : "statusInactive"))}</span></td>
        <td class="mwd-num">${MawaidiUI.escapeHtml(MawaidiUI.formatDateTimeIso(u.createdAt))}</td>
        <td>
          ${!isSelf
            ? `<button type="button" class="mwd-btn ${active ? "mwd-btn-warn" : "mwd-btn-ok"} mwd-btn-sm" onclick="toggleStaffStatus(${Number(u.id)}, ${!active})">${MawaidiUI.escapeHtml(MawaidiUI.t(active ? "deactivateBtn" : "activateBtn"))}</button>`
            : `<span class="mwd-badge neutral">Current</span>`}
        </td>
      </tr>
    `;
  }).join("");
}

async function createStaffUser() {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  const fullName = document.getElementById("staffFullName").value.trim();
  const usernameOrEmail = document.getElementById("staffUsername").value.trim();
  const password = document.getElementById("staffPassword").value;
  const role = document.getElementById("staffRole").value || "Receptionist";

  if (!fullName || !usernameOrEmail || !password) {
    return MawaidiUI.toast("يرجى تعبئة الاسم واسم المستخدم وكلمة المرور", "err");
  }

  const btn = document.getElementById("createStaffBtn");
  btn.disabled = true;
  try {
    const res = await portalFetch(`${API_ROOT}/portal/staff`, {
      method: "POST",
      body: JSON.stringify({ fullName, usernameOrEmail, password, role })
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Created", res.ok ? "ok" : "err");
    if (res.ok) {
      document.getElementById("staffFullName").value = "";
      document.getElementById("staffUsername").value = "";
      document.getElementById("staffPassword").value = "";
      await loadStaffList();
    }
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    btn.disabled = false;
  }
}

async function toggleStaffStatus(userId, nextIsActive) {
  if (!isClinicOwner()) return MawaidiUI.toast(MawaidiUI.t("accessDeniedToast"), "err");
  const key = `staff-status:${userId}`;
  if (inFlightPortalActions.has(key)) return;
  inFlightPortalActions.add(key);
  try {
    const res = await portalFetch(`${API_ROOT}/portal/staff/${userId}/status`, {
      method: "PATCH",
      body: JSON.stringify({ isActive: nextIsActive })
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Updated", res.ok ? "ok" : "err");
    if (res.ok) await loadStaffList();
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    inFlightPortalActions.delete(key);
  }
}

async function loadBlockedPatients() {
  if (!getToken()) return;
  const tbody = document.getElementById("blockedTableBody");
  if (tbody) tbody.innerHTML = MawaidiUI.renderTableSkeleton(4, 3);
  try {
    const res = await portalFetch(`${API_ROOT}/portal/blocked-patients?_t=${Date.now()}`, { cache: "no-store" });
    if (res.status === 401) return;
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    portalBlockedPatients = await res.json();
    renderBlockedPatients();
  } catch (err) {
    if (tbody) tbody.innerHTML = `<tr><td colspan="4">${MawaidiUI.renderError(MawaidiUI.t("errorTitle"), MawaidiUI.t("errorDesc"))}</td></tr>`;
  }
}

function renderBlockedPatients() {
  const tbody = document.getElementById("blockedTableBody");
  if (!tbody) return;
  if (!portalBlockedPatients.length) {
    tbody.innerHTML = `<tr><td colspan="4">${MawaidiUI.renderEmpty(MawaidiUI.t("blockedListTitle"), MawaidiUI.t("noBlocked"))}</td></tr>`;
    return;
  }
  tbody.innerHTML = portalBlockedPatients.map(b => `
    <tr>
      <td>${renderPhoneLinkHtml(b.patientPhone, "font-size:13px;")}</td>
      <td>${MawaidiUI.escapeHtml(b.reasonAr || "-")}</td>
      <td class="mwd-num">${MawaidiUI.escapeHtml(MawaidiUI.formatDateTimeIso(b.blockedAtUtc))}</td>
      <td>
        <button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm js-unblock-phone" data-unblock-phone="${MawaidiUI.escapeHtml(b.patientPhone)}">${MawaidiUI.escapeHtml(MawaidiUI.t("unblockBtn"))}</button>
      </td>
    </tr>
  `).join("");
}

async function blockPatientPhone() {
  const patientPhone = document.getElementById("blockPatientPhone").value.trim();
  const reasonAr = document.getElementById("blockReasonAr").value.trim() || null;
  if (!patientPhone) return MawaidiUI.toast("يرجى إدخال رقم الهاتف", "err");

  const btn = document.getElementById("blockPhoneSubmitBtn");
  btn.disabled = true;
  try {
    const res = await portalFetch(`${API_ROOT}/portal/blocked-patients`, {
      method: "POST",
      body: JSON.stringify({ patientPhone, reasonAr })
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Blocked", res.ok ? "ok" : "err");
    if (res.ok) {
      document.getElementById("blockPatientPhone").value = "";
      document.getElementById("blockReasonAr").value = "";
      await loadBlockedPatients();
    }
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    btn.disabled = false;
  }
}

async function unblockPatientPhone(phone) {
  const key = `unblock:${phone}`;
  if (inFlightPortalActions.has(key)) return;
  inFlightPortalActions.add(key);
  try {
    const res = await portalFetch(`${API_ROOT}/portal/blocked-patients/${encodeURIComponent(phone)}`, {
      method: "DELETE"
    });
    const d = await res.json().catch(() => ({}));
    MawaidiUI.toast(d.message || "Unblocked", res.ok ? "ok" : "err");
    if (res.ok) await loadBlockedPatients();
  } catch (err) {
    MawaidiUI.toast(MawaidiUI.t("errorDesc"), "err");
  } finally {
    inFlightPortalActions.delete(key);
  }
}

applyTranslations();
if (getToken()) {
  enterPortal();
}
