using System;
using System.Collections.Generic;

namespace Zaffre.UI
{
    /// <summary>One glyph while a text is shaped. Positions are at font size 1, y up.</summary>
    struct OtGlyph
    {
        /// <summary>Index of the glyph in the font file. -1 for a joiner, which only takes part in matching.</summary>
        public int Id;
        /// <summary>The first character it came from, and the character itself (0 for one made by a substitution).</summary>
        public int Cluster, Code;
        /// <summary>The features that may change it (bits of <see cref="OtLayout"/>).</summary>
        public int Mask;
        /// <summary>From GDEF: 1 base, 2 ligature, 3 mark, 4 component. 0 unknown.</summary>
        public byte Class;
        /// <summary>Marks inside a ligature know which one and which part of it they sit on.</summary>
        public byte LigId, LigComp;
        public bool Multiplied, Hidden;
        public float Advance, X, Y;
        /// <summary>Marks: how many glyphs back the one they are attached to is (0: not attached).</summary>
        public int Attach;
        /// <summary>For the caller: where the glyph is in the font asset. Not kept up to date by substitutions.</summary>
        public int Slot;
    }

    sealed class OtBuffer
    {
        public OtGlyph[] Items = new OtGlyph[64];
        public int Count;

        public ref OtGlyph this[int i] => ref Items[i];

        public void Clear() => Count = 0;

        public void Add(in OtGlyph glyph)
        {
            Grow();
            Items[Count++] = glyph;
        }

        /// <summary>Adds a glyph with all its fields cleared, to be filled in where it is. Only until the next Add.</summary>
        public ref OtGlyph AddNew()
        {
            Grow();
            ref var glyph = ref Items[Count++];
            glyph = default;
            return ref glyph;
        }

        public void Insert(int at, in OtGlyph glyph)
        {
            Grow();
            Array.Copy(Items, at, Items, at + 1, Count - at);
            Items[at] = glyph;
            Count++;
        }

        public void RemoveAt(int at)
        {
            Array.Copy(Items, at + 1, Items, at, Count - at - 1);
            Count--;
        }

        void Grow()
        {
            if (Count == Items.Length)
                Array.Resize(ref Items, Items.Length * 2);
        }
    }

    /// <summary>
    /// The OpenType layout tables of one font (GSUB, GPOS, GDEF), read where they lie in their bytes, and applied to a buffer of glyphs as HarfBuzz does.
    /// Substitutions: single, multiple, alternate (the first), ligature, contextual, chained and reverse chained.
    /// Positions: single, pair, mark to base, to ligature and to mark, contextual and chained. Cursive attachment (as in Nastaliq) and device tables are left out.
    /// </summary>
    sealed class OtLayout
    {
        public const int Ccmp = 1, Locl = 1 << 1, Isol = 1 << 2, Fina = 1 << 3, Medi = 1 << 4, Init = 1 << 5, Rlig = 1 << 6, Calt = 1 << 7, Rclt = 1 << 8,
            Liga = 1 << 9, Clig = 1 << 10, Kern = 1 << 11, Mark = 1 << 12, Mkmk = 1 << 13, Dist = 1 << 14, Abvm = 1 << 15, Blwm = 1 << 16;
        /// <summary>The forms of Arabic letters. Each glyph gets the one that its place in the word calls for, every other feature goes to all.</summary>
        public const int Forms = Isol | Fina | Medi | Init, Everywhere = ~Forms;
        public const int Substitutions = Ccmp | Locl | Forms | Rlig | Calt | Rclt | Liga | Clig;

        static readonly uint[] Tags = Array.ConvertAll(
            new[] { "ccmp", "locl", "isol", "fina", "medi", "init", "rlig", "calt", "rclt", "liga", "clig", "kern", "mark", "mkmk", "dist", "abvm", "blwm" }, Tag);
        // Arabic: the forms each in a stage of their own, then rlig, then calt, then the rest (as HarfBuzz)
        static readonly byte[] ArabicStage = { 0, 0, 1, 2, 3, 4, 5, 6, 7, 7, 7, 0, 0, 0, 0, 0, 0 };
        public static readonly uint Arabic = Tag("arab");
        static readonly uint Default = Tag("DFLT"), Default2 = Tag("dflt"), Latin = Tag("latn");
        const int MaxContext = 64, MaxDepth = 8;

        public sealed class Plan
        {
            public readonly int[] Lookups, Masks;

            public Plan(int[] lookups, int[] masks)
            {
                Lookups = lookups;
                Masks = masks;
            }
        }

        struct Lk
        {
            public int Flag, MarkSet, Mask;
        }

        /// <summary>
        /// A short summary of a set of glyphs, as HarfBuzz keeps one: every glyph of the set has its bits in all three masks. Lookups that cannot
        /// meet the glyphs of a text are passed over, and so are the glyphs and subtables that cannot start one.
        /// </summary>
        struct Digest
        {
            ulong _a, _b, _c;

            public void Add(int g)
            {
                _a |= 1UL << (g & 63);
                _b |= 1UL << ((g >> 4) & 63);
                _c |= 1UL << ((g >> 9) & 63);
            }

            public void Add(int first, int last)
            {
                if (last - first > 512)
                    _a = _b = _c = ~0UL;
                else
                    for (var g = first; g <= last; g++)
                        Add(g);
            }

            public void Add(in Digest other)
            {
                _a |= other._a;
                _b |= other._b;
                _c |= other._c;
            }

            public bool MayHave(int g) => ((_a >> (g & 63)) & (_b >> ((g >> 4) & 63)) & (_c >> ((g >> 9) & 63)) & 1) != 0;

            public bool MayMeet(in Digest other) => (_a & other._a) != 0 && (_b & other._b) != 0 && (_c & other._c) != 0;
        }

