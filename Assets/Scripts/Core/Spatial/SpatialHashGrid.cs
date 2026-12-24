using System;
using System.Collections.Generic;
using VanguardArena.Core.Math;

namespace VanguardArena.Core.Spatial
{
    public interface ISpatialEntity
    {
        int SpatialId { get; }
        Vec2 Position { get; }
        float CollisionRadius { get; }
    }

    /// <summary>
    /// Uniform-grid spatial hash index using packed 64-bit integer keys and pooled cell lists.
    /// Reduces proximity & nearest-neighbor lookups from O(N) brute-force scans to O(k) local cell checks
    /// with zero per-frame allocations during queries and updates.
    /// </summary>
    public sealed class SpatialHashGrid<T> where T : class, ISpatialEntity
    {
        private readonly float _cellSize;
        private readonly float _invCellSize;
        private readonly Dictionary<long, List<T>> _cells;
        private readonly Dictionary<int, long> _entityToCellKey;
        private readonly Stack<List<T>> _listPool;

        public float CellSize => _cellSize;
        public int EntityCount => _entityToCellKey.Count;
        public int ActiveCellCount => _cells.Count;

        // Diagnostic counters for live profiling overlay
        public int LastQueryCellsVisited { get; private set; }
        public int LastQueryCandidatesChecked { get; private set; }

        public SpatialHashGrid(float cellSize, int expectedEntities = 256)
        {
            if (cellSize <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(cellSize), "Cell size must be positive.");
            }

            _cellSize = cellSize;
            _invCellSize = 1f / cellSize;
            _cells = new Dictionary<long, List<T>>(System.Math.Max(16, expectedEntities / 2));
            _entityToCellKey = new Dictionary<int, long>(System.Math.Max(16, expectedEntities));
            _listPool = new Stack<List<T>>(64);
        }

        public static long PackCellKey(int cellX, int cellY)
        {
            return ((long)cellX << 32) | (uint)cellY;
        }

        public static void UnpackCellKey(long key, out int cellX, out int cellY)
        {
            cellX = (int)(key >> 32);
            cellY = (int)(key & 0xFFFFFFFFL);
        }

        public GridCoord WorldToCell(Vec2 position)
        {
            int cx = (int)MathF.Floor(position.X * _invCellSize);
            int cy = (int)MathF.Floor(position.Y * _invCellSize);
            return new GridCoord(cx, cy);
        }

        public void Insert(T entity)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            GridCoord coord = WorldToCell(entity.Position);
            long key = PackCellKey(coord.X, coord.Y);

            if (_entityToCellKey.TryGetValue(entity.SpatialId, out long oldKey))
            {
                if (oldKey == key)
                {
                    return;
                }

                RemoveFromCell(oldKey, entity);
            }

