using System;
using System.Collections.Generic;
using NUnit.Framework;
using VanguardArena.Core.Combat;
using VanguardArena.Core.Math;
using VanguardArena.Core.Meta;
using VanguardArena.Core.Pathfinding;
using VanguardArena.Core.Pooling;
using VanguardArena.Core.Spatial;
using VanguardArena.Core.StateMachine;
using VanguardArena.Core.Waves;

namespace VanguardArena.Tests.EditMode
{
    [TestFixture]
    public sealed class CoreSystemsTests
    {
        private sealed class DummySpatialEntity : ISpatialEntity
        {
            public int SpatialId { get; }
            public Vec2 Position { get; set; }
            public float CollisionRadius { get; }

            public DummySpatialEntity(int id, Vec2 pos, float radius = 0.5f)
            {
                SpatialId = id;
                Position = pos;
                CollisionRadius = radius;
            }
        }

        private sealed class DummyPooledObj
        {
            public int Id;
            public bool Active;
        }

        private enum DemoState { Idle, Chase, Attack }

        private sealed class RecordingState : IState
        {
            public int Enters;
            public int Ticks;
            public int Exits;
            public float AccumulatedDt;

            public void OnEnter() => Enters++;
            public void OnTick(float deltaTime) { Ticks++; AccumulatedDt += deltaTime; }
            public void OnExit() => Exits++;
        }

        // --- BinaryMinHeap Tests ---

        [Test]
        public void BinaryMinHeap_MaintainsSortedPopOrder_UnderRandomStress()
        {
            var heap = new BinaryMinHeap<int>(8);
            var rng = new Random(42);
            const int count = 2000;
            var expected = new List<int>(count);

            for (int i = 0; i < count; i++)
            {
                int val = rng.Next(-5000, 5000);
                heap.Push(val);
                expected.Add(val);
            }

            expected.Sort();
            Assert.That(heap.Count, Is.EqualTo(count));

            for (int i = 0; i < count; i++)
            {
                Assert.That(heap.Pop(), Is.EqualTo(expected[i]));
            }

            Assert.That(heap.Count, Is.EqualTo(0));
        }

        // --- AStarPathfinder Tests ---

        [Test]
        public void AStarPathfinder_RoutesAroundWall_AndPreventsDiagonalCornerCutting()
        {
            var pathfinder = new AStarPathfinder(10, 10);
            // Vertical wall at x = 4 from y = 0..7 leaving gap at y = 8..9
            for (int y = 0; y <= 7; y++)
            {
                pathfinder.SetBlocked(4, y, true);
            }

            var path = new List<GridCoord>(64);
            bool found = pathfinder.TryFindPath(new GridCoord(1, 2), new GridCoord(8, 2), path);

            Assert.That(found, Is.True);
            Assert.That(path[0], Is.EqualTo(new GridCoord(1, 2)));
            Assert.That(path[path.Count - 1], Is.EqualTo(new GridCoord(8, 2)));

            for (int i = 0; i < path.Count; i++)
            {
                Assert.That(pathfinder.IsBlocked(path[i].X, path[i].Y), Is.False,
                    $"Path stepped on blocked cell {path[i]}");

                if (i > 0)
                {
                    int dx = path[i].X - path[i - 1].X;
                    int dy = path[i].Y - path[i - 1].Y;
                    if (dx != 0 && dy != 0)
                    {
                        Assert.That(pathfinder.IsBlocked(path[i - 1].X + dx, path[i - 1].Y), Is.False,
                            "Diagonal move cut through horizontal obstacle corner.");
                        Assert.That(pathfinder.IsBlocked(path[i - 1].X, path[i - 1].Y + dy), Is.False,
                            "Diagonal move cut through vertical obstacle corner.");
                    }
                }
            }
        }