        /// <summary>The glyphs that a lookup, and each of its subtables, can start at.</summary>
        sealed class Reach
        {
            public Digest All;
            public Digest[] Subtables;
        }

        readonly byte[] _gsub, _gpos, _gdef;
        readonly int _classes = -1, _markClasses = -1, _markSets = -1;
        readonly float _unit;
        readonly Dictionary<(bool, uint, int), Plan> _plans = new();
        readonly int[] _match = new int[MaxContext];
        int _ligIds, _depth;
        Reach[] _subReach, _posReach;
        /// <summary>The glyphs that are, or have been, in the text being shaped.</summary>
        Digest _present;

        public OtLayout(byte[] gsub, byte[] gpos, byte[] gdef, int unitsPerEm)
        {
            _gsub = gsub is { Length: >= 10 } ? gsub : null;
            _gpos = gpos is { Length: >= 10 } ? gpos : null;
            _unit = 1f / unitsPerEm;
            if (gdef is not { Length: >= 12 })
                return;
            _gdef = gdef;
            _classes = Offset(gdef, 0, 4);
            _markClasses = Offset(gdef, 0, 10);
            if (U16(gdef, 2) >= 2 && gdef.Length >= 14)
                _markSets = Offset(gdef, 0, 12);
        }

        /// <summary>Whether GDEF says which glyphs are marks. Without it, the shaper guesses from the characters.</summary>
        public bool HasClasses => _classes >= 0;
        public bool HasSubstitutions => _gsub != null;
        public bool HasPositions => _gpos != null;

        public int GlyphClass(int glyph) => _classes >= 0 ? ClassOf(_gdef, _classes, glyph) : 0;

        int MarkClass(int glyph) => _markClasses >= 0 ? ClassOf(_gdef, _markClasses, glyph) : 0;

        bool InMarkSet(int set, int glyph)
        {
            if (_markSets < 0 || set >= U16(_gdef, _markSets + 2))
                return false;
            return Cov(_gdef, _markSets + U32(_gdef, _markSets + 4 + set * 4), glyph) >= 0;
        }

        // ── Bytes ───────────────────────────────────────────────────

        public static uint Tag(string s) => (uint)(s[0] << 24 | s[1] << 16 | s[2] << 8 | s[3]);
        static int U16(byte[] d, int at) => d[at] << 8 | d[at + 1];
        static int S16(byte[] d, int at) => (short)(d[at] << 8 | d[at + 1]);
        static int U32(byte[] d, int at) => d[at] << 24 | d[at + 1] << 16 | d[at + 2] << 8 | d[at + 3];

        /// <summary>The table that a 16-bit offset at d[at] points to, counted from start. -1 for none.</summary>
        static int Offset(byte[] d, int start, int at)
        {
            var offset = U16(d, at);
            return offset == 0 ? -1 : start + offset;
        }

        static int ValueSize(int format)
        {
            var size = 0;
            for (; format != 0; format &= format - 1)
                size += 2;
            return size;
        }

        /// <summary>Index of the glyph in a coverage table, -1 if it is not there.</summary>
        static int Cov(byte[] d, int at, int glyph)
        {
            int format = U16(d, at), lo = 0, hi = U16(d, at + 2) - 1;
            if (format == 1)
                while (lo <= hi)
                {
                    int mid = (lo + hi) >> 1, g = U16(d, at + 4 + mid * 2);
                    if (g < glyph)
                        lo = mid + 1;
                    else if (g > glyph)
                        hi = mid - 1;
                    else
                        return mid;
                }
            else if (format == 2)
                while (lo <= hi)
                {
                    int mid = (lo + hi) >> 1, range = at + 4 + mid * 6;
                    if (glyph < U16(d, range))
                        hi = mid - 1;
                    else if (glyph > U16(d, range + 2))
                        lo = mid + 1;
                    else
                        return U16(d, range + 4) + glyph - U16(d, range);
                }
            return -1;
        }

        /// <summary>Class of the glyph in a class definition table. 0 when it is not listed, or when there is no table (at &lt; 0).</summary>
        static int ClassOf(byte[] d, int at, int glyph)
        {
            if (at < 0)
                return 0;
            if (U16(d, at) == 1)
            {
                var i = glyph - U16(d, at + 2);
                return i >= 0 && i < U16(d, at + 4) ? U16(d, at + 6 + i * 2) : 0;
            }
            int lo = 0, hi = U16(d, at + 2) - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1, range = at + 4 + mid * 6;
                if (glyph < U16(d, range))
                    hi = mid - 1;
                else if (glyph > U16(d, range + 2))
                    lo = mid + 1;
                else
                    return U16(d, range + 4);
            }
            return 0;
        }

        static IEnumerable<(int glyph, int index)> Covered(byte[] d, int at)
        {
            for (int i = 0, n = U16(d, at + 2); i < n; i++)
            {
                if (U16(d, at) == 1)
                {
                    yield return (U16(d, at + 4 + i * 2), i);
                    continue;
                }
                var range = at + 4 + i * 6;
                for (int g = U16(d, range), last = U16(d, range + 2), index = U16(d, range + 4); g <= last; g++, index++)
                    yield return (g, index);
            }
        }

        // ── Plans ───────────────────────────────────────────────────