            AddToCell(key, entity);
            _entityToCellKey[entity.SpatialId] = key;
        }

        public void UpdatePosition(T entity)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            GridCoord coord = WorldToCell(entity.Position);
            long newKey = PackCellKey(coord.X, coord.Y);

            if (_entityToCellKey.TryGetValue(entity.SpatialId, out long oldKey))
            {
                if (oldKey == newKey)
                {
                    return;
                }

                RemoveFromCell(oldKey, entity);
            }

            AddToCell(newKey, entity);
            _entityToCellKey[entity.SpatialId] = newKey;
        }

        public bool Remove(T entity)
        {
            if (entity == null)
            {
                return false;
            }

            if (!_entityToCellKey.TryGetValue(entity.SpatialId, out long key))
            {
                return false;
            }

            RemoveFromCell(key, entity);
            _entityToCellKey.Remove(entity.SpatialId);
            return true;
        }

        /// <summary>
        /// Appends all entities within radius of center into caller-provided results buffer (cleared first).
        /// Caller reuses the results list to keep GC allocation at 0 bytes.
        /// </summary>
        public int QueryRadius(Vec2 center, float radius, List<T> results, bool includeEntityRadius = true)
        {
            if (results == null)
            {
                throw new ArgumentNullException(nameof(results));
            }

            results.Clear();
            LastQueryCellsVisited = 0;
            LastQueryCandidatesChecked = 0;

            if (radius < 0f || _cells.Count == 0)
            {
                return 0;
            }

            // Expand search envelope slightly by 1 cell margin if entity radii vary
            float searchPadding = includeEntityRadius ? radius + _cellSize * 0.5f : radius;
            int minX = (int)MathF.Floor((center.X - searchPadding) * _invCellSize);
            int maxX = (int)MathF.Floor((center.X + searchPadding) * _invCellSize);
            int minY = (int)MathF.Floor((center.Y - searchPadding) * _invCellSize);
            int maxY = (int)MathF.Floor((center.Y + searchPadding) * _invCellSize);

            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    LastQueryCellsVisited++;
                    long key = PackCellKey(cx, cy);
                    if (!_cells.TryGetValue(key, out List<T> bucket))
                    {
                        continue;
                    }

                    int bucketCount = bucket.Count;
                    for (int i = 0; i < bucketCount; i++)
                    {
                        LastQueryCandidatesChecked++;
                        T candidate = bucket[i];
                        float effectiveRadius = includeEntityRadius
                            ? radius + candidate.CollisionRadius
                            : radius;
                        float rSq = effectiveRadius * effectiveRadius;
                        if (Vec2.DistanceSquared(center, candidate.Position) <= rSq)
                        {
                            results.Add(candidate);
                        }
                    }
                }
            }

            return results.Count;
        }

        /// <summary>
        /// Finds the closest entity within maxRadius using expanding square rings around the origin cell.
        /// Stops early once the guaranteed minimum distance of outer rings exceeds the best match found.
        /// </summary>
        public T FindNearest(Vec2 origin, float maxRadius, int excludeSpatialId = -1)
        {
            LastQueryCellsVisited = 0;
            LastQueryCandidatesChecked = 0;

            if (maxRadius <= 0f || _cells.Count == 0)
            {
                return null;
            }

            GridCoord centerCell = WorldToCell(origin);
            int maxRing = (int)MathF.Ceiling(maxRadius * _invCellSize);

            T best = null;
            float bestDistSq = maxRadius * maxRadius;

            for (int ring = 0; ring <= maxRing; ring++)
            {
                if (best != null && ring > 1)
                {
                    float minPossibleDist = (ring - 1) * _cellSize;
                    if ((minPossibleDist * minPossibleDist) > bestDistSq)
                    {
                        break;
                    }
                }

                int minX = centerCell.X - ring;
                int maxX = centerCell.X + ring;
                int minY = centerCell.Y - ring;
                int maxY = centerCell.Y + ring;

                for (int cy = minY; cy <= maxY; cy++)
                {
                    for (int cx = minX; cx <= maxX; cx++)
                    {
                        // Visit only perimeter of the current ring (for ring == 0, visits center cell)
                        if (ring > 0 && cx > minX && cx < maxX && cy > minY && cy < maxY)
                        {
                            continue;
                        }

                        LastQueryCellsVisited++;
                        long key = PackCellKey(cx, cy);
                        if (!_cells.TryGetValue(key, out List<T> bucket))
                        {
                            continue;
                        }

                        int count = bucket.Count;
                        for (int i = 0; i < count; i++)
                        {
                            LastQueryCandidatesChecked++;
                            T candidate = bucket[i];
                            if (candidate.SpatialId == excludeSpatialId)
                            {
                                continue;
                            }

                            float distSq = Vec2.DistanceSquared(origin, candidate.Position);
                            if (distSq < bestDistSq)
                            {
                                bestDistSq = distSq;
                                best = candidate;
                            }
                        }
                    }
                }
            }

            return best;
        }

        public void CopyActiveCellCoords(List<GridCoord> output)
        {
            output.Clear();
            foreach (long key in _cells.Keys)
            {
                UnpackCellKey(key, out int cx, out int cy);
                output.Add(new GridCoord(cx, cy));
            }
        }

        public void Clear()
        {
            foreach (List<T> bucket in _cells.Values)
            {
                bucket.Clear();
                _listPool.Push(bucket);
            }

            _cells.Clear();
            _entityToCellKey.Clear();
            LastQueryCellsVisited = 0;
            LastQueryCandidatesChecked = 0;
        }

        private void AddToCell(long key, T entity)
        {
            if (!_cells.TryGetValue(key, out List<T> bucket))
            {
                bucket = _listPool.Count > 0 ? _listPool.Pop() : new List<T>(8);
                _cells[key] = bucket;
            }

            bucket.Add(entity);
        }

        private void RemoveFromCell(long key, T entity)
        {
            if (!_cells.TryGetValue(key, out List<T> bucket))
            {
                return;
            }

            // O(1) swap-remove since order inside spatial bucket is irrelevant
            int count = bucket.Count;
            for (int i = 0; i < count; i++)
            {
                if (ReferenceEquals(bucket[i], entity) || bucket[i].SpatialId == entity.SpatialId)
                {
                    int last = count - 1;
                    bucket[i] = bucket[last];
                    bucket.RemoveAt(last);
                    break;
                }
            }

            if (bucket.Count == 0)
            {
                _cells.Remove(key);
                _listPool.Push(bucket);
            }
        }
    }
}
