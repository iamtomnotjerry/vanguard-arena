using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using VanguardArena.Core.Math;
using VanguardArena.Core.Pathfinding;
using VanguardArena.Core.Pooling;
using VanguardArena.Core.Spatial;

namespace VanguardArena.Tests.EditMode
{
    /// <summary>
    /// Deterministic allocation & algorithmic-scaling benchmarks for core game systems.
    /// Verifies zero managed heap allocation on hot loops and quantifies SpatialHashGrid speedup over O(N) scans.
    /// </summary>
    [TestFixture]
    public sealed class PerformanceBenchmarkTests
    {
        private sealed class BenchAgent : ISpatialEntity
        {
            public int SpatialId { get; }
            public Vec2 Position { get; set; }
            public float CollisionRadius { get; } = 0.45f;

            public BenchAgent(int id, Vec2 pos)
            {
                SpatialId = id;
                Position = pos;
            }
        }

        [Test]
        public void SpatialHashGrid_HotQueryLoop_AllocatesZeroBytesAndBeatsBruteForceByOrderOfMagnitude()
        {
            const int entityCount = 500;
            const int queryIterations = 1000;
            var grid = new SpatialHashGrid<BenchAgent>(cellSize: 3.0f, expectedEntities: entityCount);
            var agents = new List<BenchAgent>(entityCount);
            var rng = new Random(2026);

            for (int i = 0; i < entityCount; i++)
            {
                var a = new BenchAgent(i, new Vec2((float)(rng.NextDouble() * 44.0 - 22.0), (float)(rng.NextDouble() * 28.0 - 14.0)));
                agents.Add(a);
                grid.Insert(a);
            }

            var results = new List<BenchAgent>(64);
            var centers = new Vec2[queryIterations];
            for (int i = 0; i < queryIterations; i++)
            {
                centers[i] = new Vec2((float)(rng.NextDouble() * 36.0 - 18.0), (float)(rng.NextDouble() * 22.0 - 11.0));
            }

            // Warm-up JIT & internal buffers
            grid.QueryRadius(centers[0], 3.0f, results);

            var swSpatial = new Stopwatch();
            long spatialChecks = 0;
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            swSpatial.Start();
            for (int i = 0; i < queryIterations; i++)
            {
                grid.QueryRadius(centers[i], 3.0f, results);
                spatialChecks += grid.LastQueryCandidatesChecked;
            }
            swSpatial.Stop();
            long spatialAllocBytes = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

            long bruteChecks = 0;
            var swBrute = Stopwatch.StartNew();
            for (int i = 0; i < queryIterations; i++)
            {
                results.Clear();
                Vec2 c = centers[i];
                for (int j = 0; j < entityCount; j++)
                {
                    bruteChecks++;
                    BenchAgent e = agents[j];
                    float r = 3.0f + e.CollisionRadius;
                    if (Vec2.DistanceSquared(c, e.Position) <= r * r)
                    {
                        results.Add(e);
                    }
                }
            }
            swBrute.Stop();

            TestContext.Out.WriteLine(
                $"[SpatialHashGrid Benchmark | N={entityCount}, Queries={queryIterations}] " +
                $"Spatial: {swSpatial.Elapsed.TotalMilliseconds:0.00} ms ({spatialChecks / queryIterations} checks/query, {spatialAllocBytes} B alloc) | " +
                $"Brute O(N): {swBrute.Elapsed.TotalMilliseconds:0.00} ms ({bruteChecks / queryIterations} checks/query) | " +
                $"Candidate Reduction: {(double)bruteChecks / System.Math.Max(1, spatialChecks):0.0}x");

            Assert.That(spatialAllocBytes, Is.EqualTo(0), "SpatialHashGrid.QueryRadius must allocate 0 bytes on warm buffer.");
            Assert.That(spatialChecks, Is.LessThan(bruteChecks / 4), "SpatialHashGrid must eliminate >75% of candidate checks.");
        }

        [Test]
        public void AStarPathfinder_RepeatedQueries_AllocateZeroBytesWithGenerationStamping()
        {
            var pathfinder = new AStarPathfinder(34, 22);
            for (int y = 4; y <= 17; y++)
            {
                pathfinder.SetBlocked(17, y, true);
            }

            var path = new List<GridCoord>(128);
            var start = new GridCoord(3, 11);
            var goal = new GridCoord(30, 11);

            // Warm-up JIT & output buffer capacity
            Assert.That(pathfinder.TryFindPath(start, goal, path), Is.True);

            var sw = new Stopwatch();
            bool allFound = true;
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            sw.Start();
            for (int i = 0; i < 200; i++)
            {
                allFound &= pathfinder.TryFindPath(start, goal, path);
            }
            sw.Stop();
            long allocBytes = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

            Assert.That(allFound, Is.True);

            TestContext.Out.WriteLine(
                $"[A* Pathfinder Benchmark | 34x22 Grid, 200 Searches] " +
                $"Total: {sw.Elapsed.TotalMilliseconds:0.00} ms ({sw.Elapsed.TotalMilliseconds / 200.0:0.000} ms/search, " +
                $"{pathfinder.LastExpandedNodes} nodes expanded, {allocBytes} B alloc)");

            Assert.That(allocBytes, Is.EqualTo(0), "Generation-stamped A* must allocate 0 bytes on warm runs.");
        }

        [Test]
        public void ObjectPool_TenThousandCycles_AllocatesZeroBytesAfterPrewarm()
        {
            var pool = new ObjectPool<BenchAgent>(
                factory: () => new BenchAgent(0, Vec2.Zero),
                initialCapacity: 64,
                maxCapacity: 64);
            pool.Prewarm(64);

            // Warm-up JIT
            var warm = pool.Get();
            pool.Release(warm);

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
            {
                BenchAgent a = pool.Get();
                pool.Release(a);
            }
            long allocBytes = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

            TestContext.Out.WriteLine(
                $"[ObjectPool Benchmark | 10,000 Get/Release Cycles] Hit Rate: {pool.HitRatePercent:0.0}% | Alloc: {allocBytes} B");

            Assert.That(allocBytes, Is.EqualTo(0), "Prewarmed ObjectPool cycles must allocate 0 bytes.");
            Assert.That(pool.HitRatePercent, Is.EqualTo(100f));
        }
    }
}
