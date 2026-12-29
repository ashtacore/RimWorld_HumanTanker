# Development Rules

## Default Context

This repository contains **Human Tanker**, a RimWorld 1.7 mod (`net10.0`, Harmony 3) that lets colonists and prisoners serve as living liquid storage tanks with modular implant upgrades and soft integrations for plumbing, milking, storage, and prisoner-work mods.

### Repository Structure

| Path | Description |
| --- | --- |
| `HumanTanker/` | RimWorld 1.7 mod output (`About/About.xml`, `Defs/`, `Patches/`, `Textures/`, build output in `Assemblies/` — gitignored) |
| `Source/` | C# mod project (`HumanTanker.csproj`), split into pure domain logic and thin RimWorld/Harmony integration |
| `Tests/` | Standalone `net10.0` console test runner (`HumanTanker.Tests.csproj`) that links pure logic files from `Source/` |
| `README.md` | User-facing overview, mechanics summary, and build/test instructions |
| `CONTRIBUTING.md` | Contribution, issue, and PR guidelines |

**No `MOD-PLAN.md` in repo:** Roadmap planning, milestone breakdowns, and task tracking live exclusively in GitHub Issues and the [Human Tanker GitHub Project](https://github.com/users/ashtacore/projects/11), with high-level user-facing documentation in `README.md`.

## GitHub & Project Workflow

All non-trivial work is driven by GitHub Issues tracked on the **Human Tanker** GitHub Project (`https://github.com/users/ashtacore/projects/11`):

- **Plan in Issues, not repo plan files:** Divide work into focused GitHub Issues linked to the Human Tanker Project board before implementing features.
- **Branch & PR discipline:** Create focused branches from `main` linked to the target issue (`gh issue develop <issue> --name <branch>`). Keep each PR scoped to its issue.
- **Project status:** Move issues across the project board (`Todo` → `In Progress` → `Done`) as work progresses and merges.
- **External actions & confirmations:**
  - Before posting a public comment or opening an issue on a third-party/upstream repo, confirm target and text first.
  - On this repository (`ashtacore/RimWorld_HumanTanker`), follow `CONTRIBUTING.md`: every PR must reference its linked issue, summarize the change, report build/test verification, and note any untested RimWorld/mod combinations.
  - Never merge PRs to `main`, delete remote branches, or force-push shared history without explicit maintainer approval.

## Architecture & RimWorld Mod Rules

### Keep Domain Logic Pure and Testable

- **Strict separation of concerns:** Tank volume/mass capacity math, movement-speed curve interpolation, dual-chamber allocation, fermentation progress, bulk-haul batching, anti-thrashing/anti-spoilage decisions, and chemfuel explosion scaling MUST live in pure C# classes with **zero dependency on `Verse`, `RimWorld`, or `UnityEngine`**.
- **Thin RimWorld adapter layer:** `HediffComp`s, `IStoreSettingsParent`, `ITab_TankStorage`, `JobDriver`s, `ThinkNode_JobGiver`s, Harmony 3 patches, `ModSettings` UI, hose rendering, and save-state (`Scribe_*`) map RimWorld game objects into pure domain snapshots and apply planned actions back to the game.
- **Data-driven liquid support:** Derive tank volume consumption from item `BaseMass` (Liters) and filter eligibility from configurable liquid categories/properties rather than hardcoding narrow item lists—so vanilla (`Chemfuel`, `Milk`, `MealNutrientPaste`, `Beer`, `Wort`), Biotech (`HemogenPack`), and modded liquids work naturally.

### Non-Disruption & Compatibility Invariants

- **Zero hard mod dependencies beyond Harmony 3:** All integrations (**VEF `PipeSystem`**, **VENP**, **Equal Milking**, **OptimalWork**, **Prisoners Are Not Swines**, **Prisoner Realism**) must be soft/optional and fail-safe when absent.
- **Never override player intent:** Never interrupt or replace `job.playerForced` jobs, drafted pawns, mental states, or combat/emergency jobs (firefighting, tending, rescue). Never intercept eating a meal (`JobDriver_Ingest`) into the tank.
- **Custom `ITab_TankStorage` & Stack Gap / ASF compatibility:**
  - Implement pawn tank storage via vanilla `IStoreSettingsParent` and a custom `ITab` class in `HumanTanker.dll` (do **not** depend on Adaptive Storage Framework).
  - Keeping the tab class in `HumanTanker.dll` ensures **Stack Gap** (`PatchFillTab.Prefix` assembly check) does not inject its stack slider onto tanker pawns.
  - Verify coexistence with **Adaptive Storage Framework** and **[sbz] Neat Storage** in-game.
- **Anatomy & surgery safety:**
  - Base tanks install on `Stomach` (vanilla RimWorld has no `Intestines` body part).
  - Dual Tank offers **Left Kidney** and **Right Kidney** surgery options: it may occupy an already-missing kidney slot, harvests an intact chosen kidney for reuse on success, and blocks surgery if removing that kidney would leave the pawn with zero kidneys.
- **Prisoner mod compatibility:**
  - Insert `JobGiver_PrisonerTankWork` via `PatchOperationInsert` (`Append`) right after `SatisfyingNeeds` inside `ThinkNode_ConditionalPrisoner` (with optional `<loadAfter>` for `Prisoners Are Not Swines` and `Prisoner Realism`).
  - Always check `pawn.CanReach(..., PathEndMode.Touch, Danger.Some)` so `Prisoner Realism`'s `DoorAccessIndex` door restrictions are respected without job fail-loops. Never mutate `Pawn_WorkSettings`, `Room.IsPrisonCell`, or `Building_Door.PawnCanOpen`.
- **Plumbing & milking safety:**
  - Use live `PipeNet.CurrentStored()` and `PipeNet.AvailableCapacity` with `DistributeAmongStorage(..., allowOverflow: false)` and per-net cooldown/hysteresis to prevent fill/dispense thrashing.
  - Never allow unrefrigerated tankers to passively pull from powered/refrigerated PipeNets (preventing Grinder-triggered mass spoilage) unless explicitly toggled or pulling on-demand for immediate dispensing.
  - Exclude `VNPE_NutrientPasteFeeder` as a pump-back target (`CompConvertToThing` re-ejects paste onto the floor).
  - When intercepting `CompMilkable.Gathered` / `CompEquallyMilkable.Gathered`, always allow `Drain()` to execute and let overflow drop normally so animals/pawns never lock at 100% fullness.
- **Post-mortem harvesting compatibility:**
  - On chemfuel tank detonation, destroy every body part and remove/destroy every prosthetic/implant on the corpse so post-mortem organ harvesting mods find nothing salvageable.
- **OptimalWork compatibility:**
  - Never mutate `Pawn_WorkSettings` priorities or install a competing `JobGiver_Work.TryIssueJobPackage` prefix that hijacks `OptimalWork` dispatch. Use lightweight soft-deferral on vanilla `WorkGiver`s only when an idle matched tanker with equal-or-higher player priority is nearby.

## Code Quality & Central Utilities

- Target **`net10.0`** with `<Nullable>enable</Nullable>` and clean compiler warnings.
- **Search before writing helpers:** Reuse existing domain calculators, liquid-eligibility predicates, and tank-capacity helpers rather than duplicating checks across `HediffComp`, `ITab`, `WorkGiver`, and `JobDriver` code.
- **TPS & allocation hygiene:** RimWorld runs on a single main thread at 60+ TPS. Avoid per-tick LINQ allocations, full-map scans on every tick, or repeated `StatExtension.GetStatValue` calls in hot loops. Gate visual hose rendering on `Event.current?.type == EventType.Repaint` / map draw hooks with zero added toil duration.
- **Logging:** Do not spam `Log.Message` on normal ticks. Gate diagnostic output behind a debug-logging mod setting; reserve `Log.Warning` / `Log.Error` for real failures or invalid state.
- **No swallowed failures:** Do not add empty `catch` blocks that hide Harmony patch errors, null `Def` mismatches, or save/load (`ExposeData`) bugs.

## Commands

- **Build mod (Release):**
  ```powershell
  dotnet build Source/HumanTanker.csproj -c Release
  ```
- **Run unit tests (Release):**
  ```powershell
  dotnet run --project Tests/HumanTanker.Tests.csproj -c Release
  ```
- Override local game/Harmony locations when needed:
  ```powershell
  dotnet build Source/HumanTanker.csproj -c Release -p:RimWorldDir="C:/Path/To/RimWorld" -p:HarmonyDir="C:/Path/To/Harmony/1.7/Assemblies"
  ```
- **Never commit** `HumanTanker/Assemblies/`, `bin/`, `obj/`, RimWorld DLLs, saves (`*.rws`), or logs (`*.log`).
- Never commit unless explicitly asked or working within an authorized implementation batch.

## Testing Guidance

Test the contract the system exposes — not internal wiring.

- Every test in `Tests/` must defend one **concrete, externally observable contract**: liter/mass capacity conversion, movement-speed curve interpolation, dual-chamber allocation & linking, kidney-eligibility rules, fermentation progression, bulk-haul batching, anti-thrashing/anti-spoilage guards, or chemfuel explosion scaling. If you cannot name the failure mode a test catches, do not add it.
- **No static echoes or source-grepping:** Never write tests that echo literals or read `.cs` files as text. Test runtime behavior and observable outputs deterministically with no shared mutable static state.

## Changelog & Releases

Once releases begin, maintain `CHANGELOG.md` under `## [Unreleased]` with brief, one-line, user-facing entries grouped under `### Added`, `### Changed`, `### Fixed`, and `### Removed`:

- Link internal issue fixes: `Fixed VENP dripper pump-back thrashing ([#12](https://github.com/ashtacore/RimWorld_HumanTanker/issues/12))`.
- Link external PRs with contributor credit: `Added custom liquid whitelist presets ([#34](https://github.com/ashtacore/RimWorld_HumanTanker/pull/34) by [@username](https://github.com/username))`.
- Never rewrite already-released sections.
