# Human Tanker

A **RimWorld 1.7** mod that lets colonists and prisoners serve as living liquid storage tanks—carrying chemfuel, milk, nutrient paste, wort/beer, hemogen, and other storable fluids directly inside cybernetic stomach implants, with soft integrations for popular plumbing, milking, and prisoner-work mods.

Track active roadmap tasks and progress on the [Human Tanker GitHub Project](https://github.com/users/ashtacore/projects/11) and [Issues](https://github.com/ashtacore/RimWorld_HumanTanker/issues).

## Features (Planned)

### Implants & Modular Attachments
- **Basic Tank** *(Prosthetics)*: Installed on the `Stomach` (replacing part of the digestive cavity). Uses a mass/volume capacity model (Liters) so fluids like Chemfuel, Milk, Nutrient Paste, Wort, Beer, and Hemogen scale naturally. Lowers non-autofeed nutrition efficiency by 15% and adjusts movement speed dynamically by fill percentage (`+15%` empty → `-40%` full by default, all configurable).
- **Dual Tank** *(Bionics)*: Doubles capacity with two independent chambers (or linked for 2× of a single fluid). Offered as **Left Kidney** or **Right Kidney** surgery options—occupies an already-missing kidney slot or cleanly harvests the natural kidney for reuse (blocked if removing it would leave zero kidneys).
- **Auto-Feed Module**: Automatically feeds the pawn from nutritious tank contents as needed, bypassing the `-15%` feeding efficiency penalty while preserving `CompIngredients` and ideology rules.
- **Refrigeration Unit**: Prevents perishable tank contents from rotting at the cost of shifting the pawn's comfortable temperature band upward (requiring warmer rooms/gear).
- **Compression Valve**: Doubles tank capacity by compressing stored fluids into a high-pressure state (with optional amplified chemfuel explosion scaling).
- **Fermentation Module**: Regulates internal fermentation conditions so stored `Wort` ferments into `Beer` (and supports data-driven fermentable fluids).

### Storage, Jobs & Living Logistics
- **Custom Tank Storage Tab (`ITab_TankStorage`)**: Manage allowed fluids, priority, capacity % slider, and Dual Tank chamber linking directly on the pawn—designed for clean compatibility with **Stack Gap** and **Adaptive Storage Framework / Neat Storage**.
- **Zero-Waste Filling & Bulk Hauling**: Chemfuel crafting and animal/humanlike milking route fluids directly into the tank with no extra animation delay. Multi-pickup hauling lets tankers fill up before crossing the map to higher-priority storage, and chemfuel tankers refuel generators/benches faster directly from their tank.
- **Emergency Vent & Living Storage Vat**: Dump tank contents rapidly via a gizmo, or let colonists/wardens draw fluids directly from a stationary or prisoner tanker.
- **Explosive Chemfuel Risk**: Projectile hits to the `Stomach` (or Dual Tank's occupied `Kidney` slot) detonate stored chemfuel with scaled blast + bone shrapnel, destroying all body parts and prosthetics on death for clean post-mortem harvesting mod compatibility.
- **Optional Mood Flavor**: Default-on (configurable) mood thought—slight penalty for standard pawns, bonus for Body Modders / Transhumanists.

### Mod Integrations (Zero Hard Dependencies Beyond Harmony 3)
- **Vanilla Nutrient Paste Expanded (VENP) & VEF `PipeSystem`**: Fill from and pump back into `VNPE_NutrientPasteNet` via Drippers, Taps, and Vats with anti-thrashing cooldowns and anti-spoilage guards for unrefrigerated tankers.
- **Equal Milking**: Direct-to-tank capture during `CompEquallyMilkable.Gathered` plus `EM_MilkNet` / `EM_HumanMilkNet` container & tap integration.
- **Prisoner Work**: Top-priority prisoner tanker ThinkTree node compatible with **Prisoners Are Not Swines** and **Prisoner Realism** (respecting door-access rules).
- **OptimalWork**: Soft-preference compatibility for matched tankers without overriding player work priorities.

## Planned Repository Layout

- `HumanTanker/` — RimWorld 1.7 mod output (`About/About.xml`, `Assemblies/HumanTanker.dll`, `Defs/`, `Patches/`, `Textures/`).
- `Source/` — C# (`net10.0`, Harmony 3) mod source with pure domain logic decoupled from RimWorld runtime hooks.
- `Tests/` — `net10.0` console test suite covering capacity/mass math, movement curves, dual-slot allocation, bulk-haul planning, anti-thrashing/anti-spoilage rules, fermentation, and explosion scaling.

## Build and Test

- Requires **RimWorld 1.7**, **Harmony 3**, and **.NET 10 SDK**.
- Default paths can be overridden with MSBuild properties `RimWorldDir` and `HarmonyDir`.

```powershell
dotnet build Source/HumanTanker.csproj -c Release
dotnet run --project Tests/HumanTanker.Tests.csproj -c Release
```

## License

Released under the [MIT License](LICENSE). See [CONTRIBUTING.md](CONTRIBUTING.md) for contribution guidelines.
