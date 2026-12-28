# Fang & Forge (Directional Melee & Field Medicine): Impact on the Greater Game

*Original impact analysis authored 2026-12-24 and unified into **Fang & Forge** (`fangforge`). See [scope-check.md](scope-check.md) for the VS `1.22.7` / `1.23` baseline check.*

| Game Pillar | Systemic Effect |
| --- | --- |
| **Exploration & Logistics** | Weapon & medical kit weight matters—explorers pack balanced kits (`1 ranged + 1 sidearm + ordnance + bandages/splints + torches`) rather than filling every slot with ore picks. |
| **Resource Economy & Progression** | Creates real ongoing demand for linen bandages, herbalist poultices (`Comfrey, Horsetail, Honey, Aqua Vitae`), leather shield straps, whetstone repairs, and distinct bronze/iron/steel & monster-forged weapon types. |
| **Survival & Nutrition** | Post-combat healing ceases to be trivial—warm meals, clean shelter sleep, and herbal medicine become genuinely vital to mending deep fractures and trauma. |
| **Base Building & Architecture** | Fortification geometry starts mattering tactically: narrow murder-holes favor spears/bows/crossbows, choke-doors hamper huge halberds, and clear torch-lit courtyards prevent unseen wolf flank angles. |
| **Combat & Danger** | Converts combat from a chore into an exciting skill highlight where player mastery—pairing directional swings, timed parries, and monster hit-zone breaks—visibly triumphs over odds. |
| **Seasons & Climate** | Cold winter wetness turns unwashed/untreated bleeding fights far deadlier, making waterproof cloak layers and hot hearthside medical recovery meaningful seasonal gameplay. |
| **Multiplayer & Co-op** | Turns co-op delves and boss hunts into true team tactics—calling windups, overlapping shields, covering an injured friend while they apply a 3-second tourniquet. |
| **Living Villages (`vs-villagers` & Society Sim)** | **Preserves Sim Boundary:** Host (`vs-villagers`) runs physical weapon sweeps, shield blocks, AI tactical flanking, and physical apothecary treatment stations; **Society Sim** remains strictly integer/abstract (`combatReadiness`, `injuredCount`, `medicalSupplyStock`, `guardDoctrine`), smoothly dispatching `Guard`, `Medic/Apothecary`, `Guild Hunter`, and `Armorer` schedules cleanly without simulating 3D hitboxes inside Sim. |

### Anti-Trivialization & Balance Guardrails

- **No Stamina-Bar Tedium Outside Combat:** Walking, chopping trees, mining, and building consume **zero** combat stamina—stamina strictly governs attacks, blocks, sidesteps, and heavy bow holds so everyday Vintage Story crafting never feels bogged down.
- **No Unblockable Stunlock Loops:** Repeated parries/staggers grant brief poise reset immunity to bosses/packs so players cannot infinitely stunlock a Bear, Elder Dragon, or Crucible Automaton with two fast daggers.

### Cross-Mod Synergies

- **With `Aetherkin`:** Directional overhead, wing, and tail swings feed directly into Fang & Forge's Elder Dragon hit-zones (`head`, `wings`, `tail`, `limbs`, `carapace`, `core`), while field medicine makes multi-stage alpine and volcanic hunts genuinely consequential.
- **With `Fracture & Foundry`:** Boss telegraphs, localized armor weak-points, shield staggers, and dungeon acoustic stealth unite cleanly into cohesive encounter design.
- **With `Wild Pulse`:** Persistent migrating wolf packs and scarred elder bears showcase tactical pack flanking and wounded retreat physics in natural daylight.
- **With `Horizons & Hulls`:** Fighting on pitching ship decks (`swaying pitch/roll + tight rigging chokes`) makes weapon length, harpoon tethering, and shield footing tactilely unforgettable.
