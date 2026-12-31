<p align="center">
  <img src="HumanTanker/About/Preview.png" alt="Human Tanker — RimWorld 1.7 Mod Preview" width="900">
</p>

# Human Tanker

**Turn colonists and prisoners into living, pressurized liquid storage tanks.**

Why haul chemfuel, milk, nutrient paste, wort, beer, or hemogen one awkward armload at a time when your colonists have perfectly good abdominal cavities going to waste? **Human Tanker** adds cybernetic stomach reservoirs, five stackable bionic/prosthetic attachments, live pressurized hose transfers, caravan packing forecasts, and zero-dependency soft integrations for popular RimWorld 1.7 plumbing, milking, storage, and prisoner mods.

> **RimWorld 1.7** · Requires only **Harmony** · Safe to add mid-save · Ready-to-paste Steam BBCode in [`docs/STEAM_WORKSHOP.bbcode`](docs/STEAM_WORKSHOP.bbcode)

---

## Getting Started (3 Steps)

1. **Research** `Prosthetics` (Basic Tank, Auto-Feed, Fermentation) or `Bionics` (Dual Tank, Refrigeration, Compression Valve, Multi-Feeder Manifold).
2. **Craft & Install** a tank at a Machining Table or Fabrication Bench, then install it on a colonist's or prisoner's **Stomach** (Dual Tank also lets you choose **Left** or **Right Kidney**).
3. **Configure** allowed liquids, priority, capacity limit %, and Dual Tank chamber linking in the pawn's new **Tank** tab.

---

## Implants & Modular Attachments

<p align="center">
  <img src="docs/workshop/infographic-implants.png" alt="Human Tanker Implants and Modular Attachments" width="880">
</p>

- **Basic Liquid Tank *(Prosthetics)*** — `10 L` stomach reservoir (`1 kg = 1 L`). Works with vanilla, Biotech, and modded liquids automatically by mass/properties.
- **Dual Liquid Tank *(Bionics)*** — `20 L` twin-chamber reservoir occupying the stomach and one kidney cavity. Store two separate fluids or link chambers for `2×` of one fluid. Surgery cleanly harvests an intact chosen kidney for reuse—or occupies an already-missing kidney slot (blocked if it would leave zero kidneys).
- **Five Stackable Tank Attachments:**
  - **Auto-Feed Module *(Prosthetics)*** — Automatically digests nutritious tank liquids (and Hemogen) at `30%` need, bypassing the tank's `-15%` non-autofeed nutrition penalty while respecting ideology and meal preferences.
  - **Fermentation Module *(Prosthetics)*** — Ferments `Wort → Beer` inside the host in `6 days`, plus VEF `PipeSystem` and Processor Framework modded alcohols automatically.
  - **Refrigeration Unit *(Bionics)*** — Completely stops perishable tank fluids from rotting at the cost of shifting the host's comfortable temperature band `+9°C` warmer.
  - **Compression Valve *(Bionics)*** — Doubles capacity (`20 L` Basic / `40 L` Dual), with an amplified `1.35×` chemfuel detonation radius if punctured.
  - **Multi-Feeder Manifold *(Bionics)*** — Allows up to **3 pawns** to feed directly from the tanker via pressurized hoses at `2.5×` speed (or **2 pawns** while the tanker is milking or working). Drafted tankers are strictly protected from combat interruption.

---

## Living Logistics in Action

### Pressurized Direct Feeding & Multi-Feeder Manifold
Hungry colonists can plug straight into a compatible tanker at `2.5×` normal eating speed—and with a **Multi-Feeder Manifold**, multiple colonists can drink simultaneously while the tanker keeps working.

<p align="center">
  <img src="docs/workshop/gif-multifeeder-hoses.gif" alt="Multi-Feeder Tanker live pressurized milk hoses" width="680">
</p>

### PipeNet Pumping & Fast Refueling
Tankers refuel generators and fueled benches directly from their internal tank at **`1.75×` speed**, capture milk directly during milking with zero extra delay, and pump liquids straight into and out of **VEF PipeSystem / VENP** and **Equal Milking** pipe networks with anti-thrashing cooldowns and unrefrigerated anti-spoilage guards.

<p align="center">
  <img src="docs/workshop/gif-plumbing-refuel.gif" alt="VENP Nutrient Paste Vat pumping and Chemfuel Generator fast refueling" width="680">
</p>

### Explosive Chemfuel Risk
Storing hundreds of units of pressurized chemfuel inside a colonist's torso is efficient—right up until a bullet hits the stomach (or Dual Tank kidney slot). Stored chemfuel detonates with scaled fire blast and bone shrapnel, destroying every body part and prosthetic on the corpse.

