using System.Collections.Generic;
using System.Linq;

namespace Zaffre.UI.EditorTools
{
    /// <summary>
    /// Kerning: how much two neighboring glyphs move together or apart. Read from the kern feature of GPOS, or from the kern table of older fonts.
    /// Pair adjustments (lookup type 2, also inside an extension) are known. Contextual kerning is not.
    /// </summary>
    public sealed partial class SfntFont
    {
        /// <summary>One subtable. Either single pairs, or a table of values by the class of each glyph.</summary>
        sealed class Pairs
        {
            public readonly Dictionary<(int first, int second), int> Single = new();
            public readonly Dictionary<int, int> First = new(), Second = new();
            public int[] Values;
            public int Columns;

            public bool TryGet(int first, int second, out int value)
            {
                if (Values == null)
                    return Single.TryGetValue((first, second), out value);
                value = 0;
                // Class 0 is "any other glyph". The next subtable may know better
                if (!First.TryGetValue(first, out var row) || !Second.TryGetValue(second, out var column) || column == 0)
                    return false;
                value = Values[row * Columns + column];
                return true;
            }
        }

        List<List<Pairs>> _kerning;

        List<List<Pairs>> KerningLookups
        {
            get
            {
                if (_kerning != null)
                    return _kerning;
                _kerning = new List<List<Pairs>>();
                if (_tables.TryGetValue("GPOS", out var gpos))
                    ReadGpos(gpos.at);
                if (_kerning.Count == 0 && _tables.TryGetValue("kern", out var kern))
                    ReadKern(kern.at);
                return _kerning;
            }
        }

        /// <summary>Change to the advance of first when second follows it (font units, usually negative).</summary>
        public int Kerning(int first, int second)
        {
            var sum = 0;
            foreach (var lookup in KerningLookups)
                foreach (var pairs in lookup)
                    if (pairs.TryGet(first, second, out var value))
                    {
                        sum += value;
                        break;
                    }
            return sum;
        }

        /// <summary>All glyphs that can come first, and all that can come second, in a kerned pair.</summary>
        public (HashSet<int> first, HashSet<int> second) KernedGlyphs()
        {
            HashSet<int> first = new(), second = new();
            foreach (var pairs in KerningLookups.SelectMany(l => l))
            {
                foreach (var pair in pairs.Single.Keys)
                {
                    first.Add(pair.first);
                    second.Add(pair.second);
                }
                first.UnionWith(pairs.First.Keys);
                second.UnionWith(pairs.Second.Keys);
            }
            return (first, second);
        }

        // ── GPOS ────────────────────────────────────────────────────

        void ReadGpos(int at)
        {
            int scripts = at + U16(at + 4), features = at + U16(at + 6), lookups = at + U16(at + 8);
            // Every script in its default language. Fonts either repeat the same lookups here or have one for each script
            var used = new SortedSet<int>();
            for (int i = 0, n = U16(scripts); i < n; i++)
            {
                var script = scripts + U16(scripts + 2 + i * 6 + 4);
                var language = U16(script);
                if (language == 0 && U16(script + 2) > 0)
                    language = U16(script + 4 + 4);
                if (language == 0)
                    continue;
                for (int k = 0, count = U16(script + language + 4); k < count; k++)
                {
                    var record = features + 2 + U16(script + language + 6 + k * 2) * 6;
                    if (Tag(record) != "kern")
                        continue;
                    var feature = features + U16(record + 4);
                    for (int j = 0, m = U16(feature + 2); j < m; j++)
                        used.Add(U16(feature + 4 + j * 2));
                }
            }

            foreach (var index in used)
            {
                var lookup = lookups + U16(lookups + 2 + index * 2);
                var list = new List<Pairs>();
                for (int i = 0, n = U16(lookup + 4); i < n; i++)
                {
                    int type = U16(lookup), sub = lookup + U16(lookup + 6 + i * 2);
                    if (type == 9)
                    {
                        type = U16(sub + 2);
                        sub += (int)U32(sub + 4);
                    }
                    if (type == 2)
                        list.Add(ReadPairs(sub));
                }
                if (list.Count > 0)
                    _kerning.Add(list);
            }
        }