        [Test]
        public void AStarPathfinder_ReturnsFalse_WhenTargetUnreachable()
        {
            var pathfinder = new AStarPathfinder(8, 8);
            for (int y = 0; y < 8; y++)
            {
                pathfinder.SetBlocked(3, y, true);
            }

            var path = new List<GridCoord>();
            bool found = pathfinder.TryFindPath(new GridCoord(1, 4), new GridCoord(6, 4), path);

            Assert.That(found, Is.False);
            Assert.That(path.Count, Is.EqualTo(0));
        }

        [Test]
        public void AStarPathfinder_GenerationStamping_ProducesConsistentResultsAcrossRepeatedRuns()
        {
            var pathfinder = new AStarPathfinder(16, 16);
            for (int x = 3; x <= 12; x++)
            {
                pathfinder.SetBlocked(x, 8, true);
            }

            var firstPath = new List<GridCoord>();
            var repeatPath = new List<GridCoord>();
            Assert.That(pathfinder.TryFindPath(new GridCoord(8, 2), new GridCoord(8, 14), firstPath), Is.True);

            for (int run = 0; run < 20; run++)
            {
                Assert.That(pathfinder.TryFindPath(new GridCoord(8, 2), new GridCoord(8, 14), repeatPath), Is.True);
                Assert.That(repeatPath, Is.EqualTo(firstPath));
            }
        }

        // --- SpatialHashGrid Tests ---

        [Test]
        public void SpatialHashGrid_RadiusQuery_MatchesBruteForceOracleAcross500Entities()
        {
            var grid = new SpatialHashGrid<DummySpatialEntity>(cellSize: 3f, expectedEntities: 512);
            var rng = new Random(1337);
            var all = new List<DummySpatialEntity>(500);

            for (int i = 0; i < 500; i++)
            {
                float x = (float)(rng.NextDouble() * 60.0 - 30.0);
                float y = (float)(rng.NextDouble() * 60.0 - 30.0);
                var entity = new DummySpatialEntity(i, new Vec2(x, y), 0.45f);
                all.Add(entity);
                grid.Insert(entity);
            }

            var queryCenter = new Vec2(4.2f, -3.7f);
            const float queryRadius = 5.5f;

            var gridResults = new List<DummySpatialEntity>(64);
            grid.QueryRadius(queryCenter, queryRadius, gridResults, includeEntityRadius: true);

            var bruteIds = new HashSet<int>();
            foreach (DummySpatialEntity e in all)
            {
                float r = queryRadius + e.CollisionRadius;
                if (Vec2.DistanceSquared(queryCenter, e.Position) <= r * r)
                {
                    bruteIds.Add(e.SpatialId);
                }
            }

            var gridIds = new HashSet<int>();
            foreach (DummySpatialEntity e in gridResults)
            {
                gridIds.Add(e.SpatialId);
            }

            Assert.That(gridIds, Is.EquivalentTo(bruteIds));
            Assert.That(grid.LastQueryCandidatesChecked, Is.LessThan(all.Count),
                "Spatial grid should inspect significantly fewer candidates than brute-force N.");
        }

        [Test]
        public void SpatialHashGrid_TracksCellMigrationAndRemoval_AndFindsExactNearest()
        {
            var grid = new SpatialHashGrid<DummySpatialEntity>(cellSize: 2f);
            var a = new DummySpatialEntity(1, new Vec2(10f, 10f));
            var b = new DummySpatialEntity(2, new Vec2(-8f, -8f));
            var c = new DummySpatialEntity(3, new Vec2(1.5f, 1.0f));

            grid.Insert(a);
            grid.Insert(b);
            grid.Insert(c);

            Assert.That(grid.FindNearest(Vec2.Zero, 20f), Is.SameAs(c));

            // Migrate entity 'a' closer to origin than 'c'
            a.Position = new Vec2(0.5f, 0.25f);
            grid.UpdatePosition(a);
            Assert.That(grid.FindNearest(Vec2.Zero, 20f), Is.SameAs(a));

            // Remove 'a' -> nearest falls back to 'c'
            Assert.That(grid.Remove(a), Is.True);
            Assert.That(grid.EntityCount, Is.EqualTo(2));
            Assert.That(grid.FindNearest(Vec2.Zero, 20f), Is.SameAs(c));
        }