<p align="center">
  <img src="docs/workshop/gif-chemfuel-detonation.gif" alt="Compressed chemfuel tank bullet-hit detonation" width="640">
</p>

### Custom Tank Storage Tab & Full Mod Settings
Manage Chamber A / Chamber B filters, chamber linking, capacity limit %, refrigerated PipeNet pulling, and emergency **Vent tank** dumping right on the pawn—plus tune every capacity, movement curve, carry penalty, blast multiplier, and mood thought live in Mod Settings (and optionally enable dedicated Tank Fill / Dispense work columns, which takes effect on restart).

<p align="center">
  <img src="docs/workshop/shot-tank-storage-ui.png" alt="ITab_TankStorage dual-chamber interface and Vent Tank gizmo" width="760">
</p>

<p align="center">
  <img src="docs/workshop/shot-mod-settings.png" alt="Human Tanker Mod Settings dialog" width="760">
</p>

---

## Balance, Mobility & Caravans

<p align="center">
  <img src="docs/workshop/infographic-mobility-curve.png" alt="Human Tanker Mobility Curve, Capacity Table, and Caravan Balance" width="880">
</p>

- **Dynamic Fill Curve:** Empty tanks feel light (`+15%` move speed at `0%` fill), while full bulk-haulers slow down (`-40%` move speed and `-35%` carry capacity at `100%` fill) so tankers complement pack animals rather than trivializing them.
- **Smart Caravan Packing:** Liquids added to a caravan automatically fill compatible tankers first (up to their configured limit) and count at `50%` weight. The caravan formation screen accurately projects post-fill travel speed, carrying capacity, and **Days of Food** (accounting for `-15%` efficiency, Auto-Feed, per-batch rot caps, and companions' reserved food share).
- **Optional Mood Flavor:** Default-on (configurable) `-3` mood penalty for standard pawns and `+3` mood bonus for Body Modders / Transhumanists.

---

## Soft Integrations & Mod Compatibility

<p align="center">
  <img src="docs/workshop/infographic-compatibility.png" alt="Human Tanker Soft Integrations and Mod Compatibility" width="880">
</p>

All integrations auto-activate when detected and fail-safe when absent—**Harmony (1.7)** is the only required dependency.

---

## Q&A

**Q: Is it safe to add mid-save?**
Yes. Existing colonists and prisoners are untouched until you craft and install a tank.

**Q: Can I remove it mid-save?**
Uninstall all tanks and remove crafted tank items first, then remove the mod (as with any implant mod).

**Q: What happens if milk or nutrient paste starts to rot inside an unrefrigerated tank?**
Rotten stacks are extracted individually—tankers won't lock up, other pawns won't try to drink rotten paste from them, and tankers automatically dispense spoiled liquid to any rotten-accepting stockpile or dumping zone (or you can hit **Vent tank** anytime).

**Q: Can I install a Dual Tank on a pawn who already lost a kidney?**
Yes! The surgery justifies removing a kidney to make cavity space, so if one kidney is already missing you can install the Dual Tank right into that empty side—or harvest an intact kidney for reuse. Surgery is blocked only if it would leave the pawn with zero kidneys.

**Q: Will hungry pawns try to drink from my drafted tankers mid-firefight?**
Never. Drafted pawns, combat/emergency jobs, mental states, and `playerForced` orders are strictly protected.

**Q: Does it work with modded drinks and alcohols?**
Yes—liquid eligibility is data-driven by mass and item properties (`1 kg = 1 L`), and the Fermentation Module auto-discovers VEF `PipeSystem` and Processor Framework alcohol recipes.

**Q: How is late-game TPS?**
Built with an `O(1)` static tanker registry, cached pipe-endpoint Def lists, throttled periodic checks, and zero per-tick LINQ allocations.

---

## Note on AI Assistance

AI tools were used during development to assist with C# implementation, unit test authoring, and generating the implant/UI icon art. All game mechanics, RimWorld 1.7 assembly checks, compatibility patches, and visual assets were reviewed and tested in-game by the author.

---

## Build and Test

Requires **RimWorld 1.7**, **Harmony 3**, and the **.NET 10 SDK**. Override local paths with `-p:RimWorldDir=...` and `-p:HarmonyDir=...` if needed:

```powershell
dotnet build Source/HumanTanker.csproj -c Release
dotnet run --project Tests/HumanTanker.Tests.csproj -c Release
```

Track issues and roadmap items on [GitHub Issues](https://github.com/ashtacore/RimWorld_HumanTanker/issues) and the [Human Tanker Project Board](https://github.com/users/ashtacore/projects/11).

## License

Released under the [MIT License](LICENSE). See [CONTRIBUTING.md](CONTRIBUTING.md) for contribution guidelines.
