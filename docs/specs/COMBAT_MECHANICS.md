---
id: fangforge-combat-mechanics
title: Fang & Forge — Monster Hunter Combat Mechanics & Monster Ecology States
category: spec
version: 1.0
status: Design Ready (VS 1.22+)
---

# Monster Hunter Combat Mechanics (`EntityBehaviorMonsterCombat`)

> *Tactical, readable Monster Hunter combat engineered natively for Vintage Story `1.22+` with **zero Harmony** — scaling seamlessly from standalone vanilla Bears, Wolves, Moose, and Temporal Horrors all the way up to 48-block multi-legged **Aetherkin** Elder Dragons.*

---

## 1. Unified Two-Layer Combat Architecture (Player Melee/Trauma + Monster Hit-Zones)

**Fang & Forge** unifies both complementary halves of Vintage Story combat under one roof with clean internal module boundaries so neither layer fights over input or damage pipelines:

| Responsibility | **Player Combat & Trauma Layer** (`P06` — `docs/design/`) | **Monster Combat Layer** (`EntityBehaviorMonsterCombat`, Live) |
|---|---|---|
| **Domain** | Player-side directional melee swing arcs, timed parries, weapon reach/poise, combat stamina, player trauma (`Bleed`/`Fracture`/`Concussion`/`Sepsis`) & field medicine | **Monster-side** 6-zone hit-zones, part-break HP pools, tail severs, topples, aerial grounding, monster tempo states (`Calm`/`Enraged`/`Exhausted`/`Limping`), weaknesses & capture |
| **Damage Contract** | Supplies exact `DamageSource.HitPosition` capsule impact points and explicit `SlashingAttack`/`PiercingAttack`/`BluntAttack` damage types on outgoing swings; evaluates player incoming trauma | Reads `DamageSource` (`HitPosition`, `Type`, weapon tags) in monster `OnEntityReceiveDamage` via `ResolveHitZone` & `ResolveEffectiveDamageClass` |
| **Standalone & Progressive Delivery** | Designed modularly behind Phase 0 spikes (`docs/design/technical.md` & `docs/design/scope-check.md`) so directional sweeps naturally target monster **Head**, **Wing**, **Tail**, and **Forelimb** hit-zones | Fully playable today with vanilla VS `1.22` melee, spears, mauls, bows, harpoons, and shields while automatically upgrading precision when directional sweeps supply `HitPosition` |

---

## 2. Targeted Hit-Zones & Damage-Type Matchups

Every configured creature exposes up to **6 anatomical hit-zone classes**, each with its own break threshold (`%` of live scaled MaxHP), damage multiplier, and Slash/Blunt/Pierce affinity:

| Hit-Zone Code | Anatomy Covered | Slash (`Falx`, `Greatblade`, `Knife`) | Blunt (`Warhammer`, `Mace`, `Shield Bash`) | Pierce (`Spear`, `Glaive`, `Bow`) | Break Threshold (`%` MaxHP) | Tactile Break Effect |
|---|---|---|---|---|---|---|
| `head` | Skull, Horns, Antlers, Brow-Spires, Fangs | `0.95×` | **`1.45×`** | `1.15×` | `28%` | Guaranteed short **Head Stagger** (`2.5s`); disables horn/ram/breath charge for `15s` |
| `wings` | Wyvern/Manta/Moth Wings, Lungidae Storm-Fins | **`1.30×`** | `0.85×` | **`1.35×`** | `24%` | **Aerial Grounding** (`6–8s` drop!) on flyers; slows airborne cruise by `25%` |
| `tail` | Severable Tails, Fox Twin-Plumes, Manta Streamers | **`1.60×`** *(Severable!)* | `0.55×` *(Cannot Sever)* | `0.85×` | `26%` *(Slash only to sever)* | **Tail Sever!** Spawns a physical carvable tail drop mid-fight & shortens tail-sweep reach |
| `carapace` | Basalt Plates, Mossback Shell, Horror Armor, Wyrm Scales | `0.70×` *(Deflects until cracked)* | **`1.55×`** | `0.90×` | `30%` | **Armor Crack:** permanently raises Slash/Pierce damage on `carapace` from `0.70×` → **`1.20×`** & exposes `core` |
| `limbs` | Bear/Drake Forelimbs, Multi-Legged Elder Legs, Hooves | `1.05×` | **`1.30×`** | `1.00×` | `22%` | **Trip / Topple (`4–5.5s`)!** Drops tall/colossal beasts onto their side so melee reaches `head` & `core` |
| `core` | Exposed Throat-Sac, Chrono-Gland, Gear-Heart, Refraction Lens | `1.25×` | `1.20×` | **`1.50×`** | `20%` *(Only when exposed)* | **Critical Organ Flinch:** massive `1.4×` bonus damage & immediately interrupts Enraged buildup |

