# Fang & Forge (Directional Melee & Field Medicine): Expected Outcome & Success Criteria

*Original success criteria authored 2026-12-24 and unified into **Fang & Forge** (`fangforge`). See [scope-check.md](scope-check.md) for the VS `1.22.7` / `1.23` baseline check.*

| Gameplay Dimension | Vanilla Vintage Story Baseline | Expected Experience With Fang & Forge (Full Combat + Medicine Pillar) |
| --- | --- | --- |
| **Melee Combat Feel** | Single-point stiff click-trading & walking backward | Tactile directional swings feeding monster hit-zones, weapon-specific reach/arc, hit-stop sparks, shields, & timed parries |
| **Weapon & Armor Variety** | Strict linear tier ladder (`highest tier falx wins everything`) | Genuine tactical triangle: Spear reach/brace, Blade flesh bleed & tail sever, Blunt armor-crush & head KO, Bow/Crossbow/Harpoon penetration |
| **Enemy AI Behavior** | Blindly sprints shortest line toward player until dead | Telegraphed windups, pack flanking, retreating wounded wildlife, blocking humanoid/clockwork foes |
| **Health & Recovery Tension** | Flat HP-only recovery | Distinct, recoverable battlefield traumas (`Bleed, Fracture, Concussion, Sepsis`) requiring 3-second tactical pauses & real supplies |
| **Cavern & Forest Danger** | Predictable kiting once clothed | High-respect survival tension from Stone Age through endgame Steel & Elder hunts |

- **50-Hour Playthrough Benchmarks:** Players regularly swap between at least 2 weapon archetypes (`reach/pierce vs blunt/shield vs ranged`); `< 5%` of fights resolve by holding S + M1 spam; zero unavoidable unfair one-hit deaths (`all lethal enemy strikes carry >= 450ms visual+audio windup`).
- **Automated & Live Verification Proof:** Deterministic headless combat arena suite driving `1st & 3rd person` swings, verified timed parry spark + stagger window (`180ms` window check), weapon wall-bounce indoors check, blunt-vs-plate vs slash-vs-plate damage assertions, full `Bleed -> Bandage -> Clear` & `Fracture -> Splint -> Speed Restore` trauma recovery lifecycle checks, and save/reopen persistence of active wounds cleanly under stock `VintagestoryServer.exe`.
- **Vintage Story Editor Capabilities Proven:** Millisecond animation pose & hit-stop timing debugger (`vs_use_item` parity + frame capture diffs), live weapon capsule arc visualizer, and AI tactical state HUD inspector.
- **Kill / Pivot Criteria:** If multiplayer latency (`> 120ms`) makes client-side directional swing + `180ms` parry confirmation feel sluggish/unresponsive on dedicated servers, switch parry validation to **Client-Predicted Forgiving Guard + Server Lag-Compensated Rewind (`<= 150ms`)** and reduce strict 4-angle directional lock to **2-mode (`Slash vs Overhead/Thrust` + Timed Parry)**.
