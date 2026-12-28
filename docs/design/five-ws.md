# Fang & Forge (Directional Melee, Trauma & Field Medicine): The Five W's

*Original player-combat & trauma concept authored 2026-12-24 and unified into **Fang & Forge** (`fangforge`). See [scope-check.md](scope-check.md) for the baseline comparison against Vintage Story `1.22.7` / `1.23` and existing mods.*

### Who

- **Survivalists & Explorers:** Players who want traversing dark limestone caves or autumn forests to stay thrilling even after crafting copper/iron mail rather than clicking M1 backward while wearing heavy armor.
- **Tactical Melee & Ranged Players:** Players craving genuine differences between carrying a nimble `Short Falx + Buckler`, a zoning `Boar Spear / Halberd`, a crushing `Bronze Warhammer / Maul`, or a heavy `Bow / Crossbow / Sling`.
- **Co-op Parties & PvP Duellists:** Friends seeking real combat teamwork (spearman holds choke while swordsman flanks; medic binds bleeding ally after skirmish) and honorable skill-based duels instead of gear-check stat wars.
- **Town Guards & Healers (`vs-villagers`):** Village watchmen fighting cohesively (shield wall + spear brace + crossbow fire support) and clinic apothecaries treating specific fractures/bleeds rather than generic HP bars.
- **Cost & Leverage Allocation:** Players invest stamina/posture discipline, carry weight (shield + backup weapon vs mobility), and herbalist/medical prep (linen bandages, alcohol antiseptic, wooden splints, bone needles), gaining massive survival leverage over unprepared reckless fighters.

### What

**Fang & Forge**'s player melee and trauma pillar extends Vanilla Combat & Health across four tightly coupled layers that feed directly into `EntityBehaviorMonsterCombat`'s monster hit-zone and part-break engine:

- **Directional Attack, Guard & Parry System (`Melee` Core):**
  - *4-Angle Directional Swing/Thrust (`Overhead, Left, Right, Thrust`):* Driven cleanly by mouse flick / camera delta or lock-optional directional reticle cues (no clunky fighting-game button combos!), giving every weapon clear swing arcs and **real blade-collision hit sweeps** that supply exact `DamageSource.HitPosition` vectors to Fang & Forge's monster hit-zones (`head`, `tail`, `wings`, `carapace`, `limbs`, `core`) instead of single invisible center-pixel raycasts.
  - *Active Guard, Timed Parry & Posture Stagger:* Raising a shield or weapon (`[RClick Hold]` / offhand block) consumes stamina on hit; timing a block within the first `180ms` triggers a **Crisp Sparks Parry** (`metallic clash + camera kick + attacker stagger window`), opening foes to guaranteed armor-bypassing counterstrikes!
