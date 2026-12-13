import React, { useState } from "react";
import { X, LogIn, UserPlus, Loader2 } from "lucide-react";
import { apiRequest, ApiError } from "../lib/api";
import { useI18n } from "../lib/i18n";
import type { DemoAccount, TokenResponse } from "../types/api";

interface AuthModalProps {
  open: boolean;
  onClose: () => void;
  onAuthSuccess: (res: TokenResponse) => void;
  demoAccounts: DemoAccount[];
}

export const AuthModal: React.FC<AuthModalProps> = ({
  open,
  onClose,
  onAuthSuccess,
  demoAccounts,
}) => {
  const { lang, t } = useI18n();
  const [mode, setMode] = useState<"login" | "register">("login");
  const [identifier, setIdentifier] = useState("");
  const [password, setPassword] = useState("");
  const [fullName, setFullName] = useState("");
  const [phone, setPhone] = useState("");
  const [email, setEmail] = useState("");
  const [role, setRole] = useState<"customer" | "provider_owner">("customer");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (!open) return null;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setLoading(true);
    setError(null);
    try {
      if (mode === "login") {
        const res = await apiRequest<TokenResponse>("/auth/login", {
          method: "POST",
          body: JSON.stringify({ identifier, password }),
        });
        onAuthSuccess(res);
        onClose();
      } else {
        const res = await apiRequest<TokenResponse>("/auth/register", {
          method: "POST",
          body: JSON.stringify({
            full_name: fullName,
            phone,
            email: email.trim() || null,
            password,
            role,
          }),
        });
        onAuthSuccess(res);
        onClose();
      }
    } catch (err) {
      if (err instanceof ApiError) {
        setError(lang === "ar" ? err.messageAr : err.messageEn);
      } else {
        setError(t("حدث خطأ أثناء الاتصال", "Connection error"));
      }
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 bg-slate-900/50 backdrop-blur-sm flex items-center justify-center p-4">
      <div className="bg-white rounded-2xl border border-slate-200 shadow-2xl w-full max-w-md overflow-hidden">
        <div className="flex items-center justify-between px-6 py-4 border-b border-slate-100">
          <h3 className="text-lg font-extrabold text-[#0F172A]">
            {mode === "login"
              ? t("تسجيل الدخول", "Sign In")
              : t("إنشاء حساب جديد", "Create Account")}
          </h3>
          <button
            onClick={onClose}
            className="p-1.5 rounded-lg text-slate-400 hover:text-slate-700 hover:bg-slate-100"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        <div className="p-6 space-y-5 max-h-[82vh] overflow-y-auto">
          <div className="flex gap-1.5 bg-slate-100 p-1 rounded-xl">
            <button
              type="button"
              onClick={() => {
                setMode("login");
                setError(null);
              }}
              className={`flex-1 py-2 rounded-lg text-sm font-bold transition-all ${
                mode === "login"
                  ? "bg-white text-[#1D4ED8] shadow-sm"
                  : "text-slate-600"
              }`}
            >
              {t("دخول", "Sign In")}
            </button>
            <button
              type="button"
              onClick={() => {
                setMode("register");
                setError(null);
              }}
              className={`flex-1 py-2 rounded-lg text-sm font-bold transition-all ${
                mode === "register"
                  ? "bg-white text-[#1D4ED8] shadow-sm"
                  : "text-slate-600"
              }`}
            >
              {t("حساب جديد", "Register")}
            </button>
          </div>

          {error && (
            <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-700 text-sm font-semibold">
              {error}
            </div>
          )}

          <form onSubmit={handleSubmit} className="space-y-4">
            {mode === "register" ? (
              <>
                <div>
                  <label className="block text-xs font-bold mb-1.5 text-slate-700">
                    {t("الاسم الكامل", "Full Name")}
                  </label>
                  <input
                    type="text"
                    required
                    value={fullName}
                    onChange={(e) => setFullName(e.target.value)}
                    placeholder={t("مثال: زيد محمود المجالي", "e.g. Zaid Al-Majali")}
                    className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
                  />
                </div>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  <div>
                    <label className="block text-xs font-bold mb-1.5 text-slate-700">
                      {t("رقم الهاتف الأردني", "Jordanian Mobile")}
                    </label>
                    <input
                      type="tel"
                      required
                      dir="ltr"
                      value={phone}
                      onChange={(e) => setPhone(e.target.value)}
                      placeholder="079XXXXXXX"
                      className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
                    />
                  </div>
                  <div>
                    <label className="block text-xs font-bold mb-1.5 text-slate-700">
                      {t("نوع الحساب", "Account Type")}
                    </label>
                    <select
                      value={role}
                      onChange={(e) => setRole(e.target.value as "customer" | "provider_owner")}
                      className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm"
                    >
                      <option value="customer">{t("عميل / مراجع", "Customer")}</option>
                      <option value="provider_owner">{t("صاحب منشأة / عيادة", "Provider Owner")}</option>
                    </select>
                  </div>
                </div>
                <div>
                  <label className="block text-xs font-bold mb-1.5 text-slate-700">
                    {t("البريد الإلكتروني (اختياري)", "Email (Optional)")}
                  </label>
                  <input
                    type="email"
                    dir="ltr"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    placeholder="name@example.jo"
                    className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm"
                  />
                </div>
              </>
            ) : (
              <div>
                <label className="block text-xs font-bold mb-1.5 text-slate-700">
                  {t("رقم الهاتف أو البريد الإلكتروني", "Phone or Email")}
                </label>
                <input
                  type="text"
                  required
                  dir="ltr"
                  value={identifier}
                  onChange={(e) => setIdentifier(e.target.value)}
                  placeholder="0795551234"
                  className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm tabular-nums focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
                />
              </div>
            )}

            <div>
              <label className="block text-xs font-bold mb-1.5 text-slate-700">
                {t("كلمة المرور", "Password")}
              </label>
              <input
                type="password"
                required
                dir="ltr"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="••••••••"
                className="w-full px-3.5 py-2.5 rounded-xl border border-slate-200 bg-[#F8FAFC] text-sm focus:outline-none focus:ring-2 focus:ring-blue-500/20 focus:border-[#1D4ED8]"
              />
            </div>

            <button
              type="submit"
              disabled={loading}
              className="w-full py-3 rounded-xl bg-[#1D4ED8] hover:bg-[#1E40AF] text-white font-bold text-sm flex items-center justify-center gap-2 shadow-sm disabled:opacity-60 transition-colors"
            >
              {loading ? (
                <Loader2 className="w-4 h-4 animate-spin" />
              ) : mode === "login" ? (
                <LogIn className="w-4 h-4" />
              ) : (
                <UserPlus className="w-4 h-4" />
              )}
              <span>{mode === "login" ? t("دخول", "Sign In") : t("إنشاء الحساب", "Register")}</span>
            </button>
          </form>

          {import.meta.env.DEV && import.meta.env.VITE_ENABLE_DEMO_AUTH === "true" && demoAccounts.length > 0 && mode === "login" && (
            <div className="pt-3 border-t border-slate-100">
              <p className="text-xs font-bold text-slate-500 mb-2">
                {t("حسابات تجريبية جاهزة (انقر للتعبئة):", "Quick Demo Accounts:")}
              </p>
              <div className="grid grid-cols-1 gap-1.5">
                {demoAccounts
                  .filter((d) => d.role_key !== "super_admin")
                  .map((d) => (
                    <button
                      key={d.role_key}
                      type="button"
                      onClick={() => {
                        setIdentifier(d.phone);
                        setPassword(d.password);
                      }}
                      className="flex items-center justify-between px-3 py-2 rounded-xl bg-[#F8FAFC] hover:bg-blue-50/70 border border-slate-200 text-xs text-start transition-colors"
                    >
                      <span className="font-bold text-[#0F172A]">
                        {lang === "ar" ? d.label_ar : d.label_en}
                      </span>
                      <span dir="ltr" className="text-slate-500 tabular-nums text-[11px]">
                        {d.phone}
                      </span>
                    </button>
                  ))}
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
};
