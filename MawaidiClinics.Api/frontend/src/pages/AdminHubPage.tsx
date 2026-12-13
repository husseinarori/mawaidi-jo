import React, { useCallback, useEffect, useState } from "react";
import {
  ShieldCheck,
  BarChart3,
  Building2,
  FolderKanban,
  Bell,
  KeyRound,
  FileText,
  CheckCircle2,
  Ban,
  Star,
  Send,
  Plus,
  Loader2,
  Copy,
} from "lucide-react";
import { apiRequest, ApiError } from "../lib/api";
import { useI18n } from "../lib/i18n";
import type {
  AdminOverview,
  AdminProviderSummary,
  ApiKeyItem,
  AuditLogItem,
  Category,
  DemoAccount,
  NotificationOutboxItem,
  User,
} from "../types/api";
import { StatusBadge } from "../components/StatusBadge";

interface AdminHubPageProps {
  currentUser: User | null;
  onDemoSwitch: (roleKey: DemoAccount["role_key"]) => void;
  onToast: (type: "success" | "error" | "info", title: string, desc?: string) => void;
}

type AdminTab = "overview" | "providers" | "categories" | "notifications" | "audit" | "api";

export const AdminHubPage: React.FC<AdminHubPageProps> = ({
  currentUser,
  onDemoSwitch,
  onToast,
}) => {
  const { lang, t } = useI18n();
  const isAdmin = currentUser?.role === "super_admin";

  const [tab, setTab] = useState<AdminTab>("overview");
  const [overview, setOverview] = useState<AdminOverview | null>(null);
  const [providers, setProviders] = useState<AdminProviderSummary[]>([]);
  const [categories, setCategories] = useState<Category[]>([]);
  const [notifications, setNotifications] = useState<NotificationOutboxItem[]>([]);
  const [auditLogs, setAuditLogs] = useState<AuditLogItem[]>([]);
  const [apiKeys, setApiKeys] = useState<ApiKeyItem[]>([]);
  const [loading, setLoading] = useState(false);

  // Forms & API Tester
  const [newCat, setNewCat] = useState({
    name_ar: "",
    name_en: "",
    slug: "",
    color_hex: "#0D9488",
    description_ar: "",
    default_slot_duration_min: 30,
  });
  const [newKeyName, setNewKeyName] = useState("");
  const [createdRawKey, setCreatedRawKey] = useState<string | null>(null);
  const [testApiKey, setTestApiKey] = useState("");
  const [apiTestResult, setApiTestResult] = useState<string>("");
  const [webhookEvent, setWebhookEvent] = useState("booking.confirmed");
  const [webhookResult, setWebhookResult] = useState<string>("");

  const loadAdminData = useCallback(async () => {
    if (!isAdmin) return;
    setLoading(true);
    try {
      const [ov, provs, cats, notifs, logs, keys] = await Promise.all([
        apiRequest<AdminOverview>("/admin/overview"),
        apiRequest<AdminProviderSummary[]>("/admin/providers"),
        apiRequest<Category[]>("/admin/categories"),
        apiRequest<NotificationOutboxItem[]>("/admin/notifications?limit=40"),
        apiRequest<AuditLogItem[]>("/admin/audit-logs?limit=40"),
        apiRequest<ApiKeyItem[]>("/integrations/api-keys"),
      ]);
      setOverview(ov);
      setProviders(provs);
      setCategories(cats);
      setNotifications(notifs);
      setAuditLogs(logs);
      setApiKeys(keys);
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    } finally {
      setLoading(false);
    }
  }, [isAdmin, lang, onToast]);

  useEffect(() => {
    loadAdminData();
  }, [loadAdminData]);

  if (!isAdmin) {
    return (
      <div className="max-w-xl mx-auto my-12 rounded-3xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 p-8 text-center space-y-5 shadow-sm">
        <ShieldCheck className="w-12 h-12 text-brand-600 mx-auto" />
        <h2 className="text-xl font-extrabold">{t("مركز قيادة الإدارة والـ API", "Super Admin & API Developer Hub")}</h2>
        <p className="text-sm text-slate-600 dark:text-slate-300">
          {t(
            "هذه اللوحة مخصصة لمدير المنصة العام لإدارة المزودين والقطاعات ومراقبة الإشعارات واختبار الـ API.",
            "This hub is reserved for the Super Admin to approve providers, manage categories, inspect outbox logs, and test APIs."
          )}
        </p>
        {import.meta.env.DEV && import.meta.env.VITE_ENABLE_DEMO_AUTH === "true" && (
          <button
            onClick={() => onDemoSwitch("super_admin")}
            className="px-5 py-2.5 rounded-xl bg-brand-600 hover:bg-brand-700 text-white text-xs font-bold"
          >
            {t("تبديل سريع إلى المدير العام للمنصة", "Switch to Super Admin")}
          </button>
        )}
      </div>
    );
  }

  const handleProviderStatus = async (
    id: number,
    status: "approved" | "suspended" | "pending_review",
    isFeatured?: boolean
  ) => {
    try {
      await apiRequest(`/admin/providers/${id}/status`, {
        method: "PATCH",
        body: JSON.stringify({ status, is_featured: isFeatured }),
      });
      onToast("success", t("تم تحديث حالة المزوّد", "Provider updated"));
      loadAdminData();
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  const handleCreateCategory = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await apiRequest("/admin/categories", {
        method: "POST",
        body: JSON.stringify({ ...newCat, icon: "calendar", is_active: true, sort_order: categories.length + 1 }),
      });
      setNewCat({ name_ar: "", name_en: "", slug: "", color_hex: "#0D9488", description_ar: "", default_slot_duration_min: 30 });
      onToast("success", t("تمت إضافة القطاع بنجاح", "Category created"));
      loadAdminData();
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  const handleCreateApiKey = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newKeyName.trim()) return;
    try {
      const created = await apiRequest<ApiKeyItem>("/integrations/api-keys", {
        method: "POST",
        body: JSON.stringify({ name: newKeyName }),
      });
      setCreatedRawKey(created.raw_key || null);
      if (created.raw_key) setTestApiKey(created.raw_key);
      setNewKeyName("");
      onToast("success", t("تم توليد مفتاح API جديد", "API Key generated"));
      loadAdminData();
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  const runPartnerApiTest = async (endpoint: string) => {
    try {
      const res = await apiRequest<unknown>(endpoint, { apiKey: testApiKey });
      setApiTestResult(JSON.stringify(res, null, 2));
      onToast("success", t("نجح اختبار X-API-Key (200 OK)", "Partner API test passed (200 OK)"));
    } catch (err) {
      if (err instanceof ApiError) {
        setApiTestResult(JSON.stringify({ status: err.status, error: err.messageEn }, null, 2));
        onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
      }
    }
  };

  const runWebhookTest = async () => {
    try {
      const res = await apiRequest<unknown>("/integrations/webhooks/test", {
        method: "POST",
        body: JSON.stringify({ event_type: webhookEvent }),
      });
      setWebhookResult(JSON.stringify(res, null, 2));
      onToast("success", t("تمت محاكاة إرسال Webhook بنجاح", "Webhook test simulated"));
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-extrabold text-slate-900 dark:text-white">
            {t("مركز قيادة منصة مواعيدي الأردن", "Mawaidi JO Admin Command Center")}
          </h1>
          <p className="text-xs text-slate-500">
            {t("إحصائيات المملكة، اعتماد المزودين، سجل إشعارات واتساب/SMS، ومختبر التكامل", "Kingdom KPIs, provider approvals, outbox & API hub")}
          </p>
        </div>
        <a
          href="/docs"
          target="_blank"
          rel="noreferrer"
          className="px-4 py-2 rounded-xl bg-slate-900 dark:bg-slate-800 text-white text-xs font-bold"
        >
          Swagger OpenAPI (/docs) ↗
        </a>
      </div>

      {/* Tabs */}
      <div className="flex flex-wrap gap-2">
        {(
          [
            ["overview", t("نظرة عامة", "Analytics"), <BarChart3 className="w-4 h-4" />],
            ["providers", t("اعتماد المزودين", "Providers"), <Building2 className="w-4 h-4" />],
            ["categories", t("القطاعات", "Categories"), <FolderKanban className="w-4 h-4" />],
            ["notifications", t("سجل الإشعارات", "Notification Outbox"), <Bell className="w-4 h-4" />],
            ["audit", t("سجل التدقيق", "Audit Logs"), <FileText className="w-4 h-4" />],
            ["api", t("مختبر الـ API والويبهوك", "API & Webhooks"), <KeyRound className="w-4 h-4" />],
          ] as const
        ).map(([id, label, icon]) => (
          <button
            key={id}
            onClick={() => setTab(id)}
            className={`inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold border ${
              tab === id
                ? "bg-brand-600 text-white border-brand-600 shadow-sm"
                : "bg-white dark:bg-slate-900 text-slate-600 dark:text-slate-300 border-slate-200 dark:border-slate-800"
            }`}
          >
            {icon}
            <span>{label}</span>
          </button>
        ))}
      </div>

      {loading && !overview ? (
        <div className="py-12 flex justify-center">
          <Loader2 className="w-7 h-7 animate-spin text-brand-600" />
        </div>
      ) : tab === "overview" && overview ? (
        <div className="space-y-6">
          <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
            {[
              { label: t("المزودون المعتمدون", "Approved Providers"), val: `${overview.approved_providers} / ${overview.total_providers}` },
              { label: t("بانتظار الاعتماد", "Pending Review"), val: overview.pending_providers },
              { label: t("إجمالي المواعيد", "Total Appointments"), val: overview.total_appointments },
              { label: t("رسائل الإشعارات المرسلة", "Outbox Notifications"), val: overview.total_notifications_sent },
            ].map((k) => (
              <div key={k.label} className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 p-4">
                <div className="text-xs font-bold text-slate-500">{k.label}</div>
                <div className="text-2xl font-black text-brand-700 dark:text-brand-400 mt-1">{k.val}</div>
              </div>
            ))}
          </div>

          <div className="grid grid-cols-1 lg:grid-cols-2 gap-5">
            <div className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 p-5 space-y-3">
              <h3 className="text-sm font-extrabold">{t("التوزيع حسب المحافظة", "Distribution by Governorate")}</h3>
              {overview.by_governorate.filter((g) => g.providers_count > 0 || g.bookings_count > 0).map((g) => (
                <div key={g.governorate_id} className="space-y-1 text-xs">
                  <div className="flex justify-between font-bold">
                    <span>{lang === "ar" ? g.name_ar : g.name_en}</span>
                    <span>{g.providers_count} {t("مزود", "providers")} • {g.bookings_count} {t("حجز", "bookings")}</span>
                  </div>
                  <div className="h-2 rounded-full bg-slate-100 dark:bg-slate-800 overflow-hidden">
                    <div
                      className="h-full bg-brand-600 rounded-full"
                      style={{ width: `${Math.min(100, Math.max(8, (g.bookings_count / Math.max(1, overview.total_appointments)) * 100))}%` }}
                    />
                  </div>
                </div>
              ))}
            </div>

            <div className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 p-5 space-y-3">
              <h3 className="text-sm font-extrabold">{t("التوزيع حسب القطاع", "Distribution by Sector")}</h3>
              {overview.by_category.map((c) => (
                <div key={c.category_id} className="space-y-1 text-xs">
                  <div className="flex justify-between font-bold">
                    <span>{lang === "ar" ? c.name_ar : c.name_en}</span>
                    <span>{c.providers_count} {t("مزود", "providers")} • {c.bookings_count} {t("حجز", "bookings")}</span>
                  </div>
                  <div className="h-2 rounded-full bg-slate-100 dark:bg-slate-800 overflow-hidden">
                    <div
                      className="h-full bg-amber-500 rounded-full"
                      style={{ width: `${Math.min(100, Math.max(8, (c.bookings_count / Math.max(1, overview.total_appointments)) * 100))}%` }}
                    />
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>
      ) : tab === "providers" ? (
        <div className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 divide-y divide-slate-100 dark:divide-slate-800">
          {providers.map((p) => (
            <div key={p.id} className="p-4 flex flex-wrap items-center justify-between gap-3">
              <div className="space-y-1">
                <div className="flex items-center gap-2">
                  <span className="font-extrabold text-sm">{lang === "ar" ? p.name_ar : p.name_en}</span>
                  <StatusBadge status={p.status} />
                  {p.is_featured && <Star className="w-4 h-4 fill-amber-400 text-amber-400" />}
                </div>
                <div className="text-xs text-slate-500">
                  {p.category_name_ar} • {p.governorate_name_ar} — {p.area_name_ar} • {p.owner_name} ({p.appointments_count} {t("حجز", "bookings")})
                </div>
              </div>
              <div className="flex flex-wrap gap-1.5">
                {p.status !== "approved" && (
                  <button
                    onClick={() => handleProviderStatus(p.id, "approved", p.is_featured)}
                    className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-emerald-600 text-white text-xs font-bold"
                  >
                    <CheckCircle2 className="w-3.5 h-3.5" />
                    {t("اعتماد", "Approve")}
                  </button>
                )}
                {p.status !== "suspended" && (
                  <button
                    onClick={() => handleProviderStatus(p.id, "suspended", p.is_featured)}
                    className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-rose-100 text-rose-700 text-xs font-bold"
                  >
                    <Ban className="w-3.5 h-3.5" />
                    {t("تعليق", "Suspend")}
                  </button>
                )}
                <button
                  onClick={() => handleProviderStatus(p.id, p.status, !p.is_featured)}
                  className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg border border-slate-200 dark:border-slate-700 text-xs font-bold"
                >
                  <Star className="w-3.5 h-3.5 text-amber-500" />
                  {p.is_featured ? t("إلغاء التمييز", "Unfeature") : t("تمييز", "Feature")}
                </button>
              </div>
            </div>
          ))}
        </div>
      ) : tab === "categories" ? (
        <div className="grid grid-cols-1 lg:grid-cols-3 gap-5">
          <form onSubmit={handleCreateCategory} className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 p-5 space-y-3 h-fit">
            <h3 className="text-sm font-extrabold">{t("إضافة قطاع ديناميكي جديد", "Create Sector Category")}</h3>
            <input
              required
              placeholder={t("اسم القطاع بالعربية", "Arabic Name")}
              value={newCat.name_ar}
              onChange={(e) => setNewCat({ ...newCat, name_ar: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-xs"
            />
            <input
              required
              dir="ltr"
              placeholder="English Name"
              value={newCat.name_en}
              onChange={(e) => setNewCat({ ...newCat, name_en: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-xs"
            />
            <input
              required
              dir="ltr"
              placeholder="slug (e.g. gov-services)"
              value={newCat.slug}
              onChange={(e) => setNewCat({ ...newCat, slug: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-xs"
            />
            <button type="submit" className="w-full py-2.5 rounded-xl bg-brand-600 text-white text-xs font-bold">
              {t("إضافة القطاع", "Add Category")}
            </button>
          </form>

          <div className="lg:col-span-2 grid grid-cols-1 sm:grid-cols-2 gap-3">
            {categories.map((c) => (
              <div key={c.id} className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 p-4 space-y-2">
                <div className="flex items-center justify-between">
                  <span className="font-extrabold text-sm">{lang === "ar" ? c.name_ar : c.name_en}</span>
                  <span className="text-[11px] font-mono text-slate-400">{c.slug}</span>
                </div>
                <div className="text-xs text-slate-500">{c.description_ar}</div>
                <div className="flex flex-wrap gap-1 pt-1">
                  {c.fields.map((f) => (
                    <span key={f.id} className="px-2 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-[10px] font-bold">
                      {lang === "ar" ? f.label_ar : f.label_en}
                    </span>
                  ))}
                </div>
              </div>
            ))}
          </div>
        </div>
      ) : tab === "notifications" ? (
        <div className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 divide-y divide-slate-100 dark:divide-slate-800">
          {notifications.map((n) => (
            <div key={n.id} className="p-4 space-y-1">
              <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
                <div className="flex items-center gap-2">
                  <span className="px-2 py-0.5 rounded-full bg-emerald-100 text-emerald-800 font-bold uppercase text-[10px]">
                    {n.channel}
                  </span>
                  <span className="font-mono font-bold">{n.event_type}</span>
                  <span dir="ltr" className="text-slate-500">{n.recipient_phone}</span>
                </div>
                <span className="text-[11px] text-emerald-600 font-bold">{n.delivery_status}</span>
              </div>
              <p className="text-xs text-slate-800 dark:text-slate-200 font-semibold">
                {lang === "ar" ? n.message_ar : n.message_en}
              </p>
            </div>
          ))}
        </div>
      ) : tab === "audit" ? (
        <div className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 divide-y divide-slate-100 dark:divide-slate-800">
          {auditLogs.map((log) => (
            <div key={log.id} className="p-4 flex flex-wrap items-center justify-between gap-2 text-xs">
              <div>
                <div className="font-bold text-slate-900 dark:text-white">
                  {lang === "ar" ? log.summary_ar : log.summary_en}
                </div>
                <div className="text-slate-500 font-mono text-[11px]">
                  {log.action} • {log.actor_role} • {log.entity_type}#{log.entity_id}
                </div>
              </div>
              <span className="text-[11px] text-slate-400" dir="ltr">
                {log.created_at.slice(0, 19).replace("T", " ")}
              </span>
            </div>
          ))}
        </div>
      ) : (
        /* API Keys & Webhook Tester */
        <div className="grid grid-cols-1 lg:grid-cols-2 gap-5">
          <div className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 p-5 space-y-4">
            <h3 className="text-sm font-extrabold">{t("مفاتيح التكامل (X-API-Key)", "Partner API Keys")}</h3>
            <form onSubmit={handleCreateApiKey} className="flex gap-2">
              <input
                required
                value={newKeyName}
                onChange={(e) => setNewKeyName(e.target.value)}
                placeholder={t("اسم التطبيق أو البوت", "App or Bot Name")}
                className="flex-1 px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-xs"
              />
              <button type="submit" className="px-4 py-2 rounded-xl bg-brand-600 text-white text-xs font-bold inline-flex items-center gap-1">
                <Plus className="w-4 h-4" />
                {t("توليد", "Generate")}
              </button>
            </form>

            {createdRawKey && (
              <div className="p-3 rounded-xl bg-emerald-50 dark:bg-emerald-950/50 border border-emerald-200 dark:border-emerald-800 text-xs space-y-1">
                <div className="font-bold text-emerald-800 dark:text-emerald-300">
                  {t("احفظ هذا المفتاح الآن (يظهر مرة واحدة):", "Copy your new raw key now:")}
                </div>
                <div className="flex items-center justify-between gap-2 font-mono bg-white dark:bg-slate-900 px-2.5 py-1.5 rounded-lg" dir="ltr">
                  <span className="truncate">{createdRawKey}</span>
                  <button
                    onClick={() => navigator.clipboard?.writeText(createdRawKey)}
                    className="text-brand-600 shrink-0"
                  >
                    <Copy className="w-3.5 h-3.5" />
                  </button>
                </div>
              </div>
            )}

            <div className="space-y-2">
              {apiKeys.map((k) => (
                <div key={k.id} className="p-3 rounded-xl bg-slate-50 dark:bg-slate-800/70 border border-slate-200 dark:border-slate-700 flex items-center justify-between text-xs">
                  <div>
                    <div className="font-bold">{k.name}</div>
                    <div className="font-mono text-[11px] text-slate-500" dir="ltr">{k.key_prefix}...</div>
                  </div>
                  <span className={`font-bold ${k.is_active ? "text-emerald-600" : "text-rose-500"}`}>
                    {k.is_active ? t("نشط", "Active") : t("ملغى", "Revoked")}
                  </span>
                </div>
              ))}
            </div>
          </div>

          <div className="rounded-2xl bg-white dark:bg-slate-900 border border-slate-200 dark:border-slate-800 p-5 space-y-4">
            <h3 className="text-sm font-extrabold">{t("مختبر استدعاء API والويبهوك", "Live API & Webhook Tester")}</h3>
            <div className="space-y-2">
              <label className="block text-[11px] font-bold text-slate-500">X-API-Key</label>
              <input
                dir="ltr"
                value={testApiKey}
                onChange={(e) => setTestApiKey(e.target.value)}
                className="w-full px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 font-mono text-xs"
              />
              <div className="flex flex-wrap gap-2">
                <button
                  onClick={() => runPartnerApiTest("/integrations/ping")}
                  className="px-3 py-1.5 rounded-xl bg-brand-600 text-white text-xs font-bold"
                >
                  GET /integrations/ping
                </button>
                <button
                  onClick={() => runPartnerApiTest("/integrations/providers")}
                  className="px-3 py-1.5 rounded-xl bg-sky-600 text-white text-xs font-bold"
                >
                  GET /integrations/providers
                </button>
              </div>
              {apiTestResult && (
                <pre dir="ltr" className="p-3 rounded-xl bg-slate-950 text-emerald-400 text-[11px] overflow-x-auto max-h-44">
                  {apiTestResult}
                </pre>
              )}
            </div>

            <div className="pt-3 border-t border-slate-100 dark:border-slate-800 space-y-2">
              <label className="block text-[11px] font-bold text-slate-500">
                {t("محاكاة إرسال Webhook موقّع", "Test Signed Outbound Webhook")}
              </label>
              <div className="flex gap-2">
                <select
                  value={webhookEvent}
                  onChange={(e) => setWebhookEvent(e.target.value)}
                  className="flex-1 px-3 py-2 rounded-xl border border-slate-200 dark:border-slate-700 bg-slate-50 dark:bg-slate-800 text-xs"
                >
                  <option value="booking.confirmed">booking.confirmed</option>
                  <option value="booking.rescheduled">booking.rescheduled</option>
                  <option value="booking.cancelled">booking.cancelled</option>
                </select>
                <button
                  onClick={runWebhookTest}
                  className="px-4 py-2 rounded-xl bg-amber-600 text-white text-xs font-bold inline-flex items-center gap-1"
                >
                  <Send className="w-3.5 h-3.5" />
                  {t("اختبار", "Send")}
                </button>
              </div>
              {webhookResult && (
                <pre dir="ltr" className="p-3 rounded-xl bg-slate-950 text-amber-300 text-[11px] overflow-x-auto max-h-44">
                  {webhookResult}
                </pre>
              )}
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