- **Distinct Weapon Classes, Reach & Armor Physics:**
  - *Spears & Halberds:* Long thrust reach (`3.4–4.0m`) + **Brace Against Charge** (`auto-staggers leaping wolves/boars when held still!`), terrible if crowded inside tight 1-block tunnels (`wall-bounce clank`).
  - *Warhammers, Mauls & Maces:* Short arc, heavy stamina cost, ignores rigid Steel Plate deflection via **Blunt Trauma Shock** (bruises/staggers heavily armored foes even through blocks, aligning directly with Fang & Forge's Blunt head-KO and carapace-cracking rules).
  - *Falx & Sabers:* Fast slashing combos against unarmored flesh (`high Bleed build-up` and clean tail severs), deflected harmlessly off iron plate unless striking gaps or staggered foes (`screech spark feedback`).
  - *Ranged Synergy (`Sling, Bows, Crossbows, Harpoon Guns`):* Distinct draw tension, stamina hold drain, arrow/bolt material penetration curves (Bodkin vs Iron Plate vs Broadhead vs Flesh), and physical arrow lodging/recovery.
- **Tactical Enemy AI Overhaul:**
  - *Telegraphed Windups & Pack Coordination:* Wolves flank behind distracted players and feint leaps instead of zombie-running in straight lines; humanoid/clockwork enemies actually block, step back when winded, circle around shields, and retreat when critically wounded.
- **Physical Trauma & Field Medicine (`Health` Overhaul):**
  - *Localized Condition Layer (overlaying VS's clean HP system, not 16 confusing menus):* Heavy hits apply readable physical conditions—**Active Bleeding** (crimson edge pulse + drip sound), **Limb Fracture / Sprain** (limping walk speed until splinted), **Deep Concussion** (short ear-ring + blur), and **Wound Sepsis** (if dirty wounds go unwashed).
  - *Hands-On Craft Medicine:* `Linen Tourniquet / Bandage` (halts bleed cleanly over 3s apply time), `Split-Stick & Twine Splint` (stabilizes fracture speed over 24h healing), `Distilled Aqua Vitae Swab` (disinfects wounds), `Hot Knife / Ember Cautery` (emergency bleed seal at HP/pain cost), and `Horsetail-Comfrey Stitch Salve`.
- **Explicit Out-of-Scope Guardrails:**
  - **No player magic or spells:** Strictly grounded physical weapons, explosive/mechanical hunter ordnance, and tactile field medicine.
  - **No tedious 14-slot Dwarf Fortress micro-surgery spreadsheet:** Conditions boil down to 4 crisp, tactile states (`Bleed`, `Fracture`, `Concussion`, `Sepsis`), each fixed by one intuitive craft item held/used in world.
  - **No "100-button anime roll spam":** Dodge is a crisp, grounded sidestep/hop governed by armor encumberment weight—heavy chain/plate relies on **blocking, spacing, and shields**, while light leather relies on **footwork and bow/spear range**.

### When

- **Day 1 Stone Age (`Hours 1–5`):** Wooden clubs, flint spears (`brace` stops hungry wolves from effortlessly face-tanking you!), and simple rawhide bucklers + horsetail poultices make early hunting tactical and survivable.
- **Copper & Bronze Age (`Hours 10–35`):** Metal parrying blades (`Falx`), copper maces, reinforced round shields, and woven linen bandages unlock full duel/delve combat against deep drifter swarms and aggressive boars.
- **Iron, Steel & Jonas Era (`Hours 35+`):** Plate armor earns its immense cost by actually **deflecting slashes with loud metallic sparks** instead of just acting as passive HP sponges—while heavy warhammers, bodkin crossbows, and `Fracture & Foundry` wardens force weapon swapping and battlefield medicine prep.
- **Seasonal Impact:** Cold wet winter battles dramatically worsen untreated bleeding/hypothermia shock and sap unconditioned stamina recovery faster; warm hearthside recovery accelerates fracture mending (`rested splinting bonus`).
- **Per-Session Loop:** `Inspect weapon edge & bandage kit → Read enemy windup & terrain choke → Space/parry/counter-strike → Target weak hit-zones & carve trophies → Bind emergency bleed immediately post-fight → Disinfect & splint back at camp`.

### Where

- **Environments:** Dense autumn woods (wolf pack flanking between tree trunks), tight limestone shafts (long halberds bounce off walls while short mace + buckler shines!), coastal decks, and underground vaults.
- **Visual & Audio Feel (Zero Clutter):** Clean diegetic directional arc indicator (`subtle brushed-iron reticle tick`), metallic deflection spark bursts (`red-orange vs dull thud`), audible weapon swing whooshes, gasping breath when stamina drops below 20%, and crisp trauma icons alongside the vanilla health bar.
- **Engine Subsystems (VS 1.22+):** Phase 0 spikes evaluate `EntityPlayer` attack/damage hooks (`OnAttack` / `ReceiveDamage`), client melee weapon sweep ray/capsule tracer (`PlayerWeaponSweepSystem`), custom stamina/posture `EntityBehaviorCombatState`, AI task extensions (`AiTaskTacticalMelee`, `AiTaskFlankCircle`, `AiTaskShieldGuard`), and synchronized `EntityBehaviorTrauma` attributes feeding cleanly into Fang & Forge's existing `EntityBehaviorMonsterCombat`.

### Why

- **The Vanilla Bottleneck:** Vintage Story's survival atmosphere, geology, smithing, and seasonal tension are standout strengths—yet combat and post-fight injury recovery can flatten out once players learn backward click-kiting and rely on flat damage numbers without armor-type matchups or lasting wounds.
- **Why Unified Inside Fang & Forge + `vs-live`:** Unifying player-side melee arcs, timed parries, and field trauma directly inside **Fang & Forge** eliminates cross-mod duplication so directional swings naturally target monster heads, tails, wings, and limbs. Iterating in `vs-live` lets engineers stand across from a live-ticked Drifter or monster dummy, hot-reload `ParryWindowMs` or `WeaponSweepTracer` C# live, and inspect frame-by-frame spark + stagger captures cleanly.
