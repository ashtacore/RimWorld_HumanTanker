"""Repeatable RimWorld 1.7 gameplay test suite for Human Tanker."""

from __future__ import annotations

from runner.gabp_client import GabpClient
from runner.harness import play_ticks

SUITE_NAME = "human_tanker"
MODS = ["ashtacore.humantanker"]


def _load_early(client: GabpClient) -> tuple[int, int]:
    client.tool_payload(
        "rimworld/load_game_ready",
        {
            "saveName": "early_colony",
            "readiness": "playable",
            "pauseIfNeeded": True,
            "ignoreModCompatibility": True,
        },
    )
    # Remove loose survival meals on the map so Auto-Feed and direct-feeding tests cannot confound with floor meals
    client.tool_payload("harness/destroy_thing", {"defName": "MealSurvivalPack"})
    alice = client.tool_payload("harness/configure_pawn", {"pawnName": "Alice", "healAll": True, "dressBasic": True})
    return int(alice["x"]), int(alice["z"])


def scenario_basic_tank_and_compression_valve(client: GabpClient) -> dict:
    """Installing HumanTanker_BasicTank gives 10 L capacity; enabling Compression Valve doubles it to 20 L."""
    _load_early(client)
    client.tool_payload(
        "harness/add_hediff",
        {"pawnName": "Alice", "hediffDefName": "HumanTanker_BasicTank", "bodyPartDefName": "Stomach"},
    )
    base_state = client.tool_payload("humantanker/get_tank_state", {"pawnName": "Alice"})
    assert abs(float(base_state["totalCapacityLiters"]) - 10.0) < 0.01, (
        f"Expected BasicTank capacity 10.0 L, got {base_state['totalCapacityLiters']}"
    )

    comp_state = client.tool_payload(
        "humantanker/set_tank_attachments",
        {"pawnName": "Alice", "compressionValve": True},
    )
    assert comp_state.get("hasCompressionValve") is True
    assert abs(float(comp_state["totalCapacityLiters"]) - 20.0) < 0.01, (
        f"Expected CompressionValve capacity 20.0 L, got {comp_state['totalCapacityLiters']}"
    )
    play_ticks(client, min_ticks=300, speed="Superfast", chunk_ms=2500)
    return {
        "baseCapacityL": base_state["totalCapacityLiters"],
        "compressedCapacityL": comp_state["totalCapacityLiters"],
    }


def scenario_autofeed_feeds_hungry_tanker(client: GabpClient) -> dict:
    """Auto-Feed module automatically consumes stored Milk when food need drops below 30%."""
    _load_early(client)
    client.tool_payload(
        "harness/add_hediff",
        {"pawnName": "Alice", "hediffDefName": "HumanTanker_BasicTank", "bodyPartDefName": "Stomach"},
    )
    client.tool_payload("humantanker/set_tank_attachments", {"pawnName": "Alice", "autoFeed": True})
    fill_res = client.tool_payload("humantanker/fill_tank", {"pawnName": "Alice", "thingDefName": "Milk", "count": 40})
    liters_before = float(fill_res["storedLiters"])
    assert liters_before > 0.0, f"Expected Milk stored in tank, got {fill_res}"

    client.tool_payload("harness/set_need", {"pawnName": "Alice", "needDefName": "Food", "levelPct": 0.20})
    res = play_ticks(client, min_ticks=400, speed="Superfast", chunk_ms=3000)

    after = client.tool_payload("humantanker/get_tank_state", {"pawnName": "Alice"})
    food_after = float(after.get("foodPct") or 0.0)
    liters_after = float(after.get("storedLiters") or 0.0)
    assert food_after > 0.30, f"Expected Auto-Feed to raise Alice's food > 0.30, got {food_after:.3f} (state={after})"
    assert liters_after < liters_before, f"Expected tank storedLiters to decrease from {liters_before}, got {liters_after}"
    return {
        "foodAfter": round(food_after, 3),
        "litersBefore": round(liters_before, 2),
        "litersAfter": round(liters_after, 2),
        "advancedTicks": res["advancedTicks"],
    }


def scenario_fermentation_advances_wort(client: GabpClient) -> dict:
    """Fermentation module advances FermentationProgressA when holding Wort."""
    _load_early(client)
    client.tool_payload(
        "harness/add_hediff",
        {"pawnName": "Alice", "hediffDefName": "HumanTanker_BasicTank", "bodyPartDefName": "Stomach"},
    )
    client.tool_payload("humantanker/set_tank_attachments", {"pawnName": "Alice", "fermentation": True})
    fill_res = client.tool_payload("humantanker/fill_tank", {"pawnName": "Alice", "thingDefName": "Wort", "count": 20})
    assert float(fill_res["storedLiters"]) > 0.0, f"Expected Wort stored in tank, got {fill_res}"

    before = client.tool_payload("humantanker/get_tank_state", {"pawnName": "Alice"})
    prog_before = float(before.get("fermentationProgressA") or 0.0)

    res = play_ticks(client, min_ticks=600, speed="Superfast", chunk_ms=3500)

    after = client.tool_payload("humantanker/get_tank_state", {"pawnName": "Alice"})
    prog_after = float(after.get("fermentationProgressA") or 0.0)
    assert prog_after > prog_before, (
        f"Expected FermentationProgressA to advance above {prog_before}, got {prog_after} (state={after})"
    )
    return {
        "progressBefore": round(prog_before, 6),
        "progressAfter": round(prog_after, 6),
        "advancedTicks": res["advancedTicks"],
    }


