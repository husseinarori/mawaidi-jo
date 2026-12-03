"""Tests for RBAC isolation, provider portal operations, and super admin command center."""

from datetime import timedelta

import httpx
import pytest

from app.services.availability import get_amman_now, to_jordan_day_of_week


def next_workday(offset: int = 4):
    d = get_amman_now().date() + timedelta(days=offset)
    while to_jordan_day_of_week(d) == 5:
        d += timedelta(days=1)
    return d


async def demo_token(client: httpx.AsyncClient, role_key: str) -> str:
    r = await client.post("/api/v1/auth/demo-switch", json={"role_key": role_key})
    assert r.status_code == 200
    return r.json()["access_token"]


@pytest.mark.asyncio
async def test_rbac_blocks_customer_from_provider_and_admin(client: httpx.AsyncClient) -> None:
    # Unauthenticated -> 401
    assert (await client.get("/api/v1/provider/dashboard/stats")).status_code == 401
    assert (await client.get("/api/v1/admin/overview")).status_code == 401

    cust_tok = await demo_token(client, "customer")
    headers = {"Authorization": f"Bearer {cust_tok}"}

    assert (await client.get("/api/v1/provider/dashboard/stats", headers=headers)).status_code == 403
    assert (await client.get("/api/v1/admin/overview", headers=headers)).status_code == 403


@pytest.mark.asyncio
async def test_provider_portal_walkin_status_and_admin_approval(client: httpx.AsyncClient) -> None:
    clinic_tok = await demo_token(client, "clinic_owner")
    clinic_headers = {"Authorization": f"Bearer {clinic_tok}"}

    # Clinic owner cannot access admin
    assert (await client.get("/api/v1/admin/overview", headers=clinic_headers)).status_code == 403

    # Provider dashboard stats
    stats_r = await client.get("/api/v1/provider/dashboard/stats", headers=clinic_headers)
    assert stats_r.status_code == 200
    stats = stats_r.json()
    assert stats["provider_id"] >= 1

    # Walk-in booking + status transition -> completed + review allowed!
    services = (await client.get("/api/v1/provider/services", headers=clinic_headers)).json()
    work_date = next_workday(4)
    walkin_r = await client.post(
        "/api/v1/provider/appointments/walk-in",
        headers=clinic_headers,
        json={
            "service_id": services[0]["id"],
            "appointment_date": work_date.isoformat(),
            "start_time": "16:30:00",
            "customer_name": "عميل استقبال",
            "customer_phone": "0796543210",
        },
    )
    assert walkin_r.status_code == 201
    appt_id = walkin_r.json()["id"]
    ref = walkin_r.json()["booking_reference"]

    # Check in -> Start -> Complete
    for action in ("check_in", "start", "complete"):
        st_r = await client.patch(
            f"/api/v1/provider/appointments/{appt_id}/status",
            headers=clinic_headers,
            json={"action": action},
        )
        assert st_r.status_code == 200

    # Now customer can submit verified review!
    rev_r = await client.post(
        f"/api/v1/bookings/{ref}/review",
        json={"phone": "0796543210", "rating": 5, "comment": "خدمة ممتازة جداً"},
    )
    assert rev_r.status_code == 200
    assert rev_r.json()["review"]["rating"] == 5

    # Super Admin approves pending Irbid Eye Clinic
    admin_tok = await demo_token(client, "super_admin")
    admin_headers = {"Authorization": f"Bearer {admin_tok}"}

    ov = (await client.get("/api/v1/admin/overview", headers=admin_headers)).json()
    assert ov["pending_providers"] >= 1

    pending_provs = (
        await client.get("/api/v1/admin/providers", params={"status": "pending_review"}, headers=admin_headers)
    ).json()
    assert len(pending_provs) >= 1
    irbid_id = pending_provs[0]["id"]

    approve_r = await client.patch(
        f"/api/v1/admin/providers/{irbid_id}/status",
        headers=admin_headers,
        json={"status": "approved", "is_featured": True},
    )
    assert approve_r.status_code == 200
    assert approve_r.json()["status"] == "approved"

    # Now appears in public search
    pub_r = await client.get("/api/v1/public/providers", params={"q": "العيون"})
    assert any(p["id"] == irbid_id for p in pub_r.json()["items"])
