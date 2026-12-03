import React, { useCallback, useEffect, useState } from "react";
import {
  Search,
  Calendar,
  Clock,
  MapPin,
  Download,
  RefreshCw,
  XCircle,
  Star,
  Loader2,
  AlertTriangle,
  X,
} from "lucide-react";
import { apiRequest, ApiError } from "../lib/api";
import { addDaysIso, formatJod, formatTimeShort, getTodayAmmanIso } from "../lib/format";
import { useI18n } from "../lib/i18n";
import type { Appointment, SlotsResponse, User } from "../types/api";
import { StatusBadge } from "../components/StatusBadge";

interface MyAppointmentsPageProps {
  currentUser: User | null;
  initialPhone?: string;
  onToast: (type: "success" | "error" | "info", title: string, desc?: string) => void;
}

export const MyAppointmentsPage: React.FC<MyAppointmentsPageProps> = ({
  currentUser,
  initialPhone,
  onToast,
}) => {
  const { lang, t } = useI18n();
  const [phoneInput, setPhoneInput] = useState(initialPhone || currentUser?.phone_local || "0795551234");
  const [refInput, setRefInput] = useState("");
  const [appointments, setAppointments] = useState<Appointment[]>([]);
  const [loading, setLoading] = useState(false);
  const [tab, setTab] = useState<"upcoming" | "past">("upcoming");

  const [reschedTarget, setReschedTarget] = useState<Appointment | null>(null);
  const [reschedDate, setReschedDate] = useState(getTodayAmmanIso());
  const [reschedSlots, setReschedSlots] = useState<SlotsResponse | null>(null);
  const [reschedTime, setReschedTime] = useState("");
  const [savingAction, setSavingAction] = useState(false);

  const [cancelTarget, setCancelTarget] = useState<Appointment | null>(null);
  const [cancelReason, setCancelReason] = useState("");

  const [reviewTarget, setReviewTarget] = useState<Appointment | null>(null);
  const [reviewRating, setReviewRating] = useState(5);
  const [reviewComment, setReviewComment] = useState("");

  useEffect(() => {
    if (initialPhone) setPhoneInput(initialPhone);
    else if (currentUser?.phone_local) setPhoneInput(currentUser.phone_local);
  }, [initialPhone, currentUser]);

  const loadByPhone = useCallback(
    async (phoneVal: string) => {
      if (!phoneVal.trim() && !currentUser) return;
      setLoading(true);
      try {
        const qs = phoneVal.trim() ? `?phone=${encodeURIComponent(phoneVal.trim())}` : "";
        const data = await apiRequest<Appointment[]>(`/bookings/my-history${qs}`);
        setAppointments(data);
      } catch (err) {
        if (err instanceof ApiError) {
          onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
        }
      } finally {
        setLoading(false);
      }
    },
    [currentUser, lang, onToast]
  );

  useEffect(() => {
    if (phoneInput.trim() && !refInput.trim()) {
      loadByPhone(phoneInput);
    }
  }, [loadByPhone, phoneInput, refInput]);

  const handleLookup = async (e: React.FormEvent) => {
    e.preventDefault();
    if (refInput.trim()) {
      setLoading(true);
      try {
        const params = new URLSearchParams({ reference: refInput.trim() });
        if (phoneInput.trim()) params.set("phone", phoneInput.trim());
        const one = await apiRequest<Appointment>(`/bookings/lookup?${params.toString()}`);
        setAppointments([one]);
      } catch (err) {
        if (err instanceof ApiError) {
          onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
        }
      } finally {
        setLoading(false);
      }
    } else if (phoneInput.trim() || currentUser) {
      await loadByPhone(phoneInput);
    } else {
      onToast(
        "error",
        t("أدخل رقم الهاتف أو رمز الحجز", "Enter phone number or booking reference")
      );
    }
  };

  useEffect(() => {
    if (!reschedTarget || !reschedDate) return;
    const params = new URLSearchParams({
      date: reschedDate,
      service_id: String(reschedTarget.service_id),
      resource_id: String(reschedTarget.resource_id),
    });
    apiRequest<SlotsResponse>(`/public/providers/${reschedTarget.provider_id}/slots?${params.toString()}`)
      .then((res) => {
        setReschedSlots(res);
        setReschedTime(res.slots[0]?.start_time || "");
      })
      .catch(() => setReschedSlots(null));
  }, [reschedTarget, reschedDate]);

  const submitReschedule = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reschedTarget || !reschedTime) return;
    setSavingAction(true);
    try {
      const updated = await apiRequest<Appointment>(`/bookings/${reschedTarget.booking_reference}/reschedule`, {
        method: "PATCH",
        body: JSON.stringify({
          phone: reschedTarget.customer_phone_local || phoneInput,
          appointment_date: reschedDate,
          start_time: reschedTime,
          resource_id: reschedTarget.resource_id,
        }),
      });
      setAppointments((prev) => prev.map((a) => (a.id === updated.id ? updated : a)));
      setReschedTarget(null);
      onToast("success", t("تم تعديل الموعد بنجاح", "Appointment rescheduled!"));
    } catch (err) {
      if (err instanceof ApiError) {
        onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
      }
    } finally {
      setSavingAction(false);
    }
  };

  const submitCancel = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!cancelTarget) return;
    setSavingAction(true);
    try {
      const updated = await apiRequest<Appointment>(`/bookings/${cancelTarget.booking_reference}/cancel`, {
        method: "PATCH",
        body: JSON.stringify({
          phone: cancelTarget.customer_phone_local || phoneInput,
          reason: cancelReason || null,
        }),
      });
      setAppointments((prev) => prev.map((a) => (a.id === updated.id ? updated : a)));
      setCancelTarget(null);
      setCancelReason("");
      onToast("info", t("تم إلغاء الموعد بنجاح", "Appointment cancelled"));
    } catch (err) {
      if (err instanceof ApiError) {
        onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
      }
    } finally {
      setSavingAction(false);
    }
  };

  const submitReview = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reviewTarget) return;
    setSavingAction(true);
    try {
      const updated = await apiRequest<Appointment>(`/bookings/${reviewTarget.booking_reference}/review`, {
        method: "POST",
        body: JSON.stringify({
          phone: reviewTarget.customer_phone_local || phoneInput,
          rating: reviewRating,
          comment: reviewComment || null,
        }),
      });
      setAppointments((prev) => prev.map((a) => (a.id === updated.id ? updated : a)));
      setReviewTarget(null);
      setReviewComment("");
      onToast("success", t("شكراً لتقييمك!", "Thank you for your review!"));
    } catch (err) {
      if (err instanceof ApiError) {
        onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
      }
    } finally {
      setSavingAction(false);
    }
  };

  const activeStatuses = new Set(["pending", "confirmed", "checked_in", "in_progress"]);
  const upcomingList = appointments.filter((a) => activeStatuses.has(a.status));
  const pastList = appointments.filter((a) => !activeStatuses.has(a.status));
  const shownList = tab === "upcoming" ? upcomingList : pastList;

  return (
    <div className="space-y-6">
      {/* Lookup Card */}
      <section className="rounded-2xl bg-white border border-slate-200/90 p-5 sm:p-6 shadow-sm">
        <div className="mb-4">
          <h1 className="text-xl font-extrabold text-[#0F172A]">
            {t("مواعيدي", "My Appointments")}
          </h1>
          <p className="text-xs text-slate-500 mt-1">
            {t(
              "ابحث برقم الهاتف الأردني أو رمز الحجز (MWD-...) لعرض مواعيدك وتعديلها أو إلغائها.",
              "Search by Jordanian mobile number or booking reference (MWD-...) to view, reschedule, or cancel."
            )}
          </p>
        </div>

        <form onSubmit={handleLookup} className="grid grid-cols-1 sm:grid-cols-3 gap-3.5">
          <div>
            <label className="block text-[11px] font-bold text-slate-500 mb-1.5">
              {t("رقم الهاتف الأردني", "Jordanian Phone")}
            </label>
            <input
              type="tel"
              dir="ltr"
              value={phoneInput}
              onChange={(e) => setPhoneInput(e.target.value)}
              placeholder="0795551234"
              className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
            />
          </div>
          <div>
            <label className="block text-[11px] font-bold text-slate-500 mb-1.5">
              {t("رمز الحجز (اختياري)", "Booking Reference (Optional)")}
            </label>
            <input
              type="text"
              dir="ltr"
              value={refInput}
              onChange={(e) => setRefInput(e.target.value)}
              placeholder="MWD-2026-..."
              className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
            />
          </div>
          <div className="flex items-end">
            <button
              type="submit"
              disabled={loading}
              className="w-full py-2.5 px-4 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-sm font-bold inline-flex items-center justify-center gap-2 transition-colors"
            >
              {loading ? <Loader2 className="w-4 h-4 animate-spin" /> : <Search className="w-4 h-4" />}
              <span>{t("بحث عن المواعيد", "Find Appointments")}</span>
            </button>
          </div>
        </form>
      </section>

      {/* Tabs */}
      <div className="flex gap-2">
        <button
          onClick={() => setTab("upcoming")}
          className={`px-4 py-2 rounded-xl text-sm font-bold border transition-all tabular-nums ${
            tab === "upcoming"
              ? "bg-[#1D4ED8] text-white border-[#1D4ED8] shadow-sm"
              : "bg-white text-slate-600 border-slate-200 hover:border-blue-300"
          }`}
        >
          {t("المواعيد القادمة", "Upcoming")} ({upcomingList.length})
        </button>
        <button
          onClick={() => setTab("past")}
          className={`px-4 py-2 rounded-xl text-sm font-bold border transition-all tabular-nums ${
            tab === "past"
              ? "bg-[#1D4ED8] text-white border-[#1D4ED8] shadow-sm"
              : "bg-white text-slate-600 border-slate-200 hover:border-blue-300"
          }`}
        >
          {t("السجل السابق والملغاة", "Past & Cancelled")} ({pastList.length})
        </button>
      </div>

      {/* Appointments List */}
      {loading ? (
        <div className="py-12 flex justify-center">
          <Loader2 className="w-7 h-7 animate-spin text-[#1D4ED8]" />
        </div>
      ) : shownList.length === 0 ? (
        <div className="p-10 rounded-2xl bg-white border border-slate-200 text-center text-sm text-slate-500">
          {t("لا توجد مواعيد في هذه القائمة", "No appointments found in this tab")}
        </div>
      ) : (
        <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
          {shownList.map((appt) => (
            <div
              key={appt.id}
              className="rounded-2xl bg-white border border-slate-200/90 p-5 shadow-sm space-y-4"
            >
              <div className="flex flex-wrap items-start justify-between gap-2">
                <div>
                  <span className="text-xs font-extrabold text-[#1D4ED8] tabular-nums" dir="ltr">
                    {appt.booking_reference}
                  </span>
                  <h3 className="text-base font-extrabold text-[#0F172A] mt-0.5">
                    {lang === "ar" ? appt.provider_name_ar : appt.provider_name_en}
                  </h3>
                  <p className="text-xs text-slate-500">
                    {lang === "ar" ? appt.service_name_ar : appt.service_name_en} •{" "}
                    {lang === "ar" ? appt.resource_name_ar : appt.resource_name_en}
                  </p>
                </div>
                <StatusBadge status={appt.status} />
              </div>

              <div className="grid grid-cols-2 gap-2 text-xs bg-[#F8FAFC] p-3.5 rounded-xl border border-slate-100 tabular-nums">
                <div className="flex items-center gap-1.5 text-[#0F172A] font-semibold">
                  <Calendar className="w-3.5 h-3.5 text-[#1D4ED8]" />
                  <span dir="ltr">{appt.appointment_date}</span>
                </div>
                <div className="flex items-center gap-1.5 text-[#0F172A] font-semibold">
                  <Clock className="w-3.5 h-3.5 text-[#1D4ED8]" />
                  <span>{formatTimeShort(appt.start_time, lang)}</span>
                  <span className="text-slate-400">({appt.total_duration_minutes} {t("د", "m")})</span>
                </div>
                <div className="flex items-center gap-1.5 text-slate-600 col-span-2">
                  <MapPin className="w-3.5 h-3.5 text-[#1D4ED8] shrink-0" />
                  <span>
                    {appt.provider_governorate_ar} — {appt.provider_area_ar} • {formatJod(appt.price_jod, lang)}
                  </span>
                </div>
              </div>

              {appt.prep_instructions_ar && (
                <div className="p-2.5 rounded-xl bg-amber-50 border border-amber-200/80 text-xs font-semibold text-amber-900 flex items-center gap-2">
                  <AlertTriangle className="w-4 h-4 shrink-0 text-amber-600" />
                  <span>{appt.prep_instructions_ar}</span>
                </div>
              )}

              {appt.review && (
                <div className="p-3 rounded-xl bg-emerald-50/70 border border-emerald-200 text-xs">
                  <div className="font-bold text-amber-500 mb-0.5">{"★".repeat(appt.review.rating)}</div>
                  {appt.review.comment && <p className="text-slate-700">{appt.review.comment}</p>}
                </div>
              )}

              <div className="flex flex-wrap items-center gap-2 pt-2 border-t border-slate-100">
                <a
                  href={`/api/v1/bookings/${appt.booking_reference}/calendar.ics`}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl border border-slate-200 bg-white hover:bg-[#F8FAFC] text-xs font-bold text-[#0F172A]"
                >
                  <Download className="w-3.5 h-3.5 text-[#1D4ED8]" />
                  <span>{t("إضافة للتقويم", "Calendar")}</span>
                </a>

                {appt.can_reschedule && (
                  <button
                    onClick={() => {
                      setReschedTarget(appt);
                      setReschedDate(addDaysIso(getTodayAmmanIso(), 1));
                    }}
                    className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-blue-50 hover:bg-blue-100 text-[#1D4ED8] border border-blue-200 text-xs font-bold"
                  >
                    <RefreshCw className="w-3.5 h-3.5" />
                    <span>{t("تعديل الموعد", "Reschedule")}</span>
                  </button>
                )}

                {appt.can_cancel && (
                  <button
                    onClick={() => setCancelTarget(appt)}
                    className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-rose-50 hover:bg-rose-100 text-rose-700 border border-rose-200 text-xs font-bold"
                  >
                    <XCircle className="w-3.5 h-3.5" />
                    <span>{t("إلغاء الموعد", "Cancel")}</span>
                  </button>
                )}

                {appt.can_review && (
                  <button
                    onClick={() => {
                      setReviewTarget(appt);
                      setReviewRating(5);
                      setReviewComment("");
                    }}
                    className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-amber-50 hover:bg-amber-100 text-amber-800 border border-amber-200 text-xs font-bold"
                  >
                    <Star className="w-3.5 h-3.5" />
                    <span>{t("تقييم الخدمة", "Rate")}</span>
                  </button>
                )}
              </div>
            </div>
          ))}
        </div>
      )}

      {/* Reschedule Modal */}
      {reschedTarget && (
        <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-sm flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl border border-slate-200 shadow-2xl w-full max-w-md p-6 space-y-4">
            <div className="flex items-center justify-between">
              <h3 className="text-base font-extrabold text-[#0F172A]">
                {t("تعديل الموعد", "Reschedule Appointment")}
              </h3>
              <button onClick={() => setReschedTarget(null)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <form onSubmit={submitReschedule} className="space-y-4">
              <div>
                <label className="block text-xs font-bold mb-1 text-slate-700">
                  {t("التاريخ الجديد", "New Date")}
                </label>
                <input
                  type="date"
                  required
                  dir="ltr"
                  min={getTodayAmmanIso()}
                  value={reschedDate}
                  onChange={(e) => setReschedDate(e.target.value)}
                  className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums"
                />
              </div>
              <div>
                <label className="block text-xs font-bold mb-1 text-slate-700">
                  {t("الأوقات المتاحة", "Available Slots")}
                </label>
                {reschedSlots && reschedSlots.slots.length > 0 ? (
                  <select
                    value={reschedTime}
                    onChange={(e) => setReschedTime(e.target.value)}
                    className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums"
                  >
                    {reschedSlots.slots.map((s) => (
                      <option key={s.start_time} value={s.start_time}>
                        {formatTimeShort(s.start_time, lang)}
                      </option>
                    ))}
                  </select>
                ) : (
                  <p className="text-xs text-rose-600">{t("لا توجد أوقات متاحة في هذا اليوم", "No slots on this date")}</p>
                )}
              </div>
              <div className="flex justify-end gap-2">
                <button
                  type="button"
                  onClick={() => setReschedTarget(null)}
                  className="px-4 py-2 rounded-xl border border-slate-200 text-xs font-bold"
                >
                  {t("إغاء", "Close")}
                </button>
                <button
                  type="submit"
                  disabled={savingAction || !reschedTime}
                  className="px-5 py-2 rounded-xl bg-[#1D4ED8] text-white text-xs font-bold disabled:opacity-50"
                >
                  {t("حفظ التعديل", "Save Changes")}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Cancel Modal */}
      {cancelTarget && (
        <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-sm flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl border border-slate-200 shadow-2xl w-full max-w-md p-6 space-y-4">
            <div className="flex items-center justify-between">
              <h3 className="text-base font-extrabold text-rose-700">
                {t("تأكيد إلغاء الموعد", "Cancel Appointment")}
              </h3>
              <button onClick={() => setCancelTarget(null)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <p className="text-xs text-slate-500">
              {t(
                `مهلة الإلغاء المسموحة قبل الموعد: ${cancelTarget.cancellation_window_hours} ساعات.`,
                `Cancellation window: ${cancelTarget.cancellation_window_hours} hours before appointment.`
              )}
            </p>
            <form onSubmit={submitCancel} className="space-y-4">
              <input
                type="text"
                value={cancelReason}
                onChange={(e) => setCancelReason(e.target.value)}
                placeholder={t("سبب الإلغاء (اختياري)", "Reason (optional)")}
                className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm"
              />
              <div className="flex justify-end gap-2">
                <button
                  type="button"
                  onClick={() => setCancelTarget(null)}
                  className="px-4 py-2 rounded-xl border border-slate-200 text-xs font-bold"
                >
                  {t("تراجع", "Keep Booking")}
                </button>
                <button
                  type="submit"
                  disabled={savingAction}
                  className="px-5 py-2 rounded-xl bg-rose-600 text-white text-xs font-bold"
                >
                  {t("تأكيد الإلغاء", "Confirm Cancellation")}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Review Modal */}
      {reviewTarget && (
        <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-sm flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl border border-slate-200 shadow-2xl w-full max-w-md p-6 space-y-4">
            <div className="flex items-center justify-between">
              <h3 className="text-base font-extrabold text-[#0F172A]">{t("تقييم الخدمة", "Rate Your Visit")}</h3>
              <button onClick={() => setReviewTarget(null)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <form onSubmit={submitReview} className="space-y-4">
              <div className="flex items-center justify-center gap-2 py-2">
                {[1, 2, 3, 4, 5].map((star) => (
                  <button
                    key={star}
                    type="button"
                    onClick={() => setReviewRating(star)}
                    className={`text-3xl transition-transform hover:scale-110 ${
                      star <= reviewRating ? "text-amber-400" : "text-slate-300"
                    }`}
                  >
                    ★
                  </button>
                ))}
              </div>
              <textarea
                rows={3}
                value={reviewComment}
                onChange={(e) => setReviewComment(e.target.value)}
                placeholder={t("شاركنا تجربتك مع المركز...", "Share your experience...")}
                className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm"
              />
              <div className="flex justify-end gap-2">
                <button
                  type="button"
                  onClick={() => setReviewTarget(null)}
                  className="px-4 py-2 rounded-xl border border-slate-200 text-xs font-bold"
                >
                  {t("إلغاء", "Cancel")}
                </button>
                <button
                  type="submit"
                  disabled={savingAction}
                  className="px-5 py-2 rounded-xl bg-[#1D4ED8] text-white text-xs font-bold"
                >
                  {t("إرسال التقييم", "Submit Review")}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
};
