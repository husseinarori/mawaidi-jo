import type { Lang } from "./i18n";

export function formatTimeShort(t: string, lang: Lang = "ar"): string {
  if (!t) return "";
  const [hhStr, mmStr] = t.split(":");
  const hh = parseInt(hhStr, 10);
  const mm = parseInt(mmStr, 10);
  if (Number.isNaN(hh) || Number.isNaN(mm)) return t;
  const h12 = hh % 12 || 12;
  const mmPad = String(mm).padStart(2, "0");
  if (lang === "ar") {
    return `${h12}:${mmPad} ${hh < 12 ? "ص" : "م"}`;
  }
  return `${h12}:${mmPad} ${hh < 12 ? "AM" : "PM"}`;
}

export function formatJod(amount: number | null | undefined, lang: Lang = "ar"): string {
  if (amount === null || amount === undefined) {
    return lang === "ar" ? "حسب الكشف" : "Upon visit";
  }
  const formatted = Number.isInteger(amount) ? String(amount) : amount.toFixed(2);
  return lang === "ar" ? `${formatted} د.أ` : `${formatted} JOD`;
}

export function formatJordanDayName(dow: number, lang: Lang = "ar"): string {
  const ar = ["الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];
  const en = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
  return (lang === "ar" ? ar : en)[dow] ?? "";
}

export function getTodayAmmanIso(): string {
  // Format current date in Asia/Amman timezone (UTC+3)
  return new Intl.DateTimeFormat("en-CA", {
    timeZone: "Asia/Amman",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(new Date());
}

export function addDaysIso(baseIso: string, offset: number): string {
  const [y, m, d] = baseIso.split("-").map(Number);
  const dt = new Date(Date.UTC(y, m - 1, d + offset));
  return dt.toISOString().slice(0, 10);
}

export function buildWhatsappShareUrl(message: string): string {
  return `https://wa.me/?text=${encodeURIComponent(message)}`;
}
