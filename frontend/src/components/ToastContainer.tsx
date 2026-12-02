import React from "react";
import { CheckCircle2, AlertTriangle, Info, X } from "lucide-react";

export interface ToastItem {
  id: string;
  type: "success" | "error" | "info";
  title: string;
  description?: string;
}

export const ToastContainer: React.FC<{
  toasts: ToastItem[];
  onDismiss: (id: string) => void;
}> = ({ toasts, onDismiss }) => {
  if (toasts.length === 0) return null;
  return (
    <div className="fixed bottom-4 left-4 right-4 sm:right-auto sm:w-96 z-50 flex flex-col gap-2 pointer-events-none">
      {toasts.map((toast) => (
        <div
          key={toast.id}
          className={`pointer-events-auto flex items-start gap-3 p-3.5 rounded-xl shadow-lg border bg-white/95 backdrop-blur-md transition-all ${
            toast.type === "success"
              ? "border-emerald-200 text-emerald-950"
              : toast.type === "error"
              ? "border-rose-200 text-rose-950"
              : "border-slate-200 text-[#0F172A]"
          }`}
        >
          <div className="mt-0.5 shrink-0">
            {toast.type === "success" ? (
              <CheckCircle2 className="w-5 h-5 text-emerald-600" />
            ) : toast.type === "error" ? (
              <AlertTriangle className="w-5 h-5 text-rose-600" />
            ) : (
              <Info className="w-5 h-5 text-[#1D4ED8]" />
            )}
          </div>
          <div className="flex-1 min-w-0">
            <p className="text-sm font-bold leading-snug">{toast.title}</p>
            {toast.description && (
              <p className="text-xs text-slate-600 mt-0.5 leading-relaxed">{toast.description}</p>
            )}
          </div>
          <button
            onClick={() => onDismiss(toast.id)}
            className="p-1 rounded-lg hover:bg-slate-100 text-slate-400 hover:text-slate-700"
            aria-label="Close notification"
          >
            <X className="w-4 h-4" />
          </button>
        </div>
      ))}
    </div>
  );
};
