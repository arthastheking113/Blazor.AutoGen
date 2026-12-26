using System.Collections.Generic;

namespace Blazor.AutoGen.Generator
{
    /// <summary>More of the framework's types written again in C# (see ClientFramework): the immutable collections, what waits.</summary>
    internal static class ClientTypes
    {
        internal const string JsonConverterAsked = "is a converter, which reads and writes JSON with .NET's types";

        internal static readonly Dictionary<string, (string[] Asked, string Code)> Types = new(System.StringComparer.Ordinal)
        {
            ["ImmutableList"] = (new[] { "System.Collections.Immutable.ImmutableList" }, """
                namespace System.Collections.Immutable
                {
                    public static class ImmutableList
                    {
                        public static ImmutableList<T> Create<T>() => ImmutableList<T>.Empty;
                        public static ImmutableList<T> Create<T>(T item) => ImmutableList<T>.Empty.Add(item);
                        public static ImmutableList<T> Create<T>(ReadOnlySpan<T> items) => CreateRange(items.ToArray());
                        public static ImmutableList<T> Create<T>(params T[] items) => ImmutableList<T>.Empty.AddRange(items);
                        public static ImmutableList<T> CreateRange<T>(IEnumerable<T> items) => ImmutableList<T>.Empty.AddRange(items);
                        public static ImmutableList<T>.Builder CreateBuilder<T>() => ImmutableList<T>.Empty.ToBuilder();
                    }
                    [System.Runtime.CompilerServices.CollectionBuilder(typeof(ImmutableList), "Create")]
                    public sealed class ImmutableList<T> : IEnumerable<T>
                    {
                        public static readonly ImmutableList<T> Empty = new ImmutableList<T>(new T[0]);
                        private readonly T[] _items;
                        internal ImmutableList(T[] items) { _items = items; }
                        private static ImmutableList<T> From(List<T> items) => items.Count == 0 ? Empty : new ImmutableList<T>(items.ToArray());
                        private List<T> Copied() => new List<T>(_items);
                        private static void Range(bool ok, string name) { if (!ok) throw new ArgumentOutOfRangeException(name); }
                        public int Count => _items.Length;
                        public bool IsEmpty => _items.Length == 0;
                        public T this[int index] { get { Range(index >= 0 && index < _items.Length, "index"); return _items[index]; } }
                        public ImmutableList<T> Clear() => Empty;
                        public ImmutableList<T> RemoveRange(IEnumerable<T> items) { ArgumentNullException.ThrowIfNull(items); var made = this; foreach (var item in items) made = made.Remove(item); return made; }
                        public ImmutableList<T> Reverse() { var made = Copied(); made.Reverse(); return From(made); }
                        public ImmutableList<T> GetRange(int index, int count) { Range(index >= 0, "index"); Range(count >= 0, "count"); Range(index + count <= Count, "count"); return From(Copied().GetRange(index, count)); }
                        public bool Exists(Predicate<T> match) => FindIndex(match) >= 0;
                        public T? Find(Predicate<T> match) { ArgumentNullException.ThrowIfNull(match); foreach (var item in _items) if (match(item)) return item; return default; }
                        public ImmutableList<T> FindAll(Predicate<T> match) { ArgumentNullException.ThrowIfNull(match); return From(Copied().FindAll(match)); }
                        public int FindIndex(Predicate<T> match) { ArgumentNullException.ThrowIfNull(match); for (var i = 0; i < _items.Length; i++) if (match(_items[i])) return i; return -1; }
                        public bool TrueForAll(Predicate<T> match) { ArgumentNullException.ThrowIfNull(match); foreach (var item in _items) if (!match(item)) return false; return true; }
                        public void ForEach(Action<T> action) { ArgumentNullException.ThrowIfNull(action); foreach (var item in _items) action(item); }
                        public ImmutableList<TOutput> ConvertAll<TOutput>(Func<T, TOutput> converter) { ArgumentNullException.ThrowIfNull(converter); var made = new List<TOutput>(); foreach (var item in _items) made.Add(converter(item)); return ImmutableList<TOutput>.Empty.AddRange(made); }
                        public Builder ToBuilder() => new Builder(_items);
                        public IEnumerator<T> GetEnumerator() { foreach (var item in _items) yield return item; }

                        public ImmutableList<T> Add(T item) { var made = Copied(); made.Add(item); return From(made); }
                        public ImmutableList<T> AddRange(IEnumerable<T> items) { ArgumentNullException.ThrowIfNull(items); var made = Copied(); made.AddRange(items); return From(made); }
                        public ImmutableList<T> Insert(int index, T item) { Range(index >= 0 && index <= Count, "index"); var made = Copied(); made.Insert(index, item); return From(made); }
                        public ImmutableList<T> InsertRange(int index, IEnumerable<T> items) { Range(index >= 0 && index <= Count, "index"); ArgumentNullException.ThrowIfNull(items); var made = Copied(); made.InsertRange(index, items); return From(made); }
                        public ImmutableList<T> Remove(T item) { var at = IndexOf(item); return at < 0 ? this : RemoveAt(at); }
                        public ImmutableList<T> RemoveAt(int index) { Range(index >= 0 && index < Count, "index"); var made = Copied(); made.RemoveAt(index); return From(made); }
                        public ImmutableList<T> RemoveRange(int index, int count) { Range(index >= 0 && index <= Count, "index"); Range(count >= 0 && index + count <= Count, "count"); if (count == 0) return this; var made = Copied(); made.RemoveRange(index, count); return From(made); }
                        public ImmutableList<T> RemoveAll(Predicate<T> match) { ArgumentNullException.ThrowIfNull(match); var made = Copied(); return made.RemoveAll(match) == 0 ? this : From(made); }
                        public ImmutableList<T> SetItem(int index, T item) { Range(index >= 0 && index < Count, "index"); var made = Copied(); made[index] = item; return From(made); }
                        public ImmutableList<T> Replace(T oldValue, T newValue) { var at = IndexOf(oldValue); if (at < 0) throw new ArgumentException("Cannot find the old value", nameof(oldValue)); return SetItem(at, newValue); }
                        public ImmutableList<T> Sort() { var made = Copied(); made.Sort(); return From(made); }
                        public ImmutableList<T> Sort(IComparer<T>? comparer) { var made = Copied(); made.Sort(comparer); return From(made); }
                        public ImmutableList<T> Sort(Comparison<T> comparison) { ArgumentNullException.ThrowIfNull(comparison); var made = Copied(); made.Sort(comparison); return From(made); }
                        public int IndexOf(T item) { for (var i = 0; i < Count; i++) if (EqualityComparer<T>.Default.Equals(this[i], item)) return i; return -1; }
                        public int LastIndexOf(T item) { for (var i = Count - 1; i >= 0; i--) if (EqualityComparer<T>.Default.Equals(this[i], item)) return i; return -1; }
                        public bool Contains(T item) => IndexOf(item) >= 0;
                        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

                        public sealed class Builder : IEnumerable<T>
                        {
                            private readonly List<T> _items = new();
                            internal Builder(IEnumerable<T> items) { _items.AddRange(items); }
                            public int Count => _items.Count;
                            public T this[int index] { get { if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index)); return _items[index]; } set { if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index)); _items[index] = value; } }
                            public void Add(T item) => _items.Add(item);
                            public void AddRange(IEnumerable<T> items) { ArgumentNullException.ThrowIfNull(items); _items.AddRange(items); }
                            public void Insert(int index, T item) { if (index < 0 || index > _items.Count) throw new ArgumentOutOfRangeException(nameof(index)); _items.Insert(index, item); }
                            public bool Remove(T item) => _items.Remove(item);
                            public void RemoveAt(int index) { if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index)); _items.RemoveAt(index); }
                            public void Clear() => _items.Clear();
                            public bool Contains(T item) => _items.Contains(item);
                            public int IndexOf(T item) => _items.IndexOf(item);
                            public void Reverse() => _items.Reverse();
                            public void Sort() => _items.Sort();
                            public void Sort(IComparer<T>? comparer) => _items.Sort(comparer);
                            public void Sort(Comparison<T> comparison) { ArgumentNullException.ThrowIfNull(comparison); _items.Sort(comparison); }
                            public ImmutableList<T> ToImmutable() => new ImmutableList<T>(_items.ToArray());

                            public IEnumerator<T> GetEnumerator() { foreach (var item in _items) yield return item; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                    }
                }
                public static class ImmutableListExtensions
                {
                    public static ImmutableList<TSource> ToImmutableList<TSource>(this IEnumerable<TSource> source) { ArgumentNullException.ThrowIfNull(source); return ImmutableList<TSource>.Empty.AddRange(source); }
                    public static ImmutableList<TSource> ToImmutableList<TSource>(this ImmutableList<TSource>.Builder builder) { ArgumentNullException.ThrowIfNull(builder); return builder.ToImmutable(); }
                }
                """),
            ["ImmutableArray"] = (new[] { "System.Collections.Immutable.ImmutableArray" }, """
                namespace System.Collections.Immutable
                {
                    public static class ImmutableArray
                    {
                        public static ImmutableArray<T> Create<T>() => ImmutableArray<T>.Empty;
                        public static ImmutableArray<T> Create<T>(T item) => new ImmutableArray<T>(new[] { item });
                        public static ImmutableArray<T> Create<T>(T item1, T item2) => new ImmutableArray<T>(new[] { item1, item2 });
                        public static ImmutableArray<T> Create<T>(T item1, T item2, T item3) => new ImmutableArray<T>(new[] { item1, item2, item3 });
                        public static ImmutableArray<T> Create<T>(T item1, T item2, T item3, T item4) => new ImmutableArray<T>(new[] { item1, item2, item3, item4 });
                        public static ImmutableArray<T> Create<T>(ReadOnlySpan<T> items) => CreateRange(items.ToArray());
                        public static ImmutableArray<T> Create<T>(params T[]? items) => items == null ? ImmutableArray<T>.Empty : new ImmutableArray<T>(new List<T>(items).ToArray());
                        public static ImmutableArray<T> CreateRange<T>(IEnumerable<T> items) { ArgumentNullException.ThrowIfNull(items); return new ImmutableArray<T>(new List<T>(items).ToArray()); }
                        public static ImmutableArray<T>.Builder CreateBuilder<T>() => new ImmutableArray<T>.Builder(new T[0], 8);
                        public static ImmutableArray<T>.Builder CreateBuilder<T>(int initialCapacity) { if (initialCapacity < 0) throw new ArgumentOutOfRangeException("capacity"); return new ImmutableArray<T>.Builder(new T[0], initialCapacity); }
                    }
                    [System.Runtime.CompilerServices.CollectionBuilder(typeof(ImmutableArray), "Create")]
                    public readonly struct ImmutableArray<T> : IEnumerable<T>
                    {
                        public static readonly ImmutableArray<T> Empty = new ImmutableArray<T>(new T[0]);
                        private readonly T[]? _items;
                        internal ImmutableArray(T[] items) { _items = items; }
                        private T[] Items => _items ?? throw new NullReferenceException();
                        private static ImmutableArray<T> From(List<T> items) => new ImmutableArray<T>(items.ToArray());
                        private List<T> Copied() => new List<T>(Items);
                        private static void Range(bool ok, string name) { if (!ok) throw new ArgumentOutOfRangeException(name); }
                        public int Length => Items.Length;
                        public bool IsEmpty => Items.Length == 0;
                        public bool IsDefault => _items == null;
                        public bool IsDefaultOrEmpty => _items == null || _items.Length == 0;
                        public T this[int index] => Items[index];
                        public ImmutableArray<T> Slice(int start, int length) { Range(start >= 0 && start <= Length, "start"); Range(length >= 0 && start + length <= Length, "length"); var made = new List<T>(); for (var i = 0; i < length; i++) made.Add(_items![start + i]); return From(made); }
                        public ImmutableArray<T> Clear() => Empty;
                        public Builder ToBuilder() => new Builder(Items, Length);
                        public IEnumerator<T> GetEnumerator() { var items = Items; return Each(items); }
                        private static IEnumerator<T> Each(T[] items) { foreach (var item in items) yield return item; }
                        public static bool operator ==(ImmutableArray<T> left, ImmutableArray<T> right) => left._items == right._items;
                        public static bool operator !=(ImmutableArray<T> left, ImmutableArray<T> right) => left._items != right._items;
                        public bool Equals(ImmutableArray<T> other) => _items == other._items;

                        public ImmutableArray<T> Add(T item) { var made = Copied(); made.Add(item); return From(made); }
                        public ImmutableArray<T> AddRange(IEnumerable<T> items) { ArgumentNullException.ThrowIfNull(items); var made = Copied(); made.AddRange(items); return From(made); }
                        public ImmutableArray<T> Insert(int index, T item) { Range(index >= 0 && index <= Length, "index"); var made = Copied(); made.Insert(index, item); return From(made); }
                        public ImmutableArray<T> InsertRange(int index, IEnumerable<T> items) { Range(index >= 0 && index <= Length, "index"); ArgumentNullException.ThrowIfNull(items); var made = Copied(); made.InsertRange(index, items); return From(made); }
                        public ImmutableArray<T> Remove(T item) { var at = IndexOf(item); return at < 0 ? this : RemoveAt(at); }
                        public ImmutableArray<T> RemoveAt(int index) { Range(index >= 0 && index < Length, "index"); var made = Copied(); made.RemoveAt(index); return From(made); }
                        public ImmutableArray<T> RemoveRange(int index, int count) { Range(index >= 0 && index <= Length, "index"); Range(count >= 0 && index + count <= Length, "length"); if (count == 0) return this; var made = Copied(); made.RemoveRange(index, count); return From(made); }
                        public ImmutableArray<T> RemoveAll(Predicate<T> match) { ArgumentNullException.ThrowIfNull(match); var made = Copied(); return made.RemoveAll(match) == 0 ? this : From(made); }
                        public ImmutableArray<T> SetItem(int index, T item) { Range(index >= 0 && index < Length, "index"); var made = Copied(); made[index] = item; return From(made); }
                        public ImmutableArray<T> Replace(T oldValue, T newValue) { var at = IndexOf(oldValue); if (at < 0) throw new ArgumentException("Cannot find the old value", nameof(oldValue)); return SetItem(at, newValue); }
                        public ImmutableArray<T> Sort() { var made = Copied(); made.Sort(); return From(made); }
                        public ImmutableArray<T> Sort(IComparer<T>? comparer) { var made = Copied(); made.Sort(comparer); return From(made); }
                        public ImmutableArray<T> Sort(Comparison<T> comparison) { ArgumentNullException.ThrowIfNull(comparison); var made = Copied(); made.Sort(comparison); return From(made); }
                        public int IndexOf(T item) { for (var i = 0; i < Length; i++) if (EqualityComparer<T>.Default.Equals(this[i], item)) return i; return -1; }
                        public int LastIndexOf(T item) { for (var i = Length - 1; i >= 0; i--) if (EqualityComparer<T>.Default.Equals(this[i], item)) return i; return -1; }
                        public bool Contains(T item) => IndexOf(item) >= 0;
                        IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

                        public sealed class Builder : IEnumerable<T>
                        {
                            private readonly List<T> _items = new();
                            private int _room;
                            internal Builder(IEnumerable<T> items, int room) { _items.AddRange(items); _room = room; }
                            private void Grow(int count) { if (_room < count) _room = Math.Max(_room * 2, count); }
                            public int Capacity { get => _room; set { if (value < _items.Count) throw new ArgumentException("Capacity must be greater than or equal to Count.", nameof(value)); _room = value; } }
                            public ImmutableArray<T> MoveToImmutable() { if (_room != _items.Count) throw new InvalidOperationException("MoveToImmutable can only be performed when Count equals Capacity."); return DrainToImmutable(); }
                            public ImmutableArray<T> DrainToImmutable() { var made = ToImmutable(); _items.Clear(); _room = 0; return made; }
                            public int Count => _items.Count;
                            public T this[int index] { get { if (index < 0 || index >= _items.Count) throw new IndexOutOfRangeException(); return _items[index]; } set { if (index < 0 || index >= _items.Count) throw new IndexOutOfRangeException(); _items[index] = value; } }
                            public void Add(T item) { Grow(_items.Count + 1); _items.Add(item); }
                            public void AddRange(IEnumerable<T> items) { ArgumentNullException.ThrowIfNull(items); _items.AddRange(items); Grow(_items.Count); }
                            public void AddRange(params T[] items) { ArgumentNullException.ThrowIfNull(items); _items.AddRange(items); Grow(_items.Count); }
                            public void Insert(int index, T item) { if (index < 0 || index > _items.Count) throw new ArgumentOutOfRangeException(nameof(index)); Grow(_items.Count + 1); _items.Insert(index, item); }
                            public bool Remove(T item) => _items.Remove(item);
                            public void RemoveAt(int index) { if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index)); _items.RemoveAt(index); }
                            public void Clear() => _items.Clear();
                            public bool Contains(T item) => _items.Contains(item);
                            public int IndexOf(T item) => _items.IndexOf(item);
                            public void Reverse() => _items.Reverse();
                            public void Sort() => _items.Sort();
                            public void Sort(IComparer<T>? comparer) => _items.Sort(comparer);
                            public void Sort(Comparison<T> comparison) { ArgumentNullException.ThrowIfNull(comparison); _items.Sort(comparison); }
                            public ImmutableArray<T> ToImmutable() => new ImmutableArray<T>(_items.ToArray());
                            public T[] ToArray() => _items.ToArray();
                            public IEnumerator<T> GetEnumerator() { foreach (var item in _items) yield return item; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                    }
                }
                public static class ImmutableArrayExtensions
                {
                    public static ImmutableArray<TSource> ToImmutableArray<TSource>(this IEnumerable<TSource> items) { ArgumentNullException.ThrowIfNull(items); return new ImmutableArray<TSource>(new List<TSource>(items).ToArray()); }
                    public static ImmutableArray<TSource> ToImmutableArray<TSource>(this ImmutableArray<TSource>.Builder builder) { ArgumentNullException.ThrowIfNull(builder); return builder.ToImmutable(); }
                }
                """),
            ["ImmutableHash"] = (new[] { "System.Collections.Immutable.ImmutableDictionary", "System.Collections.Immutable.ImmutableHashSet" }, """
                namespace System.Collections.Immutable
                {
                    public static class ImmutableDictionary
                    {
                        public static ImmutableDictionary<TKey, TValue> Create<TKey, TValue>() where TKey : notnull => ImmutableDictionary<TKey, TValue>.Empty;
                        public static ImmutableDictionary<TKey, TValue> CreateRange<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>> items) where TKey : notnull => ImmutableDictionary<TKey, TValue>.Empty.AddRange(items);
                        public static ImmutableDictionary<TKey, TValue>.Builder CreateBuilder<TKey, TValue>() where TKey : notnull => ImmutableDictionary<TKey, TValue>.Empty.ToBuilder();
                    }
                    public sealed class ImmutableDictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>> where TKey : notnull
                    {
                        public static readonly ImmutableDictionary<TKey, TValue> Empty = new ImmutableDictionary<TKey, TValue>(new List<TKey>(), new Dictionary<TKey, TValue>(), new List<int>());
                        // The keys in the order of their hash codes, as .NET keeps them.
                        private readonly List<TKey> _keys; private readonly List<int> _hashes; private readonly Dictionary<TKey, TValue> _values;
                        private ImmutableDictionary(List<TKey> keys, Dictionary<TKey, TValue> values, List<int> hashes) { _keys = keys; _values = values; _hashes = hashes; }
                        internal ImmutableDictionary<TKey, TValue> Copied() => new ImmutableDictionary<TKey, TValue>(new List<TKey>(_keys), new Dictionary<TKey, TValue>(_values), new List<int>(_hashes));
                        internal void Put(TKey key, TValue value, bool replace)
                        {
                            ArgumentNullException.ThrowIfNull(key);
                            if (_values.TryGetValue(key, out var was))
                            {
                                if (EqualityComparer<TValue>.Default.Equals(was, value)) return;
                                if (!replace) throw new ArgumentException($"An element with the same key but a different value already exists. Key: '{key}'");
                                _keys[_keys.FindIndex(k => EqualityComparer<TKey>.Default.Equals(k, key))] = key; _values[key] = value; return;
                            }
                            var hash = EqualityComparer<TKey>.Default.GetHashCode(key); int low = 0, high = _hashes.Count;
                            while (low < high) { var i = (low + high) / 2; if (_hashes[i] <= hash) low = i + 1; else high = i; }
                            _hashes.Insert(low, hash); _keys.Insert(low, key); _values[key] = value;
                        }
                        internal bool Take(TKey key)
                        {
                            ArgumentNullException.ThrowIfNull(key);
                            if (!_values.Remove(key)) return false;
                            var at = _keys.FindIndex(k => EqualityComparer<TKey>.Default.Equals(k, key));
                            _keys.RemoveAt(at); _hashes.RemoveAt(at); return true;
                        }
                        public int Count => _keys.Count;
                        public bool IsEmpty => _keys.Count == 0;
                        public TValue this[TKey key] { get { ArgumentNullException.ThrowIfNull(key); if (!_values.TryGetValue(key, out var value)) throw new KeyNotFoundException($"The given key '{key}' was not present in the dictionary."); return value; } }
                        public IEnumerable<TKey> Keys { get { foreach (var key in _keys) yield return key; } }
                        public IEnumerable<TValue> Values { get { foreach (var key in _keys) yield return _values[key]; } }
                        public bool ContainsKey(TKey key) { ArgumentNullException.ThrowIfNull(key); return _values.ContainsKey(key); }
                        public bool ContainsValue(TValue value) => _values.ContainsValue(value);
                        public bool TryGetValue(TKey key, out TValue value) { ArgumentNullException.ThrowIfNull(key); if (_values.TryGetValue(key, out var found)) { value = found; return true; } value = default!; return false; }
                        public TValue? GetValueOrDefault(TKey key) => TryGetValue(key, out var value) ? value : default;
                        public TValue GetValueOrDefault(TKey key, TValue defaultValue) => TryGetValue(key, out var value) ? value : defaultValue;
                        public ImmutableDictionary<TKey, TValue> Add(TKey key, TValue value) { ArgumentNullException.ThrowIfNull(key); if (_values.TryGetValue(key, out var was) && EqualityComparer<TValue>.Default.Equals(was, value)) return this; var made = Copied(); made.Put(key, value, false); return made; }
                        public ImmutableDictionary<TKey, TValue> AddRange(IEnumerable<KeyValuePair<TKey, TValue>> pairs) { ArgumentNullException.ThrowIfNull(pairs); var made = Copied(); foreach (var p in pairs) made.Put(p.Key, p.Value, false); return made.Count == Count ? this : made; }
                        public ImmutableDictionary<TKey, TValue> SetItem(TKey key, TValue value) { ArgumentNullException.ThrowIfNull(key); if (_values.TryGetValue(key, out var was) && EqualityComparer<TValue>.Default.Equals(was, value)) return this; var made = Copied(); made.Put(key, value, true); return made; }
                        public ImmutableDictionary<TKey, TValue> SetItems(IEnumerable<KeyValuePair<TKey, TValue>> items) { ArgumentNullException.ThrowIfNull(items); var made = Copied(); foreach (var p in items) made.Put(p.Key, p.Value, true); return made; }
                        public ImmutableDictionary<TKey, TValue> Remove(TKey key) { ArgumentNullException.ThrowIfNull(key); if (!_values.ContainsKey(key)) return this; var made = Copied(); made.Take(key); return made; }
                        public ImmutableDictionary<TKey, TValue> RemoveRange(IEnumerable<TKey> keys) { ArgumentNullException.ThrowIfNull(keys); var made = Copied(); foreach (var key in keys) made.Take(key); return made.Count == Count ? this : made; }
                        public ImmutableDictionary<TKey, TValue> Clear() => Empty;
                        public Builder ToBuilder() => new Builder(Copied());
                        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { foreach (var key in _keys) yield return new KeyValuePair<TKey, TValue>(key, _values[key]); }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        public sealed class Builder : IEnumerable<KeyValuePair<TKey, TValue>>
                        {
                            private readonly ImmutableDictionary<TKey, TValue> _of;
                            internal Builder(ImmutableDictionary<TKey, TValue> of) { _of = of; }
                            public int Count => _of.Count;
                            public TValue this[TKey key] { get => _of[key]; set => _of.Put(key, value, true); }
                            public void Add(TKey key, TValue value) => _of.Put(key, value, false);
                            public void AddRange(IEnumerable<KeyValuePair<TKey, TValue>> items) { ArgumentNullException.ThrowIfNull(items); foreach (var p in items) _of.Put(p.Key, p.Value, false); }
                            public bool Remove(TKey key) => _of.Take(key);
                            public bool ContainsKey(TKey key) => _of.ContainsKey(key);
                            public bool TryGetValue(TKey key, out TValue value) => _of.TryGetValue(key, out value);
                            public bool ContainsValue(TValue value) => _of.ContainsValue(value);
                            public TValue? GetValueOrDefault(TKey key) => _of.GetValueOrDefault(key);
                            public TValue GetValueOrDefault(TKey key, TValue defaultValue) => _of.GetValueOrDefault(key, defaultValue);
                            public IEnumerable<TKey> Keys => _of.Keys;
                            public IEnumerable<TValue> Values => _of.Values;
                            public void RemoveRange(IEnumerable<TKey> keys) { ArgumentNullException.ThrowIfNull(keys); foreach (var key in new List<TKey>(keys)) _of.Take(key); }
                            public void Clear() { foreach (var key in new List<TKey>(_of.Keys)) _of.Take(key); }
                            public ImmutableDictionary<TKey, TValue> ToImmutable() => _of.Copied();
                            public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { foreach (var p in _of) yield return p; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                    }
                    public static class ImmutableHashSet
                    {
                        public static ImmutableHashSet<T> Create<T>() => ImmutableHashSet<T>.Empty;
                        public static ImmutableHashSet<T> Create<T>(T item) => ImmutableHashSet<T>.Empty.Add(item);
                        public static ImmutableHashSet<T> Create<T>(ReadOnlySpan<T> items) => CreateRange(items.ToArray());
                        public static ImmutableHashSet<T> Create<T>(params T[] items) => ImmutableHashSet<T>.Empty.Union(items);
                        public static ImmutableHashSet<T>.Builder CreateBuilder<T>() => ImmutableHashSet<T>.Empty.ToBuilder();
                        public static ImmutableHashSet<T> CreateRange<T>(IEnumerable<T> items) => ImmutableHashSet<T>.Empty.Union(items);
                    }
                    [System.Runtime.CompilerServices.CollectionBuilder(typeof(ImmutableHashSet), "Create")]
                    public sealed class ImmutableHashSet<T> : IEnumerable<T>
                    {
                        public static readonly ImmutableHashSet<T> Empty = new ImmutableHashSet<T>(new List<T>(), new HashSet<T>(), new List<int>());
                        private readonly List<T> _items; private readonly List<int> _hashes; private readonly HashSet<T> _set;
                        private ImmutableHashSet(List<T> items, HashSet<T> set, List<int> hashes) { _items = items; _set = set; _hashes = hashes; }
                        private ImmutableHashSet<T> Copied() => new ImmutableHashSet<T>(new List<T>(_items), new HashSet<T>(_set), new List<int>(_hashes));
                        private bool Put(T item)
                        {
                            if (!_set.Add(item)) return false;
                            var hash = item == null ? 0 : EqualityComparer<T>.Default.GetHashCode(item); int low = 0, high = _hashes.Count;
                            while (low < high) { var i = (low + high) / 2; if (_hashes[i] <= hash) low = i + 1; else high = i; }
                            _hashes.Insert(low, hash); _items.Insert(low, item); return true;
                        }
                        private bool Take(T item)
                        {
                            if (!_set.Remove(item)) return false;
                            var at = _items.FindIndex(k => EqualityComparer<T>.Default.Equals(k, item));
                            _items.RemoveAt(at); _hashes.RemoveAt(at); return true;
                        }
                        public int Count => _items.Count;
                        public bool IsEmpty => _items.Count == 0;
                        public bool Contains(T item) => _set.Contains(item);
                        public ImmutableHashSet<T> Add(T item) { if (_set.Contains(item)) return this; var made = Copied(); made.Put(item); return made; }
                        public ImmutableHashSet<T> Remove(T item) { if (!_set.Contains(item)) return this; var made = Copied(); made.Take(item); return made; }
                        public ImmutableHashSet<T> Union(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); var made = Copied(); foreach (var item in other) made.Put(item); return made.Count == Count ? this : made; }
                        public ImmutableHashSet<T> Except(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); var made = Copied(); foreach (var item in other) made.Take(item); return made.Count == Count ? this : made; }
                        public ImmutableHashSet<T> Intersect(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); var made = Empty.Copied(); foreach (var item in other) if (_set.Contains(item)) made.Put(item); return made; }
                        public ImmutableHashSet<T> Clear() => Empty;
                        public bool SetEquals(IEnumerable<T> other) => _set.SetEquals(other);
                        public bool IsSubsetOf(IEnumerable<T> other) => _set.IsSubsetOf(other);
                        public bool IsSupersetOf(IEnumerable<T> other) => _set.IsSupersetOf(other);
                        public bool Overlaps(IEnumerable<T> other) => _set.Overlaps(other);
                        public bool IsProperSubsetOf(IEnumerable<T> other) => _set.IsProperSubsetOf(other);
                        public bool IsProperSupersetOf(IEnumerable<T> other) => _set.IsProperSupersetOf(other);
                        public ImmutableHashSet<T> SymmetricExcept(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); var both = Empty.Union(other); var made = Empty.Copied(); foreach (var item in _items) if (!both.Contains(item)) made.Put(item); foreach (var item in both) if (!_set.Contains(item)) made.Put(item); return made; }
                        public Builder ToBuilder() => new Builder(Copied());
                        public IEnumerator<T> GetEnumerator() { foreach (var item in _items) yield return item; }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        public sealed class Builder : IEnumerable<T>
                        {
                            private ImmutableHashSet<T> _of;
                            internal Builder(ImmutableHashSet<T> of) { _of = of; }
                            public int Count => _of.Count;
                            public bool Add(T item) => _of.Put(item);
                            public bool Remove(T item) => _of.Take(item);
                            public bool Contains(T item) => _of.Contains(item);
                            public void Clear() { _of = Empty.Copied(); }
                            public void UnionWith(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); foreach (var item in other) _of.Put(item); }
                            public void ExceptWith(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); foreach (var item in new List<T>(other)) _of.Take(item); }
                            public void IntersectWith(IEnumerable<T> other) { _of = _of.Intersect(other).Copied(); }
                            public void SymmetricExceptWith(IEnumerable<T> other) { _of = _of.SymmetricExcept(other).Copied(); }
                            public bool SetEquals(IEnumerable<T> other) => _of.SetEquals(other);
                            public bool Overlaps(IEnumerable<T> other) => _of.Overlaps(other);
                            public ImmutableHashSet<T> ToImmutable() => _of.Copied();
                            public IEnumerator<T> GetEnumerator() { foreach (var item in _of) yield return item; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                    }
                }
                public static class ImmutableHashExtensions
                {
                    public static ImmutableDictionary<TKey, TValue> ToImmutableDictionary<TKey, TValue>(this IEnumerable<KeyValuePair<TKey, TValue>> source) where TKey : notnull { ArgumentNullException.ThrowIfNull(source); return ImmutableDictionary<TKey, TValue>.Empty.AddRange(source); }
                    public static ImmutableDictionary<TKey, TSource> ToImmutableDictionary<TSource, TKey>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector) where TKey : notnull => ToImmutableDictionary<TSource, TKey, TSource>(source, keySelector, v => v);
                    public static ImmutableDictionary<TKey, TValue> ToImmutableDictionary<TSource, TKey, TValue>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector, Func<TSource, TValue> elementSelector) where TKey : notnull
                    {
                        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(keySelector); ArgumentNullException.ThrowIfNull(elementSelector);
                        var made = new List<KeyValuePair<TKey, TValue>>();
                        foreach (var x in source) made.Add(new KeyValuePair<TKey, TValue>(keySelector(x), elementSelector(x)));
                        return ImmutableDictionary<TKey, TValue>.Empty.AddRange(made);
                    }
                    public static ImmutableHashSet<TSource> ToImmutableHashSet<TSource>(this IEnumerable<TSource> source) { ArgumentNullException.ThrowIfNull(source); return ImmutableHashSet<TSource>.Empty.Union(source); }
                }
                """),
            ["ImmutableSorted"] = (new[] { "System.Collections.Immutable.ImmutableSorted" }, """
                namespace System.Collections.Immutable
                {
                    public static class ImmutableSortedDictionary
                    {
                        public static ImmutableSortedDictionary<TKey, TValue> Create<TKey, TValue>() where TKey : notnull => ImmutableSortedDictionary<TKey, TValue>.Empty;
                        public static ImmutableSortedDictionary<TKey, TValue> Create<TKey, TValue>(IComparer<TKey>? keyComparer) where TKey : notnull => ImmutableSortedDictionary<TKey, TValue>.Empty.WithComparers(keyComparer);
                        public static ImmutableSortedDictionary<TKey, TValue>.Builder CreateBuilder<TKey, TValue>() where TKey : notnull => ImmutableSortedDictionary<TKey, TValue>.Empty.ToBuilder();
                        public static ImmutableSortedDictionary<TKey, TValue>.Builder CreateBuilder<TKey, TValue>(IComparer<TKey>? keyComparer) where TKey : notnull => ImmutableSortedDictionary<TKey, TValue>.Empty.WithComparers(keyComparer).ToBuilder();
                        public static ImmutableSortedDictionary<TKey, TValue> CreateRange<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>> items) where TKey : notnull => ImmutableSortedDictionary<TKey, TValue>.Empty.AddRange(items);
                    }
                    public sealed class ImmutableSortedDictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>> where TKey : notnull
                    {
                        public static readonly ImmutableSortedDictionary<TKey, TValue> Empty = new ImmutableSortedDictionary<TKey, TValue>(new List<TKey>(), new List<TValue>(), Comparer<TKey>.Default);
                        private readonly List<TKey> _keys; private readonly List<TValue> _values; private readonly IComparer<TKey> _by;
                        private ImmutableSortedDictionary(List<TKey> keys, List<TValue> values, IComparer<TKey> by) { _keys = keys; _values = values; _by = by; }
                        private ImmutableSortedDictionary<TKey, TValue> Copied() => new ImmutableSortedDictionary<TKey, TValue>(new List<TKey>(_keys), new List<TValue>(_values), _by);
                        private int Find(TKey key) { ArgumentNullException.ThrowIfNull(key); int low = 0, high = _keys.Count - 1; while (low <= high) { var i = low + ((high - low) >> 1); var order = _by.Compare(_keys[i], key); if (order == 0) return i; if (order < 0) low = i + 1; else high = i - 1; } return ~low; }
                        private void Put(TKey key, TValue value, bool replace)
                        {
                            var i = Find(key);
                            if (i < 0) { _keys.Insert(~i, key); _values.Insert(~i, value); return; }
                            if (EqualityComparer<TValue>.Default.Equals(_values[i], value)) return;
                            if (!replace) throw new ArgumentException($"An element with the same key but a different value already exists. Key: '{key}'");
                            _keys[i] = key; _values[i] = value;
                        }
                        public ImmutableSortedDictionary<TKey, TValue> WithComparers(IComparer<TKey>? keyComparer) { var made = new ImmutableSortedDictionary<TKey, TValue>(new List<TKey>(), new List<TValue>(), keyComparer ?? Comparer<TKey>.Default); foreach (var p in this) made.Put(p.Key, p.Value, false); return made; }
                        public int Count => _keys.Count;
                        public bool IsEmpty => _keys.Count == 0;
                        public TValue this[TKey key] { get { var i = Find(key); if (i < 0) throw new KeyNotFoundException($"The given key '{key}' was not present in the dictionary."); return _values[i]; } }
                        public IEnumerable<TKey> Keys { get { foreach (var key in _keys) yield return key; } }
                        public IEnumerable<TValue> Values { get { foreach (var value in _values) yield return value; } }
                        public bool ContainsKey(TKey key) => Find(key) >= 0;
                        public bool TryGetValue(TKey key, out TValue value) { var i = Find(key); value = i < 0 ? default! : _values[i]; return i >= 0; }
                        public TValue? GetValueOrDefault(TKey key) => TryGetValue(key, out var value) ? value : default;
                        public TValue GetValueOrDefault(TKey key, TValue defaultValue) => TryGetValue(key, out var value) ? value : defaultValue;
                        public ImmutableSortedDictionary<TKey, TValue> Add(TKey key, TValue value) { var made = Copied(); made.Put(key, value, false); return made; }
                        public ImmutableSortedDictionary<TKey, TValue> AddRange(IEnumerable<KeyValuePair<TKey, TValue>> items) { ArgumentNullException.ThrowIfNull(items); var made = Copied(); foreach (var p in items) made.Put(p.Key, p.Value, false); return made; }
                        public ImmutableSortedDictionary<TKey, TValue> SetItem(TKey key, TValue value) { var made = Copied(); made.Put(key, value, true); return made; }
                        public ImmutableSortedDictionary<TKey, TValue> Remove(TKey key) { var i = Find(key); if (i < 0) return this; var made = Copied(); made._keys.RemoveAt(i); made._values.RemoveAt(i); return made; }
                        public ImmutableSortedDictionary<TKey, TValue> Clear() => new ImmutableSortedDictionary<TKey, TValue>(new List<TKey>(), new List<TValue>(), _by);
                        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { for (var i = 0; i < _keys.Count; i++) yield return new KeyValuePair<TKey, TValue>(_keys[i], _values[i]); }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        public bool ContainsValue(TValue value) => _values.Contains(value);
                        public ImmutableSortedDictionary<TKey, TValue> SetItems(IEnumerable<KeyValuePair<TKey, TValue>> items) { ArgumentNullException.ThrowIfNull(items); var made = Copied(); foreach (var p in items) made.Put(p.Key, p.Value, true); return made; }
                        public ImmutableSortedDictionary<TKey, TValue> RemoveRange(IEnumerable<TKey> keys) { ArgumentNullException.ThrowIfNull(keys); var made = Copied(); foreach (var key in keys) made.Take(key); return made.Count == Count ? this : made; }
                        private bool Take(TKey key) { var i = Find(key); if (i < 0) return false; _keys.RemoveAt(i); _values.RemoveAt(i); return true; }
                        public Builder ToBuilder() => new Builder(Copied());
                        public sealed class Builder : IEnumerable<KeyValuePair<TKey, TValue>>
                        {
                            private ImmutableSortedDictionary<TKey, TValue> _of;
                            internal Builder(ImmutableSortedDictionary<TKey, TValue> of) { _of = of; }
                            public int Count => _of.Count;
                            public TValue this[TKey key] { get => _of[key]; set => _of.Put(key, value, true); }
                            public void Add(TKey key, TValue value) => _of.Put(key, value, false);
                            public void AddRange(IEnumerable<KeyValuePair<TKey, TValue>> items) { ArgumentNullException.ThrowIfNull(items); foreach (var p in items) _of.Put(p.Key, p.Value, false); }
                            public bool Remove(TKey key) => _of.Take(key);
                            public void Clear() { _of = _of.Clear(); }
                            public bool ContainsKey(TKey key) => _of.ContainsKey(key);
                            public bool ContainsValue(TValue value) => _of.ContainsValue(value);
                            public bool TryGetValue(TKey key, out TValue value) => _of.TryGetValue(key, out value);
                            public TValue? GetValueOrDefault(TKey key) => _of.GetValueOrDefault(key);
                            public TValue GetValueOrDefault(TKey key, TValue defaultValue) => _of.GetValueOrDefault(key, defaultValue);
                            public IEnumerable<TKey> Keys => _of.Keys;
                            public IEnumerable<TValue> Values => _of.Values;
                            public ImmutableSortedDictionary<TKey, TValue> ToImmutable() => _of.Copied();
                            public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { foreach (var p in _of) yield return p; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                    }
                    public static class ImmutableSortedSet
                    {
                        public static ImmutableSortedSet<T> Create<T>() => ImmutableSortedSet<T>.Empty;
                        public static ImmutableSortedSet<T> Create<T>(T item) => ImmutableSortedSet<T>.Empty.Add(item);
                        public static ImmutableSortedSet<T> Create<T>(ReadOnlySpan<T> items) => CreateRange(items.ToArray());
                        public static ImmutableSortedSet<T> Create<T>(params T[] items) => ImmutableSortedSet<T>.Empty.Union(items);
                        public static ImmutableSortedSet<T> Create<T>(IComparer<T>? comparer) => ImmutableSortedSet<T>.Empty.WithComparer(comparer);
                        public static ImmutableSortedSet<T> CreateRange<T>(IComparer<T>? comparer, IEnumerable<T> items) => ImmutableSortedSet<T>.Empty.WithComparer(comparer).Union(items);
                        public static ImmutableSortedSet<T>.Builder CreateBuilder<T>() => ImmutableSortedSet<T>.Empty.ToBuilder();
                        public static ImmutableSortedSet<T>.Builder CreateBuilder<T>(IComparer<T>? comparer) => ImmutableSortedSet<T>.Empty.WithComparer(comparer).ToBuilder();
                        public static ImmutableSortedSet<T> CreateRange<T>(IEnumerable<T> items) => ImmutableSortedSet<T>.Empty.Union(items);
                    }
                    [System.Runtime.CompilerServices.CollectionBuilder(typeof(ImmutableSortedSet), "Create")]
                    public sealed class ImmutableSortedSet<T> : IEnumerable<T>
                    {
                        public static readonly ImmutableSortedSet<T> Empty = new ImmutableSortedSet<T>(new List<T>(), Comparer<T>.Default);
                        private readonly List<T> _items; private readonly IComparer<T> _by;
                        private ImmutableSortedSet(List<T> items, IComparer<T> by) { _items = items; _by = by; }
                        private int Find(T item) { int low = 0, high = _items.Count - 1; while (low <= high) { var i = low + ((high - low) >> 1); var order = _by.Compare(_items[i], item); if (order == 0) return i; if (order < 0) low = i + 1; else high = i - 1; } return ~low; }
                        public ImmutableSortedSet<T> WithComparer(IComparer<T>? comparer) => new ImmutableSortedSet<T>(new List<T>(), comparer ?? Comparer<T>.Default).Union(_items);
                        public int Count => _items.Count;
                        public bool IsEmpty => _items.Count == 0;
                        public T this[int index] { get { if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index)); return _items[index]; } }
                        public T? Min => _items.Count == 0 ? default : _items[0];
                        public T? Max => _items.Count == 0 ? default : _items[_items.Count - 1];
                        public bool Contains(T value) => Find(value) >= 0;
                        public int IndexOf(T item) => Find(item);
                        public ImmutableSortedSet<T> Add(T value) { var i = Find(value); if (i >= 0) return this; var made = new List<T>(_items); made.Insert(~i, value); return new ImmutableSortedSet<T>(made, _by); }
                        public ImmutableSortedSet<T> Remove(T value) { var i = Find(value); if (i < 0) return this; var made = new List<T>(_items); made.RemoveAt(i); return new ImmutableSortedSet<T>(made, _by); }
                        public ImmutableSortedSet<T> Union(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); var made = new ImmutableSortedSet<T>(new List<T>(_items), _by); foreach (var item in other) { var i = made.Find(item); if (i < 0) made._items.Insert(~i, item); } return made; }
                        public ImmutableSortedSet<T> Except(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); var made = new ImmutableSortedSet<T>(new List<T>(_items), _by); foreach (var item in other) { var i = made.Find(item); if (i >= 0) made._items.RemoveAt(i); } return made; }
                        public ImmutableSortedSet<T> Clear() => new ImmutableSortedSet<T>(new List<T>(), _by);
                        public IEnumerable<T> Reverse() { for (var i = _items.Count - 1; i >= 0; i--) yield return _items[i]; }
                        public ImmutableSortedSet<T> Intersect(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); var made = Clear(); foreach (var item in other) if (Contains(item)) made = made.Add(_items[Find(item)]); return made; }
                        private bool Put(T item) { var i = Find(item); if (i >= 0) return false; _items.Insert(~i, item); return true; }
                        private bool Take(T item) { var i = Find(item); if (i < 0) return false; _items.RemoveAt(i); return true; }
                        public Builder ToBuilder() => new Builder(new ImmutableSortedSet<T>(new List<T>(_items), _by));
                        public sealed class Builder : IEnumerable<T>
                        {
                            private ImmutableSortedSet<T> _of;
                            internal Builder(ImmutableSortedSet<T> of) { _of = of; }
                            public int Count => _of.Count;
                            public T this[int index] => _of[index];
                            public T? Min => _of.Min;
                            public T? Max => _of.Max;
                            public bool Add(T item) => _of.Put(item);
                            public bool Remove(T item) => _of.Take(item);
                            public bool Contains(T item) => _of.Contains(item);
                            public int IndexOf(T item) => _of.IndexOf(item);
                            public void Clear() { _of = _of.Clear(); }
                            public void UnionWith(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); foreach (var item in other) _of.Put(item); }
                            public void ExceptWith(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); foreach (var item in new List<T>(other)) _of.Take(item); }
                            public void IntersectWith(IEnumerable<T> other) { _of = _of.Intersect(other).ToBuilder()._of; }
                            public ImmutableSortedSet<T> ToImmutable() => new ImmutableSortedSet<T>(new List<T>(_of._items), _of._by);
                            public IEnumerator<T> GetEnumerator() { foreach (var item in _of) yield return item; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                        public IEnumerator<T> GetEnumerator() { foreach (var item in _items) yield return item; }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                    }
                }
                public static class ImmutableSortedExtensions
                {
                    public static ImmutableSortedDictionary<TKey, TValue> ToImmutableSortedDictionary<TKey, TValue>(this IEnumerable<KeyValuePair<TKey, TValue>> source) where TKey : notnull { ArgumentNullException.ThrowIfNull(source); return ImmutableSortedDictionary<TKey, TValue>.Empty.AddRange(source); }
                    public static ImmutableSortedDictionary<TKey, TValue> ToImmutableSortedDictionary<TSource, TKey, TValue>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector, Func<TSource, TValue> elementSelector) where TKey : notnull
                    {
                        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(keySelector); ArgumentNullException.ThrowIfNull(elementSelector);
                        var made = new List<KeyValuePair<TKey, TValue>>();
                        foreach (var x in source) made.Add(new KeyValuePair<TKey, TValue>(keySelector(x), elementSelector(x)));
                        return ImmutableSortedDictionary<TKey, TValue>.Empty.AddRange(made);
                    }
                    public static ImmutableSortedSet<TSource> ToImmutableSortedSet<TSource>(this IEnumerable<TSource> source, IComparer<TSource>? comparer) { ArgumentNullException.ThrowIfNull(source); return ImmutableSortedSet<TSource>.Empty.WithComparer(comparer).Union(source); }
                    public static ImmutableSortedSet<TSource> ToImmutableSortedSet<TSource>(this IEnumerable<TSource> source) { ArgumentNullException.ThrowIfNull(source); return ImmutableSortedSet<TSource>.Empty.Union(source); }
                }
                """),
            ["ImmutableQueue"] = (new[] { "System.Collections.Immutable.ImmutableQueue", "System.Collections.Immutable.ImmutableStack" }, """
                namespace System.Collections.Immutable
                {
                    public static class ImmutableQueue
                    {
                        public static ImmutableQueue<T> Create<T>() => ImmutableQueue<T>.Empty;
                        public static ImmutableQueue<T> Create<T>(T item) => ImmutableQueue<T>.Empty.Enqueue(item);
                        public static ImmutableQueue<T> Create<T>(ReadOnlySpan<T> items) => CreateRange(items.ToArray());
                        public static ImmutableQueue<T> Create<T>(params T[] items) { ArgumentNullException.ThrowIfNull(items); return CreateRange(items); }
                        public static ImmutableQueue<T> CreateRange<T>(IEnumerable<T> items) { ArgumentNullException.ThrowIfNull(items); var made = ImmutableQueue<T>.Empty; foreach (var item in items) made = made.Enqueue(item); return made; }
                    }
                    [System.Runtime.CompilerServices.CollectionBuilder(typeof(ImmutableQueue), "Create")]
                    public sealed class ImmutableQueue<T> : IEnumerable<T>
                    {
                        public static ImmutableQueue<T> Empty { get; } = new ImmutableQueue<T>(new List<T>());
                        private readonly List<T> _items;
                        private ImmutableQueue(List<T> items) { _items = items; }
                        public bool IsEmpty => _items.Count == 0;
                        public ImmutableQueue<T> Clear() => Empty;
                        public ImmutableQueue<T> Enqueue(T value) => new ImmutableQueue<T>(new List<T>(_items) { value });
                        private int Next() { if (_items.Count == 0) throw new InvalidOperationException("This operation does not apply to an empty instance."); return 0; }
                        public T Peek() => _items[Next()];
                        public ImmutableQueue<T> Dequeue() { var at = Next(); var made = new List<T>(_items); made.RemoveAt(at); return new ImmutableQueue<T>(made); }
                        public ImmutableQueue<T> Dequeue(out T value) { value = Peek(); return Dequeue(); }
                        public IEnumerator<T> GetEnumerator() { for (var i = 0; i < _items.Count; i++) yield return _items[i]; }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                    }

                    public static class ImmutableStack
                    {
                        public static ImmutableStack<T> Create<T>() => ImmutableStack<T>.Empty;
                        public static ImmutableStack<T> Create<T>(T item) => ImmutableStack<T>.Empty.Push(item);
                        public static ImmutableStack<T> Create<T>(ReadOnlySpan<T> items) => CreateRange(items.ToArray());
                        public static ImmutableStack<T> Create<T>(params T[] items) { ArgumentNullException.ThrowIfNull(items); return CreateRange(items); }
                        public static ImmutableStack<T> CreateRange<T>(IEnumerable<T> items) { ArgumentNullException.ThrowIfNull(items); var made = ImmutableStack<T>.Empty; foreach (var item in items) made = made.Push(item); return made; }
                    }
                    [System.Runtime.CompilerServices.CollectionBuilder(typeof(ImmutableStack), "Create")]
                    public sealed class ImmutableStack<T> : IEnumerable<T>
                    {
                        public static ImmutableStack<T> Empty { get; } = new ImmutableStack<T>(new List<T>());
                        private readonly List<T> _items;
                        private ImmutableStack(List<T> items) { _items = items; }
                        public bool IsEmpty => _items.Count == 0;
                        public ImmutableStack<T> Clear() => Empty;
                        public ImmutableStack<T> Push(T value) => new ImmutableStack<T>(new List<T>(_items) { value });
                        private int Next() { if (_items.Count == 0) throw new InvalidOperationException("This operation does not apply to an empty instance."); return _items.Count - 1; }
                        public T Peek() => _items[Next()];
                        public ImmutableStack<T> Pop() { var at = Next(); var made = new List<T>(_items); made.RemoveAt(at); return new ImmutableStack<T>(made); }
                        public ImmutableStack<T> Pop(out T value) { value = Peek(); return Pop(); }
                        public IEnumerator<T> GetEnumerator() { for (var i = _items.Count - 1; i >= 0; i--) yield return _items[i]; }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                    }
                }
                """),
            ["Lock"] = (new[] { "System.Threading.Lock" }, """
                namespace System.Threading
                {
                    public sealed class Lock
                    {
                        private int _held;
                        public bool IsHeldByCurrentThread => _held > 0;
                        public void Enter() => _held++;
                        public bool TryEnter() { _held++; return true; }
                        public bool TryEnter(int millisecondsTimeout) => TryEnter();
                        public bool TryEnter(TimeSpan timeout) => TryEnter();
                        public void Exit() { if (_held == 0) throw new SynchronizationLockException("The calling thread does not hold the lock."); _held--; }
                        public Scope EnterScope() { _held++; return new Scope(this); }
                        public ref struct Scope { private Lock? _of; internal Scope(Lock of) { _of = of; } public void Dispose() { var of = _of; if (of == null) return; _of = null; of.Exit(); } }
                    }
                }
                """),
            ["SemaphoreSlim"] = (new[] { "System.Threading.SemaphoreSlim" }, """
                namespace System.Threading
                {
                    public class SemaphoreSlim : IDisposable
                    {
                        private int _count; private readonly int _max; private bool _gone;
                        private readonly List<System.Threading.Tasks.TaskCompletionSource<bool>> _waiting = new();
                        public SemaphoreSlim(int initialCount) : this(initialCount, int.MaxValue) { }
                        public SemaphoreSlim(int initialCount, int maxCount)
                        {
                            if (initialCount < 0 || initialCount > maxCount) throw new ArgumentOutOfRangeException(nameof(initialCount), initialCount, "The initialCount argument must be non-negative and less than or equal to the maximumCount.");
                            if (maxCount <= 0) throw new ArgumentOutOfRangeException(nameof(maxCount), maxCount, "The maximumCount argument must be a positive number. If a maximum is not required, use the constructor without a maxCount parameter.");
                            _count = initialCount; _max = maxCount;
                        }
                        private void Check() { if (_gone) throw new ObjectDisposedException("System.Threading.SemaphoreSlim"); }
                        public int CurrentCount => _count;
                        public System.Threading.Tasks.Task WaitAsync() => WaitAsync(-1, default);
                        public System.Threading.Tasks.Task WaitAsync(CancellationToken cancellationToken) => WaitAsync(-1, cancellationToken);
                        public System.Threading.Tasks.Task<bool> WaitAsync(int millisecondsTimeout) => WaitAsync(millisecondsTimeout, default);
                        public System.Threading.Tasks.Task<bool> WaitAsync(TimeSpan timeout) => WaitAsync(timeout, default);
                        public System.Threading.Tasks.Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
                        {
                            Check();
                            return WaitAsync(Whole(timeout), cancellationToken);
                        }
                        public System.Threading.Tasks.Task<bool> WaitAsync(int millisecondsTimeout, CancellationToken cancellationToken)
                        {
                            Check();
                            if (millisecondsTimeout < -1) throw new ArgumentOutOfRangeException(nameof(millisecondsTimeout), millisecondsTimeout, "The timeout must represent a value between -1 and Int32.MaxValue, inclusive.");
                            return Waits(millisecondsTimeout, cancellationToken);
                        }
                        // (Longer than a timer here can be, weeks: until it's let in.)
                        private static int Whole(TimeSpan timeout) => timeout.TotalMilliseconds <= -2 ? throw new ArgumentOutOfRangeException(nameof(timeout), timeout.ToString(), "The value needs to translate in milliseconds to -1 (signifying an infinite timeout), or be non-negative.")
                            : timeout.TotalMilliseconds > int.MaxValue ? -1 : (int)timeout.TotalMilliseconds;
                        public bool Wait(TimeSpan timeout)
                        {
                            Check();
                            return Wait(Whole(timeout));
                        }
                        public bool Wait(int millisecondsTimeout) { Check(); if (millisecondsTimeout < -1) throw new ArgumentOutOfRangeException(nameof(millisecondsTimeout), millisecondsTimeout, "The timeout must represent a value between -1 and Int32.MaxValue, inclusive."); if (_count > 0) { _count--; return true; } if (millisecondsTimeout == 0) return false; throw new PlatformNotSupportedException("Cannot wait on monitors on this runtime."); }
                        public void Wait() => Wait(-1);
                        public void Wait(CancellationToken cancellationToken) => Wait(-1, cancellationToken);
                        public bool Wait(TimeSpan timeout, CancellationToken cancellationToken) { Check(); return Wait(Whole(timeout), cancellationToken); }
                        public bool Wait(int millisecondsTimeout, CancellationToken cancellationToken) { Check(); cancellationToken.ThrowIfCancellationRequested(); return Wait(millisecondsTimeout); }
                        private async System.Threading.Tasks.Task<bool> Waits(int wait, CancellationToken cancellationToken)
                        {
                            if (cancellationToken.IsCancellationRequested) throw new System.Threading.Tasks.TaskCanceledException();
                            if (_count > 0) { _count--; return true; }
                            if (wait == 0) return false;
                            var turn = new System.Threading.Tasks.TaskCompletionSource<bool>();
                            _waiting.Add(turn);
                            if (wait < 0 && !cancellationToken.CanBeCanceled) return await turn.Task;
                            var end = new CancellationTokenSource();
                            _ = Stop(turn, wait, cancellationToken, end.Token);
                            try { return await turn.Task; } finally { end.Cancel(); }
                        }
                        private async System.Threading.Tasks.Task Stop(System.Threading.Tasks.TaskCompletionSource<bool> turn, int wait, CancellationToken cancellationToken, CancellationToken end)
                        {
                            using var both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, end);
                            try { await System.Threading.Tasks.Task.Delay(wait, both.Token); if (_waiting.Remove(turn)) turn.TrySetResult(false); }
                            catch (OperationCanceledException) { if (cancellationToken.IsCancellationRequested && _waiting.Remove(turn)) turn.TrySetException(new OperationCanceledException()); }
                        }
                        public int Release() => Release(1);
                        public int Release(int releaseCount)
                        {
                            Check();
                            if (releaseCount < 1) throw new ArgumentOutOfRangeException(nameof(releaseCount), releaseCount, "The releaseCount argument must be greater than zero.");
                            if (_max - _count < releaseCount) throw new SemaphoreFullException("Adding the specified count to the semaphore would cause it to exceed its maximum count.");
                            var before = _count; _count += releaseCount;
                            while (_count > 0 && _waiting.Count > 0) { var next = _waiting[0]; _waiting.RemoveAt(0); _count--; next.TrySetResult(true); }
                            return before;
                        }
                        public void Dispose() { _gone = true; }
                    }
                }
                """),
            ["PeriodicTimer"] = (new[] { "System.Threading.PeriodicTimer" }, """
                namespace System.Threading
                {
                    public sealed class PeriodicTimer : IDisposable
                    {
                        private TimeSpan _period; private DateTime _next; private bool _gone; private readonly CancellationTokenSource _end = new();
                        public PeriodicTimer(TimeSpan period) { Check(period); _period = period; _next = DateTime.UtcNow + period; }
                        private static void Check(TimeSpan period) { if (period.TotalMilliseconds < 1 && period.TotalMilliseconds != -1 || period.TotalMilliseconds > 4294967294.0) throw new ArgumentOutOfRangeException(nameof(period)); }
                        public TimeSpan Period { get => _period; set { Check(value); _period = value; _next = DateTime.UtcNow + value; } }
                        private bool _waiting;
                        public async System.Threading.Tasks.ValueTask<bool> WaitForNextTickAsync(CancellationToken cancellationToken = default)
                        {
                            if (_waiting) throw new InvalidOperationException("Operation is not valid due to the current state of the object.");
                            if (cancellationToken.IsCancellationRequested) throw new System.Threading.Tasks.TaskCanceledException();
                            if (_gone) return false;
                            _waiting = true;
                            try
                            {
                                using var both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _end.Token);
                                while (true)
                                {
                                    var now = DateTime.UtcNow;
                                    if (now >= _next) { while (_next <= now) _next += _period; return true; }
                                    var wait = (int)Math.Ceiling((_next - now).TotalMilliseconds);
                                    await System.Threading.Tasks.Task.Delay(wait < 1 ? 1 : wait, both.Token);
                                }
                            }
                            catch (OperationCanceledException) when (_gone) { return false; }
                            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw new OperationCanceledException(); }
                            finally { _waiting = false; }
                        }
                        public void Dispose() { if (_gone) return; _gone = true; _end.Cancel(); }
                    }
                }
                """),
            // <Uri>
            ["Uri"] = (new[] { "'System.Uri", "System.Uri'", "is System.Uri", "System.UriBuilder" }, """
                namespace System
                {
                    public class Uri : IEquatable<Uri>
                    {
                        public static readonly string SchemeDelimiter = "://", UriSchemeHttp = "http", UriSchemeHttps = "https", UriSchemeFtp = "ftp", UriSchemeWs = "ws", UriSchemeWss = "wss", UriSchemeMailto = "mailto", UriSchemeFile = "file";
                        private readonly string _given; private string _scheme = "", _user = "", _host = "", _path = "", _query = "", _fragment = "", _seen = ""; private int _port = -1; private bool _absolute, _slashes, _signed; private UriHostNameType _kind;
                        public Uri(string uriString) : this(uriString, UriKind.Absolute) { }
                        public Uri(string uriString, UriKind uriKind)
                        {
                            ArgumentNullException.ThrowIfNull(uriString);
                            _given = uriString;
                            if (Read(uriString, uriKind) is { } wrong) throw new UriFormatException((wrong.StartsWith("A relative", StringComparison.Ordinal) ? "" : "Invalid URI: ") + wrong);
                        }
                        public Uri(Uri baseUri, string? relativeUri) : this(Joined(baseUri, relativeUri), UriKind.Absolute) { }
                        public Uri(Uri baseUri, Uri relativeUri) : this(Joined(baseUri, relativeUri.OriginalString), UriKind.Absolute) { }
                        private Uri(string uriString, UriKind uriKind, bool tried) { _given = uriString; _tried = Read(uriString, uriKind) == null; }
                        private readonly bool _tried;
                        public static bool TryCreate(string? uriString, UriKind uriKind, out Uri? result)
                        {
                            result = null;
                            if (uriString == null) return false;
                            var made = new Uri(uriString, uriKind, true);
                            if (made._tried) result = made;
                            return made._tried;
                        }
                        public static bool TryCreate(Uri? baseUri, string? relativeUri, out Uri? result)
                        {
                            result = null;
                            if (baseUri == null || relativeUri == null || !baseUri._absolute) return false;
                            return TryCreate(Joined(baseUri, relativeUri), UriKind.Absolute, out result);
                        }
                        private static int DefaultPort(string scheme) => scheme switch { "http" or "ws" => 80, "https" or "wss" => 443, "ftp" => 21, _ => -1 };
                        private static bool Letter(char c) => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z';
                        private static bool Number(char c) => c >= '0' && c <= '9';
                        private static int SchemeEnd(string s)
                        {
                            for (var i = 0; i < s.Length; i++) { var c = s[i]; if (c == ':') return i; if (!(Letter(c) || i > 0 && (Number(c) || c is '+' or '-' or '.'))) return -1; }
                            return -1;
                        }
                        private static string Trimmed(string s) => s.Trim(' ', '\t', '\r', '\n');
                        private string? Read(string given, UriKind kind)
                        {
                            // (//host/x is one of a path's, unless asked for as a whole one: a file on that host.)
                            if (kind != UriKind.Absolute && given.StartsWith('/')) return null;
                            var wrong = Whole(given);
                            if (kind == UriKind.Absolute) return wrong;
                            if (wrong == null) return kind == UriKind.Relative ? "A relative URI cannot be created because the 'uriString' parameter represents an absolute URI." : null;
                            // (Any text is a relative one, but for one that began as a whole one and has a wrong host or port.)
                            if (wrong is not ("The URI is empty." or "The format of the URI could not be determined." or "The Authority/Host could not be parsed." or "The URI scheme is not valid.")) return wrong;
                            _scheme = _user = _host = _path = _query = _fragment = "";
                            return null;
                        }
                        private string? Whole(string given)
                        {
                            var s = Trimmed(given);
                            if (given.Length == 0) return "The URI is empty.";
                            var end = SchemeEnd(s);
                            if (end == 1 || s.Length > 1 && s[0] is '/' or '\\' && s[1] is '/' or '\\') return Files(s, false);
                            if (end <= 0) return s.IndexOf(':') > 0 ? "The URI scheme is not valid." : "The format of the URI could not be determined.";
                            _scheme = s.Substring(0, end).ToLowerInvariant();
                            if (_scheme == "file") return Files(s.Substring(end + 1), true);
                            var known = DefaultPort(_scheme) >= 0;
                            var rest = s.Substring(end + 1);
                            if (rest.StartsWith("//", StringComparison.Ordinal) || known && rest.Length > 1 && rest[0] is '/' or '\\' && rest[1] is '/' or '\\')
                            {
                                _slashes = true;
                                var from = 2; if (known && from < rest.Length && rest[from] is '/' or '\\') return "The hostname could not be parsed.";
                                var stop = from; while (stop < rest.Length && rest[stop] is not ('/' or '?' or '#')) stop++;
                                if (ReadAuthority(rest.Substring(from, stop - from), known) is { } wrong) return wrong;
                                rest = rest.Substring(stop);
                                if (known) { stop = rest.IndexOfAny(new[] { '?', '#' }); rest = stop < 0 ? rest.Replace('\\', '/') : rest.Substring(0, stop).Replace('\\', '/') + rest.Substring(stop); }
                            }
                            else if (known) return "The Authority/Host could not be parsed.";
                            var seen = "";
                            var hash = rest.IndexOf('#'); if (hash >= 0 && _scheme != "mailto") { _fragment = Escaped(rest.Substring(hash)); seen = Shown(Sound(rest.Substring(hash))); if (_fragment != rest.Substring(hash)) seen = "#" + seen.Substring(1).Replace("#", "%23"); rest = rest.Substring(0, hash); }
                            var ask = rest.IndexOf('?'); if (ask >= 0 && _scheme == "ftp") rest = rest.Replace("?", "%3F"); else if (ask >= 0) { _query = Escaped(rest.Substring(ask)); seen = Shown(Sound(rest.Substring(ask))) + seen; rest = rest.Substring(0, ask); }
                            if (_scheme == "mailto" && rest.IndexOf('@') is > 0 and var sign)
                            {
                                _user = rest.Substring(0, sign); _host = rest.Substring(sign + 1).ToLowerInvariant(); _kind = UriHostNameType.Dns; _port = 25; rest = "";
                            }
                            _path = Escaped(rest); rest = Sound(rest);
                            if ((known || _slashes) && _path.Length == 0) _path = rest = "/";
                            if (known || _slashes) { _path = Compressed(_path); rest = Compressed(rest); }
                            _seen = Shown(rest) + seen;
                            _absolute = true;
                            return null;
                        }
                        // C:\\a\\b.txt, \\\\server\\share, and file:///C:/a: as on Windows.
                        private string? Files(string s, bool said)
                        {
                            var tail = "";
                            if (said)
                            {
                                var hash = s.IndexOf('#'); if (hash >= 0) { _fragment = Escaped(s.Substring(hash)); tail = Shown(Sound(s.Substring(hash))); s = s.Substring(0, hash); }
                                var ask = s.IndexOf('?'); if (ask >= 0) { _query = Escaped(s.Substring(ask)); tail = Shown(Sound(s.Substring(ask))) + tail; s = s.Substring(0, ask); }
                            }
                            else s = s.Replace("%", "%25").Replace("#", "%23").Replace("?", "%3F");
                            s = s.Replace('\\', '/');
                            var from = 0; while (from < s.Length && s[from] == '/') from++;
                            var disk = from + 1 < s.Length && Letter(s[from]) && s[from + 1] is ':' or '|';
                            if (disk && (from + 2 >= s.Length ? !said : s[from + 2] != '/')) return said || from + 2 < s.Length ? "A Dos path must be rooted, for example, 'c:\\\\'." : "The format of the URI could not be determined.";
                            string path;
                            if (disk) { path = Sound(s.Substring(from + 2)); var drive = s[from] + ":"; _path = drive + Compressed(Escaped(path)); path = "/" + drive + Compressed(path); }
                            else if ((from is 2 or > 3) && s.Length > from)
                            {
                                var stop = s.IndexOf('/', from); if (stop < 0) stop = s.Length;
                                var host = s.Substring(from, stop - from);
                                if (host.Length == 0 || host.Contains(':') || host.Contains('@') || !Named(host, false)) return "The hostname could not be parsed.";
                                path = Compressed(Sound(s.Substring(stop))); _path = Compressed(Escaped(s.Substring(stop)));
                            }
                            else if (said && from == 3) { path = Compressed(Sound(s.Substring(from - 1))); _path = Compressed(Escaped(s.Substring(from - 1))); }
                            else if (said && from == 2 && s.Length == 2) _path = path = "/";
                            else if (!said && from == s.Length) return "The format of the URI could not be determined.";
                            else return said && from < 2 ? "The Authority/Host could not be parsed." : "The hostname could not be parsed.";
                            _scheme = "file"; _slashes = true; _absolute = true; if (_host.Length == 0) _kind = UriHostNameType.Basic;
                            _seen = Shown(path) + tail;
                            return null;
                        }
                        private string? ReadAuthority(string s, bool known)
                        {
                            var at = s.IndexOf('@');
                            if (at >= 0) { _signed = true; _user = Escaped(s.Substring(0, at)); s = s.Substring(at + 1); }
                            var host = s; string? port = null;
                            if (s.StartsWith('['))
                            {
                                var close = s.IndexOf(']');
                                if (close < 0) return "The hostname could not be parsed.";
                                host = s.Substring(0, close + 1);
                                if (close + 1 < s.Length) { if (s[close + 1] != ':') return "The hostname could not be parsed."; port = s.Substring(close + 2); }
                                if (Six(host.Substring(1, host.Length - 2)) is not { } six) return "The hostname could not be parsed.";
                                _host = "[" + six + "]"; _kind = UriHostNameType.IPv6;
                            }
                            else
                            {
                                var colon = s.IndexOf(':');
                                if (colon >= 0) { host = s.Substring(0, colon); port = s.Substring(colon + 1); }
                                if (host.Length == 0) { if (known || port != null || _user.Length > 0) return "The hostname could not be parsed."; _kind = UriHostNameType.Basic; }
                                else if (!Named(host, known)) return "The hostname could not be parsed.";
                            }
                            _port = DefaultPort(_scheme);
                            if (!string.IsNullOrEmpty(port))
                            {
                                var made = 0;
                                foreach (var c in port) { if (!Number(c)) return "Invalid port specified."; made = made * 10 + (c - '0'); if (made > 65535) return "Invalid port specified."; }
                                _port = made;
                            }
                            return null;
                        }
                        private bool Named(string host, bool known)
                        {
                            foreach (var c in host) if (c >= 128 && !char.IsLetterOrDigit(c)) throw new NotSupportedException("A host name with signs beyond ASCII that aren't letters isn't supported in the browser; write its xn-- form.");
                            var parts = host.Split('.');
                            if ((known ? parts.Length <= 4 : parts.Length == 4) && Address(parts) is { } four) { _host = four; _kind = UriHostNameType.IPv4; return true; }
                            _host = host.ToLowerInvariant(); _kind = UriHostNameType.Dns;
                            var size = parts.Length - (parts.Length > 1 && parts[parts.Length - 1].Length == 0 ? 1 : 0); var dns = true;
                            for (var i = 0; i < size; i++) dns = dns && parts[i].Length is > 0 and < 64 && parts[i].All(c => Letter(c) || Number(c) || c is '-' or '_' || c >= 128) && (Letter(parts[i][0]) || Number(parts[i][0]) || parts[i][0] >= 128);
                            if (dns) return true;
                            foreach (var c in host) if (c <= ' ' || c is '"' or '<' or '>' or '\\' or '^' or '`' or '{' or '|' or '}' or '%' or '[' or ']' or '@') return false;
                            if (host[0] == '.' || known && host.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
                            _kind = UriHostNameType.Basic; return true;
                        }
                        // 127.0.0.1, and what C's inet_aton reads as one: fewer parts, octal and hexadecimal ones.
                        private static string? Address(string[] parts)
                        {
                            var made = 0L;
                            for (var i = 0; i < parts.Length; i++)
                            {
                                var p = parts[i]; if (p.Length == 0) return null;
                                var by = p.Length > 1 && p[0] == '0' ? p.Length > 2 && p[1] is 'x' or 'X' ? 16 : 8 : 10; if (by == 16) p = p.Substring(2);
                                var value = 0L;
                                foreach (var c in p) { if (!IsHexDigit(c)) return null; var digit = Number(c) ? c - '0' : (c | 32) - 'a' + 10; if (digit >= by) return null; value = value * by + digit; if (value > 4294967295) return null; }
                                var last = i == parts.Length - 1;
                                if (value > (last ? 4294967295 >> (8 * i) : 255)) return null;
                                made += last ? value : value << (24 - 8 * i);
                            }
                            return (made >> 24) + "." + (made >> 16 & 255) + "." + (made >> 8 & 255) + "." + (made & 255);
                        }
                        private static string? Six(string s)
                        {
                            if (s.IndexOf('%') >= 0 || s.IndexOf('.') >= 0) throw new NotSupportedException("This form of an IPv6 address isn't supported in the browser.");
                            var gap = s.IndexOf("::", StringComparison.Ordinal);
                            if (gap >= 0 && s.IndexOf("::", gap + 1, StringComparison.Ordinal) >= 0) return null;
                            var head = gap < 0 ? s : s.Substring(0, gap); var tail = gap < 0 ? "" : s.Substring(gap + 2);
                            var parts = new List<int>(); var count = 0;
                            foreach (var half in new[] { head, tail })
                            {
                                if (half.Length > 0) foreach (var p in half.Split(':')) { if (p.Length is 0 or > 4 || !p.All(IsHexDigit)) return null; parts.Add(Convert.ToInt32(p, 16)); }
                                if (count == 0) count = parts.Count + 1;
                            }
                            if (gap < 0 ? parts.Count != 8 : parts.Count > 7) return null;
                            if (gap >= 0) while (parts.Count < 8) parts.Insert(count - 1, 0);
                            int best = -1, size = 1;
                            for (var i = 0; i < 8; i++) { var k = i; while (k < 8 && parts[k] == 0) k++; if (k - i > size) { best = i; size = k - i; } }
                            var made = "";
                            for (var i = 0; i < 8; i++) { if (i == best) { made += "::"; i += size - 1; continue; } if (made.Length > 0 && !made.EndsWith(':')) made += ":"; made += parts[i].ToString("x"); }
                            return made;
                        }
                        private static bool Unreserved(char c) => Letter(c) || Number(c) || c is '-' or '.' or '_' or '~';
                        private static string Hex(int b) => "%" + b.ToString("X2");
                        private static string Escaped(string s)
                        {
                            var made = new System.Text.StringBuilder();
                            for (var i = 0; i < s.Length; i++)
                            {
                                var c = s[i];
                                if (c == '%')
                                {
                                    if (i + 2 < s.Length && IsHexDigit(s[i + 1]) && IsHexDigit(s[i + 2]))
                                    {
                                        var held = (char)Convert.ToInt32(s.Substring(i + 1, 2), 16);
                                        if (Unreserved(held)) made.Append(held); else made.Append(s.Substring(i, 3));
                                        i += 2;
                                    }
                                    else made.Append("%25");
                                }
                                else if (Unreserved(c) || ":/?#[]@!$&'()*+,;=".IndexOf(c) >= 0) made.Append(c);
                                else { var size = char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? 2 : 1; foreach (var b in System.Text.Encoding.UTF8.GetBytes(s.Substring(i, size))) made.Append(Hex(b)); i += size - 1; }
                            }
                            return made.ToString();
                        }
                        // (A % that escapes nothing is one of its own, and an escaped letter is the letter.)
                        private static string Sound(string s)
                        {
                            var made = new System.Text.StringBuilder();
                            for (var i = 0; i < s.Length; i++)
                                if (s[i] != '%') made.Append(s[i]);
                                else if (i + 2 < s.Length && IsHexDigit(s[i + 1]) && IsHexDigit(s[i + 2])) { var held = (char)Convert.ToInt32(s.Substring(i + 1, 2), 16); if (Unreserved(held)) made.Append(held); else made.Append(s.Substring(i, 3)); i += 2; }
                                else made.Append("%25");
                            return made.ToString();
                        }
                        // (.NET leaves a text as it is that has nothing it would write another way: a letter of another language, or one that's escaped for nothing.)
                        private static bool Telling(string s) { for (var i = 0; i < s.Length; i++) if (s[i] >= 128 || s[i] == '%' && i + 2 < s.Length && IsHexDigit(s[i + 1]) && IsHexDigit(s[i + 2]) && (char)Convert.ToInt32(s.Substring(i + 1, 2), 16) is var held && (held >= 128 || Unreserved(held))) return true; return false; }
                        private static bool Unicode(string s) { for (var i = 0; i < s.Length; i++) if (s[i] >= 128 || s[i] == '%' && i + 2 < s.Length && s[i + 1] is >= '8' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F' && IsHexDigit(s[i + 2])) return true; return false; }
                        private static string Compressed(string path)
                        {
                            var parts = path.Split('/'); var kept = new List<string>();
                            for (var i = 1; i < parts.Length; i++)
                            {
                                var last = i == parts.Length - 1;
                                if (parts[i] == ".") { if (last) kept.Add(""); }
                                else if (parts[i] == "..") { if (kept.Count > 0) kept.RemoveAt(kept.Count - 1); if (last) kept.Add(""); }
                                else kept.Add(parts[i]);
                            }
                            return "/" + string.Join("/", kept);
                        }
                        // Read by a person: what's escaped shown, but for what would then mean another thing.
                        private static string Shown(string s)
                        {
                            var made = new System.Text.StringBuilder();
                            for (var i = 0; i < s.Length; i++)
                            {
                                if (s[i] != '%' || i + 2 >= s.Length) { made.Append(s[i]); continue; }
                                var bytes = new List<byte>(); var k = i;
                                while (k + 2 < s.Length && s[k] == '%' && Uri.IsHexDigit(s[k + 1]) && Uri.IsHexDigit(s[k + 2])) { bytes.Add((byte)Convert.ToInt32(s.Substring(k + 1, 2), 16)); k += 3; }
                                if (bytes.Count == 0) { made.Append('%'); continue; }
                                for (var b = 0; b < bytes.Count; b++)
                                {
                                    var c = (char)bytes[b];
                                    if (c < 128) { if (c < ' ' || c == 127 || ":/?#[]@!$&'()*+,;=%\\".IndexOf(c) >= 0) made.Append(s.Substring(i + b * 3, 3)); else made.Append(c); continue; }
                                    var size = c >= 0xf0 ? 4 : c >= 0xe0 ? 3 : c >= 0xc2 ? 2 : 1;
                                    var text = size > 1 && b + size <= bytes.Count ? System.Text.Encoding.UTF8.GetString(bytes.GetRange(b, size).ToArray()) : "\ufffd";
                                    if (text.IndexOf('\ufffd') >= 0 || text.Length == 1 && (text[0] >= '\u200e' && text[0] <= '\u200f' || text[0] >= '\u202a' && text[0] <= '\u202e' || text[0] < '\u00a0')) { made.Append(s.Substring(i + b * 3, 3)); continue; }
                                    made.Append(text); b += size - 1;
                                }
                                i = k - 1;
                            }
                            return made.ToString();
                        }
                        private Uri Known() => _absolute ? this : throw new InvalidOperationException("This operation is not supported for a relative URI.");
                        public bool IsAbsoluteUri => _absolute;
                        public string OriginalString => _given;
                        public bool UserEscaped => false;
                        public string Scheme => Known()._scheme;
                        public string Host => Known()._host;
                        public string DnsSafeHost => Host.Trim('[', ']');
                        // (RFC 3492)
                        private static string Punycode(string host)
                        {
                            return string.Join(".", host.Split('.').Select(label =>
                            {
                                if (label.All(c => c < 128)) return label;
                                var points = new List<int>(); for (var i = 0; i < label.Length; i++) { points.Add(char.ConvertToUtf32(label, i)); if (char.IsHighSurrogate(label[i])) i++; }
                                var made = new string(label.Where(c => c < 128).ToArray()); int plain = made.Length, done = plain, n = 128, delta = 0, bias = 72; if (plain > 0) made += "-";
                                while (done < points.Count)
                                {
                                    var next = points.Where(p => p >= n).Min(); delta += (next - n) * (done + 1); n = next;
                                    foreach (var p in points)
                                    {
                                        if (p < n) delta++;
                                        if (p != n) continue;
                                        var q = delta;
                                        for (var k = 36; ; k += 36) { var t = k <= bias ? 1 : k >= bias + 26 ? 26 : k - bias; if (q < t) break; made += Digit(t + (q - t) % (36 - t)); q = (q - t) / (36 - t); }
                                        made += Digit(q);
                                        delta = done == plain ? delta / 700 : delta / 2; delta += delta / (done + 1); var j = 0; while (delta > 455) { delta /= 35; j += 36; } bias = j + 36 * delta / (delta + 38);
                                        delta = 0; done++;
                                    }
                                    delta++; n++;
                                }
                                return "xn--" + made;
                            }));
                        }
                        private static char Digit(int d) => (char)(d < 26 ? 'a' + d : '0' + d - 26);
                        public string IdnHost => DnsSafeHost.Any(c => c >= 128) ? Punycode(DnsSafeHost) : DnsSafeHost;
                        public int Port => Known()._port;
                        public bool IsDefaultPort => Known()._port == (_scheme == "mailto" ? 25 : DefaultPort(_scheme));
                        public string UserInfo => Known()._user;
                        public string AbsolutePath => Known()._path;
                        public string LocalPath => Known()._scheme != "file" ? UnescapeDataString(_path) : _host.Length > 0 ? "\\\\" + _host + UnescapeDataString(_path == "/" && !_given.Trim().EndsWith('/') ? "" : _path).Replace('/', '\\') : Disk ? UnescapeDataString(_path).Replace('/', '\\') : UnescapeDataString(_path);
                        public string Query => Known()._query;
                        public string Fragment => Known()._fragment;
                        public string PathAndQuery => Known()._path + _query;
                        public string Authority => Known()._host + (IsDefaultPort ? "" : ":" + _port);
                        public UriHostNameType HostNameType => Known()._kind;
                        public bool IsFile => Known()._scheme == "file";
                        public bool IsUnc => Known()._scheme == "file" && _host.Length > 0;
                        public bool IsLoopback => Known()._host is "localhost" or "loopback" or "[::1]" || _kind == UriHostNameType.IPv4 && _host.StartsWith("127.", StringComparison.Ordinal) || _host.Length == 0 && _slashes;
                        private string Start => _scheme + (_slashes ? "://" : ":") + (_user.Length > 0 || _signed ? _user + "@" : "") + (_scheme == "mailto" ? _host : Authority);
                        private bool Disk => _scheme == "file" && _path.Length > 1 && _path[1] == ':';
                        public string AbsoluteUri => Known().Start + (Disk ? "/" : "") + _path + _query + _fragment;
                        public string[] Segments
                        {
                            get
                            {
                                var path = (Disk ? "/" : "") + AbsolutePath; var made = new List<string>(); var from = 0;
                                while (from < path.Length) { var i = path.IndexOf('/', from); if (i < 0) i = path.Length - 1; made.Add(path.Substring(from, i - from + 1)); from = i + 1; }
                                return made.ToArray();
                            }
                        }
                        public string GetLeftPart(UriPartial part) => part switch
                        {
                            UriPartial.Scheme => Known()._scheme + (_slashes ? "://" : ":"),
                            UriPartial.Authority => Known()._slashes && !Disk ? Start : "",
                            UriPartial.Path => Known().Start + (Disk ? "/" : "") + _path,
                            UriPartial.Query => Known().Start + (Disk ? "/" : "") + _path + _query,
                            _ => throw new ArgumentException($"The specified value '{part}' is not a valid UriPartial.", nameof(part)),
                        };
                        public override string ToString() => _absolute ? Shown(Start) + _seen : Telling(_given) ? Shown(_given) : _given;
                        public bool Equals(Uri? other) => other is not null && _absolute == other._absolute && (_absolute ? _scheme == other._scheme && _host == other._host && _port == other._port && (_scheme != "mailto" || _user == other._user) && _path + _query == other._path + other._query : _given == other._given);
                        public override int GetHashCode() => _absolute ? (_scheme + _host + _port + _path + _query).GetHashCode() : _given.GetHashCode();
                        public static bool operator ==(Uri? uri1, Uri? uri2) => uri1 is null ? uri2 is null : uri1.Equals(uri2);
                        public static bool operator !=(Uri? uri1, Uri? uri2) => !(uri1 == uri2);
                        private static string Joined(Uri baseUri, string? relative)
                        {
                            ArgumentNullException.ThrowIfNull(baseUri);
                            if (!baseUri._absolute) throw new ArgumentOutOfRangeException(nameof(baseUri), "Specified argument was out of the range of valid values.");
                            if (!baseUri._slashes) throw new NotSupportedException("A Uri of '" + baseUri._scheme + ":' as the base of another isn't supported in the browser.");
                            var s = Trimmed(relative ?? "");
                            var end = SchemeEnd(s);
                            if (end > 1 && !(s.Substring(0, end).ToLowerInvariant() == baseUri._scheme && !s.Substring(end + 1).StartsWith('/'))) return s;
                            if (end > 1) s = s.Substring(end + 1);
                            var known = DefaultPort(baseUri._scheme) >= 0;
                            if (known) { var stop = s.IndexOfAny(new[] { '?', '#' }); s = stop < 0 ? s.Replace('\\', '/') : s.Substring(0, stop).Replace('\\', '/') + s.Substring(stop); }
                            if (s.StartsWith("//", StringComparison.Ordinal)) return baseUri._scheme + ":" + s;
                            var start = baseUri.Start + (baseUri.Disk ? "/" : "");
                            if (s.Length == 0) return start + baseUri._path + baseUri._query + baseUri._fragment;
                            if (s[0] == '#') return start + baseUri._path + baseUri._query + s;
                            if (s[0] == '?') return start + baseUri._path + s;
                            if (s[0] == '/') return start + (baseUri.Disk ? baseUri._path.Substring(0, 2) : "") + s;
                            var tail = s.IndexOfAny(new[] { '?', '#' }); if (tail < 0) tail = s.Length;
                            return baseUri.Start + Compressed((baseUri.Disk ? "/" : "") + baseUri._path.Substring(0, baseUri._path.LastIndexOf('/') + 1) + s.Substring(0, tail)) + s.Substring(tail);
                        }
                        public Uri MakeRelativeUri(Uri uri)
                        {
                            ArgumentNullException.ThrowIfNull(uri);
                            if (!_absolute) throw new InvalidOperationException("This operation is not supported for a relative URI.");
                            if (!uri._absolute) throw new InvalidOperationException("This operation is not supported for a relative URI.");
                            if (_scheme != uri._scheme || _host != uri._host || _port != uri._port) return uri;
                            string a = _path, b = uri._path; int i = 0, slash = -1;
                            while (i < a.Length && i < b.Length && a[i] == b[i]) { if (a[i] == '/') slash = i; i++; }
                            string made;
                            if (i == 0) made = b;
                            else if (i == a.Length && i == b.Length) made = "";
                            else { made = ""; for (; i < a.Length; i++) if (a[i] == '/') made += "../"; if (made.Length == 0 && b.Length - 1 == slash) made = "./"; else made += b.Substring(slash + 1); }
                            var mark = made.IndexOfAny(new[] { ':', '\\', '/', '?', '#' }); if (mark >= 0 && made[mark] == ':') made = "./" + made;
                            return new Uri(made + uri._query + uri._fragment, UriKind.Relative);
                        }
                        public bool IsBaseOf(Uri uri)
                        {
                            ArgumentNullException.ThrowIfNull(uri);
                            if (!_absolute) return false;
                            if (!uri._absolute) return true;
                            if (_scheme != uri._scheme || _host != uri._host || _port != uri._port) return false;
                            var root = _path.Substring(0, _path.LastIndexOf('/') + 1);
                            return uri._path.StartsWith(root, StringComparison.Ordinal);
                        }
                        public static bool IsHexDigit(char character) => Number(character) || character >= 'a' && character <= 'f' || character >= 'A' && character <= 'F';
                        public static string HexEscape(char character) => character <= '\u00ff' ? Hex(character) : throw new ArgumentOutOfRangeException(nameof(character));
                        public static bool CheckSchemeName(string? schemeName) => !string.IsNullOrEmpty(schemeName) && Letter(schemeName[0]) && schemeName.All(c => Letter(c) || Number(c) || c is '+' or '-' or '.');
                        [JsTemplate("encodeURIComponent({0}.replace(/[\\ud800-\\udbff][\\udc00-\\udfff]|[\\ud800-\\udfff]/g, $c => $c.length > 1 ? $c : \"\\ufffd\")).replace(/[!'()*]/g, $c => \"%\" + $c.charCodeAt(0).toString(16).toUpperCase())")] private static string Encoded(string s) => throw null!;
                        public static string EscapeDataString(string stringToEscape) { ArgumentNullException.ThrowIfNull(stringToEscape); return Encoded(stringToEscape); }
                        [JsTemplate("$unescData({0})")] public static string UnescapeDataString(string stringToUnescape) => throw null!;
                    }
                    public class UriBuilder
                    {
                        private string _scheme = "http", _host = "localhost", _path = "/", _query = "", _fragment = ""; private int _port = -1;
                        public UriBuilder() { }
                        public UriBuilder(string uri)
                        {
                            ArgumentNullException.ThrowIfNull(uri);
                            Take(new Uri(uri, UriKind.RelativeOrAbsolute) is { IsAbsoluteUri: true } whole ? whole : new Uri("http://" + uri));
                        }
                        public UriBuilder(Uri uri) { ArgumentNullException.ThrowIfNull(uri); Take(uri); }
                        public UriBuilder(string? schemeName, string? hostName) { Scheme = schemeName!; Host = hostName!; }
                        public UriBuilder(string? scheme, string? host, int portNumber) : this(scheme, host) { Port = portNumber; }
                        public UriBuilder(string? scheme, string? host, int port, string? pathValue) : this(scheme, host, port) { Path = pathValue!; }
                        private void Take(Uri uri) { _scheme = uri.Scheme; _host = uri.Host; _port = uri.Port; _path = uri.AbsolutePath; _query = uri.Query; _fragment = uri.Fragment; var at = uri.UserInfo.IndexOf(':'); UserName = at < 0 ? uri.UserInfo : uri.UserInfo.Substring(0, at); Password = at < 0 ? "" : uri.UserInfo.Substring(at + 1); }
                        public string Scheme { get => _scheme; set { value ??= ""; var at = value.IndexOf(':'); if (at >= 0) value = value.Substring(0, at); if (value.Length > 0) { if (!System.Uri.CheckSchemeName(value)) throw new ArgumentException("Invalid URI: The URI scheme is not valid.", nameof(value)); value = value.ToLowerInvariant(); } _scheme = value; } }
                        public string Host { get => _host; set { value ??= ""; _host = value.Contains(':') && value[0] != '[' ? "[" + value + "]" : value; } }
                        public int Port { get => _port; set { if (value < -1 || value > 65535) throw new ArgumentOutOfRangeException(nameof(value), value, $"value ('{value}') must be less than or equal to '65535'."); _port = value; } }
                        public string UserName { get; set; } = "";
                        public string Password { get; set; } = "";
                        private static string Told(string user) => user.Replace("@", "%40").Replace("/", "%2F").Replace("?", "%3F").Replace("#", "%23").Replace("\\", "%5C");
                        [JsTemplate("encodeURI({0}).replace(/%25([0-9a-f][0-9a-f])/gi, \"%$1\")")] private static string EncodedPath(string path) => throw null!;
                        private static string Encoded(string path) => EncodedPath(path).Replace("?", "%3F").Replace("#", "%23");
                        public string Path { get => _path; set => _path = string.IsNullOrEmpty(value) ? "/" : Encoded(value.Replace('\\', '/')); }
                        public string Query { get => _query; set => _query = string.IsNullOrEmpty(value) ? "" : value[0] == '?' ? value : "?" + value; }
                        public string Fragment { get => _fragment; set => _fragment = string.IsNullOrEmpty(value) ? "" : value[0] == '#' ? value : "#" + value; }
                        public Uri Uri { get { var made = new Uri(ToString()); Take(made); return made; } }
                        public override string ToString()
                        {
                            if (UserName.Length == 0 && Password.Length != 0) throw new UriFormatException("Invalid URI: The username:password construct is badly formed.");
                            var path = _path.Length > 0 && _path[0] != '/' && _host.Length > 0 ? "/" + _path : _path;
                            return _scheme + (_scheme.Length > 0 ? _scheme == "mailto" || _host.Length == 0 && _scheme is not ("http" or "https" or "ws" or "wss" or "ftp" or "file") ? ":" : "://" : "") + Told(UserName) + (Password.Length > 0 ? ":" + Told(Password) : "") + (UserName.Length > 0 ? "@" : "") + _host + (_port != -1 && _host.Length > 0 ? ":" + _port : "") + path + _query + _fragment;
                        }
                    }
                }
                """),
            // </Uri>
            ["ReadOnlyDictionary"] = (new[] { "System.Collections.ObjectModel.ReadOnlyDictionary<" }, """
                namespace System.Collections.ObjectModel
                {
                    public class ReadOnlyDictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>> where TKey : notnull
                    {
                        private readonly IDictionary<TKey, TValue> _of;
                        public ReadOnlyDictionary(IDictionary<TKey, TValue> dictionary) { ArgumentNullException.ThrowIfNull(dictionary); _of = dictionary; }
                        public int Count => _of.Count;
                        public TValue this[TKey key] => _of[key];
                        public bool ContainsKey(TKey key) => _of.ContainsKey(key);
                        public bool TryGetValue(TKey key, out TValue value) { if (_of.TryGetValue(key, out var found)) { value = found; return true; } value = default!; return false; }
                        public TValue? GetValueOrDefault(TKey key) => TryGetValue(key, out var value) ? value : default;
                        public TValue GetValueOrDefault(TKey key, TValue defaultValue) => TryGetValue(key, out var value) ? value : defaultValue;
                        public KeyCollection Keys => new KeyCollection(_of.Keys);
                        public ValueCollection Values => new ValueCollection(_of.Values);
                        public sealed class KeyCollection : IEnumerable<TKey>
                        {
                            private readonly ICollection<TKey> _keys;
                            internal KeyCollection(ICollection<TKey> keys) { _keys = keys; }
                            public int Count => _keys.Count;
                            public bool Contains(TKey item) => _keys.Contains(item);
                            public IEnumerator<TKey> GetEnumerator() { foreach (var k in _keys) yield return k; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                        public sealed class ValueCollection : IEnumerable<TValue>
                        {
                            private readonly ICollection<TValue> _values;
                            internal ValueCollection(ICollection<TValue> values) { _values = values; }
                            public int Count => _values.Count;
                            public IEnumerator<TValue> GetEnumerator() { foreach (var v in _values) yield return v; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { foreach (var p in _of) yield return p; }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                    }
                }
                """),
            // (Read and written at once: the browser has all the bytes a stream here gives.)
            ["Streams"] = (new[] { "System.IO.", "Blazor.AutoGen.RemoteFile" }, """
                namespace System.IO
                {
                    public abstract class Stream : IDisposable, IAsyncDisposable
                    {
                        public static readonly Stream Null = new NothingStream();
                        public abstract bool CanRead { get; }
                        public abstract bool CanSeek { get; }
                        public abstract bool CanWrite { get; }
                        public abstract long Length { get; }
                        public abstract long Position { get; set; }
                        public abstract int Read(byte[] buffer, int offset, int count);
                        public abstract void Write(byte[] buffer, int offset, int count);
                        public abstract long Seek(long offset, SeekOrigin origin);
                        public abstract void SetLength(long value);
                        public abstract void Flush();
                        protected static void ValidateBufferArguments(byte[] buffer, int offset, int count)
                        {
                            ArgumentNullException.ThrowIfNull(buffer);
                            if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset), "Non-negative number required.");
                            if (count < 0 || count > buffer.Length - offset) throw new ArgumentOutOfRangeException(nameof(count), "Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
                        }
                        public virtual int Read(Span<byte> buffer) { var held = new byte[buffer.Length]; var n = Read(held, 0, held.Length); held.AsSpan(0, n).CopyTo(buffer); return n; }
                        public virtual void Write(ReadOnlySpan<byte> buffer) { var held = buffer.ToArray(); Write(held, 0, held.Length); }
                        public virtual int ReadByte() { var one = new byte[1]; return Read(one, 0, 1) == 0 ? -1 : one[0]; }
                        public virtual void WriteByte(byte value) => Write(new[] { value }, 0, 1);
                        public Task<int> ReadAsync(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, default);
                        public virtual async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); return Read(buffer, offset, count); }
                        public virtual async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); return Read(buffer.Span); }
                        public Task WriteAsync(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count, default);
                        public virtual async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); Write(buffer, offset, count); }
                        public virtual async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); Write(buffer.Span); }
                        public int ReadAtLeast(Span<byte> buffer, int minimumBytes, bool throwOnEndOfStream = true)
                        {
                            ArgumentOutOfRangeException.ThrowIfNegative(minimumBytes);
                            if (buffer.Length < minimumBytes) throw new ArgumentOutOfRangeException(nameof(minimumBytes), "Must not be greater than the length of the buffer.");
                            var total = 0;
                            while (total < minimumBytes)
                            {
                                var n = Read(buffer[total..]);
                                if (n == 0) { if (throwOnEndOfStream) throw new EndOfStreamException("Unable to read beyond the end of the stream."); return total; }
                                total += n;
                            }
                            return total;
                        }
                        public void ReadExactly(Span<byte> buffer) => ReadAtLeast(buffer, buffer.Length);
                        public void ReadExactly(byte[] buffer, int offset, int count) { ValidateBufferArguments(buffer, offset, count); ReadAtLeast(buffer.AsSpan(offset, count), count); }
                        public async ValueTask ReadExactlyAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); ReadAtLeast(buffer.Span, buffer.Length); }
                        public async ValueTask ReadExactlyAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken = default) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); ReadExactly(buffer, offset, count); }
                        protected static void ValidateCopyToArguments(Stream destination, int bufferSize)
                        {
                            ArgumentNullException.ThrowIfNull(destination);
                            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bufferSize);
                            if (!destination.CanWrite) { if (destination.CanRead) throw new NotSupportedException("Stream does not support writing."); throw new ObjectDisposedException(destination.GetType().Name, "Cannot access a closed Stream."); }
                        }
                        public void CopyTo(Stream destination) => CopyTo(destination, 81920);
                        public virtual void CopyTo(Stream destination, int bufferSize)
                        {
                            ValidateCopyToArguments(destination, bufferSize);
                            if (!CanRead) { if (CanWrite) throw new NotSupportedException("Stream does not support reading."); throw new ObjectDisposedException(null, "Cannot access a closed Stream."); }
                            var buffer = new byte[bufferSize];
                            for (int n; (n = Read(buffer, 0, buffer.Length)) != 0;) destination.Write(buffer, 0, n);
                        }
                        public Task CopyToAsync(Stream destination) => CopyToAsync(destination, 81920, default);
                        public Task CopyToAsync(Stream destination, int bufferSize) => CopyToAsync(destination, bufferSize, default);
                        public Task CopyToAsync(Stream destination, CancellationToken cancellationToken) => CopyToAsync(destination, 81920, cancellationToken);
                        public virtual async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); CopyTo(destination, bufferSize); }
                        public Task FlushAsync() => FlushAsync(default);
                        public virtual async Task FlushAsync(CancellationToken cancellationToken) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); Flush(); }
                        public virtual void Close() => Dispose(true);
                        public void Dispose() => Close();
                        protected virtual void Dispose(bool disposing) { }
                        public virtual async ValueTask DisposeAsync() => Dispose();
                    }

                    public class NothingStream : Stream
                    {
                        public override bool CanRead => true;
                        public override bool CanSeek => true;
                        public override bool CanWrite => true;
                        public override long Length => 0;
                        public override long Position { get => 0; set { } }
                        public override int Read(byte[] buffer, int offset, int count) => 0;
                        public override void Write(byte[] buffer, int offset, int count) { }
                        public override long Seek(long offset, SeekOrigin origin) => 0;
                        public override void SetLength(long value) { }
                        public override void Flush() { }
                    }

                    public class MemoryStream : Stream
                    {
                        private byte[] _bytes; private readonly int _origin; private int _position; private int _length; private readonly bool _grows; private readonly bool _writable; private bool _open = true;
                        public MemoryStream() : this(0) { }
                        public MemoryStream(int capacity) { ArgumentOutOfRangeException.ThrowIfNegative(capacity); _bytes = new byte[capacity]; _grows = true; _writable = true; }
                        public MemoryStream(byte[] buffer) : this(buffer, true) { }
                        public MemoryStream(byte[] buffer, bool writable) { ArgumentNullException.ThrowIfNull(buffer); _bytes = buffer; _length = buffer.Length; _writable = writable; }
                        public MemoryStream(byte[] buffer, int index, int count) : this(buffer, index, count, true) { }
                        public MemoryStream(byte[] buffer, int index, int count, bool writable)
                        {
                            ArgumentNullException.ThrowIfNull(buffer);
                            ArgumentOutOfRangeException.ThrowIfNegative(index);
                            ArgumentOutOfRangeException.ThrowIfNegative(count);
                            if (buffer.Length - index < count) throw new ArgumentException("Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
                            _bytes = buffer; _origin = index; _position = index; _length = index + count; _writable = writable;
                        }
                        private void Open() { if (!_open) throw new ObjectDisposedException(null, "Cannot access a closed Stream."); }
                        private void Writable() { if (!CanWrite) throw new NotSupportedException("Stream does not support writing."); }
                        public override bool CanRead => _open;
                        public override bool CanSeek => _open;
                        public override bool CanWrite => _writable && _open;
                        public override long Length { get { Open(); return _length - _origin; } }
                        public override long Position
                        {
                            get { Open(); return _position - _origin; }
                            set { if (value < 0) throw new ArgumentOutOfRangeException(nameof(value), value, "value ('" + value + "') must be a non-negative value."); Open(); if (value > 2147483647 - _origin) throw new ArgumentOutOfRangeException(nameof(value), "Stream length must be non-negative and less than 2^31 - 1 - origin."); _position = _origin + (int)value; }
                        }
                        public virtual int Capacity
                        {
                            get { Open(); return _bytes.Length - _origin; }
                            set
                            {
                                if (value < Length) throw new ArgumentOutOfRangeException(nameof(value), "capacity was less than the current size.");
                                Open();
                                if (!_grows && value != Capacity) throw new NotSupportedException("Memory stream is not expandable.");
                                if (_grows && value != _bytes.Length) Resize(value);
                            }
                        }
                        private void Resize(int size) { var made = new byte[size]; for (var i = 0; i < _length; i++) made[i] = _bytes[i]; _bytes = made; }
                        private void Ensure(int size) { if (size <= _bytes.Length) return; if (!_grows) throw new NotSupportedException("Memory stream is not expandable."); Resize(Math.Max(Math.Max(size, 256), _bytes.Length * 2)); }
                        public override int Read(byte[] buffer, int offset, int count)
                        {
                            ValidateBufferArguments(buffer, offset, count);
                            Open();
                            var n = Math.Min(_length - _position, count);
                            if (n <= 0) return 0;
                            for (var i = 0; i < n; i++) buffer[offset + i] = _bytes[_position + i];
                            _position += n;
                            return n;
                        }
                        public override int ReadByte() { Open(); return _position >= _length ? -1 : _bytes[_position++]; }
                        public override void Write(byte[] buffer, int offset, int count)
                        {
                            ValidateBufferArguments(buffer, offset, count);
                            Open();
                            Writable();
                            var end = _position + count;
                            if (end > _length) { Ensure(end); for (var i = _length; i < _position; i++) _bytes[i] = 0; _length = end; }
                            for (var i = 0; i < count; i++) _bytes[_position + i] = buffer[offset + i];
                            _position = end;
                        }
                        public override long Seek(long offset, SeekOrigin origin)
                        {
                            Open();
                            var from = origin switch { SeekOrigin.Begin => _origin, SeekOrigin.Current => _position, SeekOrigin.End => _length, _ => throw new ArgumentException("Invalid seek origin.") };
                            if (offset > 2147483647 - from) throw new ArgumentOutOfRangeException(nameof(offset), "Stream length must be non-negative and less than 2^31 - 1 - origin.");
                            if (from + offset < _origin) throw new IOException("An attempt was made to move the position before the beginning of the stream.");
                            _position = (int)(from + offset);
                            return _position - _origin;
                        }
                        public override void SetLength(long value)
                        {
                            if (value < 0 || value > 2147483647) throw new ArgumentOutOfRangeException(nameof(value), "Stream length must be non-negative and less than 2^31 - 1 - origin.");
                            Writable();
                            if (value > 2147483647 - _origin) throw new ArgumentOutOfRangeException(nameof(value), "Stream length must be non-negative and less than 2^31 - 1 - origin.");
                            var length = _origin + (int)value;
                            Ensure(length);
                            for (var i = _length; i < length; i++) _bytes[i] = 0;
                            _length = length;
                            if (_position > length) _position = length;
                        }
                        public override void Flush() { }
                        public virtual byte[] ToArray() { var made = new byte[_length - _origin]; for (var i = 0; i < made.Length; i++) made[i] = _bytes[_origin + i]; return made; }
                        public virtual void WriteTo(Stream stream) { ArgumentNullException.ThrowIfNull(stream); Open(); stream.Write(_bytes, _origin, _length - _origin); }
                        protected override void Dispose(bool disposing) => _open = false;
                    }

                    public abstract class TextReader : IDisposable
                    {
                        public virtual int Peek() => -1;
                        public virtual int Read() => -1;
                        public virtual int Read(char[] buffer, int index, int count)
                        {
                            ArgumentNullException.ThrowIfNull(buffer);
                            ArgumentOutOfRangeException.ThrowIfNegative(index);
                            ArgumentOutOfRangeException.ThrowIfNegative(count);
                            if (buffer.Length - index < count) throw new ArgumentException("Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
                            var n = 0;
                            for (int c; n < count && (c = Read()) >= 0; n++) buffer[index + n] = (char)c;
                            return n;
                        }
                        public virtual string ReadToEnd() { var s = new StringBuilder(); for (int c; (c = Read()) >= 0;) s.Append((char)c); return s.ToString(); }
                        public virtual string? ReadLine()
                        {
                            var s = new StringBuilder();
                            for (int c; (c = Read()) >= 0;)
                            {
                                if (c == '\r' && Peek() == '\n') Read();
                                if (c is '\r' or '\n') return s.ToString();
                                s.Append((char)c);
                            }
                            return s.Length > 0 ? s.ToString() : null;
                        }
                        public virtual async Task<string?> ReadLineAsync() => ReadLine();
                        public virtual async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); return ReadLine(); }
                        public virtual async Task<string> ReadToEndAsync() => ReadToEnd();
                        public virtual async Task<string> ReadToEndAsync(CancellationToken cancellationToken) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); return ReadToEnd(); }
                        public virtual void Close() => Dispose(true);
                        public void Dispose() => Dispose(true);
                        protected virtual void Dispose(bool disposing) { }
                    }

                    public class StringReader : TextReader
                    {
                        private string? _s; private int _at;
                        public StringReader(string s) { ArgumentNullException.ThrowIfNull(s); _s = s; }
                        private string Text() => _s ?? throw new ObjectDisposedException(null, "Cannot read from a closed TextReader.");
                        public override int Peek() { var s = Text(); return _at == s.Length ? -1 : s[_at]; }
                        public override int Read() { var s = Text(); return _at == s.Length ? -1 : s[_at++]; }
                        public override string ReadToEnd() { var s = Text(); var rest = s.Substring(_at); _at = s.Length; return rest; }
                        public override string? ReadLine()
                        {
                            var s = Text();
                            if (_at == s.Length) return null;
                            var i = _at;
                            while (i < s.Length && s[i] != '\r' && s[i] != '\n') i++;
                            var line = s.Substring(_at, i - _at);
                            _at = i < s.Length ? i + (s[i] == '\r' && i + 1 < s.Length && s[i + 1] == '\n' ? 2 : 1) : i;
                            return line;
                        }
                        protected override void Dispose(bool disposing) { _s = null; _at = 0; }
                    }

                    // (Its stream is read whole at the first read: one in the browser has all its bytes.)
                    public class StreamReader : TextReader
                    {
                        private readonly Stream _stream; private readonly bool _leaveOpen; private readonly Encoding _encoding; private StringReader? _text; private bool _closed;
                        public StreamReader(Stream stream) : this(stream, Encoding.UTF8, true, -1, false) { }
                        public StreamReader(Stream stream, Encoding? encoding) : this(stream, encoding, true, -1, false) { }
                        public StreamReader(Stream stream, Encoding? encoding = null, bool detectEncodingFromByteOrderMarks = true, int bufferSize = -1, bool leaveOpen = false)
                        {
                            ArgumentNullException.ThrowIfNull(stream);
                            if (!stream.CanRead) throw new ArgumentException("Stream was not readable.");
                            if (bufferSize != -1) ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bufferSize);
                            _stream = stream; _encoding = encoding ?? Encoding.UTF8; _leaveOpen = leaveOpen;
                        }
                        public virtual Stream BaseStream => _stream;
                        private StringReader Text()
                        {
                            if (_closed) throw new ObjectDisposedException("StreamReader", "Cannot read from a closed TextReader.");
                            if (_text != null) return _text;
                            var held = new MemoryStream();
                            _stream.CopyTo(held);
                            var bytes = held.ToArray();
                            if (bytes.Length >= 2 && (bytes[0] == 0xff && bytes[1] == 0xfe || bytes[0] == 0xfe && bytes[1] == 0xff)) throw new NotSupportedException("In the browser a StreamReader reads UTF-8.");
                            return _text = new StringReader(_encoding.GetString(bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? bytes[3..] : bytes));
                        }
                        public bool EndOfStream => Text().Peek() < 0;
                        public override int Peek() => Text().Peek();
                        public override int Read() => Text().Read();
                        public override string ReadToEnd() => Text().ReadToEnd();
                        public override string? ReadLine() => Text().ReadLine();
                        protected override void Dispose(bool disposing) { if (_closed) return; _closed = true; if (!_leaveOpen) _stream.Close(); }
                    }

                    public abstract class TextWriter : IDisposable, IAsyncDisposable
                    {
                        public virtual string NewLine { get; set; } = "\n";
                        public virtual void Write(char value) { }
                        public virtual void Write(string? value) { if (value != null) foreach (var c in value) Write(c); }
                        public virtual void Write(char[]? buffer) { if (buffer != null) Write(new string(buffer)); }
                        public virtual void Write(ReadOnlySpan<char> buffer) => Write(buffer.ToString());
                        public virtual void Write(bool value) => Write(value ? "True" : "False");
                        public virtual void Write(int value) => Write(value.ToString());
                        public virtual void Write(uint value) => Write(value.ToString());
                        public virtual void Write(long value) => Write(value.ToString());
                        public virtual void Write(ulong value) => Write(value.ToString());
                        public virtual void Write(float value) => Write(value.ToString());
                        public virtual void Write(double value) => Write(value.ToString());
                        public virtual void Write(decimal value) => Write(value.ToString());
                        public virtual void Write(StringBuilder? value) { if (value != null) Write(value.ToString()); }
                        public virtual void WriteLine() => Write(NewLine);
                        public virtual void WriteLine(char value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(string? value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(char[]? buffer) { Write(buffer); WriteLine(); }
                        public virtual void WriteLine(ReadOnlySpan<char> buffer) { Write(buffer); WriteLine(); }
                        public virtual void WriteLine(bool value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(int value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(uint value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(long value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(ulong value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(float value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(double value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(decimal value) { Write(value); WriteLine(); }
                        public virtual void WriteLine(StringBuilder? value) { Write(value); WriteLine(); }
                        public virtual async Task WriteAsync(char value) => Write(value);
                        public virtual async Task WriteAsync(string? value) => Write(value);
                        public virtual async Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); Write(buffer.Span); }
                        public virtual async Task WriteLineAsync() => WriteLine();
                        public virtual async Task WriteLineAsync(char value) => WriteLine(value);
                        public virtual async Task WriteLineAsync(string? value) => WriteLine(value);
                        public virtual async Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); WriteLine(buffer.Span); }
                        public virtual void Flush() { }
                        public virtual async Task FlushAsync() => Flush();
                        public virtual async Task FlushAsync(CancellationToken cancellationToken) { if (cancellationToken.IsCancellationRequested) throw new TaskCanceledException(); Flush(); }
                        public virtual void Close() => Dispose(true);
                        public void Dispose() => Dispose(true);
                        protected virtual void Dispose(bool disposing) { }
                        public virtual async ValueTask DisposeAsync() => Dispose();
                    }

                    public class StringWriter : TextWriter
                    {
                        private readonly StringBuilder _text; private bool _open = true;
                        public StringWriter() : this(new StringBuilder()) { }
                        public StringWriter(StringBuilder sb) { ArgumentNullException.ThrowIfNull(sb); _text = sb; }
                        public virtual StringBuilder GetStringBuilder() => _text;
                        private void Open() { if (!_open) throw new ObjectDisposedException(null, "Cannot write to a closed TextWriter."); }
                        public override void Write(char value) { Open(); _text.Append(value); }
                        public override void Write(string? value) { Open(); if (value != null) _text.Append(value); }
                        protected override void Dispose(bool disposing) => _open = false;
                        public override string ToString() => _text.ToString();
                    }

                    public class StreamWriter : TextWriter
                    {
                        private readonly Stream _stream; private readonly bool _leaveOpen; private readonly StringBuilder _text = new(); private bool _closed; private bool _mark;
                        public StreamWriter(Stream stream) : this(stream, null, -1, false) { }
                        public StreamWriter(Stream stream, Encoding encoding) : this(stream, encoding, -1, false) { }
                        public StreamWriter(Stream stream, Encoding? encoding = null, int bufferSize = -1, bool leaveOpen = false)
                        {
                            ArgumentNullException.ThrowIfNull(stream);
                            if (!stream.CanWrite) throw new ArgumentException("Stream was not writable.");
                            if (bufferSize != -1) ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bufferSize);
                            _stream = stream; _leaveOpen = leaveOpen;
                            _mark = encoding != null && (!stream.CanSeek || stream.Position == 0); // (Encoding.UTF8 writes its mark; the default doesn't)
                        }
                        public virtual Stream BaseStream => _stream;
                        public virtual bool AutoFlush { get; set; }
                        private void Open() { if (_closed) throw new ObjectDisposedException("StreamWriter", "Cannot write to a closed TextWriter."); }
                        public override void Write(char value) { Open(); _text.Append(value); if (AutoFlush) Flush(); }
                        public override void Write(string? value) { Open(); if (value != null) _text.Append(value); if (AutoFlush) Flush(); }
                        public override void Flush()
                        {
                            Open();
                            if (_mark && _text.Length > 0) { _mark = false; _stream.Write(new byte[] { 0xef, 0xbb, 0xbf }, 0, 3); }
                            // (Half of a character waits for its other half.)
                            var text = _text.ToString();
                            var half = text.Length > 0 && char.IsHighSurrogate(text[^1]) ? 1 : 0;
                            var bytes = Encoding.UTF8.GetBytes(text[..^half]);
                            _text.Clear();
                            if (half > 0) _text.Append(text[^1]);
                            if (bytes.Length > 0) _stream.Write(bytes, 0, bytes.Length);
                            _stream.Flush();
                        }
                        protected override void Dispose(bool disposing) { if (_closed) return; Flush(); _closed = true; if (!_leaveOpen) _stream.Close(); }
                    }

                    // What a [Remote] method's Stream is here: its bytes, read once from start to end.
                    public sealed class AnswerStream : Stream
                    {
                        private readonly byte[] _bytes; private int _at; private bool _closed;
                        private AnswerStream(byte[] bytes) { _bytes = bytes; }
                        public static Stream? Of(byte[]? bytes) => bytes == null ? null : new AnswerStream(bytes);
                        public static Blazor.AutoGen.RemoteFile? File(byte[]? bytes, string? name, string? type, long? length) => bytes == null ? null : new Blazor.AutoGen.RemoteFile(new AnswerStream(bytes), name, type, length);
                        public static byte[]? Rest(Stream? stream) { if (stream == null) return null; var held = new MemoryStream(); stream.CopyTo(held); return held.ToArray(); }
                        public override bool CanRead => !_closed;
                        public override bool CanSeek => false;
                        public override bool CanWrite => false;
                        public override long Length => throw new NotSupportedException("Specified method is not supported.");
                        public override long Position { get => throw new NotSupportedException("Specified method is not supported."); set => throw new NotSupportedException("Specified method is not supported."); }
                        public override int Read(byte[] buffer, int offset, int count)
                        {
                            ValidateBufferArguments(buffer, offset, count);
                            if (_closed) throw new ObjectDisposedException("ReadOnlyStream", "Cannot access a disposed object.");
                            var n = Math.Min(count, _bytes.Length - _at);
                            for (var i = 0; i < n; i++) buffer[offset + i] = _bytes[_at + i];
                            _at += n;
                            return n;
                        }
                        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream does not support writing.");
                        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("Specified method is not supported.");
                        public override void SetLength(long value) => throw new NotSupportedException("Specified method is not supported.");
                        public override void Flush() { }
                        protected override void Dispose(bool disposing) => _closed = true;
                    }
                }

                namespace Blazor.AutoGen
                {
                    public sealed class RemoteFile : IDisposable, IAsyncDisposable
                    {
                        public RemoteFile(System.IO.Stream content, string? fileName = null, string? contentType = null, long? length = null)
                        {
                            Content = content ?? throw new ArgumentNullException(nameof(content));
                            FileName = fileName;
                            ContentType = contentType;
                            Length = length is null or >= 0 ? length : throw new ArgumentOutOfRangeException(nameof(length), length, "A file's length can't be negative.");
                        }
                        public System.IO.Stream Content { get; }
                        public string? FileName { get; }
                        public string? ContentType { get; }
                        public long? Length { get; }
                        public void Dispose() => Content.Dispose();
                        public System.Threading.Tasks.ValueTask DisposeAsync() => Content.DisposeAsync();
                    }
                }
                """),
            ["JsonConverter"] = (new[] { JsonConverterAsked }, """
                namespace System.Text.Json
                {
                    using System.Globalization;
                    using Blazor.AutoGen.StandIns;

                    // Reads the text of one value. (It's JSON already, without spaces: the browser parsed it.)
                    public struct Utf8JsonReader
                    {
                        private readonly string _s; private int _at, _start, _depth; private JsonTokenType _type; private bool _past;
                        internal Utf8JsonReader(string s) { _s = s; _at = 0; _start = 0; _depth = 0; _type = JsonTokenType.None; _past = false; }
                        public JsonTokenType TokenType => _type;
                        internal int At => _at;
                        internal bool Ended => _at == _s.Length;
                        internal bool Past => _past;
                        public bool Read()
                        {
                            while (_at < _s.Length && (_s[_at] == ',' || _s[_at] == ':')) _at++;
                            if (_at == _s.Length) { _past = true; return false; }
                            _start = _at;
                            var c = _s[_at];
                            if (c == '{' || c == '[') { _at++; _depth++; _type = c == '{' ? JsonTokenType.StartObject : JsonTokenType.StartArray; return true; }
                            if (c == '}' || c == ']') { _at++; _depth--; _type = c == '}' ? JsonTokenType.EndObject : JsonTokenType.EndArray; return true; }
                            if (c == '"')
                            {
                                _at++;
                                while (_s[_at] != '"') _at += _s[_at] == '\\' ? 2 : 1;
                                _at++;
                                _type = _at < _s.Length && _s[_at] == ':' ? JsonTokenType.PropertyName : JsonTokenType.String;
                                return true;
                            }
                            while (_at < _s.Length && _s[_at] != ',' && _s[_at] != '}' && _s[_at] != ']') _at++;
                            _type = c == 't' ? JsonTokenType.True : c == 'f' ? JsonTokenType.False : c == 'n' ? JsonTokenType.Null : JsonTokenType.Number;
                            return true;
                        }
                        public void Skip()
                        {
                            if (_type == JsonTokenType.PropertyName) Read();
                            if (_type != JsonTokenType.StartObject && _type != JsonTokenType.StartArray) return;
                            var depth = _depth - 1;
                            do Read(); while (_depth > depth);
                        }
                        public bool TrySkip() { Skip(); return true; }
                        private static InvalidOperationException Not(JsonTokenType type, string what) => new InvalidOperationException($"Cannot get the value of a token type '{type}' as a {what}.");
                        private static FormatException Bounds(string type) => new FormatException(type is "Double" or "Single" or "Decimal" ? $"Either the JSON value is not in a supported format, or is out of bounds for a {type}." : $"Either the JSON value is not in a supported format, or is out of bounds for {(type[0] is 'I' ? "an" : type is "SByte" ? "an" : type[0] is 'U' ? "a" : "an")} {type}.");
                        private static FormatException Format(string type) => new FormatException($"The JSON value is not in a supported {type} format.");
                        private string Number() => _type == JsonTokenType.Number ? _s.Substring(_start, _at - _start) : throw Not(_type, "number");
                        private string Text() => _type == JsonTokenType.String ? JsonConverting.Unquoted(_s.Substring(_start, _at - _start)) : throw Not(_type, "string");
                        public string? GetString() => _type == JsonTokenType.Null ? null : _type == JsonTokenType.PropertyName ? JsonConverting.Unquoted(_s.Substring(_start, _at - _start)) : Text();
                        public bool GetBoolean() => _type == JsonTokenType.True || (_type == JsonTokenType.False ? false : throw Not(_type, "boolean"));
                        public bool ValueTextEquals(string? text) => _type == JsonTokenType.String || _type == JsonTokenType.PropertyName ? GetString() == (text ?? "") : throw Not(_type, "string");
                        public bool ValueTextEquals(ReadOnlySpan<byte> utf8Text) => ValueTextEquals(Encoding.UTF8.GetString(utf8Text.ToArray()));
                        public bool ValueTextEquals(ReadOnlySpan<char> text) => ValueTextEquals(text.ToString());
                        public bool TryGetInt16(out short value) => short.TryParse(Number(), CultureInfo.InvariantCulture, out value);
                        public short GetInt16() => TryGetInt16(out var value) ? value : throw Bounds("Int16");
                        public bool TryGetInt32(out int value) => int.TryParse(Number(), CultureInfo.InvariantCulture, out value);
                        public int GetInt32() => TryGetInt32(out var value) ? value : throw Bounds("Int32");
                        public bool TryGetInt64(out long value) => long.TryParse(Number(), CultureInfo.InvariantCulture, out value);
                        public long GetInt64() => TryGetInt64(out var value) ? value : throw Bounds("Int64");
                        public bool TryGetUInt16(out ushort value) => ushort.TryParse(Number(), CultureInfo.InvariantCulture, out value);
                        public ushort GetUInt16() => TryGetUInt16(out var value) ? value : throw Bounds("UInt16");
                        public bool TryGetUInt32(out uint value) => uint.TryParse(Number(), CultureInfo.InvariantCulture, out value);
                        public uint GetUInt32() => TryGetUInt32(out var value) ? value : throw Bounds("UInt32");
                        public bool TryGetUInt64(out ulong value) => ulong.TryParse(Number(), CultureInfo.InvariantCulture, out value);
                        public ulong GetUInt64() => TryGetUInt64(out var value) ? value : throw Bounds("UInt64");
                        public bool TryGetByte(out byte value) => byte.TryParse(Number(), CultureInfo.InvariantCulture, out value);
                        public byte GetByte() => TryGetByte(out var value) ? value : throw Bounds("Byte");
                        public bool TryGetSByte(out sbyte value) => sbyte.TryParse(Number(), CultureInfo.InvariantCulture, out value);
                        public sbyte GetSByte() => TryGetSByte(out var value) ? value : throw Bounds("SByte");
                        public bool TryGetDouble(out double value) => double.TryParse(Number(), CultureInfo.InvariantCulture, out value);
                        public double GetDouble() => TryGetDouble(out var value) ? value : throw Bounds("Double");
                        public bool TryGetSingle(out float value) { if (TryGetDouble(out var made)) { value = (float)made; return true; } value = 0; return false; }
                        public float GetSingle() => TryGetSingle(out var value) ? value : throw Bounds("Single");
                        public bool TryGetDecimal(out decimal value) { var text = Number(); try { value = JsonConverting.AsDecimal(text); return true; } catch (Exception) { value = 0; return false; } }
                        public decimal GetDecimal() => TryGetDecimal(out var value) ? value : throw Bounds("Decimal");
                        public bool TryGetDateTime(out DateTime value) { var text = Text(); try { value = JsonConverting.AsDate(text); return true; } catch (Exception) { value = default; return false; } }
                        public DateTime GetDateTime() => TryGetDateTime(out var value) ? value : throw Format("DateTime");
                        public bool TryGetDateTimeOffset(out DateTimeOffset value) { var text = Text(); try { value = JsonConverting.AsOffset(text); return true; } catch (Exception) { value = default; return false; } }
                        public DateTimeOffset GetDateTimeOffset() => TryGetDateTimeOffset(out var value) ? value : throw Format("DateTimeOffset");
                        public bool TryGetGuid(out Guid value) { var text = Text(); if (text.Length == 36 && text[8] == '-' && text[0] != ' ' && text[35] != ' ' && Guid.TryParse(text, out value)) return true; value = default; return false; }
                        public Guid GetGuid() => TryGetGuid(out var value) ? value : throw Format("Guid");
                        public bool TryGetBytesFromBase64(out byte[]? value) { var text = Text(); try { value = Convert.FromBase64String(text); return true; } catch (FormatException) { value = null; return false; } }
                        public byte[] GetBytesFromBase64() => TryGetBytesFromBase64(out var value) ? value! : throw new FormatException("Cannot decode JSON text that is not encoded as valid Base64 to bytes.");
                    }

                    // Writes the text of one value, which the browser then has as JSON.
                    public sealed class Utf8JsonWriter : IDisposable
                    {
                        private string _s = ""; private bool _more; private int _depth;
                        internal Utf8JsonWriter() { }
                        internal string Written => _s;
                        internal int Depth => _depth;
                        private void Value(string text) { _s += _more ? "," + text : text; _more = true; }
                        private void Start(string open) { _s += _more ? "," + open : open; _more = false; _depth++; }
                        private void End(string close) { _s += close; _more = true; _depth--; }
                        public void WriteStartObject() => Start("{");
                        public void WriteStartObject(string propertyName) { WritePropertyName(propertyName); Start("{"); }
                        public void WriteStartObject(ReadOnlySpan<byte> utf8PropertyName) => WriteStartObject(Encoding.UTF8.GetString(utf8PropertyName.ToArray()));
                        public void WriteEndObject() => End("}");
                        public void WriteStartArray() => Start("[");
                        public void WriteStartArray(string propertyName) { WritePropertyName(propertyName); Start("["); }
                        public void WriteStartArray(ReadOnlySpan<byte> utf8PropertyName) => WriteStartArray(Encoding.UTF8.GetString(utf8PropertyName.ToArray()));
                        public void WriteEndArray() => End("]");
                        public void WritePropertyName(string propertyName) { ArgumentNullException.ThrowIfNull(propertyName); Value(JsonConverting.Quoted(propertyName) + ":"); _more = false; }
                        public void WritePropertyName(ReadOnlySpan<byte> utf8PropertyName) => WritePropertyName(Encoding.UTF8.GetString(utf8PropertyName.ToArray()));
                        public void WriteNullValue() => Value("null");
                        public void WriteNull(string propertyName) { WritePropertyName(propertyName); WriteNullValue(); }
                        public void WriteNull(ReadOnlySpan<byte> utf8PropertyName) => WriteNull(Encoding.UTF8.GetString(utf8PropertyName.ToArray()));
                        public void WriteBooleanValue(bool value) => Value(value ? "true" : "false");
                        public void WriteBoolean(string propertyName, bool value) { WritePropertyName(propertyName); WriteBooleanValue(value); }
                        public void WriteBoolean(ReadOnlySpan<byte> utf8PropertyName, bool value) => WriteBoolean(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteBase64StringValue(ReadOnlySpan<byte> bytes) => Value(JsonConverting.Plus(Convert.ToBase64String(bytes.ToArray())));
                        public void WriteBase64String(string propertyName, ReadOnlySpan<byte> bytes) { WritePropertyName(propertyName); WriteBase64StringValue(bytes); }
                        public void WriteBase64String(ReadOnlySpan<byte> utf8PropertyName, ReadOnlySpan<byte> bytes) => WriteBase64String(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), bytes);
                        public void WriteNumberValue(int value) => Value(value.ToString(CultureInfo.InvariantCulture));
                        public void WriteNumberValue(long value) => Value(value.ToString(CultureInfo.InvariantCulture));
                        public void WriteNumberValue(uint value) => Value(value.ToString(CultureInfo.InvariantCulture));
                        public void WriteNumberValue(ulong value) => Value(value.ToString(CultureInfo.InvariantCulture));
                        public void WriteNumberValue(decimal value) => Value(value.ToString(CultureInfo.InvariantCulture));
                        public void WriteNumberValue(double value) { if (!double.IsFinite(value)) throw new ArgumentException(".NET number values such as positive and negative infinity cannot be written as valid JSON. To make it work when using 'JsonSerializer', consider specifying 'JsonNumberHandling.AllowNamedFloatingPointLiterals' (see https://learn.microsoft.com/dotnet/api/system.text.json.serialization.jsonnumberhandling)."); Value(value.ToString(CultureInfo.InvariantCulture)); }
                        public void WriteNumberValue(float value) { if (!double.IsFinite(value)) throw new ArgumentException(".NET number values such as positive and negative infinity cannot be written as valid JSON. To make it work when using 'JsonSerializer', consider specifying 'JsonNumberHandling.AllowNamedFloatingPointLiterals' (see https://learn.microsoft.com/dotnet/api/system.text.json.serialization.jsonnumberhandling)."); Value(value.ToString(CultureInfo.InvariantCulture)); }
                        public void WriteNumber(string propertyName, int value) { WritePropertyName(propertyName); WriteNumberValue(value); }
                        public void WriteNumber(ReadOnlySpan<byte> utf8PropertyName, int value) => WriteNumber(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteNumber(string propertyName, long value) { WritePropertyName(propertyName); WriteNumberValue(value); }
                        public void WriteNumber(ReadOnlySpan<byte> utf8PropertyName, long value) => WriteNumber(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteNumber(string propertyName, uint value) { WritePropertyName(propertyName); WriteNumberValue(value); }
                        public void WriteNumber(ReadOnlySpan<byte> utf8PropertyName, uint value) => WriteNumber(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteNumber(string propertyName, ulong value) { WritePropertyName(propertyName); WriteNumberValue(value); }
                        public void WriteNumber(ReadOnlySpan<byte> utf8PropertyName, ulong value) => WriteNumber(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteNumber(string propertyName, decimal value) { WritePropertyName(propertyName); WriteNumberValue(value); }
                        public void WriteNumber(ReadOnlySpan<byte> utf8PropertyName, decimal value) => WriteNumber(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteNumber(string propertyName, double value) { WritePropertyName(propertyName); WriteNumberValue(value); }
                        public void WriteNumber(ReadOnlySpan<byte> utf8PropertyName, double value) => WriteNumber(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteNumber(string propertyName, float value) { WritePropertyName(propertyName); WriteNumberValue(value); }
                        public void WriteNumber(ReadOnlySpan<byte> utf8PropertyName, float value) => WriteNumber(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteStringValue(string? value) { Value(value == null ? "null" : JsonConverting.Quoted(value)); }
                        public void WriteString(string propertyName, string? value) { WritePropertyName(propertyName); WriteStringValue(value); }
                        public void WriteString(ReadOnlySpan<byte> utf8PropertyName, string? value) => WriteString(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteStringValue(ReadOnlySpan<char> value) { Value(JsonConverting.Quoted(value.ToString())); }
                        public void WriteString(string propertyName, ReadOnlySpan<char> value) { WritePropertyName(propertyName); WriteStringValue(value); }
                        public void WriteString(ReadOnlySpan<byte> utf8PropertyName, ReadOnlySpan<char> value) => WriteString(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteStringValue(ReadOnlySpan<byte> utf8Value) => WriteStringValue(Encoding.UTF8.GetString(utf8Value.ToArray()));
                        public void WriteStringValue(DateTime value) { Value(JsonConverting.Quoted(value.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFFK", CultureInfo.InvariantCulture))); }
                        public void WriteString(string propertyName, DateTime value) { WritePropertyName(propertyName); WriteStringValue(value); }
                        public void WriteString(ReadOnlySpan<byte> utf8PropertyName, DateTime value) => WriteString(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteStringValue(DateTimeOffset value) { Value(JsonConverting.Plus(value.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFFK", CultureInfo.InvariantCulture))); }
                        public void WriteString(string propertyName, DateTimeOffset value) { WritePropertyName(propertyName); WriteStringValue(value); }
                        public void WriteString(ReadOnlySpan<byte> utf8PropertyName, DateTimeOffset value) => WriteString(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void WriteStringValue(Guid value) { Value(JsonConverting.Quoted(value.ToString())); }
                        public void WriteString(string propertyName, Guid value) { WritePropertyName(propertyName); WriteStringValue(value); }
                        public void WriteString(ReadOnlySpan<byte> utf8PropertyName, Guid value) => WriteString(Encoding.UTF8.GetString(utf8PropertyName.ToArray()), value);
                        public void Flush() { }
                        public void Dispose() { }
                    }
                }
                namespace System.Text.Json.Serialization
                {
                    public abstract class JsonConverter<T>
                    {
                        public virtual bool HandleNull => false;
                        public abstract T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options);
                        public abstract void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options);
                    }
                }
                namespace Blazor.AutoGen.StandIns
                {
                    using System.Text.Json;
                    using System.Text.Json.Serialization;

                    public static class JsonConverting
                    {
                        [JsTemplate("$jvDt({0}, \"\", \"\", \"\")")] internal static DateTime AsDate(string text) => throw null!;
                        [JsTemplate("$jvDo({0}, \"\", \"\", \"\")")] internal static DateTimeOffset AsOffset(string text) => throw null!;
                        [JsTemplate("$jvDec({0}, \"\", \"\", \"\")")] internal static decimal AsDecimal(string text) => throw null!;
                        [JsTemplate("JSON.stringify($jsonPlus({0}))")] internal static string Plus(string text) => throw null!; // (one .NET leaves as it is, where JSON as text writes \\u002B)
                        [JsTemplate("JSON.stringify($wstr({0}))")] internal static string Quoted(string text) => throw null!;
                        [JsTemplate("JSON.parse({0})")] internal static string Unquoted(string text) => throw null!;
                        // (type: what .NET's messages name, the property's; name: the converter's.)
                        public static T? Read<TConverter, T>(TConverter converter, string text, string path, string type, string name) where TConverter : JsonConverter<T>
                        {
                            if (text == "null" && default(T) == null && !converter.HandleNull) return default;
                            var reader = new Utf8JsonReader(text);
                            reader.Read();
                            var (first, at) = (reader.TokenType, reader.At);
                            T? made;
                            try { made = converter.Read(ref reader, null!, null!); }
                            catch (JsonException e) when (e.Message == "Exception of type 'System.Text.Json.JsonException' was thrown.") { throw new JsonException($"The JSON value could not be converted to {type}. Path: {path}."); }
                            catch (Exception e) when (e is InvalidOperationException && e.Message.StartsWith("Cannot get the value of a token type '", StringComparison.Ordinal)
                                || e is FormatException && (e.Message.StartsWith("Either the JSON value is not in a supported format, or", StringComparison.Ordinal) || e.Message.StartsWith("The JSON value is not in a supported ", StringComparison.Ordinal) || e.Message.StartsWith("Cannot decode JSON text", StringComparison.Ordinal)))
                            { throw new JsonException($"The JSON value could not be converted to {type}. Path: {path}.", e); }
                            if ((first == JsonTokenType.StartObject || first == JsonTokenType.StartArray ? !reader.Ended : reader.At != at) || reader.Past) throw new JsonException($"The converter '{name}' read too much or not enough. Path: {path}.");
                            return made;
                        }
                        public static string Write<TConverter, T>(TConverter converter, T value, string name) where TConverter : JsonConverter<T>
                        {
                            if (value == null && !converter.HandleNull) return "null";
                            var writer = new Utf8JsonWriter();
                            converter.Write(writer, value, null!);
                            if (writer.Depth != 0) throw new JsonException($"The converter '{name}' wrote too much or not enough.");
                            return writer.Written;
                        }
                    }
                }
                """),
        };
    }
}
