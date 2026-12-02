import React, { useEffect, useState } from "react";
import {
  X,
  MapPin,
  Phone,
  Star,
  Clock,
  Calendar,
  AlertCircle,
  Loader2,
  Users,
} from "lucide-react";
import { apiRequest } from "../lib/api";
import { formatJod, formatJordanDayName, formatTimeShort } from "../lib/format";
import { useI18n } from "../lib/i18n";
import type { ProviderDetail } from "../types/api";

interface ProviderDetailModalProps {
  providerId: number | null;
  onClose: () => void;
  onStartBooking: (providerId: number, serviceId?: number) => void;
}

export const ProviderDetailModal: React.FC<ProviderDetailModalProps> = ({
  providerId,
  onClose,
  onStartBooking,
}) => {
  const { lang, t } = useI18n();
  const [detail, setDetail] = useState<ProviderDetail | null>(null);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    if (!providerId) {
      setDetail(null);
      return;
    }
    setLoading(true);
    apiRequest<ProviderDetail>(`/public/providers/${providerId}`)
      .then(setDetail)
      .catch(() => setDetail(null))
      .finally(() => setLoading(false));
  }, [providerId]);

  if (!providerId) return null;

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-sm flex items-center justify-center p-4">
      <div className="bg-white rounded-2xl border border-slate-200 shadow-2xl w-full max-w-3xl max-h-[88vh] flex flex-col overflow-hidden">
        <div className="flex items-center justify-between px-6 py-4 border-b border-slate-100">
          <h3 className="text-lg font-extrabold text-[#0F172A]">
            {detail ? (lang === "ar" ? detail.name_ar : detail.name_en) : t("ملف المزوّد", "Provider Profile")}
          </h3>
          <button onClick={onClose} className="p-1.5 rounded-lg text-slate-400 hover:text-slate-700 hover:bg-slate-100">
            <X className="w-5 h-5" />
          </button>
        </div>

        <div className="p-6 overflow-y-auto space-y-6">
          {loading || !detail ? (
            <div className="py-12 flex justify-center">
              <Loader2 className="w-7 h-7 animate-spin text-[#1D4ED8]" />
            </div>
          ) : (
            <>
              {/* Header Info */}
              <div className="rounded-2xl bg-[#F8FAFC] p-5 border border-slate-200/80 space-y-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="px-3 py-1 rounded-full text-xs font-bold bg-blue-50 text-[#1D4ED8] border border-blue-200/70">
                    {lang === "ar" ? detail.category_name_ar : detail.category_name_en}
                  </span>
                  <div className="flex items-center gap-1.5 text-sm font-bold text-amber-600 tabular-nums">
                    <Star className="w-4 h-4 fill-amber-400 text-amber-400" />
                    <span>{detail.rating_avg.toFixed(1)}</span>
                    <span className="text-xs text-slate-500">({detail.rating_count})</span>
                  </div>
                </div>
                <p className="text-sm text-slate-700 leading-relaxed">{detail.bio_ar}</p>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2 text-xs text-slate-600 pt-2">
                  <div className="flex items-center gap-2">
                    <MapPin className="w-4 h-4 text-[#1D4ED8] shrink-0" />
                    <span>
                      {lang === "ar"
                        ? `${detail.governorate_name_ar} — ${detail.area_name_ar}: ${detail.address_text_ar}`
                        : `${detail.governorate_name_en} — ${detail.area_name_en}`}
                    </span>
                  </div>
                  <div className="flex items-center gap-2">
                    <Phone className="w-4 h-4 text-[#1D4ED8] shrink-0" />
                    <span dir="ltr" className="tabular-nums">{detail.phone_primary}</span>
                  </div>
                </div>
                {detail.landmark_ar && (
                  <div className="text-xs text-slate-500">
                    {t("معلم قريب:", "Landmark:")} {detail.landmark_ar}
                  </div>
                )}
              </div>

              {/* Services */}
              <div>
                <h4 className="text-sm font-extrabold text-[#0F172A] mb-3 flex items-center gap-2">
                  <Clock className="w-4 h-4 text-[#1D4ED8]" />
                  {t("الخدمات المتوفرة", "Available Services")} (<span className="tabular-nums">{detail.services.length}</span>)
                </h4>
                <div className="space-y-2.5">
                  {detail.services.map((svc) => (
                    <div
                      key={svc.id}
                      className="flex flex-wrap items-center justify-between gap-3 p-4 rounded-xl border border-slate-200 hover:border-blue-300 transition-colors bg-white"
                    >
                      <div className="space-y-1 flex-1 min-w-[200px]">
                        <div className="font-bold text-sm text-[#0F172A]">
                          {lang === "ar" ? svc.name_ar : svc.name_en}
                        </div>
                        {svc.description_ar && (
                          <div className="text-xs text-slate-500">{svc.description_ar}</div>
                        )}
                        {svc.prep_instructions_ar && (
                          <div className="inline-flex items-center gap-1 text-[11px] font-bold text-amber-800 bg-amber-50 border border-amber-200/70 px-2 py-0.5 rounded-md">
                            <AlertCircle className="w-3.5 h-3.5" />
                            {svc.prep_instructions_ar}
                          </div>
                        )}
                      </div>
                      <div className="flex items-center gap-3">
                        <div className="text-end text-xs tabular-nums">
                          <div className="font-extrabold text-[#1D4ED8]">
                            {formatJod(svc.price_jod, lang)}
                          </div>
                          <div className="text-slate-500">
                            {svc.duration_minutes} {t("دقيقة", "min")}
                          </div>
                        </div>
                        <button
                          onClick={() => {
                            onClose();
                            onStartBooking(detail.id, svc.id);
                          }}
                          className="px-4 py-2 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-xs font-bold transition-colors"
                        >
                          {t("احجز", "Book")}
                        </button>
                      </div>
                    </div>
                  ))}
                </div>
              </div>

              {/* Specialists / Resources */}
              <div>
                <h4 className="text-sm font-extrabold text-[#0F172A] mb-3 flex items-center gap-2">
                  <Users className="w-4 h-4 text-[#1D4ED8]" />
                  {t("الكادر والغرف / المحطات", "Specialists & Resources")}
                </h4>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                  {detail.resources.map((res) => (
                    <div
                      key={res.id}
                      className="p-3.5 rounded-xl bg-[#F8FAFC] border border-slate-200"
                    >
                      <div className="font-bold text-sm text-[#0F172A]">
                        {lang === "ar" ? res.name_ar : res.name_en}
                      </div>
                      <div className="text-xs text-slate-500 mt-0.5">{res.title_ar}</div>
                      {res.capacity_per_slot > 1 && (
                        <span className="inline-block mt-1.5 text-[11px] font-bold px-2 py-0.5 rounded-full bg-blue-50 text-[#1D4ED8] tabular-nums">
                          {t(`سعة ${res.capacity_per_slot} حجوزات بالموعد`, `Capacity: ${res.capacity_per_slot}/slot`)}
                        </span>
                      )}
                    </div>
                  ))}
                </div>
              </div>

              {/* Weekly Working Hours */}
              <div>
                <h4 className="text-sm font-extrabold text-[#0F172A] mb-3 flex items-center gap-2">
                  <Calendar className="w-4 h-4 text-[#1D4ED8]" />
                  {t("ساعات الدوام الأسبوعية", "Weekly Working Hours")}
                </h4>
                <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 text-xs">
                  {detail.weekly_schedules
                    .filter((ws) => ws.resource_id === null)
                    .map((ws) => (
                      <div
                        key={ws.day_of_week}
                        className={`p-2.5 rounded-xl border ${
                          ws.is_working_day
                            ? "bg-white border-slate-200"
                            : "bg-slate-100 border-slate-200 opacity-65"
                        }`}
                      >
                        <div className="font-bold text-[#0F172A]">
                          {formatJordanDayName(ws.day_of_week, lang)}
                        </div>
                        <div className="text-slate-600 mt-0.5 tabular-nums">
                          {ws.is_working_day
                            ? `${formatTimeShort(ws.start_time, lang)} - ${formatTimeShort(ws.end_time, lang)}`
                            : t("عطلة", "Closed")}
                        </div>
                      </div>
                    ))}
                </div>
              </div>

              {/* Reviews */}
              {detail.reviews.length > 0 && (
                <div>
                  <h4 className="text-sm font-extrabold text-[#0F172A] mb-3">
                    {t("تقييمات المراجعين", "Verified Reviews")}
                  </h4>
                  <div className="space-y-2">
                    {detail.reviews.map((rv) => (
                      <div
                        key={rv.id}
                        className="p-3.5 rounded-xl bg-[#F8FAFC] border border-slate-200 text-xs"
                      >
                        <div className="flex items-center justify-between mb-1">
                          <span className="font-bold text-[#0F172A]">{rv.customer_name}</span>
                          <span className="text-amber-500 font-bold">{"★".repeat(rv.rating)}</span>
                        </div>
                        {rv.comment && <p className="text-slate-600">{rv.comment}</p>}
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </>
          )}
        </div>
      </div>
    </div>
  );
};
