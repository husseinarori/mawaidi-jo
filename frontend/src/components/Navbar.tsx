import React from "react";
import {
  CalendarCheck,
  Search,
  LayoutDashboard,
  Languages,
  UserCheck,
  LogIn,
  LogOut,
} from "lucide-react";
import { useI18n } from "../lib/i18n";
import type { User } from "../types/api";

export type PortalView = "explore" | "my-appointments" | "provider";

interface NavbarProps {
  activeView: PortalView;
  onSelectView: (view: PortalView) => void;
  user: User | null;
  onOpenAuth: () => void;
  onLogout: () => void;
}

export const Navbar: React.FC<NavbarProps> = ({
  activeView,
  onSelectView,
  user,
  onOpenAuth,
  onLogout,
}) => {
  const { lang, toggleLang, t } = useI18n();

  const navItems: { id: PortalView; ar: string; en: string; icon: React.ReactNode }[] = [
    { id: "explore", ar: "حجز موعد", en: "Book Appointment", icon: <Search className="w-4 h-4" /> },
    { id: "my-appointments", ar: "مواعيدي", en: "My Appointments", icon: <CalendarCheck className="w-4 h-4" /> },
    { id: "provider", ar: "لوحة المزوّد", en: "Provider Portal", icon: <LayoutDashboard className="w-4 h-4" /> },
  ];

  return (
    <header className="sticky top-0 z-40 border-b border-slate-200/80 bg-white/95 backdrop-blur-md">
      <div className="max-w-7xl mx-auto px-4 sm:px-6">
        <div className="flex flex-wrap items-center justify-between gap-3 py-3.5">
          {/* Brand */}
          <button
            onClick={() => onSelectView("explore")}
            className="flex items-center gap-3 text-start group"
          >
            <div className="w-10 h-10 rounded-xl bg-[#0F172A] group-hover:bg-[#1D4ED8] text-white flex items-center justify-center shadow-sm transition-colors">
              <CalendarCheck className="w-5 h-5" />
            </div>
            <div>
              <div className="flex items-center gap-2">
                <span className="font-extrabold text-lg tracking-tight text-[#0F172A]">
                  {t("مواعيدي الأردن", "Mawaidi JO")}
                </span>
              </div>
              <p className="text-xs text-slate-500">
                {t("حجز المواعيد الطبية والخدمية بسهولة", "Effortless Clinic & Service Booking")}
              </p>
            </div>
          </button>

          {/* 3 Primary Portal Tabs */}
          <nav className="flex items-center gap-1.5 bg-slate-100/90 p-1 rounded-xl border border-slate-200/60">
            {navItems.map((item) => {
              const active = activeView === item.id;
              return (
                <button
                  key={item.id}
                  onClick={() => onSelectView(item.id)}
                  className={`flex items-center gap-2 px-4 py-2 rounded-lg text-sm font-bold whitespace-nowrap transition-all ${
                    active
                      ? "bg-white text-[#1D4ED8] shadow-sm ring-1 ring-slate-200/70"
                      : "text-slate-600 hover:text-[#0F172A]"
                  }`}
                >
                  {item.icon}
                  <span>{lang === "ar" ? item.ar : item.en}</span>
                </button>
              );
            })}
          </nav>

          {/* Actions: Language & Account */}
          <div className="flex items-center gap-2.5">
            <button
              onClick={toggleLang}
              className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl text-xs font-bold border border-slate-200 bg-white text-slate-700 hover:bg-slate-50 transition-colors"
              title={t("التبديل للإنجليزية", "Switch to Arabic")}
            >
              <Languages className="w-4 h-4 text-[#1D4ED8]" />
              <span>{lang === "ar" ? "EN" : "عربي"}</span>
            </button>

            {user ? (
              <div className="flex items-center gap-2 bg-blue-50/70 border border-blue-200/80 px-3 py-1.5 rounded-xl">
                <UserCheck className="w-4 h-4 text-[#1D4ED8] shrink-0" />
                <div className="hidden sm:block text-xs leading-tight">
                  <div className="font-bold text-[#0F172A]">{user.full_name}</div>
                </div>
                <button
                  onClick={onLogout}
                  className="p-1 text-slate-500 hover:text-rose-600 transition-colors"
                  title={t("تسجيل الخروج", "Sign out")}
                >
                  <LogOut className="w-4 h-4" />
                </button>
              </div>
            ) : (
              <button
                onClick={onOpenAuth}
                className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold bg-[#0F172A] hover:bg-[#1D4ED8] text-white shadow-sm transition-colors"
              >
                <LogIn className="w-4 h-4" />
                <span>{t("تسجيل الدخول", "Sign In")}</span>
              </button>
            )}
          </div>
        </div>
      </div>
    </header>
  );
};
