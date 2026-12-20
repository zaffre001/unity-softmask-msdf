using System;

namespace Zaffre.UI
{
    /// <summary>A list of structs that are read and changed where they are, without copying them as List does.</summary>
    sealed class RefList<T> where T : struct
    {
        T[] _items;

        public RefList(int capacity = 16) => _items = new T[capacity];

        public int Count { get; private set; }

        /// <summary>The item at i. Only i below Count holds an item of this list.</summary>
        public ref T this[int i] => ref _items[i];

        public void Clear() => Count = 0;

        public void Add(in T item)
        {
            if (Count == _items.Length)
                Array.Resize(ref _items, Count * 2);
            _items[Count++] = item;
        }

        /// <summary>Adds an item with all its fields cleared, to be filled in where it is. Only until the next Add.</summary>
        public ref T AddNew()
        {
            if (Count == _items.Length)
                Array.Resize(ref _items, Count * 2);
            ref var item = ref _items[Count++];
            item = default;
            return ref item;
        }

        public void Insert(int at, in T item)
        {
            if (Count == _items.Length)
                Array.Resize(ref _items, Count * 2);
            Array.Copy(_items, at, _items, at + 1, Count - at);
            _items[at] = item;
            Count++;
        }
    }
}