### Zero-Harmony VS `1.22` Hit-Zone Geometry Resolver

Rather than injecting Harmony bone-collider patches, `EntityBehaviorMonsterCombat.ResolveHitZone(DamageSource src)` computes the exact struck zone in `< 0.02 ms` using pure local-space geometry on `OnEntityReceiveDamage`:

1. **Impact Point Acquisition:** Reads `src.HitPosition` when populated by projectile/melee impact; otherwise computes the closest intersection point along the attacker's gaze ray (`SourceEntity.Pos.AheadCopy(...)`) against the target's live `SelectionBox`.
2. **Local Basis Projection:** Converts `(impactPos - entity.Pos.XYZ)` into the monster's live facing basis using `entity.Pos.Yaw`:
   - `normFwd` (`-1.0` tail tip → `+1.0` snout/antlers), normalized against `0.5 × baseLengthBlocks × currentScale`
   - `normLat` (`0.0` spine centerline → `1.0` outer wingtip/flank), normalized against live `SelectionBox.X`
   - `normUp` (`0.0` feet/claws → `1.0` dorsal ridge/crown), normalized against live `SelectionBox.Y`
3. **Colossal & Multi-Legged Scaling (`sovereignwyrm`, Elder `kilndrake`, `prismwyvern`, `mossback`):** Because `normFwd` and `normUp` scale automatically from live `aetherScale` / `fangforgeScale`, aiming along a 40-block `Sovereign Wyrm`'s sweeping tail cleanly hits `tail`, striking its coiling mid-body flanks hits `carapace` or `limbs`, shooting its elevated crest hits `head`, and shooting its spread fins hits `wings`.
4. **Zone Priority Resolution:**
   - If `isExposed && normUp ∈ [0.25, 0.65] && normFwd ∈ [0.10, 0.55]` → `core`
   - Else if `hasWings && normLat ≥ 0.48 && normUp ≥ 0.42` → `wings`
   - Else if `normFwd ≥ 0.42 && normUp ≥ 0.38` → `head`
   - Else if `hasTail && normFwd ≤ -0.40` → `tail`
   - Else if `normUp ≤ 0.34` → `limbs`
   - Else → `carapace`

*Visual/Audio Feedback:* Every hit spawns subtle directional spark/dust color-coding (`Gold` spark = Weakpoint/Exposed `core`, `White` flash = Break progress, `Dull Grey` clang = Plated `carapace` resisting Slash). Breaking a part plays a resonant crunch/shatter sound, spawns a high-visibility burst, updates `WatchedAttributes["fangforgeBreaks"]` (bitmask/string list), and sends a crisp hunter combat notification (`"[Fang & Forge] Part Broken: Great Crown Antler!"`).

---

## 3. Stagger, Topple, Aerial Grounding & Mount-Strike Windows

| Tactical Window | Trigger Condition | Duration | Gameplay Effect & Hunter Payoff |
|---|---|---|---|
| **Minor Stagger (Flinch)** | Cumulative damage reaches `18%` MaxHP (`fangforgeStaggerPool`) | `1.2s` | Interrupts monster windup/charge; safe opening to drink/heal or reposition |
| **Limb Topple (Knockdown)** | Breaking `limbs` OR hitting `2×` Blunt stagger threshold on `limbs` / `head` | `4.0s – 5.5s` | Beast collapses (`fangforgeToppledUntil`), halts movement/attacks, exposes `head` & `core` at waist height (`1.35×` damage) |
| **Aerial Grounding Drop** | Breaking `wings` OR reaching airborne stagger threshold while `Habitat == Air` | `6.0s – 8.0s` | Sets `WatchedAttributes["fangforgeGroundedUntil"]`; flyers (`Aurelung`, `Prism Wyvern`, `Galewing Manta`, `Lumenmoth`, `Sovereign Wyrm`) descend rapidly into a grounded recovery state so melee hunters can unload full combos! |
| **Mount-Strike Finisher** | Jumping onto / striking from above (`attacker.Pos.Y > target.Pos.Y + 0.65 × selY`) a **Toppled**, **Grounded**, or **Exhausted** giant (`scale ≥ 1.6×`) | Instant burst (`8s` CD) | Deals `1.5×` part-break damage directly to `carapace` or `head` with a shockwave burst — zero janky camera-hijacking animation locks, 100% native VS physics! |

