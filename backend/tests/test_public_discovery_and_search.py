"""Tests for Jordan locations, cascading areas, categories, and multi-filter provider search."""

import httpx
import pytest


@pytest.mark.asyncio
async def test_locations_and_categories_cover_jordan(client: httpx.AsyncClient) -> None:
    locs_r = await client.get("/api/v1/public/locations")
    assert locs_r.status_code == 200
    govs = locs_r.json()
    assert len(govs) == 12
    total_areas = sum(len(g["areas"]) for g in govs)
    assert total_areas >= 25

    cats_r = await client.get("/api/v1/public/categories")
    assert cats_r.status_code == 200
    cats = cats_r.json()
    assert len(cats) == 6
    assert any(c["slug"] == "medical-labs" and c["requires_prep_instructions"] for c in cats)


@pytest.mark.asyncio
async def test_multi_filter_provider_search(client: httpx.AsyncClient) -> None:
    locs = (await client.get("/api/v1/public/locations")).json()
    zarqa = next(g for g in locs if g["slug"] == "zarqa")
    new_zarqa = next(a for a in zarqa["areas"] if a["slug"] == "new-zarqa")

    # Filter Zarqa + New Zarqa + Barbershops
    r = await client.get(
        "/api/v1/public/providers",
        params={
            "governorate_id": zarqa["id"],
            "area_id": new_zarqa["id"],
            "category_slug": "barbershops",
        },
    )
    assert r.status_code == 200
    items = r.json()["items"]
    assert len(items) == 1
    assert items[0]["slug"] == "elite-barbershop-new-zarqa"
    assert items[0]["next_available"] is not None

    # Keyword search by Arabic service name ("هايبرد")
    r_kw = await client.get("/api/v1/public/providers", params={"q": "هايبرد"})
    assert r_kw.status_code == 200
    slugs = [p["slug"] for p in r_kw.json()["items"]]
    assert "al-mohtarif-auto-autostrad" in slugs

    # Provider detail + next available
    detail_r = await client.get("/api/v1/public/providers/al-shifa-clinics-khalda")
    assert detail_r.status_code == 200
    detail = detail_r.json()
    assert len(detail["services"]) >= 3
    assert len(detail["resources"]) >= 2
    assert len(detail["reviews"]) >= 1
