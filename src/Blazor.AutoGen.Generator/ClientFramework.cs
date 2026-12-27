using System;
using System.Collections.Generic;
using System.Linq;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// Framework types a [ClientOnly] method can use whose .NET code is written here again, in C#: translated like the app's own
    /// types, in a compilation that has them (see ClientSources). Each does what .NET's does, in the same order, with its messages;
    /// a member that isn't here is refused, as C# doesn't find it.
    /// </summary>
    internal static class ClientFramework
    {
        /// <summary>The path of these types' code. (No project has this name.)</summary>
        internal const string Project = "*framework";

        private const string Usings = "using System;\nusing System.Collections;\nusing System.Collections.Generic;\nusing System.Linq;\nusing System.Collections.Immutable;\nusing System.Text;\nusing System.Threading;\nusing System.Threading.Tasks;\nusing Blazor.AutoGen.Browser;\n";

        /// <summary>The types named in these texts, a build's messages: what the code needs of this.</summary>
        public static IEnumerable<string> Named(IEnumerable<string> texts)
        {
            var all = string.Join("\n", texts);
            return Types.Concat(ClientTypes.Types).Concat(ClientNumbers.Types).Concat(ClientMore.Types).Concat(ClientMembers.Types).Where(t => t.Value.Asked.Any(name => all.Contains(name))).Select(t => t.Key);
        }

        // (The usings inside each namespace: a class of the app's named Task or Math, or a global using of one, isn't .NET's.)
        public static string Code(string type) => "#nullable enable\n" + Usings + System.Text.RegularExpressions.Regex.Replace(
            Types.TryGetValue(type, out var whole) || ClientTypes.Types.TryGetValue(type, out whole) || ClientNumbers.Types.TryGetValue(type, out whole) || ClientMore.Types.TryGetValue(type, out whole) ? whole.Code
                : "namespace " + ClientMembers.Namespace + "\n{\n" + ClientMembers.Types[type].Code + "\n}\n",
            @"^([ \t]*namespace [\w.]+\s*\{)", m => m.Value + "\n" + Usings, System.Text.RegularExpressions.RegexOptions.Multiline);

        private static readonly Dictionary<string, (string[] Asked, string Code)> Types = new(StringComparer.Ordinal)
        {
            ["PriorityQueue"] = (new[] { "System.Collections.Generic.PriorityQueue<" }, """
                namespace System.Collections.Generic
                {
                    public class PriorityQueue<TElement, TPriority>
                    {
                        private readonly List<(TElement Element, TPriority Priority)> _nodes = new();
                        private readonly IComparer<TPriority> _comparer;
                        public PriorityQueue() { _comparer = Comparer<TPriority>.Default; }
                        public PriorityQueue(int initialCapacity) { ArgumentOutOfRangeException.ThrowIfNegative(initialCapacity); _comparer = Comparer<TPriority>.Default; }
                        public PriorityQueue(IComparer<TPriority>? comparer) { _comparer = comparer ?? Comparer<TPriority>.Default; }
                        public PriorityQueue(IEnumerable<(TElement Element, TPriority Priority)> items) { ArgumentNullException.ThrowIfNull(items); _comparer = Comparer<TPriority>.Default; EnqueueRange(items); }
                        public int Count => _nodes.Count;
                        public IComparer<TPriority> Comparer => _comparer;
                        public void Enqueue(TElement element, TPriority priority) { _nodes.Add((element, priority)); Up((element, priority), _nodes.Count - 1); }
                        public TElement Peek() { if (_nodes.Count == 0) throw new InvalidOperationException("Queue empty."); return _nodes[0].Element; }
                        public TElement Dequeue() { if (_nodes.Count == 0) throw new InvalidOperationException("Queue empty."); var element = _nodes[0].Element; Root(); return element; }
                        public TElement DequeueEnqueue(TElement element, TPriority priority)
                        {
                            if (_nodes.Count == 0) throw new InvalidOperationException("Queue empty.");
                            var root = _nodes[0];
                            if (_comparer.Compare(priority, root.Priority) > 0) Down((element, priority), 0); else _nodes[0] = (element, priority);
                            return root.Element;
                        }
                        public TElement EnqueueDequeue(TElement element, TPriority priority)
                        {
                            if (_nodes.Count != 0)
                            {
                                var root = _nodes[0];
                                if (_comparer.Compare(priority, root.Priority) > 0) { Down((element, priority), 0); return root.Element; }
                            }
                            return element;
                        }
                        public bool TryDequeue(out TElement element, out TPriority priority)
                        {
                            if (_nodes.Count != 0) { var root = _nodes[0]; element = root.Element; priority = root.Priority; Root(); return true; }
                            element = default!; priority = default!; return false;
                        }
                        public bool TryPeek(out TElement element, out TPriority priority)
                        {
                            if (_nodes.Count != 0) { var root = _nodes[0]; element = root.Element; priority = root.Priority; return true; }
                            element = default!; priority = default!; return false;
                        }
                        public bool Remove(TElement element, out TElement removedElement, out TPriority priority, IEqualityComparer<TElement>? equalityComparer = null)
                        {
                            equalityComparer ??= EqualityComparer<TElement>.Default;
                            var at = -1;
                            for (var i = 0; at < 0 && i < _nodes.Count; i++) if (equalityComparer.Equals(element, _nodes[i].Element)) at = i;
                            if (at < 0) { removedElement = default!; priority = default!; return false; }
                            removedElement = _nodes[at].Element; priority = _nodes[at].Priority;
                            var last = _nodes[_nodes.Count - 1];
                            _nodes.RemoveAt(_nodes.Count - 1);
                            if (at < _nodes.Count) if (_comparer.Compare(last.Priority, priority) < 0) Up(last, at); else Down(last, at);
                            return true;
                        }
                        public UnorderedItemsCollection UnorderedItems => new UnorderedItemsCollection(_nodes);
                        public sealed class UnorderedItemsCollection : IEnumerable<(TElement Element, TPriority Priority)>
                        {
                            private readonly List<(TElement Element, TPriority Priority)> _of;
                            internal UnorderedItemsCollection(List<(TElement Element, TPriority Priority)> of) { _of = of; }
                            public int Count => _of.Count;
                            public IEnumerator<(TElement Element, TPriority Priority)> GetEnumerator()
                            {
                                using var of = _of.GetEnumerator();
                                while (true)
                                {
                                    try { if (!of.MoveNext()) yield break; } catch (InvalidOperationException) { throw new InvalidOperationException("Collection was modified after the enumerator was instantiated."); }
                                    yield return of.Current;
                                }
                            }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                        public void EnqueueRange(IEnumerable<(TElement Element, TPriority Priority)> items)
                        {
                            ArgumentNullException.ThrowIfNull(items);
                            if (_nodes.Count > 0) { foreach (var item in items) Enqueue(item.Element, item.Priority); return; }
                            foreach (var item in items) _nodes.Add((item.Element, item.Priority));
                            if (_nodes.Count > 1) for (var i = (_nodes.Count - 2) >> 2; i >= 0; i--) Down(_nodes[i], i);
                        }
                        public void EnqueueRange(IEnumerable<TElement> elements, TPriority priority)
                        {
                            ArgumentNullException.ThrowIfNull(elements);
                            foreach (var element in elements) Enqueue(element, priority);
                        }
                        public void Clear() { _nodes.Clear(); }
                        public void TrimExcess() { }
                        private void Root()
                        {
                            var last = _nodes[_nodes.Count - 1];
                            _nodes.RemoveAt(_nodes.Count - 1);
                            if (_nodes.Count > 0) Down(last, 0);
                        }
                        private void Up((TElement Element, TPriority Priority) node, int at)
                        {
                            while (at > 0)
                            {
                                var above = (at - 1) >> 2;
                                var parent = _nodes[above];
                                if (_comparer.Compare(node.Priority, parent.Priority) >= 0) break;
                                _nodes[at] = parent;
                                at = above;
                            }
                            _nodes[at] = node;
                        }
                        private void Down((TElement Element, TPriority Priority) node, int at)
                        {
                            int i;
                            while ((i = (at << 2) + 1) < _nodes.Count)
                            {
                                var least = _nodes[i];
                                var where = i;
                                var end = Math.Min(i + 4, _nodes.Count);
                                while (++i < end)
                                {
                                    var next = _nodes[i];
                                    if (_comparer.Compare(next.Priority, least.Priority) < 0) { least = next; where = i; }
                                }
                                if (_comparer.Compare(node.Priority, least.Priority) <= 0) break;
                                _nodes[at] = least;
                                at = where;
                            }
                            _nodes[at] = node;
                        }
                    }
                }
                """),
            ["SortedDictionary"] = (new[] { "System.Collections.Generic.SortedDictionary<" }, """
                namespace System.Collections.Generic
                {
                    public class SortedDictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>> where TKey : notnull
                    {
                        private readonly List<TKey> _keys = new();
                        private readonly List<TValue> _values = new();
                        private readonly IComparer<TKey> _comparer;
                        private int _version;
                        public SortedDictionary() { _comparer = Comparer<TKey>.Default; }
                        public SortedDictionary(IComparer<TKey>? comparer) { _comparer = comparer ?? Comparer<TKey>.Default; }
                        public SortedDictionary(IDictionary<TKey, TValue> dictionary) { ArgumentNullException.ThrowIfNull(dictionary); _comparer = Comparer<TKey>.Default; foreach (var p in dictionary) Add(p.Key, p.Value); }
                        public SortedDictionary(IDictionary<TKey, TValue> dictionary, IComparer<TKey>? comparer) { ArgumentNullException.ThrowIfNull(dictionary); _comparer = comparer ?? Comparer<TKey>.Default; foreach (var p in dictionary) Add(p.Key, p.Value); }
                        public int Count => _keys.Count;
                        public IComparer<TKey> Comparer => _comparer;
                        private int Find(TKey key)
                        {
                            ArgumentNullException.ThrowIfNull(key);
                            int low = 0, high = _keys.Count - 1;
                            while (low <= high)
                            {
                                var i = low + ((high - low) >> 1);
                                var order = _comparer.Compare(_keys[i], key);
                                if (order == 0) return i;
                                if (order < 0) low = i + 1; else high = i - 1;
                            }
                            return ~low;
                        }
                        public TValue this[TKey key]
                        {
                            get { var i = Find(key); if (i < 0) throw new KeyNotFoundException($"The given key '{key}' was not present in the dictionary."); return _values[i]; }
                            set { var i = Find(key); if (i < 0) { _keys.Insert(~i, key); _values.Insert(~i, value); } else _values[i] = value; _version++; }
                        }
                        public void Add(TKey key, TValue value)
                        {
                            var i = Find(key);
                            if (i >= 0) throw new ArgumentException($"An item with the same key has already been added. Key: {new KeyValuePair<TKey, TValue>(key, value)}");
                            _keys.Insert(~i, key); _values.Insert(~i, value); _version++;
                        }
                        public bool ContainsKey(TKey key) => Find(key) >= 0;
                        public bool ContainsValue(TValue value) => _values.Contains(value);
                        public bool TryGetValue(TKey key, out TValue value) { var i = Find(key); value = i < 0 ? default! : _values[i]; return i >= 0; }
                        public TValue? GetValueOrDefault(TKey key) => TryGetValue(key, out var value) ? value : default;
                        public TValue GetValueOrDefault(TKey key, TValue defaultValue) => TryGetValue(key, out var value) ? value : defaultValue;
                        public bool TryAdd(TKey key, TValue value) { if (ContainsKey(key)) return false; Add(key, value); return true; }
                        public bool Remove(TKey key) { var i = Find(key); if (i < 0) return false; _keys.RemoveAt(i); _values.RemoveAt(i); _version++; return true; }
                        public void Clear() { _keys.Clear(); _values.Clear(); _version++; }
                        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
                        {
                            var version = _version;
                            for (var i = 0; ; i++)
                            {
                                if (version != _version) throw new InvalidOperationException("Collection was modified after the enumerator was instantiated.");
                                if (i >= _keys.Count) yield break;
                                yield return new KeyValuePair<TKey, TValue>(_keys[i], _values[i]);
                            }
                        }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        public KeyCollection Keys => new KeyCollection(this);
                        public ValueCollection Values => new ValueCollection(this);
                        public sealed class KeyCollection : IEnumerable<TKey>
                        {
                            private readonly SortedDictionary<TKey, TValue> _of;
                            public KeyCollection(SortedDictionary<TKey, TValue> dictionary) { ArgumentNullException.ThrowIfNull(dictionary); _of = dictionary; }
                            public int Count => _of.Count;
                            public bool Contains(TKey item) => _of.ContainsKey(item);
                            public IEnumerator<TKey> GetEnumerator() { foreach (var p in _of) yield return p.Key; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                        public sealed class ValueCollection : IEnumerable<TValue>
                        {
                            private readonly SortedDictionary<TKey, TValue> _of;
                            public ValueCollection(SortedDictionary<TKey, TValue> dictionary) { ArgumentNullException.ThrowIfNull(dictionary); _of = dictionary; }
                            public int Count => _of.Count;
                            public IEnumerator<TValue> GetEnumerator() { foreach (var p in _of) yield return p.Value; }
                            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        }
                    }
                }
                """),
            ["SortedList"] = (new[] { "System.Collections.Generic.SortedList<" }, """
                namespace System.Collections.Generic
                {
                    public class SortedList<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>> where TKey : notnull
                    {
                        private readonly List<TKey> _keys = new();
                        private readonly List<TValue> _values = new();
                        private readonly IComparer<TKey> _comparer;
                        private int _version;
                        public SortedList() { _comparer = Comparer<TKey>.Default; }
                        public SortedList(IDictionary<TKey, TValue> dictionary) { ArgumentNullException.ThrowIfNull(dictionary); _comparer = Comparer<TKey>.Default; foreach (var pair in dictionary) Add(pair.Key, pair.Value); }
                        public SortedList(IDictionary<TKey, TValue> dictionary, IComparer<TKey>? comparer) { ArgumentNullException.ThrowIfNull(dictionary); _comparer = comparer ?? Comparer<TKey>.Default; foreach (var pair in dictionary) Add(pair.Key, pair.Value); }
                        public SortedList(int capacity) { if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity), capacity, $"capacity ('{capacity}') must be a non-negative value."); _comparer = Comparer<TKey>.Default; }
                        public SortedList(IComparer<TKey>? comparer) { _comparer = comparer ?? Comparer<TKey>.Default; }
                        public int Count => _keys.Count;
                        public IComparer<TKey> Comparer => _comparer;
                        public IReadOnlyList<TKey> Keys => _keys;
                        public IReadOnlyList<TValue> Values => _values;
                        public int IndexOfKey(TKey key)
                        {
                            ArgumentNullException.ThrowIfNull(key);
                            var i = Find(key);
                            return i < 0 ? -1 : i;
                        }
                        private int Find(TKey key)
                        {
                            int low = 0, high = _keys.Count - 1;
                            while (low <= high)
                            {
                                var i = low + ((high - low) >> 1);
                                var order = _comparer.Compare(_keys[i], key);
                                if (order == 0) return i;
                                if (order < 0) low = i + 1; else high = i - 1;
                            }
                            return ~low;
                        }
                        public int IndexOfValue(TValue value) => _values.IndexOf(value);
                        public TValue this[TKey key]
                        {
                            get { var i = IndexOfKey(key); if (i < 0) throw new KeyNotFoundException($"The given key '{key}' was not present in the dictionary."); return _values[i]; }
                            set { ArgumentNullException.ThrowIfNull(key); var i = Find(key); if (i < 0) { _keys.Insert(~i, key); _values.Insert(~i, value); } else _values[i] = value; _version++; }
                        }
                        public void Add(TKey key, TValue value)
                        {
                            ArgumentNullException.ThrowIfNull(key);
                            var i = Find(key);
                            if (i >= 0) throw new ArgumentException($"An item with the same key has already been added. Key: {key}", nameof(key));
                            _keys.Insert(~i, key); _values.Insert(~i, value); _version++;
                        }
                        public bool ContainsKey(TKey key) => IndexOfKey(key) >= 0;
                        public bool ContainsValue(TValue value) => IndexOfValue(value) >= 0;
                        public bool TryGetValue(TKey key, out TValue value) { var i = IndexOfKey(key); value = i < 0 ? default! : _values[i]; return i >= 0; }
                        public TValue? GetValueOrDefault(TKey key) => TryGetValue(key, out var value) ? value : default;
                        public TValue GetValueOrDefault(TKey key, TValue defaultValue) => TryGetValue(key, out var value) ? value : defaultValue;
                        public bool TryAdd(TKey key, TValue value) { if (ContainsKey(key)) return false; Add(key, value); return true; }
                        public bool Remove(TKey key) { var i = IndexOfKey(key); if (i < 0) return false; RemoveAt(i); return true; }
                        public void RemoveAt(int index) { Check(index); _keys.RemoveAt(index); _values.RemoveAt(index); _version++; }
                        private void Check(int index) { if (index < 0 || index >= _keys.Count) throw new ArgumentOutOfRangeException(nameof(index), index, "Index was out of range. Must be non-negative and less than the size of the collection."); }
                        public TKey GetKeyAtIndex(int index) { Check(index); return _keys[index]; }
                        public TValue GetValueAtIndex(int index) { Check(index); return _values[index]; }
                        public void SetValueAtIndex(int index, TValue value) { Check(index); _values[index] = value; _version++; }
                        public void Clear() { _keys.Clear(); _values.Clear(); _version++; }
                        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
                        {
                            var version = _version;
                            for (var i = 0; ; i++)
                            {
                                if (version != _version) throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");
                                if (i >= _keys.Count) yield break;
                                yield return new KeyValuePair<TKey, TValue>(_keys[i], _values[i]);
                            }
                        }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                    }
                }
                """),
            ["SortedSet"] = (new[] { "System.Collections.Generic.SortedSet<" }, """
                namespace System.Collections.Generic
                {
                    public class SortedSet<T> : IEnumerable<T>
                    {
                        private readonly List<T> _items = new();
                        private readonly IComparer<T> _comparer;
                        private int _version;
                        public SortedSet() { _comparer = Comparer<T>.Default; }
                        public SortedSet(IComparer<T>? comparer) { _comparer = comparer ?? Comparer<T>.Default; }
                        public SortedSet(IEnumerable<T> collection) { ArgumentNullException.ThrowIfNull(collection); _comparer = Comparer<T>.Default; foreach (var x in collection) Add(x); }
                        public SortedSet(IEnumerable<T> collection, IComparer<T>? comparer) { ArgumentNullException.ThrowIfNull(collection); _comparer = comparer ?? Comparer<T>.Default; foreach (var x in collection) Add(x); }
                        public int Count => _items.Count;
                        public IComparer<T> Comparer => _comparer;
                        public T? Min => _items.Count == 0 ? default : _items[0];
                        public T? Max => _items.Count == 0 ? default : _items[_items.Count - 1];
                        private int Find(T item)
                        {
                            int low = 0, high = _items.Count - 1;
                            while (low <= high)
                            {
                                var i = low + ((high - low) >> 1);
                                var order = _comparer.Compare(_items[i], item);
                                if (order == 0) return i;
                                if (order < 0) low = i + 1; else high = i - 1;
                            }
                            return ~low;
                        }
                        public bool Add(T item) { var i = Find(item); if (i >= 0) return false; _items.Insert(~i, item); _version++; return true; }
                        public bool Remove(T item) { var i = Find(item); if (i < 0) return false; _items.RemoveAt(i); _version++; return true; }
                        public bool Contains(T item) => Find(item) >= 0;
                        public bool TryGetValue(T equalValue, out T actualValue) { var i = Find(equalValue); actualValue = i < 0 ? default! : _items[i]; return i >= 0; }
                        public void Clear() { _items.Clear(); _version++; }
                        private SortedSet<T> Of(IEnumerable<T> other) { ArgumentNullException.ThrowIfNull(other); return new SortedSet<T>(other, _comparer); }
                        public void UnionWith(IEnumerable<T> other) { foreach (var x in Of(other)) Add(x); }
                        public void ExceptWith(IEnumerable<T> other) { foreach (var x in Of(other)) Remove(x); }
                        public void IntersectWith(IEnumerable<T> other) { var with = Of(other); for (var i = _items.Count - 1; i >= 0; i--) if (!with.Contains(_items[i])) { _items.RemoveAt(i); _version++; } }
                        public void SymmetricExceptWith(IEnumerable<T> other) { foreach (var x in Of(other)) if (!Remove(x)) Add(x); }
                        public bool IsSubsetOf(IEnumerable<T> other) { var with = Of(other); foreach (var x in _items) if (!with.Contains(x)) return false; return true; }
                        public bool IsSupersetOf(IEnumerable<T> other) { foreach (var x in Of(other)) if (!Contains(x)) return false; return true; }
                        public bool IsProperSubsetOf(IEnumerable<T> other) { var with = Of(other); return with.Count > Count && IsSubsetOf(with); }
                        public bool IsProperSupersetOf(IEnumerable<T> other) { var with = Of(other); return with.Count < Count && IsSupersetOf(with); }
                        public bool SetEquals(IEnumerable<T> other) { var with = Of(other); return with.Count == Count && IsSubsetOf(with); }
                        public bool Overlaps(IEnumerable<T> other) { foreach (var x in Of(other)) if (Contains(x)) return true; return false; }
                        public int RemoveWhere(Predicate<T> match)
                        {
                            ArgumentNullException.ThrowIfNull(match);
                            var found = new List<T>();
                            foreach (var x in _items) if (match(x)) found.Add(x);
                            var n = 0;
                            for (var i = found.Count - 1; i >= 0; i--) if (Remove(found[i])) n++;
                            return n;
                        }
                        public IEnumerable<T> Reverse()
                        {
                            var version = _version;
                            for (var i = _items.Count - 1; ; i--)
                            {
                                if (version != _version) throw new InvalidOperationException("Collection was modified after the enumerator was instantiated.");
                                if (i < 0) yield break;
                                yield return _items[i];
                            }
                        }
                        public IEnumerator<T> GetEnumerator()
                        {
                            var version = _version;
                            for (var i = 0; ; i++)
                            {
                                if (version != _version) throw new InvalidOperationException("Collection was modified after the enumerator was instantiated.");
                                if (i >= _items.Count) yield break;
                                yield return _items[i];
                            }
                        }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                    }
                }
                """),
            ["LinkedList"] = (new[] { "System.Collections.Generic.LinkedList<", "System.Collections.Generic.LinkedListNode<" }, """
                namespace System.Collections.Generic
                {
                    public sealed class LinkedListNode<T>
                    {
                        internal LinkedList<T>? Of;
                        internal LinkedListNode<T>? After;
                        internal LinkedListNode<T>? Before;
                        public LinkedListNode(T value) { Value = value; }
                        internal LinkedListNode(LinkedList<T> list, T value) { Of = list; Value = value; }
                        public LinkedList<T>? List => Of;
                        public LinkedListNode<T>? Next => After == null || After == Of!.Head ? null : After;
                        public LinkedListNode<T>? Previous => Before == null || this == Of!.Head ? null : Before;
                        public T Value { get; set; }
                    }
                    public class LinkedList<T> : IEnumerable<T>
                    {
                        internal LinkedListNode<T>? Head;
                        private int _count;
                        private int _version;
                        public LinkedList() { }
                        public LinkedList(IEnumerable<T> collection) { ArgumentNullException.ThrowIfNull(collection); foreach (var x in collection) AddLast(x); }
                        public int Count => _count;
                        public LinkedListNode<T>? First => Head;
                        public LinkedListNode<T>? Last => Head?.Before;
                        public LinkedListNode<T> AddAfter(LinkedListNode<T> node, T value) { Check(node); var made = new LinkedListNode<T>(this, value); Put(node.After!, made); return made; }
                        public LinkedListNode<T> AddBefore(LinkedListNode<T> node, T value) { Check(node); var made = new LinkedListNode<T>(this, value); Put(node, made); if (node == Head) Head = made; return made; }
                        public void AddAfter(LinkedListNode<T> node, LinkedListNode<T> newNode) { Check(node); New(newNode); Put(node.After!, newNode); newNode.Of = this; }
                        public void AddBefore(LinkedListNode<T> node, LinkedListNode<T> newNode) { Check(node); New(newNode); Put(node, newNode); newNode.Of = this; if (node == Head) Head = newNode; }
                        public LinkedListNode<T> AddFirst(T value) { var made = new LinkedListNode<T>(this, value); if (Head == null) Start(made); else { Put(Head, made); Head = made; } return made; }
                        public LinkedListNode<T> AddLast(T value) { var made = new LinkedListNode<T>(this, value); if (Head == null) Start(made); else Put(Head, made); return made; }
                        public void AddFirst(LinkedListNode<T> node) { New(node); if (Head == null) Start(node); else { Put(Head, node); Head = node; } node.Of = this; }
                        public void AddLast(LinkedListNode<T> node) { New(node); if (Head == null) Start(node); else Put(Head, node); node.Of = this; }
                        public LinkedListNode<T>? Find(T value) { for (var n = First; n != null; n = n.Next) if (EqualityComparer<T>.Default.Equals(n.Value, value)) return n; return null; }
                        public LinkedListNode<T>? FindLast(T value) { for (var n = Last; n != null; n = n.Previous) if (EqualityComparer<T>.Default.Equals(n.Value, value)) return n; return null; }
                        public bool Contains(T value) => Find(value) != null;
                        public bool Remove(T value) { var n = Find(value); if (n == null) return false; Take(n); return true; }
                        public void Remove(LinkedListNode<T> node) { Check(node); Take(node); }
                        public void RemoveFirst() { if (Head == null) throw new InvalidOperationException("The LinkedList is empty."); Take(Head); }
                        public void RemoveLast() { if (Head == null) throw new InvalidOperationException("The LinkedList is empty."); Take(Head.Before!); }
                        public void Clear() { var n = Head; while (n != null) { var gone = n; n = n.Next; gone.Of = null; gone.After = null; gone.Before = null; } Head = null; _count = 0; _version++; }
                        public IEnumerator<T> GetEnumerator()
                        {
                            var version = _version;
                            var n = Head;
                            while (true)
                            {
                                if (version != _version) throw new InvalidOperationException("Collection was modified after the enumerator was instantiated.");
                                if (n == null) yield break;
                                var value = n.Value;
                                n = n.After;
                                if (n == Head) n = null;
                                yield return value;
                            }
                        }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        private void Start(LinkedListNode<T> node) { node.After = node; node.Before = node; Head = node; _version++; _count++; }
                        private void Put(LinkedListNode<T> before, LinkedListNode<T> node) { node.After = before; node.Before = before.Before; before.Before!.After = node; before.Before = node; _version++; _count++; }
                        private void Take(LinkedListNode<T> node)
                        {
                            if (node.After == node) Head = null;
                            else { node.After!.Before = node.Before; node.Before!.After = node.After; if (Head == node) Head = node.After; }
                            node.Of = null; node.After = null; node.Before = null; _count--; _version++;
                        }
                        private void Check(LinkedListNode<T> node) { ArgumentNullException.ThrowIfNull(node); if (node.Of != this) throw new InvalidOperationException("The LinkedList node does not belong to current LinkedList."); }
                        private static void New(LinkedListNode<T> node) { ArgumentNullException.ThrowIfNull(node); if (node.Of != null) throw new InvalidOperationException("The LinkedList node already belongs to a LinkedList."); }
                    }
                }
                """),
            ["Random"] = (new[] { "System.Random" , "a Random with a seed" }, """
                namespace System
                {
                    // (With a seed, .NET's own numbers: Knuth's subtractive generator.)
                    public class Random
                    {
                        private readonly int[]? _seeds;
                        private int _next;
                        private int _nextp = 21;
                        private static readonly Random _shared = new Random();
                        public static Random Shared => _shared;
                        [JsTemplate("Math.random()")] private static double Free() => 0;
                        public Random() { }
                        public Random(int Seed)
                        {
                            var seeds = new int[56];
                            var mj = 161803398 - (Seed == int.MinValue ? int.MaxValue : Math.Abs(Seed));
                            seeds[55] = mj;
                            var mk = 1;
                            var ii = 0;
                            for (var i = 1; i < 55; i++)
                            {
                                if ((ii += 21) >= 55) ii -= 55;
                                seeds[ii] = mk;
                                mk = unchecked(mj - mk);
                                if (mk < 0) mk += int.MaxValue;
                                mj = seeds[ii];
                            }
                            for (var k = 1; k < 5; k++)
                                for (var i = 1; i < 56; i++)
                                {
                                    var n = i + 30;
                                    if (n >= 55) n -= 55;
                                    seeds[i] = unchecked(seeds[i] - seeds[1 + n]);
                                    if (seeds[i] < 0) seeds[i] += int.MaxValue;
                                }
                            _seeds = seeds;
                        }
                        private int Internal()
                        {
                            if (_seeds == null) return (int)(Free() * int.MaxValue);
                            if (++_next >= 56) _next = 1;
                            if (++_nextp >= 56) _nextp = 1;
                            var value = unchecked(_seeds[_next] - _seeds[_nextp]);
                            if (value == int.MaxValue) value--;
                            if (value < 0) value += int.MaxValue;
                            _seeds[_next] = value;
                            return value;
                        }
                        private double Sample() => _seeds == null ? Free() : Internal() * (1.0 / int.MaxValue);
                        private double Large()
                        {
                            if (_seeds == null) return Free();
                            var result = Internal();
                            if (Internal() % 2 == 0) result = -result;
                            double d = result;
                            d += int.MaxValue - 1;
                            d /= 4294967293.0;
                            return d;
                        }
                        public int Next() => Internal();
                        public int Next(int maxValue)
                        {
                            if (maxValue < 0) throw new ArgumentOutOfRangeException(nameof(maxValue), maxValue, $"maxValue ('{maxValue}') must be a non-negative value.");
                            return (int)(Sample() * maxValue);
                        }
                        public int Next(int minValue, int maxValue)
                        {
                            if (minValue > maxValue) throw new ArgumentOutOfRangeException(nameof(minValue), "'minValue' cannot be greater than maxValue.");
                            var range = (double)maxValue - minValue;
                            return range <= int.MaxValue ? (int)(Sample() * range) + minValue : (int)(Math.Truncate(Large() * range) + minValue);
                        }
                        public double NextDouble() => Sample();
                        public float NextSingle() { while (true) { var f = (float)Sample(); if (f < 1.0f) return f; } }
                        private ulong Bits() => (ulong)(uint)Next(1 << 22) | ((ulong)(uint)Next(1 << 22) << 22) | ((ulong)(uint)Next(1 << 20) << 44);
                        public long NextInt64() { while (true) { var result = Bits() >> 1; if (result != long.MaxValue) return (long)result; } }
                        public long NextInt64(long maxValue)
                        {
                            if (maxValue < 0) throw new ArgumentOutOfRangeException(nameof(maxValue), maxValue, $"maxValue ('{maxValue}') must be a non-negative value.");
                            return NextInt64(0, maxValue);
                        }
                        public long NextInt64(long minValue, long maxValue)
                        {
                            if (minValue > maxValue) throw new ArgumentOutOfRangeException(nameof(minValue), "'minValue' cannot be greater than maxValue.");
                            var range = unchecked((ulong)(maxValue - minValue));
                            if (range <= 1) return minValue;
                            var bits = 0;
                            for (var r = range - 1; r != 0; r >>= 1) bits++;
                            while (true) { var result = Bits() >> (64 - bits); if (result < range) return unchecked((long)result + minValue); }
                        }
                        public void NextBytes(byte[] buffer) { ArgumentNullException.ThrowIfNull(buffer); for (var i = 0; i < buffer.Length; i++) buffer[i] = unchecked((byte)Internal()); }
                        public T[] GetItems<T>(T[] choices, int length) { ArgumentNullException.ThrowIfNull(choices); return GetItems(new ReadOnlySpan<T>(choices), length); }
                        public T[] GetItems<T>(ReadOnlySpan<T> choices, int length)
                        {
                            if (length < 0) throw new ArgumentOutOfRangeException(nameof(length), length, $"length ('{length}') must be a non-negative value.");
                            var items = new T[length];
                            Pick(choices, items);
                            return items;
                        }
                        public void GetItems<T>(ReadOnlySpan<T> choices, Span<T> destination) { var items = new T[destination.Length]; Pick(choices, items); for (var i = 0; i < items.Length; i++) destination[i] = items[i]; }
                        private void Pick<T>(ReadOnlySpan<T> choices, T[] items)
                        {
                            if (choices.IsEmpty) throw new ArgumentException("Span may not be empty.", nameof(choices));
                            for (var i = 0; i < items.Length; i++) items[i] = choices[Next(choices.Length)];
                        }
                        public string GetString(ReadOnlySpan<char> choices, int length) => new string(GetItems(choices, length));
                        public string GetHexString(int stringLength, bool lowercase = false) => GetString(lowercase ? "0123456789abcdef" : "0123456789ABCDEF", stringLength);
                        public void Shuffle<T>(T[] values)
                        {
                            ArgumentNullException.ThrowIfNull(values);
                            for (var i = 0; i < values.Length - 1; i++) { var j = Next(i, values.Length); if (j != i) { var x = values[i]; values[i] = values[j]; values[j] = x; } }
                        }
                    }
                }
                """),
            ["Stopwatch"] = (new[] { "System.Diagnostics.Stopwatch" }, """
                namespace System.Diagnostics
                {
                    public class Stopwatch
                    {
                        [JsTemplate("Math.trunc(performance.now() * 1e4)")] private static double Now() => 0;
                        private double _elapsed;
                        private double _start;
                        private bool _running;
                        public const long Frequency = 10000000;
                        public const bool IsHighResolution = true;
                        public static Stopwatch StartNew() { var made = new Stopwatch(); made.Start(); return made; }
                        public static long GetTimestamp() => (long)Now();
                        public static TimeSpan GetElapsedTime(long startingTimestamp) => new TimeSpan(GetTimestamp() - startingTimestamp);
                        public static TimeSpan GetElapsedTime(long startingTimestamp, long endingTimestamp) => new TimeSpan(endingTimestamp - startingTimestamp);
                        public void Start() { if (!_running) { _start = Now(); _running = true; } }
                        public void Stop() { if (_running) { _elapsed += Now() - _start; _running = false; } }
                        public void Reset() { _elapsed = 0; _running = false; _start = 0; }
                        public void Restart() { _elapsed = 0; _start = Now(); _running = true; }
                        public bool IsRunning => _running;
                        public long ElapsedTicks => (long)(_running ? _elapsed + Now() - _start : _elapsed);
                        public long ElapsedMilliseconds => ElapsedTicks / 10000;
                        public TimeSpan Elapsed => new TimeSpan(ElapsedTicks);
                        public override string ToString() => Elapsed.ToString();
                    }
                }
                """),
            ["Lazy"] = (new[] { "System.Lazy<" }, """
                namespace System
                {
                    public class Lazy<T>
                    {
                        private Func<T>? _factory;
                        private T _value = default!;
                        private bool _made;
                        private bool _making;
                        private Exception? _failed;
                        public Lazy(T value) { _value = value; _made = true; }
                        public Lazy(Func<T> valueFactory) { ArgumentNullException.ThrowIfNull(valueFactory); _factory = valueFactory; }
                        public Lazy(Func<T> valueFactory, bool isThreadSafe) { ArgumentNullException.ThrowIfNull(valueFactory); _factory = valueFactory; }
                        private readonly bool _again;
                        public Lazy(Func<T> valueFactory, System.Threading.LazyThreadSafetyMode mode)
                        {
                            ArgumentNullException.ThrowIfNull(valueFactory);
                            if ((int)mode is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(mode), "The mode argument specifies an invalid value.");
                            _factory = valueFactory; _again = mode == System.Threading.LazyThreadSafetyMode.PublicationOnly; // (which keeps no failure)
                        }
                        public bool IsValueCreated => _made;
                        public T Value
                        {
                            get
                            {
                                if (_made) return _value;
                                if (_failed != null) throw _failed;
                                if (_making && !_again) throw new InvalidOperationException("ValueFactory attempted to access the Value property of this instance.");
                                _making = true;
                                try { _value = _factory!(); _made = true; _factory = null; return _value; }
                                catch (Exception e) { if (!_again) _failed = e; throw; }
                            }
                        }
                        public override string? ToString() => _made ? $"{_value}" : "Value is not created.";
                    }
                }
                """),
            ["PropertyChanged"] = (new[] { "System.ComponentModel.PropertyChangedEventArgs", "System.ComponentModel.PropertyChangingEventArgs" }, """
                namespace System.ComponentModel
                {
                    public class PropertyChangedEventArgs : EventArgs { public PropertyChangedEventArgs(string? propertyName) { PropertyName = propertyName; } public virtual string? PropertyName { get; } }
                    public delegate void PropertyChangedEventHandler(object? sender, PropertyChangedEventArgs e);
                    public delegate void PropertyChangingEventHandler(object? sender, PropertyChangingEventArgs e);
                    public interface INotifyPropertyChanged { event PropertyChangedEventHandler? PropertyChanged; }
                    public interface INotifyPropertyChanging { event PropertyChangingEventHandler? PropertyChanging; }
                    public class PropertyChangingEventArgs : EventArgs { public PropertyChangingEventArgs(string? propertyName) { PropertyName = propertyName; } public virtual string? PropertyName { get; } }
                }
                """),
            ["Interlocked"] = (new[] { "System.Threading.Interlocked." }, """
                namespace System.Threading
                {
                    public static class Interlocked
                    {
                        public static int Increment(ref int location) => unchecked(++location);
                        public static long Increment(ref long location) => unchecked(++location);
                        public static int Decrement(ref int location) => unchecked(--location);
                        public static long Decrement(ref long location) => unchecked(--location);
                        public static int Add(ref int location1, int value) => location1 = unchecked(location1 + value);
                        public static long Add(ref long location1, long value) => location1 = unchecked(location1 + value);
                        public static long Read(ref readonly long location) => location;
                        public static int Exchange(ref int location1, int value) { var old = location1; location1 = value; return old; }
                        public static long Exchange(ref long location1, long value) { var old = location1; location1 = value; return old; }
                        public static double Exchange(ref double location1, double value) { var old = location1; location1 = value; return old; }
                        public static int CompareExchange(ref int location1, int value, int comparand) { var old = location1; if (old == comparand) location1 = value; return old; }
                        public static int Or(ref int location1, int value) { var old = location1; location1 = old | value; return old; }
                        public static long Or(ref long location1, long value) { var old = location1; location1 = old | value; return old; }
                        public static int And(ref int location1, int value) { var old = location1; location1 = old & value; return old; }
                        public static long And(ref long location1, long value) { var old = location1; location1 = old & value; return old; }
                        public static long CompareExchange(ref long location1, long value, long comparand) { var old = location1; if (old == comparand) location1 = value; return old; }
                        public static uint Increment(ref uint location) => unchecked(++location);
                        public static uint Decrement(ref uint location) => unchecked(--location);
                        public static uint Add(ref uint location1, uint value) => location1 = unchecked(location1 + value);
                        public static uint Or(ref uint location1, uint value) { var old = location1; location1 = old | value; return old; }
                        public static uint And(ref uint location1, uint value) { var old = location1; location1 = old & value; return old; }
                        public static ulong Increment(ref ulong location) => unchecked(++location);
                        public static ulong Decrement(ref ulong location) => unchecked(--location);
                        public static ulong Add(ref ulong location1, ulong value) => location1 = unchecked(location1 + value);
                        public static ulong Or(ref ulong location1, ulong value) { var old = location1; location1 = old | value; return old; }
                        public static ulong And(ref ulong location1, ulong value) { var old = location1; location1 = old & value; return old; }
                        public static ulong Read(ref readonly ulong location) => location;
                        public static uint Exchange(ref uint location1, uint value) { var old = location1; location1 = value; return old; }
                        public static uint CompareExchange(ref uint location1, uint value, uint comparand) { var old = location1; if (old == comparand) location1 = value; return old; }
                        public static ulong Exchange(ref ulong location1, ulong value) { var old = location1; location1 = value; return old; }
                        public static ulong CompareExchange(ref ulong location1, ulong value, ulong comparand) { var old = location1; if (old == comparand) location1 = value; return old; }
                        public static byte Exchange(ref byte location1, byte value) { var old = location1; location1 = value; return old; }
                        public static byte CompareExchange(ref byte location1, byte value, byte comparand) { var old = location1; if (old == comparand) location1 = value; return old; }
                        public static sbyte Exchange(ref sbyte location1, sbyte value) { var old = location1; location1 = value; return old; }
                        public static sbyte CompareExchange(ref sbyte location1, sbyte value, sbyte comparand) { var old = location1; if (old == comparand) location1 = value; return old; }
                        public static short Exchange(ref short location1, short value) { var old = location1; location1 = value; return old; }
                        public static short CompareExchange(ref short location1, short value, short comparand) { var old = location1; if (old == comparand) location1 = value; return old; }
                        public static ushort Exchange(ref ushort location1, ushort value) { var old = location1; location1 = value; return old; }
                        public static ushort CompareExchange(ref ushort location1, ushort value, ushort comparand) { var old = location1; if (old == comparand) location1 = value; return old; }
                        // (Of an object, whether it's the very same; of a number, its bits.)
                        [JsTemplate("Object.is({0} ?? null, {1} ?? null)")] private static bool Same<T>(T a, T b) => throw null!;
                        public static T Exchange<T>(ref T location1, T value) { var old = location1; location1 = value; return old; }
                        public static T CompareExchange<T>(ref T location1, T value, T comparand) { var old = location1; if (Same(old, comparand)) location1 = value; return old; }
                    }
                }
                """),
            ["ISOWeek"] = (new[] { "System.Globalization.ISOWeek." }, """
                namespace System.Globalization
                {
                    public static class ISOWeek
                    {
                        public static int GetWeekOfYear(DateTime date)
                        {
                            var week = Number(date);
                            if (week < 1) return GetWeeksInYear(date.Year - 1);
                            return week > GetWeeksInYear(date.Year) ? 1 : week;
                        }
                        public static int GetYear(DateTime date)
                        {
                            var week = Number(date);
                            if (week < 1) return date.Year - 1;
                            return week > GetWeeksInYear(date.Year) ? date.Year + 1 : date.Year;
                        }
                        public static DateTime GetYearStart(int year) => ToDateTime(year, 1, DayOfWeek.Monday);
                        public static DateTime GetYearEnd(int year) => ToDateTime(year, GetWeeksInYear(year), DayOfWeek.Sunday);
                        public static int GetWeeksInYear(int year)
                        {
                            if (year < 1 || year > 9999) throw new ArgumentOutOfRangeException(nameof(year), "Year must be between 1 and 9999.");
                            return P(year) == 4 || P(year - 1) == 3 ? 53 : 52;
                        }
                        public static DateTime ToDateTime(int year, int week, DayOfWeek dayOfWeek)
                        {
                            if (year < 1 || year > 9999) throw new ArgumentOutOfRangeException(nameof(year), "Year must be between 1 and 9999.");
                            if (week < 1 || week > 53) throw new ArgumentOutOfRangeException(nameof(week), "The week parameter must be in the range 1 through 53.");
                            if ((int)dayOfWeek < 0 || (int)dayOfWeek > 7) throw new ArgumentOutOfRangeException(nameof(dayOfWeek), "The DayOfWeek enumeration must be in the range 0 through 6.");
                            var jan4 = new DateTime(year, 1, 4);
                            return new DateTime(year, 1, 1).AddDays(week * 7 + Day(dayOfWeek) - (Day(jan4.DayOfWeek) + 3) - 1);
                        }
                        private static int Number(DateTime date) => (date.DayOfYear - Day(date.DayOfWeek) + 10) / 7;
                        private static int Day(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;
                        private static int P(int y) => (y + y / 4 - y / 100 + y / 400) % 7;
                    }
                }
                """),
            ["Tuple"] = (new[] { "System.Tuple<", "System.Tuple." }, """
                namespace System
                {
                    public static class Tuple
                    {
                        public static Tuple<T1> Create<T1>(T1 item1) => new Tuple<T1>(item1);
                        public static Tuple<T1, T2> Create<T1, T2>(T1 item1, T2 item2) => new Tuple<T1, T2>(item1, item2);
                        public static Tuple<T1, T2, T3> Create<T1, T2, T3>(T1 item1, T2 item2, T3 item3) => new Tuple<T1, T2, T3>(item1, item2, item3);
                        public static Tuple<T1, T2, T3, T4> Create<T1, T2, T3, T4>(T1 item1, T2 item2, T3 item3, T4 item4) => new Tuple<T1, T2, T3, T4>(item1, item2, item3, item4);
                        public static Tuple<T1, T2, T3, T4, T5> Create<T1, T2, T3, T4, T5>(T1 item1, T2 item2, T3 item3, T4 item4, T5 item5) => new Tuple<T1, T2, T3, T4, T5>(item1, item2, item3, item4, item5);
                        public static Tuple<T1, T2, T3, T4, T5, T6> Create<T1, T2, T3, T4, T5, T6>(T1 item1, T2 item2, T3 item3, T4 item4, T5 item5, T6 item6) => new Tuple<T1, T2, T3, T4, T5, T6>(item1, item2, item3, item4, item5, item6);
                        public static Tuple<T1, T2, T3, T4, T5, T6, T7> Create<T1, T2, T3, T4, T5, T6, T7>(T1 item1, T2 item2, T3 item3, T4 item4, T5 item5, T6 item6, T7 item7) => new Tuple<T1, T2, T3, T4, T5, T6, T7>(item1, item2, item3, item4, item5, item6, item7);
                    }
                    public class Tuple<T1>
                    {
                        public Tuple(T1 item1) { Item1 = item1; }
                        public T1 Item1 { get; }
                        public override bool Equals(object? obj) => obj is Tuple<T1> o && EqualityComparer<T1>.Default.Equals(Item1, o.Item1);
                        public override int GetHashCode() => HashCode.Combine(Item1);
                        public override string ToString() => $"({Item1})";
                    }
                    public class Tuple<T1, T2>
                    {
                        public Tuple(T1 item1, T2 item2) { Item1 = item1; Item2 = item2; }
                        public T1 Item1 { get; }
                        public T2 Item2 { get; }
                        public override bool Equals(object? obj) => obj is Tuple<T1, T2> o && EqualityComparer<T1>.Default.Equals(Item1, o.Item1) && EqualityComparer<T2>.Default.Equals(Item2, o.Item2);
                        public override int GetHashCode() => HashCode.Combine(Item1, Item2);
                        public void Deconstruct(out T1 item1, out T2 item2) { item1 = Item1; item2 = Item2; }
                        public override string ToString() => $"({Item1}, {Item2})";
                    }
                    public class Tuple<T1, T2, T3>
                    {
                        public Tuple(T1 item1, T2 item2, T3 item3) { Item1 = item1; Item2 = item2; Item3 = item3; }
                        public T1 Item1 { get; }
                        public T2 Item2 { get; }
                        public T3 Item3 { get; }
                        public override bool Equals(object? obj) => obj is Tuple<T1, T2, T3> o && EqualityComparer<T1>.Default.Equals(Item1, o.Item1) && EqualityComparer<T2>.Default.Equals(Item2, o.Item2) && EqualityComparer<T3>.Default.Equals(Item3, o.Item3);
                        public override int GetHashCode() => HashCode.Combine(Item1, Item2, Item3);
                        public void Deconstruct(out T1 item1, out T2 item2, out T3 item3) { item1 = Item1; item2 = Item2; item3 = Item3; }
                        public override string ToString() => $"({Item1}, {Item2}, {Item3})";
                    }
                    public class Tuple<T1, T2, T3, T4>
                    {
                        public Tuple(T1 item1, T2 item2, T3 item3, T4 item4) { Item1 = item1; Item2 = item2; Item3 = item3; Item4 = item4; }
                        public T1 Item1 { get; }
                        public T2 Item2 { get; }
                        public T3 Item3 { get; }
                        public T4 Item4 { get; }
                        public override bool Equals(object? obj) => obj is Tuple<T1, T2, T3, T4> o && EqualityComparer<T1>.Default.Equals(Item1, o.Item1) && EqualityComparer<T2>.Default.Equals(Item2, o.Item2) && EqualityComparer<T3>.Default.Equals(Item3, o.Item3) && EqualityComparer<T4>.Default.Equals(Item4, o.Item4);
                        public override int GetHashCode() => HashCode.Combine(Item1, Item2, Item3, Item4);
                        public void Deconstruct(out T1 item1, out T2 item2, out T3 item3, out T4 item4) { item1 = Item1; item2 = Item2; item3 = Item3; item4 = Item4; }
                        public override string ToString() => $"({Item1}, {Item2}, {Item3}, {Item4})";
                    }
                    public class Tuple<T1, T2, T3, T4, T5>
                    {
                        public Tuple(T1 item1, T2 item2, T3 item3, T4 item4, T5 item5) { Item1 = item1; Item2 = item2; Item3 = item3; Item4 = item4; Item5 = item5; }
                        public T1 Item1 { get; }
                        public T2 Item2 { get; }
                        public T3 Item3 { get; }
                        public T4 Item4 { get; }
                        public T5 Item5 { get; }
                        public override bool Equals(object? obj) => obj is Tuple<T1, T2, T3, T4, T5> o && EqualityComparer<T1>.Default.Equals(Item1, o.Item1) && EqualityComparer<T2>.Default.Equals(Item2, o.Item2) && EqualityComparer<T3>.Default.Equals(Item3, o.Item3) && EqualityComparer<T4>.Default.Equals(Item4, o.Item4) && EqualityComparer<T5>.Default.Equals(Item5, o.Item5);
                        public override int GetHashCode() => HashCode.Combine(Item1, Item2, Item3, Item4, Item5);
                        public void Deconstruct(out T1 item1, out T2 item2, out T3 item3, out T4 item4, out T5 item5) { item1 = Item1; item2 = Item2; item3 = Item3; item4 = Item4; item5 = Item5; }
                        public override string ToString() => $"({Item1}, {Item2}, {Item3}, {Item4}, {Item5})";
                    }
                    public class Tuple<T1, T2, T3, T4, T5, T6>
                    {
                        public Tuple(T1 item1, T2 item2, T3 item3, T4 item4, T5 item5, T6 item6) { Item1 = item1; Item2 = item2; Item3 = item3; Item4 = item4; Item5 = item5; Item6 = item6; }
                        public T1 Item1 { get; }
                        public T2 Item2 { get; }
                        public T3 Item3 { get; }
                        public T4 Item4 { get; }
                        public T5 Item5 { get; }
                        public T6 Item6 { get; }
                        public override bool Equals(object? obj) => obj is Tuple<T1, T2, T3, T4, T5, T6> o && EqualityComparer<T1>.Default.Equals(Item1, o.Item1) && EqualityComparer<T2>.Default.Equals(Item2, o.Item2) && EqualityComparer<T3>.Default.Equals(Item3, o.Item3) && EqualityComparer<T4>.Default.Equals(Item4, o.Item4) && EqualityComparer<T5>.Default.Equals(Item5, o.Item5) && EqualityComparer<T6>.Default.Equals(Item6, o.Item6);
                        public override int GetHashCode() => HashCode.Combine(Item1, Item2, Item3, Item4, Item5, Item6);
                        public void Deconstruct(out T1 item1, out T2 item2, out T3 item3, out T4 item4, out T5 item5, out T6 item6) { item1 = Item1; item2 = Item2; item3 = Item3; item4 = Item4; item5 = Item5; item6 = Item6; }
                        public override string ToString() => $"({Item1}, {Item2}, {Item3}, {Item4}, {Item5}, {Item6})";
                    }
                    public class Tuple<T1, T2, T3, T4, T5, T6, T7>
                    {
                        public Tuple(T1 item1, T2 item2, T3 item3, T4 item4, T5 item5, T6 item6, T7 item7) { Item1 = item1; Item2 = item2; Item3 = item3; Item4 = item4; Item5 = item5; Item6 = item6; Item7 = item7; }
                        public T1 Item1 { get; }
                        public T2 Item2 { get; }
                        public T3 Item3 { get; }
                        public T4 Item4 { get; }
                        public T5 Item5 { get; }
                        public T6 Item6 { get; }
                        public T7 Item7 { get; }
                        public override bool Equals(object? obj) => obj is Tuple<T1, T2, T3, T4, T5, T6, T7> o && EqualityComparer<T1>.Default.Equals(Item1, o.Item1) && EqualityComparer<T2>.Default.Equals(Item2, o.Item2) && EqualityComparer<T3>.Default.Equals(Item3, o.Item3) && EqualityComparer<T4>.Default.Equals(Item4, o.Item4) && EqualityComparer<T5>.Default.Equals(Item5, o.Item5) && EqualityComparer<T6>.Default.Equals(Item6, o.Item6) && EqualityComparer<T7>.Default.Equals(Item7, o.Item7);
                        public override int GetHashCode() => HashCode.Combine(Item1, Item2, Item3, Item4, Item5, Item6, Item7);
                        public void Deconstruct(out T1 item1, out T2 item2, out T3 item3, out T4 item4, out T5 item5, out T6 item6, out T7 item7) { item1 = Item1; item2 = Item2; item3 = Item3; item4 = Item4; item5 = Item5; item6 = Item6; item7 = Item7; }
                        public override string ToString() => $"({Item1}, {Item2}, {Item3}, {Item4}, {Item5}, {Item6}, {Item7})";
                    }
                }
                """),
            ["Version"] = (new[] { "System.Version" }, """
                namespace System
                {
                    public sealed class Version : IComparable<Version>, IEquatable<Version>
                    {
                        public Version() { Build = -1; Revision = -1; }
                        public Version(int major, int minor) { ArgumentOutOfRangeException.ThrowIfNegative(major); ArgumentOutOfRangeException.ThrowIfNegative(minor); Major = major; Minor = minor; Build = -1; Revision = -1; }
                        public Version(int major, int minor, int build) : this(major, minor) { ArgumentOutOfRangeException.ThrowIfNegative(build); Build = build; }
                        public Version(int major, int minor, int build, int revision) : this(major, minor, build) { ArgumentOutOfRangeException.ThrowIfNegative(revision); Revision = revision; }
                        public Version(string version) { var v = Parse(version); Major = v.Major; Minor = v.Minor; Build = v.Build; Revision = v.Revision; }
                        public int Major { get; }
                        public int Minor { get; }
                        public int Build { get; private set; }
                        public int Revision { get; private set; }
                        public static Version Parse(string input)
                        {
                            ArgumentNullException.ThrowIfNull(input);
                            var parts = input.Split('.');
                            if (parts.Length is < 2 or > 4) throw new ArgumentException("Version string portion was too short or too long.", nameof(input));
                            var n = new int[parts.Length];
                            for (var i = 0; i < n.Length; i++)
                            {
                                n[i] = int.Parse(parts[i], System.Globalization.CultureInfo.InvariantCulture);
                                ArgumentOutOfRangeException.ThrowIfNegative(n[i], nameof(input));
                            }
                            return Of(n);
                        }
                        public static bool TryParse(string? input, out Version? result)
                        {
                            result = null;
                            if (input == null) return false;
                            var parts = input.Split('.');
                            if (parts.Length is < 2 or > 4) return false;
                            var n = new int[parts.Length];
                            for (var i = 0; i < n.Length; i++) { if (!int.TryParse(parts[i], System.Globalization.CultureInfo.InvariantCulture, out var part) || part < 0) return false; n[i] = part; }
                            result = Of(n);
                            return true;
                        }
                        private static Version Of(int[] n) => n.Length == 2 ? new Version(n[0], n[1]) : n.Length == 3 ? new Version(n[0], n[1], n[2]) : new Version(n[0], n[1], n[2], n[3]);
                        public int CompareTo(Version? value)
                        {
                            if (value is null) return 1;
                            if (Major != value.Major) return Major > value.Major ? 1 : -1;
                            if (Minor != value.Minor) return Minor > value.Minor ? 1 : -1;
                            if (Build != value.Build) return Build > value.Build ? 1 : -1;
                            return Revision == value.Revision ? 0 : Revision > value.Revision ? 1 : -1;
                        }
                        public bool Equals(Version? obj) => CompareTo(obj) == 0;
                        public override bool Equals(object? obj) => obj is Version v && CompareTo(v) == 0;
                        public override int GetHashCode() => HashCode.Combine(Major, Minor, Build, Revision);
                        public override string ToString() => Build == -1 ? $"{Major}.{Minor}" : Revision == -1 ? $"{Major}.{Minor}.{Build}" : $"{Major}.{Minor}.{Build}.{Revision}";
                        public string ToString(int fieldCount)
                        {
                            var n = Build == -1 ? 2 : Revision == -1 ? 3 : 4;
                            if (fieldCount < 0 || fieldCount > n) throw new ArgumentException($"Argument must be between 0 and {(fieldCount is < 0 or > 4 ? 4 : n)}.", nameof(fieldCount));
                            return string.Join(".", new[] { Major, Minor, Build, Revision }.Take(fieldCount));
                        }
                        public static bool operator ==(Version? v1, Version? v2) => v1 is null ? v2 is null : v1.CompareTo(v2) == 0;
                        public static bool operator !=(Version? v1, Version? v2) => !(v1 == v2);
                        public static bool operator <(Version? v1, Version? v2) => v1 is null ? v2 is not null : v1.CompareTo(v2) < 0;
                        public static bool operator <=(Version? v1, Version? v2) => v1 is null || v1.CompareTo(v2) <= 0;
                        public static bool operator >(Version? v1, Version? v2) => v2 < v1;
                        public static bool operator >=(Version? v1, Version? v2) => v2 <= v1;
                    }
                }
                """),
            ["ConcurrentDictionary"] = (new[] { "System.Collections.Concurrent.ConcurrentDictionary<" }, """
                namespace System.Collections.Concurrent
                {
                    public class ConcurrentDictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>> where TKey : notnull
                    {
                        private readonly Dictionary<TKey, TValue> _d;
                        public ConcurrentDictionary() { _d = new(); }
                        public ConcurrentDictionary(IEqualityComparer<TKey>? comparer) { _d = new(comparer); }
                        public ConcurrentDictionary(IEnumerable<KeyValuePair<TKey, TValue>> collection) : this(collection, null) { }
                        public ConcurrentDictionary(IEnumerable<KeyValuePair<TKey, TValue>> collection, IEqualityComparer<TKey>? comparer)
                        {
                            if (collection == null) throw new ArgumentNullException(nameof(collection));
                            _d = new(comparer);
                            foreach (var p in collection) if (!_d.TryAdd(p.Key, p.Value)) throw new ArgumentException("The source argument contains duplicate keys.");
                        }
                        public int Count => _d.Count;
                        public bool IsEmpty => _d.Count == 0;
                        public TValue this[TKey key] { get => _d[key]; set => _d[key] = value; }
                        public bool ContainsKey(TKey key) => _d.ContainsKey(key);
                        public void Clear() => _d.Clear();
                        public bool TryAdd(TKey key, TValue value) => _d.TryAdd(key, value);
                        public bool TryGetValue(TKey key, out TValue value) { if (_d.TryGetValue(key, out var v)) { value = v; return true; } value = default!; return false; }
                        public TValue? GetValueOrDefault(TKey key) => TryGetValue(key, out var value) ? value : default;
                        public TValue GetValueOrDefault(TKey key, TValue defaultValue) => TryGetValue(key, out var value) ? value : defaultValue;
                        public bool TryRemove(TKey key, out TValue value) { if (_d.TryGetValue(key, out var v)) { _d.Remove(key); value = v; return true; } value = default!; return false; }
                        public bool TryRemove(KeyValuePair<TKey, TValue> item)
                        {
                            if (item.Key == null) throw new ArgumentNullException(nameof(item), "TKey is a reference type and item.Key is null.");
                            return _d.TryGetValue(item.Key, out var v) && EqualityComparer<TValue>.Default.Equals(v, item.Value) && _d.Remove(item.Key);
                        }
                        // (In the order they were added: .NET's is its hashing's. What's changed while it's gone through is seen, as there.)
                        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { foreach (var key in _d.Keys.ToArray()) if (_d.TryGetValue(key, out var v)) yield return new KeyValuePair<TKey, TValue>(key, v); }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        public KeyValuePair<TKey, TValue>[] ToArray() => _d.ToArray();
                        public ICollection<TKey> Keys => _d.Keys.ToList();
                        public ICollection<TValue> Values => _d.Values.ToList();
                        public TValue GetOrAdd<TArg>(TKey key, Func<TKey, TArg, TValue> valueFactory, TArg factoryArgument) { ArgumentNullException.ThrowIfNull(valueFactory); return GetOrAdd(key, k => valueFactory(k, factoryArgument)); }
                        public bool TryUpdate(TKey key, TValue newValue, TValue comparisonValue)
                        {
                            if (!_d.TryGetValue(key, out var v) || !EqualityComparer<TValue>.Default.Equals(v, comparisonValue)) return false;
                            _d[key] = newValue; return true;
                        }
                        public TValue GetOrAdd(TKey key, TValue value) { if (_d.TryGetValue(key, out var v)) return v; _d.Add(key, value); return value; }
                        public TValue GetOrAdd(TKey key, Func<TKey, TValue> valueFactory)
                        {
                            ArgumentNullException.ThrowIfNull(key); ArgumentNullException.ThrowIfNull(valueFactory);
                            if (_d.TryGetValue(key, out var v)) return v;
                            var made = valueFactory(key);
                            return GetOrAdd(key, made);
                        }
                        public TValue AddOrUpdate(TKey key, TValue addValue, Func<TKey, TValue, TValue> updateValueFactory)
                        {
                            ArgumentNullException.ThrowIfNull(key); ArgumentNullException.ThrowIfNull(updateValueFactory);
                            while (true)
                            {
                                if (!_d.TryGetValue(key, out var v)) { if (TryAdd(key, addValue)) return addValue; continue; }
                                var made = updateValueFactory(key, v);
                                if (TryUpdate(key, made, v)) return made;
                            }
                        }
                    }
                }
                """),
            ["ObservableCollection"] = (new[] { "System.Collections.ObjectModel.ObservableCollection<", "System.Collections.ObjectModel.Collection<", "System.Collections.Specialized.NotifyCollectionChanged" }, """
                namespace System.Collections.Specialized
                {
                    public enum NotifyCollectionChangedAction { Add, Remove, Replace, Move, Reset }
                    public class NotifyCollectionChangedEventArgs : EventArgs
                    {
                        public NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction action, int newIndex, int oldIndex) { Action = action; NewStartingIndex = newIndex; OldStartingIndex = oldIndex; }
                        public NotifyCollectionChangedAction Action { get; }
                        public int NewStartingIndex { get; }
                        public int OldStartingIndex { get; }
                    }
                    public delegate void NotifyCollectionChangedEventHandler(object? sender, NotifyCollectionChangedEventArgs e);
                }
                namespace System.Collections.ObjectModel
                {
                    using System.Collections.Specialized;
                    public class Collection<T> : IEnumerable<T>
                    {
                        private readonly List<T> _items = new();
                        public Collection() { }
                        protected List<T> Items => _items;
                        public int Count => _items.Count;
                        public T this[int index] { get => _items[index]; set { if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index), "Index was out of range. Must be non-negative and less than the size of the collection."); SetItem(index, value); } }
                        public void Add(T item) => InsertItem(_items.Count, item);
                        public void Clear() => ClearItems();
                        public bool Contains(T item) => _items.Contains(item);
                        public int IndexOf(T item) => _items.IndexOf(item);
                        public void Insert(int index, T item) { if (index < 0 || index > _items.Count) throw new ArgumentOutOfRangeException(nameof(index), "Index was out of range. Must be non-negative and less than or equal to the size of the collection."); InsertItem(index, item); }
                        public bool Remove(T item) { var index = _items.IndexOf(item); if (index < 0) return false; RemoveItem(index); return true; }
                        public void RemoveAt(int index) { if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index), "Index was out of range. Must be non-negative and less than the size of the collection."); RemoveItem(index); }
                        public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();
                        IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
                        protected virtual void ClearItems() => _items.Clear();
                        protected virtual void InsertItem(int index, T item) => _items.Insert(index, item);
                        protected virtual void RemoveItem(int index) => _items.RemoveAt(index);
                        protected virtual void SetItem(int index, T item) => _items[index] = item;
                    }
                    public class ObservableCollection<T> : Collection<T>
                    {
                        public ObservableCollection() { }
                        public ObservableCollection(IEnumerable<T> collection) { ArgumentNullException.ThrowIfNull(collection); foreach (var item in collection) Items.Add(item); }
                        private NotifyCollectionChangedEventHandler? _changed;
                        private int _handlers;
                        private int _telling;
                        public event NotifyCollectionChangedEventHandler? CollectionChanged
                        {
                            add { if (value == null) return; _changed += value; _handlers++; }
                            remove { var before = _changed; _changed -= value; if (before != _changed) _handlers--; }
                        }
                        private void Check() { if (_telling > 0 && _handlers > 1) throw new InvalidOperationException("Cannot change ObservableCollection during a CollectionChanged event."); }
                        private void Raise(NotifyCollectionChangedAction action, int newIndex, int oldIndex)
                        {
                            if (_changed == null) return;
                            _telling++;
                            try { _changed(this, new NotifyCollectionChangedEventArgs(action, newIndex, oldIndex)); }
                            finally { _telling--; }
                        }
                        public void Move(int oldIndex, int newIndex) { Check(); var item = this[oldIndex]; Items.RemoveAt(oldIndex); Items.Insert(newIndex, item); Raise(NotifyCollectionChangedAction.Move, newIndex, oldIndex); }
                        protected override void ClearItems() { Check(); base.ClearItems(); Raise(NotifyCollectionChangedAction.Reset, -1, -1); }
                        protected override void InsertItem(int index, T item) { Check(); base.InsertItem(index, item); Raise(NotifyCollectionChangedAction.Add, index, -1); }
                        protected override void RemoveItem(int index) { Check(); base.RemoveItem(index); Raise(NotifyCollectionChangedAction.Remove, -1, index); }
                        protected override void SetItem(int index, T item) { Check(); base.SetItem(index, item); Raise(NotifyCollectionChangedAction.Replace, index, index); }
                    }
                }
                """),
        };
    }
}
