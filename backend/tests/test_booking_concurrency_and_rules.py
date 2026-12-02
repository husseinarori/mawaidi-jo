"""Tests for atomic double-booking prevention, group capacity, anti-spam, phone validation, cancel window, and reviews."""

import asyncio
from datetime import datetime, timedelta

import httpx
import pytest
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession

from app.models import Appointment, AppointmentStatus, NotificationOutbox, Provider, Resource, Service
from app.services.availability import AMMAN_TZ, get_amman_now, to_jordan_day_of_week


def next_workday(offset: int = 3):
    d = get_amman_now().date() + timedelta(days=offset)
    while to_jordan_day_of_week(d) == 5:
        d += timedelta(days=1)
    return d


@pytest.mark.asyncio
async def test_concurrent_double_booking_returns_one_created_and_rest_conflict(
    client: httpx.AsyncClient, db_session: AsyncSession
) -> None:
    shifa = (
        await db_session.execute(select(Provider).where(Provider.slug == "al-shifa-clinics-khalda"))
    ).scalar_one()
    svc = (
        await db_session.execute(select(Service).where(Service.provider_id == shifa.id).limit(1))
    ).scalar_one()
    res = (
        await db_session.execute(select(Resource).where(Resource.provider_id == shifa.id).order_by(Resource.id).limit(1))
    ).scalar_one()

    target_date = next_workday(5)
    slots_r = await client.get(
        f"/api/v1/public/providers/{shifa.id}/slots",
        params={"date": target_date.isoformat(), "service_id": svc.id, "resource_id": res.id},
    )
    assert slots_r.status_code == 200
    chosen_time = slots_r.json()["slots"][0]["start_time"]

    async def attempt_book(idx: int):
        return await client.post(
            "/api/v1/bookings",
            json={
                "provider_id": shifa.id,
                "service_id": svc.id,
                "resource_id": res.id,
                "appointment_date": target_date.isoformat(),
                "start_time": chosen_time,
                "customer_name": f"مراجع {idx}",
                "customer_phone": f"07910000{idx}0",
            },
        )

    responses = await asyncio.gather(*[attempt_book(i) for i in range(5)])
    statuses = [r.status_code for r in responses]
    assert statuses.count(201) == 1
    assert statuses.count(409) == 4

    conflict_resp = next(r for r in responses if r.status_code == 409)
    body = conflict_resp.json()
    assert body["error"]["code"] == "SLOT_CONFLICT"
    assert len(body["error"]["details"]["suggested_slots"]) > 0


@pytest.mark.asyncio
async def test_group_capacity_lab_allows_multiple_and_blocks_excess(
    client: httpx.AsyncClient, db_session: AsyncSession
) -> None:
    lab = (
        await db_session.execute(select(Provider).where(Provider.slug == "al-deqqa-labs-shmeisani"))
    ).scalar_one()
    svc = (
        await db_session.execute(select(Service).where(Service.provider_id == lab.id).limit(1))
    ).scalar_one()
    # Room 1 has capacity_per_slot = 3
    room1 = (
        await db_session.execute(
            select(Resource).where(Resource.provider_id == lab.id, Resource.capacity_per_slot == 3)
        )
    ).scalar_one()

    target_date = next_workday(6)
    slots_r = await client.get(
        f"/api/v1/public/providers/{lab.id}/slots",
        params={"date": target_date.isoformat(), "service_id": svc.id, "resource_id": room1.id},
    )
    chosen_time = slots_r.json()["slots"][0]["start_time"]

    async def book_lab(idx: int):
        return await client.post(
            "/api/v1/bookings",
            json={
                "provider_id": lab.id,
                "service_id": svc.id,
                "resource_id": room1.id,
                "appointment_date": target_date.isoformat(),
                "start_time": chosen_time,
                "customer_name": f"فاحص {idx}",
                "customer_phone": f"07850000{idx}0",
            },
        )

    responses = await asyncio.gather(*[book_lab(i) for i in range(4)])
    statuses = [r.status_code for r in responses]
    assert statuses.count(201) == 3
    assert statuses.count(409) == 1