        // --- ObjectPool Tests ---

        [Test]
        public void ObjectPool_PrewarmsReusesAndEnforcesMaxCapacity()
        {
            int nextId = 1;
            int destroyed = 0;

            var pool = new ObjectPool<DummyPooledObj>(
                factory: () => new DummyPooledObj { Id = nextId++ },
                onGet: x => x.Active = true,
                onRelease: x => x.Active = false,
                onDestroy: _ => destroyed++,
                initialCapacity: 4,
                maxCapacity: 3);

            pool.Prewarm(3);
            Assert.That(pool.TotalCreated, Is.EqualTo(3));
            Assert.That(pool.InactiveCount, Is.EqualTo(3));

            var a = pool.Get();
            var b = pool.Get();
            var c = pool.Get();
            var d = pool.Get(); // Exceeds prewarmed count -> creates 4th

            Assert.That(pool.TotalCreated, Is.EqualTo(4));
            Assert.That(pool.ActiveCount, Is.EqualTo(4));
            Assert.That(pool.PoolHits, Is.EqualTo(3));

            pool.Release(a);
            pool.Release(b);
            pool.Release(c);
            pool.Release(d); // Exceeds maxCapacity (3) -> invokes onDestroy

            Assert.That(pool.InactiveCount, Is.EqualTo(3));
            Assert.That(pool.ActiveCount, Is.EqualTo(0));
            Assert.That(destroyed, Is.EqualTo(1));
        }

        // --- FSM Tests ---

