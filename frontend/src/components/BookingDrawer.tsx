import React, { useEffect, useMemo, useState } from "react";
import {
  X,
  CheckCircle2,
  Calendar,
  Clock,
  AlertTriangle,
  Loader2,
  Download,
  Share2,
  ArrowRight,
  ArrowLeft,
  RefreshCw,
  XCircle,
} from "lucide-react";
import { apiRequest, ApiError } from "../lib/api";
import {
  addDaysIso,
  buildWhatsappShareUrl,
  formatJod,
  formatJordanDayName,
  formatTimeShort,
  getTodayAmmanIso,
} from "../lib/format";
import { useI18n } from "../lib/i18n";
import type {
  Appointment,
  ProviderDetail,
  SlotsResponse,
  TimeSlot,
  User,
} from "../types/api";
import { QrCodeSvg } from "./QrCodeSvg";
import { StatusBadge } from "./StatusBadge";

interface BookingDrawerProps {
  providerId: number | null;
  initialServiceId?: number;
  currentUser: User | null;
  onClose: () => void;
  onBooked: (appt: Appointment) => void;
  onGoToMyAppointments: (phone?: string) => void;
  onToast: (type: "success" | "error" | "info", title: string, desc?: string) => void;
}

export const BookingDrawer: React.FC<BookingDrawerProps> = ({
  providerId,
  initialServiceId,
  currentUser,
  onClose,
  onBooked,
  onGoToMyAppointments,
  onToast,
}) => {
  const { lang, t, isRtl } = useI18n();
  const [step, setStep] = useState<1 | 2 | 3 | 4>(1);
  const [provider, setProvider] = useState<ProviderDetail | null>(null);
  const [loadingProvider, setLoadingProvider] = useState(false);

  const [selectedServiceId, setSelectedServiceId] = useState<number | null>(null);
  const [selectedResourceId, setSelectedResourceId] = useState<number | null>(null);

  const todayIso = useMemo(() => getTodayAmmanIso(), []);
  const dateOptions = useMemo(
    () => Array.from({ length: 14 }, (_, idx) => addDaysIso(todayIso, idx)),
    [todayIso]
  );
  const [selectedDate, setSelectedDate] = useState<string>(todayIso);
  const [slotsData, setSlotsData] = useState<SlotsResponse | null>(null);
  const [loadingSlots, setLoadingSlots] = useState(false);
  const [selectedSlot, setSelectedSlot] = useState<TimeSlot | null>(null);

  const [customerName, setCustomerName] = useState("");
  const [customerPhone, setCustomerPhone] = useState("");
  const [customerNotes, setCustomerNotes] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [conflictSuggestions, setConflictSuggestions] = useState<
    { date: string; start_time: string; end_time: string }[]
  >([]);
  const [bookedTicket, setBookedTicket] = useState<Appointment | null>(null);

  // Quick Reschedule / Cancel inside confirmation view
  const [reschedMode, setReschedMode] = useState(false);
  const [cancelConfirmOpen, setCancelConfirmOpen] = useState(false);
  const [actionBusy, setActionBusy] = useState(false);

  useEffect(() => {
    if (!providerId) {
      setProvider(null);
      return;
    }
    setStep(1);
    setBookedTicket(null);
    setReschedMode(false);
    setCancelConfirmOpen(false);
    setSelectedSlot(null);
    setConflictSuggestions([]);
    setCustomerName(currentUser?.full_name || "");
    setCustomerPhone(currentUser?.phone_local || "");
    setCustomerNotes("");
    setSelectedDate(todayIso);
    setLoadingProvider(true);

    apiRequest<ProviderDetail>(`/public/providers/${providerId}`)
      .then((res) => {
        setProvider(res);
        const firstSvc =
          res.services.find((s) => s.id === initialServiceId) || res.services[0] || null;
        setSelectedServiceId(firstSvc ? firstSvc.id : null);
        setSelectedResourceId(null);
        if (res.next_available?.date) {
          setSelectedDate(res.next_available.date);
        }
      })
      .catch(() => setProvider(null))
      .finally(() => setLoadingProvider(false));
  }, [providerId, initialServiceId, currentUser, todayIso]);

  useEffect(() => {
    if (!providerId || !selectedServiceId || !selectedDate) return;
    setLoadingSlots(true);
    setSelectedSlot(null);
    const params = new URLSearchParams({
      date: selectedDate,
      service_id: String(selectedServiceId),
    });
    if (selectedResourceId) {
      params.set("resource_id", String(selectedResourceId));
    }
    apiRequest<SlotsResponse>(`/public/providers/${providerId}/slots?${params.toString()}`)
      .then(setSlotsData)
      .catch(() => setSlotsData(null))
      .finally(() => setLoadingSlots(false));
  }, [providerId, selectedServiceId, selectedResourceId, selectedDate]);

  if (!providerId) return null;

  const selectedService = provider?.services.find((s) => s.id === selectedServiceId) || null;
  const eligibleResources =
    provider?.resources.filter(
      (r) => !selectedServiceId || r.service_ids.length === 0 || r.service_ids.includes(selectedServiceId)
    ) || [];

  const groupedSlots = {
    morning: slotsData?.slots.filter((s) => s.period === "morning") || [],
    afternoon: slotsData?.slots.filter((s) => s.period === "afternoon") || [],
    evening: slotsData?.slots.filter((s) => s.period === "evening") || [],
  };

  const handleConfirmBooking = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!provider || !selectedService || !selectedSlot) return;
    setSubmitting(true);
    setConflictSuggestions([]);
    try {
      if (reschedMode && bookedTicket) {
        const updated = await apiRequest<Appointment>(
          `/bookings/${bookedTicket.booking_reference}/reschedule`,
          {
            method: "PATCH",
            body: JSON.stringify({
              phone: bookedTicket.customer_phone_local,
              appointment_date: selectedDate,
              start_time: selectedSlot.start_time,
              resource_id: selectedResourceId || bookedTicket.resource_id,
            }),
          }
        );
        setBookedTicket(updated);
        setReschedMode(false);
        setStep(4);
        onBooked(updated);
        onToast("success", t("تم تعديل الموعد بنجاح!", "Appointment rescheduled!"));
      } else {
        const appt = await apiRequest<Appointment>("/bookings", {
          method: "POST",
          body: JSON.stringify({
            provider_id: provider.id,
            service_id: selectedService.id,
            resource_id: selectedResourceId,
            appointment_date: selectedDate,
            start_time: selectedSlot.start_time,
            customer_name: customerName,
            customer_phone: customerPhone,
            customer_notes: customerNotes || null,
            source: "web",
          }),
        });
        setBookedTicket(appt);
        setStep(4);
        onBooked(appt);
        onToast(
          "success",
          t("تم حجز موعدك بنجاح!", "Appointment Booked!"),
          `${t("رقم الحجز:", "Ref:")} ${appt.booking_reference}`
        );
      }
    } catch (err) {
      if (err instanceof ApiError) {
        onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
        if (err.status === 409 && Array.isArray(err.details?.suggested_slots)) {
          setConflictSuggestions(err.details.suggested_slots as any);
        }
      } else {
        onToast("error", t("تعذر إتمام العملية", "Failed to process booking"));
      }
    } finally {
      setSubmitting(false);
    }
  };

  const handleConfirmRescheduleSlot = async () => {
    if (!bookedTicket || !selectedSlot) return;
    setActionBusy(true);
    try {
      const updated = await apiRequest<Appointment>(
        `/bookings/${bookedTicket.booking_reference}/reschedule`,
        {
          method: "PATCH",
          body: JSON.stringify({
            phone: bookedTicket.customer_phone_local,
            appointment_date: selectedDate,
            start_time: selectedSlot.start_time,
            resource_id: selectedResourceId || bookedTicket.resource_id,
          }),
        }
      );
      setBookedTicket(updated);
      setReschedMode(false);
      setStep(4);
      onBooked(updated);
      onToast("success", t("تم تعديل موعدك بنجاح!", "Appointment rescheduled!"));
    } catch (err) {
      if (err instanceof ApiError) {
        onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
      }
    } finally {
      setActionBusy(false);
    }
  };

  const handleQuickCancel = async () => {
    if (!bookedTicket) return;
    setActionBusy(true);
    try {
      const updated = await apiRequest<Appointment>(
        `/bookings/${bookedTicket.booking_reference}/cancel`,
        {
          method: "PATCH",
          body: JSON.stringify({
            phone: bookedTicket.customer_phone_local,
            reason: t("إلغاء من تذكرة الحجز", "Cancelled from confirmation card"),
          }),
        }
      );
      setBookedTicket(updated);
      setCancelConfirmOpen(false);
      onToast("info", t("تم إلغاء الموعد بنجاح", "Appointment cancelled"));
    } catch (err) {
      if (err instanceof ApiError) {
        onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
      }
    } finally {
      setActionBusy(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-sm flex justify-end">
      <div className="w-full max-w-2xl bg-white h-full shadow-2xl border-s border-slate-200 flex flex-col">
        {/* Header */}
        <div className="px-6 py-4 border-b border-slate-100 flex items-center justify-between bg-white">
          <div>
            <h3 className="text-lg font-extrabold text-[#0F172A]">
              {provider ? (lang === "ar" ? provider.name_ar : provider.name_en) : t("حجز موعد", "Book Appointment")}
            </h3>
            {step < 4 && (
              <div className="flex items-center gap-2 mt-1 text-xs font-bold text-slate-400">
                <span className={step === 1 ? "text-[#1D4ED8]" : ""}>
                  1. {t("الخدمة والمختص", "Service & Staff")}
                </span>
                <span>•</span>
                <span className={step === 2 ? "text-[#1D4ED8]" : ""}>
                  2. {t("اليوم والوقت", "Date & Time")}
                </span>
                {!reschedMode && (
                  <>
                    <span>•</span>
                    <span className={step === 3 ? "text-[#1D4ED8]" : ""}>
                      3. {t("تأكيد البيانات", "Confirm")}
                    </span>
                  </>
                )}
              </div>
            )}
          </div>
          <button
            onClick={onClose}
            className="p-2 rounded-xl text-slate-400 hover:bg-slate-100 hover:text-slate-700"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        {/* Body */}
        <div className="flex-1 overflow-y-auto p-6 space-y-6 bg-[#F8FAFC]/60">
          {loadingProvider || !provider ? (
            <div className="py-20 flex justify-center">
              <Loader2 className="w-8 h-8 animate-spin text-[#1D4ED8]" />
            </div>
          ) : step === 1 ? (
            <div className="space-y-6">
              <div>
                <h4 className="text-sm font-extrabold mb-3 text-[#0F172A]">
                  {t("اختر الخدمة المطلوبة", "Select Service")}
                </h4>
                <div className="space-y-2.5">
                  {provider.services.map((svc) => {
                    const active = svc.id === selectedServiceId;
                    return (
                      <button
                        key={svc.id}
                        type="button"
                        onClick={() => setSelectedServiceId(svc.id)}
                        className={`w-full text-start p-4 rounded-2xl border bg-white transition-all ${
                          active
                            ? "border-[#1D4ED8] ring-2 ring-blue-500/20 shadow-sm"
                            : "border-slate-200 hover:border-blue-300"
                        }`}
                      >
                        <div className="flex items-start justify-between gap-3">
                          <div>
                            <div className="font-bold text-sm text-[#0F172A]">
                              {lang === "ar" ? svc.name_ar : svc.name_en}
                            </div>
                            {svc.description_ar && (
                              <div className="text-xs text-slate-500 mt-0.5">{svc.description_ar}</div>
                            )}
                          </div>
                          <div className="text-end shrink-0 tabular-nums">
                            <div className="font-extrabold text-sm text-[#1D4ED8]">
                              {formatJod(svc.price_jod, lang)}
                            </div>
                            <div className="text-xs text-slate-500">
                              {svc.duration_minutes} {t("دقيقة", "min")}
                            </div>
                          </div>
                        </div>
                        {svc.prep_instructions_ar && (
                          <div className="mt-2.5 p-2.5 rounded-xl bg-amber-50 border border-amber-200/80 text-xs font-semibold text-amber-900 flex items-center gap-2">
                            <AlertTriangle className="w-4 h-4 shrink-0 text-amber-600" />
                            <span>{svc.prep_instructions_ar}</span>
                          </div>
                        )}
                      </button>
                    );
                  })}
                </div>
              </div>

              <div>
                <h4 className="text-sm font-extrabold mb-3 text-[#0F172A]">
                  {t("اختر المختص أو الغرفة", "Select Specialist / Room")}
                </h4>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                  <button
                    type="button"
                    onClick={() => setSelectedResourceId(null)}
                    className={`p-3.5 rounded-2xl border bg-white text-start transition-all ${
                      selectedResourceId === null
                        ? "border-[#1D4ED8] ring-2 ring-blue-500/20 shadow-sm"
                        : "border-slate-200 hover:border-blue-300"
                    }`}
                  >
                    <div className="font-bold text-sm text-[#0F172A]">
                      {t("أي مختص متاح (أقرب موعد)", "Any Available")}
                    </div>
                    <div className="text-xs text-slate-500 mt-0.5">
                      {t("يعرض جميع الأوقات المتاحة لدى الفريق", "Shows all open team slots")}
                    </div>
                  </button>
                  {eligibleResources.map((res) => {
                    const active = selectedResourceId === res.id;
                    return (
                      <button
                        key={res.id}
                        type="button"
                        onClick={() => setSelectedResourceId(res.id)}
                        className={`p-3.5 rounded-2xl border bg-white text-start transition-all ${
                          active
                            ? "border-[#1D4ED8] ring-2 ring-blue-500/20 shadow-sm"
                            : "border-slate-200 hover:border-blue-300"
                        }`}
                      >
                        <div className="font-bold text-sm text-[#0F172A]">
                          {lang === "ar" ? res.name_ar : res.name_en}
                        </div>
                        <div className="text-xs text-slate-500 mt-0.5">{res.title_ar}</div>
                      </button>
                    );
                  })}
                </div>
              </div>
            </div>
          ) : step === 2 ? (
            <div className="space-y-6">
              <div>
                <h4 className="text-sm font-extrabold mb-3 text-[#0F172A] flex items-center gap-2">
                  <Calendar className="w-4 h-4 text-[#1D4ED8]" />
                  {reschedMode ? t("اختر التاريخ الجديد", "Pick New Date") : t("اختر التاريخ", "Choose Date")}
                </h4>
                <div className="flex gap-2 overflow-x-auto pb-2 scrollbar-thin">
                  {dateOptions.map((dIso, idx) => {
                    const dt = new Date(`${dIso}T12:00:00Z`);
                    const dow = dt.getUTCDay();
                    const active = dIso === selectedDate;
                    return (
                      <button
                        key={dIso}
                        type="button"
                        onClick={() => setSelectedDate(dIso)}
                        className={`min-w-[86px] p-2.5 rounded-2xl border text-center shrink-0 transition-all ${
                          active
                            ? "bg-[#1D4ED8] text-white border-[#1D4ED8] shadow-sm"
                            : "bg-white text-[#0F172A] border-slate-200 hover:border-blue-300"
                        }`}
                      >
                        <div className="text-[11px] font-bold opacity-85">
                          {idx === 0
                            ? t("اليوم", "Today")
                            : idx === 1
                            ? t("غداً", "Tomorrow")
                            : formatJordanDayName(dow, lang)}
                        </div>
                        <div className="text-sm font-extrabold mt-0.5 tabular-nums" dir="ltr">
                          {dIso.slice(5)}
                        </div>
                      </button>
                    );
                  })}
                </div>
              </div>

              <div>
                <div className="flex items-center justify-between mb-3">
                  <h4 className="text-sm font-extrabold text-[#0F172A] flex items-center gap-2">
                    <Clock className="w-4 h-4 text-[#1D4ED8]" />
                    {t("الأوقات المتاحة", "Available Times")}
                  </h4>
                  {slotsData && (
                    <span className="text-xs font-semibold text-slate-500 tabular-nums">
                      {lang === "ar" ? slotsData.message_ar : slotsData.message_en}
                    </span>
                  )}
                </div>

                {loadingSlots ? (
                  <div className="py-10 flex justify-center">
                    <Loader2 className="w-6 h-6 animate-spin text-[#1D4ED8]" />
                  </div>
                ) : !slotsData || slotsData.slots.length === 0 ? (
                  <div className="p-6 rounded-2xl bg-white border border-slate-200 text-center text-sm text-slate-600">
                    {slotsData
                      ? lang === "ar"
                        ? slotsData.message_ar
                        : slotsData.message_en
                      : t("لا توجد مواعيد متاحة", "No available slots")}
                  </div>
                ) : (
                  <div className="space-y-5">
                    {(
                      [
                        ["morning", t("الفترة الصباحية", "Morning")],
                        ["afternoon", t("فترة الظهيرة", "Afternoon")],
                        ["evening", t("الفترة المسائية", "Evening")],
                      ] as const
                    ).map(([periodKey, label]) => {
                      const list = groupedSlots[periodKey];
                      if (list.length === 0) return null;
                      return (
                        <div key={periodKey}>
                          <div className="text-xs font-extrabold text-slate-500 mb-2">
                            {label} (<span className="tabular-nums">{list.length}</span>)
                          </div>
                          <div className="grid grid-cols-2 sm:grid-cols-3 gap-2">
                            {list.map((slot) => {
                              const active = selectedSlot?.start_time === slot.start_time;
                              const firstRes = slot.available_resources[0];
                              return (
                                <button
                                  key={slot.start_time}
                                  type="button"
                                  onClick={() => setSelectedSlot(slot)}
                                  className={`p-2.5 rounded-xl border text-center transition-all ${
                                    active
                                      ? "bg-[#1D4ED8] text-white border-[#1D4ED8] shadow-sm"
                                      : "bg-white border-slate-200 hover:border-blue-400 text-[#0F172A]"
                                  }`}
                                >
                                  <div className="text-sm font-extrabold tabular-nums">
                                    {formatTimeShort(slot.start_time, lang)}
                                  </div>
                                  <div
                                    className={`text-[11px] truncate mt-0.5 ${
                                      active ? "text-blue-100" : "text-slate-500"
                                    }`}
                                  >
                                    {slot.available_resources.length > 1
                                      ? t(`${slot.available_resources.length} متاحين`, `${slot.available_resources.length} open`)
                                      : lang === "ar"
                                      ? firstRes?.name_ar
                                      : firstRes?.name_en}
                                  </div>
                                </button>
                              );
                            })}
                          </div>
                        </div>
                      );
                    })}
                  </div>
                )}
              </div>
            </div>
          ) : step === 3 ? (
            <form id="booking-confirm-form" onSubmit={handleConfirmBooking} className="space-y-5">
              <div className="p-4 rounded-2xl bg-white border border-blue-200 space-y-2 text-sm shadow-sm">
                <div className="font-extrabold text-[#0F172A]">
                  {selectedService && (lang === "ar" ? selectedService.name_ar : selectedService.name_en)}
                </div>
                <div className="flex flex-wrap gap-4 text-xs text-slate-600 tabular-nums">
                  <span>
                    {t("التاريخ:", "Date:")} <strong dir="ltr">{selectedDate}</strong>
                  </span>
                  <span>
                    {t("الوقت:", "Time:")}{" "}
                    <strong>{selectedSlot ? formatTimeShort(selectedSlot.start_time, lang) : ""}</strong>
                  </span>
                  <span>
                    {t("المدة:", "Duration:")}{" "}
                    <strong>{selectedService?.duration_minutes} {t("دقيقة", "min")}</strong>
                  </span>
                  <span>
                    {t("التكلفة:", "Fee:")}{" "}
                    <strong className="text-[#1D4ED8]">{formatJod(selectedService?.price_jod, lang)}</strong>
                  </span>
                </div>
                {selectedService?.prep_instructions_ar && (
                  <div className="text-xs font-bold text-amber-800 bg-amber-50 p-2 rounded-lg mt-2">
                    ⚠ {selectedService.prep_instructions_ar}
                  </div>
                )}
              </div>

              {conflictSuggestions.length > 0 && (
                <div className="p-4 rounded-2xl bg-rose-50 border border-rose-200 space-y-2">
                  <div className="text-xs font-bold text-rose-700">
                    {t("الموعد المختار حُجز للتو! اختر وقتاً بديلاً فوراً:", "Slot just taken! Pick an alternative:")}
                  </div>
                  <div className="flex flex-wrap gap-2">
                    {conflictSuggestions.map((sg) => (
                      <button
                        key={`${sg.date}-${sg.start_time}`}
                        type="button"
                        onClick={() => {
                          setSelectedDate(sg.date);
                          setSelectedSlot({
                            start_time: sg.start_time,
                            end_time: sg.end_time,
                            period: "morning",
                            is_peak_hour: false,
                            available_resources: selectedSlot?.available_resources || [],
                          });
                          setConflictSuggestions([]);
                        }}
                        className="px-3 py-1.5 rounded-xl bg-white border border-rose-300 text-xs font-bold text-rose-700 hover:bg-rose-100 tabular-nums"
                      >
                        {sg.date} — {formatTimeShort(sg.start_time, lang)}
                      </button>
                    ))}
                  </div>
                </div>
              )}

              <div className="bg-white p-5 rounded-2xl border border-slate-200 space-y-4">
                <div>
                  <label className="block text-xs font-bold mb-1.5 text-slate-700">
                    {t("الاسم الكامل *", "Full Name *")}
                  </label>
                  <input
                    type="text"
                    required
                    value={customerName}
                    onChange={(e) => setCustomerName(e.target.value)}
                    placeholder={t("أدخل اسمك الكامل", "Enter your full name")}
                    className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
                  />
                </div>

                <div>
                  <label className="block text-xs font-bold mb-1.5 text-slate-700">
                    {t("رقم الهاتف الأردني *", "Jordanian Mobile Number *")}
                  </label>
                  <input
                    type="tel"
                    required
                    dir="ltr"
                    value={customerPhone}
                    onChange={(e) => setCustomerPhone(e.target.value)}
                    placeholder="079XXXXXXX"
                    className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
                  />
                  <p className="text-[11px] text-slate-500 mt-1">
                    {lang === "ar" ? (
                      <>
                        مثال:{" "}
                        <span dir="ltr" className="inline-block tabular-nums">
                          0791234567
                        </span>{" "}
                        أو{" "}
                        <span dir="ltr" className="inline-block tabular-nums">
                          +962791234567
                        </span>
                      </>
                    ) : (
                      "Example: 0791234567 or +962791234567"
                    )}
                  </p>
                </div>

                <div>
                  <label className="block text-xs font-bold mb-1.5 text-slate-700">
                    {t("ملاحظات إضافية (اختياري)", "Notes (Optional)")}
                  </label>
                  <textarea
                    rows={3}
                    value={customerNotes}
                    onChange={(e) => setCustomerNotes(e.target.value)}
                    placeholder={t("أي ملاحظة للطبيب أو المختص...", "Any special notes...")}
                    className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
                  />
                </div>
              </div>
            </form>
          ) : bookedTicket ? (
            /* Step 4: Clean Booking Confirmation Card with Direct Reschedule & Cancel */
            <div className="space-y-5 text-center">
              <div className="inline-flex items-center justify-center w-14 h-14 rounded-full bg-emerald-100 text-emerald-700">
                <CheckCircle2 className="w-8 h-8" />
              </div>
              <div className="space-y-1">
                <h4 className="text-xl font-extrabold text-[#0F172A]">
                  {bookedTicket.status.startsWith("cancelled")
                    ? t("تم إلغاء الموعد", "Appointment Cancelled")
                    : bookedTicket.status === "confirmed"
                    ? t("تم تأكيد حجزك بنجاح!", "Your Booking is Confirmed!")
                    : t("تم استلام طلب حجزك!", "Booking Request Received!")}
                </h4>
                <div className="flex justify-center pt-1">
                  <StatusBadge status={bookedTicket.status} />
                </div>
              </div>

              <div className="p-5 rounded-2xl bg-white border border-slate-200 shadow-sm space-y-4">
                <div className="text-xs font-bold text-slate-500">
                  {t("رمز الحجز المرجعي", "Booking Reference")}
                </div>
                <div className="text-2xl font-black tracking-wider text-[#1D4ED8] tabular-nums" dir="ltr">
                  {bookedTicket.booking_reference}
                </div>
                <div className="flex justify-center">
                  <QrCodeSvg value={bookedTicket.booking_reference} size={112} />
                </div>
                <div className="grid grid-cols-2 gap-3 text-start text-xs pt-3 border-t border-slate-100">
                  <div>
                    <span className="text-slate-500 block">{t("المزوّد:", "Provider:")}</span>
                    <strong className="text-[#0F172A]">
                      {lang === "ar" ? bookedTicket.provider_name_ar : bookedTicket.provider_name_en}
                    </strong>
                  </div>
                  <div>
                    <span className="text-slate-500 block">{t("الخدمة:", "Service:")}</span>
                    <strong className="text-[#0F172A]">
                      {lang === "ar" ? bookedTicket.service_name_ar : bookedTicket.service_name_en}
                    </strong>
                  </div>
                  <div>
                    <span className="text-slate-500 block">{t("المختص:", "Specialist:")}</span>
                    <strong className="text-[#0F172A]">
                      {lang === "ar" ? bookedTicket.resource_name_ar : bookedTicket.resource_name_en}
                    </strong>
                  </div>
                  <div>
                    <span className="text-slate-500 block">{t("الموعد:", "Date & Time:")}</span>
                    <strong className="text-[#0F172A] tabular-nums" dir="ltr">
                      {bookedTicket.appointment_date} • {formatTimeShort(bookedTicket.start_time, lang)}
                    </strong>
                  </div>
                </div>
              </div>

              {/* Calendar & WhatsApp */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <a
                  href={`/api/v1/bookings/${bookedTicket.booking_reference}/calendar.ics`}
                  className="inline-flex items-center justify-center gap-2 px-4 py-3 rounded-xl border border-slate-200 bg-white hover:bg-slate-50 text-xs font-bold text-[#0F172A]"
                >
                  <Download className="w-4 h-4 text-[#1D4ED8]" />
                  <span>{t("إضافة إلى التقويم", "Add to Calendar")}</span>
                </a>
                <a
                  href={buildWhatsappShareUrl(
                    `تأكيد موعد عبر مواعيدي الأردن\nرمز الحجز: ${bookedTicket.booking_reference}\n${bookedTicket.provider_name_ar}\nالتاريخ: ${bookedTicket.appointment_date} الساعة ${bookedTicket.start_time}`
                  )}
                  target="_blank"
                  rel="noreferrer"
                  className="inline-flex items-center justify-center gap-2 px-4 py-3 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold"
                >
                  <Share2 className="w-4 h-4" />
                  <span>{t("مشاركة عبر واتساب", "Share via WhatsApp")}</span>
                </a>
              </div>

              {/* Direct Cancel / Reschedule Quick Actions on Confirmation Card */}
              {(bookedTicket.can_reschedule || bookedTicket.can_cancel) && (
                <div className="p-4 rounded-2xl bg-white border border-slate-200 space-y-3">
                  <div className="text-xs font-bold text-slate-600">
                    {t("هل تحتاج إلى تغيير موعدك؟", "Need to change your appointment?")}
                  </div>
                  <div className="grid grid-cols-2 gap-2.5">
                    {bookedTicket.can_reschedule && (
                      <button
                        type="button"
                        onClick={() => {
                          setReschedMode(true);
                          setStep(2);
                        }}
                        className="inline-flex items-center justify-center gap-1.5 py-2.5 px-3 rounded-xl bg-blue-50 hover:bg-blue-100 text-[#1D4ED8] text-xs font-bold border border-blue-200"
                      >
                        <RefreshCw className="w-3.5 h-3.5" />
                        <span>{t("تعديل الموعد", "Reschedule")}</span>
                      </button>
                    )}
                    {bookedTicket.can_cancel && (
                      <button
                        type="button"
                        onClick={() => setCancelConfirmOpen((v) => !v)}
                        className="inline-flex items-center justify-center gap-1.5 py-2.5 px-3 rounded-xl bg-rose-50 hover:bg-rose-100 text-rose-700 text-xs font-bold border border-rose-200"
                      >
                        <XCircle className="w-3.5 h-3.5" />
                        <span>{t("إلغاء الموعد", "Cancel Booking")}</span>
                      </button>
                    )}
                  </div>

                  {cancelConfirmOpen && (
                    <div className="pt-2 border-t border-slate-100 flex items-center justify-between gap-2 text-xs">
                      <span className="text-rose-700 font-bold">
                        {t("تأكيد إلغاء هذا الحجز؟", "Confirm cancelling this booking?")}
                      </span>
                      <div className="flex gap-2">
                        <button
                          type="button"
                          onClick={() => setCancelConfirmOpen(false)}
                          className="px-3 py-1.5 rounded-lg border border-slate-200 font-bold"
                        >
                          {t("تراجع", "No")}
                        </button>
                        <button
                          type="button"
                          disabled={actionBusy}
                          onClick={handleQuickCancel}
                          className="px-3 py-1.5 rounded-lg bg-rose-600 text-white font-bold"
                        >
                          {t("نعم، إلغاء", "Yes, Cancel")}
                        </button>
                      </div>
                    </div>
                  )}
                </div>
              )}

              <button
                type="button"
                onClick={() => {
                  onClose();
                  onGoToMyAppointments(bookedTicket.customer_phone_local);
                }}
                className="w-full py-3 rounded-xl bg-[#0F172A] hover:bg-[#1D4ED8] text-white text-sm font-bold transition-colors"
              >
                {t("عرض جميع مواعيدي", "View in My Appointments")}
              </button>
            </div>
          ) : null}
        </div>

        {/* Footer */}
        {step < 4 && !loadingProvider && provider && (
          <div className="px-6 py-4 border-t border-slate-100 flex items-center justify-between gap-3 bg-white">
            {step > 1 ? (
              <button
                type="button"
                onClick={() => {
                  if (reschedMode && step === 2) {
                    setReschedMode(false);
                    setStep(4);
                  } else {
                    setStep((s) => (s === 3 ? 2 : 1));
                  }
                }}
                className="inline-flex items-center gap-1.5 px-4 py-2.5 rounded-xl border border-slate-200 bg-white hover:bg-slate-50 text-xs font-bold text-[#0F172A]"
              >
                {isRtl ? <ArrowRight className="w-4 h-4" /> : <ArrowLeft className="w-4 h-4" />}
                <span>{t("السابق", "Back")}</span>
              </button>
            ) : (
              <div />
            )}

            {step === 1 && (
              <button
                type="button"
                disabled={!selectedServiceId}
                onClick={() => setStep(2)}
                className="px-6 py-2.5 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-sm font-bold disabled:opacity-50 transition-colors"
              >
                {t("التالي: اختيار الوقت", "Next: Pick Time")}
              </button>
            )}
            {step === 2 && reschedMode && (
              <button
                type="button"
                disabled={!selectedSlot || actionBusy}
                onClick={handleConfirmRescheduleSlot}
                className="inline-flex items-center gap-2 px-6 py-2.5 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-sm font-bold disabled:opacity-50"
              >
                {actionBusy && <Loader2 className="w-4 h-4 animate-spin" />}
                <span>{t("حفظ الموعد الجديد", "Save New Time")}</span>
              </button>
            )}
            {step === 2 && !reschedMode && (
              <button
                type="button"
                disabled={!selectedSlot}
                onClick={() => setStep(3)}
                className="px-6 py-2.5 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-sm font-bold disabled:opacity-50 transition-colors"
              >
                {t("التالي: بيانات الحجز", "Next: Your Details")}
              </button>
            )}
            {step === 3 && (
              <button
                type="submit"
                form="booking-confirm-form"
                disabled={submitting}
                className="inline-flex items-center gap-2 px-6 py-2.5 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-sm font-bold disabled:opacity-50 transition-colors"
              >
                {submitting && <Loader2 className="w-4 h-4 animate-spin" />}
                <span>{t("تأكيد الحجز", "Confirm Booking")}</span>
              </button>
            )}
          </div>
        )}
      </div>
    </div>
  );
};
