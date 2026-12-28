# Fang & Forge (Player Melee & Field Medicine Pillar): Scope Check

Checked on 2026-12-24 against the game's own files (`1.22.7`), the `1.23` preview notes, and existing mods. Consolidated into **Fang & Forge** (`fangforge`) on 2026-12-28 so directional melee, timed parries, trauma, and field medicine are evaluated and developed under one unified combat & hunting mod rather than a separate standalone project.

**Overlap Findings (2026-12-24 Baseline)**

- [Combat Overhaul](https://mods.vintagestory.at/combatoverhaul) (624,671 downloads) covers attack directions, parrying, damage types, and eight body parts, with a [community fork](https://mods.vintagestory.at/show/mod/48376) targeting `1.22.7`.
- The [Vintage Story 1.23 preview](https://www.vintagestory.at/blog.html/news/v1230-pre1-the-combat-nature-and-fancy-physics-update-r450/) itself introduces a combat update: new weapons, layered armor, damage strengths and weaknesses, and precise hits.
- In vanilla `1.22+`, bandages and poultices already heal over time and take time to apply (healing is not instant).

**Distinct High-Value Gaps Still Open Inside Fang & Forge**

- **Lasting physical injuries & field medicine** (`Bleed`, `Fracture`, `Concussion`, `Sepsis` with splints, tourniquets, antiseptics, and hearthside recovery) — cleanly complementary to Monster Hunter hunts and survival delves.
- **Direct hit-zone integration** between player melee swing arcs / timed parries and Fang & Forge's existing `EntityBehaviorMonsterCombat` (`head`, `wings`, `tail`, `carapace`, `limbs`, `core`, part breaks, topples, and Crown carving).

**Decision (2026-12-28)**

- Merged into **Fang & Forge** (`KennyG1990/FangAndForge`, Project #79) as Milestone **P06**; all design documents and roadmap cards live here and are subject to Phase 0 engine spikes and `1.23` compatibility review before building overlapping player-melee hooks.
