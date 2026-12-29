# Contributing to Human Tanker

Thank you for your interest in contributing to **Human Tanker**! All roadmap planning and task tracking live in [GitHub Issues](https://github.com/ashtacore/RimWorld_HumanTanker/issues) and the [Human Tanker Project Board](https://github.com/users/ashtacore/projects/11).

## Reporting a Bug

Search existing issues before opening a new one. When filing a bug report, please include:

- **RimWorld version and build** (e.g., `1.7.xxxx`) and active DLCs (Royalty, Ideology, Biotech, Anomaly, Odyssey, etc.).
- **Mod version or commit hash** and your **mod load order** (especially Harmony, Stack Gap, Adaptive Storage Framework / Neat Storage, VENP / VEF PipeSystem, Equal Milking, OptimalWork, Prisoners Are Not Swines, Prisoner Realism, or post-mortem organ harvesting mods).
- **Colony context**: relevant pawns (installed tank/modules, stored fluid & fill %, prisoner vs. colonist), nearby storage/plumbing networks, and your Human Tanker settings.
- **Steps to reproduce** on a test colony, what happened, and what you expected to happen.
- **Sanitized logs/screenshots**: remove personal file paths, account names, and private details before uploading.

## Proposing Features or Balance Changes

Open a GitHub issue before starting work on a major feature or rule change. Describe:

1. The colony situation or problem you are trying to solve.
2. How vanilla RimWorld and current Human Tanker rules behave.
3. The proposed behavior, any configuration options needed, and how a player will verify the improvement.

Check current RimWorld 1.7 game definitions when making claims about vanilla body parts, items, stats, or job drivers.

## Developing Locally

1. Check the [Project Board](https://github.com/users/ashtacore/projects/11) and pick or open an issue before making substantial changes.
2. Fork the repository, clone your fork, and create a focused branch from `main` linked to the issue.
3. Follow the [Build and Test](README.md#build-and-test) instructions using your own local installation of RimWorld 1.7 and Harmony 3.
4. Keep changes focused and add contract-level regression tests in `Tests/` for any capacity, movement, allocation, fermentation, anti-thrashing, or explosion behavior you change.
5. Preserve player orders (`playerForced` jobs), drafted state, `Pawn_WorkSettings`, prisoner door-access rules, and save compatibility.
6. Run the Release build and console test suite. For game-facing changes, verify behavior in a separate test colony with Harmony and relevant compatibility mods. Report any combinations you could not test.
7. Open a pull request that references the linked issue, summarizes the change, lists test results, and calls out any known limitations. Include screenshots for UI/visual changes.

## Repository Hygiene & Licensing

- Keep game files, third-party mod files, compiled assemblies (`HumanTanker/Assemblies/`), saves, and logs out of commits.
- Contributions are licensed under the [MIT License](LICENSE). Only submit work you have permission to share.
