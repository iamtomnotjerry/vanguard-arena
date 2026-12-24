# Vanguard Arena — Unity 6 LTS / C# 2D Action Systems & Performance Architecture

A 2D top-down tank survival arena built in **Unity 6 LTS (`6000.0.85f2`, C#)** demonstrating modular gameplay systems architecture, zero-GC memory management, applied data structures & algorithms (`SpatialHashGrid<T>`, `BinaryMinHeap<T>`, generation-stamped `AStarPathfinder`), custom Unity Editor tooling, and automated NUnit testing.

> **Playable WebGL Demo (Public, No Login):** [https://iamtomnotjerry.github.io/vanguard-arena/](https://iamtomnotjerry.github.io/vanguard-arena/)
> **Tech Stack:** Unity 6 LTS (`6000.0.85f2`) · C# · Assembly Definitions (`.asmdef`) · ScriptableObjects · uGUI · NUnit · GitHub Actions CI

---

## Visual Showcase

| Tank Hangar — Frozen Fortress | Tank Hangar — Jungle Ruins |
| :---: | :---: |
| ![Tank Hangar on Frozen Fortress](docs/hangar-frozen.png) | ![Tank Hangar on Jungle Ruins](docs/hangar-jungle.png) |

| Active Combat — 8-Dir Tanks, Crates & Medkits | Live Engineering Profiler & Debug Overlay (`100` Tanks, `0.0 KB` GC/Frame) |
| :---: | :---: |
| ![Active Combat on Frozen Fortress](docs/combat-action.png) | ![Debug Overlay and Profiler Telemetry at 100 Active Tanks](docs/debug-telemetry-100-tanks.png) |

---

## Key Engineering Highlights

| Pillar | Implementation | Verification |
| --- | --- | --- |
| **Modular 3-Assembly Architecture** | Strict `.asmdef` boundaries: `VanguardArena.Core` (`noEngineReferences: true`), `VanguardArena.Runtime`, `VanguardArena.Editor` + typed `GameEventBus` decoupling simulation from uGUI | Pure C# Core compiles & passes **14/14 NUnit tests** via `dotnet test` (CI) and **11/11 EditMode tests** in Unity Test Framework |
| **Memory & Object Pooling** | Generic LIFO `ObjectPool<T>` pre-warmed for enemy tanks, player/boss shells, XP crystals/medkits, multi-frame explosions, sparks, dash ghosts, and pooled damage popups; dirty-checked HUD text updates | **0 B GC alloc** across 10,000 `Get/Release` cycles (`100.0%` pool reuse) · Live WebGL steady state: **0.0 KB GC/frame** at 100 active tanks + **Pool ON/OFF `[P]`** toggle |
| **Spatial Indexing (DSA)** | Custom `SpatialHashGrid<T>` using packed 64-bit `(cx, cy)` integer keys (zero boxing), pooled bucket lists, and expanding-ring `FindNearest` | **0 B GC alloc** on warm query buffer · **9.2× fewer candidate checks** vs brute-force `O(N)` at `N = 500` (`54` vs `500`), **13 vs 100** live at 100 tanks + **Spatial Grid ON/OFF `[H]`** toggle |
| **Pathfinding & AI (DSA + FSM)** | Custom `BinaryMinHeap<T>` + 8-directional `AStarPathfinder` with diagonal corner-cutting guard, **generation-stamped** scratch arrays (eliminates `O(W×H)` `Array.Clear`), zero-GC direct LOS fast-path, frame-budgeted repath queue (`<= 6` searches/frame), and `FiniteStateMachine<EnemyStateId>` (including Boss telegraph + 10-way radial volley) | **0 B GC alloc** across 200 searches (`0.090 ms/search` on 34×22 grid) · **90–119 FPS** in WebGL at 100 active tanks + live **Debug Overlay `[G]`** rendering obstacle colliders, active spatial cells & A\* paths |
| **2D Animation & Data-Driven Maps** | Runtime sprite-atlas slicer (`BangBangAtlasLibrary`) parsing exact JSON frame rects & registration pivots for 8-directional animated tank hulls, independent 360° recoil turrets, multi-frame explosions, and JSON map obstacle + destructible crate layouts | 3 playable tanks (`Steel`, `Flying Wing`, `Panda Po`), 2 distinct battlefields (`Frozen Fortress`, `Jungle Ruins`), destructible supply crates dropping `+30 HP` medkits |
| **Custom Unity Editor Tooling** | `WaveBalanceDesignerWindow` (`Tools → Vanguard Arena → Wave & Balance Designer`) + custom `WaveConfigInspector`: split-pane wave/archetype authoring, live spawn-curve chart, shared `WaveConfigValidator`, and JSON Import/Export | Shared Core validator catches broken archetype IDs or invalid stats before Play Mode; CLI build pipeline (`ArenaProjectBuilder`) |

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
        Combat["CombatStats + DamageCalculator"]
        Waves["WaveDirector + WaveConfigValidator"]
    end

    subgraph Runtime["VanguardArena.Runtime (Unity MonoBehaviours &amp; SO)"]
        SO["ScriptableObjects<br/>(ArenaBalanceSO, WaveConfigSO)"]
        Atlas["BangBangAtlasLibrary<br/>(JSON Sprite Slicer &amp; Cache)"]
        GM["GameManager<br/>(Pools, Repath Budget, Simulation, Telemetry)"]
        Map["ArenaGridMap<br/>(JSON Obstacles, Crates, LOS, A* Debug)"]
        Entities["PlayerController, EnemyAgent (FSM),<br/>ProjectileEntity, XpGemEntity, VFX"]
        Bus["GameEventBus"]
        HUD["ArenaHudController (uGUI Hangar + Dirty-Checked HUD)"]
    end

    subgraph Editor["VanguardArena.Editor (Editor Only)"]
        Tool["WaveBalanceDesignerWindow &amp; WaveConfigInspector<br/>(Spawn Chart, Validation, JSON I/O)"]
        Builder["ArenaProjectBuilder<br/>(Texture Importer, Scene &amp; WebGL CLI Builder)"]
    end

    SO --> GM
    Atlas --> GM
    Core --> Runtime
    GM --> Map
    GM --> Entities
    GM --> Bus --> HUD
    Tool --> SO
    Tool --> Waves
    Builder --> Runtime
```

---

## Verified Core Micro-Benchmarks (`.NET 8 Release`, NUnit)

Measured deterministically via [`PerformanceBenchmarkTests.cs`](tests/VanguardArena.Core.Tests/PerformanceBenchmarkTests.cs) (`GC.GetAllocatedBytesForCurrentThread()` + `Stopwatch`):

| Benchmark | Workload | Measured Result | Managed Allocation |
| --- | --- | --- | --- |
| `ObjectPool<T>` | 10,000 `Get`/`Release` cycles (pre-warmed) | `100.0%` pool hit rate | **0 B** |
| `SpatialHashGrid<T>` vs Brute-Force `O(N)` | `N = 500` entities, 1,000 radius queries | `54` vs `500` checks/query (**9.2× reduction**) | **0 B** |
| `AStarPathfinder` (Generation-Stamped) | 34×22 arena with obstacles, 200 searches | `0.090 ms/search` (`206` nodes expanded) | **0 B** |

And verified live in **Unity 6 LTS WebGL** (`100` active enemies spawned via `[T]`):
- **Frame Rate:** `90–119 FPS` (`9.3–11.1 ms`)
- **GC Alloc / Frame:** `0.0 KB`
- **Pool Reuse Rate:** `100.0%`
- **Spatial Query Checks:** `13` vs `100` brute-force `O(N)`

---

## Controls & Live Engineering Toggles

| Input | Action |
| --- | --- |
| `WASD` / `Arrow Keys` | Drive tank (8-directional chassis animation) |
| `Space` | Boost Dash (invulnerability frames + afterimage trail) |
| `F` | Toggle Auto-Aim vs Manual Mouse Aim |
| `1` / `2` / `3` or Click | Select Level-Up Upgrade Module |
| `F1` (or top-right pill) | Expand / Collapse **Engineering Profiler & Benchmark Drawer** |
| `P` | Toggle **Object Pooling ON/OFF** (`ObjectPool<T>` vs `Instantiate/Destroy`) |
| `H` | Toggle **Spatial Hash Grid ON/OFF** (`SpatialHashGrid` vs `O(N)` brute-force) |
| `G` | Toggle **Live Debug Overlay** (crimson obstacle colliders, cyan spatial cells, gold A\* paths) |
| `T` | Spawn **+100 Tank Stress Batch** to benchmark FPS, GC, and query reduction live |
| `M` | Toggle BGM & SFX Audio |
| `Esc` | Pause / Resume / Return to Hangar |

---

## Running Locally

### 1. Run Pure C# Core Unit Tests & Zero-GC Benchmarks (no Unity required)
```bash
dotnet test tests/VanguardArena.Core.Tests/VanguardArena.Core.Tests.csproj -c Release --logger "console;verbosity=detailed"
```

### 2. Open in Unity 6 LTS (`6000.0.85f2`)
1. Open the repository root (`vanguard-arena`) in Unity 6 LTS (`6000.0.85f2`).
2. Open `Assets/Scenes/MainArena.unity` and press **Play** (or run `Tools → Vanguard Arena → 1. Build Scene & Default Assets`).
3. Open the custom authoring tool via `Tools → Vanguard Arena → Wave & Balance Designer`.
4. Run EditMode tests in **Window → General → Test Runner** (`11/11` tests).

---

## Asset Attribution

All C# gameplay systems, pure C# core algorithms (`ObjectPool<T>`, `SpatialHashGrid<T>`, `BinaryMinHeap<T>`, `AStarPathfinder`, `FiniteStateMachine<T>`, `WaveDirector`), Unity Editor tools, WebGL build automation, and NUnit test suites in this repository are **100% original code**. The 2D tank sprite sheets, battlefield backgrounds, explosions, props, and sound effects are referenced from *Bang Bang Classic* solely for non-commercial technical portfolio and educational demonstration.