*(Zero-DLL Flight Bridge: `Aetherkin`'s `EntityBehaviorAetherFlight` simply checks `entity.WatchedAttributes.GetDouble("fangforgeGroundedUntil", 0)` during its hover tick — if active, it smoothly drops altitude and rests on the ground until the timer expires!)*

---

## 4. Monster Tempo States (`fangforgeState`)

Beasts and Horrors cycle through four readable behavioral states synced via `WatchedAttributes["fangforgeState"]`, rewarding patient observation over mindless trading:

```mermaid
stateDiagram-v2
    [*] --> Calm
    Calm --> Enraged : "30% HP burst OR first Part Break"
    Enraged --> Exhausted : "Timer expires (25-45s) OR Blunt fatigue drain"
    Exhausted --> Calm : "Recovery (20-30s)"
    Calm --> Limping : "HP <= 20%"
    Enraged --> Limping : "HP <= 20%"
    Exhausted --> Limping : "HP <= 20%"
    Limping --> [*] : "Slain (Carve) OR Subdued (Capture)"
```

| State | Speed & Damage Mod | Vulnerability Shift | Visual / Audio Tell | Optimal Hunter Response |
|---|---|---|---|---|
| **Calm** | `1.00×` speed · `1.00×` dmg | `1.20×` opening ambush strike | Normal idle/patrol gait & ambient sounds | Line up opening **Part-Break** strike or snare placement |
| **Enraged** (`25–45s`) | `+20%` speed · `+25%` dmg | **`core` & `head` exposed (`1.25×` dmg taken!)**; `50%` higher stagger threshold | Roar audio + glowing nostrils/mane/gear sparks + higher emissive pulse | Play defensively with Buckler/Tower Shield or punish exposed `core` with Pierce/Falx |
| **Exhausted** (`20–30s`) | `-25%` speed · `-15%` dmg | **`+40%` Part-Break rate**; ignores trap avoidance; Breath/Special cooldown `2×` | Heavy pant/steam/drool particles, lowered stance, slower strides | **Prime DPS & Break window** — land Maul combos on `carapace`/`head` or trigger **Mount-Strike** |
| **Limping Retreat** (`≤ 20%` HP) | `-30%` speed; flees toward peak/den/nest | **Capture-Ready!** Triggers `fangforgeCaptureReady = true` | Uneven limp stride + luminous scent/ember/spore trail particles every `1.5s` | Either **Subdue/Capture** (snare/pit-trap + sedative bait / Resonance Prism) or finish for full **Slay + Carve** |

---

## 5. Elemental & Affinity Weaknesses

Weapon innate affinities, socketed Jewels (`fangforge:jewel-*` & `aetherkin:jewel-*`), and explosive ordnance (`fangforge:bomb-*`) apply elemental/physical matchups (`0.50×` Resistant · `1.00×` Neutral · `1.35×` Weak · `1.60×` Critical) plus brief survival-grounded procs:

| Target Family | Pyroclastic / Fire | Tidal / Frost | Temporal / Rift | Zephyr / Storm | Blunt / Armor-Pierce | Signature Tactical Tip |
|---|---|---|---|---|---|---|
| **Bears (`bear-*`)** | **`1.35×`** *(Polar `1.50×`)* | `0.60×` *(Polar `0.50×`)* | `1.00×` | `1.00×` | **`1.30×`** (`head`/`limbs`) | Fire/Kiln sears arctic fur; Blunt topples charging Grizzlies |
| **Wolves & Hyenas (`wolf-*`, `hyena-*`)** | **`1.30×`** | `0.85×` | `1.00×` | `1.15×` | `1.10×` | Fast Slash severs Alpha mantle; Fire scatters packs |
| **Great Ungulates (`deer-*`, `sheep-*`, `pig-*`)** | `1.15×` | `0.90×` | `1.00×` | `1.00×` | **`1.40×`** (`head`/`carapace`) | Blunt Maul cracks Bighorn horns & Boar bristle-plates cleanly |
| **Temporal Horrors (`drifter`, `shiver`, `bowtorn`, `locust`, `bell`)** | `1.00×` | `0.85×` | **`1.60×`** *(Rust-Bane / Chrono)* | `1.15×` | **`1.35×`** *(vs. Locust/Bell)* | Temporal/Prism/Rust-Bane weapons shred stability-warped Horrors |
| **Zephyr Lungidae (`aurelung`, `sovereignwyrm`)** | `1.10×` | **`1.35×`** *(Frost weighs wings)* | **`1.35×`** | `0.50×` | `1.20×` (`carapace`) | Pierce/Frost grounds wings; Temporal disrupts storm-aura |
| **Quartz Draconidae (`prismwyvern`)** | `1.00×` | `1.15×` | `0.55×` | **`1.30×`** | **`1.50×`** (`carapace`/`head`) | Blunt shatters crystal carapace (`0.70× → 1.20×` Slash unlock!) |
| **Pyroclastic Draconidae (`kilndrake`)** | `0.40×` *(Immune to burn)* | **`1.60×`** *(Thermal shock!)* | `1.10×` | `1.15×` | **`1.35×`** (`carapace`) | Tidal/Water weapons quench volcanic plates for massive bonus damage |
| **Haline Canidae (`tidehound`)** | `0.70×` | `0.50×` | `1.15×` | **`1.45×`** *(Storm/Shock)* | `1.10×` | Zephyr/Storm spears shock wet hides cleanly |
| **Sylvan Families (`lumenmoth`, `mossback`)** | **`1.50×`** *(Caution: chars silk!)* | `0.75×` | `1.15×` | **`1.30×`** *(vs. Moth)* | **`1.35×`** *(vs. Mossback shell)* | Blunt cracks Mossback shell without scorching; Pierce avoids burning Lumenmoth silk |
| **Temporal Vulpinidae (`chronofox`)** | `1.15×` | `1.15×` | `0.50×` | **`1.35×`** | `1.00×` | Zephyr/Slash severs twin-tail plume cleanly without scorching velvet pelt |

---

## 6. Capture / Subdue vs. Slay Loop

When any wild creature enters **Limping Retreat (`≤ 20%` HP)** — or is **Exhausted at `≤ 25%` HP** — hunters can choose **Capture / Subdue** instead of dealing a killing blow:

### Standalone Capture Tools (`fangforge`)
1. **Hunter's Rope Snare (`fangforge:snare-rope`):** Crafted from `game:rope` + `fangforge:bear-sinew` + `game:stick`. Placed on ground; immobilizes a limping land beast (`Small` to `Large`) for `12s`.
2. **Weighted Pit-Net Trap (`fangforge:trap-pitnet`):** Crafted from `game:flaxtwine` + `fangforge:ungulate-ironhoof` + `game:ingot-copper`. Anchors heavy beasts (`Grizzly`, `Polar Bear`, `Moose`, `Kiln Drake`, `Mossback`) or grounded flyers for `14s`.
3. **Sedative Hunter Bait / Poultice (`fangforge:bait-sedative`):** Crafted from `game:honey` / `game:fat` + wild mushrooms / `game:flower-horsetail` (or `aetherkin:canopyglowmoss`). Throwing or feeding `2` doses to a snared/trapped limping beast gently **subdues** it!
4. **Aetherkin Prism Pacification Hook:** On wild **Aetherkin** at `≤ 20%` HP (snared or grounded), raising an attuned `aetherkin:resonanceprism-brass` calms and subdues the creature without sedative bait — granting Capture rewards AND respecting Aetherkin's resonance philosophy!

### Resolution & World Grounding
- Subduing a creature emits calm golden-cyan particles, plays a chime/snare-cinch sound, despawns the wild entity cleanly (`EnumDespawnReason.Removed`), drops a **Capture Reward Bundle** directly at the trap site (guaranteed intact pelts/glands/organs — see [COMBAT_REWARDS_AND_MATERIALS.md](COMBAT_REWARDS_AND_MATERIALS.md)), and fires `fangforge:crown-capture` (which also grants **Hunter Guild Capture Bonus** credit!).
- **Temporal Horrors (`drifter`, `shiver`, `bowtorn`, `locust`, `bell`)** cannot be captured with organic bait — instead, **Slay + Resonance Ward** (using a *Horror-Ward Bell* or *Chrono/Rust-Bane* weapon) triggers an equivalent **Clean Purge** bonus!
