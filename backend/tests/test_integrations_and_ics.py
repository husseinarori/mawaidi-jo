"""Tests for Partner X-API-Key integrations, webhook simulation, and .ics calendar downloads."""

from datetime import timedelta

import httpx
import pytest

from app.services.availability import get_amman_now, to_jordan_day_of_week
from app.services.seed import DEMO_API_KEY_RAW


def next_workday(offset: int = 5):
    d = get_amman_now().date() + timedelta(days=offset)
    while to_jordan_day_of_week(d) == 5:
        d += timedelta(days=1)
    return d


@pytest.mark.asyncio
async def test_partner_api_key_flow_and_ics_download(client: httpx.AsyncClient) -> None:
    # Missing or invalid key -> 401
    assert (await client.get("/api/v1/integrations/ping")).status_code == 401
    assert (
        await client.get("/api/v1/integrations/ping", headers={"X-API-Key": "invalid"})
    ).status_code == 401

    headers = {"X-API-Key": DEMO_API_KEY_RAW}
    ping_r = await client.get("/api/v1/integrations/ping", headers=headers)
    assert ping_r.status_code == 200
    assert ping_r.json()["status"] == "ok"

    provs = (await client.get("/api/v1/integrations/providers", headers=headers)).json()
    assert len(provs) >= 12

    target_prov = provs[0]["id"]
    detail = (await client.get(f"/api/v1/public/providers/{target_prov}")).json()
    svc_id = detail["services"][0]["id"]
    target_date = next_workday(5)

    slots = (
        await client.get(
            f"/api/v1/integrations/providers/{target_prov}/slots",
            headers=headers,
            params={"date": target_date.isoformat(), "service_id": svc_id},
        )
    ).json()["slots"]
    assert len(slots) > 0

    booking_r = await client.post(
        "/api/v1/integrations/bookings",
        headers=headers,
        json={
            "provider_id": target_prov,
            "service_id": svc_id,
            "appointment_date": target_date.isoformat(),
            "start_time": slots[0]["start_time"],
            "customer_name": "مراجع واتساب بوت",
            "customer_phone": "0797776655",
        },
    )
    assert booking_r.status_code == 201
    assert booking_r.json()["source"] == "mobile_api"
    ref = booking_r.json()["booking_reference"]

    # Download .ics calendar file
    ics_r = await client.get(f"/api/v1/bookings/{ref}/calendar.ics")
    assert ics_r.status_code == 200
    assert "text/calendar" in ics_r.headers["content-type"]
    assert "BEGIN:VCALENDAR" in ics_r.text
    assert ref in ics_r.text

    # Test signed webhook simulator as super admin
    admin_tok = (
        await client.post("/api/v1/auth/demo-switch", json={"role_key": "super_admin"})
    ).json()["access_token"]
    wh_r = await client.post(
        "/api/v1/integrations/webhooks/test",
        headers={"Authorization": f"Bearer {admin_tok}"},
        json={"event_type": "booking.confirmed"},
    )
    assert wh_r.status_code == 200
    assert wh_r.json()["headers"]["X-Mawaidi-Signature"].startswith("sha256=")
