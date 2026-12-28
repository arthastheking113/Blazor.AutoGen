namespace Blazor.AutoGen.Generator
{
    // The runtime of dates and times, in .NET's ticks (100 ns, a BigInt): a TimeSpan and a TimeOnly are their ticks, a DateOnly its
    // day number, a DateTime $Dt (ticks and kind), a DateTimeOffset $Do (its UTC ticks and its offset in minutes). The browser gives
    // the time zone (Date) and, in the current culture, the patterns and names of its language (Intl).
    internal static class ClientDates
    {
        internal const string Script = """
            const $tk = { ms: BigInt(10000), s: BigInt(10000000), m: BigInt(600000000), h: BigInt(36000000000), d: BigInt(864000000000) };
            const $dtMax = BigInt("3155378975999999999"), $dtUnix = BigInt("621355968000000000");
            const $Dt = class { constructor(t, k, a) { this.t = t; this.k = k | 0; if (a) this.a = a; } $js() { return $dtJson(this); } };
            const $Do = class { constructor(u, o) { this.u = u; this.o = o; } $js() { return $doJson(this); } };
            const $leap = y => { if (y < 1 || y > 9999) throw new Error("Year must be between 1 and 9999. (Parameter 'year')"); return y % 4 === 0 && (y % 100 !== 0 || y % 400 === 0); };
            const $dim = (y, m) => { if (m < 1 || m > 12) throw new Error("Month must be between one and twelve. (Parameter 'month')\nActual value was " + $numI(m) + "."); return m === 2 ? $leap(y) ? 29 : 28 : ($leap(y), m === 4 || m === 6 || m === 9 || m === 11 ? 30 : 31); };
            // Days from 0001-01-01, and back: [year, month, day, day of the year].
            const $days = (y, m, d) => { if (y < 1 || y > 9999 || m < 1 || m > 12 || d < 1 || d > $dim(y, m)) throw new Error("Year, Month, and Day parameters describe an un-representable DateTime."); const p = y - 1; let n = p * 365 + Math.floor(p / 4) - Math.floor(p / 100) + Math.floor(p / 400) + d - 1; for (let i = 1; i < m; i++) n += $dim(y, i); return n; };
            const $ymd = n => { let y = Math.floor(n / 365.2425) + 1; const at = y => { const p = y - 1; return p * 365 + Math.floor(p / 4) - Math.floor(p / 100) + Math.floor(p / 400); }; while (y > 1 && at(y) > n) y--; while (y < 9999 && at(y + 1) <= n) y++; const doy = n - at(y) + 1; let d = doy, m = 1; for (let k; d > (k = $dim(y, m)); m++) d -= k; return [y, m, d, doy]; };
            const $dtDays = t => Number(t / $tk.d);
            const $hms = (h, m, s) => { if (h < 0 || h > 23 || m < 0 || m > 59 || s < 0 || s > 59) throw new Error("Hour, Minute, and Second parameters describe an un-representable DateTime."); return BigInt(h * 3600 + m * 60 + s) * $tk.s; };
            const $sub1 = (x, p) => { if (x < 0 || x > 999) throw new Error("Valid values are between 0 and 999, inclusive. (Parameter '" + p + "')"); return x; };
            const $dt = (y, mo, d, h = 0, m = 0, s = 0, ms = 0, k = 0, us = 0) => new $Dt(BigInt($days(y, mo, d)) * $tk.d + $hms(h, m, s) + BigInt($sub1(ms, "millisecond")) * $tk.ms + BigInt($sub1(us, "microsecond") * 10), k);
            const $dtOf = (t, k) => { if (t < 0 || t > $dtMax) throw new Error("Ticks must be between DateTime.MinValue.Ticks and DateTime.MaxValue.Ticks. (Parameter 'ticks')"); return new $Dt(t, k); };
            // The time zone's offset, in minutes, at a UTC time in ticks; and of a local time: one that comes twice, or never, has the standard one
            // (a: made from a UTC time that has the daylight one, which .NET remembers too).
            const $utcMs = t => Number((t - $dtUnix) / $tk.ms);
            // Whole minutes, as .NET's: Firefox gives the seconds of the offsets of before standard time as a fraction (350.6).
            const $zone = t => Math.trunc(-new Date($utcMs(t)).getTimezoneOffset());
            const $zoneOf = (l, dst) => { const at = o => l - BigInt(o) * $tk.m, a = $zone(l - $tk.d), b = $zone(l + $tk.d); if (a === b) return a; const x = $zone(at(a)) === a, y = $zone(at(b)) === b; return x !== y ? x ? a : b : x && dst ? Math.max(a, b) : Math.min(a, b); };
            const $clampT = t => t < 0 ? BigInt(0) : t > $dtMax ? $dtMax : t;
            const $toLocal = d => { if (d.k === 2) return d; const o = $zone(d.t), l = $clampT(d.t + BigInt(o) * $tk.m); return new $Dt(l, 2, o !== $zoneOf(l)); };
            const $toUtc = d => d.k === 1 ? d : new $Dt($clampT(d.t - BigInt($zoneOf(d.t, d.a)) * $tk.m), 1);
            const $utcNow = () => new $Dt($dtUnix + BigInt(Date.now()) * $tk.ms, 1);
            const $dtNow = () => $toLocal($utcNow());
            const $dtDate = d => new $Dt(d.t - d.t % $tk.d, d.k, d.a);
            const $part = (t, unit, n) => Number(t / $tk[unit] % BigInt(n));
            const $us = t => Number(t / BigInt(10) % BigInt(1000));
            const $dtGet = (d, i) => $ymd($dtDays(d.t))[i];
            const $dow = n => (n + 1) % 7;
            const $dtAdd = (d, n, name = "value") => { const t = d.t + n; if (t < 0 || t > $dtMax) throw new Error("The added or subtracted value results in an un-representable DateTime. (Parameter '" + name + "')"); return new $Dt(t, d.k, d.a); };
            // A double of days, hours...: its whole part, then the rest, each in ticks.
            const $units = (x, unit, max) => { if (x !== x) return BigInt(0); if (Math.abs(x) > max) throw new Error("Value to add was out of range. (Parameter 'value')"); const w = Math.trunc(x); return $nb(w) * $tk[unit] + $nb(Math.trunc((x - w) * Number($tk[unit]))); };
            const $dtUnit = (d, x, unit) => $dtAdd(d, $units(x, unit, { d: 3652059, h: 87649416, m: 5258964960, s: 315537897600, ms: 315537897600000 }[unit]));
            const $months = (t, n) => {
              if (n < -120000 || n > 120000) throw new Error("Months value must be between +/-120000. (Parameter 'months')");
              const [y, m, d] = $ymd($dtDays(t)), k = y * 12 + m - 1 + n, y2 = Math.floor(k / 12), m2 = k - y2 * 12 + 1;
              if (y2 < 1 || y2 > 9999) throw new Error("The added or subtracted value results in an un-representable DateTime. (Parameter 'months')");
              return BigInt($days(y2, m2, Math.min(d, $dim(y2, m2)))) * $tk.d + t % $tk.d;
            };
            const $dtMonths = (d, n) => new $Dt($months(d.t, n), d.k, d.a);
            const $dtYears = (d, n) => { if (n < -10000 || n > 10000) throw new Error("Years value must be between +/-10000. (Parameter 'value')"); const [y] = $ymd($dtDays(d.t)); if (y + n < 1 || y + n > 9999) throw new Error("The added or subtracted value results in an un-representable DateTime. (Parameter 'value')"); return $dtMonths(d, n * 12); };
            const $dtCmp = (a, b) => a == null || b == null ? (b == null) - (a == null) : a.t < b.t ? -1 : a.t > b.t ? 1 : 0;
            const $doCmp = (a, b) => a == null || b == null ? (b == null) - (a == null) : a.u < b.u ? -1 : a.u > b.u ? 1 : 0;
            const $dtKey = d => d == null ? null : d.t, $doKey = d => d == null ? null : d.u;
            // ---- TimeSpan
            const $tsLong = () => new Error("TimeSpan overflowed because the duration is too long.");
            const $ts64 = t => { if (t !== BigInt.asIntN(64, t)) throw $tsLong(); return t; };
            const $ts = (d, h, m, s, ms = 0, us = 0) => { const t = (((BigInt(d) * BigInt(24) + BigInt(h)) * BigInt(60) + BigInt(m)) * BigInt(60) + BigInt(s)) * $tk.s + BigInt(ms) * $tk.ms + BigInt(us) * BigInt(10); if (t !== BigInt.asIntN(64, t)) throw $ex("ArgumentOutOfRangeException", $tsLong()); return t; };
            const $tsDbl = x => { if (x !== x) throw new Error("TimeSpan does not accept floating point Not-a-Number values."); if (x > 9223372036854775807 || x < -9223372036854775808) throw $tsLong(); return x >= 9223372036854775807 ? (BigInt(1) << BigInt(63)) - BigInt(1) : $nb(Math.trunc(x)); };
            const $tsFrom = (x, unit) => $tsDbl(x * Number($tk[unit]));
            const $tsOf = (n, unit) => $ts64(n * $tk[unit]);
            const $tsTotal = (t, unit) => $bn(t) / Number($tk[unit]);
            const $tsBig = x => { if (x !== x) throw $tsLong(); return $tsDbl(x); };
            const $tsMul = (t, x) => { if (x !== x) throw new Error("TimeSpan does not accept floating point Not-a-Number values. (Parameter 'factor')"); return $tsBig($round($bn(t) * x)); };
            const $tsDiv = (t, x) => { if (x !== x) throw new Error("TimeSpan does not accept floating point Not-a-Number values. (Parameter 'divisor')"); return $tsBig($round($bn(t) / x)); };
            const $tsNeg = t => { if (t === -(BigInt(1) << BigInt(63))) throw new Error("Negating the minimum value of a twos complement number is invalid."); return -t; };
            const $tsAbs = t => { if (t === -(BigInt(1) << BigInt(63))) throw new Error("The duration cannot be returned for TimeSpan.MinValue because the absolute value of TimeSpan.MinValue exceeds the value of TimeSpan.MaxValue."); return t < 0 ? -t : t; };
            const $pad2 = (n, w = 2) => String(n).padStart(w, "0");
            const $tsParts = t => { const a = t < 0 ? -t : t; return { neg: t < 0, d: Number(a / $tk.d), h: $part(a, "h", 24), m: $part(a, "m", 60), s: $part(a, "s", 60), f: $pad2(a % $tk.s, 7) }; };
            const $tsText = t => { if (t == null) return ""; const p = $tsParts(t); return (p.neg ? "-" : "") + (p.d ? p.d + "." : "") + $pad2(p.h) + ":" + $pad2(p.m) + ":" + $pad2(p.s) + (+p.f ? "." + p.f : ""); };
            const $tsFormat = (t, f, inv) => {
              if (t == null) return "";
              if (f === "" || f === "c" || f === "t" || f === "T") return $tsText(t);
              const p = $tsParts(t), dot = $culture(inv).d;
              if (f === "g" || f === "G") { const n = p.f.replace(/0+$/, ""); return (p.neg ? "-" : "") + (f === "G" || p.d ? p.d + ":" : "") + (f === "G" ? $pad2(p.h) : p.h) + ":" + $pad2(p.m) + ":" + $pad2(p.s) + (f === "G" ? dot + p.f : n ? dot + n : ""); }
              const bad = () => new Error("Input string was not in a correct format."); if (f.length === 1) throw bad();
              let out = "";
              for (let i = 0; i < f.length;) {
                const c = f[i];
                if (c === "\\") { if (i + 1 >= f.length) throw bad(); out += f[i + 1]; i += 2; continue; }
                if (c === "'" || c === "\"") { const e = f.indexOf(c, i + 1); if (e < 0) throw $quote(c); out += f.slice(i + 1, e); i = e + 1; continue; }
                if (c === "%") { if (i + 1 >= f.length || f[i + 1] === "%") throw bad(); i++; continue; }
                let n = 1; while (f[i + n] === c) n++;
                if (/[hms]/.test(c) && n <= 2) out += $pad2(p[c], n); else if (c === "d" && n <= 8) out += $pad2(p.d, n); else if (c === "f" && n <= 7) out += p.f.slice(0, n); else if (c === "F" && n <= 7) out += p.f.slice(0, n).replace(/0+$/, ""); else throw bad();
                i += n;
              }
              return out;
            };
            // ---- the culture's patterns and names: the invariant ones, or the browser's language's, from Intl
            const $dfi = { d: "MM/dd/yyyy", D: "dddd, dd MMMM yyyy", t: "HH:mm", T: "HH:mm:ss", M: "MMMM dd", Y: "yyyy MMMM", am: "AM", pm: "PM", ds: "/", ts: ":",
              months: "January February March April May June July August September October November December".split(" "), days: "Sunday Monday Tuesday Wednesday Thursday Friday Saturday".split(" ") };
            $dfi.gen = $dfi.months; $dfi.mon = $dfi.mgen = $dfi.months.map(x => x.slice(0, 3)); $dfi.day3 = $dfi.days.map(x => x.slice(0, 3));
            // (Of the browser's language, each when it's first asked for; the script carries only those it asks for.)
            const $dfAt = (o, x) => new Intl.DateTimeFormat(void 0, { ...o, timeZone: "UTC", calendar: "gregory" }).formatToParts(x);
            const $dfOn = (m, d, h = 4) => new Date(Date.UTC(2024, m, d, h, 7, 9));
            const $dfClean = s => s.replace(/\u202f/g, " ").replace(/[\u200e\u200f\u061c]/g, "");
            const $dfPick = (o, x, type) => $dfAt(o, x).find(p => p.type === type)?.value ?? "";
            const $dfPat = o => { const half = new Intl.DateTimeFormat(void 0, { hour: "numeric" }).resolvedOptions().hour12; return $dfAt(o, $dfOn(2, 4)).map(p => {
              const v = p.value, two = /^.\d$|^\p{Nd}{2}$/u.test(v);
              switch (p.type) {
                case "year": return "yyyy"; case "month": return /^\p{Nd}+$/u.test(v) ? two ? "MM" : "M" : o.dateStyle === "short" ? "MMM" : "MMMM"; case "day": return two ? "dd" : "d"; case "weekday": return "dddd";
                case "hour": return (half ? "h" : "H").repeat(two ? 2 : 1); case "minute": return "mm"; case "second": return "ss"; case "dayPeriod": return "tt";
                default: return $dfClean(v).replace(/[^\s,./:\-\u5e74\u6708\u65e5()]+/g, x => "'" + x + "'");
              }
            }).join(""); };
            const $dfMonths = (o, d) => [...Array(12).keys()].map(m => { const v = $dfClean($dfPick(o, $dfOn(m, d), "month")); return /^\p{Nd}+$/u.test(v) ? v + "\u6708" : v; });
            const $dfDays = o => [...Array(7).keys()].map(d => $dfPick(o, $dfOn(8, 1 + d), "weekday"));
            const $Dfi = class {
              of(k, make) { const all = this.all ??= {}; if (!(k in all)) try { all[k] = make(); } catch (e) { all[k] = $dfi[k]; } return all[k]; }
              get d() { return this.of("d", () => $dfPat({ dateStyle: "short" })); }
              get D() { return this.of("D", () => $dfPat({ dateStyle: "full" })); }
              get t() { return this.of("t", () => $dfPat({ timeStyle: "short" })); }
              get T() { return this.of("T", () => $dfPat({ timeStyle: "medium" })); }
              get M() { return this.of("M", () => $dfPat({ month: "long", day: "numeric" })); }
              get Y() { return this.of("Y", () => $dfPat({ year: "numeric", month: "long" })); }
              get months() { return this.of("months", () => $dfMonths({ month: "long" }, 1)); }
              get gen() { return this.of("gen", () => $dfMonths({ month: "long", day: "numeric" }, 1)); }
              get mon() { return this.of("mon", () => $dfMonths({ month: "short" }, 1)); }
              get mgen() { return this.of("mgen", () => $dfMonths({ month: "short", day: "numeric" }, 1)); }
              get days() { return this.of("days", () => $dfDays({ weekday: "long" })); }
              get day3() { return this.of("day3", () => $dfDays({ weekday: "short" })); }
              get era() { return this.of("era", () => $dfClean($dfPick({ era: "short", year: "numeric" }, $dfOn(2, 4), "era"))); }
              get am() { return this.of("am", () => $dfClean($dfPick({ hour: "numeric", hour12: true }, $dfOn(2, 4, 4), "dayPeriod"))); }
              get pm() { return this.of("pm", () => $dfClean($dfPick({ hour: "numeric", hour12: true }, $dfOn(2, 4, 16), "dayPeriod"))); }
              get ds() { return this.of("ds", () => { const p = $dfAt({ dateStyle: "short" }, $dfOn(2, 4)), i = p.findIndex(x => /^(year|month|day)$/.test(x.type)); return p[i + 1]?.type === "literal" && /^[^dMy]+/.exec($dfClean(p[i + 1].value))?.[0] || "/"; }); }
              get ts() { return this.of("ts", () => { const p = $dfAt({ timeStyle: "medium" }, $dfOn(2, 4)), i = p.findIndex(x => x.type === "hour"), v = p[i + 1]?.type === "literal" && p[i + 2]?.type === "minute" ? $dfClean(p[i + 1].value) : ""; return /^[,./:\-\u5e74\u6708\u65e5()]+$/.test(v) ? v : ":"; }); }
            };
            let $dfiNow;
            const $dates = inv => inv ? $dfi : $dfiNow ??= new $Dfi();
            // A format known when the script is made: f writes it from the clock's ticks, and the year, month and day.
            const $dtPut = (t, f) => { if (t == null) return ""; const [y, m, d] = $ymd($dtDays(t)); return f(t, y, m, d); };
            const $tmPut = (t, f) => t == null ? "" : f(t);
            const $doTicks = d => d == null ? d : d.u + BigInt(d.o) * $tk.m;
            const $dayTicks = n => n == null ? n : BigInt(n) * $tk.d;
            const $offText = (o, n) => { const a = Math.abs(o), h = Math.floor(a / 60); return (o < 0 ? "-" : "+") + (n === 1 ? h : $pad2(h)) + (n > 2 ? ":" + $pad2(a % 60) : ""); };
            // x: { t: the clock's ticks, k: its kind, o: a DateTimeOffset's offset }, what: 1 a DateOnly, 2 a TimeOnly, which have only their own letters.
            const $dtCustom = (x, f, c, what) => {
              const bad = () => new Error("Input string was not in a correct format."), n0 = $dtDays(x.t), [y, mo, d] = $ymd(n0), h = $part(x.t, "h", 24), frac = $pad2(x.t % $tk.s, 7), dated = /(^|[^d])d{1,2}([^d]|$)/.test(f.replace(/\\.|'[^']*'|"[^"]*"/g, ""));
              const off = () => x.o ?? (x.k === 1 ? 0 : $zoneOf(x.t, x.a));
              let out = "";
              for (let i = 0; i < f.length;) {
                const l = f[i]; let n = 1; while (f[i + n] === l) n++;
                if (what === 1 && /[hHmsfFtzK:]/.test(l) || what === 2 && /[dMygzK/]/.test(l)) throw bad();
                switch (l) {
                  case "d": out += n < 3 ? $pad2(d, n) : (n === 3 ? c.day3 : c.days)[$dow(n0)]; break;
                  case "M": out += n < 3 ? $pad2(mo, n) : (n === 3 ? dated ? c.mgen : c.mon : dated ? c.gen : c.months)[mo - 1]; break;
                  case "y": out += n < 3 ? $pad2(y % 100, n) : $pad2(y, n); break;
                  case "h": out += $pad2(h % 12 || 12, Math.min(n, 2)); break;
                  case "H": out += $pad2(h, Math.min(n, 2)); break;
                  case "m": out += $pad2($part(x.t, "m", 60), Math.min(n, 2)); break;
                  case "s": out += $pad2($part(x.t, "s", 60), Math.min(n, 2)); break;
                  case "f": if (n > 7) throw bad(); out += frac.slice(0, n); break;
                  case "F": { if (n > 7) throw bad(); const t = frac.slice(0, n).replace(/0+$/, ""); if (t) out += t; else if (out.endsWith(".")) out = out.slice(0, -1); break; }
                  case "t": { const p = h < 12 ? c.am : c.pm; out += n === 1 ? p.slice(0, 1) : p; break; }
                  case "g": out += c.era ?? "A.D."; break;
                  case "z": out += $offText(off(), n); break;
                  case "K": n = 1; out += x.o !== undefined ? $offText(x.o, 3) : x.k === 1 ? "Z" : x.k === 2 ? $offText($zoneOf(x.t, x.a), 3) : ""; break;
                  case ":": n = 1; out += c.ts; break;
                  case "/": n = 1; out += c.ds; break;
                  case "'": case "\"": { let j = i + 1; for (; j < f.length && f[j] !== l; j++) { if (f[j] === "\\") { j++; if (j >= f.length) throw bad(); } out += f[j]; } if (j >= f.length) throw $quote(l); n = j - i + 1; break; }
                  case "%": if (i + 1 >= f.length || f[i + 1] === "%") throw bad(); n = 1; break;
                  case "\\": if (i + 1 >= f.length) throw bad(); out += f[i + 1]; n = 2; break;
                  default: n = 1; out += l;
                }
                i += n;
              }
              return out;
            };
            const $dtFormat = (d, f, inv) => {
              if (d == null) return "";
              const o = d instanceof $Do; let x = o ? { t: d.u + BigInt(d.o) * $tk.m, o: d.o } : d, c = $dates(inv);
              if (!f) f = o ? c.d + " " + c.T + " zzz" : "G";
              if (f.length === 1) switch (f) {
                case "d": f = c.d; break; case "D": f = c.D; break; case "t": f = c.t; break; case "T": f = c.T; break; case "M": case "m": f = c.M; break; case "Y": case "y": f = c.Y; break;
                case "f": f = c.D + " " + c.t; break; case "F": f = c.D + " " + c.T; break; case "g": f = c.d + " " + c.t; break; case "G": f = c.d + " " + c.T; break;
                case "O": case "o": f = "yyyy-MM-ddTHH:mm:ss.fffffffK"; c = $dfi; break; case "s": f = "yyyy-MM-ddTHH:mm:ss"; c = $dfi; break;
                case "R": case "r": f = "ddd, dd MMM yyyy HH:mm:ss 'GMT'"; c = $dfi; if (o) x = { t: d.u }; break;
                case "u": f = "yyyy-MM-dd HH:mm:ss'Z'"; c = $dfi; if (o) x = { t: d.u }; break;
                case "U": if (o) throw new Error("Input string was not in a correct format."); f = c.D + " " + c.T; x = $toUtc(d); break;
                default: throw new Error("Input string was not in a correct format.");
              }
              return $dtCustom(x, f, c);
            };
            const $onlyFormat = (n, f, inv, time) => {
              if (n == null) return "";
              let c = $dates(inv); f ||= time ? "t" : "d";
              if (f.length === 1) { if (/[Oo]/.test(f)) { f = time ? "HH:mm:ss.fffffff" : "yyyy-MM-dd"; c = $dfi; } else if (/[Rr]/.test(f)) { f = time ? "HH:mm:ss" : "ddd, dd MMM yyyy"; c = $dfi; } else if (time ? /[tT]/.test(f) : /[dD]/.test(f)) f = time ? f === "t" ? c.t : c.T : f === "d" ? c.d : c.D; else if (!time && /[Mm]/.test(f)) f = c.M; else if (!time && /[Yy]/.test(f)) f = c.Y; else throw new Error("Input string was not in a correct format."); }
              return $dtCustom({ t: time ? n : BigInt(n) * $tk.d }, f, c, time ? 2 : 1);
            };
            // ---- ParseExact: the text against a format, letter by letter. type: "DateTime", "DateOnly" or "TimeOnly".
            const $quote = q => new Error("Cannot find a matching quote character for the character '" + q + "'.");
            const $exact = (s, f, inv, type) => {
              if (s == null) throw new Error("Value cannot be null. (Parameter 's')");
              let c = $dates(inv); const whole = f, no = () => new Error("String '" + s + "' was not recognized as a valid " + type + "."), out = () => type !== "DateTime" ? no() : new Error("The DateTime represented by the string '" + s + "' is not supported in calendar 'System.Globalization.GregorianCalendar'.");
              if (f.length === 1) { const std = { O: "yyyy-MM-ddTHH:mm:ss.fffffffK", s: "yyyy-MM-ddTHH:mm:ss", u: "yyyy-MM-dd HH:mm:ss'Z'", R: "ddd, dd MMM yyyy HH:mm:ss 'GMT'", g: c.d + " " + c.t, G: c.d + " " + c.T, f: c.D + " " + c.t, F: c.D + " " + c.T, M: c.M, Y: c.Y, d: c.d, D: c.D, t: c.t, T: c.T }; const k = /[ormy]/.test(f) ? f.toUpperCase() : f; if (/[OsuR]/.test(k)) c = $dfi; f = type === "DateOnly" && k === "O" ? "yyyy-MM-dd" : type === "TimeOnly" && k === "O" ? "HH:mm:ss.fffffff" : type !== "DateTime" && k === "R" ? type === "TimeOnly" ? "HH:mm:ss" : "ddd, dd MMM yyyy" : std[k]; if (!f) throw no(); }
              let at = 0, y, mo, d, h, h12, m, sec, frac = 0, pm, week, off, z = false, named = false;
              const num = (a, b) => { let n = 0; while (n < b && /\d/.test(s[at + n] ?? "")) n++; if (n < a) throw no(); at += n; return Number(s.slice(at - n, at)); };
              const lit = t => { if (s.substr(at, t.length) !== t) throw no(); at += t.length; };
              const word = (...lists) => { let best = -1, len = 0; for (const l of lists) l.forEach((w, i) => { if (w.length > len && s.substr(at, w.length).toLowerCase() === w.toLowerCase()) { best = i; len = w.length; } }); if (best < 0) throw no(); at += len; return best; };
              const set = (old, v, l) => { if (old !== undefined && old !== v) throw type === "DateTime" ? new Error("DateTime pattern '" + l + "' appears more than once with different values.") : no(); return v; };
              for (let i = 0; i < f.length;) {
                const l = f[i]; let n = 1; while (f[i + n] === l) n++;
                switch (l) {
                  case "d": if (n < 3) d = set(d, num(n, 2), l); else week = set(week, word(n === 3 ? c.day3 : c.days), l); break;
                  case "M": named ||= n > 2; mo = set(mo, n < 3 ? num(n, 2) : word(...(n === 3 ? [c.mon, c.mgen] : [c.months, c.gen])) + 1, l); break;
                  case "y": if (n < 3) { const v = num(n, 2); y = set(y, v + (v < 50 ? 2000 : 1900), l); } else y = set(y, num(n, n), l); break;
                  case "h": h12 = set(h12 ?? h, num(Math.min(n, 2), 2), l); if (h12 > 12) throw no(); break;
                  case "H": h = set(h ?? h12, num(Math.min(n, 2), 2), l); break;
                  case "m": m = set(m, num(Math.min(n, 2), 2), l); break;
                  case "s": sec = set(sec, num(Math.min(n, 2), 2), l); break;
                  case "f": case "F": { const from = at; let k = 0; while (k < n && /\d/.test(s[at + k] ?? "")) k++; if (l === "f" && k < n) throw no(); at += k; frac = Number(s.slice(from, at).padEnd(7, "0").slice(0, 7)); break; }
                  case "t": { if (n === 1) { const a = [c.am[0], c.pm[0]].indexOf(s[at]); if (a < 0) throw no(); at++; pm = set(pm, a, l); break; } pm = set(pm, word([c.am, c.pm]), l); break; }
                  case "Z": { n = 1; const u = /^(?:GMT|Z)(?!\p{L})/iu.exec(s.slice(at)); if (!u) throw no(); at += u[0].length; off = set(off, 0, l); break; }
                  case "z": case "K": {
                    if (l === "K") { n = 1; if (s[at] === "Z") { at++; z = true; off = set(off, 0, l); break; } if (!/[+-]/.test(s[at] ?? "")) break; }
                    const g = s[at++]; if (g !== "+" && g !== "-") throw no(); const all = l === "K" || n > 2, hh = num(all || n < 2 ? 1 : 2, 2); let mm = 0; if (all) { if (s[at] === ":") at++; mm = num(2, 2); } if (hh > 14 || mm > 59) throw no(); off = set(off, (hh * 60 + mm) * (g === "-" ? -1 : 1) + 0, l); break;
                  }
                  case ":": n = 1; lit(s.startsWith(c.ts, at) ? c.ts : ":"); break;
                  case "/": n = 1; lit(s.startsWith(c.ds, at) ? c.ds : "/"); break;
                  case "'": case "\"": { const e = f.indexOf(l, i + 1); if (e < 0) throw $quote(l); lit(f.slice(i + 1, e)); n = e - i + 1; break; }
                  case "%": n = 1; break;
                  case "\\": lit(f[i + 1]); n = 2; break;
                  case "G": case "g": if (/^GMT(?!\p{L})/iu.test(f.slice(i))) { n = 3; lit("GMT"); off = 0; break; } n = 1; lit(l); break;
                  case ".": n = 1; if (s[at] !== "." && f.startsWith("FF", i + 1)) { while (f[i + n] === "F") n++; break; } lit("."); break;
                  default: n = 1; lit(l);
                }
                i += n;
              }
              if (at !== s.length) throw no(); if (h > 23 || m > 59 || sec > 59) throw out(); if (h !== undefined && h12 !== undefined && h !== h12) throw no();
              if (h12 !== undefined) h = h12 % 12 + (pm ? 12 : 0); else if (pm !== undefined && ((h ?? 0) >= 12 ? 1 : 0) !== pm) throw no();
              const time = BigInt((h ?? 0) * 3600 + (m ?? 0) * 60 + (sec ?? 0)) * $tk.s + BigInt(frac);
              // (A DateOnly's format may have a time, and a TimeOnly's a date, which .NET reads and leaves, but no offset, nor a TimeOnly's a month's name.)
              if (type !== "DateTime" && (off !== undefined || named && type === "TimeOnly")) throw new Error("String '" + s + "' contains parts which are not specific to the " + type + ".");
              // (Today where the offset is, when there's one.)
              const now = $ymd($dtDays(off === undefined ? $dtNow().t : $utcNow().t + BigInt(off) * $tk.m)), today = y === undefined ? mo === undefined && d === undefined ? now : [now[0], 1, 1] : [y, 1, 1];
              let n; try { n = $days(y ?? today[0], mo ?? today[1], d ?? today[2]); } catch (e) { throw out(); }
              if (week !== undefined && $dow(n) !== week) throw type !== "DateTime" ? no() : new Error("String '" + s + "' was not recognized as a valid " + type + " because the day of week was incorrect.");
              return { time, days: n, t: BigInt(n) * $tk.d + time, off, z, u: whole === "u" || whole === "R" || whole === "r" };
            };
            // A text in a format of numbers known when the script is made: r reads it, k says what each part is.
            const $dtRead = (s, r, k, type) => {
              if (s == null) throw new Error("Value cannot be null. (Parameter 's')");
              const no = () => new Error("String '" + s + "' was not recognized as a valid " + type + "."), out = () => type !== "DateTime" ? no() : new Error("The DateTime represented by the string '" + s + "' is not supported in calendar 'System.Globalization.GregorianCalendar'.");
              const p = r.exec(s), v = { H: 0, m: 0, s: 0, f: 0 }; if (!p) throw no();
              for (let i = 0; i < k.length; i++) v[k[i]] = k[i] === "f" ? +p[i + 1].padEnd(7, "0") : +p[i + 1];
              if (v.H > 23 || v.m > 59 || v.s > 59) throw out();
              const time = BigInt(v.H * 3600 + v.m * 60 + v.s) * $tk.s + BigInt(v.f); if (type === "TimeOnly") return time;
              let n; try { n = $days(v.y, v.M, v.d); } catch (e) { throw out(); }
              return type === "DateOnly" ? n : new $Dt(BigInt(n) * $tk.d + time, 0);
            };
            // A text with an offset is made local; "Z" too, but for the O format, which keeps each kind.
            const $dtExact = (s, f, inv) => { const r = $exact(s, f, inv, "DateTime"); if (r.off === undefined) return new $Dt(r.t, 0); const u = r.t - BigInt(r.off) * $tk.m;
              // At the calendar's ends .NET's parser has its own rules: a time of its first day that falls before it goes round to its end, any other fails.
              const first = r.t < $tk.d, l = u + BigInt(!first && u >= 0 && u <= $dtMax ? $zone(u) : $zoneOf(r.t)) * $tk.m; if (first) return new $Dt(l < 0 ? l + $tk.d : l, 2);
              if (l < 0 || l > $dtMax) throw new Error("The DateTime represented by the string '" + s + "' is out of range."); return u < 0 || u > $dtMax ? new $Dt(l, 2) : $toLocal(new $Dt(u, 1)); };
            const $doExact = (s, f, inv) => { if (f === "U" && s != null) throw new Error("Format specifier 'U' was invalid."); const r = $exact(s, f, inv, "DateTime"), o = r.off ?? (r.u ? 0 : $zoneOf(r.t)), u = r.t - BigInt(o) * $tk.m; if (u < 0 || u > $dtMax) throw new Error("The UTC representation of the date '" + s + "' falls outside the year range 1-9999."); return new $Do(u, o); };
            const $anyExact = (fs, read, type, s) => { if (fs == null) throw $ex("ArgumentNullException", new Error("String reference not set to an instance of a String. (Parameter 'formats')")); let last; for (const f of fs) { if (!f) throw $ex("FormatException", new Error("Format specifier '' was invalid.")); try { return read(f); } catch (e) { last = e; } } throw last && s != null && /^(?:The DateTime rep|String .* because )/s.test(last.message) ? new Error("String '" + s + "' was not recognized as a valid DateTime.") : last ?? $ex("FormatException", new Error(type ?? "No format specifiers were provided.")); };
            const $tryExact = (parse, zero, set) => { let v = zero, ok = true; try { v = parse(); } catch (e) { ok = false; } if (set) set(v); return ok; };
            // ---- DateTimeOffset
            const $doMin = o => { if (o % $tk.m || $babs(o) > BigInt(14) * $tk.h) throw new Error(o % $tk.m ? "Offset must be specified in whole minutes. (Parameter 'offset')" : "Offset must be within plus or minus 14 hours. (Parameter 'offset')"); return Number(o / $tk.m); };
            const $doAt = (u, m) => { if (u < 0 || u > $dtMax) throw new Error("The UTC time represented when the offset is applied must be between year 0 and 10,000. (Parameter 'offset')"); return new $Do(u, m); };
            const $doOf = (d, o) => {
              const m = o === undefined ? d.k === 1 ? 0 : $zoneOf(d.t, d.a) : $doMin(o);
              if (o !== undefined && (d.k === 1 && m || d.k === 2 && m !== $zoneOf(d.t, d.a))) throw new Error(d.k === 1 ? "The UTC Offset for Utc DateTime instances must be 0. (Parameter 'offset')" : "The UTC Offset of the local dateTime parameter does not match the offset argument. (Parameter 'offset')");
              return $doAt(d.t - BigInt(m) * $tk.m, m);
            };
            const $doClock = x => new $Dt(x.u + BigInt(x.o) * $tk.m, 0);
            const $doWith = (x, f) => { return $doAt(f($doClock(x)).t - BigInt(x.o) * $tk.m, x.o); };
            const $doTo = (x, o) => { const m = $doMin(o), t = x.u + o; if (t < 0 || t > $dtMax) throw new Error("The added or subtracted value results in an un-representable DateTime. (Parameter 't')"); return new $Do(x.u, m); };
            // Its clock stops at the first and the last moment there are, as .NET's does.
            const $doLocal = x => { const o = $zone(x.u), m = BigInt(o) * $tk.m; return new $Do($clampT(x.u + m) - m, o); };
            const $unix = (n, unit) => { const a = -$dtUnix / $tk[unit], b = ($dtMax - $dtUnix) / $tk[unit]; if (n < a || n > b) throw new Error("Valid values are between " + a + " and " + b + ", inclusive. (Parameter '" + (unit === "s" ? "seconds" : "milliseconds") + "')\nActual value was " + n + "."); return new $Do($dtUnix + n * $tk[unit], 0); };
            // ---- TimeOnly and DateOnly
            const $time = (h, m, s = 0, ms = 0, us = 0) => { if (h < 0 || h > 23 || m < 0 || m > 59 || s < 0 || s > 59) throw new Error("Hour, Minute, and Second parameters describe an un-representable DateTime."); return $hms(h, m, s) + BigInt($sub1(ms, "millisecond")) * $tk.ms + BigInt($sub1(us, "microsecond") * 10); };
            const $timeOf = (t, name = "ticks") => { if (t < 0 || t >= $tk.d) throw new Error("Ticks must be between 0 and and TimeOnly.MaxValue.Ticks. (Parameter '" + name + "')"); return t; };
            const $timeAdd = (t, n) => { const d = $tk.d; return ((t + n) % d + d) % d; };
            const $dayOf = n => { if (n < 0 || n > 3652058) throw new Error("Day number must be between 0 and DateOnly.MaxValue.DayNumber. (Parameter 'dayNumber')\nActual value was " + n + "."); return n; };
            const $dayAdd = (n, k) => { const r = n + k; if (r < 0 || r > 3652058) throw new Error("Value to add was out of range. (Parameter 'value')"); return r; };
            // ---- JSON, as System.Text.Json reads and writes them
            const $jdate = (v, type, path) => {
              const m = typeof v === "string" ? /^(\d{4})-(\d\d)-(\d\d)(?:T(\d\d):(\d\d)(?::(\d\d)(?:\.(\d{0,16}))?)?(Z|[+-]\d\d(?::[0-5]\d)?)?)?$/.exec(v) : null, bad = $jsonNull(type, path); if (!m) throw bad;
              const [, y, mo, d, h = 0, mi = 0, s = 0, f = "", z] = m; let t; try { t = $dt(+y, +mo, +d, +h, +mi, +s).t + BigInt(f.padEnd(7, "0").slice(0, 7)); } catch (e) { throw bad; }
              const o = z === undefined ? undefined : z === "Z" ? 0 : (z[0] === "-" ? -1 : 1) * (Number(z.slice(1, 3)) * 60 + Number(z.slice(4, 6) || 0)); if (Math.abs(o) > 840) throw bad;
              return { t, o, z };
            };
            const $jvDt = (v, k, type, path) => { if (v == null) return v; const { t, o, z } = $jdate(v, type, path); if (o === undefined) return new $Dt(t, 0); if (z === "Z") return new $Dt(t, 1); const u = t - BigInt(o) * $tk.m; if (u < 0 || u > $dtMax) throw $jsonNull(type, path); return $toLocal(new $Dt(u, 1)); };
            const $jvDo = (v, k, type, path) => { if (v == null) return v; const { t, o = $zoneOf(t) } = $jdate(v, type, path), u = t - BigInt(o) * $tk.m; if (u < 0 || u > $dtMax) throw $jsonNull(type, path); return new $Do(u, o); };
            const $jvDay = (v, k, type, path) => { if (v == null) return v; const m = typeof v === "string" ? /^(\d{4})-(\d\d)-(\d\d)$/.exec(v) : null; if (!m) throw $jsonNull(type, path); try { return $days(+m[1], +m[2], +m[3]); } catch (e) { throw $jsonNull(type, path); } };
            const $jvTs = (v, k, type, path) => {
              if (v == null) return v; const time = k === "time", m = typeof v === "string" ? /^(-)?(?:(\d+)\.)?(\d+):(\d+)(?::(\d+)(?:\.(\d{1,7}))?)?$/.exec(!time && /^-?\d+$/.test(v) ? v + ".0:0" : v) : null;
              if (!m || +m[3] > 23 || +m[4] > 59 || +(m[5] ?? 0) > 59 || time && (m[1] || m[2])) throw $jsonNull(type, path);
              const t = BigInt(m[2] ?? 0) * $tk.d + BigInt(m[3] * 3600 + m[4] * 60 + +(m[5] ?? 0)) * $tk.s + BigInt((m[6] ?? "").padEnd(7, "0")), r = m[1] ? -t : t; if (r !== BigInt.asIntN(64, r)) throw $jsonNull(type, path); return r;
            };
            const $iso = (t, k, o, a) => $dtPut(t, (t, y, m, d) => { const f = $pad2(t % $tk.s, 7).replace(/0+$/, ""); return $pad2(y, 4) + "-" + $pad2(m) + "-" + $pad2(d) + "T" + $pad2($part(t, "h", 24)) + ":" + $pad2($part(t, "m", 60)) + ":" + $pad2($part(t, "s", 60)) + (f ? "." + f : "") + (o !== undefined ? $offText(o, 3) : k === 1 ? "Z" : k === 2 ? $offText($zoneOf(t, a), 3) : ""); });
            const $dtJson = d => d == null ? d : $iso(d.t, d.k, undefined, d.a);
            const $doJson = d => d == null ? d : $iso(d.u + BigInt(d.o) * $tk.m, 0, d.o);
            const $timeJson = t => t == null ? t : $tsText(t);
            const $dayJson = n => n == null ? n : $dtPut($dayTicks(n), (t, y, m, d) => $pad2(y, 4) + "-" + $pad2(m) + "-" + $pad2(d));
            """;
    }
}
