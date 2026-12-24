using System;
using System.Collections.Generic;
using VanguardArena.Core.Math;

namespace VanguardArena.Core.Pathfinding
{
    /// <summary>
    /// 8-directional grid A* pathfinder with corner-cutting prevention and generation-stamped scratch arrays.
    /// Generation stamping avoids O(W*H) Array.Clear calls per search and achieves 0 B GC allocations on repeated queries.
    /// </summary>
    public sealed class AStarPathfinder
    {
        private readonly struct OpenNode : IComparable<OpenNode>
        {
            public readonly int CellIndex;
            public readonly float FScore;

            public OpenNode(int cellIndex, float fScore)
            {
                CellIndex = cellIndex;
                FScore = fScore;
            }

            public int CompareTo(OpenNode other)
            {
                int cmp = FScore.CompareTo(other.FScore);
                return cmp != 0 ? cmp : CellIndex.CompareTo(other.CellIndex);
            }
        }

        private const float StraightCost = 1.0f;
        private const float DiagonalCost = 1.41421356f;

        private static readonly int[] DirX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] DirY = { 0, 0, 1, -1, 1, -1, 1, -1 };
        private static readonly float[] DirCost =
        {
            StraightCost, StraightCost, StraightCost, StraightCost,
            DiagonalCost, DiagonalCost, DiagonalCost, DiagonalCost
        };

        private readonly int _width;
        private readonly int _height;
        private readonly bool[] _blocked;
        private readonly float[] _gScore;
        private readonly int[] _cameFrom;
        private readonly int[] _visitedStamp;
        private readonly int[] _closedStamp;
        private readonly BinaryMinHeap<OpenNode> _openSet;
        private int _currentStamp;

        public int Width => _width;
        public int Height => _height;
        public int LastExpandedNodes { get; private set; }

        public AStarPathfinder(int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentOutOfRangeException("Grid dimensions must be positive.");
            }

            _width = width;
            _height = height;
            int total = width * height;
            _blocked = new bool[total];
            _gScore = new float[total];
            _cameFrom = new int[total];
            _visitedStamp = new int[total];
            _closedStamp = new int[total];
            _openSet = new BinaryMinHeap<OpenNode>(System.Math.Min(total, 256));
        }

        public bool InBounds(int x, int y) => (uint)x < (uint)_width && (uint)y < (uint)_height;

        public bool IsBlocked(int x, int y)
        {
            if (!InBounds(x, y))
            {
                return true;
            }

            return _blocked[(y * _width) + x];
        }

        public void SetBlocked(int x, int y, bool blocked)
        {
            if (InBounds(x, y))
            {
                _blocked[(y * _width) + x] = blocked;
            }
        }

        public void ClearObstacles()
        {
            Array.Clear(_blocked, 0, _blocked.Length);
        }

        /// <summary>
        /// Computes shortest path from start to goal into caller-owned output list (reused for 0 B GC alloc).
        /// </summary>
        public bool TryFindPath(GridCoord start, GridCoord goal, List<GridCoord> outputPath, int maxExpandedNodes = 2048)
        {
            if (outputPath == null)
            {
                throw new ArgumentNullException(nameof(outputPath));
            }

            outputPath.Clear();
            LastExpandedNodes = 0;

            if (!InBounds(start.X, start.Y) || !InBounds(goal.X, goal.Y))
            {
                return false;
            }

            if (IsBlocked(goal.X, goal.Y))
            {
                return false;
            }

            if (start == goal)
            {
                outputPath.Add(goal);
                return true;
            }

            AdvanceStamp();
            _openSet.Clear();

            int startIdx = ToIndex(start.X, start.Y);
            int goalIdx = ToIndex(goal.X, goal.Y);

            _visitedStamp[startIdx] = _currentStamp;
            _gScore[startIdx] = 0f;
            _cameFrom[startIdx] = -1;
            _openSet.Push(new OpenNode(startIdx, OctileHeuristic(start.X, start.Y, goal.X, goal.Y)));

            while (_openSet.Count > 0 && LastExpandedNodes < maxExpandedNodes)
            {
                OpenNode current = _openSet.Pop();
                int currIdx = current.CellIndex;

                if (_closedStamp[currIdx] == _currentStamp)
                {
                    continue;
                }

                _closedStamp[currIdx] = _currentStamp;
                LastExpandedNodes++;

                if (currIdx == goalIdx)
                {
                    ReconstructPath(goalIdx, outputPath);
                    return true;
                }

                int cx = currIdx % _width;
                int cy = currIdx / _width;
                float currG = _gScore[currIdx];

                for (int d = 0; d < 8; d++)
                {
                    int nx = cx + DirX[d];
                    int ny = cy + DirY[d];
                    if (!InBounds(nx, ny))
                    {
                        continue;
                    }

                    int nextIdx = ToIndex(nx, ny);
                    if (_blocked[nextIdx] || _closedStamp[nextIdx] == _currentStamp)
                    {
                        continue;
                    }

                    // Prevent diagonal corner cutting through solid wall corners
                    if (d >= 4 && (_blocked[ToIndex(cx + DirX[d], cy)] || _blocked[ToIndex(cx, cy + DirY[d])]))
                    {
                        continue;
                    }

                    float tentativeG = currG + DirCost[d];
                    if (_visitedStamp[nextIdx] != _currentStamp || tentativeG < _gScore[nextIdx])
                    {
                        _visitedStamp[nextIdx] = _currentStamp;
                        _gScore[nextIdx] = tentativeG;
                        _cameFrom[nextIdx] = currIdx;
                        float f = tentativeG + OctileHeuristic(nx, ny, goal.X, goal.Y);
                        _openSet.Push(new OpenNode(nextIdx, f));
                    }
                }
            }

            return false;
        }

        private void ReconstructPath(int goalIdx, List<GridCoord> outputPath)
        {
            int curr = goalIdx;
            while (curr != -1)
            {
                outputPath.Add(new GridCoord(curr % _width, curr / _width));
                curr = _cameFrom[curr];
            }

            outputPath.Reverse();
        }

        private static float OctileHeuristic(int ax, int ay, int bx, int by)
        {
            int dx = System.Math.Abs(ax - bx);
            int dy = System.Math.Abs(ay - by);
            int min = dx < dy ? dx : dy;
            int max = dx > dy ? dx : dy;
            return (max - min) * StraightCost + min * DiagonalCost;
        }

        private int ToIndex(int x, int y) => (y * _width) + x;

        private void AdvanceStamp()
        {
            _currentStamp++;
            if (_currentStamp == int.MaxValue)
            {
                Array.Clear(_visitedStamp, 0, _visitedStamp.Length);
                Array.Clear(_closedStamp, 0, _closedStamp.Length);
                _currentStamp = 1;
            }
        }
    }
}
