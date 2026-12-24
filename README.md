# Vanguard Arena: Bang Bang × Lunacia — Unity 6 LTS / C# Action RPG & Live-Ops Architecture

A full-featured 2D top-down action-roguelite & live-ops production build in **Unity 6 LTS (`6000.0.85f2`, C#)** combining **Bang Bang 8-directional tanks** with **Sky Mavis (Axie Infinity) companions, Chimera enemies & bosses**, persistent **RPG Inventory/Forge (`3-to-1` Merge)**, **Permanent Armory Talents**, **4 Campaign Stages**, **Gacha Supply Chests with 5-pull Pity**, **Daily Missions**, **10-Tier Season Pass**, and a **Sandbox F2P Storefront** — all engineered on top of a **zero-GC Pure C# Core** sustaining **90–100 FPS and 0.0 KB GC/frame at 100+ active units in WebGL**.

> **Playable Live WebGL Demo (Public, No Login):** [https://iamtomnotjerry.github.io/vanguard-arena/](https://iamtomnotjerry.github.io/vanguard-arena/)
> **Live-Ops & Monetization Spec:** [docs/MONETIZATION_AND_LIVEOPS.md](docs/MONETIZATION_AND_LIVEOPS.md)
> **Tech Stack:** Unity 6 LTS (`6000.0.85f2`) · C# · Assembly Definitions (`.asmdef`) · ScriptableObjects · uGUI · Spine 3.8 Baked Atlases · NUnit · GitHub Actions CI

---

## Visual Showcase (Captured Live from Unity 6 LTS WebGL)

| 1. Production Hub — Campaign, Bang Bang Tanks & Sky Mavis Axies | 2. RPG Inventory, Equipment Loadout & 3-to-1 Forge |
| :---: | :---: |
| ![Deploy & Campaign Hub](docs/hub-deploy.png) | ![RPG Inventory & Forge](docs/hub-inventory.png) |

| 3. Permanent Armory Upgrades (6 Stat Trees, Lv 0–10) | 4. Supply Chests (5-Pull Pity) & F2P Storefront |
| :---: | :---: |
| ![Armory Upgrades](docs/hub-talents.png) | ![Shop, Gacha & Storefront](docs/hub-shop.png) |

| 5. Daily Missions & 10-Tier Lunacia Season Pass | 6. Active Combat — Steel Tank + Puffy Axie + Boss Bar + 3-Skill Hotbar |
| :---: | :---: |
| ![Missions & Season Pass](docs/hub-missions.png) | ![Active Combat with Boss Bar and Skill Hotbar](docs/combat-action.png) |

| 7. Axie Skill Cards Level-Up Draft | 8. 104 Mixed Tank & Chimera Units (`90–100 FPS`, `0.0 KB` GC/Frame) |
| :---: | :---: |
| ![Axie Part Skill Cards Level-Up](docs/combat-levelup.png) | ![Debug Overlay & Profiler Telemetry at 104 Units](docs/debug-telemetry-100-tanks.png) |

---

## Production Gameplay & Live-Ops Features

- **Dual-Squad Combat (`Bang Bang` × `Sky Mavis`):** Pair 3 playable 8-directional tanks (`Steel`, `Flying Wing`, `Panda Po` — each with an active signature **Ultimate `[Q]`**) with 4 orbiting **Sky Mavis Starter Axies** (`Buba Beast`, `Puffy Aquatic`, `Momo Bird`, `Olek Plant` — each granting class passives, independent `SpatialHashGrid` fire, and a unique active **Tactical Skill `[E]`**).
- **9 Enemy & Dual-Boss Roster:** Mixed waves of Bang Bang tanks (`Flying-Wing`, `Panda Po`, `War-Machine Brute`) and 6-frame Spine-baked **Sky Mavis Chimeras** (`Slime`, `Alpha Wolf`, `Dryad Arcane Mage` ranged kiting FSM, `Treant Guardian`, **`Werewolf Alpha` Boss**, and **`Bear Dad Titan` Overlord** with minion summon & 14-way radial volleys).
- **Long-Term Meta & RPG Progression (Auto-Saved JSON):**
  - **4 Campaign Chapters** (`Frozen Outpost`, `Mossy Temple`, `Citadel Siege`, `Lunacia Abyss`) unlocking progressively with `1.0x → 2.2x` loot multipliers.
  - **RPG Inventory & Forge:** 4 equipment slots (`Weapon`, `Armor`, `Helm`, `Shield`) × 4 rarities (`Common`, `Rare`, `Epic`, `Legendary`), `+1..+10` Gold enhancement, **3-to-1 rarity merge** preserving level & equipped status, and salvage.
  - **6 Permanent Armory Upgrades:** `Attack Core`, `Reactive Hull`, `Overclock Engine`, `Crit Matrix`, `Axie Bond`, `Greed Scanner` (Lv 0–10).
  - **Retention & F2P Monetization Architecture:** Transparent-rate Standard & Mythic Supply Chests with **5-pull Epic+ Pity**, **4 Daily Missions**, **10-Tier Season Pass** (Free & VIP tracks), **Sandbox IAP Storefront** (`Starter Vanguard Pack`, `Season Pass`, `Gem Packs`, `Rewarded Sponsor Supply Drop`), and **1× Free Sponsor Revive**.

---

## Core Engineering & Performance Architecture

| Pillar | Implementation | Verified Result |
| --- | --- | --- |
| **3-Assembly Architecture** | `VanguardArena.Core` (`noEngineReferences: true`), `VanguardArena.Runtime`, `VanguardArena.Editor` + typed `GameEventBus` | **23/23 NUnit tests** via `.NET 8` CI (`68 ms`) + **20/20 Unity EditMode tests** (`57 ms`) |
| **Zero-GC Memory & Pooling** | Generic LIFO `ObjectPool<T>` across enemies, projectiles, pickups, explosions, sparks, dash ghosts & damage popups + dirty-checked HUD strings | **0 B GC alloc** across 10,000 pool cycles (`100.0%` hit rate) · **0.0 KB GC/frame** live at 104 active WebGL units |
| **Spatial Indexing (DSA)** | Custom `SpatialHashGrid<T>` with packed 64-bit `(cx, cy)` integer keys (zero boxing), pooled buckets & expanding-ring `FindNearest` | **0 B GC alloc** · **9.2× fewer checks** vs brute `O(N)` at `N = 500` (`54` vs `500`); **14–15 vs 104** live in WebGL |
| **Pathfinding & AI (DSA + FSM)** | Custom `BinaryMinHeap<T>` + 8-dir `AStarPathfinder` with generation-stamped scratch arrays, zero-GC LOS fast-path, frame-budgeted repath queue (`<= 6/frame`), and 5-state Enemy FSM (`Chase`, `Attack`, `RangedKite`, `Staggered`, `BossTelegraph`) | **0 B GC alloc** across 200 searches (`0.090 ms/search`) · **90–100 FPS** at 104 mixed units in WebGL |
| **Custom Unity Editor Tools** | `WaveBalanceDesignerWindow` (`Tools → Vanguard Arena → Wave & Balance Designer`) + `WaveConfigInspector` + headless WebGL builder (`ArenaProjectBuilder`) | Shared Core `WaveConfigValidator` prevents broken archetype IDs or invalid stats before Play Mode |

---

## System Architecture

```mermaid
flowchart LR
    subgraph Core["VanguardArena.Core (Pure C#, noEngineReferences)"]
        Math["Vec2 / GridCoord"]
        Pool["ObjectPool&lt;T&gt;"]
        Spatial["SpatialHashGrid&lt;T&gt;"]
        AStar["BinaryMinHeap + AStarPathfinder"]
        FSM["FiniteStateMachine&lt;T&gt;"]
        Combat["CombatStats + Combo + Ultimate + Buffs"]
        Waves["WaveDirector + WaveConfigValidator"]
        Meta["MetaProgressionService<br/>(Inventory, Forge, Talents, Pity, Pass, Store)"]
    end

    subgraph Runtime["VanguardArena.Runtime (Unity MonoBehaviours &amp; SO)"]
        SO["ScriptableObjects<br/>(ArenaBalanceSO, WaveConfigSO)"]
        Profile["PlayerProfileManager (Auto-Save JSON)"]
        Atlas["BangBangAtlasLibrary (Tanks + Baked Spine 3.8 + Gear)"]
        GM["GameManager (Pools, Repath Budget, Simulation, Telemetry)"]
        Map["ArenaGridMap (JSON Obstacles, Crates, LOS, A* Debug)"]
        Entities["PlayerController, AxieCompanion, EnemyAgent (FSM), VFX"]
        Bus["GameEventBus"]
        UI["LiveOpsHubController (5 Tabs) + ArenaHudController (Skill Bar)"]
    end

    subgraph Editor["VanguardArena.Editor (Editor Only)"]
        Tool["WaveBalanceDesignerWindow &amp; WaveConfigInspector"]
        Builder["ArenaProjectBuilder (Texture Importer, Scene &amp; WebGL CLI)"]
    end

    Core --> Runtime
    SO --> GM
    Profile --> GM
    Atlas --> GM
    GM --> Map
    GM --> Entities
    GM --> Bus --> UI
    Tool --> SO
    Tool --> Waves
    Builder --> Runtime
```

---

## Controls & Live Engineering Toggles

| Input | Action |
| --- | --- |
| `WASD` / `Arrow Keys` | Drive tank (8-directional chassis animation) |
| `Space` | Boost Dash (invulnerability frames + afterimage trail) |
| `E` | Trigger **Sky Mavis Axie Active Skill** (`Inferno Roar`, `Tidal Freeze`, `Feather Tempest`, `Verdant Sanctuary`) |
| `Q` / `Right-Click` | Unleash **Tank Signature Ultimate** (`Arc Reactor Nova`, `Zero Buster Barrage`, `Dragon Warrior Slam`) |
| `F` | Toggle Auto-Aim vs Manual Mouse Aim |
| `1` / `2` / `3` or Click | Draft Axie / Tank Level-Up Module |
| `F1` (or top-right pill) | Expand **Engineering Profiler & Benchmark Drawer** |
| `P` / `H` / `G` | Toggle **Object Pooling**, **Spatial Hash Grid**, and **Debug Overlay** (AABBs, spatial cells, A\* paths) |
| `T` / `B` | Spawn **+100 Mixed Tank & Chimera Stress Batch** / Spawn **Chimera Boss** |
| `M` / `Esc` | Toggle Audio / Pause or Return to Live-Ops Hub |

---

## Running Locally

### 1. Run Pure C# Core, Live-Ops & Zero-GC Benchmark Tests (no Unity required)
```bash
dotnet test tests/VanguardArena.Core.Tests/VanguardArena.Core.Tests.csproj -c Release --logger "console;verbosity=detailed"
```

### 2. Open in Unity 6 LTS (`6000.0.85f2`)
1. Open the repository root (`vanguard-arena`) in Unity 6 LTS (`6000.0.85f2`).
2. Open `Assets/Scenes/MainArena.unity` and press **Play** (or run `Tools → Vanguard Arena → 1. Build Scene & Default Assets`).
3. Open `Tools → Vanguard Arena → Wave & Balance Designer` to inspect/edit the 9-archetype, 5-wave config.
4. Run EditMode tests in **Window → General → Test Runner** (`20/20` tests).

---

## Asset Attribution

All C# gameplay systems, pure C# core algorithms (`ObjectPool<T>`, `SpatialHashGrid<T>`, `BinaryMinHeap<T>`, `AStarPathfinder`, `FiniteStateMachine<T>`, `WaveDirector`), Live-Ops & monetization services (`MetaProgressionService`, `PlayerProfileManager`, `LiveOpsHubController`), Unity Editor tools, WebGL build automation, and NUnit test suites are **100% original code**. Tank/battlefield sprites & explosions are referenced from *Bang Bang Classic*, and Axie/Chimera/RPG equipment art assets are referenced from the *Sky Mavis Axie Standard Assets (Game Jam 2023)* strictly for non-commercial technical portfolio and educational demonstration.