def scenario_direct_pressurized_feeding_from_tanker(client: GabpClient) -> dict:
    """Hungry colonists (Bob, Cara) simultaneously drink from Alice's Multi-Feeder Milk tank."""
    cx, cz = _load_early(client)
    client.tool_payload(
        "harness/configure_pawn",
        {"pawnName": "Alice", "teleportX": cx, "teleportZ": cz},
    )
    client.tool_payload(
        "harness/add_hediff",
        {"pawnName": "Alice", "hediffDefName": "HumanTanker_BasicTank", "bodyPartDefName": "Stomach"},
    )
    attach_res = client.tool_payload("humantanker/set_tank_attachments", {"pawnName": "Alice", "multiFeeder": True})
    assert attach_res.get("hasMultiFeeder") is True, f"Expected hasMultiFeeder=True, got {attach_res}"
    fill_res = client.tool_payload("humantanker/fill_tank", {"pawnName": "Alice", "thingDefName": "Milk", "count": 60})
    liters_before = float(fill_res["storedLiters"])
    assert liters_before > 0.0, f"Expected Milk stored in Alice's tank, got {fill_res}"

    for idx, hungry in enumerate(("Bob", "Cara")):
        client.tool_payload("harness/set_need", {"pawnName": hungry, "needDefName": "Food", "levelPct": 0.15})
        # Teleport after lowering Food so StopAll() forces both pawns to evaluate GetFood on tick 1
        client.tool_payload(
            "harness/configure_pawn",
            {"pawnName": hungry, "teleportX": cx + 1 + idx, "teleportZ": cz},
        )

    # Poll short Fast chunks (<= 90 ticks even if focused) to observe simultaneous Multi-Feeder concurrency (>= 2 active feeders)
    max_concurrent_feeders = 0
    total_ticks = 0
    for _ in range(12):
        step = play_ticks(client, min_ticks=30, speed="Fast", chunk_ms=500)
        total_ticks += int(step["advancedTicks"])
        tstate = client.tool_payload("humantanker/get_tank_state", {"pawnName": "Alice"})
        active_ports = int(tstate.get("activeExternalFeederCount") or 0)
        bob_st = client.tool_payload("harness/get_pawn_equipment", {"pawnName": "Bob"})
        cara_st = client.tool_payload("harness/get_pawn_equipment", {"pawnName": "Cara"})
        job_count = sum(1 for st in (bob_st, cara_st) if st.get("curJob") == "HumanTanker_FeedFromTanker")
        max_concurrent_feeders = max(max_concurrent_feeders, active_ports, job_count)
        if max_concurrent_feeders >= 2:
            break

    finish = play_ticks(client, min_ticks=600, speed="Superfast", chunk_ms=3500)
    total_ticks += int(finish["advancedTicks"])

    after_tank = client.tool_payload("humantanker/get_tank_state", {"pawnName": "Alice"})
    bob = client.tool_payload("harness/get_pawn_equipment", {"pawnName": "Bob"})
    cara = client.tool_payload("harness/get_pawn_equipment", {"pawnName": "Cara"})
    liters_after = float(after_tank.get("storedLiters") or 0.0)
    bob_food = float(bob.get("foodPct") or 0.0)
    cara_food = float(cara.get("foodPct") or 0.0)

    assert max_concurrent_feeders >= 2, (
        f"Expected Multi-Feeder Manifold to allow >= 2 concurrent feeders, observed max={max_concurrent_feeders}"
    )
    assert liters_before - liters_after > 1.0, (
        f"Expected BOTH hungry colonists to drink > 1.0 L from Alice's tank (liters {liters_before} -> {liters_after}, "
        f"bobFood={bob_food:.2f}, caraFood={cara_food:.2f})"
    )
    assert bob_food > 0.30 and cara_food > 0.30, (
        f"Expected BOTH Bob and Cara to gain nutrition > 0.30 from tank (bob={bob_food:.2f}, cara={cara_food:.2f})"
    )
    return {
        "maxConcurrentFeeders": max_concurrent_feeders,
        "litersBefore": round(liters_before, 2),
        "litersAfter": round(liters_after, 2),
        "bobFood": round(bob_food, 3),
        "caraFood": round(cara_food, 3),
        "advancedTicks": total_ticks,
    }


SCENARIOS = [
    ("BasicTank capacity (10L) doubles to 20L with Compression Valve", scenario_basic_tank_and_compression_valve),
    ("Auto-Feed module consumes stored Milk when food < 30%", scenario_autofeed_feeds_hungry_tanker),
    ("Fermentation module advances Wort fermentation progress", scenario_fermentation_advances_wort),
    ("Hungry colonists simultaneously feed from Multi-Feeder Milk tanker", scenario_direct_pressurized_feeding_from_tanker),
]