@pytest.mark.asyncio
async def test_anti_spam_max_two_bookings_per_day_and_phone_normalization(
    client: httpx.AsyncClient, db_session: AsyncSession
) -> None:
    barber = (
        await db_session.execute(select(Provider).where(Provider.slug == "elite-barbershop-new-zarqa"))
    ).scalar_one()
    svc = (
        await db_session.execute(select(Service).where(Service.provider_id == barber.id).limit(1))
    ).scalar_one()

    target_date = next_workday(7)
    slots_r = await client.get(
        f"/api/v1/public/providers/{barber.id}/slots",
        params={"date": target_date.isoformat(), "service_id": svc.id},
    )
    slots = slots_r.json()["slots"]

    # Book 1 with 077... format, Book 2 with +96277... format (same phone!)
    r1 = await client.post(
        "/api/v1/bookings",
        json={
            "provider_id": barber.id,
            "service_id": svc.id,
            "appointment_date": target_date.isoformat(),
            "start_time": slots[0]["start_time"],
            "customer_name": "عدي",
            "customer_phone": "0771234567",
        },
    )
    assert r1.status_code == 201
    ref1 = r1.json()["booking_reference"]

    r2 = await client.post(
        "/api/v1/bookings",
        json={
            "provider_id": barber.id,
            "service_id": svc.id,
            "appointment_date": target_date.isoformat(),
            "start_time": slots[1]["start_time"],
            "customer_name": "عدي",
            "customer_phone": "+962771234567",
        },
    )
    assert r2.status_code == 201

    # 3rd active booking on same day at same provider must fail with 429
    r3 = await client.post(
        "/api/v1/bookings",
        json={
            "provider_id": barber.id,
            "service_id": svc.id,
            "appointment_date": target_date.isoformat(),
            "start_time": slots[2]["start_time"],
            "customer_name": "عدي",
            "customer_phone": "0771234567",
        },
    )
    assert r3.status_code == 429

    # Lookup works with either phone format or reference-only
    lookup = await client.get("/api/v1/bookings/lookup", params={"reference": ref1, "phone": "+962771234567"})
    assert lookup.status_code == 200
    assert lookup.json()["booking_reference"] == ref1
    lookup_ref_only = await client.get("/api/v1/bookings/lookup", params={"reference": ref1})
    assert lookup_ref_only.status_code == 200
    assert lookup_ref_only.json()["booking_reference"] == ref1

    # Invalid prefix rejected
    bad_phone = await client.post(
        "/api/v1/bookings",
        json={
            "provider_id": barber.id,
            "service_id": svc.id,
            "appointment_date": target_date.isoformat(),
            "start_time": slots[3]["start_time"],
            "customer_name": "عدي",
            "customer_phone": "0751234567",
        },
    )
    assert bad_phone.status_code == 422


@pytest.mark.asyncio
async def test_reschedule_cancel_window_and_verified_review(
    client: httpx.AsyncClient, db_session: AsyncSession
) -> None:
    shifa = (
        await db_session.execute(select(Provider).where(Provider.slug == "al-shifa-clinics-khalda"))
    ).scalar_one()
    svc = (
        await db_session.execute(select(Service).where(Service.provider_id == shifa.id).limit(1))
    ).scalar_one()

    target_date = next_workday(8)
    slots = (
        await client.get(
            f"/api/v1/public/providers/{shifa.id}/slots",
            params={"date": target_date.isoformat(), "service_id": svc.id},
        )
    ).json()["slots"]

    # Create booking
    created = await client.post(
        "/api/v1/bookings",
        json={
            "provider_id": shifa.id,
            "service_id": svc.id,
            "appointment_date": target_date.isoformat(),
            "start_time": slots[0]["start_time"],
            "customer_name": "مؤمن المجالي",
            "customer_phone": "0799887766",
        },
    )
    assert created.status_code == 201
    ref = created.json()["booking_reference"]

    # Reschedule to slot 2
    resched = await client.patch(
        f"/api/v1/bookings/{ref}/reschedule",
        json={
            "phone": "0799887766",
            "appointment_date": target_date.isoformat(),
            "start_time": slots[2]["start_time"],
        },
    )
    assert resched.status_code == 200
    assert resched.json()["start_time"] == slots[2]["start_time"]

    # Cannot review before completed
    early_review = await client.post(
        f"/api/v1/bookings/{ref}/review",
        json={"phone": "0799887766", "rating": 5, "comment": "ممتاز"},
    )
    assert early_review.status_code == 400

    # Cancel far in advance succeeds & creates notification outbox entry
    cancelled = await client.patch(
        f"/api/v1/bookings/{ref}/cancel",
        json={"phone": "0799887766", "reason": "تضارب بالوقت"},
    )
    assert cancelled.status_code == 200
    assert cancelled.json()["status"] == "cancelled_by_customer"

    # Cancellation window enforcement: place a near-term appointment within 1 hour of now
    near_dt = datetime.now(AMMAN_TZ) + timedelta(minutes=30)
    near_appt = Appointment(
        booking_reference="MWD-2026-88881",
        provider_id=shifa.id,
        resource_id=created.json()["resource_id"],
        service_id=svc.id,
        customer_name="سالم",
        customer_phone="+962791234500",
        appointment_date=near_dt.date(),
        start_time=near_dt.time().replace(second=0, microsecond=0),
        end_time=(near_dt + timedelta(minutes=30)).time().replace(second=0, microsecond=0),
        total_duration_minutes=30,
        price_jod=25.0,
        status=AppointmentStatus.CONFIRMED.value,
        source="web",
    )
    db_session.add(near_appt)
    await db_session.commit()

    late_cancel = await client.patch(
        "/api/v1/bookings/MWD-2026-88881/cancel",
        json={"phone": "0791234500", "reason": "متأخر"},
    )
    assert late_cancel.status_code == 400
    assert late_cancel.json()["error"]["code"] == "CANCELLATION_WINDOW_PASSED"

    # Verify notification outbox recorded booking_created, booking_rescheduled, booking_cancelled
    notifs = (
        await db_session.execute(
            select(NotificationOutbox).where(NotificationOutbox.recipient_phone == "+962799887766")
        )
    ).scalars().all()
    events = {n.event_type for n in notifs}
    assert {"booking_created", "booking_rescheduled", "booking_cancelled"}.issubset(events)
