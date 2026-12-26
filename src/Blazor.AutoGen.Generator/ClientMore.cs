using System.Collections.Generic;

namespace Blazor.AutoGen.Generator
{
    /// <summary>More of the framework's types written again (see ClientFramework): Progress, channels, frozen collections, hashes and secure random numbers.</summary>
    internal static class ClientMore
    {
        internal static readonly Dictionary<string, (string[] Asked, string Code)> Types = new(System.StringComparer.Ordinal)
        {
            ["Progress"] = (new[] { "System.IProgress<", "System.Progress<", "'Progress.ProgressChanged'" }, """
                namespace System
                {
                    public interface IProgress<in T> { void Report(T value); }
                    // (Each value is handled later, in its turn, as a page's or a thread pool's context does.)
                    public class Progress<T> : IProgress<T>
                    {
                        private readonly Action<T>? _handler;
                        public Progress() { }
                        public Progress(Action<T> handler) { ArgumentNullException.ThrowIfNull(handler); _handler = handler; }
                        public event EventHandler<T>? ProgressChanged;
                        protected virtual void OnReport(T value) { if (_handler != null || ProgressChanged != null) Handle(value); }
                        private async void Handle(T value)
                        {
                            await System.Threading.Tasks.Task.Yield();
                            _handler?.Invoke(value);
                            ProgressChanged?.Invoke(this, value);
                        }
                        void IProgress<T>.Report(T value) { OnReport(value); }
                    }
                }
                """),
            ["HashCode"] = (new[] { "System.HashCode'", "System.HashCode.Add", "System.HashCode.ToHashCode" }, """
                namespace System
                {
                    // (What it gives is any number in .NET too, another in each run: the same for the same values here, and as Combine's.)
                    public struct HashCode
                    {
                        private int[]? _added;
                        // (A comparer is here what gives a value's key, the same for equal ones.)
                        [JsTemplate("$hc({0}({1}))")] private static int By<T>(IEqualityComparer<T> comparer, T value) => throw null!;
                        [JsTemplate("$hcMix(...{0})")] private static int Mix(int[] added) => throw null!;
                        public void Add<T>(T value) { _added = [.. _added ?? new int[0], EqualityComparer<T>.Default.GetHashCode(value!)]; }
                        public void Add<T>(T value, IEqualityComparer<T>? comparer) { _added = [.. _added ?? new int[0], value is null ? 0 : comparer is null ? EqualityComparer<T>.Default.GetHashCode(value) : By(comparer, value)]; }
                        public int ToHashCode() => Mix(_added ?? new int[0]);
                        public static int Combine<T1>(T1 value1) => throw null!;
                        public static int Combine<T1, T2>(T1 value1, T2 value2) => throw null!;
                        public static int Combine<T1, T2, T3>(T1 value1, T2 value2, T3 value3) => throw null!;
                        public static int Combine<T1, T2, T3, T4>(T1 value1, T2 value2, T3 value3, T4 value4) => throw null!;
                        public static int Combine<T1, T2, T3, T4, T5>(T1 value1, T2 value2, T3 value3, T4 value4, T5 value5) => throw null!;
                        public static int Combine<T1, T2, T3, T4, T5, T6>(T1 value1, T2 value2, T3 value3, T4 value4, T5 value5, T6 value6) => throw null!;
                        public static int Combine<T1, T2, T3, T4, T5, T6, T7>(T1 value1, T2 value2, T3 value3, T4 value4, T5 value5, T6 value6, T7 value7) => throw null!;
                        public static int Combine<T1, T2, T3, T4, T5, T6, T7, T8>(T1 value1, T2 value2, T3 value3, T4 value4, T5 value5, T6 value6, T7 value7, T8 value8) => throw null!;
                    }
                }
                """),
            // (Gone through in the order the items were given: .NET's order is its own hashing's.)
            ["Frozen"] = (new[] { "System.Collections.Frozen." }, """
                namespace System.Collections.Frozen
                {
                    public static class FrozenDictionary
                    {
                        public static FrozenDictionary<TKey, TValue> ToFrozenDictionary<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>> source, IEqualityComparer<TKey>? comparer = null) where TKey : notnull
                        {
                            ArgumentNullException.ThrowIfNull(source);
                            var all = new Dictionary<TKey, TValue>(comparer);
                            foreach (var pair in source) all[pair.Key] = pair.Value;
                            return new FrozenDictionary<TKey, TValue>(all);
                        }
                        public static FrozenDictionary<TKey, TSource> ToFrozenDictionary<TSource, TKey>(IEnumerable<TSource> source, Func<TSource, TKey> keySelector, IEqualityComparer<TKey>? comparer = null) where TKey : notnull =>
                            new FrozenDictionary<TKey, TSource>(source.ToDictionary(keySelector, comparer));
                        public static FrozenDictionary<TKey, TElement> ToFrozenDictionary<TSource, TKey, TElement>(IEnumerable<TSource> source, Func<TSource, TKey> keySelector, Func<TSource, TElement> elementSelector, IEqualityComparer<TKey>? comparer = null) where TKey : notnull =>
                            new FrozenDictionary<TKey, TElement>(source.ToDictionary(keySelector, elementSelector, comparer));
                    }
                    public class FrozenDictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>> where TKey : notnull
                    {
                        private readonly Dictionary<TKey, TValue> _all;
                        internal FrozenDictionary(Dictionary<TKey, TValue> all) { _all = all; }
                        public static FrozenDictionary<TKey, TValue> Empty => new FrozenDictionary<TKey, TValue>(new Dictionary<TKey, TValue>());
                        public int Count => _all.Count;
                        public TValue this[TKey key] => _all[key];
                        public bool ContainsKey(TKey key) => _all.ContainsKey(key);
                        public bool TryGetValue(TKey key, out TValue value) => _all.TryGetValue(key, out value!);
                        public TValue? GetValueOrDefault(TKey key) => _all.TryGetValue(key, out var value) ? value : default;
                        public TValue GetValueOrDefault(TKey key, TValue defaultValue) => _all.TryGetValue(key, out var value) ? value : defaultValue;
                        public System.Collections.Immutable.ImmutableArray<TKey> Keys => System.Collections.Immutable.ImmutableArray.CreateRange(_all.Keys);
                        public System.Collections.Immutable.ImmutableArray<TValue> Values => System.Collections.Immutable.ImmutableArray.CreateRange(_all.Values);
                        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() { foreach (var p in _all) yield return p; }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                    }
                    public static class FrozenSet
                    {
                        public static FrozenSet<T> ToFrozenSet<T>(IEnumerable<T> source, IEqualityComparer<T>? comparer = null) { ArgumentNullException.ThrowIfNull(source); return new FrozenSet<T>(new HashSet<T>(source, comparer), comparer); }
                        public static FrozenSet<T> Create<T>(ReadOnlySpan<T> source) => new FrozenSet<T>(new HashSet<T>(source.ToArray()));
                        public static FrozenSet<T> Create<T>(params T[] source) => new FrozenSet<T>(new HashSet<T>(source));
                        public static FrozenSet<T> Create<T>(IEqualityComparer<T>? equalityComparer, params T[] source) => new FrozenSet<T>(new HashSet<T>(source, equalityComparer), equalityComparer);
                    }
                    public class FrozenSet<T> : IEnumerable<T>
                    {
                        public System.Collections.Immutable.ImmutableArray<T> Items => System.Collections.Immutable.ImmutableArray.CreateRange(_all);
                        public IEnumerator<T> GetEnumerator() { foreach (var item in _all) yield return item; }
                        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                        private readonly HashSet<T> _all;
                        private readonly IEqualityComparer<T>? _by;
                        private Dictionary<T, T>? _held;
                        internal FrozenSet(HashSet<T> all, IEqualityComparer<T>? by = null) { _all = all; _by = by; }
                        public static FrozenSet<T> Empty => new FrozenSet<T>(new HashSet<T>());
                        public int Count => _all.Count;
                        public bool Contains(T item) => _all.Contains(item);
                        public bool TryGetValue(T equalValue, out T actualValue)
                        {
                            if (equalValue == null) { actualValue = equalValue; return _all.Contains(equalValue); }
                            if (_held == null)
                            {
                                _held = new Dictionary<T, T>(_by);
                                foreach (var item in _all) if (item != null) _held[item] = item;
                            }
                            return _held.TryGetValue(equalValue, out actualValue!);
                        }
                        public bool IsSubsetOf(IEnumerable<T> other) => _all.IsSubsetOf(other);
                        public bool IsProperSubsetOf(IEnumerable<T> other) => _all.IsProperSubsetOf(other);
                        public bool IsSupersetOf(IEnumerable<T> other) => _all.IsSupersetOf(other);
                        public bool IsProperSupersetOf(IEnumerable<T> other) => _all.IsProperSupersetOf(other);
                        public bool Overlaps(IEnumerable<T> other) => _all.Overlaps(other);
                        public bool SetEquals(IEnumerable<T> other) => _all.SetEquals(other);
                    }
                }
                // (Outside a namespace: found before .NET's own of these names.)
                public static class FrozenExtensions
                {
                    public static System.Collections.Frozen.FrozenDictionary<TKey, TValue> ToFrozenDictionary<TKey, TValue>(this IEnumerable<KeyValuePair<TKey, TValue>> source, IEqualityComparer<TKey>? comparer = null) where TKey : notnull =>
                        System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(source, comparer);
                    public static System.Collections.Frozen.FrozenDictionary<TKey, TSource> ToFrozenDictionary<TSource, TKey>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector, IEqualityComparer<TKey>? comparer = null) where TKey : notnull =>
                        System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(source, keySelector, comparer);
                    public static System.Collections.Frozen.FrozenDictionary<TKey, TElement> ToFrozenDictionary<TSource, TKey, TElement>(this IEnumerable<TSource> source, Func<TSource, TKey> keySelector, Func<TSource, TElement> elementSelector, IEqualityComparer<TKey>? comparer = null) where TKey : notnull =>
                        System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(source, keySelector, elementSelector, comparer);
                    public static System.Collections.Frozen.FrozenSet<T> ToFrozenSet<T>(this IEnumerable<T> source, IEqualityComparer<T>? comparer = null) => System.Collections.Frozen.FrozenSet.ToFrozenSet(source, comparer);
                    public static TValue? GetValueOrDefault<TKey, TValue>(this System.Collections.Frozen.FrozenDictionary<TKey, TValue> dictionary, TKey key) where TKey : notnull => dictionary.TryGetValue(key, out var value) ? value : default;
                    public static TValue GetValueOrDefault<TKey, TValue>(this System.Collections.Frozen.FrozenDictionary<TKey, TValue> dictionary, TKey key, TValue defaultValue) where TKey : notnull => dictionary.TryGetValue(key, out var value) ? value : defaultValue;
                }
                """),
            ["Sha256"] = (new[] { "System.Security.Cryptography.SHA256", "System.Security.Cryptography.HMACSHA256" }, """
                namespace System.Security.Cryptography
                {
                    // (Written out: the browser's own, crypto.subtle, is only there on https pages, and only answers later.)
                    public class SHA256 : IDisposable
                    {
                        public const int HashSizeInBits = 256, HashSizeInBytes = 32;
                        private static readonly uint[] _k =
                        {
                            0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5, 0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
                            0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da, 0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
                            0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85, 0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
                            0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3, 0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
                        };
                        private SHA256() { }
                        public static SHA256 Create() => new SHA256();
                        public void Dispose() { }
                        public byte[] ComputeHash(byte[] buffer) { ArgumentNullException.ThrowIfNull(buffer); return Hash(buffer); }
                        public static byte[] HashData(byte[] source) { ArgumentNullException.ThrowIfNull(source); return Hash(source); }
                        public static byte[] HashData(ReadOnlySpan<byte> source) => Hash(source.ToArray());
                        internal static byte[] Hash(byte[] source)
                        {
                            var h = new uint[] { 0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19 };
                            var length = source.Length;
                            var whole = (length + 9 + 63) / 64 * 64;
                            var w = new uint[64];
                            for (var from = 0; from < whole; from += 64)
                            {
                                for (var i = 0; i < 16; i++)
                                {
                                    uint word = 0;
                                    for (var j = 0; j < 4; j++) { var at = from + i * 4 + j; word = word << 8 | (at < length ? (uint)source[at] : at == length ? 0x80u : 0u); }
                                    w[i] = word;
                                }
                                if (from + 64 == whole) { w[14] = (uint)(length >> 29); w[15] = unchecked((uint)length << 3); }
                                for (var i = 16; i < 64; i++)
                                {
                                    uint x = w[i - 15], y = w[i - 2];
                                    w[i] = unchecked(w[i - 16] + ((x >> 7 | x << 25) ^ (x >> 18 | x << 14) ^ x >> 3) + w[i - 7] + ((y >> 17 | y << 15) ^ (y >> 19 | y << 13) ^ y >> 10));
                                }
                                uint a = h[0], b = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], k = h[7];
                                for (var i = 0; i < 64; i++)
                                {
                                    var t1 = unchecked(k + ((e >> 6 | e << 26) ^ (e >> 11 | e << 21) ^ (e >> 25 | e << 7)) + (e & f ^ ~e & g) + _k[i] + w[i]);
                                    var t2 = unchecked(((a >> 2 | a << 30) ^ (a >> 13 | a << 19) ^ (a >> 22 | a << 10)) + (a & b ^ a & c ^ b & c));
                                    k = g; g = f; f = e; e = unchecked(d + t1); d = c; c = b; b = a; a = unchecked(t1 + t2);
                                }
                                h[0] = unchecked(h[0] + a); h[1] = unchecked(h[1] + b); h[2] = unchecked(h[2] + c); h[3] = unchecked(h[3] + d);
                                h[4] = unchecked(h[4] + e); h[5] = unchecked(h[5] + f); h[6] = unchecked(h[6] + g); h[7] = unchecked(h[7] + k);
                            }
                            var result = new byte[32];
                            for (var i = 0; i < 32; i++) result[i] = (byte)(h[i / 4] >> 24 - i % 4 * 8 & 255);
                            return result;
                        }
                    }
                    public class HMACSHA256 : IDisposable
                    {
                        public const int HashSizeInBits = 256, HashSizeInBytes = 32;
                        private readonly byte[] _key;
                        public HMACSHA256(byte[] key) { ArgumentNullException.ThrowIfNull(key); _key = key.ToArray(); }
                        public byte[] ComputeHash(byte[] buffer) { ArgumentNullException.ThrowIfNull(buffer); return Hash(_key, buffer); }
                        public void Dispose() { }
                        public static byte[] HashData(byte[] key, byte[] source) { ArgumentNullException.ThrowIfNull(key); ArgumentNullException.ThrowIfNull(source); return Hash(key, source); }
                        public static byte[] HashData(ReadOnlySpan<byte> key, ReadOnlySpan<byte> source) => Hash(key.ToArray(), source.ToArray());
                        private static byte[] Hash(byte[] key, byte[] source)
                        {
                            if (key.Length > 64) key = SHA256.Hash(key);
                            var inner = new byte[64 + source.Length];
                            var outer = new byte[96];
                            for (var i = 0; i < 64; i++) { var k = i < key.Length ? key[i] : 0; inner[i] = (byte)(k ^ 0x36); outer[i] = (byte)(k ^ 0x5c); }
                            for (var i = 0; i < source.Length; i++) inner[64 + i] = source[i];
                            var hash = SHA256.Hash(inner);
                            for (var i = 0; i < 32; i++) outer[64 + i] = hash[i];
                            return SHA256.Hash(outer);
                        }
                    }
                }
                """),
            ["RandomNumberGenerator"] = (new[] { "System.Security.Cryptography.RandomNumberGenerator" }, """
                namespace System.Security.Cryptography
                {
                    public class RandomNumberGenerator : IDisposable
                    {
                        private RandomNumberGenerator() { }
                        public static RandomNumberGenerator Create() => new RandomNumberGenerator();
                        public void Dispose() { }
                        [JsTemplate("crypto.getRandomValues(new Uint32Array(1))[0]")] private static uint Bits() => throw null!;
                        // (At most 65,536 bytes at a time.)
                        [JsTemplate("[...crypto.getRandomValues(new Uint8Array({0}))]")] private static byte[] Some(int count) => throw null!;
                        public static byte[] GetBytes(int count)
                        {
                            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count), count, "count ('" + count + "') must be a non-negative value.");
                            var all = new byte[count];
                            for (var i = 0; i < count; i += 65536) { var some = Some(Math.Min(count - i, 65536)); for (var j = 0; j < some.Length; j++) all[i + j] = some[j]; }
                            return all;
                        }
                        public void GetBytes(byte[] data) { ArgumentNullException.ThrowIfNull(data); var all = GetBytes(data.Length); for (var i = 0; i < all.Length; i++) data[i] = all[i]; }
                        public static void Fill(Span<byte> data) { var all = GetBytes(data.Length); for (var i = 0; i < all.Length; i++) data[i] = all[i]; }
                        public static int GetInt32(int toExclusive)
                        {
                            if (toExclusive <= 0) throw new ArgumentOutOfRangeException(nameof(toExclusive), toExclusive, "toExclusive ('" + toExclusive + "') must be a non-negative and non-zero value.");
                            return GetInt32(0, toExclusive);
                        }
                        public static int GetInt32(int fromInclusive, int toExclusive)
                        {
                            if (fromInclusive >= toExclusive) throw new ArgumentException("Range of random number does not contain at least one possibility.");
                            var range = unchecked((uint)toExclusive - (uint)fromInclusive - 1);
                            if (range == 0) return fromInclusive;
                            var mask = range;
                            mask |= mask >> 1; mask |= mask >> 2; mask |= mask >> 4; mask |= mask >> 8; mask |= mask >> 16;
                            uint result;
                            do result = mask & Bits(); while (result > range);
                            return unchecked((int)result + fromInclusive);
                        }
                        public static string GetString(ReadOnlySpan<char> choices, int length)
                        {
                            if (choices.IsEmpty) throw new ArgumentException("Span may not be empty.", nameof(choices));
                            if (length < 0) throw new ArgumentOutOfRangeException(nameof(length), length, "length ('" + length + "') must be a non-negative value.");
                            var made = new StringBuilder();
                            for (var i = 0; i < length; i++) made.Append(choices[GetInt32(choices.Length)]);
                            return made.ToString();
                        }
                        public static string GetHexString(int stringLength, bool lowercase = false)
                        {
                            if (stringLength < 0) throw new ArgumentOutOfRangeException("length");
                            return stringLength == 0 ? "" : GetString(lowercase ? "0123456789abcdef" : "0123456789ABCDEF", stringLength);
                        }
                        public static T[] GetItems<T>(ReadOnlySpan<T> choices, int length)
                        {
                            if (choices.IsEmpty) throw new ArgumentException("Span may not be empty.", nameof(choices));
                            if (length < 0) throw new ArgumentOutOfRangeException(nameof(length), length, "length ('" + length + "') must be a non-negative value.");
                            var made = new T[length];
                            for (var i = 0; i < length; i++) made[i] = choices[GetInt32(choices.Length)];
                            return made;
                        }
                        public static void Shuffle<T>(Span<T> values)
                        {
                            for (var i = 0; i < values.Length - 1; i++) { var j = GetInt32(i, values.Length); if (i != j) { var x = values[i]; values[i] = values[j]; values[j] = x; } }
                        }
                    }
                }
                """),
            ["Channels"] = (new[] { "System.Threading.Channels." }, """
                namespace System.Threading.Channels
                {
                    public enum BoundedChannelFullMode { Wait, DropNewest, DropOldest, DropWrite }
                    public class ChannelClosedException : InvalidOperationException
                    {
                        public ChannelClosedException() : base("The channel has been closed.") { }
                        public ChannelClosedException(string? message) : base(message) { }
                        public ChannelClosedException(Exception? innerException) : base("The channel has been closed.", innerException) { }
                        public ChannelClosedException(string? message, Exception? innerException) : base(message, innerException) { }
                    }
                    public abstract class ChannelOptions { public bool SingleWriter { get; set; } public bool SingleReader { get; set; } public bool AllowSynchronousContinuations { get; set; } }
                    public sealed class UnboundedChannelOptions : ChannelOptions { }
                    public sealed class BoundedChannelOptions : ChannelOptions
                    {
                        public BoundedChannelOptions(int capacity) { if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity)); Capacity = capacity; }
                        public int Capacity { get; set; }
                        public BoundedChannelFullMode FullMode { get; set; }
                    }
                    public static class Channel
                    {
                        public static Channel<T> CreateUnbounded<T>() => new Channel<T>(-1, BoundedChannelFullMode.Wait, null);
                        public static Channel<T> CreateUnbounded<T>(UnboundedChannelOptions options) { ArgumentNullException.ThrowIfNull(options); return CreateUnbounded<T>(); }
                        public static Channel<T> CreateBounded<T>(int capacity) { if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity)); return new Channel<T>(capacity, BoundedChannelFullMode.Wait, null); }
                        public static Channel<T> CreateBounded<T>(BoundedChannelOptions options) => CreateBounded<T>(options, null);
                        public static Channel<T> CreateBounded<T>(BoundedChannelOptions options, Action<T>? itemDropped) { ArgumentNullException.ThrowIfNull(options); return new Channel<T>(options.Capacity, options.FullMode, itemDropped); }
                    }
                    public abstract class Channel<TWrite, TRead>
                    {
                        internal Channel(ChannelReader<TRead> reader, ChannelWriter<TWrite> writer) { Reader = reader; Writer = writer; }
                        public ChannelReader<TRead> Reader { get; }
                        public ChannelWriter<TWrite> Writer { get; }
                        public static implicit operator ChannelReader<TRead>(Channel<TWrite, TRead> channel) => channel.Reader;
                        public static implicit operator ChannelWriter<TWrite>(Channel<TWrite, TRead> channel) => channel.Writer;
                    }
                    public class Channel<T> : Channel<T, T>
                    {
                        private Channel(Held<T> held) : base(new ChannelReader<T>(held), new ChannelWriter<T>(held)) { }
                        internal Channel(int capacity, BoundedChannelFullMode mode, Action<T>? dropped) : this(new Held<T>(capacity, mode, dropped)) { }
                    }
                    // Who waits for the channel, in turn, and what's given to them.
                    internal sealed class Waiter<TResult>
                    {
                        public readonly System.Threading.Tasks.TaskCompletionSource<TResult> Turn = new();
                        public async System.Threading.Tasks.ValueTask<TResult> Wait(CancellationToken cancellationToken, Action leave)
                        {
                            if (!cancellationToken.CanBeCanceled) return await Turn.Task;
                            using var stop = cancellationToken.Register(() => { leave(); Turn.TrySetException(new OperationCanceledException()); });
                            return await Turn.Task;
                        }
                    }
                    internal sealed class Held<T>
                    {
                        private readonly int _capacity; private readonly BoundedChannelFullMode _mode; private readonly Action<T>? _dropped;
                        public readonly List<T> Items = new();
                        private readonly List<Waiter<T>> _readers = new();
                        private readonly List<(T Item, Waiter<bool> Waiter)> _writers = new();
                        private readonly List<Waiter<bool>> _toRead = new(), _toWrite = new();
                        public readonly System.Threading.Tasks.TaskCompletionSource<bool> Ended = new();
                        private bool _done; private Exception? _error;
                        public Held(int capacity, BoundedChannelFullMode mode, Action<T>? dropped) { _capacity = capacity; _mode = mode; _dropped = dropped; }
                        private Exception Closed() => _error == null ? new ChannelClosedException() : new ChannelClosedException(_error);
                        private void Tell(List<Waiter<bool>> all) { var told = all.ToList(); all.Clear(); foreach (var x in told) x.Turn.TrySetResult(true); }
                        private void End() { if (!_done || Items.Count > 0) return; if (_error == null) Ended.TrySetResult(true); else Ended.TrySetException(_error); }
                        public bool TryRead(out T item)
                        {
                            if (Items.Count > 0)
                            {
                                item = Items[0]; Items.RemoveAt(0);
                                if (_writers.Count > 0) { var next = _writers[0]; _writers.RemoveAt(0); Items.Add(next.Item); next.Waiter.Turn.TrySetResult(true); }
                                else if (!_done) Tell(_toWrite);
                                End();
                                return true;
                            }
                            if (_writers.Count > 0) { var next = _writers[0]; _writers.RemoveAt(0); item = next.Item; next.Waiter.Turn.TrySetResult(true); return true; }
                            item = default!;
                            return false;
                        }
                        public bool TryWrite(T item)
                        {
                            if (_done) return false;
                            if (_readers.Count > 0) { var reader = _readers[0]; _readers.RemoveAt(0); reader.Turn.TrySetResult(item); return true; }
                            if (_capacity >= 0 && Items.Count >= _capacity)
                            {
                                if (_mode == BoundedChannelFullMode.Wait) return false;
                                if (_mode == BoundedChannelFullMode.DropWrite || _capacity == 0) { _dropped?.Invoke(item); return true; }
                                var at = _mode == BoundedChannelFullMode.DropNewest ? Items.Count - 1 : 0;
                                var old = Items[at]; Items.RemoveAt(at); Items.Add(item);
                                _dropped?.Invoke(old);
                                return true;
                            }
                            Items.Add(item);
                            Tell(_toRead);
                            return true;
                        }
                        public async System.Threading.Tasks.ValueTask<T> Read(CancellationToken cancellationToken)
                        {
                            if (cancellationToken.IsCancellationRequested) throw new System.Threading.Tasks.TaskCanceledException();
                            if (TryRead(out var item)) return item;
                            if (_done) throw Closed();
                            var waiter = new Waiter<T>(); _readers.Add(waiter);
                            Tell(_toWrite);
                            return await waiter.Wait(cancellationToken, () => _readers.Remove(waiter));
                        }
                        public async System.Threading.Tasks.ValueTask<bool> WaitToRead(CancellationToken cancellationToken)
                        {
                            if (cancellationToken.IsCancellationRequested) throw new System.Threading.Tasks.TaskCanceledException();
                            if (Items.Count > 0 || _writers.Count > 0) return true;
                            if (_done) { if (_error != null) throw _error; return false; }
                            var waiter = new Waiter<bool>(); _toRead.Add(waiter);
                            return await waiter.Wait(cancellationToken, () => _toRead.Remove(waiter));
                        }
                        public async System.Threading.Tasks.ValueTask Write(T item, CancellationToken cancellationToken)
                        {
                            if (cancellationToken.IsCancellationRequested) throw new System.Threading.Tasks.TaskCanceledException();
                            if (TryWrite(item)) return;
                            if (_done) throw Closed();
                            var waiter = new Waiter<bool>(); _writers.Add((item, waiter));
                            Tell(_toRead);
                            await waiter.Wait(cancellationToken, () => _writers.RemoveAll(w => ReferenceEquals(w.Waiter, waiter)));
                        }
                        public async System.Threading.Tasks.ValueTask<bool> WaitToWrite(CancellationToken cancellationToken)
                        {
                            if (cancellationToken.IsCancellationRequested) throw new System.Threading.Tasks.TaskCanceledException();
                            if (_done) { if (_error != null) throw _error; return false; }
                            if (_capacity < 0 || Items.Count < _capacity || _mode != BoundedChannelFullMode.Wait || _readers.Count > 0) return true;
                            var waiter = new Waiter<bool>(); _toWrite.Add(waiter);
                            return await waiter.Wait(cancellationToken, () => _toWrite.Remove(waiter));
                        }
                        public bool TryComplete(Exception? error)
                        {
                            if (_done) return false;
                            _done = true; _error = error;
                            End();
                            foreach (var x in _readers.ToList()) x.Turn.TrySetException(Closed());
                            foreach (var x in _writers.ToList()) x.Waiter.Turn.TrySetException(Closed());
                            foreach (var x in _toRead.Concat(_toWrite).ToList()) if (error == null) x.Turn.TrySetResult(false); else x.Turn.TrySetException(error);
                            _readers.Clear(); _writers.Clear(); _toRead.Clear(); _toWrite.Clear();
                            return true;
                        }
                    }
                    public class ChannelReader<T>
                    {
                        private readonly Held<T> _held;
                        internal ChannelReader(Held<T> held) { _held = held; }
                        public System.Threading.Tasks.Task Completion => _held.Ended.Task;
                        public bool CanCount => true;
                        public bool CanPeek => true;
                        public int Count => _held.Items.Count;
                        public bool TryRead(out T item) => _held.TryRead(out item);
                        public bool TryPeek(out T item) { if (_held.Items.Count > 0) { item = _held.Items[0]; return true; } item = default!; return false; }
                        public System.Threading.Tasks.ValueTask<T> ReadAsync(CancellationToken cancellationToken = default) => _held.Read(cancellationToken);
                        public System.Threading.Tasks.ValueTask<bool> WaitToReadAsync(CancellationToken cancellationToken = default) => _held.WaitToRead(cancellationToken);
                        public async IAsyncEnumerable<T> ReadAllAsync(CancellationToken cancellationToken = default) { while (await WaitToReadAsync(cancellationToken)) while (TryRead(out var item)) yield return item; }
                    }
                    public class ChannelWriter<T>
                    {
                        private readonly Held<T> _held;
                        internal ChannelWriter(Held<T> held) { _held = held; }
                        public bool TryWrite(T item) => _held.TryWrite(item);
                        public System.Threading.Tasks.ValueTask WriteAsync(T item, CancellationToken cancellationToken = default) => _held.Write(item, cancellationToken);
                        public System.Threading.Tasks.ValueTask<bool> WaitToWriteAsync(CancellationToken cancellationToken = default) => _held.WaitToWrite(cancellationToken);
                        public bool TryComplete(Exception? error = null) => _held.TryComplete(error);
                        public void Complete(Exception? error = null) { if (!_held.TryComplete(error)) throw new ChannelClosedException(); }
                    }
                }
                """),
        };
    }
}
