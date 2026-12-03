"""Unit & integration tests for AvailabilityEngine (days, breaks, blocks, buffers, capacity, Asia/Amman)."""

from datetime import date, datetime, time, timedelta

import pytest
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession

from app.models import BlockedPeriod, Provider, Resource, Service, WeeklySchedule
from app.services.availability import (
    AMMAN_TZ,
    AvailabilityEngine,
    get_amman_now,
    to_jordan_day_of_week,
)


def next_weekday(target_jordan_dow: int, from_date: date | None = None) -> date:
    d = (from_date or get_amman_now().date()) + timedelta(days=1)
    while to_jordan_day_of_week(d) != target_jordan_dow:
        d += timedelta(days=1)
    return d


@pytest.mark.asyncio
async def test_off_day_friday_returns_no_slots(db_session: AsyncSession) -> None:
    shifa = (
        await db_session.execute(select(Provider).where(Provider.slug == "al-shifa-clinics-khalda"))
    ).scalar_one()
    svc = (
        await db_session.execute(select(Service).where(Service.provider_id == shifa.id).limit(1))
    ).scalar_one()

    friday = next_weekday(5)  # 5 = Friday
    res = await AvailabilityEngine.get_slots(
        session=db_session,
        provider_id=shifa.id,
        service_id=svc.id,
        target_date=friday,
    )
    assert res.is_working_day is False
    assert res.slots == []


@pytest.mark.asyncio
async def test_breaks_and_blocked_periods_are_subtracted(db_session: AsyncSession) -> None:
    shifa = (
        await db_session.execute(select(Provider).where(Provider.slug == "al-shifa-clinics-khalda"))
    ).scalar_one()
    svc = (
        await db_session.execute(
            select(Service).where(Service.provider_id == shifa.id, Service.duration_minutes == 30).limit(1)
        )
    ).scalar_one()
    doc1 = (
        await db_session.execute(select(Resource).where(Resource.provider_id == shifa.id).order_by(Resource.id).limit(1))
    ).scalar_one()

    # Pick a Sunday (0) at least 7 days out to avoid seeded block
    sunday = next_weekday(0, get_amman_now().date() + timedelta(days=7))

    # Add a blocked period 10:00 -> 11:30 for doc1
    db_session.add(
        BlockedPeriod(
            provider_id=shifa.id,
            resource_id=doc1.id,
            start_datetime=datetime.combine(sunday, time(10, 0)),
            end_datetime=datetime.combine(sunday, time(11, 30)),
            reason_ar="اجتماع طبي طارئ",
        )
    )
    await db_session.commit()

    res = await AvailabilityEngine.get_slots(
        session=db_session,
        provider_id=shifa.id,
        service_id=svc.id,
        target_date=sunday,
        resource_id=doc1.id,
    )
    assert res.is_working_day is True
    starts = {s.start_time for s in res.slots}

    # Seeded break on Shifa is 13:30-14:15; 13:30 or 14:00 must never appear
    assert time(13, 30) not in starts
    assert time(14, 0) not in starts
    # Blocked period 10:00-11:30 must exclude 10:00, 10:30, 11:00
    assert time(10, 0) not in starts
    assert time(10, 30) not in starts
    assert time(11, 0) not in starts
    # 09:00 and 11:30 should be available
    assert time(9, 0) in starts
    assert time(11, 30) in starts


@pytest.mark.asyncio
async def test_asia_amman_past_time_filtering_for_today(db_session: AsyncSession) -> None:
    shifa = (
        await db_session.execute(select(Provider).where(Provider.slug == "al-shifa-clinics-khalda"))
    ).scalar_one()
    svc = (
        await db_session.execute(
            select(Service).where(Service.provider_id == shifa.id, Service.duration_minutes == 30).limit(1)
        )
    ).scalar_one()

    sunday = next_weekday(0, get_amman_now().date() + timedelta(days=1))
    # Simulate current Amman time = 11:15 AM on that Sunday
    simulated_now = datetime.combine(sunday, time(11, 15), tzinfo=AMMAN_TZ)

    res = await AvailabilityEngine.get_slots(
        session=db_session,
        provider_id=shifa.id,
        service_id=svc.id,
        target_date=sunday,
        now_override=simulated_now,
    )
    assert len(res.slots) > 0
    for sl in res.slots:
        assert sl.start_time > time(11, 15)


@pytest.mark.asyncio
async def test_resource_schedule_override_overrides_provider_default(db_session: AsyncSession) -> None:
    shifa = (
        await db_session.execute(select(Provider).where(Provider.slug == "al-shifa-clinics-khalda"))
    ).scalar_one()
    svc = (
        await db_session.execute(
            select(Service).where(Service.provider_id == shifa.id, Service.duration_minutes == 30).limit(1)
        )
    ).scalar_one()
    doc1 = (
        await db_session.execute(select(Resource).where(Resource.provider_id == shifa.id).order_by(Resource.id).limit(1))
    ).scalar_one()

    monday = next_weekday(1, get_amman_now().date() + timedelta(days=7))
    # Override Monday for doc1 to only 15:00-17:00
    db_session.add(
        WeeklySchedule(
            provider_id=shifa.id,
            resource_id=doc1.id,
            day_of_week=1,
            start_time=time(15, 0),
            end_time=time(17, 0),
            is_working_day=True,
        )
    )
    await db_session.commit()

    res = await AvailabilityEngine.get_slots(
        session=db_session,
        provider_id=shifa.id,
        service_id=svc.id,
        target_date=monday,
        resource_id=doc1.id,
    )
    starts = [s.start_time for s in res.slots]
    assert all(st >= time(15, 0) and st < time(17, 0) for st in starts)
    assert time(9, 0) not in starts