        /// <summary>The lookups of the wanted features for a script, in the order they apply, each with the features it belongs to.</summary>
        public Plan PlanFor(bool positions, uint script, int wanted)
        {
            if (_plans.TryGetValue((positions, script, wanted), out var plan))
                return plan;
            var d = positions ? _gpos : _gsub;
            var steps = new SortedDictionary<long, int>();
            var system = d != null ? LanguageSystem(d, script) : -1;
            if (system >= 0)
            {
                int features = U16(d, 6), required = U16(d, system + 2);
                for (int i = -1, n = U16(d, system + 4); i < n; i++)
                {
                    var index = i < 0 ? required : U16(d, system + 6 + i * 2);
                    if (index == 0xFFFF)
                        continue;
                    var record = features + 2 + index * 6;
                    var k = Array.IndexOf(Tags, (uint)U32(d, record));
                    // A required feature applies whatever its name
                    if (i >= 0 && (k < 0 || (wanted & 1 << k) == 0))
                        continue;
                    var bit = k >= 0 ? 1 << k : Everywhere;
                    var stage = k >= 0 && script == Arabic && !positions ? ArabicStage[k] : 0;
                    var feature = features + U16(d, record + 4);
                    for (int j = 0, m = U16(d, feature + 2); j < m; j++)
                    {
                        var key = (long)stage << 32 | (uint)U16(d, feature + 4 + j * 2);
                        steps[key] = steps.GetValueOrDefault(key) | bit;
                    }
                }
            }
            var lookups = new int[steps.Count];
            var masks = new int[steps.Count];
            var at = 0;
            foreach (var step in steps)
            {
                lookups[at] = (int)(step.Key & 0xFFFF);
                masks[at++] = step.Value;
            }
            return _plans[(positions, script, wanted)] = new Plan(lookups, masks);
        }

        /// <summary>The default language of the script, or of DFLT or latn when the font has no such script.</summary>
        static int LanguageSystem(byte[] d, uint script)
        {
            var scripts = U16(d, 4);
            foreach (var tag in new[] { script, Default, Default2, Latin })
                for (int i = 0, n = U16(d, scripts); i < n; i++)
                {
                    var record = scripts + 2 + i * 6;
                    if ((uint)U32(d, record) != tag)
                        continue;
                    var table = scripts + U16(d, record + 4);
                    if (U16(d, table) != 0)
                        return table + U16(d, table);
                    return U16(d, table + 2) > 0 ? table + U16(d, table + 4 + 4) : -1;
                }
            return -1;
        }

        /// <summary>Is the feature in the font, for any script?</summary>
        public bool Has(bool positions, int feature)
        {
            var d = positions ? _gpos : _gsub;
            if (d == null)
                return false;
            var features = U16(d, 6);
            var bit = 0;
            while ((feature & 1 << bit) == 0)
                bit++;
            var tag = Tags[bit];
            for (int i = 0, n = U16(d, features); i < n; i++)
                if ((uint)U32(d, features + 2 + i * 6) == tag)
                    return true;
            return false;
        }

        // ── Applying ────────────────────────────────────────────────

        public void Substitute(OtBuffer b, Plan plan)
        {
            _ligIds = 0;
            Present(b);
            for (var i = 0; i < plan.Lookups.Length; i++)
                Run(_gsub, true, plan.Lookups[i], plan.Masks[i], b);
        }

        public void Position(OtBuffer b, Plan plan)
        {
            Present(b);
            for (var i = 0; i < plan.Lookups.Length; i++)
                Run(_gpos, false, plan.Lookups[i], plan.Masks[i], b);
        }

        void Present(OtBuffer b)
        {
            _present = default;
            for (var i = 0; i < b.Count; i++)
                if (b[i].Id >= 0)
                    _present.Add(b[i].Id);
        }

        Reach ReachOf(byte[] d, bool gsub, int index, int lookup)
        {
            var all = gsub ? _subReach ??= new Reach[U16(d, U16(d, 8))] : _posReach ??= new Reach[U16(d, U16(d, 8))];
            if (index >= all.Length)
                return null;
            if (all[index] != null)
                return all[index];
            int type = U16(d, lookup), count = U16(d, lookup + 4);
            var reach = new Reach { Subtables = new Digest[count] };
            for (var k = 0; k < count; k++)
            {
                int t = type, sub = lookup + U16(d, lookup + 6 + k * 2);
                if (t == (gsub ? 7 : 9))
                {
                    t = U16(d, sub + 2);
                    sub += U32(d, sub + 4);
                }
                var coverage = FirstCoverage(d, gsub, t, sub);
                if (coverage >= 0)
                    AddCoverage(ref reach.Subtables[k], d, coverage);
                reach.All.Add(reach.Subtables[k]);
            }
            return all[index] = reach;
        }

        /// <summary>The coverage table of the glyphs that a subtable can start at. -1 for a subtable that this shaper does not apply.</summary>
        static int FirstCoverage(byte[] d, bool gsub, int type, int sub)
        {
            if (gsub ? type is not (5 or 6) : type is not (7 or 8))
                return (gsub ? type is 1 or 2 or 3 or 4 or 8 : type is 1 or 2 or 4 or 5 or 6) ? sub + U16(d, sub + 2) : -1;
            var format = U16(d, sub);
            if (format is 1 or 2)
                return sub + U16(d, sub + 2);
            if (format != 3)
                return -1;
            if (gsub ? type == 5 : type == 7)
                return U16(d, sub + 2) > 0 ? sub + U16(d, sub + 6) : -1;
            var input = sub + 4 + U16(d, sub + 2) * 2;
            return U16(d, input) > 0 ? sub + U16(d, input + 2) : -1;
        }

        static void AddCoverage(ref Digest digest, byte[] d, int at)
        {
            int format = U16(d, at), n = U16(d, at + 2);
            for (var i = 0; i < n; i++)
                if (format == 1)
                    digest.Add(U16(d, at + 4 + i * 2));
                else if (format == 2)
                    digest.Add(U16(d, at + 4 + i * 6), U16(d, at + 6 + i * 6));
        }

        static int LookupAt(byte[] d, int index)
        {
            var list = U16(d, 8);
            return index < U16(d, list) ? list + U16(d, list + 2 + index * 2) : -1;
        }

