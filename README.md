# مواعيدي الأردن | Mawaidi JO

**Enterprise Multi-Sector Appointment & Resource Scheduling Platform + Unified REST API for the Hashemite Kingdom of Jordan**

Mawaidi JO digitizes appointment scheduling across every appointment-based sector in Jordan—Medical & Dental Clinics, Diagnostic Laboratories, Men's Barbershops, Beauty & Care Centers, Auto Maintenance & Hybrid Centers, and Training/Consulting Academies—with an Arabic-first RTL experience (`dir="rtl"`), English toggle (`dir="ltr"`), real-time `Asia/Amman` (UTC+3) slot calculation, and atomic double-booking prevention.

---

## System Architecture

```mermaid
flowchart TD
    UI["React 18 + TypeScript + Tailwind RTL SPA"] -->|"REST /api/v1/*"| API["FastAPI + Pydantic v2"]
    Partner["WhatsApp Bot / Mobile Apps"] -->|"X-API-Key"| API
    API --> Auth["RBAC & JWT / API Keys"]
    API --> Engine["AvailabilityEngine (Asia/Amman)"]
    API --> Booking["BookingService (Atomic TX + Rate Limiter)"]
    Engine --> DB["SQLAlchemy 2.0 Async (SQLite WAL / PostgreSQL)"]
    Booking --> DB
    Booking --> Outbox["Notification Outbox (WhatsApp / SMS)"]
```

---

## Tech Stack

- **Backend:** Python 3.11+ (verified on 3.14), FastAPI, Uvicorn, Pydantic v2, SQLAlchemy 2.0 Async, Alembic, PyJWT, `tzdata` (`Asia/Amman`).
- **Database:** SQLite with `WAL` mode + `PRAGMA foreign_keys=ON` for zero-config instant local execution; swap `DATABASE_URL` in `.env` to `postgresql+asyncpg://...` with zero code changes.
- **Frontend:** React 18, TypeScript, Vite, Tailwind CSS, Lucide Icons, Cairo / Tajawal / Inter typography, Dark & Light modes, Arabic RTL default + English LTR toggle.

---

## Quick Start

### 1. Environment Configuration
Copy `.env.example` to `.env` if you want to customize database URL or JWT keys:
```bash
cp .env.example .env
```

### 2. Run Migrations & Start Application
On Windows PowerShell:
```powershell
.\start.ps1
```
On Linux / macOS:
```bash
chmod +x start.sh && ./start.sh
```

Or manually:
```powershell
# Backend
cd backend
..\.venv\Scripts\python.exe -m alembic upgrade head
..\.venv\Scripts\python.exe -m uvicorn app.main:app --host 127.0.0.1 --port 8000

# Frontend (optional dev server with hot reload)
cd frontend
npm install
npm run build
npm run dev
```

- **Web App (Unified Server):** http://127.0.0.1:8000
- **Frontend Dev Server (if running Vite):** http://127.0.0.1:5173
- **Swagger UI:** http://127.0.0.1:8000/docs
- **ReDoc:** http://127.0.0.1:8000/redoc

---

## Built-In Jordanian Demo Accounts

All demo personas are available directly via the **Quick Demo Role Switcher** bar in the top navigation or via `/api/v1/auth/login`:

| Role | Name | Phone | Email | Password |
| :--- | :--- | :--- | :--- | :--- |
| **Customer** | زيد محمود المجالي | `0795551234` | `customer@mawaidi.jo` | `Customer2026!` |
| **Clinic Owner** | د. سارة العجلوني (عيادات الشفاء - خلدا) | `0791112233` | `clinic@mawaidi.jo` | `Provider2026!` |
| **Lab Manager** | د. خالد الخطيب (مختبرات الدقة - الشميساني) | `0782223344` | `lab@mawaidi.jo` | `Provider2026!` |
| **Barbershop Owner** | معن الكردي (صالون النخبة - الزرقاء الجديدة) | `0773334455` | `barber@mawaidi.jo` | `Provider2026!` |
| **Super Admin** | م. طارق الحوراني | `0790000001` | `admin@mawaidi.jo` | `MawaidiAdmin2026!` |

- **Demo Partner `X-API-Key`:** `mwd_live_demo_mawaidi_jordan_2026`

---

## Unified REST API (`/api/v1`)

| Module | Key Endpoints |
| :--- | :--- |
| **Public Discovery** | `GET /public/locations`, `GET /public/categories`, `GET /public/providers`, `GET /public/providers/{slug_or_id}`, `GET /public/providers/{id}/slots`, `GET /public/providers/{id}/next-available` |
| **Bookings & Self-Service** | `POST /bookings`, `GET /bookings/lookup`, `GET /bookings/my-history`, `PATCH /bookings/{ref}/reschedule`, `PATCH /bookings/{ref}/cancel`, `POST /bookings/{ref}/review`, `GET /bookings/{ref}/calendar.ics` |
| **Auth & RBAC** | `POST /auth/register`, `POST /auth/login`, `GET /auth/me`, `GET /auth/demo-accounts`, `POST /auth/demo-switch` |
| **Provider Operations** | `GET /provider/dashboard/stats`, `GET /provider/appointments`, `POST /provider/appointments/walk-in`, `PATCH /provider/appointments/{id}/status`, CRUD `/provider/services`, `/provider/resources`, `/provider/schedules`, `/provider/blocked-periods`, `PATCH /provider/settings` |
| **Super Admin** | `GET /admin/overview`, `GET /admin/providers`, `PATCH /admin/providers/{id}/status`, `GET/POST/PUT /admin/categories`, `POST /admin/categories/{id}/fields`, `GET /admin/notifications`, `GET /admin/audit-logs` |
| **Partner Integrations** | `GET /integrations/ping`, `GET /integrations/providers`, `GET /integrations/providers/{id}/slots`, `POST /integrations/bookings`, `GET /integrations/bookings/{ref}`, `GET/POST/DELETE /integrations/api-keys`, `POST /integrations/webhooks/test` |

---

## Running Automated Tests

```powershell
cd backend
..\.venv\Scripts\python.exe -m pytest -v
```
