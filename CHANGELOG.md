# Changelog

All notable changes to **Human Tanker** will be documented in this file.

## [Unreleased]

## [0.5.0] - 2026-12-31

### Added
- Core **Basic Liquid Tank** (*Prosthetics*, `10 L`) and **Dual Liquid Tank** (*Bionics*, `20 L`, Left/Right Kidney surgery with intact kidney harvesting or missing-slot reuse, blocked at zero kidneys).
- Five stackable stomach tank attachments: **Auto-Feed Module**, **Fermentation Module** (`Wort → Beer` + VEF `ItemProcessor` / Processor Framework modded alcohols), **Refrigeration Unit** (`+9°C` comfy temp shift), **Compression Valve** (`2×` capacity, `1.35×` chemfuel blast), and **Multi-Feeder Manifold** (`3` simultaneous direct-feed ports, `2` while working, `2.5×` feeding speed, drafted-tanker combat protection).
- Custom **`ITab_TankStorage`** tab (Chamber A/B filters, chamber linking, capacity limit %, chilled PipeNet toggle, `Vent tank` gizmo) designed for clean **Stack Gap**, **Adaptive Storage Framework / Neat Storage**, and **RimHUD** coexistence.
- Smart bulk liquid hauling, zero-delay milking/chemfuel capture, **`1.75×`** direct tank refueling, pressurized live colored Bezier hose rendering, living storage vat drawing, and optional dedicated **Tank Fill / Dispense** work columns.
- **Caravan packing & forecasting**: liquids auto-fill compatible tankers first (`50%` tank mass) with accurate Form-Caravan speed, carrying capacity, and Days of Food projections (including companion food reserves).
- Explosive **Chemfuel** tank detonation on stomach/kidney projectile hits with scaled fire blast, bone shrapnel, and full corpse organ/implant destruction for post-mortem harvesting mod compatibility.
- Zero-hard-dependency soft integrations for **VEF PipeSystem**, **Vanilla Nutrient Paste Expanded (VENP)**, **Equal Milking**, **Prison Expanded**, **Prisoners Are Not Swines**, **Prisoner Realism**, and **OptimalWork**.
- Full **Mod Settings** menu (capacities, movement/carry curves, caravan mass factor, blast scaling, fermentation duration, mood thought toggle, work types, debug logging).
- `O(1)` static tanker registry, narrowed WorkGiver scans, and hot-path TPS optimizations.
- Release-grade Steam Workshop page ([`docs/STEAM_WORKSHOP.bbcode`](docs/STEAM_WORKSHOP.bbcode)), [`README.md`](README.md), [`HumanTanker/About/Preview.png`](HumanTanker/About/Preview.png), RimWorld-UI infographics, live screenshots, and animated GIFs in `docs/workshop/`.
