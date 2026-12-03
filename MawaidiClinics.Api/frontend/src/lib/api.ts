const API_BASE = "/api/v1";

export class ApiError extends Error {
  status: number;
  code: string;
  messageAr: string;
  messageEn: string;
  details: Record<string, unknown>;

  constructor(
    status: number,
    code: string,
    messageAr: string,
    messageEn: string,
    details: Record<string, unknown> = {}
  ) {
    super(messageEn);
    this.status = status;
    this.code = code;
    this.messageAr = messageAr;
    this.messageEn = messageEn;
    this.details = details;
  }
}

function getAuthToken(): string | null {
  return localStorage.getItem("mawaidi_token");
}

export function setAuthToken(token: string | null): void {
  if (token) localStorage.setItem("mawaidi_token", token);
  else localStorage.removeItem("mawaidi_token");
}

export async function apiRequest<T>(
  path: string,
  options: RequestInit & { apiKey?: string } = {}
): Promise<T> {
  const headers = new Headers(options.headers || {});
  if (!headers.has("Content-Type") && options.body && typeof options.body === "string") {
    headers.set("Content-Type", "application/json");
  }
  const token = getAuthToken();
  if (token && !options.apiKey && !headers.has("Authorization")) {
    headers.set("Authorization", `Bearer ${token}`);
  }
  if (options.apiKey) {
    headers.set("X-API-Key", options.apiKey);
  }

  const res = await fetch(`${API_BASE}${path}`, {
    ...options,
    headers,
  });

  if (!res.ok) {
    let payload: any = null;
    try {
      payload = await res.json();
    } catch {
      payload = null;
    }
    const err = payload?.error;
    if (err) {
      throw new ApiError(
        res.status,
        err.code || "API_ERROR",
        err.message_ar || payload.detail || "حدث خطأ غير متوقع",
        err.message_en || payload.detail || "Unexpected error",
        err.details || {}
      );
    }
    const fallback = typeof payload?.detail === "string" ? payload.detail : `HTTP ${res.status}`;
    throw new ApiError(res.status, "HTTP_ERROR", fallback, fallback);
  }

  if (res.status === 204) {
    return undefined as T;
  }
  return (await res.json()) as T;
}
