# Human Tanker Gameplay Tests

Repeatable RimWorld 1.7 live gameplay test suite driven via [RimBridgeServer](https://github.com/pardeike/RimBridgeServer) and the shared `RimTestHarness` runner.

## Prerequisites

- RimWorld 1.7 with **Harmony 3** (`brrainz.harmony`), **RimBridgeServer** (`brrainz.rimbridgeserver`), and **Human Tanker** (`ashtacore.humantanker`) installed.
- `RimTestHarness` checked out locally (set `RIM_TEST_HARNESS_DIR`, or use the default `D:/Programming/RimWorld-Modding/RimTestHarness`) with `RimTestHarness.BridgeTools.dll` installed and base saves generated (`python scripts/generate_base_saves.py`).

## Run Baseline (Core + Harmony + Human Tanker)

```powershell
$harness = if ($env:RIM_TEST_HARNESS_DIR) { $env:RIM_TEST_HARNESS_DIR } else { "D:/Programming/RimWorld-Modding/RimTestHarness" }
python "$harness/runner/run_suite.py" --suite (Resolve-Path "GameplayTests/suite.py").Path
```

## Run Coexistence / DLC Matrix

```powershell
$harness = if ($env:RIM_TEST_HARNESS_DIR) { $env:RIM_TEST_HARNESS_DIR } else { "D:/Programming/RimWorld-Modding/RimTestHarness" }
python "$harness/runner/run_suite.py" --suite (Resolve-Path "GameplayTests/suite.py").Path --extra-mods "ashtacore.optimalweapons,ashtacore.optimalpower,ashtacore.optimalhunting,ludeon.rimworld.biotech"
```

Exits `0` when all scenarios pass with `0` red errors, and writes `results.json`, `junit.xml`, and `summary.md` under `RimTestHarness/runs/`.
