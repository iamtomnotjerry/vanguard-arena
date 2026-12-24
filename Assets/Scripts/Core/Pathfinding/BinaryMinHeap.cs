using System;

namespace VanguardArena.Core.Pathfinding
{
    /// <summary>
    /// Array-backed binary min-heap supporting O(log n) Push/Pop and O(1) Clear without reallocating storage.
    /// Designed for value-type nodes in A* pathfinding to minimize GC allocations.
    /// </summary>
    public sealed class BinaryMinHeap<T> where T : IComparable<T>
    {
        private T[] _items;

        public int Count { get; private set; }
        public int Capacity => _items.Length;

        public BinaryMinHeap(int initialCapacity = 64)
        {
            if (initialCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(initialCapacity));
            }

            _items = new T[initialCapacity];
        }

        public void Push(T item)
        {
            if (Count == _items.Length)
            {
                Array.Resize(ref _items, _items.Length * 2);
            }

            int index = Count++;
            _items[index] = item;
            SiftUp(index);
        }

        public T Peek()
        {
            if (Count == 0)
            {
                throw new InvalidOperationException("Heap is empty.");
            }

            return _items[0];
        }

        public T Pop()
        {
            if (Count == 0)
            {
                throw new InvalidOperationException("Heap is empty.");
            }

            T root = _items[0];
            int lastIndex = --Count;
            if (lastIndex > 0)
            {
                _items[0] = _items[lastIndex];
                SiftDown(0);
            }

            _items[lastIndex] = default;
            return root;
        }

        public void Clear()
        {
            Count = 0;
        }

        private void SiftUp(int index)
        {
            T item = _items[index];
            while (index > 0)
            {
                int parentIndex = (index - 1) >> 1;
                if (item.CompareTo(_items[parentIndex]) >= 0)
                {
                    break;
                }

                _items[index] = _items[parentIndex];
                index = parentIndex;
            }

            _items[index] = item;
        }

        private void SiftDown(int index)
        {
            T item = _items[index];
            int half = Count >> 1;

            while (index < half)
            {
                int left = (index << 1) + 1;
                int right = left + 1;
                int smallest = left;

                if (right < Count && _items[right].CompareTo(_items[left]) < 0)
                {
                    smallest = right;
                }

                if (item.CompareTo(_items[smallest]) <= 0)
                {
                    break;
                }

                _items[index] = _items[smallest];
                index = smallest;
            }

            _items[index] = item;
        }
    }
}
