import React from "react";
import { useI18n } from "../lib/i18n";

const STATUS_MAP: Record<
  string,
  { ar: string; en: string; cls: string }
> = {
  pending: {
    ar: "بانتظار التأكيد",
    en: "Pending",
    cls: "bg-amber-50 text-amber-800 border-amber-200",
  },
  confirmed: {
    ar: "مؤكد",
    en: "Confirmed",
    cls: "bg-emerald-50 text-emerald-800 border-emerald-200",
  },
  checked_in: {
    ar: "تم تسجيل الحضور",
    en: "Checked In",
    cls: "bg-blue-50 text-[#1D4ED8] border-blue-200",
  },
  in_progress: {
    ar: "قيد الخدمة",
    en: "In Progress",
    cls: "bg-indigo-50 text-indigo-800 border-indigo-200",
  },
  completed: {
    ar: "مكتمل",
    en: "Completed",
    cls: "bg-slate-100 text-[#0F172A] border-slate-200",
  },
  cancelled_by_customer: {
    ar: "ملغى من العميل",
    en: "Cancelled (Customer)",
    cls: "bg-rose-50 text-rose-700 border-rose-200",
  },
  cancelled_by_provider: {
    ar: "ملغى من المزود",
    en: "Cancelled (Provider)",
    cls: "bg-rose-50 text-rose-700 border-rose-200",
  },
  no_show: {
    ar: "لم يحضر",
    en: "No Show",
    cls: "bg-slate-100 text-slate-600 border-slate-200",
  },
};

export const StatusBadge: React.FC<{ status: string }> = ({ status }) => {
  const { lang } = useI18n();
  const cfg = STATUS_MAP[status] || {
    ar: status,
    en: status,
    cls: "bg-slate-100 text-slate-700 border-slate-200",
  };
  return (
    <span className={`inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-bold border ${cfg.cls}`}>
      {lang === "ar" ? cfg.ar : cfg.en}
    </span>
  );
};
