import React, { useCallback, useEffect, useState } from "react";
import {
  Calendar,
  Plus,
  Check,
  Play,
  Flag,
  UserX,
  XCircle,
  UserCheck,
  Clock,
  Users,
  Briefcase,
  Lock,
  Settings,
  Trash2,
  Loader2,
  Save,
  Building2,
} from "lucide-react";
import { apiRequest, ApiError } from "../lib/api";
import { formatJod, formatJordanDayName, formatTimeShort, getTodayAmmanIso } from "../lib/format";
import { useI18n } from "../lib/i18n";
import type {
  Appointment,
  BlockedPeriod,
  DemoAccount,
  ProviderCard,
  ProviderDashboardStats,
  Resource,
  Service,
  User,
  WeeklySchedule,
} from "../types/api";
import { StatusBadge } from "../components/StatusBadge";
import { WalkInModal } from "../components/WalkInModal";

interface ProviderDashboardPageProps {
  currentUser: User | null;
  onDemoSwitch: (roleKey: DemoAccount["role_key"]) => Promise<void>;
  onToast: (type: "success" | "error" | "info", title: string, desc?: string) => void;
}

type ProviderTab = "queue" | "services" | "resources" | "schedules" | "blocks" | "settings";

export const ProviderDashboardPage: React.FC<ProviderDashboardPageProps> = ({
  currentUser,
  onDemoSwitch,
  onToast,
}) => {
  const { lang, t } = useI18n();
  const isAuthorized =
    currentUser && ["provider_owner", "provider_staff", "super_admin"].includes(currentUser.role);

  const [autoActivating, setAutoActivating] = useState(false);
  const [allProviders, setAllProviders] = useState<ProviderCard[]>([]);
  const [selectedProviderId, setSelectedProviderId] = useState<number | null>(
    currentUser?.provider_id || null
  );
  const [selectedDate, setSelectedDate] = useState<string>(getTodayAmmanIso());
  const [activeTab, setActiveTab] = useState<ProviderTab>("queue");

  const [stats, setStats] = useState<ProviderDashboardStats | null>(null);
  const [appointments, setAppointments] = useState<Appointment[]>([]);
  const [services, setServices] = useState<Service[]>([]);
  const [resources, setResources] = useState<Resource[]>([]);
  const [schedules, setSchedules] = useState<WeeklySchedule[]>([]);
  const [blocks, setBlocks] = useState<BlockedPeriod[]>([]);
  const [settingsData, setSettingsData] = useState<Record<string, any> | null>(null);
  const [loading, setLoading] = useState(false);

  const [walkInOpen, setWalkInOpen] = useState(false);

  const [newSvc, setNewSvc] = useState({
    name_ar: "",
    name_en: "",
    duration_minutes: 30,
    price_jod: 20,
    prep_instructions_ar: "",
  });
  const [newRes, setNewRes] = useState({
    name_ar: "",
    name_en: "",
    title_ar: "",
    specialty_ar: "",
    capacity_per_slot: 1,
  });
  const [newBlock, setNewBlock] = useState({
    resource_id: "",
    start_datetime: `${getTodayAmmanIso()}T12:00`,
    end_datetime: `${getTodayAmmanIso()}T13:00`,
    reason_ar: "اجتماع / إغلاق مؤقت",
  });

  // Only auto-activate demo provider in explicit local dev demo mode
  useEffect(() => {
    const demoEnabled = import.meta.env.DEV && import.meta.env.VITE_ENABLE_DEMO_AUTH === "true";
    if (demoEnabled && !isAuthorized && !autoActivating) {
      setAutoActivating(true);
      onDemoSwitch("clinic_owner").finally(() => setAutoActivating(false));
    }
  }, [isAuthorized, autoActivating, onDemoSwitch]);

  useEffect(() => {
    if (currentUser?.provider_id) {
      setSelectedProviderId(currentUser.provider_id);
    } else if (currentUser?.role === "super_admin") {
      apiRequest<{ items: ProviderCard[] }>("/public/providers?page_size=50")
        .then((res) => {
          setAllProviders(res.items);
          if (!selectedProviderId && res.items[0]) {
            setSelectedProviderId(res.items[0].id);
          }
        })
        .catch(() => {});
    }
  }, [currentUser, selectedProviderId]);

  const effectiveProviderId =
    currentUser?.role === "super_admin"
      ? selectedProviderId
      : currentUser?.provider_id ?? selectedProviderId;

  const baseParams = new URLSearchParams();
  if (effectiveProviderId) baseParams.set("provider_id", String(effectiveProviderId));
  const pidQuery = baseParams.toString();

  const loadAllProviderData = useCallback(async () => {
    if (!isAuthorized) return;
    setLoading(true);
    try {
      const qPrefix = pidQuery ? `?${pidQuery}` : "";
      const dateParams = new URLSearchParams({ date: selectedDate });
      if (effectiveProviderId) dateParams.set("provider_id", String(effectiveProviderId));
      const dateQuery = `?${dateParams.toString()}`;

      const [st, appts, svcs, ress, scheds, blks, sets] = await Promise.all([
        apiRequest<ProviderDashboardStats>(`/provider/dashboard/stats${dateQuery}`),
        apiRequest<Appointment[]>(`/provider/appointments${dateQuery}`),
        apiRequest<Service[]>(`/provider/services${qPrefix}`),
        apiRequest<Resource[]>(`/provider/resources${qPrefix}`),
        apiRequest<WeeklySchedule[]>(`/provider/schedules${qPrefix}`),
        apiRequest<BlockedPeriod[]>(`/provider/blocked-periods${qPrefix}`),
        apiRequest<Record<string, any>>(`/provider/settings${qPrefix}`),
      ]);
      setStats(st);
      setAppointments(appts);
      setServices(svcs);
      setResources(ress);
      setSchedules(scheds.filter((s) => s.resource_id === null));
      setBlocks(blks);
      setSettingsData(sets);
      if (!selectedProviderId && st.provider_id) setSelectedProviderId(st.provider_id);
    } catch (err) {
      if (err instanceof ApiError) {
        onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
      }
    } finally {
      setLoading(false);
    }
  }, [isAuthorized, pidQuery, effectiveProviderId, selectedDate, selectedProviderId, lang, onToast]);

  useEffect(() => {
    loadAllProviderData();
  }, [loadAllProviderData]);

  if (!isAuthorized) {
    return (
      <div className="py-20 flex flex-col items-center justify-center gap-3 text-slate-600">
        <Loader2 className="w-8 h-8 animate-spin text-[#1D4ED8]" />
        <p className="text-sm font-bold">{t("جاري تحميل لوحة المزوّد...", "Loading Provider Portal...")}</p>
      </div>
    );
  }

  const handleStatusAction = async (
    apptId: number,
    action: "confirm" | "check_in" | "start" | "complete" | "no_show" | "cancel"
  ) => {
    try {
      await apiRequest<Appointment>(
        `/provider/appointments/${apptId}/status${pidQuery ? `?${pidQuery}` : ""}`,
        {
          method: "PATCH",
          body: JSON.stringify({ action }),
        }
      );
      onToast("success", t("تم تحديث حالة الموعد", "Appointment status updated"));
      loadAllProviderData();
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  const handleAddService = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await apiRequest(`/provider/services${pidQuery ? `?${pidQuery}` : ""}`, {
        method: "POST",
        body: JSON.stringify({ ...newSvc, description_ar: "", is_active: true }),
      });
      setNewSvc({ name_ar: "", name_en: "", duration_minutes: 30, price_jod: 20, prep_instructions_ar: "" });
      onToast("success", t("تمت إضافة الخدمة", "Service added"));
      loadAllProviderData();
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  const handleDeleteService = async (id: number) => {
    await apiRequest(`/provider/services/${id}${pidQuery ? `?${pidQuery}` : ""}`, { method: "DELETE" });
    onToast("info", t("تم إيقاف الخدمة", "Service deactivated"));
    loadAllProviderData();
  };

  const handleAddResource = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await apiRequest(`/provider/resources${pidQuery ? `?${pidQuery}` : ""}`, {
        method: "POST",
        body: JSON.stringify({ ...newRes, is_active: true, service_ids: [] }),
      });
      setNewRes({ name_ar: "", name_en: "", title_ar: "", specialty_ar: "", capacity_per_slot: 1 });
      onToast("success", t("تمت إضافة المختص / الغرفة", "Resource added"));
      loadAllProviderData();
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  const handleSaveSchedules = async () => {
    try {
      await apiRequest(`/provider/schedules${pidQuery ? `?${pidQuery}` : ""}`, {
        method: "PUT",
        body: JSON.stringify({ schedules }),
      });
      onToast("success", t("تم حفظ جدول الدوام", "Schedule saved"));
      loadAllProviderData();
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  const handleAddBlock = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await apiRequest(`/provider/blocked-periods${pidQuery ? `?${pidQuery}` : ""}`, {
        method: "POST",
        body: JSON.stringify({
          resource_id: newBlock.resource_id ? Number(newBlock.resource_id) : null,
          start_datetime: `${newBlock.start_datetime}:00`,
          end_datetime: `${newBlock.end_datetime}:00`,
          reason_ar: newBlock.reason_ar,
        }),
      });
      onToast("success", t("تم حظر الوقت المطلوب", "Time window blocked"));
      loadAllProviderData();
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  const handleDeleteBlock = async (id: number) => {
    await apiRequest(`/provider/blocked-periods/${id}${pidQuery ? `?${pidQuery}` : ""}`, {
      method: "DELETE",
    });
    onToast("info", t("تمت إزالة فترة الإغلاق", "Block removed"));
    loadAllProviderData();
  };

  const handleSaveSettings = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!settingsData) return;
    try {
      await apiRequest(`/provider/settings${pidQuery ? `?${pidQuery}` : ""}`, {
        method: "PATCH",
        body: JSON.stringify(settingsData),
      });
      onToast("success", t("تم حفظ الإعدادات", "Settings saved"));
      loadAllProviderData();
    } catch (err) {
      if (err instanceof ApiError) onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
    }
  };

  const demoProviders: { key: DemoAccount["role_key"]; ar: string; en: string }[] = [
    { key: "clinic_owner", ar: "عيادات الشفاء - خلدا", en: "Al-Shifa Clinics" },
    { key: "lab_manager", ar: "مختبرات الدقة - الشميساني", en: "Al-Deqqa Labs" },
    { key: "barber_owner", ar: "صالون النخبة - الزرقاء", en: "Elite Barbershop" },
  ];

  return (
    <div className="space-y-6">
      {/* Quick Demo Provider Switcher + Header */}
      <div className="rounded-2xl bg-white border border-slate-200/90 p-5 shadow-sm space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div>
            <h1 className="text-xl font-extrabold text-[#0F172A]">
              {stats ? (lang === "ar" ? stats.provider_name_ar : stats.provider_name_en) : t("لوحة المزوّد", "Provider Portal")}
            </h1>
            <p className="text-xs text-slate-500 mt-0.5">
              {t("إدارة المواعيد اليومية، الحجوزات الحضورية، الخدمات وساعات العمل", "Daily queue, walk-ins, services & schedules")}
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-3">
            {currentUser?.role === "super_admin" && allProviders.length > 0 && (
              <select
                value={selectedProviderId || ""}
                onChange={(e) => setSelectedProviderId(Number(e.target.value))}
                className="px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs font-bold"
              >
                {allProviders.map((p) => (
                  <option key={p.id} value={p.id}>
                    {lang === "ar" ? p.name_ar : p.name_en}
                  </option>
                ))}
              </select>
            )}

            <input
              type="date"
              dir="ltr"
              value={selectedDate}
              onChange={(e) => setSelectedDate(e.target.value)}
              className="px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs font-bold tabular-nums"
            />

            <button
              onClick={() => setWalkInOpen(true)}
              className="inline-flex items-center gap-1.5 px-4 py-2.5 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-xs font-bold shadow-sm transition-colors"
            >
              <Plus className="w-4 h-4" />
              <span>{t("إضافة حجز حضوري", "Add Walk-In")}</span>
            </button>
          </div>
        </div>

        {import.meta.env.DEV && import.meta.env.VITE_ENABLE_DEMO_AUTH === "true" && (
        <div className="pt-3 border-t border-slate-100 flex flex-wrap items-center gap-2 text-xs">
          <span className="font-bold text-slate-500 flex items-center gap-1.5">
            <Building2 className="w-3.5 h-3.5 text-[#1D4ED8]" />
            {t("التبديل بين المراكز التجريبية:", "Switch Demo Provider:")}
          </span>
          {demoProviders.map((dp) => {
            const isCurrent =
              (dp.key === "clinic_owner" && currentUser?.email === "clinic@mawaidi.jo") ||
              (dp.key === "lab_manager" && currentUser?.email === "lab@mawaidi.jo") ||
              (dp.key === "barber_owner" && currentUser?.email === "barber@mawaidi.jo");
            return (
              <button
                key={dp.key}
                type="button"
                onClick={() => onDemoSwitch(dp.key)}
                className={`px-3 py-1.5 rounded-xl font-bold border transition-all ${
                  isCurrent
                    ? "bg-[#0F172A] text-white border-[#0F172A]"
                    : "bg-[#F8FAFC] text-slate-700 border-slate-200 hover:border-blue-300"
                }`}
              >
                {lang === "ar" ? dp.ar : dp.en}
              </button>
            );
          })}
        </div>
        )}
      </div>

      {/* KPI Strip */}
      {stats && (
        <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-6 gap-3">
          {[
            { label: t("مواعيد اليوم", "Today Total"), val: stats.today_total, cls: "text-[#0F172A]" },
            { label: t("مؤكد", "Confirmed"), val: stats.today_confirmed, cls: "text-emerald-700" },
            { label: t("بانتظار التأكيد", "Pending"), val: stats.today_pending, cls: "text-amber-700" },
            { label: t("جاري الآن", "Active Now"), val: stats.today_checked_in + stats.today_in_progress, cls: "text-[#1D4ED8]" },
            { label: t("نسبة الإشغال", "Utilization"), val: `${stats.utilization_percent}%`, cls: "text-[#1D4ED8]" },
            { label: t("الإيراد التقديري", "Est. Revenue"), val: formatJod(stats.estimated_revenue_jod, lang), cls: "text-[#0F172A]" },
          ].map((kpi) => (
            <div
              key={kpi.label}
              className="rounded-2xl bg-white border border-slate-200/90 p-4 shadow-sm"
            >
              <div className="text-xs font-bold text-slate-500">{kpi.label}</div>
              <div className={`text-xl font-black mt-1 tabular-nums ${kpi.cls}`}>{kpi.val}</div>
            </div>
          ))}
        </div>
      )}

      {/* Tabs */}
      <div className="flex flex-wrap gap-2">
        {(
          [
            ["queue", t("جدول المواعيد", "Appointments"), <Calendar className="w-4 h-4" />],
            ["services", t("الخدمات والأسعار", "Services"), <Briefcase className="w-4 h-4" />],
            ["resources", t("المختصون والغرف", "Resources"), <Users className="w-4 h-4" />],
            ["schedules", t("ساعات الدوام", "Schedules"), <Clock className="w-4 h-4" />],
            ["blocks", t("إغلاق أوقات", "Blocked Time"), <Lock className="w-4 h-4" />],
            ["settings", t("الإعدادات", "Settings"), <Settings className="w-4 h-4" />],
          ] as const
        ).map(([id, label, icon]) => (
          <button
            key={id}
            onClick={() => setActiveTab(id)}
            className={`inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl text-xs font-bold border transition-all ${
              activeTab === id
                ? "bg-[#1D4ED8] text-white border-[#1D4ED8] shadow-sm"
                : "bg-white text-slate-600 border-slate-200 hover:border-blue-300"
            }`}
          >
            {icon}
            <span>{label}</span>
          </button>
        ))}
      </div>

      {loading ? (
        <div className="py-12 flex justify-center">
          <Loader2 className="w-7 h-7 animate-spin text-[#1D4ED8]" />
        </div>
      ) : activeTab === "queue" ? (
        <div className="rounded-2xl bg-white border border-slate-200/90 overflow-hidden shadow-sm">
          {appointments.length === 0 ? (
            <div className="p-10 text-center text-sm text-slate-500">
              {t("لا توجد مواعيد مسجلة لهذا التاريخ", "No appointments scheduled for this date")}
            </div>
          ) : (
            <div className="divide-y divide-slate-100">
              {appointments.map((a) => (
                <div key={a.id} className="p-4 flex flex-wrap items-center justify-between gap-4 hover:bg-[#F8FAFC]">
                  <div className="space-y-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="inline-flex items-center gap-1 text-xs font-extrabold text-[#1D4ED8] tabular-nums">
                        <bdi>{formatTimeShort(a.start_time, lang)}</bdi>
                        <span>–</span>
                        <bdi>{formatTimeShort(a.end_time, lang)}</bdi>
                      </span>
                      <StatusBadge status={a.status} />
                      <span className="text-[11px] px-2 py-0.5 rounded bg-slate-100 text-slate-700 font-bold tabular-nums">
                        {a.booking_reference}
                      </span>
                      {a.source === "walk_in_panel" && (
                        <span className="text-[11px] font-bold px-2 py-0.5 rounded bg-blue-50 text-[#1D4ED8]">
                          {t("حجز حضوري", "Walk-In")}
                        </span>
                      )}
                    </div>
                    <div className="text-sm font-extrabold text-[#0F172A]">
                      {a.customer_name} •{" "}
                      <span dir="ltr" className="text-xs font-semibold text-slate-600 tabular-nums">
                        {a.customer_phone_local}
                      </span>
                    </div>
                    <div className="text-xs text-slate-500">
                      {lang === "ar" ? a.service_name_ar : a.service_name_en} ({lang === "ar" ? a.resource_name_ar : a.resource_name_en})
                    </div>
                  </div>

                  {/* Quick Workflow Status Buttons */}
                  <div className="flex flex-wrap items-center gap-1.5">
                    {a.status === "pending" && (
                      <button
                        onClick={() => handleStatusAction(a.id, "confirm")}
                        className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold"
                      >
                        <Check className="w-3.5 h-3.5" />
                        {t("تأكيد", "Confirm")}
                      </button>
                    )}
                    {(a.status === "confirmed" || a.status === "pending") && (
                      <button
                        onClick={() => handleStatusAction(a.id, "check_in")}
                        className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-xs font-bold"
                      >
                        <UserCheck className="w-3.5 h-3.5" />
                        {t("حضور", "Check In")}
                      </button>
                    )}
                    {["confirmed", "checked_in"].includes(a.status) && (
                      <button
                        onClick={() => handleStatusAction(a.id, "start")}
                        className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-bold"
                      >
                        <Play className="w-3.5 h-3.5" />
                        {t("بدء", "Start")}
                      </button>
                    )}
                    {["confirmed", "checked_in", "in_progress"].includes(a.status) && (
                      <>
                        <button
                          onClick={() => handleStatusAction(a.id, "complete")}
                          className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-[#0F172A] hover:bg-slate-800 text-white text-xs font-bold"
                        >
                          <Flag className="w-3.5 h-3.5" />
                          {t("إكمال", "Complete")}
                        </button>
                        <button
                          onClick={() => handleStatusAction(a.id, "no_show")}
                          className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-slate-100 hover:bg-slate-200 text-slate-700 text-xs font-bold"
                        >
                          <UserX className="w-3.5 h-3.5" />
                          {t("لم يحضر", "No-Show")}
                        </button>
                        <button
                          onClick={() => handleStatusAction(a.id, "cancel")}
                          className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-rose-50 hover:bg-rose-100 text-rose-700 border border-rose-200 text-xs font-bold"
                        >
                          <XCircle className="w-3.5 h-3.5" />
                          {t("إلغاء", "Cancel")}
                        </button>
                      </>
                    )}
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>
      ) : activeTab === "services" ? (
        <div className="grid grid-cols-1 lg:grid-cols-3 gap-5">
          <form onSubmit={handleAddService} className="rounded-2xl bg-white border border-slate-200 p-5 space-y-3 h-fit">
            <h3 className="text-sm font-extrabold text-[#0F172A]">{t("إضافة خدمة جديدة", "Add New Service")}</h3>
            <input
              required
              placeholder={t("اسم الخدمة بالعربية", "Service Name (AR)")}
              value={newSvc.name_ar}
              onChange={(e) => setNewSvc({ ...newSvc, name_ar: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs"
            />
            <input
              required
              dir="ltr"
              placeholder="Service Name (EN)"
              value={newSvc.name_en}
              onChange={(e) => setNewSvc({ ...newSvc, name_en: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs"
            />
            <div className="grid grid-cols-2 gap-2">
              <input
                type="number"
                min={5}
                max={480}
                value={newSvc.duration_minutes}
                onChange={(e) => setNewSvc({ ...newSvc, duration_minutes: Number(e.target.value) })}
                placeholder={t("المدة (دقيقة)", "Duration")}
                className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs tabular-nums"
              />
              <input
                type="number"
                min={0}
                step="0.5"
                value={newSvc.price_jod}
                onChange={(e) => setNewSvc({ ...newSvc, price_jod: Number(e.target.value) })}
                placeholder={t("السعر د.أ", "Price JOD")}
                className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs tabular-nums"
              />
            </div>
            <input
              placeholder={t("تعليمات تحضير (اختياري)", "Prep instructions (optional)")}
              value={newSvc.prep_instructions_ar}
              onChange={(e) => setNewSvc({ ...newSvc, prep_instructions_ar: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs"
            />
            <button type="submit" className="w-full py-2.5 rounded-xl bg-[#1D4ED8] text-white text-xs font-bold">
              {t("إضافة الخدمة", "Create Service")}
            </button>
          </form>

          <div className="lg:col-span-2 space-y-2.5">
            {services.map((s) => (
              <div key={s.id} className="rounded-2xl bg-white border border-slate-200 p-4 flex items-center justify-between gap-3">
                <div>
                  <div className="font-bold text-sm text-[#0F172A]">
                    {lang === "ar" ? s.name_ar : s.name_en}{" "}
                    {!s.is_active && <span className="text-xs text-rose-500">({t("متوقفة", "Inactive")})</span>}
                  </div>
                  <div className="text-xs text-slate-500 tabular-nums">
                    {s.duration_minutes} {t("دقيقة", "min")} • {formatJod(s.price_jod, lang)}
                  </div>
                </div>
                {s.is_active && (
                  <button
                    onClick={() => handleDeleteService(s.id)}
                    className="p-2 rounded-xl text-rose-600 hover:bg-rose-50"
                    title={t("إيقاف الخدمة", "Deactivate")}
                  >
                    <Trash2 className="w-4 h-4" />
                  </button>
                )}
              </div>
            ))}
          </div>
        </div>
      ) : activeTab === "resources" ? (
        <div className="grid grid-cols-1 lg:grid-cols-3 gap-5">
          <form onSubmit={handleAddResource} className="rounded-2xl bg-white border border-slate-200 p-5 space-y-3 h-fit">
            <h3 className="text-sm font-extrabold text-[#0F172A]">{t("إضافة مختص / غرفة / كرسي", "Add Resource / Staff")}</h3>
            <input
              required
              placeholder={t("الاسم بالعربية", "Name (AR)")}
              value={newRes.name_ar}
              onChange={(e) => setNewRes({ ...newRes, name_ar: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs"
            />
            <input
              required
              dir="ltr"
              placeholder="Name (EN)"
              value={newRes.name_en}
              onChange={(e) => setNewRes({ ...newRes, name_en: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs"
            />
            <input
              placeholder={t("المسمى الوظيفي", "Title")}
              value={newRes.title_ar}
              onChange={(e) => setNewRes({ ...newRes, title_ar: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs"
            />
            <div>
              <label className="block text-[11px] font-bold mb-1 text-slate-600">{t("السعة لكل موعد", "Capacity per slot")}</label>
              <input
                type="number"
                min={1}
                max={50}
                value={newRes.capacity_per_slot}
                onChange={(e) => setNewRes({ ...newRes, capacity_per_slot: Number(e.target.value) })}
                className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs tabular-nums"
              />
            </div>
            <button type="submit" className="w-full py-2.5 rounded-xl bg-[#1D4ED8] text-white text-xs font-bold">
              {t("إضافة المختص", "Add Resource")}
            </button>
          </form>

          <div className="lg:col-span-2 grid grid-cols-1 sm:grid-cols-2 gap-3">
            {resources.map((r) => (
              <div key={r.id} className="rounded-2xl bg-white border border-slate-200 p-4 space-y-1">
                <div className="font-bold text-sm text-[#0F172A]">{lang === "ar" ? r.name_ar : r.name_en}</div>
                <div className="text-xs text-slate-500">{r.title_ar}</div>
                <div className="text-[11px] font-bold text-[#1D4ED8] tabular-nums">
                  {t(`سعة الموعد: ${r.capacity_per_slot}`, `Capacity: ${r.capacity_per_slot}`)}
                </div>
              </div>
            ))}
          </div>
        </div>
      ) : activeTab === "schedules" ? (
        <div className="rounded-2xl bg-white border border-slate-200 p-5 space-y-4">
          <div className="flex items-center justify-between">
            <h3 className="text-sm font-extrabold text-[#0F172A]">{t("أيام وساعات الدوام الأسبوعية", "Weekly Working Hours")}</h3>
            <button
              onClick={handleSaveSchedules}
              className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-[#1D4ED8] text-white text-xs font-bold"
            >
              <Save className="w-4 h-4" />
              {t("حفظ الجدول", "Save Schedule")}
            </button>
          </div>
          <div className="space-y-2.5">
            {schedules.map((ws, idx) => (
              <div key={ws.day_of_week} className="p-3 rounded-xl border border-slate-200 flex flex-wrap items-center justify-between gap-3 text-xs">
                <label className="flex items-center gap-2 font-bold min-w-[120px] text-[#0F172A]">
                  <input
                    type="checkbox"
                    checked={ws.is_working_day}
                    onChange={(e) => {
                      const copy = [...schedules];
                      copy[idx] = { ...ws, is_working_day: e.target.checked };
                      setSchedules(copy);
                    }}
                  />
                  <span>{formatJordanDayName(ws.day_of_week, lang)}</span>
                </label>
                {ws.is_working_day ? (
                  <div className="flex flex-wrap items-center gap-2 tabular-nums" dir="ltr">
                    <input
                      type="time"
                      value={ws.start_time.slice(0, 5)}
                      onChange={(e) => {
                        const copy = [...schedules];
                        copy[idx] = { ...ws, start_time: `${e.target.value}:00` };
                        setSchedules(copy);
                      }}
                      className="px-2.5 py-1.5 rounded-lg border border-slate-200 bg-[#F8FAFC]"
                    />
                    <span>→</span>
                    <input
                      type="time"
                      value={ws.end_time.slice(0, 5)}
                      onChange={(e) => {
                        const copy = [...schedules];
                        copy[idx] = { ...ws, end_time: `${e.target.value}:00` };
                        setSchedules(copy);
                      }}
                      className="px-2.5 py-1.5 rounded-lg border border-slate-200 bg-[#F8FAFC]"
                    />
                  </div>
                ) : (
                  <span className="text-slate-400 font-bold">{t("يوم عطلة", "Day Off")}</span>
                )}
              </div>
            ))}
          </div>
        </div>
      ) : activeTab === "blocks" ? (
        <div className="grid grid-cols-1 lg:grid-cols-3 gap-5">
          <form onSubmit={handleAddBlock} className="rounded-2xl bg-white border border-slate-200 p-5 space-y-3 h-fit">
            <h3 className="text-sm font-extrabold text-[#0F172A]">{t("إغلاق وقت طارئ / إجازة", "Block Time Window")}</h3>
            <select
              value={newBlock.resource_id}
              onChange={(e) => setNewBlock({ ...newBlock, resource_id: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs"
            >
              <option value="">{t("كامل المركز", "Entire Provider")}</option>
              {resources.map((r) => (
                <option key={r.id} value={r.id}>
                  {lang === "ar" ? r.name_ar : r.name_en}
                </option>
              ))}
            </select>
            <input
              type="datetime-local"
              dir="ltr"
              value={newBlock.start_datetime}
              onChange={(e) => setNewBlock({ ...newBlock, start_datetime: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs tabular-nums"
            />
            <input
              type="datetime-local"
              dir="ltr"
              value={newBlock.end_datetime}
              onChange={(e) => setNewBlock({ ...newBlock, end_datetime: e.target.value })}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs tabular-nums"
            />
            <input
              required
              value={newBlock.reason_ar}
              onChange={(e) => setNewBlock({ ...newBlock, reason_ar: e.target.value })}
              placeholder={t("سبب الإغلاق", "Reason")}
              className="w-full px-3 py-2 rounded-xl border border-slate-200 bg-[#F8FAFC] text-xs"
            />
            <button type="submit" className="w-full py-2.5 rounded-xl bg-rose-600 text-white text-xs font-bold">
              {t("حظر الفترة الزمنية", "Block Window")}
            </button>
          </form>

          <div className="lg:col-span-2 space-y-2.5">
            {blocks.length === 0 ? (
              <div className="p-8 rounded-2xl bg-white border border-slate-200 text-center text-xs text-slate-500">
                {t("لا توجد فترات إغلاق مسجلة", "No blocked periods")}
              </div>
            ) : (
              blocks.map((b) => (
                <div key={b.id} className="rounded-2xl bg-white border border-slate-200 p-4 flex items-center justify-between gap-3">
                  <div>
                    <div className="font-bold text-sm text-rose-700">{b.reason_ar}</div>
                    <div className="text-xs text-slate-500 tabular-nums" dir="ltr">
                      {b.start_datetime.replace("T", " ").slice(0, 16)} → {b.end_datetime.replace("T", " ").slice(0, 16)}
                    </div>
                    <div className="text-[11px] text-slate-400">
                      {b.resource_name_ar || t("كامل المركز", "All Resources")}
                    </div>
                  </div>
                  <button onClick={() => handleDeleteBlock(b.id)} className="p-2 rounded-xl text-rose-600 hover:bg-rose-50">
                    <Trash2 className="w-4 h-4" />
                  </button>
                </div>
              ))
            )}
          </div>
        </div>
      ) : (
        settingsData && (
          <form onSubmit={handleSaveSettings} className="rounded-2xl bg-white border border-slate-200 p-6 space-y-4 max-w-2xl">
            <h3 className="text-base font-extrabold text-[#0F172A]">{t("إعدادات الحجز والملف", "Booking & Profile Settings")}</h3>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 text-xs">
              <div>
                <label className="block font-bold mb-1 text-slate-700">{t("نمط تأكيد الحجز", "Booking Mode")}</label>
                <select
                  value={settingsData.booking_mode}
                  onChange={(e) => setSettingsData({ ...settingsData, booking_mode: e.target.value })}
                  className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC]"
                >
                  <option value="instant_confirm">{t("تأكيد فوري", "Instant Confirm")}</option>
                  <option value="manual_approval">{t("موافقة يدوية", "Manual Approval")}</option>
                </select>
              </div>
              <div>
                <label className="block font-bold mb-1 text-slate-700">{t("مهلة الإلغاء (ساعات)", "Cancellation Window (hours)")}</label>
                <input
                  type="number"
                  min={0}
                  max={168}
                  value={settingsData.cancellation_window_hours}
                  onChange={(e) =>
                    setSettingsData({ ...settingsData, cancellation_window_hours: Number(e.target.value) })
                  }
                  className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] tabular-nums"
                />
              </div>
              <div>
                <label className="block font-bold mb-1 text-slate-700">{t("الفاصل بين المواعيد (دقائق)", "Buffer Minutes")}</label>
                <input
                  type="number"
                  min={0}
                  max={120}
                  value={settingsData.buffer_minutes_between_slots}
                  onChange={(e) =>
                    setSettingsData({ ...settingsData, buffer_minutes_between_slots: Number(e.target.value) })
                  }
                  className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] tabular-nums"
                />
              </div>
              <div>
                <label className="block font-bold mb-1 text-slate-700">{t("أقصى مدة للحجز المسبق (أيام)", "Max Advance Days")}</label>
                <input
                  type="number"
                  min={1}
                  max={180}
                  value={settingsData.max_advance_booking_days}
                  onChange={(e) =>
                    setSettingsData({ ...settingsData, max_advance_booking_days: Number(e.target.value) })
                  }
                  className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] tabular-nums"
                />
              </div>
            </div>
            <button type="submit" className="px-5 py-2.5 rounded-xl bg-[#1D4ED8] text-white text-xs font-bold">
              {t("حفظ الإعدادات", "Save Settings")}
            </button>
          </form>
        )
      )}

      {effectiveProviderId && (
        <WalkInModal
          open={walkInOpen}
          providerId={effectiveProviderId}
          services={services}
          resources={resources}
          onClose={() => setWalkInOpen(false)}
          onCreated={() => loadAllProviderData()}
          onToast={onToast}
        />
      )}
    </div>
  );
};
