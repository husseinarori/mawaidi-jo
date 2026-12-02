import React, { useCallback, useEffect, useState } from "react";
import {
  Search,
  MapPin,
  Star,
  Clock,
  CalendarCheck,
  RotateCcw,
  Loader2,
  CheckCircle2,
  ChevronLeft,
  ChevronRight,
} from "lucide-react";
import { apiRequest } from "../lib/api";
import { formatJod } from "../lib/format";
import { useI18n } from "../lib/i18n";
import type { Category, Governorate, ProviderCard, ProviderListResponse } from "../types/api";
import { CategoryIcon } from "../components/CategoryIcon";

interface CustomerExplorePageProps {
  onOpenBooking: (providerId: number, serviceId?: number) => void;
  onOpenDetail: (providerId: number) => void;
}

export const CustomerExplorePage: React.FC<CustomerExplorePageProps> = ({
  onOpenBooking,
  onOpenDetail,
}) => {
  const { lang, t, isRtl } = useI18n();
  const [governorates, setGovernorates] = useState<Governorate[]>([]);
  const [categories, setCategories] = useState<Category[]>([]);

  const [selectedGovId, setSelectedGovId] = useState<string>("");
  const [selectedAreaId, setSelectedAreaId] = useState<string>("");
  const [selectedCatSlug, setSelectedCatSlug] = useState<string>("");
  const [searchQuery, setSearchQuery] = useState<string>("");
  const [availableToday, setAvailableToday] = useState<boolean>(false);
  const [sortBy, setSortBy] = useState<"featured" | "rating" | "nearest_availability">("featured");
  const [page, setPage] = useState<number>(1);

  const [providersResp, setProvidersResp] = useState<ProviderListResponse | null>(null);
  const [loading, setLoading] = useState<boolean>(true);

  useEffect(() => {
    Promise.all([
      apiRequest<Governorate[]>("/public/locations"),
      apiRequest<Category[]>("/public/categories"),
    ])
      .then(([locs, cats]) => {
        setGovernorates(locs);
        setCategories(cats);
      })
      .catch(() => {});
  }, []);

  const fetchProviders = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    try {
      const params = new URLSearchParams({
        sort: sortBy,
        page: String(page),
        page_size: "9",
      });
      if (selectedGovId) params.set("governorate_id", selectedGovId);
      if (selectedAreaId) params.set("area_id", selectedAreaId);
      if (selectedCatSlug) params.set("category_slug", selectedCatSlug);
      if (searchQuery.trim()) params.set("q", searchQuery.trim());
      if (availableToday) params.set("available_today", "true");

      const data = await apiRequest<ProviderListResponse>(`/public/providers?${params.toString()}`, {
        signal,
      });
      setProvidersResp(data);
    } catch (err) {
      if ((err as Error)?.name === "AbortError") return;
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [selectedGovId, selectedAreaId, selectedCatSlug, searchQuery, availableToday, sortBy, page]);

  useEffect(() => {
    const controller = new AbortController();
    const timer = setTimeout(() => fetchProviders(controller.signal), 150);
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [fetchProviders]);

  const currentGov = governorates.find((g) => String(g.id) === selectedGovId);
  const availableAreas = currentGov ? currentGov.areas : [];

  const resetFilters = () => {
    setSelectedGovId("");
    setSelectedAreaId("");
    setSelectedCatSlug("");
    setSearchQuery("");
    setAvailableToday(false);
    setSortBy("featured");
    setPage(1);
  };

  const renderMetadataBadges = (p: ProviderCard) => {
    const badges: string[] = [];
    const m = p.metadata_json || {};
    if (m.home_visit_available) badges.push(t("سحب منزلي", "Home Visit"));
    if (m.same_day_results) badges.push(t("نتائج نفس اليوم", "Same-Day Results"));
    if (m.parking_available) badges.push(t("موقف سيارات", "Parking"));
    if (m.vip_room_available) badges.push(t("غرفة VIP", "VIP Room"));
    if (m.computer_diagnostics) badges.push(t("فحص كمبيوتر", "Computer Diagnostics"));
    if (m.certificate_issued) badges.push(t("شهادة معتمدة", "Certified"));
    if (typeof m.target_gender === "string") badges.push(m.target_gender);
    if (Array.isArray(m.vehicle_type)) {
      badges.push((m.vehicle_type as string[]).slice(0, 2).join(" • "));
    }
    return badges.slice(0, 2);
  };

  return (
    <div className="space-y-8">
      {/* Clean Trustworthy Hero + Search & Filter Card */}
      <section className="rounded-3xl bg-gradient-to-bl from-[#0F172A] via-[#1E293B] to-[#1E3A8A] text-white p-6 sm:p-10 shadow-lg">
        <div className="max-w-3xl space-y-2.5">
          <div className="inline-flex items-center gap-2 px-3 py-1 rounded-full bg-white/10 border border-white/15 text-xs font-bold text-blue-100">
            <CalendarCheck className="w-3.5 h-3.5" />
            <span>
              {t(
                "احجز موعدك الطبي أو الخدمي في عمّان والزرقاء وكافة المحافظات",
                "Book Clinics, Labs, Salons & Service Centers Across Jordan"
              )}
            </span>
          </div>
          <h1 className="text-2xl sm:text-4xl font-extrabold leading-tight tracking-tight">
            {t("مواعيدك الطبية والخدمية… في مكان واحد", "Your Trusted Appointment Booking Hub")}
          </h1>
          <p className="text-sm sm:text-base text-slate-300 leading-relaxed">
            {t(
              "اختر المحافظة والمنطقة، تصفح الأوقات المتاحة لحظياً بتوقيت الأردن، وأكّد حجزك خلال لحظات.",
              "Filter by governorate and neighborhood, view live available slots, and confirm instantly."
            )}
          </p>
        </div>

        {/* Clean White Filter Strip */}
        <div className="mt-7 bg-white text-[#0F172A] rounded-2xl p-4 sm:p-5 shadow-xl border border-slate-200/80">
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-3.5">
            {/* Governorate */}
            <div>
              <label className="block text-[11px] font-extrabold text-slate-500 mb-1.5">
                {t("المحافظة", "Governorate")}
              </label>
              <select
                aria-label={t("المحافظة", "Governorate")}
                value={selectedGovId}
                onChange={(e) => {
                  setSelectedGovId(e.target.value);
                  setSelectedAreaId("");
                  setPage(1);
                }}
                className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm font-semibold focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
              >
                <option value="">{t("جميع المحافظات", "All Governorates")}</option>
                {governorates.map((g) => (
                  <option key={g.id} value={g.id}>
                    {lang === "ar" ? g.name_ar : g.name_en} ({g.provider_count})
                  </option>
                ))}
              </select>
            </div>

            {/* Area */}
            <div>
              <label className="block text-[11px] font-extrabold text-slate-500 mb-1.5">
                {t("المنطقة / الحي", "Area / District")}
              </label>
              <select
                aria-label={t("المنطقة / الحي", "Area / District")}
                value={selectedAreaId}
                disabled={!selectedGovId}
                onChange={(e) => {
                  setSelectedAreaId(e.target.value);
                  setPage(1);
                }}
                className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm font-semibold disabled:opacity-50 focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
              >
                <option value="">
                  {selectedGovId
                    ? t("جميع المناطق", "All Areas")
                    : t("اختر المحافظة أولاً", "Select Governorate")}
                </option>
                {availableAreas.map((a) => (
                  <option key={a.id} value={a.id}>
                    {lang === "ar" ? a.name_ar : a.name_en} ({a.provider_count})
                  </option>
                ))}
              </select>
            </div>

            {/* Category */}
            <div>
              <label className="block text-[11px] font-extrabold text-slate-500 mb-1.5">
                {t("القسم", "Category")}
              </label>
              <select
                aria-label={t("القسم", "Category")}
                value={selectedCatSlug}
                onChange={(e) => {
                  setSelectedCatSlug(e.target.value);
                  setPage(1);
                }}
                className="w-full px-3 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm font-semibold focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
              >
                <option value="">{t("جميع الأقسام", "All Categories")}</option>
                {categories.map((c) => (
                  <option key={c.id} value={c.slug}>
                    {lang === "ar" ? c.name_ar : c.name_en} ({c.active_provider_count})
                  </option>
                ))}
              </select>
            </div>

            {/* Keyword */}
            <div className="lg:col-span-2">
              <label className="block text-[11px] font-extrabold text-slate-500 mb-1.5">
                {t("بحث باسم المركز أو الخدمة", "Search Provider or Service")}
              </label>
              <div className="relative">
                <Search className="w-4 h-4 text-slate-400 absolute top-3 start-3.5" />
                <input
                  type="text"
                  value={searchQuery}
                  onChange={(e) => {
                    setSearchQuery(e.target.value);
                    setPage(1);
                  }}
                  placeholder={t("مثال: عيادات الشفاء، أسنان، مختبر، صالون...", "Search clinic, lab, salon, service...")}
                  className="w-full ps-10 pe-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
                />
              </div>
            </div>
          </div>

          <div className="flex flex-wrap items-center justify-between gap-3 pt-3.5 mt-3.5 border-t border-slate-100 text-xs">
            <div className="flex flex-wrap items-center gap-2.5">
              <button
                type="button"
                onClick={() => {
                  setAvailableToday((v) => !v);
                  setPage(1);
                }}
                className={`inline-flex items-center gap-2 px-3.5 py-1.5 rounded-xl border font-bold transition-all ${
                  availableToday
                    ? "bg-[#1D4ED8] text-white border-[#1D4ED8] shadow-sm"
                    : "bg-[#F8FAFC] text-slate-700 border-slate-200 hover:border-blue-300"
                }`}
              >
                <Clock className="w-3.5 h-3.5" />
                <span>{t("متاح اليوم", "Available Today")}</span>
              </button>

              <button
                type="button"
                onClick={resetFilters}
                className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl text-slate-600 hover:bg-slate-100 font-bold transition-colors"
              >
                <RotateCcw className="w-3.5 h-3.5" />
                <span>{t("إعادة ضبط", "Reset")}</span>
              </button>
            </div>

            <div className="flex items-center gap-2">
              <span className="font-bold text-slate-500">{t("الترتيب:", "Sort:")}</span>
              <select
                aria-label={t("الترتيب", "Sort")}
                value={sortBy}
                onChange={(e) => {
                  setSortBy(e.target.value as any);
                  setPage(1);
                }}
                className="px-3 py-1.5 rounded-xl border border-slate-200 bg-[#F8FAFC] font-bold text-[#0F172A]"
              >
                <option value="featured">{t("الموصى به", "Featured")}</option>
                <option value="nearest_availability">{t("أقرب موعد متاح", "Earliest Available")}</option>
                <option value="rating">{t("الأعلى تقييماً", "Highest Rated")}</option>
              </select>
            </div>
          </div>
        </div>
      </section>

      {/* Categories Chips */}
      <section>
        <h2 className="text-base font-extrabold text-[#0F172A] mb-3">
          {t("الأقسام والقطاعات", "Browse by Sector")}
        </h2>
        <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-6 gap-3">
          {categories.map((cat) => {
            const active = selectedCatSlug === cat.slug;
            return (
              <button
                key={cat.id}
                onClick={() => {
                  setSelectedCatSlug(active ? "" : cat.slug);
                  setPage(1);
                }}
                className={`p-4 rounded-2xl border text-start transition-all flex flex-col gap-2.5 bg-white ${
                  active
                    ? "border-[#1D4ED8] ring-2 ring-blue-500/20 shadow-sm"
                    : "border-slate-200/80 hover:border-blue-300 hover:shadow-sm"
                }`}
              >
                <div
                  className={`w-9 h-9 rounded-xl flex items-center justify-center transition-colors ${
                    active ? "bg-[#1D4ED8] text-white" : "bg-blue-50 text-[#1D4ED8]"
                  }`}
                >
                  <CategoryIcon icon={cat.icon} className="w-4 h-4" />
                </div>
                <div>
                  <div className="text-xs font-extrabold text-[#0F172A] line-clamp-1">
                    {lang === "ar" ? cat.name_ar : cat.name_en}
                  </div>
                  <div className="text-[11px] text-slate-500 mt-0.5 tabular-nums">
                    {cat.active_provider_count} {t("مركز", "centers")}
                  </div>
                </div>
              </button>
            );
          })}
        </div>
      </section>

      {/* Providers Grid */}
      <section className="space-y-4">
        <div className="flex items-center justify-between">
          <h2 className="text-lg font-extrabold text-[#0F172A]">
            {t("المراكز ومزودو الخدمات", "Available Providers")}
            {providersResp && (
              <span className="ms-2 text-sm font-bold text-slate-500 tabular-nums">
                ({providersResp.total})
              </span>
            )}
          </h2>
        </div>

        {loading ? (
          <div className="py-16 flex justify-center">
            <Loader2 className="w-8 h-8 animate-spin text-[#1D4ED8]" />
          </div>
        ) : !providersResp || providersResp.items.length === 0 ? (
          <div className="p-10 rounded-2xl bg-white border border-slate-200 text-center space-y-3">
            <p className="text-base font-bold text-slate-700">
              {t("لا توجد مراكز مطابقة لخيارات البحث الحالية", "No providers match your selected filters")}
            </p>
            <button
              onClick={resetFilters}
              className="px-4 py-2 rounded-xl bg-[#1D4ED8] text-white text-xs font-bold"
            >
              {t("عرض جميع المراكز", "Show All Providers")}
            </button>
          </div>
        ) : (
          <>
            <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-5">
              {providersResp.items.map((p) => (
                <article
                  key={p.id}
                  className="group rounded-2xl bg-white border border-slate-200/90 p-5 shadow-sm hover:shadow-md hover:border-blue-300 transition-all flex flex-col justify-between gap-4"
                >
                  <div className="space-y-3">
                    {/* Category & Rating */}
                    <div className="flex items-center justify-between gap-2">
                      <span className="px-2.5 py-1 rounded-full text-[11px] font-bold bg-blue-50 text-[#1D4ED8] border border-blue-100">
                        {lang === "ar" ? p.category_name_ar : p.category_name_en}
                      </span>
                      <span className="inline-flex items-center gap-1 text-xs font-extrabold text-amber-600 tabular-nums">
                        <Star className="w-3.5 h-3.5 fill-amber-400 text-amber-400" />
                        {p.rating_avg.toFixed(1)}
                        <span className="text-[11px] font-medium text-slate-400">({p.rating_count})</span>
                      </span>
                    </div>

                    {/* Name & Location */}
                    <div>
                      <h3 className="text-base font-extrabold text-[#0F172A] leading-snug group-hover:text-[#1D4ED8] transition-colors">
                        {lang === "ar" ? p.name_ar : p.name_en}
                      </h3>
                      <div className="flex items-center gap-1.5 text-xs text-slate-500 mt-1">
                        <MapPin className="w-3.5 h-3.5 text-[#1D4ED8] shrink-0" />
                        <span>
                          {lang === "ar"
                            ? `${p.governorate_name_ar} — ${p.area_name_ar}`
                            : `${p.governorate_name_en} — ${p.area_name_en}`}
                        </span>
                      </div>
                    </div>

                    <p className="text-xs text-slate-600 line-clamp-2 leading-relaxed">{p.bio_ar}</p>

                    {/* Price, Instant/Approval & Features */}
                    <div className="flex flex-wrap gap-1.5">
                      <span
                        className={`inline-flex items-center gap-1 px-2.5 py-0.5 rounded-md text-[11px] font-bold ${
                          p.booking_mode === "instant_confirm"
                            ? "bg-emerald-50 text-emerald-700 border border-emerald-100"
                            : "bg-amber-50 text-amber-800 border border-amber-100"
                        }`}
                      >
                        <CheckCircle2 className="w-3 h-3" />
                        {p.booking_mode === "instant_confirm"
                          ? t("تأكيد فوري", "Instant Confirm")
                          : t("بانتظار الموافقة", "Manual Approval")}
                      </span>

                      {p.price_min_jod !== null && (
                        <span className="px-2.5 py-0.5 rounded-md text-[11px] font-bold bg-[#F8FAFC] border border-slate-200 text-[#0F172A] tabular-nums">
                          {t("تبدأ من ", "From ")}
                          {formatJod(p.price_min_jod, lang)}
                        </span>
                      )}

                      {renderMetadataBadges(p).map((badge) => (
                        <span
                          key={badge}
                          className="px-2 py-0.5 rounded-md text-[11px] font-semibold bg-slate-100 text-slate-600"
                        >
                          {badge}
                        </span>
                      ))}
                    </div>
                  </div>

                  {/* Next Slot + Actions */}
                  <div className="pt-3.5 border-t border-slate-100 space-y-3">
                    <div className="flex items-center justify-between text-xs">
                      <span className="text-slate-500 flex items-center gap-1">
                        <Clock className="w-3.5 h-3.5 text-[#1D4ED8]" />
                        {t("أقرب موعد متاح:", "Next slot:")}
                      </span>
                      {p.next_available ? (
                        <span className="font-extrabold text-emerald-700 bg-emerald-50 border border-emerald-100 px-2.5 py-1 rounded-lg tabular-nums">
                          {lang === "ar" ? p.next_available.label_ar : p.next_available.label_en}
                        </span>
                      ) : (
                        <span className="text-slate-400">{t("عرض الجدول", "Check dates")}</span>
                      )}
                    </div>

                    <div className="grid grid-cols-3 gap-2">
                      <button
                        onClick={() => onOpenDetail(p.id)}
                        className="py-2.5 px-3 rounded-xl border border-slate-200 hover:bg-[#F8FAFC] text-xs font-bold text-[#0F172A] transition-colors"
                      >
                        {t("التفاصيل", "Details")}
                      </button>
                      <button
                        onClick={() => onOpenBooking(p.id)}
                        className="col-span-2 py-2.5 px-3 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white text-xs font-bold inline-flex items-center justify-center gap-1.5 shadow-sm transition-colors"
                      >
                        <CalendarCheck className="w-3.5 h-3.5" />
                        <span>{t("احجز الآن", "Book Now")}</span>
                      </button>
                    </div>
                  </div>
                </article>
              ))}
            </div>

            {providersResp.total_pages > 1 && (
              <div className="flex items-center justify-center gap-3 pt-4">
                <button
                  disabled={page <= 1}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                  className="inline-flex items-center gap-1 px-3.5 py-2 rounded-xl border border-slate-200 bg-white text-xs font-bold disabled:opacity-40"
                >
                  {isRtl ? <ChevronRight className="w-4 h-4" /> : <ChevronLeft className="w-4 h-4" />}
                  {t("السابق", "Prev")}
                </button>
                <span className="text-xs font-bold text-slate-600 tabular-nums">
                  {t(`صفحة ${page} من ${providersResp.total_pages}`, `Page ${page} of ${providersResp.total_pages}`)}
                </span>
                <button
                  disabled={page >= providersResp.total_pages}
                  onClick={() => setPage((p) => Math.min(providersResp.total_pages, p + 1))}
                  className="inline-flex items-center gap-1 px-3.5 py-2 rounded-xl border border-slate-200 bg-white text-xs font-bold disabled:opacity-40"
                >
                  {t("التالي", "Next")}
                  {isRtl ? <ChevronLeft className="w-4 h-4" /> : <ChevronRight className="w-4 h-4" />}
                </button>
              </div>
            )}
          </>
        )}
      </section>
    </div>
  );
};
