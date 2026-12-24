# Vanguard Arena — Production Live-Ops, Retention & Monetization Architecture

This document explains how **Vanguard Arena: Bang Bang × Lunacia** is architected beyond a single-run prototype into a **long-term, retention-driven, F2P-monetizable** Unity 6 LTS (C#) game ready for real payment & backend integration.

---

## 1. Core + Meta Retention Loop

```mermaid
flowchart LR
    Deploy["1. Deploy Squad<br/>(Stage + Tank + Axie Pet)"] --> Combat["2. Action Combat<br/>(WASD, SPACE Dash, E Skill, Q Ult)"]
    Combat --> LevelUp["3. In-Run Roguelite Draft<br/>(8 Axie/Tank Skill Modules)"]
    LevelUp --> Boss["4. Chimera Boss Encounter<br/>(Werewolf Alpha / Bear Dad Titan)"]
    Boss --> Settle["5. Post-Run Settlement<br/>(Gold, Gems, Cmd XP, Pass XP, Gear Drop)"]
    Settle --> Inventory["6. Inventory & Forge<br/>(Equip, Enhance +1..+10, Merge 3-to-1)"]
    Settle --> Armory["7. Permanent Armory Talents<br/>(6 Stat Trees Lv 0..10)"]
    Settle --> Pass["8. Daily Missions &<br/>10-Tier Season Pass"]
    Inventory --> Deploy
    Armory --> Deploy
    Pass --> Shop["9. Supply Chests & Store<br/>(Pity 5/5, Starter Pack, VIP Pass)"]
    Shop --> Inventory
```

---

## 2. Dual-Currency Economy & Sinks (Anti-Inflation Design)

| Currency | Sources (Faucets) | Primary Sinks |
| --- | --- | --- |
| **Gold (Soft Currency)** | Enemy kills (`4G × stageMult`), Boss kills (`+110G`), Stage Clear Bonus (`220–900G`), Salvaging spare gear, Daily Missions, Free Season Pass, Rewarded Sponsor Supply Drop | Permanent Armory Talents (quadratic scaling `90 + 75L + 20L²`), Gear Enhancement (`+1` to `+10`), Standard Supply Chests (`150G`) |
| **Lunacia Gems (Hard Currency)** | Commander Level-Up (`+15`), Boss defeats (`+15`), Stage Clears (`+25..120`), Daily Missions (`+20..60`), VIP Season Pass tiers, Storefront IAP packs | Mythic Lunacia Chests (`80 Gems`, guaranteed Rare+ & **5-pull Epic+ Pity**) |
| **Chest Keys** | Starter profile (`1`), Free Season Pass milestones (Tier 3/6/9) | Opens Standard Supply Chests before spending Gold |

---

## 3. Ethical F2P Monetization Pillars (Implemented in Sandbox Mode)

All storefront SKUs live in pure C# [`MetaProgressionService.StoreCatalog`](../Assets/Scripts/Core/Meta/MetaServices.cs) and emit structured `PurchaseReceiptData` records ready to swap the local sandbox handler for **Unity IAP**, **Stripe WebGL Checkout**, or **Ronin/Sky Mavis Wallet**:

1. **High-Value One-Time Starter Pack (`$1.99` Demo):** Grants `1x Epic Weapon + 300 Gems + 1,000 Gold`, guarded by `StarterPackPurchased` idempotency.
2. **10-Tier Lunacia Season Pass (`$4.99` Demo):** Unlocks the Premium Track (`Gems`, `Epic Armor` at Tier 5, `Legendary Weapon` at Tier 10) plus a `+25%` Gold Boost across runs.
3. **Gem Packs (`$0.99` / `$4.99` Demo):** Transparent Mythic Chest pricing with **100% disclosed drop rates** (`50% Rare / 38% Epic / 12% Legendary`) and hard **5-pull Epic+ Pity** (`MythicPityCounter`).
4. **Opt-In Rewarded Ad Hooks (`FREE AD` & `Free Sponsor Revive`):**
   - **Sponsor Supply Drop** in Shop (`+120 Gold & +15 Gems`).
   - **1× Per-Run Free Sponsor Revive** on defeat (restores 100% HP + invulnerability shockwave) — proven highest-converting retention/ad placement in Vampire-Survivors / Archero genre games.

---

## 4. Production Backend Migration Path

Because **100% of economy, inventory, forge, pity, mission, pass, and receipt math** lives inside `VanguardArena.Core` (`noEngineReferences: true`), the exact same compiled `.NET 8` assembly can run server-side inside an ASP.NET Core / PlayFab / Supabase Edge authority server to prevent client-side save tampering while keeping Unity WebGL / Mobile thin and deterministic.
