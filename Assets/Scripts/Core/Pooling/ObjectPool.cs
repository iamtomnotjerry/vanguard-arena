using System;
using System.Collections.Generic;

namespace VanguardArena.Core.Pooling
{
    /// <summary>
    /// Generic LIFO object pool designed to eliminate runtime Instantiate/Destroy churn
    /// and minimize GC allocations in high-frequency combat loops.
    /// </summary>
    public sealed class ObjectPool<T> where T : class
    {
        private readonly Stack<T> _inactive;
        private readonly Func<T> _factory;
        private readonly Action<T> _onGet;
        private readonly Action<T> _onRelease;
        private readonly Action<T> _onDestroy;
        private readonly int _maxCapacity;

        public int InactiveCount => _inactive.Count;
        public int ActiveCount { get; private set; }
        public int TotalCreated { get; private set; }
        public int TotalGets { get; private set; }
        public int PoolHits { get; private set; }

        public float HitRatePercent => TotalGets == 0 ? 100f : (PoolHits * 100f) / TotalGets;

        public ObjectPool(
            Func<T> factory,
            Action<T> onGet = null,
            Action<T> onRelease = null,
            Action<T> onDestroy = null,
            int initialCapacity = 32,
            int maxCapacity = 1024)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            if (initialCapacity < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(initialCapacity));
            }

            if (maxCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxCapacity));
            }

            _onGet = onGet;
            _onRelease = onRelease;
            _onDestroy = onDestroy;
            _maxCapacity = maxCapacity;
            _inactive = new Stack<T>(System.Math.Min(initialCapacity, maxCapacity));
        }

        public void Prewarm(int count)
        {
            int target = System.Math.Min(count, _maxCapacity);
            while (_inactive.Count < target)
            {
                T item = _factory();
                TotalCreated++;
                _onRelease?.Invoke(item);
                _inactive.Push(item);
            }
        }

        public T Get()
        {
            TotalGets++;
            T item;
            if (_inactive.Count > 0)
            {
                item = _inactive.Pop();
                PoolHits++;
            }
            else
            {
                item = _factory();
                TotalCreated++;
            }

            ActiveCount++;
            _onGet?.Invoke(item);
            return item;
        }

        public void Release(T item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (ActiveCount > 0)
            {
                ActiveCount--;
            }

            _onRelease?.Invoke(item);

            if (_inactive.Count < _maxCapacity)
            {
                _inactive.Push(item);
            }
            else
            {
                _onDestroy?.Invoke(item);
            }
        }

        public void ResetTelemetry()
        {
            TotalGets = 0;
            PoolHits = 0;
        }

        public void Clear()
        {
            while (_inactive.Count > 0)
            {
                _onDestroy?.Invoke(_inactive.Pop());
            }

            ActiveCount = 0;
        }
    }
}