        static Lk Props(byte[] d, int lookup, int mask)
        {
            int flag = U16(d, lookup + 2), count = U16(d, lookup + 4);
            return new Lk { Flag = flag, MarkSet = (flag & 0x10) != 0 ? U16(d, lookup + 6 + count * 2) : 0, Mask = mask };
        }

        void Run(byte[] d, bool gsub, int index, int mask, OtBuffer b)
        {
            var lookup = LookupAt(d, index);
            if (lookup < 0)
                return;
            var reach = ReachOf(d, gsub, index, lookup);
            if (reach != null && !reach.All.MayMeet(_present))
                return;
            var lk = Props(d, lookup, mask);
            var type = U16(d, lookup);
            if (gsub && type == 7 && U16(d, lookup + 4) > 0)
            {
                var first = lookup + U16(d, lookup + 6);
                type = U16(d, first + 2);
            }
            if (gsub && type == 8)
            {
                // Reverse chaining goes from the end of the text to the start
                for (var i = b.Count - 1; i >= 0; i--)
                    if ((b[i].Mask & mask) != 0 && (reach == null || reach.All.MayHave(b[i].Id)) && !Skips(b[i], lk, true))
                    {
                        var at = i;
                        ApplyAt(d, true, lookup, lk, b, ref at, reach);
                    }
                return;
            }
            for (var i = 0; i < b.Count;)
            {
                if ((b[i].Mask & mask) != 0 && (reach == null || reach.All.MayHave(b[i].Id)) && !Skips(b[i], lk, gsub) && ApplyAt(d, gsub, lookup, lk, b, ref i, reach))
                    continue;
                i++;
            }
        }

        /// <summary>Tries the subtables of a lookup at glyph i, until one applies. Then i is where to go on.</summary>
        bool ApplyAt(byte[] d, bool gsub, int lookup, in Lk lk, OtBuffer b, ref int i, Reach reach)
        {
            int type = U16(d, lookup), count = U16(d, lookup + 4);
            for (var k = 0; k < count; k++)
            {
                if (reach != null && !reach.Subtables[k].MayHave(b[i].Id))
                    continue;
                int t = type, sub = lookup + U16(d, lookup + 6 + k * 2);
                if (t == (gsub ? 7 : 9))
                {
                    t = U16(d, sub + 2);
                    sub += U32(d, sub + 4);
                }
                if (gsub ? Substitute(d, t, sub, lk, b, ref i) : Position(d, t, sub, lk, b, ref i))
                    return true;
            }
            return false;
        }

        /// <summary>Glyphs that a lookup passes over, as its flags say. A zero width joiner is passed over too, a non-joiner stops it.</summary>
        bool Skips(in OtGlyph g, in Lk lk, bool gsub)
        {
            if (g.Hidden)
                return gsub && g.Code == 0x200D;
            var flag = lk.Flag;
            return g.Class switch
            {
                1 => (flag & 2) != 0,
                2 => (flag & 4) != 0,
                3 => (flag & 8) != 0 || (flag & 0x10) != 0 && !InMarkSet(lk.MarkSet, g.Id) || (flag & 0xFF00) != 0 && MarkClass(g.Id) != flag >> 8,
                _ => false,
            };
        }

        int Next(OtBuffer b, int i, in Lk lk, bool gsub)
        {
            for (i++; i < b.Count; i++)
                if (!Skips(b[i], lk, gsub))
                    return i;
            return -1;
        }

        int Prev(OtBuffer b, int i, in Lk lk, bool gsub)
        {
            for (i--; i >= 0; i--)
                if (!Skips(b[i], lk, gsub))
                    return i;
            return -1;
        }

        void Replace(OtBuffer b, int i, int glyph)
        {
            b[i].Id = glyph;
            _present.Add(glyph);
            if (_classes >= 0)
                b[i].Class = (byte)GlyphClass(glyph);
        }

        // ── Matching sequences (ligatures and contexts) ─────────────

        enum Kind
        {
            Glyph,
            Class,
            Coverage,
        }

        /// <summary>Does the glyph match item k of a list: a glyph, a class of classes, or a coverage table at covBase + its offset.</summary>
        static bool Matches(byte[] d, Kind kind, int list, int k, int glyph, int classes, int covBase) => kind switch
        {
            Kind.Glyph => U16(d, list + k * 2) == glyph,
            Kind.Class => ClassOf(d, classes, glyph) == U16(d, list + k * 2),
            _ => Cov(d, covBase + U16(d, list + k * 2), glyph) >= 0,
        };

        /// <summary>The glyphs after i match the list (it holds count - 1 items, i itself is matched already). Their places go to _match.</summary>
        bool MatchInput(OtBuffer b, int i, int count, byte[] d, Kind kind, int list, int classes, int covBase, in Lk lk, bool gsub)
        {
            if (count > MaxContext)
                return false;
            _match[0] = i;
            for (var k = 1; k < count; k++)
            {
                i = Next(b, i, lk, gsub);
                if (i < 0 || (b[i].Mask & lk.Mask) == 0 || !Matches(d, kind, list, k - 1, b[i].Id, classes, covBase))
                    return false;
                _match[k] = i;
            }
            return true;
        }

        bool MatchBack(OtBuffer b, int i, int count, byte[] d, Kind kind, int list, int classes, int covBase, in Lk lk, bool gsub)
        {
            for (var k = 0; k < count; k++)
            {
                i = Prev(b, i, lk, gsub);
                if (i < 0 || !Matches(d, kind, list, k, b[i].Id, classes, covBase))
                    return false;
            }
            return true;
        }

        bool MatchAhead(OtBuffer b, int i, int count, byte[] d, Kind kind, int list, int classes, int covBase, in Lk lk, bool gsub)
        {
            for (var k = 0; k < count; k++)
            {
                i = Next(b, i, lk, gsub);
                if (i < 0 || !Matches(d, kind, list, k, b[i].Id, classes, covBase))
                    return false;
            }
            return true;
        }

