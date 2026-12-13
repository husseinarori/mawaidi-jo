import React, { useCallback, useEffect, useState } from "react";
import { I18nProvider, useI18n } from "./lib/i18n";
import { apiRequest, ApiError, setAuthToken } from "./lib/api";
import type { DemoAccount, TokenResponse, User } from "./types/api";
import { Navbar, type PortalView } from "./components/Navbar";
import { ToastContainer, type ToastItem } from "./components/ToastContainer";
import { AuthModal } from "./components/AuthModal";
import { ProviderDetailModal } from "./components/ProviderDetailModal";
import { BookingDrawer } from "./components/BookingDrawer";
import { CustomerExplorePage } from "./pages/CustomerExplorePage";
import { MyAppointmentsPage } from "./pages/MyAppointmentsPage";
import { ProviderDashboardPage } from "./pages/ProviderDashboardPage";

const AppShell: React.FC = () => {
  const { lang, t } = useI18n();
  const [activeView, setActiveView] = useState<PortalView>("explore");

  const [user, setUser] = useState<User | null>(null);
  const [demoAccounts, setDemoAccounts] = useState<DemoAccount[]>([]);
  const [authModalOpen, setAuthModalOpen] = useState(false);

  const [detailProviderId, setDetailProviderId] = useState<number | null>(null);
  const [bookingState, setBookingState] = useState<{
    providerId: number | null;
    serviceId?: number;
  }>({ providerId: null });
  const [myAppointmentsPhone, setMyAppointmentsPhone] = useState<string | undefined>(undefined);

  const [toasts, setToasts] = useState<ToastItem[]>([]);

  const addToast = useCallback(
    (type: ToastItem["type"], title: string, description?: string) => {
      const id = `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
      setToasts((prev) => [...prev, { id, type, title, description }]);
      setTimeout(() => {
        setToasts((prev) => prev.filter((item) => item.id !== id));
      }, 5000);
    },
    []
  );

  useEffect(() => {
    document.documentElement.classList.remove("dark");
  }, []);

  const demoAuthEnabled = import.meta.env.DEV && import.meta.env.VITE_ENABLE_DEMO_AUTH === "true";

  useEffect(() => {
    if (demoAuthEnabled) {
      apiRequest<DemoAccount[]>("/auth/demo-accounts")
        .then(setDemoAccounts)
        .catch(() => {});
    }

    if (localStorage.getItem("mawaidi_token")) {
      apiRequest<User>("/auth/me")
        .then(setUser)
        .catch(() => {
          setAuthToken(null);
          setUser(null);
        });
    }
  }, []);

  const handleAuthSuccess = (res: TokenResponse) => {
    setAuthToken(res.access_token);
    setUser(res.user);
    addToast(
      "success",
      t(`مرحباً ${res.user.full_name}`, `Signed in as ${res.user.full_name}`),
      res.user.provider_name_ar || undefined
    );
  };

  const handleDemoSwitch = useCallback(
    async (roleKey: DemoAccount["role_key"]) => {
      if (!(import.meta.env.DEV && import.meta.env.VITE_ENABLE_DEMO_AUTH === "true")) return;
      try {
        const res = await apiRequest<TokenResponse>("/auth/demo-switch", {
          method: "POST",
          body: JSON.stringify({ role_key: roleKey }),
        });
        setAuthToken(res.access_token);
        setUser(res.user);
      } catch (err) {
        if (err instanceof ApiError) {
          addToast("error", lang === "ar" ? err.messageAr : err.messageEn);
        }
      }
    },
    [addToast, lang]
  );

  const handleLogout = () => {
    setAuthToken(null);
    setUser(null);
    addToast("info", t("تم تسجيل الخروج", "Signed out"));
  };

  return (
    <div className="min-h-screen flex flex-col bg-[#F8FAFC] text-[#0F172A]">
      <Navbar
        activeView={activeView}
        onSelectView={setActiveView}
        user={user}
        onOpenAuth={() => setAuthModalOpen(true)}
        onLogout={handleLogout}
      />

      <main className="flex-1 max-w-7xl w-full mx-auto px-4 sm:px-6 py-6 sm:py-8">
        {activeView === "explore" && (
          <CustomerExplorePage
            onOpenBooking={(providerId, serviceId) => setBookingState({ providerId, serviceId })}
            onOpenDetail={(providerId) => setDetailProviderId(providerId)}
          />
        )}
        {activeView === "my-appointments" && (
          <MyAppointmentsPage
            currentUser={user}
            initialPhone={myAppointmentsPhone}
            onToast={addToast}
          />
        )}
        {activeView === "provider" && (
          <ProviderDashboardPage
            currentUser={user}
            onDemoSwitch={handleDemoSwitch}
            onToast={addToast}
          />
        )}
      </main>

      <footer className="border-t border-slate-200 bg-white py-5 px-4 text-center text-xs text-slate-500">
        <div className="max-w-7xl mx-auto flex flex-wrap items-center justify-between gap-2">
          <span>
            {t(
              "© 2026 مواعيدي الأردن — منصة حجز المواعيد الموحدة في المملكة الأردنية الهاشمية",
              "© 2026 Mawaidi JO — Unified Appointment Booking Platform for Jordan"
            )}
          </span>
          <a
            href="/docs"
            target="_blank"
            rel="noreferrer"
            className="text-slate-400 hover:text-[#1D4ED8] font-semibold transition-colors"
          >
            {t("بوابة المطورين", "Developer Docs")}
          </a>
        </div>
      </footer>

      <AuthModal
        open={authModalOpen}
        onClose={() => setAuthModalOpen(false)}
        onAuthSuccess={handleAuthSuccess}
        demoAccounts={demoAccounts}
      />

      <ProviderDetailModal
        providerId={detailProviderId}
        onClose={() => setDetailProviderId(null)}
        onStartBooking={(providerId, serviceId) => setBookingState({ providerId, serviceId })}
      />

      <BookingDrawer
        providerId={bookingState.providerId}
        initialServiceId={bookingState.serviceId}
        currentUser={user}
        onClose={() => setBookingState({ providerId: null })}
        onBooked={() => {}}
        onGoToMyAppointments={(phone) => {
          if (phone) setMyAppointmentsPhone(phone);
          setActiveView("my-appointments");
        }}
        onToast={addToast}
      />

      <ToastContainer
        toasts={toasts}
        onDismiss={(id) => setToasts((prev) => prev.filter((item) => item.id !== id))}
      />
    </div>
  );
};

export default function App() {
  return (
    <I18nProvider>
      <AppShell />
    </I18nProvider>
  );
}
