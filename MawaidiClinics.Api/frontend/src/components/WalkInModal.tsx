import React, { useEffect, useState } from "react";
import { X, Loader2, UserPlus } from "lucide-react";
import { apiRequest, ApiError } from "../lib/api";
import { formatTimeShort, getTodayAmmanIso } from "../lib/format";
import { useI18n } from "../lib/i18n";
import type { Appointment, Resource, Service, SlotsResponse } from "../types/api";

interface WalkInModalProps {
  open: boolean;
  providerId: number;
  services: Service[];
  resources: Resource[];
  onClose: () => void;
  onCreated: (appt: Appointment) => void;
  onToast: (type: "success" | "error" | "info", title: string, desc?: string) => void;
}

export const WalkInModal: React.FC<WalkInModalProps> = ({
  open,
  providerId,
  services,
  resources,
  onClose,
  onCreated,
  onToast,
}) => {
  const { lang, t } = useI18n();
  const [serviceId, setServiceId] = useState<number>(services[0]?.id || 0);
  const [resourceId, setResourceId] = useState<number | "">(resources[0]?.id || "");
  const [date, setDate] = useState<string>(getTodayAmmanIso());
  const [startTime, setStartTime] = useState<string>("10:00:00");
  const [slots, setSlots] = useState<SlotsResponse | null>(null);
  const [customerName, setCustomerName] = useState("");
  const [customerPhone, setCustomerPhone] = useState("");
  const [notes, setNotes] = useState("");
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    if (!open) return;
    if (services.length > 0 && !services.some((s) => s.id === serviceId)) {
      setServiceId(services[0].id);
    }
    if (resourceId && !resources.some((r) => r.id === Number(resourceId))) {
      setResourceId("");
    }
  }, [open, services, resources, serviceId, resourceId]);

  useEffect(() => {
    if (!open || !serviceId || !date) return;
    const params = new URLSearchParams({ date, service_id: String(serviceId) });
    if (resourceId) params.set("resource_id", String(resourceId));
    apiRequest<SlotsResponse>(`/public/providers/${providerId}/slots?${params.toString()}`)
      .then((res) => {
        setSlots(res);
        if (res.slots.length > 0) {
          setStartTime(res.slots[0].start_time);
        }
      })
      .catch(() => setSlots(null));
  }, [open, providerId, serviceId, resourceId, date]);

  if (!open) return null;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    try {
      const appt = await apiRequest<Appointment>(`/provider/appointments/walk-in?provider_id=${providerId}`, {
        method: "POST",
        body: JSON.stringify({
          service_id: serviceId,
          resource_id: resourceId ? Number(resourceId) : null,
          appointment_date: date,
          start_time: startTime,
          customer_name: customerName,
          customer_phone: customerPhone,
          customer_notes: notes || null,
        }),
      });
      onToast("success", t("تمت إضافة الحجز الحضوري", "Walk-in appointment added"), appt.booking_reference);
      setCustomerName("");
      setCustomerPhone("");
      setNotes("");
      onCreated(appt);
      onClose();
    } catch (err) {
      if (err instanceof ApiError) {
        onToast("error", lang === "ar" ? err.messageAr : err.messageEn);
      } else {
        onToast("error", t("فشل إضافة الحجز", "Failed to add walk-in"));
      }
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-sm flex items-center justify-center p-4">
      <div className="bg-white rounded-2xl border border-slate-200 shadow-2xl w-full max-w-lg overflow-hidden">
        <div className="flex items-center justify-between px-6 py-4 border-b border-slate-100">
          <h3 className="text-lg font-extrabold text-[#0F172A] flex items-center gap-2">
            <UserPlus className="w-5 h-5 text-[#1D4ED8]" />
            {t("إضافة حجز حضوري", "Add Walk-In Appointment")}
          </h3>
          <button onClick={onClose} className="p-1.5 rounded-lg text-slate-400 hover:text-slate-700 hover:bg-slate-100">
            <X className="w-5 h-5" />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="p-6 space-y-4">
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1 text-slate-700">
                {t("الخدمة", "Service")}
              </label>
              <select
                value={serviceId}
                onChange={(e) => setServiceId(Number(e.target.value))}
                className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm"
              >
                {services.filter((s) => s.is_active).map((s) => (
                  <option key={s.id} value={s.id}>
                    {lang === "ar" ? s.name_ar : s.name_en} ({s.duration_minutes} {t("د", "m")})
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-xs font-bold mb-1 text-slate-700">
                {t("المختص / الغرفة", "Resource")}
              </label>
              <select
                value={resourceId}
                onChange={(e) => setResourceId(e.target.value ? Number(e.target.value) : "")}
                className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm"
              >
                <option value="">{t("أي مختص متاح", "Any Available")}</option>
                {resources.filter((r) => r.is_active).map((r) => (
                  <option key={r.id} value={r.id}>
                    {lang === "ar" ? r.name_ar : r.name_en}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1 text-slate-700">
                {t("التاريخ", "Date")}
              </label>
              <input
                type="date"
                required
                dir="ltr"
                value={date}
                onChange={(e) => setDate(e.target.value)}
                className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums"
              />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1 text-slate-700">
                {t("الوقت المتاح", "Available Slot")}
              </label>
              {slots && slots.slots.length > 0 ? (
                <select
                  value={startTime}
                  onChange={(e) => setStartTime(e.target.value)}
                  className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums"
                >
                  {slots.slots.map((sl) => (
                    <option key={sl.start_time} value={sl.start_time}>
                      {formatTimeShort(sl.start_time, lang)}
                    </option>
                  ))}
                </select>
              ) : (
                <input
                  type="time"
                  required
                  dir="ltr"
                  value={startTime.slice(0, 5)}
                  onChange={(e) => setStartTime(`${e.target.value}:00`)}
                  className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums"
                />
              )}
            </div>
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-bold mb-1 text-slate-700">
                {t("اسم المراجع / العميل", "Customer Name")}
              </label>
              <input
                type="text"
                required
                value={customerName}
                onChange={(e) => setCustomerName(e.target.value)}
                className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm"
              />
            </div>
            <div>
              <label className="block text-xs font-bold mb-1 text-slate-700">
                {t("رقم الهاتف الأردني", "Jordanian Phone")}
              </label>
              <input
                type="tel"
                required
                dir="ltr"
                value={customerPhone}
                onChange={(e) => setCustomerPhone(e.target.value)}
                placeholder="079XXXXXXX"
                className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums"
              />
            </div>
          </div>

          <div>
            <label className="block text-xs font-bold mb-1 text-slate-700">
              {t("ملاحظات", "Notes")}
            </label>
            <input
              type="text"
              value={notes}
              onChange={(e) => setNotes(e.target.value)}
              className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm"
            />
          </div>

          <div className="flex justify-end gap-2 pt-2">
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2.5 rounded-xl border border-slate-200 text-xs font-bold text-slate-600"
            >
              {t("إلغاء", "Cancel")}
            </button>
            <button
              type="submit"
              disabled={saving}
              className="inline-flex items-center gap-2 px-5 py-2.5 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-xs font-bold disabled:opacity-50"
            >
              {saving && <Loader2 className="w-4 h-4 animate-spin" />}
              <span>{t("حفظ الحجز", "Save Appointment")}</span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};