        // ── Substitutions ───────────────────────────────────────────

        bool Substitute(byte[] d, int type, int sub, in Lk lk, OtBuffer b, ref int i)
        {
            var glyph = b[i].Id;
            int c;
            switch (type)
            {
                case 1:
                    if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                        return false;
                    Replace(b, i, U16(d, sub) == 1 ? (glyph + S16(d, sub + 4)) & 0xFFFF : U16(d, sub + 6 + c * 2));
                    i++;
                    return true;
                case 2:
                {
                    if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                        return false;
                    var sequence = sub + U16(d, sub + 6 + c * 2);
                    var n = U16(d, sequence);
                    if (n == 0)
                    {
                        b.RemoveAt(i);
                        return true;
                    }
                    var model = b[i];
                    Replace(b, i, U16(d, sequence + 2));
                    for (var k = 1; k < n; k++)
                    {
                        var extra = model;
                        extra.Multiplied = true;
                        extra.LigComp = (byte)k;
                        b.Insert(i + k, extra);
                        Replace(b, i + k, U16(d, sequence + 2 + k * 2));
                    }
                    b[i].Multiplied = n > 1;
                    i += n;
                    return true;
                }
                case 3:
                {
                    if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                        return false;
                    var set = sub + U16(d, sub + 6 + c * 2);
                    if (U16(d, set) == 0)
                        return false;
                    Replace(b, i, U16(d, set + 2));
                    i++;
                    return true;
                }
                case 4:
                {
                    if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                        return false;
                    var set = sub + U16(d, sub + 6 + c * 2);
                    for (int k = 0, n = U16(d, set); k < n; k++)
                    {
                        var ligature = set + U16(d, set + 2 + k * 2);
                        var parts = U16(d, ligature + 2);
                        if (!MatchInput(b, i, parts, d, Kind.Glyph, ligature + 4, -1, 0, lk, true))
                            continue;
                        Ligate(b, parts, U16(d, ligature));
                        i++;
                        return true;
                    }
                    return false;
                }
                case 5:
                    return Context(d, true, false, sub, lk, b, ref i);
                case 6:
                    return Context(d, true, true, sub, lk, b, ref i);
                case 8:
                {
                    if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                        return false;
                    int back = U16(d, sub + 4), backList = sub + 6;
                    int ahead = U16(d, backList + back * 2), aheadList = backList + back * 2 + 2;
                    int count = U16(d, aheadList + ahead * 2), list = aheadList + ahead * 2 + 2;
                    if (c >= count || !MatchBack(b, i, back, d, Kind.Coverage, backList, -1, sub, lk, true) ||
                        !MatchAhead(b, i, ahead, d, Kind.Coverage, aheadList, -1, sub, lk, true))
                        return false;
                    Replace(b, i, U16(d, list + c * 2));
                    return true;
                }
            }
            return false;
        }

        /// <summary>Joins the glyphs in _match into one. Marks between them stay, behind the ligature, and remember which part they were on.</summary>
        void Ligate(OtBuffer b, int parts, int glyph)
        {
            _ligIds = _ligIds % 254 + 1;
            var id = (byte)_ligIds;
            int first = _match[0], last = _match[parts - 1], before = b[last].LigId;
            var cluster = b[first].Cluster;
            for (var k = first; k <= last; k++)
                cluster = Math.Min(cluster, b[k].Cluster);
            for (int k = first, part = 0; k <= last; k++)
            {
                b[k].Cluster = cluster;
                if (part < parts && _match[part] == k)
                {
                    part++;
                    continue;
                }
                b[k].LigId = id;
                b[k].LigComp = (byte)part;
            }
            // Marks right after the last part sit on it
            for (var k = last + 1; k < b.Count && b[k].Class == 3 && b[k].LigId == before; k++)
            {
                b[k].LigId = id;
                b[k].LigComp = (byte)parts;
            }
            b[first].Id = glyph;
            _present.Add(glyph);
            b[first].Class = (byte)(_classes >= 0 ? GlyphClass(glyph) : 2);
            b[first].LigId = id;
            b[first].LigComp = 0;
            b[first].Code = 0;
            for (var k = parts - 1; k >= 1; k--)
                b.RemoveAt(_match[k]);
        }

        // ── Contexts ────────────────────────────────────────────────

        /// <summary>Contextual (chain false) and chained contextual lookups, of substitutions or of positions.</summary>
        bool Context(byte[] d, bool gsub, bool chain, int sub, in Lk lk, OtBuffer b, ref int i)
        {
            int format = U16(d, sub), glyph = b[i].Id, c;
            if (format == 3)
            {
                if (!chain)
                {
                    int n = U16(d, sub + 2), records = U16(d, sub + 4);
                    if (n == 0 || Cov(d, sub + U16(d, sub + 6), glyph) < 0 || !MatchInput(b, i, n, d, Kind.Coverage, sub + 8, -1, sub, lk, gsub))
                        return false;
                    Apply(d, gsub, sub + 6 + n * 2, records, n, b, ref i);
                    return true;
                }
                int back = U16(d, sub + 2), backList = sub + 4;
                int input = U16(d, backList + back * 2), inputList = backList + back * 2 + 2;
                int ahead = U16(d, inputList + input * 2), aheadList = inputList + input * 2 + 2;
                int count = U16(d, aheadList + ahead * 2), recordList = aheadList + ahead * 2 + 2;
                if (input == 0 || Cov(d, sub + U16(d, inputList), glyph) < 0 ||
                    !MatchInput(b, i, input, d, Kind.Coverage, inputList + 2, -1, sub, lk, gsub) ||
                    !MatchBack(b, i, back, d, Kind.Coverage, backList, -1, sub, lk, gsub) ||
                    !MatchAhead(b, _match[input - 1], ahead, d, Kind.Coverage, aheadList, -1, sub, lk, gsub))
                    return false;
                Apply(d, gsub, recordList, count, input, b, ref i);
                return true;
            }
            if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                return false;
            if (format == 1)
            {
                if (c >= U16(d, sub + 4))
                    return false;
                var set = Offset(d, sub, sub + 6 + c * 2);
                return set >= 0 && Rules(d, gsub, chain, set, Kind.Glyph, -1, -1, -1, lk, b, ref i);
            }
            if (format != 2)
                return false;
            if (!chain)
            {
                var classes = Offset(d, sub, sub + 4);
                var cls = ClassOf(d, classes, glyph);
                if (cls >= U16(d, sub + 6))
                    return false;
                var set = Offset(d, sub, sub + 8 + cls * 2);
                return set >= 0 && Rules(d, gsub, false, set, Kind.Class, -1, classes, -1, lk, b, ref i);
            }
            int backClasses = Offset(d, sub, sub + 4), inputClasses = Offset(d, sub, sub + 6), aheadClasses = Offset(d, sub, sub + 8);
            var inputClass = ClassOf(d, inputClasses, glyph);
            if (inputClass >= U16(d, sub + 10))
                return false;
            var chainSet = Offset(d, sub, sub + 12 + inputClass * 2);
            return chainSet >= 0 && Rules(d, gsub, true, chainSet, Kind.Class, backClasses, inputClasses, aheadClasses, lk, b, ref i);
        }

