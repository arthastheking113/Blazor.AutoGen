namespace Blazor.AutoGen.Generator
{
    // The runtime of what a JavaScript number can't hold: long and ulong (BigInt, wrapped to 64 bits) and decimal ($Dec), by
    // .NET's own steps, exactly. Carried only by scripts that use them, as every helper is.
    internal static class ClientWide
    {
        internal const string Script = """
            // ---- JSON of a base type with [JsonDerivedType]s. types: a type's writer and its discriminator, or its name when it has none
            // here; known: the discriminators and their types' readers.
            const $polyOut = (types, name, base) => v => {
              if (v == null) return v; const [w, d] = types[v[$ty] ?? Object.keys(types)[0]] ?? [];
              if (typeof w !== "function") throw $ex("NotSupportedException", new Error("Runtime type '" + (w ?? v[$ty]) + "' is not supported by polymorphic type '" + base + "'."));
              return d === undefined ? w(v) : { [name]: d, ...w(v) };
            };
            const $polyIn = (known, base, name, lax, type) => (v, p) => {
              if (v === null || typeof v !== "object") return v; const at = Object.keys(v).indexOf(name);
              if (at < 0 && base) return base(v, p);
              if (at < 0 || at > 0 && !base) throw $ex("NotSupportedException", new Error("The JSON payload for polymorphic interface or abstract type '" + type + "' must specify a type discriminator. Path: " + p + "."));
              const d = v[name], json = m => $ex("System.Text.Json.JsonException", new Error(m + " Path: " + p + $pk(name) + ".")), read = known.get(d);
              if (at > 0) throw json("The metadata property is either not supported by the type or is not the first property in the deserialized JSON object.");
              if (typeof d === "number" ? !Number.isInteger(d) : typeof d !== "string") throw json(typeof d === "number" ? "The JSON value could not be converted to " + type + "."
                : "The '$id', '$ref' or '$type' metadata properties must be JSON strings. Current token type is '" + (d === null ? "Null" : d === true ? "True" : d === false ? "False" : Array.isArray(d) ? "StartArray" : "StartObject") + "'.");
              if (read) return read(v, p); if (lax && base) return base(v, p);
              throw $ex("System.Text.Json.JsonException", new Error("Read unrecognized type discriminator id '" + d + "'. Path: " + p + "."));
            };
            const $bytesIn = (v, q) => { if (v == null) return v; try { return $unbase64(typeof v === "string" ? v : "?"); } catch { throw $jsonNull("System.Byte[]", q); } };
            const $bytesOut = v => v == null ? v : $base64(v);
            // ---- types: $as names the type of an object of a hierarchy, $isa tests it; $virtual calls the method its type has.
            const $ty = Symbol("type");
            const $as = (type, o) => { if (o != null) o[$ty] = type; return o; };
            const $client = o => typeof o === "string" ? { [$ty]: o } : o; // (a [Remote] interface's client is only its name)
            // A value held as object: its type, itself, its text (null: none here), what it's compared by, and an enum's underlying type.
            const $bv = Symbol("value");
            const $tx = Symbol("text");
            const $ek = Symbol("equals");
            const $box = (type, v, text, key, under, sent) => { const o = { [$ty]: type, [$bv]: v, [$tx]: text, [$ek]: key, toString: () => $str(o), u: under ?? type, j: sent }; return o; };
            const $kinds = {}; // (by type: the text and the key of objects that became object with what holds them)
            const $know = (kinds, x) => { Object.assign($kinds, kinds); return x; };
            const $says = (o, what, i) => o[what] ?? $kinds[o[$ty]]?.[i];
            const $seen = (type, o, text, key) => { if (o != null) { o[$ty] ??= type; o[$tx] ??= text; o[$ek] ??= key; } return o; };
            const $clr = o => typeof o === "string" ? "System.String" : o[$ty] ?? (o instanceof Error ? $xt(o) : null);
            const $untold = what => $ex("NotSupportedException", new Error("In the browser a list, an array, a delegate or an object seen only as object doesn't say " + what + "; use it as its own type."));
            const $str = (o, inv) => { $self(o); if (typeof o === "string") return o; const text = $says(o, $tx, 0); if (text) return text($bv in o ? o[$bv] : o, inv === true); throw $untold("how it's written"); };
            const $wheld = by => o => { if (o == null || typeof o === "string") return o; const w = by[o[$ty]], held = $bv in Object(o); if (w) return w(held ? o[$bv] : o); if (!held || o[$ty].startsWith("System.ValueTuple")) throw $untold("how it's sent"); return o[$bv]; };
            const $bare = o => o != null && typeof o === "object" && $bv in o ? o.j ? o.j(o[$bv]) : o[$bv] : o;
            const $strs = (o, inv) => o == null ? "" : $str(o, inv);
            // (A cast's message names a nested type without the one it's in.)
            const $inmost = t => t.includes("[") ? t : t.split("+").pop();
            const $unbox = (o, type, under, named) => { if (o == null) throw new Error("Object reference not set to an instance of an object."); if ($bv in Object(o) ? (under ? o.u === under : o[$ty] === type) : o[$ty] === type) return $bv in o ? o[$bv] : o; throw $ex("InvalidCastException", new Error("Unable to cast object of type '" + $inmost($clr(o) ?? o.constructor.name) + "' to type '" + $inmost(named ?? type) + "'.")); };
            const $oeq = (a, b) => { if (a === b || a == null || b == null) return a === b || a == null && b == null; if (typeof a === "string" || typeof b === "string") return false; if (Array.isArray(a) || Array.isArray(b)) return false; const x = $clr(a), y = $clr(b); const key = $says(a, $ek, 1); if (!x || !y || key === undefined) throw $untold("how it's compared"); if (key.eq) return key.eq($bv in a ? a[$bv] : a, b); if (x !== y || key === 0) return false; const p = key($bv in a ? a[$bv] : a), q = key($bv in b ? b[$bv] : b); return p === q || p !== p && q !== q; };
            const $oname = o => { const t = $clr($self(o)); if (!t || t[0] === "\u0001" || t.startsWith("<>f")) throw $untold("its type"); return t.split("[")[0].split(/[.+]/).pop() + (/(\[\])+$/.exec(t)?.[0] ?? ""); };
            const $isc = (o, types, other, text, sure) => { if (o == null) return false; if (typeof o === "string") return text; const t = $clr(o); if (types.includes(t)) return true; if (sure > 1 || sure && (t ? t[0] !== "\u0001" : !(o instanceof Promise || o[Symbol.iterator]))) return false; if (!t || t[0] === "\u0001" || other.includes(t)) throw $untold("its type"); return false; };
            const $isa = (o, types) => o != null && types.includes(o[$ty]);
            // (One that doesn't say its type comes from a project where nothing derives from it: it's the type it's seen as, the first.)
            const $virtual = (methods, o, ...a) => methods[o[$ty] ?? Object.keys(methods)[0]](o, ...a);
            // An exception made here says its type; one the runtime (or the browser) throws is told by its message.
            const $ex = (type, e) => { e.$t = type; return e; };
            const $made = e => { try { Error.captureStackTrace?.(e); } catch { } return e; };
            const $inner = e => $self(e).$i ?? e.$all?.[0] ?? null;
            const $param = e => { const p = $self(e).$p; return p !== void 0 ? p : / \(Parameter '([^']*)'\)/.exec($message(e))?.[1] ?? null; };
            const $manyMsg = (m, all) => (m ?? "One or more errors occurred.") + all.map(e => " (" + $message(e) + ")").join("");
            const $baseError = e => { $self(e); for (let i; (e.$all?.length ?? 1) === 1 && (i = $inner(e)) != null;) e = i; return e; };
            const $xt = e => e?.$t ?? (m => /^Object reference not set/.test(m) ? "NullReferenceException" : /^Value cannot be null/.test(m) ? "ArgumentNullException" : /^Attempted to divide by zero/.test(m) ? "DivideByZeroException"
              : /^Index was outside the bounds of the array/.test(m) ? "IndexOutOfRangeException" : /^The given key '[^]*' was not present in the dictionary/.test(m) ? "System.Collections.Generic.KeyNotFoundException"
              : /^(The input string '[^]*' was not in a correct format|Input string was not in a correct format|String '[^]*' (was not recognized as a valid|contains parts which)|Format specifier '|Cannot find a matching quote|The UTC representation|The DateTime represented by the string|DateTime pattern ')/.test(m) ? "FormatException"
              : /^(Value was either too large or too small|Arithmetic operation resulted in an overflow|Negating the minimum value|TimeSpan overflowed|The duration cannot be returned)/.test(m) ? "OverflowException"
              : /^(The JSON value could not be converted|JSON deserialization for type)/.test(m) || e instanceof SyntaxError ? "System.Text.Json.JsonException" : /^(Sequence contains|Collection was modified|Nullable object must have a value|Queue empty|Stack empty|Each parameter in the deserialization)/.test(m) ? "InvalidOperationException"
              : /^Non-exhaustive switch expression/.test(m) ? "System.Runtime.CompilerServices.SwitchExpressionException" : /^(HTTP \d+$|Failed to fetch|NetworkError|Load failed)/.test(m) ? "System.Net.Http.HttpRequestException"
              : /^(An item with the same key|Offset and length were out of bounds|'[^]*' cannot be greater than|\.NET number values|TimeSpan does not accept|The string being searched|String cannot be of zero length|Must specify valid information|Delegate to an instance method|Requested value '|The value cannot be an empty string|Value of flags)/.test(m) || /\(Parameter '(options|oldValue|offset)'\)$/.test(m) && !/^(Offset must be within|The UTC time)/.test(m) ? "ArgumentException"
              : /\(Parameter '\w*'\)/.test(m) || /un-representable DateTime/.test(m) ? "ArgumentOutOfRangeException" : "Exception")($message(e) ?? "");
            const $isx = (e, types) => types.includes($xt(e));
            // ---- text by a culture's rules, which are ICU's in .NET and in Intl. how: 0 the browser's language, 1 ignoring case, 2 and 3 the invariant
            // culture's (the root order, which English has).
            const $colls = [];
            const $coll = how => $colls[how] ??= new Intl.Collator(how & 2 ? "en" : void 0, how & 1 ? { sensitivity: "accent" } : {});
            // (Ignoring case, .NET still tells hiragana from katakana, and wide letters from narrow ones, which ICU ignores with it.)
            const $wide = /[\u3000-\u30ff\uff00-\uffee]/;
            const $cmp = (a, b, how) => how & 1 && ($wide.test(a) || $wide.test(b)) ? $kana(a, b, how) : $coll(how).compare(a, b);
            // (To .NET a katakana letter is one of its own, after its hiragana, and a wide or narrow letter after the usual one.)
            const $folds = s => (s.match(/[^][\p{M}\uff9e\uff9f]*/gu) ?? []).map(x => { const y = x.normalize("NFKC"), z = y.replace(/[\u30a1-\u30f6]/g, c => String.fromCharCode(c.charCodeAt(0) - 96)); return [z, (/[\u30a1\u30a3\u30a5\u30a7\u30a9\u30c3\u30e3\u30e5\u30e7\u30ee]/.test(y) ? 3 : /[\u30f5\u30f6]/.test(y) ? 0.5 : y !== z ? 1 : 0) + (y !== x.normalize("NFC") && /^[\uff00-\uffee]/.test(x))]; });
            const $kana = (a, b, how) => {
              const x = $folds(a), y = $folds(b), base = $colls[how + 4] ??= new Intl.Collator(how & 2 ? "en" : void 0, { sensitivity: "base" }), text = (l, n) => l.slice(0, n).map(p => p[0]).join("");
              for (let i = 0; i < x.length && i < y.length; i++) if (x[i][1] !== y[i][1]) return base.compare(text(x, i + 1), text(y, i + 1)) || x[i][1] - y[i][1];
              return $coll(how).compare(text(x), text(y));
            };
            const $collate = (a, b, how = 0) => a == null || b == null ? (b == null) - (a == null) : a === b ? 0 : Math.sign($cmp(a, b, how));
            // A StringComparison known only when it runs.
            const $oneOf = c => { if (c >= 0 && c < 6) return c; throw $ex("ArgumentException", new Error("The string comparison type passed in is currently not supported. (Parameter 'comparisonType')")); };
            // IndexOf (0), LastIndexOf (1), StartsWith (2) and EndsWith (3): a match is a slice the culture finds equal; it neither starts nor
            // ends before an accent of the letter before, and starts after what it ignores (a soft hyphen).
            const $cfind = (s, v, way, how, from) => {
              const l = s.length; $notNull(v, "value"); const eq = (x, y) => $cmp(x, y, how) === 0;
              if (from !== undefined) { if (from < 0 || from > l) throw new Error("Index was out of range. Must be non-negative and less than or equal to the size of the collection. (Parameter 'startIndex')"); const r = $cfind(s.slice(from), v, way, how); return r < 0 ? r : r + from; }
              if (eq(v, "")) return way > 1 ? true : way ? l : 0;
              const edge = i => i === 0 || i === l || !/^\p{M}/u.test(s.slice(i)), ends = i => { for (let j = i; j <= l; j++) if (edge(j) && eq(s.slice(i, j), v)) return true; return false; };
              if (way === 2) return ends(0);
              if (way === 3) { for (let i = l; i >= 0; i--) if (eq(s.slice(i), v)) return true; return false; }
              for (let i = way ? l : 0; way ? i >= 0 : i <= l; way ? i-- : i++) if (edge(i) && ends(i)) { if (!way) while (i < l && eq(s[i], "") && ends(i + 1)) i++; return i; }
              return -1;
            };
            // ---- a number in a format known only when it runs. how: "d" a double, "f" a float, "m" a decimal, "l" a long, else an int's hex digits.
            const $fmtOf = (v, s, inv, how, text) => {
              if (v == null) return "";
              if (s == null || s === "" || (how === "d" || how === "f") && !Number.isFinite(v)) return text(v, inv);
              const m = /^([A-Za-z])(\d*)$/.exec(s), whole = how === "l" || typeof how === "number", kind = how === "d" || how === "f" ? how : "", no = t => { throw $ex("NotSupportedException", new Error(t)); }, bad = () => { throw $ex("FormatException", new Error("Format specifier was invalid.")); };
              if (!m) return (s.replace(/\\.|'[^']*'|"[^"]*"/g, "").match(/[Ee][+-]?0/g) ?? []).length > 1 ? no("In the browser a format can't write two exponents.") : $custom(v, s, inv, kind);
              const c = m[1], C = c.toUpperCase(), n = m[2] === "" ? null : +m[2];
              if (n > 99) no("In the browser a number is written with up to 99 digits.");
              if (C === "G" || C === "R") {
                if (n || n === 0 && how === "m") return C === "R" && kind ? no("In the browser R takes no digits.") : $ng(v, n || 29, c === "g" || c === "r" ? "e" : "E", inv, kind);
                const t = text(v, inv); return kind && c > "Z" ? t.replace("E", "e") : t;
              }
              if (C === "D" || C === "X" || C === "B") return !whole ? bad() : how !== "l" ? $format(v, C === "X" ? c : C, n ?? 0, inv, how) : C === "D" ? $ldec(v, n ?? 0, inv) : C === "B" ? $lhex(v, n ?? 0, false, 2) : $lhex(v, n ?? 0, c === "X");
              if (C === "C" && !inv) no("A browser's language doesn't say its currency, which .NET's C writes; write the symbol yourself, with N2.");
              if (!"FNPEC".includes(C)) bad();
              return how !== "l" && how !== "m" && (C === "F" || C === "N") && n !== null ? $format(v, C, n, inv, kind ? 0 : how) : $nf(v, C === "E" ? c : C, n ?? -1, inv, kind);
            };
            // ---- long and ulong
            const $big = x => x == null ? x : BigInt(x);
            // A BigInt as the nearest double (by its text: an engine may go through 64 bits), and a whole double as a BigInt.
            const $bn = x => Number(x.toString());
            const $nb = x => { if (Math.abs(x) <= 9007199254740991) return BigInt(x); const [m, e] = $bits(Math.abs(x)), a = m << BigInt(e); return x < 0 ? -a : a; };
            const $l64 = x => BigInt.asIntN(64, x), $u64 = x => BigInt.asUintN(64, x);
            const $lint = (a, b) => { if (b === BigInt(0)) throw new Error("Attempted to divide by zero."); if (b === BigInt(-1) && a === -(BigInt(1) << BigInt(63))) throw new Error("Arithmetic operation resulted in an overflow."); };
            const $ldiv = (a, b) => { $lint(a, b); return a / b; };
            const $lmod = (a, b) => { $lint(a, b); return a % b; };
            const $lsh = (a, n, how, u) => { n = BigInt(n & 63); return how ? how === 2 && !u ? $l64($u64(a) >> n) : a >> n : u ? $u64(a << n) : $l64(a << n); };
            // To an integer of a smaller size (wrapped), to a double and a float (each rounded once), from a double (saturated).
            const $lnum = (x, bits, u) => x == null ? x : Number(u ? BigInt.asUintN(bits, x) : BigInt.asIntN(bits, x));
            const $ldbl = x => x == null ? x : $bn(x);
            const $lflt = x => { if (x == null) return x; const a = x < 0 ? -x : x, l = BigInt(11), k = a >> BigInt(53) ? a >> l << l | (a & BigInt(2047) ? BigInt(1024) : BigInt(0)) : a; return Math.fround($bn(x < 0 ? -k : k)); };
            const $dblL = (x, u) => { if (x == null) return x; if (x !== x) return BigInt(0); const m = BigInt(1) << BigInt(u ? 64 : 63), t = Math.trunc(x); return u && t <= 0 ? BigInt(0) : t >= $bn(m) ? m - BigInt(1) : t <= -$bn(m) ? -m : $nb(t); };
            const $labs = x => { if (x === -(BigInt(1) << BigInt(63))) throw new Error("Negating the minimum value of a twos complement number is invalid."); return x < 0 ? -x : x; };
            const $tooBig = (type, u) => new Error("Value was either too large or too small for " + ({ Byte: "an unsigned byte", SByte: "a signed byte", Char: "a character" }[type] ?? (type[0] === "I" ? "an " : "a ") + type) + ".");
            const $parseLong = (s, inv, u) => {
              if (s == null) throw new Error("Value cannot be null. (Parameter 's')");
              const t = $sign(String(s).replace(/\0+$/, "").replace($ws, ""), $culture(inv));
              if (!/^[+-]?\d+$/.test(t)) throw $bad(s);
              const n = BigInt(t.replace("+", ""));
              if (n !== (u ? $u64(n) : $l64(n))) throw $tooBig(u ? "UInt64" : "Int64");
              return n;
            };
            const $ldec = (x, n, inv) => x == null ? "" : (x < 0 ? $culture(inv).m : "") + (x < 0 ? -x : x).toString().padStart(n, "0");
            const $lhex = (x, n, up, base = 16) => { if (x == null) return ""; const t = $u64(x).toString(base).padStart(n, "0"); return up ? t.toUpperCase() : t; };
            // ---- decimal: m / 10^s, m a BigInt of 96 bits, s from 0 to 28. (n: a zero with a minus sign.)
            const $Dec = class { constructor(m, s, n) { this.m = m; this.s = s; if (n && !m) this.n = 1; } $js() { return $d2dbl(this); } };
            const $dmax = (BigInt(1) << BigInt(96)) - BigInt(1);
            const $p10 = n => BigInt(10) ** BigInt(n);
            const $babs = x => x < 0 ? -x : x;
            // a / b rounded to the nearest, halfway to the even one (a >= 0).
            const $half = (a, b) => { const q = a / b, r = (a % b) * BigInt(2); return r > b || r === b && q % BigInt(2) ? q + BigInt(1) : q; };
            // A result brought into 96 bits and 28 decimals, rounded once.
            const $dfit = (m, s, n) => {
              const neg = m < 0 || !m && n; let a = $babs(m), k = Math.max(0, s - 28);
              if (k || a > $dmax) {
                while (k <= s && $half(a, $p10(k)) > $dmax) k++;
                if (k > s) throw $tooBig("Decimal");
                a = $half(a, $p10(k)); s -= k;
              }
              return new $Dec(neg ? -a : a, s, neg);
            };
            const $dneg = d => d == null ? d : new $Dec(-d.m, d.s, !d.m && !d.n);
            // (A zero's sign, which a double made of it shows: the first one's, turned when they cancel out and that one has more decimals, or is 0 with fewer.)
            const $dadd = (a, b) => { const s = Math.max(a.s, b.s), x = a.m < 0 || !!a.n, y = b.m < 0 || !!b.n; return $dfit(a.m * $p10(s - a.s) + b.m * $p10(s - b.s), s, x !== (x !== y && (a.m ? a.s > b.s : a.s < b.s))); };
            const $dsub = (a, b) => $dadd(a, $dneg(b));
            const $dmul = (a, b) => {
              // .NET has a short way for two of 32 bits, whose zero keeps its scale (and sign); the long one's is a plain 0.
              const m = a.m * b.m, s = a.s + b.s, small = x => $babs(x) >> BigInt(32) === BigInt(0);
              return (small(a.m) && small(b.m) ? s > 47 : !m) ? new $Dec(m * BigInt(0), 0) : $dfit(m, s, (a.m < 0 || !!a.n) !== (b.m < 0 || !!b.n));
            };
            const $ddiv = (a, b) => {
              if (!b.m) throw new Error("Attempted to divide by zero.");
              const neg = (a.m < 0 || !!a.n) !== b.m < 0, d = $babs(b.m); let n = $babs(a.m), s = a.s - b.s;
              if (s < 0) { n *= $p10(-s); s = 0; }
              if (n / d > $dmax) throw $tooBig("Decimal");
              if (n % d) {
                // As many decimals as fit, the last one rounded; then the zeros at the end go.
                let k = 28 - s; while (k > 0 && n * $p10(k) / d > $dmax) k--;
                let q = $half(n * $p10(k), d); s += k;
                if (q > $dmax) { if (!s) throw $tooBig("Decimal"); q = $half(n * $p10(k - 1), d); s--; }
                while (s && !(q % BigInt(10))) { q /= BigInt(10); s--; }
                return new $Dec(neg ? -q : q, s);
              }
              const q = n / d; return new $Dec(neg ? -q : q, s, neg);
            };
            const $drem = (a, b) => {
              if (!b.m) throw new Error("Attempted to divide by zero.");
              const s = Math.max(a.s, b.s), x = a.m * $p10(s - a.s), y = b.m * $p10(s - b.s);
              return $babs(x) < $babs(y) ? a : $dfit(x % y, s);
            };
            const $dcmp = (a, b) => { if (a == null || b == null) return (b == null) - (a == null); const s = Math.max(a.s, b.s), x = a.m * $p10(s - a.s), y = b.m * $p10(s - b.s); return x < y ? -1 : x > y ? 1 : 0; };
            const $deq = (a, b) => a == null || b == null ? a == b : !$dcmp(a, b);
            // Equal ones' one text: without the zeros at the end.
            const $dkey = d => { if (d == null) return null; let m = d.m, s = d.s; while (s && !(m % BigInt(10))) { m /= BigInt(10); s--; } return m + "/" + s; };
            // mode: MidpointRounding's; the scale never grows.
            const $dround = (d, n = 0, mode = 0) => {
              if (d == null) return d;
              if (n < 0 || n > 28) throw new Error("Decimal can only round to between 0 and 28 digits of precision. (Parameter 'decimals')");
              if (d.s <= n) return d;
              const p = $p10(d.s - n), a = $babs(d.m), q = a / p, r = a % p, t = r * BigInt(2), one = BigInt(1), neg = d.m < 0;
              const up = !r ? false : mode === 0 ? t > p || t === p && q % BigInt(2) : mode === 1 ? t >= p : mode === 2 ? false : mode === 3 ? neg : !neg;
              const m = up ? q + one : q; return new $Dec(neg ? -m : m, n, neg || d.n);
            };
            const $dabs = d => new $Dec($babs(d.m), d.s);
            // From an integer, a long or its own text (a constant's); from a double or float (f) by .NET's 15 (or 7) digits.
            const $d = x => { if (x == null) return x; if (typeof x !== "string") return new $Dec(BigInt(x), 0); const [i, f = ""] = x.split("."); return new $Dec(BigInt(i.replace("-", "") + f) * BigInt(x[0] === "-" ? -1 : 1), f.length, x[0] === "-"); };
            const $e10 = n => Number("1e" + n); // (10 ** 23 is another double)
            const $dbl2d = (x, f) => {
              if (x == null) return x;
              const over = () => $tooBig("Decimal"), digits = f ? 7 : 15;
              if (!Number.isFinite(x)) throw over();
              let v = Math.abs(x), e = 0;
              if (v) { e = Math.floor(Math.log2(v)) + 1; if (2 ** (e - 1) > v) e--; else if (2 ** e <= v) e++; }
              if (!v || e < -94) return new $Dec(BigInt(0), 0);
              if (e > 96) throw over();
              let p = digits - 1 - (e * 19728 >> 16);
              if (p >= 0) { p = Math.min(p, 28); v *= $e10(p); } else if (p !== -1 || v >= 10 ** digits) v /= 10 ** -p; else p = 0;
              if (v < 10 ** (digits - 1) && p < 28) { v *= 10; p++; }
              let m = Math.floor(v); const r = v - m;
              if (r > 0.5 || r === 0.5 && m % 2) m++;
              if (!m) return new $Dec(BigInt(0), 0);
              let b = BigInt(m);
              if (p < 0) { b *= $p10(-p); p = 0; if (b > $dmax) throw over(); }
              else for (let k = Math.min(p, digits - 1); k > 0 && !(b % BigInt(10)); k--) { b /= BigInt(10); p--; }
              return new $Dec(x < 0 ? -b : b, p);
            };
            const $d2dbl = d => { if (d == null) return d; const a = $babs(d.m), l = BigInt(64), v = ($bn(a & (BigInt(1) << l) - BigInt(1)) + $bn(a >> l) * 18446744073709551616) / $e10(d.s); return d.m < 0 || d.n ? -v : v; };
            // To an integer: its whole part, which must fit (bits, u: unsigned).
            const $d2int = (d, type, bits, u, big) => { if (d == null) return d; const t = d.m / $p10(d.s); if (t !== (u ? BigInt.asUintN(bits, t) : BigInt.asIntN(bits, t))) throw $tooBig(type); return big ? t : Number(t); };
            const $dtext = d => { const a = $babs(d.m).toString().padStart(d.s + 1, "0"); return d.s ? a.slice(0, -d.s) + "." + a.slice(-d.s) : a; };
            const $numD = (d, inv) => { if (d == null) return ""; const c = $culture(inv); return (d.m < 0 ? c.m : "") + $dtext(d).replace(".", c.d); };
            const $parseDec = (s, inv) => {
              if (s == null) throw new Error("Value cannot be null. (Parameter 's')");
              const c = $culture(inv); let t = $sign(String(s).replace(/\0+$/, "").replace($ws, ""), c);
              if (/[+-]$/.test(t) && !/^[+-]/.test(t) && [".", c.d, c.g].concat([..."0123456789"]).some(x => t.slice(0, -1).trimEnd().endsWith(x))) t = t.slice(-1) + t.slice(0, -1).replace($ws, "");
              const k = t.indexOf(c.d); let i = k < 0 ? t : t.slice(0, k); const f = k < 0 ? "" : t.slice(k + c.d.length);
              if (c.d !== "." && c.g !== "." && t.includes(".") || i.replace(/^[+-]/, "").startsWith(c.g)) throw $bad(s);
              i = i.split(c.g).join(""); if (c.g === "\u00a0") i = i.replace(/(\d) /g, "$1");
              if (!/^[+-]?\d*$/.test(i) || !/^\d*$/.test(f) || !/\d/.test(i + f)) throw $bad(s);
              const neg = i[0] === "-"; return $dfit(BigInt((i.replace(/^[+-]/, "") + f) || "0") * BigInt(neg ? -1 : 1), f.length, neg);
            };
            const $clampW = (x, a, b, cmp, text) => { if (cmp(a, b) > 0) throw new Error("'" + text(a) + "' cannot be greater than " + text(b) + "."); return cmp(x, a) < 0 ? a : cmp(x, b) > 0 ? b : x; };
            // ---- any standard or custom format, of any number
            // A number as a whole one of decimals: { a / 10^s }, exactly, and its sign. k: "d" a double, "f" a float; else an integer, a long or a decimal.
            const $parts = (x, k) => {
              if (x instanceof $Dec) return [$babs(x.m), x.s, x.m < 0];
              if (typeof x === "bigint" || !k) return [$babs(BigInt(x)), 0, x < 0];
              const neg = x < 0 || Object.is(x, -0); if (!x) return [BigInt(0), 0, neg];
              const [m, e] = $bits(Math.abs(x)); return e >= 0 ? [m << BigInt(e), 0, neg] : [m * BigInt(5) ** BigInt(-e), -e, neg];
            };
            // a without its last n digits (n below 0: with zeros added), rounded: a double's and a float's tie to even, any other's up.
            const $cut = (a, n, even) => { if (n <= 0) return a * $p10(-n); const p = $p10(n); return even ? $half(a, p) : a / p + (a % p * BigInt(2) >= p ? BigInt(1) : BigInt(0)); };
            const $digits = inv => inv ? 2 : 3; // of F, N and P when none are given: 2 in the invariant culture, 3 in a language's (ICU's)
            const $percent = inv => {
              if (inv) return (s, m) => m + s + " %";
              let p; try { p = new Intl.NumberFormat(void 0, { style: "percent" }).formatToParts(0.5); } catch (e) { return (s, m) => m + s + " %"; }
              const at = p.findIndex(x => x.type === "percentSign"), n = p.findIndex(x => x.type === "integer"), mark = p[at + 1]?.type === "literal" && /^[\u061c\u200e\u200f]$/.test(p[at + 1].value) ? p[at + 1].value : "";
              const sign = p[at].value + mark, gap = p.some((x, i) => x.type === "literal" && i > Math.min(at, n) && i < Math.max(at, n)) ? " " : "";
              return (s, m) => at > n ? m + s + gap + sign : m + sign + gap + s;
            };
            const $nf = (x, f, n, inv, k) => f === "E" || f === "e" ? $nfe(x, f, n, inv, k) : $nfx(x, f, n, inv, k, f === "P" ? $percent : void 0);
            const $nan = (x, c) => Number.isNaN(x) ? c.nan : (x < 0 ? c.m : "") + c.inf;
            const $nfe = (x, f, n, inv, k) => {
              if (x == null) return "";
              const c = $culture(inv), real = k === "d" || k === "f"; if (real && !Number.isFinite(x)) return $nan(x, c); if (n < 0) n = 6;
              const [a, s, neg0] = $parts(x, k); let len = a ? a.toString().length : 0, q = $cut(a, len - n - 1, real), e = a ? len - 1 - s : 0;
              if (q.toString().length > n + 1 && a) { q /= BigInt(10); e++; }
              const t = q.toString().padStart(n + 1, "0");
              return (neg0 && (a || real) ? c.m : "") + t[0] + (n ? c.d + t.slice(1) : "") + f + (e < 0 ? c.m : c.p) + String(Math.abs(e)).padStart(3, "0");
            };
            // (F, N and C; p: $percent for P.)
            const $nfx = (x, f, n, inv, k, p) => {
              if (x == null) return "";
              const c = $culture(inv), real = k === "d" || k === "f"; if (real && !Number.isFinite(x)) return $nan(x, c); if (n < 0) n = f === "C" ? 2 : $digits(inv);
              const [a, s, neg0] = $parts(x, k), q = $cut(a, s - n - (p ? 2 : 0), real), neg = neg0 && (real || q > 0), t = q.toString().padStart(n + 1, "0"), i = n ? t.slice(0, -n) : t;
              const body = (f === "F" ? i : $group(i, c)) + (n ? c.d + t.slice(-n) : "");
              return p ? p(inv)(body, neg ? c.m : "") : f === "C" ? neg ? "(\u00a4" + body + ")" : "\u00a4" + body : (neg ? c.m : "") + body;
            };
            // G with n digits: the shorter of the plain and the scientific form (e: how to write its E).
            const $ng = (x, n, e, inv, k) => {
              const c = $culture(inv), m = /^(-?)(\d)\.?(\d*)E(.)(\d+)$/.exec($nf(x, "E", n - 1, true, k)); if (!m) return $nf(x, "E", 0, inv, k);
              const d = (m[2] + m[3]).replace(/0+$/, ""), p = m[4] === "-" ? -m[5] : +m[5], sep = (a, b) => a + (b && c.d + b);
              return (m[1] && c.m) + (p >= n || p < -4 ? sep(d[0], d.slice(1)) + e + (p < 0 ? c.m : c.p) + $pad2(Math.abs(p)) : p < 0 ? sep("0", "0".repeat(-p - 1) + d) : sep(d.slice(0, p + 1).padEnd(p + 1, "0"), d.slice(p + 1)));
            };
            // A custom format ("#,##0.00;(0)"), by .NET's steps (NumberToStringFormat): its section for the value, the places its 0s and
            // #s give, the value rounded to them, then what it says written in turn.
            const $custom = (x, format, inv, k) => {
              if (x == null) return "";
              const c = $culture(inv), real = k === "d" || k === "f";
              if (real && !Number.isFinite(x)) return Number.isNaN(x) ? c.nan : (x < 0 ? c.m : "") + c.inf;
              let [a, s, neg] = $parts(x, k);
              if (real && a) { const n = a.toString().length - (k === "f" ? 7 : 15); if (n > 0) { a = $cut(a, n, true); s -= n; } }
              const sections = []; { let at = 0, i = 0; for (; i < format.length; i++) { const h = format[i]; if (h === "\\") i++; else if (h === "'" || h === "\"") { while (++i < format.length && format[i] !== h); } else if (h === ";") { sections.push(format.slice(at, i)); at = i + 1; } } sections.push(format.slice(at)); }
              const pick = n => sections[n] ? n : 0;
              let dig = a.toString().replace(/0+$/, ""), scale = a ? a.toString().length - s : 0, part = pick(!a ? 2 : neg ? 1 : 0), p, count, point, first, last, commas, science, shift;
              for (;;) {
                p = sections[part]; count = 0; point = -1; first = Infinity; last = 0; commas = false; science = false; shift = 0; let comma = -1, commaCount = 0;
                for (let i = 0; i < p.length; i++) {
                  const h = p[i];
                  if (h === "#") count++; else if (h === "0") { if (first === Infinity) first = count; count++; last = count; }
                  else if (h === ".") { if (point < 0) point = count; }
                  else if (h === ",") { if (count > 0 && point < 0) { if (comma >= 0) { if (comma === count) { commaCount++; continue; } commas = true; } comma = count; commaCount = 1; } }
                  else if (h === "%") shift += 2; else if (h === "\u2030") shift += 3;
                  else if (h === "'" || h === "\"") { while (++i < p.length && p[i] !== h); }
                  else if (h === "\\") i++;
                  else if (/[Ee]/.test(h) && /^[+-]?0/.test(p.slice(i + 1))) { while (p[++i + 1] === "0"); science = true; }
                }
                if (point < 0) point = count;
                if (comma >= 0) { if (comma === point) shift -= commaCount * 3; else commas = true; }
                if (!dig) { if (!real) neg = false; scale = 0; break; }
                scale += shift;
                const keep = science ? count : scale + count - point;
                if (keep < dig.length) {
                  if (keep < 0) dig = ""; else { const up = dig[keep] >= "5"; dig = dig.slice(0, keep); if (up) { const t = (BigInt(dig || "0") + BigInt(1)).toString().padStart(dig.length, "0"); if (t.length > dig.length) scale++; dig = t; } dig = dig.replace(/0+$/, ""); }
                  if (!dig) { if (!real) neg = false; scale = 0; }
                }
                if (dig) break;
                const zero = pick(2); if (zero === part) break;
                part = zero; a = BigInt(0);
              }
              first = first < point ? point - first : 0; last = last > point ? point - last : 0;
              let place = science ? point : Math.max(scale, point), adjust = science ? 0 : scale - point, cur = 0, out = "", dotted = false, exp = science;
              const [g1, g2 = g1] = commas ? ($group("1", c), c.gs) : [0];
              const mark = () => { const n = place - 1; if (commas && n > 0 && (n === g1 || n > g1 && (n - g1) % g2 === 0)) out += c.g; };
              if (commas && !c.gs) $group("1234", c);
              if (neg && part === 0 && scale !== 0) out += c.m;
              for (let i = 0; i < p.length; i++) {
                const h = p[i];
                if (adjust > 0 && /[#0.]/.test(h)) while (adjust > 0) { out += dig[cur] ?? "0"; cur++; mark(); place--; adjust--; }
                if (h === "#" || h === "0") {
                  let w; if (adjust < 0) { adjust++; w = place <= first ? "0" : ""; } else if (cur < dig.length) w = dig[cur++]; else w = place > last ? "0" : "";
                  if (w) { out += w; mark(); } place--;
                } else if (h === ".") { if (place !== 0 || dotted) continue; if (last < 0 || point < count && cur < dig.length) { out += c.d; dotted = true; } }
                else if (h === "\u2030") out += !inv && $percent(false)("", "").includes("\u066a") ? "\u0609" : h; else if (h === "%") out += inv ? "%" : $percent(false)("", "").trim();
                else if (h === ",") continue;
                else if (h === "'" || h === "\"") { while (++i < p.length && p[i] !== h) out += p[i]; }
                else if (h === "\\") { if (++i < p.length) out += p[i]; }
                else if (/[Ee]/.test(h)) {
                  const m = /^([+-]?)(0+)/.exec(p.slice(i + 1));
                  if (!exp || !m) { out += h; continue; }
                  const e = dig ? scale - point : 0; out += h + (e < 0 ? c.m : m[1] === "+" ? c.p : "") + String(Math.abs(e)).padStart(Math.min(m[2].length, 10), "0"); i += m[0].length; exp = false;
                } else out += h;
              }
              return neg && part === 0 && scale === 0 && out ? c.m + out : out;
            };
            // ---- everyday members
            const $strInsert = (s, i, t) => { $notNull(t, "value"); if (i < 0 || i > s.length) throw $past("startIndex", i >>> 0, s.length); return s.slice(0, i) + t + s.slice(i); };
            const $past = (p, v, max) => new Error(p + " ('" + $numI(v) + "') must be less than or equal to '" + $numI(max) + "'. (Parameter '" + p + "')\nActual value was " + $numI(v) + ".");
            const $target = o => { if (o == null) throw new Error("Delegate to an instance method cannot have null 'this'."); return o; };
            // A type's static fields, made in their order when one is first read: rows of [name, zero, make]. What one of them throws, each read
            // throws; one without an initializer keeps what the others' may have put there. (Another class's script may know of others: they're made when it asks.)
            // (With values that run nothing: none can fail, or ask for another.)
            const $statics = (key, to, slot, rows) => { const r = ($B.$s ??= {})[key] ??= { v: { __proto__: null }, n: 0 }; for (const [x, v, make] of rows()) if (!(x in r.v)) r.v[x] = make ? make() : v; return to[slot] = r.v; };
            const $static = (key, type, to, slot, rows, last) => {
              const all = $B.$s ??= {}, r = all[key] ??= { v: { __proto__: null }, n: 0 }; if (r.e) throw r.e;
              const todo = rows().filter(([x]) => !(x in r.v)); for (const [x, zero] of todo) r.v[x] = zero;
              r.n++;
              try { for (const [x, , make] of todo) if (make) r.v[x] = make(); if (last && !r.c && r.n === 1) { r.c = 1; to[slot] = r.v; last(); } }
              catch (e) { to[slot] = void 0; throw r.e = $ex("TypeInitializationException", Object.assign(new Error("The type initializer for '" + type + "' threw an exception."), { $i: $nre(e) })); }
              finally { r.n--; }
              if (!r.n) to[slot] = r.v; return r.v;
            };
            // An object's method as a function: one for each, however often it's named.
            const $handlers = new WeakMap();
            const $handler = (o, key, f) => { let all = $handlers.get(o); if (!all) $handlers.set(o, all = {}); return all[key] ??= f; };
            // Delegates: a + b calls both, and is a function that knows which ($fs); a - b leaves out the last b in a.
            const $noArgs = {};
            const $calls = f => f.$fs ?? [f];
            const $many = fs => fs.length === 1 ? fs[0] : Object.assign((...a) => { let r; for (const f of fs) r = f(...a); return r; }, { $fs: fs });
            const $both = (a, b) => a == null ? b ?? null : b == null ? a : $many([...$calls(a), ...$calls(b)]);
            const $less = (a, b) => {
              if (a == null || b == null) return a ?? null;
              const all = $calls(a), out = $calls(b);
              for (let i = all.length - out.length; i >= 0; i--) if (out.every((f, j) => all[i + j] === f)) return all.length === out.length ? null : $many([...all.slice(0, i), ...all.slice(i + out.length)]);
              return a;
            };
            // An IEnumerator<T> over a sequence; and a sequence that runs one.
            const $En = class {
              constructor(s) { this.s = s; this.$cur = void 0; }
              $move() { if (this.d) return false; const r = (this.i ??= $each($chars(this.s))[Symbol.iterator]()).next(); this.d = r.done; this.$cur = r.done ? void 0 : r.value; return !r.done; }
              $end() { this.d = true; this.i?.return?.(); }
            };
            const $iterate = function* (e, move = x => x.$move(), cur = x => x.$cur, end = x => x.$end?.()) { try { while (move(e)) yield cur(e); } finally { end(e); } };
            // Equality by code of the app's: see OwnEquality.
            const $uniq = (hash, same) => { const seen = new Map(); let n = 0; return v => { if (v == null) return null; const h = hash(v); let all = seen.get(h); if (!all) seen.set(h, all = []); for (const [x, k] of all) if (x === v || same(x, v)) return k; const k = "#" + ++n; all.push([v, k]); return k; }; };
            const $hc = v => { if (v == null) return 0; if (typeof v === "number" && (v | 0) === v) return v; let h = 17; for (const c of String(v)) h = Math.imul(h, 31) + c.codePointAt(0) | 0; return h; };
            const $hcReal = v => { if (v == null) return 0; const d = new DataView(new ArrayBuffer(8)); d.setFloat64(0, v === 0 ? 0 : v); return d.getInt32(0) ^ (v !== v ? 0 : d.getInt32(4)); };
            const $hcTicks = v => Number(BigInt.asIntN(32, v ^ v >> 32n));
            const $hcTime = v => v == null ? 0 : typeof v === "number" ? v : $hcTicks(typeof v === "bigint" ? v : v.t ?? v.u);
            const $hcDec = d => { if (d == null || !d.m) return 0; let m = d.m < 0n ? -d.m : d.m, s = d.s; while (s && !(m % 10n)) { m /= 10n; s--; } return Number(BigInt.asIntN(32, m ^ m >> 32n ^ m >> 64n ^ BigInt((d.m < 0n ? 2147483648 : 0) + s * 65536))); };
            const $hcGuid = g => { if (g == null) return 0; const h = g.replaceAll("-", ""), n = (...at) => at.reduce((x, i) => x << 8 | parseInt(h.substr(i * 2, 2), 16), 0); return n(0, 1, 2, 3) ^ n(6, 7, 4, 5) ^ n(11, 10, 9, 8) ^ n(15, 14, 13, 12); };
            const $hcMix = (...all) => all.reduce((h, x) => Math.imul(h ^ x, 16777619) + 374761393 | 0, 5381);
            // Regular expressions (see JsRegex): a class of .NET's as the units of UTF-16 it has, found once; a match with its groups by
            // .NET's numbers; what a replacement's $1 is.
            const $rxSets = new Map();
            const $rxSet = k => {
              if (k === "i") return $turkish() ? "i\\u0130" : "iI\\u0130"; if (k === "I") return $turkish() ? "I\\u0131" : "iI\\u0130";
              let made = $rxSets.get(k); if (made !== void 0) return made;
              const c = k[0].toLowerCase(), of = new RegExp({ d: "\\p{Nd}", w: "[\\p{L}\\p{Mn}\\p{Nd}\\p{Pc}]", b: "[\\p{L}\\p{Mn}\\p{Nd}\\p{Pc}\\u200c\\u200d]", s: "[\\t-\\r\\x85\\p{Z}]" }[c] ?? "\\p{" + k.slice(1) + "}", "u"), not = c !== k[0];
              const hex = n => "\\u" + n.toString(16).padStart(4, "0"); made = "";
              for (let i = 0, from = -1; i <= 65536; i++) { const on = i < 65536 && of.test(String.fromCharCode(i)) !== not; if (on && from < 0) from = i; else if (!on && from >= 0) { made += hex(from) + (i - 1 > from ? "-" + hex(i - 1) : ""); from = -1; } }
              $rxSets.set(k, made); return made;
            };
            const $rxNone = { ok: false, v: "", i: 0, name: "0", g: null, next: () => $rxNone };
            $rxNone.g = [$rxNone];
            const $rxGroup = (g, k) => (typeof k === "number" ? g[k] : g.find(x => x.name === k)) ?? $rxNone;
            const $rxNth = (l, i) => { if (i < 0 || i >= l.length) throw new Error("Specified argument was out of the range of valid values. (Parameter 'i')"); return l[i]; };
            const $rxFill = (m, t) => t.replace(/\$(?:(\d+)|\{([\p{L}\p{Mn}\p{Nd}\p{Pc}]+)\}|([$&`'+_]))/gu, (all, n, name, c) => {
              if (c) return c === "$" ? "$" : c === "&" ? m.v : c === "`" ? m.s.slice(0, m.i) : c === "'" ? m.s.slice(m.i + m.v.length) : c === "_" ? m.s : m.g[m.g.length - 1].v;
              const g = n !== void 0 || /^\d+$/.test(name) ? m.g[+(n ?? name)] : m.g.find(x => x.name === name); return g ? g.v : all;
            });
            const $httpNames = { 201: "Created", 202: "Accepted", 203: "NonAuthoritativeInformation", 206: "PartialContent", 300: "MultipleChoices", 304: "NotModified", 306: "Unused", 400: "BadRequest", 401: "Unauthorized", 402: "PaymentRequired", 403: "Forbidden", 404: "NotFound", 405: "MethodNotAllowed", 406: "NotAcceptable", 407: "ProxyAuthenticationRequired", 408: "RequestTimeout", 409: "Conflict", 410: "Gone", 411: "LengthRequired", 412: "PreconditionFailed", 413: "RequestEntityTooLarge", 414: "RequestUriTooLong", 415: "UnsupportedMediaType", 416: "RequestedRangeNotSatisfiable", 417: "ExpectationFailed", 421: "MisdirectedRequest", 422: "UnprocessableEntity", 423: "Locked", 424: "FailedDependency", 426: "UpgradeRequired", 428: "PreconditionRequired", 429: "TooManyRequests", 431: "RequestHeaderFieldsTooLarge", 451: "UnavailableForLegalReasons", 500: "InternalServerError", 501: "NotImplemented", 502: "BadGateway", 503: "ServiceUnavailable", 504: "GatewayTimeout", 505: "HttpVersionNotSupported", 506: "VariantAlsoNegotiates", 507: "InsufficientStorage", 508: "LoopDetected", 510: "NotExtended", 511: "NetworkAuthenticationRequired", 200: "OK" };
            const $httpCode = e => { const s = $self(e).$status, c = s === void 0 ? /^HTTP (\d+)$/.exec($message(e))?.[1] : s; return c == null ? null : +c; };
            const $httpError = (m, status) => { const e = $ex("System.Net.Http.HttpRequestException", new Error(m)); e.$status = status; return e; };
            const $query = l => {
              const q = [], add = (k, v) => q.push(k + "=" + $escData(v));
              for (const [k, v, mark] of l) {
                if (!Array.isArray(v)) { if (v != null) add(k, v); continue; }
                for (const x of v) { if (x == null) throw $ex("ArgumentException", new Error("A null item can't be sent in a query string. (Parameter '" + k + "')")); add(k, x); }
                if (mark && !v.length) add(k, "");
              }
              return q.length ? "?" + q.join("&") : "";
            };
            const $segment = (v, k) => {
              if (v == null || v === "" || v === "." || v === ".." || v.includes("/")) throw $ex("ArgumentException", new Error("Route value '" + k + "' can't be null, empty, '.' or '..', or contain '/'; send such values in the query string or body. (Parameter '" + k + "')"));
              return $escData(v);
            };
            // A call of a [Remote] interface's method: what the generated .NET client sends, and its errors.
            const $remoteStop = c => { if (!c) return null; const a = new AbortController(), s = { signal: a.signal, done: () => c.f.delete(f) }, f = () => { s.mid = true; a.abort(); }; if (c.on) a.abort(); else c.f.add(f); return s; };
            // A connection lost: browsers have only words for it, each its own.
            const $lost = type => e => { throw e instanceof TypeError ? $ex(type, e) : e; };
            const $remoteError = (e, c, stop) => c?.on ? $ex("System.Threading.Tasks.TaskCanceledException", new Error(stop?.mid ? "The operation was canceled." : "A task was canceled.")) : e;
            // The services are where the script is: under a prefix too, app.MapGroup("/api").MapRemoteServices().
            const $site = (d => { const s = d?.currentScript?.src, i = s ? s.lastIndexOf("_blazor-autogen/client.js") : -1; return i > 0 && s.startsWith(d.location.origin + "/") ? s.slice(0, i) : null; })(globalThis.document);
            const $remoteSend = async (name, method, url, body, known, stop, file) => {
              const to = url(), init = { method, headers: { "X-Blazor-AutoGen": "1" } }; if (body) { init.body = body(); if (typeof init.body === "string") init.headers["Content-Type"] = "application/json; charset=utf-8"; } if (stop) init.signal = stop.signal;
              const r = await fetch($site ? new URL(to, $site).href : to, init).catch($lost("System.Net.Http.HttpRequestException")), kind = (r.headers.get("content-type") ?? "").split(";")[0].trim().toLowerCase(), code = r.status + " " + ($httpNames[r.status] ?? r.status);
              if (r.ok) { if (kind === "text/html" && !(file && r.headers.get("content-disposition"))) throw $httpError("Remote call " + name + " got " + code + " with " + r.headers.get("content-type").split(";")[0].trim() + ", not JSON, so the request probably didn't reach its remote endpoint: a login page, a fallback page or a proxy answered. Check that the server calls MapRemoteServices() and that the HttpClient's BaseAddress points at it.", r.status); return r; }
              let m = "Remote call " + name + " failed: " + code + ".";
              if (kind === "application/problem+json") {
                let p; try { p = JSON.parse(await r.text()); } catch { }
                const of = k => { let v; for (const x in p ?? {}) if (x.toLowerCase() === k) v = p[x]; return v ?? null; }, d = of("detail"), t = of("title"), x = of("exception");
                if ([d, t, x].every(v => v === null || typeof v === "string")) {
                  if (x !== null && known && Object.hasOwn(known, x)) throw known[x](d ?? "");
                  const s = d ?? t; if (s !== null) m += " " + (s.length > 1000 ? s.slice(0, 1000) + "..." : s);
                }
              }
              throw $httpError(m, r.status);
            };
            const $remote = async (name, method, url, body, known, read, c) => {
              const stop = $remoteStop(c);
              try { const r = await $remoteSend(name, method, url, body, known, stop), t = await r.text().catch($lost("System.Net.Http.HttpRequestException")); if (read) return read(t); } catch (e) { throw $remoteError(e, c, stop); } finally { stop?.done(); }
            };
            // A Stream or a RemoteFile: its bytes, and its name (never a path) and type.
            const $remoteBytes = async (file, name, method, url, body, known, read, c) => {
              const stop = $remoteStop(c);
              try {
                const r = await $remoteSend(name, method, url, body, known, stop, file); if (r.status === 204) return null;
                const bytes = Array.from(new Uint8Array(await r.arrayBuffer().catch($lost("System.Net.Http.HttpRequestException")))); if (!file) return read(bytes);
                const says = r.headers.get("content-disposition") ?? "", star = /filename\*\s*=\s*utf-8'[^']*'([^;\s]+)/i.exec(says), plain = /filename\s*=\s*(?:"((?:\\.|[^"\\])*)"|([^;\s]+))/i.exec(says); let called = null;
                try { called = star ? decodeURIComponent(star[1]) : null; } catch { } called ??= plain ? plain[1]?.replace(/\\(.)/g, "$1") ?? plain[2] : null;
                if (called !== null) { called = called.slice(Math.max(called.lastIndexOf("/"), called.lastIndexOf("\\"), called.lastIndexOf(":")) + 1); if (["", ".", ".."].includes(called)) called = null; }
                const long = r.headers.get("content-encoding") ? null : r.headers.get("content-length");
                return read(bytes, called, r.headers.get("content-type"), long === null ? null : BigInt(long));
              } catch (e) { throw $remoteError(e, c, stop); } finally { stop?.done(); }
            };
            const $form = (files, json) => { const f = new FormData(); f.append("json", json); for (const [k, b] of files) if (b != null) f.append(k, new Blob([Uint8Array.from(b)]), k); return f; };
            // Each item as soon as its text is there. (A request each time it's enumerated, to the address the call made.)
            const $remoteItems = (name, method, url, ...a) => { let to; try { const u = url(); to = () => u; } catch (e) { to = () => { throw e; }; } return { [Symbol.asyncIterator]: () => $remoteRead(name, method, to, ...a) }; };
            const $remoteRead = async function* (name, method, url, body, known, read, c) {
              const stop = $remoteStop(c), bad = () => $ex("System.Text.Json.JsonException", new Error("The text isn't valid JSON.")); let from;
              try {
                from = (await $remoteSend(name, method, url, body, known, stop)).body?.getReader(); if (!from) throw bad(); const text = new TextDecoder();
                let t = "", i = 0, at = 0, depth = 0, quoted = false, ended = false, given = false;
                for (;;) {
                  const { done, value } = await from.read().catch($lost("System.Net.Http.HttpIOException")); t += done ? text.decode() : text.decode(value, { stream: true });
                  for (; i < t.length; i++) {
                    const h = t[i]; let whole = false; // (whole: h is an item's own last character; another ends at what follows it)
                    if (quoted) { if (h === "\\") { if (i + 1 >= t.length) break; i++; continue; } if (h !== "\"") continue; quoted = false; if (depth > 1) continue; whole = true; }
                    else if (h === "\"") { quoted = true; continue; }
                    else if (h === "[" || h === "{") { if (depth++ === 0) at = i + 1; continue; }
                    else if (h === "]" || h === "}") { if (--depth > 1) continue; whole = depth === 1; }
                    else if (depth !== 1 || h !== "," && h.trim()) continue;
                    const item = t.slice(at, whole ? i + 1 : i), some = item.trim() !== "";
                    if (some && given) throw bad();
                    if (some || h === "," && !given) { at = i + (whole ? 1 : 0); given = true; yield read(item); }
                    if (h === "," && !whole) { at = i + 1; given = false; }
                    if (depth === 0) { if (h === "]") ended = true; at = i + 1; }
                  }
                  t = t.slice(at); i -= at; at = 0;
                  if (done) { if (depth === 1 && !given && !quoted && /^(null|true|false)$/.test(t.trim())) yield read(t); if (!ended && (depth || t.trim() !== "null") || ended && t.trim()) throw bad(); return; }
                }
              } catch (e) { throw $remoteError(e, c, from ? null : stop); } finally { stop?.done(); from?.cancel().catch(() => { }); }
            };
            const $rxResult = (m, t) => { if (!$self(m).ok) throw $ex("NotSupportedException", new Error("Result cannot be called on a failed Match.")); return $rxFill(m, t); };
            const $rxs = new Map();
            const $rx = (src, groups, text) => { let r = $rxs.get(src + "\0" + text); if (!r) $rxs.set(src + "\0" + text, r = new $Rx(src, groups, text)); return r; };
            const $Rx = class {
              constructor(src, groups, text) { this.src = src.replace(/\x01(.*?)\x02/g, (_, k) => $rxSet(k)); this.r = new RegExp(this.src, "g"); this.groups = groups; this.text = text; }
              at(s, from) {
                $notNull(s, "input"); this.r.lastIndex = from; const m = this.r.exec(s); if (!m) return $rxNone;
                const made = { ok: true, v: m[0], i: m.index, name: "0", s, g: null, next: () => made.v ? this.at(s, made.i + made.v.length) : made.i < s.length ? this.at(s, made.i + 1) : $rxNone };
                const g = made.g = [made], src = this.src;
                this.groups.forEach(([n, name], k) => { const v = m[k + 1]; g[n] = v === void 0 ? { ok: false, v: "", i: 0, name } : { ok: true, v, name, get i() { const r = new RegExp(src, "dg"); r.lastIndex = made.i; return r.exec(s).indices[k + 1][0]; } }; });
                return made;
              }
              all(s) { const l = []; for (let m = this.at(s, 0); m.ok; m = m.next()) l.push(m); return l; }
              replace(s, by, n = -1) {
                $notNull(s, "input"); $notNull(by, "replacement");
                if (n < -1) throw new Error("Count cannot be less than -1. (Parameter 'count')");
                let out = "", at = 0; for (let m = this.at(s, 0); m.ok && n-- !== 0; m = m.next()) { out += s.slice(at, m.i) + (typeof by === "function" ? by(m) ?? "" : $rxFill(m, by)); at = m.i + m.v.length; }
                return out + s.slice(at);
              }
              split(s, n = 0) {
                $notNull(s, "input"); if (n < 0) throw new Error("Count cannot be less than -1. (Parameter 'count')");
                if (n === 1) return [s]; const l = []; let at = 0, left = n - 1;
                for (let m = this.at(s, 0); m.ok; m = m.next()) { l.push(s.slice(at, m.i)); at = m.i + m.v.length; for (const g of m.g.slice(1)) if (g.ok) l.push(g.v); if (--left === 0) break; }
                l.push(s.slice(at)); return l;
              }
            };
            const $rxEscape = s => $notNull(s, "str").replace(/[\\*+?|{[()^$.# \t\n\f\r]/g, c => "\\" + ({ "\t": "t", "\n": "n", "\f": "f", "\r": "r" }[c] ?? c));
            // Task.WhenAny: the first that finishes, whether it failed or not.
            const $whenAny = ts => {
              const a = [...$notNull(ts, "tasks")];
              if (!a.length) throw new Error("The tasks argument contains no tasks. (Parameter 'tasks')");
              if (a.some(t => t == null)) throw new Error("The tasks argument included a null value. (Parameter 'tasks')");
              const f = a.find(t => $state(t).d); if (f) return $finish(Promise.resolve(), { task: f });
              return new Promise(ok => a.forEach(t => t.then(() => ok({ task: t }), () => ok({ task: t }))));
            };
            const $fillPart = (a, v, i, n) => {
              if (i < 0 || i > $notNull(a, "array").length) throw new Error("Index was out of range. Must be non-negative and less than or equal to the size of the collection. (Parameter 'startIndex')");
              if (n < 0 || i > a.length - n) throw new Error("Count must be positive and count must refer to a location within the string/array/collection. (Parameter 'count')");
              a.fill(v, i, i + n);
            };
            // An Index: a number, ~ of it from the end.
            const $index = (n, end) => { if (n < 0) throw $ex("ArgumentOutOfRangeException", new Error("Non-negative number required. (Parameter 'value')")); return end ? ~n : n; };
            const $ends = i => i < 0 ? [~i, true] : [i, false];
            // Spans and memory: the array itself, or (a part of one) a view that reads and writes it there; of text, a string.
            const $of = Symbol(), $view = (a, i, n, p) => {
              if (!(i >= 0 && n >= 0 && i + n <= a.length)) throw $ex("ArgumentOutOfRangeException", new Error("Specified argument was out of the range of valid values." + (p ? " (Parameter '" + p + "')" : "")));
              if (typeof a === "string") return a.substr(i, n); if (n === a.length) return a;
              if (a[$of]) { i += a[$of].i; a = a[$of].a; } const at = k => typeof k === "string" && /^\d+$/.test(k) ? +k : -1;
              return new Proxy([], {
                get: (_, k) => { const j = at(k); return j >= 0 ? j < n ? a[i + j] : void 0 : k === "length" ? n : k === $of ? { a, i } : Array.prototype[k]; },
                set: (_, k, v) => { if (at(k) >= 0 && at(k) < n) a[i + at(k)] = v; return true; }, has: (_, k) => at(k) >= 0 ? at(k) < n : k in Array.prototype });
            };
            const $viewFrom = (a, i, p) => $view(a, i, a.length - i, p);
            const $viewCut = (a, i, ie, j, je, p) => { const n = a.length; if (ie) i = n - i; if (je) j = n - j; return $view(a, i, j - i, p); };
            const $spanText = s => typeof s === "string" ? s : s.join("");
            const $placed = (a, i) => i < 0 ? a.length - ~i : i;
            const $indexText = i => i < 0 ? "^" + ~i : String(i);
            const $offset = (r, n) => { const i = $placed({ length: n }, r.Start), j = $placed({ length: n }, r.End); if (i < 0 || j > n || i > j) throw new Error("Specified argument was out of the range of valid values. (Parameter 'length')"); return { Item1: i, Item2: j - i }; };
            // TimeSpan.Parse: [-]d, [-][d.]h:m[:s[.f]], [-]d:h:m:s[.f]
            const $tsParse = (s, inv) => {
              $notNull(s, "input");
              const d = $culture(inv).d.replace(/[.*+?^${}()|[\]\\]/g, "\\$&"), bad = $ex("FormatException", new Error("String '" + s + "' was not recognized as a valid TimeSpan."));
              const m = new RegExp("^\\s*(-?)(?:(\\d+)|(?:(\\d+)(\\.|:(?=\\d+:\\d+:\\d+)))?(\\d+):(\\d+)(?::(\\d+)(?:(\\.|" + d + ")(\\d+))?)?)\\s*$").exec(s);
              // (After days with a dot, the fraction's sign is a dot; after days with a colon, the culture's.)
              if (!m || m[8] && (m[4] === "." && m[8] !== "." || m[4] === ":" && m[8] !== $culture(inv).d)) throw bad;
              let [, neg, only, days = only ?? "0", , h = "0", mi = "0", sec = "0", , f = "0"] = m;
              // (24:10:30 has too many hours: it's days, hours and minutes.)
              if (m[3] === undefined && m[7] !== undefined && m[9] === undefined && +h > 23) [days, h, mi, sec] = [h, mi, sec, "0"];
              if (days.replace(/^0+/, "").length > 8 || +days > 10675199 || +h > 23 || +mi > 59 || +sec > 59 || f.length > 7) throw $ex("OverflowException", new Error("The TimeSpan string '" + s + "' could not be parsed because at least one of the numeric components is out of range or contains too many digits."));
              const ticks = ((BigInt(days) * 24n + BigInt(h)) * 60n + BigInt(mi)) * 600000000n + BigInt(sec) * 10000000n + BigInt(f.padEnd(7, "0"));
              if (ticks > 9223372036854775807n + (neg ? 1n : 0n)) throw $ex("OverflowException", new Error("The TimeSpan string '" + s + "' could not be parsed because at least one of the numeric components is out of range or contains too many digits."));
              return neg ? -ticks : ticks;
            };
            // ---- small members (Everyday)
            const $clearArray = (a, zero, i = 0, n = $notNull(a, "array").length) => { if (i < 0 || n < 0 || i > a.length - n) throw new Error("Index was outside the bounds of the array."); for (let k = i; k < i + n; k++) a[k] = zero(); };
            const $toInt32 = x => { let r = Math.round(x); if (Math.abs(x % 1) === 0.5 && r % 2) r--; if (!(r >= -2147483648 && r <= 2147483647)) throw $tooBig("Int32"); return r + 0; };
            const $toChar = n => { if (n < 0 || n > 65535) throw $tooBig("Char"); return String.fromCharCode(n); };
            const $badBase = () => $ex("ArgumentException", new Error("Invalid Base."));
            const $toBase = (n, b, bits) => { if (![2, 8, 10, 16].includes(b)) throw $badBase(); return b === 10 ? String(n) : (n >>> 0).toString(b); };
            const $fromBase = (s, b) => {
              if (![2, 8, 10, 16].includes(b)) throw $badBase();
              if (s == null) return 0;
              if (!s) throw $ex("ArgumentOutOfRangeException", new Error("Specified argument was out of the range of valid values. (Parameter 'Index was out of range. Must be non-negative and less than the size of the collection.')"));
              const neg = s[0] === "-"; if (neg && b !== 10) throw $ex("ArgumentException", new Error("String cannot contain a minus sign if the base is not 10."));
              let at = /^[+-]/.test(s) ? 1 : 0; if (b === 16 && /^0[xX]/.test(s.slice(at))) at += 2;
              const t = new RegExp("^[" + "0123456789abcdef".slice(0, b) + "]*", "i").exec(s.slice(at))[0];
              if (!t) throw $ex("FormatException", new Error("Could not find any recognizable digits."));
              const n = parseInt(t, b); if (n > (b === 10 ? 2147483647 + neg : 4294967295)) throw b === 10 ? $tooBig("Int32") : $ex("OverflowException", new Error("Value was either too large or too small for a UInt32."));
              if (at + t.length < s.length) throw $ex("FormatException", new Error("Additional non-parsable characters are at the end of the string."));
              return neg ? 0 - n : n | 0;
            };
            const $fromHex = s => { $notNull(s, "s"); if (s.length % 2) throw $ex("FormatException", new Error("The input is not a valid hex string as its length is not a multiple of 2.")); if (/[^\da-fA-F]/.test(s)) throw $ex("FormatException", new Error("The input is not a valid hex string as it contains a non-hex character.")); return (s.match(/../g) ?? []).map(x => parseInt(x, 16)); };
            const $parseSmall = (type, lo, hi) => (s, inv) => { let n; try { n = $parseLong(s, inv); } catch (e) { throw /Int64/.test(e.message) ? $tooBig(type) : e; } if (n < lo || n > hi) throw $tooBig(type); return Number(n); };
            const $parseHex = (type, signed, bits, only) => s => {
              if (s == null) throw new Error("Value cannot be null. (Parameter 's')");
              const t = only ? s : s.replace(/\0+$/, "").replace($ws, "");
              if (!/^[\da-fA-F]+$/.test(t)) throw $bad(s);
              const h = t.replace(/^0+(?=.)/, ""); if (h.length > bits / 4) throw $tooBig(type);
              const n = parseInt(h, 16); return signed && n >= 2 ** (bits - 1) ? n - 2 ** bits : n;
            };
            const $enumHex = (n, w) => n == null ? "" : (n >>> 0).toString(16).toUpperCase().padStart(8, "0").slice(-w);
            // A Guid's text in its forms N, D, B and P and X; null when it isn't one.
            const $guidRead = s => {
              if (s == null) return null;
              const x = /^\{0x0*([\da-f]{1,8}),0x0*([\da-f]{1,8}),0x0*([\da-f]{1,8}),\{((?:0x0*[\da-f]{1,2},){7}0x0*[\da-f]{1,2})\}\}$/i.exec(s.replace(/\s/g, ""));
              if (x) { const b = x[4].split(",").map(y => y.slice(2).padStart(2, "0").slice(-2)).join(""); return (x[1].padStart(8, "0") + "-" + x[2].padStart(4, "0").slice(-4) + "-" + x[3].padStart(4, "0").slice(-4) + "-" + b.slice(0, 4) + "-" + b.slice(4)).toLowerCase(); }
              const t = s.replace($ws, ""), m = /^(?:([\da-f]{32})|([\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12})|\{([\da-f-]{36})\}|\(([\da-f-]{36})\))$/i.exec(t), h = m && (m[1] ?? m[2] ?? m[3] ?? m[4]).toLowerCase();
              if (!h || !m[1] && !/^[\da-f]{8}(-[\da-f]{4}){3}-[\da-f]{12}$/.test(h)) return null;
              return m[1] ? h.replace(/^(.{8})(.{4})(.{4})(.{4})(.{12})$/, "$1-$2-$3-$4-$5") : h;
            };
            const $guidParse = (s, p = "input") => {
              $notNull(s, p); const g = $guidRead(s); if (g) return g;
              const t = s.replace($ws, ""), inner = /^[({]/.test(t), d = inner ? t.slice(1, -1) : t;
              throw $ex("FormatException", new Error(!t || !t.includes("-") && !inner && t.length !== 32 ? "Unrecognized Guid format." : t[0] === "{" && !t.includes("-") ? "Expected {0xdddddddd, etc}."
                : !t.includes("-") && !inner ? "Guid string should only contain hexadecimal characters." : t.length !== (inner ? 38 : 36) || inner && t.at(-1) !== (t[0] === "{" ? "}" : ")") ? "Guid should contain 32 digits with 4 dashes (xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx)."
                : /^.{8}-.{4}-.{4}-.{4}-/.test(d) ? "Guid string should only contain hexadecimal characters." : "Dashes are in the wrong position for GUID parsing."));
            };
            const $guidText = (g, f) => { switch ((f || "D").toUpperCase()) { case "D": return g; case "N": return g.replace(/-/g, ""); case "B": return "{" + g + "}"; case "P": return "(" + g + ")"; case "X": { const [a, b, c, d, e] = g.split("-"); return "{0x" + a + ",0x" + b + ",0x" + c + ",{" + (d + e).match(/../g).map(x => "0x" + x).join(",") + "}}"; } } throw $ex("FormatException", new Error("Format string can be only \"D\", \"d\", \"N\", \"n\", \"P\", \"p\", \"B\", \"b\", \"X\" or \"x\".")); };
            // (What a comparison throws in a sort or a binary search is inside another one.)
            const $uncompared = e => $ex("InvalidOperationException", Object.assign(new Error("Failed to compare two elements in the array."), { $i: e }));
            const $search = (a, x, order) => { let lo = 0, hi = a.length - 1; while (lo <= hi) { const i = lo + (hi - lo >> 1); let c; try { c = order(a[i], x); } catch (e) { throw $uncompared(e); } if (c === 0) return i; if (c < 0) lo = i + 1; else hi = i - 1; } return ~lo; };
            // (Of a list or an array: by its indexes, as .NET does, which a change of the list doesn't stop.)
            const $qCut = (l, a, ae, b, be) => $qLazy(() => { const n = l.length, j = be ? n - b : b; let i = Math.max(0, ae ? n - a : a); return { next: () => i < j && i < l.length ? { value: l[i++], done: false } : $qEnd }; });
            const $qTakeRange = (s, a, ae, b, be) => { s = $qSrc(s); if (!ae && !be && a >= b || ae && (a === 0 || be && b >= a)) return []; if (Array.isArray(s)) return $qCut(s, a, ae, b, be); if (!ae) return $qPipe(s, it => { let i = 0; const next = be ? $held(it, b) : () => i++ < b ? it.next() : $qEnd; return () => { while (i < a) { if (it.next().done) { i = b; return $qEnd; } i++; } return next(); }; }); return $qLazy(() => { const l = [...$each(s)], n = l.length, i = Math.max(0, ae ? n - a : a), j = Math.min(n, be ? n - b : b); return l.slice(i, Math.max(i, j))[Symbol.iterator](); }); };
            const $qAtEnd = (s, n, or) => { const l = [...$each($qSrc(s))], i = l.length - n; if (i >= 0 && i < l.length) return l[i]; if (or) return or[0]; throw new Error((Array.isArray(s) ? "Index was out of range. Must be non-negative and less than the size of the collection." : "Specified argument was out of the range of valid values.") + " (Parameter 'index')"); };
            const $chk = (n, lo, hi) => { if (!(n >= lo && n <= hi)) throw new Error("Arithmetic operation resulted in an overflow."); return n + 0; };
            const $chkTo = (x, lo, hi, big) => { if (typeof x === "number") x = Math.trunc(x); if (!(x >= lo && x <= hi)) throw new Error("Arithmetic operation resulted in an overflow."); return big ? BigInt(x) : Number(x) + 0; };
            // An array of more dimensions: its sizes and its items, row by row.
            const $Grid = class {
              constructor(d, a) { this.d = d; this.a = a; }
              get length() { return this.a.length; }
              at(i) { let k = 0; for (let n = 0; n < i.length; n++) { if (i[n] < 0 || i[n] >= this.d[n]) throw new Error("Index was outside the bounds of the array."); k = k * this.d[n] + i[n]; } return k; }
              [Symbol.iterator]() { return this.a[Symbol.iterator](); }
            };
            const $newGrid = (zero, ...d) => { if (d.some(n => n < 0)) throw new Error("Arithmetic operation resulted in an overflow."); return new $Grid(d, Array.from({ length: d.reduce((a, b) => a * b, 1) }, zero)); };
            const $GridRef = class { constructor(g, i) { this.g = g; this.i = i; } get v() { return this.g.a[this.g.at(this.i)]; } set v(x) { this.g.a[this.g.at(this.i)] = x; } };
            const $gridRef = (g, ...i) => new $GridRef(g, i);
            const $gridAt = (g, ...i) => g.a[g.at(i)];
            const $gridPut = (g, ...i) => { const v = i.pop(); g.a[g.at(i)] = v; };
            const $gridSize = (g, n) => { const d = $self(g).d ?? [g.length]; if (n < 0 || n >= d.length) throw new Error("Index was outside the bounds of the array."); return d[n]; };
            // Tasks: an async iterator's sequence, a task ended by hand, cancellation.
            const $later = f => ({ [Symbol.asyncIterator]: f });
            const $failed = e => $settle(Promise.reject($notNull(e, "exception")), { d: 1, e: [e], f: 1 });
            // A task's Status (f: it was told to fail, and isn't cancelled whatever it failed with), Exception, Result and GetResult().
            const $status = t => { const s = $state(t); return !s.d ? 1 : !s.e ? 5 : !s.f && $stopped(s.e[0]) ? 6 : 7; };
            const $stopped = e => /(^|\.)(Task|Operation)CanceledException$/.test(e?.$t);
            const $manyOf = all => Object.assign($ex("AggregateException", new Error($manyMsg(null, all))), { $all: all });
            const $failure = t => $status(t) === 7 ? $manyOf($state(t).e) : null;
            const $noWait = () => $ex("PlatformNotSupportedException", new Error("Cannot wait on monitors on this runtime."));
            const $result = t => { const s = $state(t); if (!s.d) throw $noWait(); if (s.e) throw $manyOf($status(t) === 6 ? [$ex("System.Threading.Tasks.TaskCanceledException", new Error("A task was canceled."))] : s.e); return s.v; };
            const $got = t => { if ($ready(t)) return $w; throw $noWait(); };
            const $Tcs = class {
              constructor() { this.task = $settle(new Promise((y, n) => { this.y = y; this.n = n; }), this.s = {}); }
              end(ok, v, must) { if (this.did) { if (must) throw $ex("InvalidOperationException", new Error("An attempt was made to transition a task to a final state when it had already completed.")); return false; } this.did = true; this.s.d = 1; if (ok) this.y(this.s.v = v); else { this.s.e = [v]; this.s.f = ok === 0; this.n(v); } return true; }
            };
            const $Cts = class {
              constructor(ms) { this.on = false; this.f = new Set(); if (ms !== void 0) this.after(ms); }
              cancel() { if (this.live().on) return; this.on = true; clearTimeout(this.t); for (const f of [...this.f].reverse()) if (this.f.delete(f)) f(); if (this.fail) throw this.fail(); }
              after(ms) { if (ms < -1) throw $ex("ArgumentOutOfRangeException", new Error("Specified argument was out of the range of valid values. (Parameter 'millisecondsDelay')")); clearTimeout(this.live().t); if (ms >= 0 && !this.on) this.t = setTimeout(() => this.cancel(), ms); }
              live() { if (this.gone) throw $ex("ObjectDisposedException", new Error("The CancellationTokenSource has been disposed.")); return this; }
              stop() { clearTimeout(this.t); this.gone = true; }
              $end() { this.stop(); }
              check() { if (this.on) throw $ex("OperationCanceledException", new Error("The operation was canceled.")); }
            };
            const $noToken = new $Cts();
            const $ended = on => { const c = on ? new $Cts() : $noToken; if (on) c.on = true; return c; };
            // What runs when a token is cancelled (the last one asked for first; what they throw, together), and what takes it back.
            const $onCancel = (c, f) => {
              if (c.on) return f(), null;
              const g = () => { try { f(); } catch (e) { const all = [...c.bad ?? [], e]; c.bad = all; c.fail = () => Object.assign($ex("AggregateException", new Error($manyMsg(null, all))), { $all: all }); } };
              c.f.add(g); return () => c.f.delete(g);
            };
            const $linked = tokens => {
              if (!$notNull(tokens, "tokens").length) throw $ex("ArgumentException", new Error("No tokens were supplied."));
              const c = new $Cts(), f = () => c.on || c.cancel();
              for (const t of tokens) if (t.on) { f(); break; } else if (t !== $noToken) t.f.add(f);
              return Object.assign(c, { stop() { for (const t of tokens) t.f.delete(f); clearTimeout(c.t); c.gone = true; } });
            };
            const $tsWait = (t, name, task) => { const ms = Number(t / 10000n); if (ms < -1 || ms > 4294967294) throw $ex("ArgumentOutOfRangeException", new Error((task ? "The value needs to translate in milliseconds to -1 (signifying an infinite timeout), 0, or a positive integer less than or equal to the maximum allowed timer duration." : "Specified argument was out of the range of valid values.") + " (Parameter '" + name + "')")); return ms; };
            const $unescData = s => $notNull(s, "stringToUnescape").replace(/(?:%[0-9a-f]{2})+/gi, run => {
              let made = "";
              next: for (let i = 0; i < run.length;) {
                for (let n = 3; n <= 12 && i + n <= run.length; n += 3) try { made += decodeURIComponent(run.slice(i, i + n)); i += n; continue next; } catch { }
                made += run.slice(i, i + 3); i += 3;
              }
              return made;
            });
            const $htmlEnc = s => s == null ? s : s.replace(/[&<>"'\u00a0-\u00ff]|[\ud800-\udbff][\udc00-\udfff]|[\ud800-\udfff]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;" })[c] ?? (c.length === 1 && c >= "\ud800" ? "\ufffd" : "&#" + c.codePointAt(0) + ";"));
            const $urlEnc = s => s == null ? s : encodeURIComponent(s.replace(/[\ud800-\udbff][\udc00-\udfff]|[\ud800-\udfff]/g, c => c.length > 1 ? c : "\ufffd")).replace(/%20/g, "+").replace(/['~]/g, c => "%" + c.charCodeAt(0).toString(16).toUpperCase());
            const $replaceCi = (s, a, b) => { const up = $ci(s), of = $ci($nonEmpty(a, "oldValue")); let made = "", at = 0; for (let i; (i = up.indexOf(of, at)) >= 0; at = i + of.length) made += s.slice(at, i) + (b ?? ""); return made + s.slice(at); };
            const $gone = () => $ex("System.Threading.Tasks.TaskCanceledException", new Error("A task was canceled."));
            const $canceled = c => { if (!c.on) throw $ex("ArgumentOutOfRangeException", new Error("Specified argument was out of the range of valid values. (Parameter 'cancellationToken')")); return $settle(Promise.reject($gone()), { d: 1, e: [$gone()] }); };
            const $delayed = (ms, c) => c.on ? $settle(Promise.reject($gone()), { d: 1, e: [$gone()] }) : ms === 0 ? $done : $finishes(new Promise((y, n) => {
              const no = () => { clearTimeout(t); n($gone()); };
              let t;
              t = ms < 0 ? 0 : setTimeout(() => { c.f.delete(no); y(); }, ms); c.f.add(no);
            }));
            // (NaN is negative, as .NET's double.NaN and 0.0 / 0.0 are.)
            const $signed = x => !(x > 0 || Object.is(x, 0));
            const $dblBits = (x, b) => { const v = new DataView(new ArrayBuffer(8)); if (b !== void 0) { v.setBigInt64(0, b); return v.getFloat64(0); } v.setFloat64(0, x); return v.getBigInt64(0); };
            const $nextUp = x => !(x < Infinity) ? x : x === 0 ? 5e-324 : $dblBits(0, $dblBits(x) + (x > 0 ? 1n : -1n));
            const $ilogb = x => { if (x === 0) return -2147483648; if (!Number.isFinite(x)) return 2147483647; const small = Math.abs(x) < 2.2250738585072014e-308; return Number($dblBits(small ? x * 2 ** 54 : x) >> 52n & 0x7ffn) - 1023 - (small ? 54 : 0); };
            // (In steps, as .NET's: a result that isn't normal is rounded once.)
            const $scaleb = (x, n) => {
              for (let i = 0; i < 2 && n > 1023; i++) { x *= 2 ** 1023; n -= 1023; }
              for (let i = 0; i < 2 && n < -1022; i++) { x *= 2 ** -969; n += 969; }
              return x * 2 ** Math.max(-1022, Math.min(1023, n));
            };
            const $lines = (s, by) => $self(s).replace(/\r\n|[\n\r\f\u0085\u2028\u2029]/g, () => by);
            const $utf8 = {
              bytes: s => (encodeURIComponent($wstr(s)).match(/%..|[^]/g) ?? []).map(c => c.length > 1 ? parseInt(c.slice(1), 16) : c.charCodeAt()),
              text: b => { try { return decodeURIComponent(b.map(x => "%" + x.toString(16).padStart(2, "0")).join("")); } catch { return new TextDecoder("utf-8", { ignoreBOM: true }).decode(Uint8Array.from(b)); } },
            };
            const $base64 = (b, o) => { const s = btoa($notNull(b, "inArray").map(x => String.fromCharCode(x)).join("")); return o ? s.replace(/.{76}(?=.)/g, "$&\r\n") : s; };
            const $unbase64 = s => {
              const t = $notNull(s, "s").replace(/[ \t\r\n]/g, "");
              if (t.length % 4 || !/^[A-Za-z0-9+/]*={0,2}$/.test(t)) throw $ex("FormatException", new Error("The input is not a valid Base-64 string as it contains a non-base 64 character, more than two padding characters, or an illegal character among the padding characters."));
              return Array.from(atob(t), c => c.charCodeAt());
            };
            // A day's or a month's name (from: the first's number; a 13th month's is empty).
            const $named = (names, n, from, p) => {
              if (n < from || n > (from ? 13 : 6)) throw new Error((from ? "Valid values are between 1 and 13, inclusive." : "Valid values are between Sunday and Saturday, inclusive.") + " (Parameter '" + p + "')\nActual value was " + n + ".");
              return names[n - from] ?? "";
            };
            // Array.Sort(keys, items): the items go where their keys go.
            const $sortKeys = (keys, items, compare) => {
              if (items != null && items.length < keys.length) throw $ex("ArgumentException", new Error("Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection."));
              const both = keys.map((k, i) => ({ k, v: items?.[i] }));
              $sort(both, (a, b) => compare(a.k, b.k), "", true);
              both.forEach((x, i) => { keys[i] = x.k; if (items != null) items[i] = x.v; });
            };
            // Comparers: a and b's order as a function, a StringComparer's with what equal texts share.
            const $scOrdinal = Object.assign((a, b) => $ordinal(a, b), { key: v => v });
            const $scAnyCase = Object.assign((a, b) => $ordinal(a, b, true), { key: v => $ci(v) });
            // (By a culture's rules texts have no key of their own: the first of equal ones is.)
            const $scBy = how => Object.defineProperty((a, b) => $collate(a, b, how), "key", { get: () => $uniq(() => 0, (a, b) => $collate(a, b, how) === 0) });
            const $scKey = c => $notNull(c, "comparer").key;
            const $stat = (get, set) => ({ get v() { return get(); }, set v(x) { set(x); } });
            const $clone = o => Object.defineProperties({}, Object.getOwnPropertyDescriptors(o));
            const $indexed = (get, set, o, ...a) => ({ get v() { return get($self(o), ...a); }, set v(x) { set($self(o), ...a, x); } });
            const $arrCopy = (a, i, b, j, n, each, list) => {
              $notNull(a, "sourceArray"); const bad = m => $ex("ArgumentException", new Error(m)), short = (s, p) => bad(s + " array was not long enough. Check the " + s.toLowerCase() + " index, length, and the array's lower bounds. (Parameter '" + p + "')");
              if (list && a.length - i < n) throw bad("Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.");
              $notNull(b, "destinationArray"); n ??= a.length; $nonNeg(n, "length");
              for (const [x, p] of [[i, "sourceIndex"], [j, "destinationIndex"]]) if (x < 0) throw new Error(p + " ('" + $numI(x) + "') must be greater than or equal to '0'. (Parameter '" + p + "')\nActual value was " + $numI(x) + ".");
              if (i + n > a.length) throw short("Source", "sourceArray"); if (j + n > b.length) throw short("Destination", "destinationArray");
              a.slice(i, i + n).forEach((x, k) => { b[j + k] = each ? each(x) : x; });
            };
            const $random = (r, from, to) => {
              if (from == null) { $nonNeg(to, "maxValue"); from = 0; } if (from > to) throw $ex("ArgumentOutOfRangeException", new Error("'minValue' cannot be greater than maxValue. (Parameter 'minValue')"));
              return from + Math.floor($self(r).random() * (to - from));
            };
            const $resize = (r, n, zero) => { if (n < 0) throw new Error("Non-negative number required. (Parameter 'newSize')"); const a = r.v; if (a?.length !== n) r.v = Array.from({ length: n }, (_, i) => i < a?.length ? a[i] : zero()); };
            const $strRemove = (s, i, n) => {
              if (n === undefined) { if (i < 0 || i > s.length) throw new Error((i < 0 ? "StartIndex cannot be less than zero" : "startIndex cannot be larger than length of string") + ". (Parameter 'startIndex')"); return s.slice(0, i); }
              $nonNeg(n, "count"); $nonNeg(i, "startIndex"); if (n > s.length - i) throw $past("count", n, s.length - i); return s.slice(0, i) + s.slice(i + n);
            };
            const $repeat = (c, n) => c.repeat($nonNeg(n, "count"));
            const $reverse = (l, i, n) => { $rangeArgs(l, i, n); $bump(l).splice(i, n, ...l.slice(i, i + n).reverse()); };
            const $boolOf = s => { const t = String(s).replace(/^[\0\s]+|[\0\s]+$/g, "").toLowerCase(); return t === "true" ? true : t === "false" ? false : null; };
            const $parseBool = s => { const b = $boolOf($notNull(s, "value")); if (b === null) throw new Error("String '" + s + "' was not recognized as a valid Boolean."); return b; };
            const $tryBool = (s, set) => { const b = s == null ? null : $boolOf(s); if (set) set(b === true); return b !== null; };
            const $nonBlank = (s, p) => { if ($notNull(s, p) === "" || $blank(s)) throw new Error("The value cannot be an empty string or composed entirely of whitespace. (Parameter '" + p + "')"); return s; };
            const $throwIf = (how, v, o, p) => {
              if (typeof o === "string" || p === undefined) { p = o; o = undefined; }
              // (how: its name; with the text of a number of another type than int, and what it is: "f" a double, "d" a decimal, "" a long.)
              const [name, write, k] = typeof how === "string" ? [how, $numI] : how, real = k === "f", none = k === "d" ? $d("0") : 0;
              const cmp = (a, b) => k === "d" ? $dcmp(a, b) : real && (a !== a || b !== b) ? (b !== b) - (a !== a) : a < b ? -1 : a > b ? 1 : 0;
              const zero = cmp(v, none) === 0, less = real ? v < 0 || v !== v || Object.is(v, -0) : cmp(v, none) < 0, c = o === undefined ? 0 : cmp(v, o);
              const [bad, text] = { Zero: [zero, "a non-zero value"], Negative: [less, "a non-negative value"], NegativeOrZero: [less || zero, "a non-negative and non-zero value"], Equal: [c === 0, "not be equal to"], NotEqual: [c !== 0, "equal to"],
                GreaterThan: [c > 0, "less than or equal to"], GreaterThanOrEqual: [c >= 0, "less than"], LessThan: [c < 0, "greater than or equal to"], LessThanOrEqual: [c <= 0, "greater than"] }[name];
              if (bad) throw $ex("ArgumentOutOfRangeException", new Error(p + " ('" + write(v) + "') must " + (name === "Equal" ? "" : "be ") + text + (o === undefined ? "" : " '" + write(o) + "'") + ". (Parameter '" + p + "')\nActual value was " + write(v) + "."));
            };
            // An enum's members by name, its type's range and name: a name, several with commas, or a number. (undefined: neither.)
            const $enumOf = ([names, min, max, type], s, ci) => {
              const t = s.trim(); if (!t) throw new Error("Must specify valid information for parsing in the string. (Parameter 'value')");
              if (/^[+-]?\d+$/.test(t)) { const n = Number(t); if (n < min || n > max) throw $tooBig(type); return n + 0; }
              let v = 0;
              for (const part of t.split(",")) { const p = part.trim(), k = Object.keys(names).find(k => k === p || ci && $ci(k) === $ci(p)); if (k === undefined) return; v |= names[k]; }
              return min === 0 ? v >>> 0 : v;
            };
            // An enum JSON has as its names (JsonStringEnumConverter): read, a number too; written, a value without a name as its number.
            const $jvNames = e => (v, k, type, path, min, max) => { if (typeof v !== "string") return $jvInt(v, "e", type, path, min, max); let r; try { r = $enumOf(e, v, true); } catch { } if (r === undefined) throw $jsonNull(type, path); return r; };
            const $wnames = (text, whole) => v => { if (v == null) return v; const s = text(v); return /^[^\p{L}\p{Nl}_]?\d+$/u.test(s) ? whole ? whole(v) : v : s; };
            const $parseEnum = (e, s, ci) => { const v = $enumOf(e, $notNull(s, "value"), ci); if (v === undefined) throw new Error("Requested value '" + s.trimStart() + "' was not found."); return v; };
            const $tryEnum = (e, s, ci, set) => { let v; try { v = s == null ? undefined : $enumOf(e, s, ci); } catch { } if (set) set(v ?? 0); return v !== undefined; };
            // ---- StringBuilder, Queue and Stack (st)
            const $nonNeg = (n, p) => { if (n < 0) throw new Error(p + " ('" + $numI(n) + "') must be a non-negative value. (Parameter '" + p + "')\nActual value was " + $numI(n) + "."); return n; };
            const $Sb = class {
              constructor(s) { this.s = s; }
              add(t) { this.s += t; return this; }
              set(t) { this.s = t; return this; }
              get length() { return this.s.length; }
              set length(n) { if (n < 0) throw new Error("value ('" + $numI(n) + "') must be a non-negative value. (Parameter 'value')\nActual value was " + $numI(n) + "."); this.s = this.s.slice(0, n).padEnd(n, "\0"); }
              insert(i, t) { if (i < 0 || i > this.s.length) throw new Error("Index was out of range. Must be non-negative and less than or equal to the size of the collection. (Parameter 'index')"); this.s = this.s.slice(0, i) + t + this.s.slice(i); return this; }
              remove(i, n) { $nonNeg(n, "length"); $nonNeg(i, "startIndex"); if (n > this.s.length - i) throw new Error("Index was out of range. Must be non-negative and less than or equal to the size of the collection. (Parameter 'length')"); this.s = this.s.slice(0, i) + this.s.slice(i + n); return this; }
              sub(i, n) { return $sub(this.s, i, n); }
              at(i) { if (i < 0 || i >= this.s.length) throw new Error("Index was outside the bounds of the array."); return this.s[i]; }
              put(i, c) { if (i < 0 || i >= this.s.length) throw new Error("Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')"); this.s = this.s.slice(0, i) + c + this.s.slice(i + 1); }
              $js() { return this.s; }
            };
            const $Deque = class {
              constructor(st, items, copy) { this.st = st; this.a = items ? [...items] : []; if (copy) this.a = this.a.map(copy); this.h = 0; this[$ver] = 0; }
              get length() { return this.a.length - this.h; }
              add(x) { this.a.push(x); this[$ver]++; }
              peek() { if (!this.length) throw new Error((this.st ? "Stack" : "Queue") + " empty."); return this.st ? this.a[this.a.length - 1] : this.a[this.h]; }
              take() { const x = this.peek(); this[$ver]++; if (this.st) this.a.pop(); else { this.a[this.h++] = undefined; if (this.h > 32 && this.h * 2 > this.a.length) { this.a = this.a.slice(this.h); this.h = 0; } } return x; }
              tryTake(keep, set, d) { const ok = this.length > 0, x = ok ? keep ? this.peek() : this.take() : d; if (set) set(x); return ok; }
              clear() { this.a = []; this.h = 0; this[$ver]++; }
              $js() { return [...this]; }
              [Symbol.iterator]() { const v = this[$ver]; let i = 0; return { next: () => { if (this[$ver] !== v) throw new Error(this.st ? "Collection was modified after the enumerator was instantiated." : "Collection was modified; enumeration operation may not execute."); return i < this.length ? { value: this.st ? this.a[this.a.length - 1 - i++] : this.a[this.h + i++], done: false } : { value: undefined, done: true }; } }; }
            };
            const $qFromEnd = (s, n, skip) => { s = $qSrc(s); n = Math.max(n, 0); if (Array.isArray(s)) return skip ? $qCut(s, 0, false, n, true) : $qCut(s, n, true, 0, true); return skip ? $qPipe(s, it => $held(it, n)) : n === 0 ? [] : $qLazy(() => { const a = [...$each(s)]; return a.slice(Math.max(a.length - n, 0))[Symbol.iterator](); }); };
            // All but the last n: each is given once n more are read.
            const $held = (it, n) => { const q = []; return () => { for (;;) { const r = it.next(); if (r.done) return $qEnd; q.push(r.value); if (q.length > n) return { value: q.shift(), done: false }; } }; };
            // ---- LINQ's sums, and the order of decimals
            const $dsum = (s, f) => { s = $qSrc(s); if (f !== undefined) $notNull(f, "selector"); let t = $d(0); for (const x of $each(s)) { const v = f === undefined ? x : f(x); if (v != null) t = $dadd(t, v); } return t; };
            const $lsum = (s, f) => { s = $qSrc(s); if (f !== undefined) $notNull(f, "selector"); let t = BigInt(0); for (const x of $each(s)) { const v = f === undefined ? x : f(x); if (v == null) continue; t += v; if (t !== $l64(t)) throw new Error("Arithmetic operation resulted in an overflow."); } return t; };
            // (The average.)
            const $wsum = (s, f, dec, nullable) => {
              s = $qSrc(s); if (f !== undefined) $notNull(f, "selector");
              let t = dec ? $d(0) : BigInt(0), n = 0;
              for (const x of $each(s)) { const v = f === undefined ? x : f(x); if (v == null) continue; n++; if (dec) t = $dadd(t, v); else { t += v; if (t !== $l64(t)) throw new Error("Arithmetic operation resulted in an overflow."); } }
              if (!n) { if (nullable) return null; throw new Error("Sequence contains no elements"); }
              return dec ? $ddiv(t, $d(n)) : $bn(t) / n;
            };
            // ---- JSON: numbers read from their text, and written back as it is
            const $Raw = class { constructor(t) { this.t = t; } toJSON() { return $tag + this.t; } };
            const $tag = "\ue000" + Math.random().toString(36).slice(2) + ":";
            // ($kt marks a key that's a number, which a JavaScript object would move before the others.)
            const $kt = "\ue001" + $tag;
            const $raw = text => JSON.parse(text.replace(/"(\d+)"(?=\s*:)|"(?:[^"\\]|\\.)*"|-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?/g, (t, key) => key ? JSON.stringify($kt + key) : t[0] === "\"" || String(Number(t)) === t ? t : JSON.stringify($tag + t)), (_, v) => typeof v === "string" && v.startsWith($tag) ? new $Raw(v.slice($tag.length)) : v);
            const $rdW = (check, k, type, n, inner, min, max) => { const rd = $rd(check, k, type, n, inner, min, max); return (x, q) => { if (x instanceof $Raw && check !== $jvBig && check !== $jvDec) { if (check && /[^\d-]/.test(x.t) && /^[iue]$/.test(k)) throw $jsonNull(type, q); x = Number(x.t); } return rd(x, q); }; };
            const $jvBig = (v, k, type, path, min, max) => {
              if (v == null) return v;
              const t = v instanceof $Raw ? v.t : typeof v === "string" || typeof v === "number" ? String(v) : "";
              if (!(k === "u" || k === "e" && min === "0" ? /^\d+$/ : /^[+-]?\d+$/).test(t) || k === "e" && typeof v === "string") throw $jsonNull(type, path);
              const n = BigInt(t.replace("+", "")); if (n < BigInt(min) || n > BigInt(max)) throw $jsonNull(type, path);
              return n;
            };
            const $jvDec = (v, k, type, path) => {
              if (v == null) return v;
              const t = v instanceof $Raw ? v.t : typeof v === "string" || typeof v === "number" ? String(v) : "", x = /^([+-]?)(\d*)\.?(\d*)(?:[eE]([+-]?\d+))?$/.exec(t);
              if (!x || !(x[2] + x[3])) throw $jsonNull(type, path);
              const e = Number(x[4] ?? 0) - x[3].length; let m = BigInt(x[2] + x[3]);
              if (e > 0) m = m && e > 40 ? $dmax * BigInt(10) : m * $p10(e);
              try { return m && e < -200 || !m && e < -28 ? new $Dec(BigInt(0), 28) : $dfit(x[1] === "-" ? -m : m, Math.max(0, -e), x[1] === "-"); } catch (_) { throw $jsonNull(type, path); }
            };
            const $wbig = x => x == null ? x : $tag + x;
            const $wdec = d => d == null ? d : $tag + (d.m < 0 ? "-" : "") + $dtext(d);
            const $stringify = (v, n) => JSON.stringify(v, null, n).split("\"" + JSON.stringify($kt).slice(1, -1)).join("\"").split("\"" + JSON.stringify($tag).slice(1, -1)).map((p, i) => i ? p.replace("\"", "") : p).join("");
            // ---- JsonSerializer (see JsonText). Its text, escaped as .NET's encoder does. Half a surrogate pair, which no text has once
            // it's written ($wstr), stands for a + of a number or a time, which .NET doesn't escape.
            const $jsonText = s => s.replace(/\\u([\da-f]{4})|\\"|\\.|[&'+<>`\x7f-\uffff]/g, (m, h) => h === "d800" ? "+" : h ? "\\u" + (/^d[89a-f]/.test(h) ? "FFFD" : h.toUpperCase()) : m === "\\\"" ? "\\u0022" : m[0] === "\\" ? m : "\\u" + m.charCodeAt(0).toString(16).toUpperCase().padStart(4, "0"));
            const $jsonPlus = s => s?.replaceAll("+", "\ud800") ?? null;
            const $jsonReal = text => x => $fin(x) == null ? null : $tag + $jsonPlus(text(x, true));
            // (raw keeps a long's digits; it would take 01, which isn't JSON.)
            const $jsonParse = (s, raw) => { $notNull(s, "json"); try { const v = JSON.parse(s); return raw ? raw(s) : v; } catch { throw $ex("System.Text.Json.JsonException", new Error("The text isn't valid JSON.")); } };
            // A converter of the app's (see JsonConverting): its value's text and path are read; what it wrote is JSON again (plus: see $jsonPlus).
            const $convIn = (read, nullable) => (v, p) => nullable && v == null ? null : read($stringify(v ?? null), p);
            const $convOut = (write, plus, nullable) => v => { if (nullable && v == null) return null; const all = x => typeof x === "string" ? plus ? x : x.replaceAll("\ud800", "+") : x instanceof $Raw ? plus ? new $Raw($jsonPlus(x.t)) : x : Array.isArray(x) ? x.map(all) : x && typeof x === "object" ? Object.fromEntries(Object.entries(x).map(([k, y]) => [k, all(y)])) : x; return all($raw(write(v))); };
            const $jsonStrict = (read, type) => (x, q) => { if (typeof x === "string") throw $jsonNull(type, q); return read(x, q); };
            const $same = x => x;
            // A dictionary as JSON writes it: in its order. text: a key's.
            const $wdict = (write, text) => d => { if (d == null) return d; const o = Object.create(null); for (const p of d) { const k = text ? text(p.key) : $wstr(p.key); o[(/^\d+$/.test(k) ? $kt : "") + k] = write ? write(p.value) : p.value; } return o; };
            // JSON's object read as a dictionary, in its text's order: each value read by read (at its path), each key by key.
            const $hashOf = (read, key, ci, t) => (v, p) => { if (v == null || Array.isArray(v) || typeof v !== "object") return v; const d = new $Hash(ci, 0, t); let at = p; for (const n of Object.keys(v)) { const k = n.startsWith($kt) ? n.slice($kt.length) : n, q = p + $pk(k); if (!key && $wstr(k) !== k) throw $jsonNull("System.String", at); at = q; d.put(key ? key(k, q) : k, read ? read(v[n], q) : v[n], 0); } return d; };
            // A key that's an integer (min to max, big: a long), as .NET reads one from a name.
            const $keyInt = (type, min, max, big) => (k, p) => { const n = /^[+-]?\d+$/.test(k) ? BigInt(k) : null; if (n === null || n < BigInt(min) || n > BigInt(max)) throw $jsonNull(type, p); return big ? n : Number(n); };
            """;
    }
}