        [Test]
        public void FiniteStateMachine_InvokesLifecycleHooksInStrictOrder()
        {
            var fsm = new FiniteStateMachine<DemoState>();
            var idle = new RecordingState();
            var chase = new RecordingState();
            fsm.RegisterState(DemoState.Idle, idle);
            fsm.RegisterState(DemoState.Chase, chase);

            int transitions = 0;
            fsm.StateChanged += (_, __) => transitions++;

            fsm.SetInitialState(DemoState.Idle);
            fsm.Tick(0.25f);
            Assert.That(fsm.TransitionTo(DemoState.Idle), Is.False);
            Assert.That(fsm.TransitionTo(DemoState.Chase), Is.True);
            fsm.Tick(0.5f);

            Assert.That(idle.Enters, Is.EqualTo(1));
            Assert.That(idle.Ticks, Is.EqualTo(1));
            Assert.That(idle.Exits, Is.EqualTo(1));
            Assert.That(chase.Enters, Is.EqualTo(1));
            Assert.That(chase.AccumulatedDt, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(transitions, Is.EqualTo(1));
        }

        // --- Combat & Waves Tests ---

        [Test]
        public void DamageCalculator_AppliesArmorMitigationAndCriticalMultiplier()
        {
            // 100 armor => 50% mitigation; non-crit
            DamageResult normal = DamageCalculator.Compute(100f, targetArmor: 100f, critChance: 0.25f, critMultiplier: 2f, roll01: 0.9f);
            Assert.That(normal.IsCritical, Is.False);
            Assert.That(normal.FinalDamage, Is.EqualTo(50f));

            // Crit triggered when roll < critChance
            DamageResult crit = DamageCalculator.Compute(100f, targetArmor: 100f, critChance: 0.25f, critMultiplier: 2f, roll01: 0.1f);
            Assert.That(crit.IsCritical, Is.True);
            Assert.That(crit.FinalDamage, Is.EqualTo(100f));
        }

        [Test]
        public void WaveConfigValidator_PassesDefaultDocument_AndDetectsBrokenConfigs()
        {
            WaveConfigDocument doc = WaveConfigValidator.CreateDefaultDocument();
            List<ValidationIssue> defaultIssues = WaveConfigValidator.Validate(doc);
            Assert.That(defaultIssues.Exists(i => i.IsError), Is.False,
                "Default balance document must contain zero errors.");

            // Introduce deliberate errors: negative HP + unknown archetype reference
            doc.Archetypes[0].MaxHp = -10f;
            doc.Waves[0].Groups[0].ArchetypeId = "missing_enemy";

            List<ValidationIssue> brokenIssues = WaveConfigValidator.Validate(doc);
            Assert.That(brokenIssues.FindAll(i => i.IsError).Count, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void WaveDirector_SchedulesSpawnsAndEscalatesIntoEndlessLoop()
        {
            WaveConfigDocument doc = WaveConfigValidator.CreateDefaultDocument();
            var director = new WaveDirector(doc.Waves);
            var spawns = new List<SpawnInstruction>(16);

            int totalSpawnedWave1 = 0;
            bool advanced = false;

            for (int step = 0; step < 300 && !advanced; step++)
            {
                advanced = director.Tick(0.1f, spawns);
                totalSpawnedWave1 += spawns.Count;
            }

            Assert.That(advanced, Is.True);
            Assert.That(director.DisplayWaveNumber, Is.EqualTo(2));
            Assert.That(totalSpawnedWave1, Is.GreaterThan(20));
        }

        [Test]
        public void ComboTracker_EscalatesMultipliersAndResetsAfterWindowExpires()
        {
            var combo = new ComboTracker();
            combo.Reset();
            Assert.That(combo.ScoreMultiplier, Is.EqualTo(1.0f));

            Assert.That(combo.RegisterKill(), Is.Null);
            Assert.That(combo.RegisterKill(), Is.Null);
            Assert.That(combo.RegisterKill(), Is.EqualTo("TRIPLE KILL!"));
            Assert.That(combo.ScoreMultiplier, Is.EqualTo(1.25f));

            combo.RegisterKill();
            Assert.That(combo.RegisterKill(), Is.EqualTo("RAMPAGE! 5x"));
            Assert.That(combo.ScoreMultiplier, Is.EqualTo(1.6f));
            Assert.That(combo.BestCombo, Is.EqualTo(5));

            combo.Tick(4.0f);
            Assert.That(combo.Count, Is.EqualTo(0));
            Assert.That(combo.ScoreMultiplier, Is.EqualTo(1.0f));
        }

        [Test]
        public void UltimateMeter_CapsAtFullChargeAndConsumesCleanly()
        {
            var ult = new UltimateMeter();
            ult.Reset(30f);
            Assert.That(ult.IsReady, Is.False);
            Assert.That(ult.TryConsume(), Is.False);

            ult.AddCharge(95f);
            Assert.That(ult.IsReady, Is.True);
            Assert.That(ult.Charge, Is.EqualTo(UltimateMeter.MaxCharge));
            Assert.That(ult.TryConsume(), Is.True);
            Assert.That(ult.Charge, Is.EqualTo(0f));
            Assert.That(ult.IsReady, Is.False);
        }

        [Test]
        public void BuffTimers_AppliesHasteAndMightMultipliersUntilExpiry()
        {
            var buffs = new BuffTimers();
            buffs.Reset();
            Assert.That(buffs.MoveSpeedMultiplier, Is.EqualTo(1.0f));
            Assert.That(buffs.DamageMultiplier, Is.EqualTo(1.0f));

            buffs.ApplyHaste(5f);
            buffs.ApplyMight(3f);
            Assert.That(buffs.HasHaste, Is.True);
            Assert.That(buffs.HasMight, Is.True);
            Assert.That(buffs.MoveSpeedMultiplier, Is.GreaterThan(1.3f));
            Assert.That(buffs.DamageMultiplier, Is.EqualTo(1.5f));

            buffs.Tick(3.5f);
            Assert.That(buffs.HasMight, Is.False);
            Assert.That(buffs.HasHaste, Is.True);

            buffs.Tick(2.0f);
            Assert.That(buffs.HasHaste, Is.False);
            Assert.That(buffs.MoveSpeedMultiplier, Is.EqualTo(1.0f));
        }

        // --- Live-Ops Meta, Inventory, Gacha Pity, Missions, Pass & Store Tests ---

        [Test]
        public void InventoryService_EquipsEnhancesMergesThreeToOneAndSalvagesCleanly()
        {
            PlayerProfileData profile = MetaProgressionService.CreateStarterProfile();
            profile.Gold = 1000;
            int initialCp = MetaProgressionService.ComputeMetaBonuses(profile).CombatPower;

            // Equip Rare Shield from starter kit -> increases CP
            GearItemData shield = profile.Inventory.Find(x => x.Slot == GearSlot.Shield);
            Assert.That(MetaProgressionService.EquipItem(profile, shield.Uid), Is.True);
            Assert.That(MetaProgressionService.ComputeMetaBonuses(profile).CombatPower, Is.GreaterThan(initialCp));

            // Enhance equipped weapon -> Level 2 & deducts gold
            GearItemData weapon = profile.Inventory.Find(x => x.Slot == GearSlot.Weapon && x.Equipped);
            int goldBefore = profile.Gold;
            Assert.That(MetaProgressionService.EnhanceItem(profile, weapon.Uid), Is.True);
            Assert.That(weapon.Level, Is.EqualTo(2));
            Assert.That(profile.Gold, Is.LessThan(goldBefore));

            // Add 1 more Common Weapon (now 3 Common Weapons total) -> Merge 3 -> 1 Rare Weapon preserving Lv2 & Equipped!
            profile.Inventory.Add(MetaProgressionService.CreateGearItem(profile, GearSlot.Weapon, GearRarity.Common));
            GearItemData merged = MetaProgressionService.TryMergeThreeOfKind(profile, GearSlot.Weapon, GearRarity.Common);
            Assert.That(merged, Is.Not.Null);
            Assert.That(merged.Rarity, Is.EqualTo(GearRarity.Rare));
            Assert.That(merged.Level, Is.EqualTo(2));
            Assert.That(merged.Equipped, Is.True);

            // Salvage an unequipped item refunds Gold; salvaging equipped item is rejected
            GearItemData spare = MetaProgressionService.CreateGearItem(profile, GearSlot.Helm, GearRarity.Common);
            profile.Inventory.Add(spare);
            Assert.That(MetaProgressionService.SalvageItem(profile, merged.Uid), Is.EqualTo(0));
            Assert.That(MetaProgressionService.SalvageItem(profile, spare.Uid), Is.GreaterThan(0));
        }

        [Test]
        public void TalentService_UpgradesPermanentTalentsAndIncreasesCombatPower()
        {
            PlayerProfileData profile = MetaProgressionService.CreateStarterProfile();
            profile.Gold = 500;
            int cpBefore = MetaProgressionService.ComputeMetaBonuses(profile).CombatPower;

            Assert.That(MetaProgressionService.UpgradeTalent(profile, TalentKind.AttackCore), Is.True);
            Assert.That(MetaProgressionService.UpgradeTalent(profile, TalentKind.AxieBond), Is.True);

            MetaStatBonuses after = MetaProgressionService.ComputeMetaBonuses(profile);
            Assert.That(after.CombatPower, Is.GreaterThan(cpBefore));
            Assert.That(after.BonusPetDamageMult, Is.GreaterThan(0f));
        }

        [Test]
        public void GachaSupplyService_EnforcesFivePullEpicPityGuarantee()
        {
            PlayerProfileData profile = MetaProgressionService.CreateStarterProfile();
            profile.Gems = 500;

            // Simulate 4 unlucky rolls (roll01 = 0.95 -> Rare) followed by 5th pull (pity triggers Epic+!)
            for (int i = 0; i < 4; i++)
            {
                GearItemData r = MetaProgressionService.OpenMythicChest(profile, roll01: 0.95, slotRoll0to3: i);
                Assert.That(r.Rarity, Is.EqualTo(GearRarity.Rare));
                Assert.That(profile.MythicPityCounter, Is.EqualTo(i + 1));
            }

            GearItemData pityItem = MetaProgressionService.OpenMythicChest(profile, roll01: 0.95, slotRoll0to3: 0);
            Assert.That(pityItem.Rarity, Is.GreaterThanOrEqualTo(GearRarity.Epic));
            Assert.That(profile.MythicPityCounter, Is.EqualTo(0));
        }

        [Test]
        public void MissionAndSeasonPass_TracksProgressAndGuardsDuplicateClaims()
        {
            PlayerProfileData profile = MetaProgressionService.CreateStarterProfile();
            MetaProgressionService.RecordRunMissions(profile, kills: 35, bestCombo: 6, bossesKilled: 1, stageCleared: true);

            Assert.That(MetaProgressionService.ClaimMission(profile, MissionKind.DefeatEnemies), Is.True);
            Assert.That(MetaProgressionService.ClaimMission(profile, MissionKind.DefeatEnemies), Is.False); // idempotent
            Assert.That(MetaProgressionService.ClaimMission(profile, MissionKind.DefeatBoss), Is.True);

            Assert.That(MetaProgressionService.GetSeasonPassTier(profile), Is.GreaterThanOrEqualTo(2));
            Assert.That(MetaProgressionService.ClaimSeasonPassTier(profile, 1, premiumTrack: false, out _), Is.True);
            Assert.That(MetaProgressionService.ClaimSeasonPassTier(profile, 1, premiumTrack: false, out _), Is.False);
            Assert.That(MetaProgressionService.ClaimSeasonPassTier(profile, 1, premiumTrack: true, out _), Is.False); // needs premium pass
        }

        [Test]
        public void StoreService_ProcessesOneTimePacksPremiumPassAndReceiptLedger()
        {
            PlayerProfileData profile = MetaProgressionService.CreateStarterProfile();
            int invBefore = profile.Inventory.Count;

            Assert.That(MetaProgressionService.ProcessStorePurchase(profile, "starter_pack_199", "2026-12-24T12:00:00Z", out _), Is.True);
            Assert.That(profile.StarterPackPurchased, Is.True);
            Assert.That(profile.Inventory.Count, Is.EqualTo(invBefore + 1));
            Assert.That(MetaProgressionService.ProcessStorePurchase(profile, "starter_pack_199", "2026-12-24T12:01:00Z", out _), Is.False);

            Assert.That(MetaProgressionService.ProcessStorePurchase(profile, "season_pass_499", "2026-12-24T12:02:00Z", out _), Is.True);
            Assert.That(profile.HasPremiumPass, Is.True);
            Assert.That(MetaProgressionService.ClaimSeasonPassTier(profile, 1, premiumTrack: true, out _), Is.True);
            Assert.That(profile.Receipts.Count, Is.EqualTo(2));
        }

        [Test]
        public void SettleRun_AwardsGoldGemsGearAndUnlocksNextCampaignStage()
        {
            PlayerProfileData profile = MetaProgressionService.CreateStarterProfile();
            Assert.That(MetaProgressionService.IsStageUnlocked(profile, 1), Is.False);

            RunSummaryReward reward = MetaProgressionService.SettleRun(
                profile, stageIndex: 0, victory: true, kills: 42, score: 1850, bestCombo: 8, bossesKilled: 1,
                dropRoll01: 0.4, slotRoll0to3: 2);

            Assert.That(reward.Victory, Is.True);
            Assert.That(reward.GoldEarned, Is.GreaterThan(200));
            Assert.That(reward.GemsEarned, Is.GreaterThan(20));
            Assert.That(reward.DroppedGear, Is.Not.Null);
            Assert.That(MetaProgressionService.IsStageUnlocked(profile, 1), Is.True);
        }
    }
}