        bool Rules(byte[] d, bool gsub, bool chain, int set, Kind kind, int backClasses, int inputClasses, int aheadClasses, in Lk lk, OtBuffer b, ref int i)
        {
            for (int r = 0, n = U16(d, set); r < n; r++)
            {
                var rule = set + U16(d, set + 2 + r * 2);
                int back = 0, backList = 0, ahead = 0, aheadList = 0, input, inputList, count, records;
                if (chain)
                {
                    back = U16(d, rule);
                    backList = rule + 2;
                    input = U16(d, backList + back * 2);
                    inputList = backList + back * 2 + 2;
                    if (input == 0)
                        continue;
                    ahead = U16(d, inputList + (input - 1) * 2);
                    aheadList = inputList + (input - 1) * 2 + 2;
                    count = U16(d, aheadList + ahead * 2);
                    records = aheadList + ahead * 2 + 2;
                }
                else
                {
                    input = U16(d, rule);
                    count = U16(d, rule + 2);
                    inputList = rule + 4;
                    records = inputList + (input - 1) * 2;
                    if (input == 0)
                        continue;
                }
                if (!MatchInput(b, i, input, d, kind, inputList, inputClasses, 0, lk, gsub))
                    continue;
                if (chain && (!MatchBack(b, i, back, d, kind, backList, backClasses, 0, lk, gsub) ||
                              !MatchAhead(b, _match[input - 1], ahead, d, kind, aheadList, aheadClasses, 0, lk, gsub)))
                    continue;
                Apply(d, gsub, records, count, input, b, ref i);
                return true;
            }
            return false;
        }

        /// <summary>Applies the lookups of a matched context at the places it names. Glyphs that they add or take away move the places after them (as HarfBuzz).</summary>
        void Apply(byte[] d, bool gsub, int records, int recordCount, int count, OtBuffer b, ref int i)
        {
            Span<int> at = stackalloc int[MaxContext];
            for (var k = 0; k < count; k++)
                at[k] = _match[k];
            var end = at[count - 1] + 1;
            if (_depth < MaxDepth)
            {
                _depth++;
                for (var r = 0; r < recordCount; r++)
                {
                    int sequence = U16(d, records + r * 4), lookup = U16(d, records + r * 4 + 2);
                    if (sequence >= count || at[sequence] >= b.Count)
                        continue;
                    var before = b.Count;
                    Nested(d, gsub, lookup, b, at[sequence]);
                    var delta = b.Count - before;
                    if (delta == 0)
                        continue;
                    end += delta;
                    var next = sequence + 1;
                    if (delta > 0)
                    {
                        if (count + delta > MaxContext)
                            break;
                        for (var k = count - 1; k >= next; k--)
                            at[k + delta] = at[k];
                    }
                    else
                    {
                        delta = Math.Max(delta, next - count);
                        next -= delta;
                        for (var k = next; k < count; k++)
                            at[k + delta] = at[k];
                    }
                    next += delta;
                    count += delta;
                    for (var k = sequence + 1; k < next; k++)
                        at[k] = at[k - 1] + 1;
                    for (; next < count; next++)
                        at[next] += delta;
                }
                _depth--;
            }
            // Glyphs that were taken away may leave the end at the start, where a new glyph now is
            i = Math.Max(end, i);
        }

        void Nested(byte[] d, bool gsub, int index, OtBuffer b, int at)
        {
            var lookup = LookupAt(d, index);
            if (lookup < 0)
                return;
            var lk = Props(d, lookup, -1);
            if (!Skips(b[at], lk, gsub))
                ApplyAt(d, gsub, lookup, lk, b, ref at, ReachOf(d, gsub, index, lookup));
        }

        // ── Positions ───────────────────────────────────────────────

        void Value(byte[] d, int at, int format, ref OtGlyph g)
        {
            if ((format & 1) != 0)
            {
                g.X += S16(d, at) * _unit;
                at += 2;
            }
            if ((format & 2) != 0)
            {
                g.Y += S16(d, at) * _unit;
                at += 2;
            }
            if ((format & 4) != 0)
                g.Advance += S16(d, at) * _unit;
        }