        Pairs ReadPairs(int at)
        {
            var pairs = new Pairs();
            int format1 = U16(at + 4), format2 = U16(at + 6);
            int size1 = ValueSize(format1), step = size1 + ValueSize(format2);
            var covered = Coverage(at + U16(at + 2));
            // Only the advance of the first glyph counts. It comes after its placement in x and y
            int Advance(int value) => (format1 & 4) != 0 ? S16(value + ValueSize(format1 & 3)) : 0;
            if (U16(at) == 1)
            {
                for (var i = 0; i < covered.Count; i++)
                {
                    var set = at + U16(at + 10 + i * 2);
                    for (int k = 0, n = U16(set); k < n; k++)
                    {
                        var record = set + 2 + k * (2 + step);
                        pairs.Single.TryAdd((covered[i], U16(record)), Advance(record + 2));
                    }
                }
                return pairs;
            }

            Classes(at + U16(at + 8), pairs.First);
            var keep = new HashSet<int>(covered);
            foreach (var glyph in pairs.First.Keys.Where(g => !keep.Contains(g)).ToArray())
                pairs.First.Remove(glyph);
            foreach (var glyph in covered)
                pairs.First.TryAdd(glyph, 0);
            Classes(at + U16(at + 10), pairs.Second);
            int rows = U16(at + 12);
            pairs.Columns = U16(at + 14);
            pairs.Values = new int[rows * pairs.Columns];
            for (var i = 0; i < pairs.Values.Length; i++)
                pairs.Values[i] = Advance(at + 16 + i * step);
            return pairs;
        }

        /// <summary>Size of a value record: two bytes for every bit of its format.</summary>
        static int ValueSize(int format)
        {
            var size = 0;
            for (; format != 0; format &= format - 1)
                size += 2;
            return size;
        }

        /// <summary>The glyphs of a coverage table, in the order of their index.</summary>
        List<int> Coverage(int at)
        {
            var glyphs = new List<int>();
            for (int i = 0, n = U16(at + 2); i < n; i++)
            {
                if (U16(at) == 1)
                {
                    glyphs.Add(U16(at + 4 + i * 2));
                    continue;
                }
                var range = at + 4 + i * 6;
                for (int g = U16(range), last = U16(range + 2); g <= last; g++)
                    glyphs.Add(g);
            }
            return glyphs;
        }

        void Classes(int at, Dictionary<int, int> to)
        {
            if (U16(at) == 1)
            {
                for (int i = 0, first = U16(at + 2), n = U16(at + 4); i < n; i++)
                    to[first + i] = U16(at + 6 + i * 2);
                return;
            }
            for (int i = 0, n = U16(at + 2); i < n; i++)
            {
                var range = at + 4 + i * 6;
                for (int g = U16(range), last = U16(range + 2); g <= last; g++)
                    to[g] = U16(range + 4);
            }
        }

        // ── kern ────────────────────────────────────────────────────

        /// <summary>Horizontal tables of format 0 (a list of pairs), with the header of Microsoft (version 0) or Apple (version 1.0).</summary>
        void ReadKern(int at)
        {
            var apple = U16(at) == 1;
            var count = apple ? (int)U32(at + 4) : U16(at + 2);
            at += apple ? 8 : 4;
            for (var i = 0; i < count; i++)
            {
                int length = apple ? (int)U32(at) : U16(at + 2), coverage = U16(at + 4), body = at + (apple ? 8 : 6);
                var usable = apple ? (coverage & 0xE0FF) == 0 : (coverage & 0xFF07) == 1;
                if (usable)
                {
                    var pairs = new Pairs();
                    for (int k = 0, n = U16(body); k < n; k++)
                    {
                        var pair = body + 8 + k * 6;
                        pairs.Single.TryAdd((U16(pair), U16(pair + 2)), S16(pair + 4));
                    }
                    _kerning.Add(new List<Pairs> { pairs });
                    // The length does not fit its 16 bits in fonts with many pairs
                    length = System.Math.Max(length, body + 8 + U16(body) * 6 - at);
                }
                at += length;
            }
        }
    }
}