        bool Position(byte[] d, int type, int sub, in Lk lk, OtBuffer b, ref int i)
        {
            var glyph = b[i].Id;
            int c;
            switch (type)
            {
                case 1:
                {
                    if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                        return false;
                    var format = U16(d, sub + 4);
                    Value(d, U16(d, sub) == 1 ? sub + 6 : sub + 8 + c * ValueSize(format), format, ref b[i]);
                    i++;
                    return true;
                }
                case 2:
                {
                    if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                        return false;
                    var j = Next(b, i, lk, false);
                    if (j < 0)
                        return false;
                    int format1 = U16(d, sub + 4), format2 = U16(d, sub + 6), size1 = ValueSize(format1), size2 = ValueSize(format2), record;
                    if (U16(d, sub) == 1)
                    {
                        if (c >= U16(d, sub + 8))
                            return false;
                        var set = sub + U16(d, sub + 10 + c * 2);
                        int step = 2 + size1 + size2, lo = 0, hi = U16(d, set) - 1, second = b[j].Id;
                        record = -1;
                        while (lo <= hi)
                        {
                            int mid = (lo + hi) >> 1, g = U16(d, set + 2 + mid * step);
                            if (g < second)
                                lo = mid + 1;
                            else if (g > second)
                                hi = mid - 1;
                            else
                            {
                                record = set + 2 + mid * step + 2;
                                break;
                            }
                        }
                        if (record < 0)
                            return false;
                    }
                    else
                    {
                        int c1 = ClassOf(d, Offset(d, sub, sub + 8), glyph), c2 = ClassOf(d, Offset(d, sub, sub + 10), b[j].Id);
                        int rows = U16(d, sub + 12), columns = U16(d, sub + 14);
                        if (c1 >= rows || c2 >= columns)
                            return false;
                        record = sub + 16 + (c1 * columns + c2) * (size1 + size2);
                    }
                    Value(d, record, format1, ref b[i]);
                    Value(d, record + size1, format2, ref b[j]);
                    i = format2 != 0 ? j + 1 : j;
                    return true;
                }
                case 4:
                case 5:
                {
                    if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                        return false;
                    // The glyph it sits on: the one before, past other marks
                    var j = i - 1;
                    while (j >= 0 && b[j].Class == 3)
                        j--;
                    int on;
                    if (j < 0 || (on = Cov(d, sub + U16(d, sub + 4), b[j].Id)) < 0)
                        return false;
                    int classes = U16(d, sub + 6), marks = sub + U16(d, sub + 8), bases = sub + U16(d, sub + 10);
                    if (type == 4)
                        return Attach(d, marks, c, bases, bases + 2 + on * classes * 2, classes, b, ref i, j);
                    var attach = bases + U16(d, bases + 2 + on * 2);
                    var parts = U16(d, attach);
                    if (parts == 0)
                        return false;
                    var part = b[j].LigId != 0 && b[j].LigId == b[i].LigId && b[i].LigComp > 0 ? Math.Min(parts, b[i].LigComp) - 1 : parts - 1;
                    return Attach(d, marks, c, attach, attach + 2 + part * classes * 2, classes, b, ref i, j);
                }
                case 6:
                {
                    if ((c = Cov(d, sub + U16(d, sub + 2), glyph)) < 0)
                        return false;
                    var under = lk;
                    under.Flag &= ~0xE;
                    var j = Prev(b, i, under, false);
                    if (j < 0 || b[j].Class != 3)
                        return false;
                    int id1 = b[i].LigId, id2 = b[j].LigId, part1 = b[i].LigComp, part2 = b[j].LigComp;
                    var same = id1 == id2 ? id1 == 0 || part1 == part2 : id1 > 0 && part1 == 0 || id2 > 0 && part2 == 0;
                    int on;
                    if (!same || (on = Cov(d, sub + U16(d, sub + 4), b[j].Id)) < 0)
                        return false;
                    int classes = U16(d, sub + 6), marks = sub + U16(d, sub + 8), others = sub + U16(d, sub + 10);
                    return Attach(d, marks, c, others, others + 2 + on * classes * 2, classes, b, ref i, j);
                }
                case 7:
                    return Context(d, false, false, sub, lk, b, ref i);
                case 8:
                    return Context(d, false, true, sub, lk, b, ref i);
            }
            return false;
        }

        /// <summary>Moves mark i so that its anchor lies on the anchor of glyph j (row: the anchors of j, one per mark class, counted from table).</summary>
        bool Attach(byte[] d, int marks, int mark, int table, int row, int classes, OtBuffer b, ref int i, int j)
        {
            var record = marks + 2 + mark * 4;
            var cls = U16(d, record);
            if (cls >= classes)
                return false;
            var offset = U16(d, row + cls * 2);
            if (offset == 0)
                return false;
            int anchor = table + offset, own = marks + U16(d, record + 2);
            b[i].X = (S16(d, anchor + 2) - S16(d, own + 2)) * _unit;
            b[i].Y = (S16(d, anchor + 4) - S16(d, own + 4)) * _unit;
            b[i].Attach = i - j;
            i++;
            return true;
        }

        // ── Closure (for the baker) ─────────────────────────────────

        /// <summary>Adds the glyphs that the substitutions of the shaper can make out of the given ones, in any script.</summary>
        public void Close(HashSet<int> glyphs)
        {
            var d = _gsub;
            if (d == null)
                return;
            var lookups = new HashSet<int>();
            int scripts = U16(d, 4), features = U16(d, 6);
            for (int i = 0, n = U16(d, scripts); i < n; i++)
            {
                var script = scripts + U16(d, scripts + 2 + i * 6 + 4);
                var systems = new List<int>();
                if (U16(d, script) != 0)
                    systems.Add(script + U16(d, script));
                for (int k = 0, m = U16(d, script + 2); k < m; k++)
                    systems.Add(script + U16(d, script + 4 + k * 6 + 4));
                foreach (var system in systems)
                    for (int k = -1, m = U16(d, system + 4); k < m; k++)
                    {
                        var index = k < 0 ? U16(d, system + 2) : U16(d, system + 6 + k * 2);
                        if (index == 0xFFFF)
                            continue;
                        var record = features + 2 + index * 6;
                        var at = Array.IndexOf(Tags, (uint)U32(d, record));
                        if (k >= 0 && (at < 0 || (Substitutions & 1 << at) == 0))
                            continue;
                        var feature = features + U16(d, record + 4);
                        for (int j = 0, count = U16(d, feature + 2); j < count; j++)
                            lookups.Add(U16(d, feature + 4 + j * 2));
                    }
            }
            // Lookups that contexts call
            for (var grew = true; grew;)
            {
                var before = lookups.Count;
                foreach (var index in lookups.ToArrayOf())
                    foreach (var (type, sub) in Subtables(d, index))
                        if (type is 5 or 6)
                            CalledBy(d, type, sub, lookups);
                grew = lookups.Count > before;
            }
            for (var grew = true; grew;)
            {
                var before = glyphs.Count;
                foreach (var index in lookups)
                    foreach (var (type, sub) in Subtables(d, index))
                        CloseSubtable(d, type, sub, glyphs);
                grew = glyphs.Count > before;
            }
        }

        static IEnumerable<(int type, int sub)> Subtables(byte[] d, int index)
        {
            var lookup = LookupAt(d, index);
            if (lookup < 0)
                yield break;
            int type = U16(d, lookup), count = U16(d, lookup + 4);
            for (var k = 0; k < count; k++)
            {
                int t = type, sub = lookup + U16(d, lookup + 6 + k * 2);
                if (t == 7)
                {
                    t = U16(d, sub + 2);
                    sub += U32(d, sub + 4);
                }
                yield return (t, sub);
            }
        }

        static void CalledBy(byte[] d, int type, int sub, HashSet<int> into)
        {
            void Records(int at, int count)
            {
                for (var k = 0; k < count; k++)
                    into.Add(U16(d, at + k * 4 + 2));
            }

            var format = U16(d, sub);
            if (format == 3)
            {
                if (type == 5)
                {
                    var n = U16(d, sub + 2);
                    Records(sub + 6 + n * 2, U16(d, sub + 4));
                    return;
                }
                int back = U16(d, sub + 2), input = U16(d, sub + 4 + back * 2), ahead = U16(d, sub + 6 + back * 2 + input * 2);
                var at = sub + 8 + back * 2 + input * 2 + ahead * 2;
                Records(at + 2, U16(d, at));
                return;
            }
            int sets = format == 1 ? sub + 4 : type == 5 ? sub + 6 : sub + 10;
            for (int s = 0, n = U16(d, sets); s < n; s++)
            {
                var set = Offset(d, sub, sets + 2 + s * 2);
                if (set < 0)
                    continue;
                for (int r = 0, m = U16(d, set); r < m; r++)
                {
                    var rule = set + U16(d, set + 2 + r * 2);
                    if (type == 5)
                    {
                        int input = U16(d, rule), count = U16(d, rule + 2);
                        Records(rule + 4 + (input - 1) * 2, count);
                        continue;
                    }
                    var back = U16(d, rule);
                    var inputAt = rule + 2 + back * 2;
                    var aheadAt = inputAt + 2 + (U16(d, inputAt) - 1) * 2;
                    var countAt = aheadAt + 2 + U16(d, aheadAt) * 2;
                    Records(countAt + 2, U16(d, countAt));
                }
            }
        }

        static void CloseSubtable(byte[] d, int type, int sub, HashSet<int> glyphs)
        {
            switch (type)
            {
                case 1:
                    foreach (var (g, c) in Covered(d, sub + U16(d, sub + 2)).ToArrayOf())
                        if (glyphs.Contains(g))
                            glyphs.Add(U16(d, sub) == 1 ? (g + S16(d, sub + 4)) & 0xFFFF : U16(d, sub + 6 + c * 2));
                    break;
                case 2:
                case 3:
                    foreach (var (g, c) in Covered(d, sub + U16(d, sub + 2)).ToArrayOf())
                    {
                        if (!glyphs.Contains(g))
                            continue;
                        var set = sub + U16(d, sub + 6 + c * 2);
                        for (int k = 0, n = type == 2 ? U16(d, set) : Math.Min(1, U16(d, set)); k < n; k++)
                            glyphs.Add(U16(d, set + 2 + k * 2));
                    }
                    break;
                case 4:
                    foreach (var (g, c) in Covered(d, sub + U16(d, sub + 2)).ToArrayOf())
                    {
                        if (!glyphs.Contains(g))
                            continue;
                        var set = sub + U16(d, sub + 6 + c * 2);
                        for (int k = 0, n = U16(d, set); k < n; k++)
                        {
                            var ligature = set + U16(d, set + 2 + k * 2);
                            var all = true;
                            for (int p = 1, parts = U16(d, ligature + 2); p < parts && all; p++)
                                all = glyphs.Contains(U16(d, ligature + 4 + (p - 1) * 2));
                            if (all)
                                glyphs.Add(U16(d, ligature));
                        }
                    }
                    break;
                case 8:
                {
                    int back = U16(d, sub + 4), ahead = U16(d, sub + 6 + back * 2);
                    var list = sub + 8 + back * 2 + ahead * 2;
                    foreach (var (g, c) in Covered(d, sub + U16(d, sub + 2)).ToArrayOf())
                        if (glyphs.Contains(g) && c < U16(d, list))
                            glyphs.Add(U16(d, list + 2 + c * 2));
                    break;
                }
            }
        }
    }

    static class OtEnumerable
    {
        /// <summary>A copy, so that the set can grow while it is walked.</summary>
        public static T[] ToArrayOf<T>(this IEnumerable<T> items) => new List<T>(items).ToArray();
    }
}
