using System;
using System.Collections.Generic;
using System.Globalization;

namespace Zaffre.UI
{
    /// <summary>
    /// The Unicode Bidirectional Algorithm (UAX #9) for one paragraph: explicit embeddings, overrides and isolates, weak and neutral types, paired brackets,
    /// and the reordering of a line. The classes of characters come from a short table of the scripts and signs that need one, and from the
    /// general category for the rest. Main thread only.
    /// </summary>
    static class MsdfBidi
    {
        public enum B : byte
        {
            L, R, AL, EN, ES, ET, AN, CS, NSM, BN, B, S, WS, ON, LRE, LRO, RLE, RLO, PDF, LRI, RLI, FSI, PDI,
        }

        const int MaxDepth = 125;

        static readonly B[] Ascii = new B[128];

        /// <summary>Characters whose class the general category does not give, as (first, last, class), in order.</summary>
        static readonly (int first, int last, B type)[] Table =
        {
            (0x0080, 0x0084, B.BN), (0x0085, 0x0085, B.B), (0x0086, 0x009F, B.BN), (0x00A0, 0x00A0, B.CS), (0x00A2, 0x00A5, B.ET), (0x00AD, 0x00AD, B.BN),
            (0x00B0, 0x00B1, B.ET), (0x00B2, 0x00B3, B.EN), (0x00B9, 0x00B9, B.EN),
            (0x0590, 0x05FF, B.R), (0x0600, 0x0605, B.AN), (0x0606, 0x0607, B.ON), (0x0608, 0x0608, B.AL), (0x0609, 0x060A, B.ET), (0x060B, 0x060B, B.AL),
            (0x060C, 0x060C, B.CS), (0x060D, 0x060D, B.AL), (0x060E, 0x060F, B.ON), (0x0610, 0x065F, B.AL), (0x0660, 0x0669, B.AN), (0x066A, 0x066A, B.ET),
            (0x066B, 0x066C, B.AN), (0x066D, 0x06DC, B.AL), (0x06DD, 0x06DD, B.AN), (0x06DE, 0x06DE, B.ON), (0x06DF, 0x06E8, B.AL), (0x06E9, 0x06E9, B.ON),
            (0x06EA, 0x06EF, B.AL), (0x06F0, 0x06F9, B.EN), (0x06FA, 0x07BF, B.AL), (0x07C0, 0x085F, B.R), (0x0860, 0x08FF, B.AL),
            (0x0E3F, 0x0E3F, B.ET), (0x1680, 0x1680, B.WS), (0x2000, 0x200A, B.WS), (0x200B, 0x200D, B.BN), (0x200E, 0x200E, B.L), (0x200F, 0x200F, B.R),
            (0x2010, 0x2027, B.ON), (0x2028, 0x2028, B.WS), (0x2029, 0x2029, B.B), (0x202A, 0x202A, B.LRE), (0x202B, 0x202B, B.RLE), (0x202C, 0x202C, B.PDF),
            (0x202D, 0x202D, B.LRO), (0x202E, 0x202E, B.RLO), (0x202F, 0x202F, B.CS), (0x2030, 0x2034, B.ET), (0x2035, 0x2043, B.ON), (0x2044, 0x2044, B.CS),
            (0x2045, 0x205E, B.ON), (0x205F, 0x205F, B.WS), (0x2060, 0x2065, B.BN), (0x2066, 0x2066, B.LRI), (0x2067, 0x2067, B.RLI), (0x2068, 0x2068, B.FSI),
            (0x2069, 0x2069, B.PDI), (0x206A, 0x206F, B.BN), (0x2070, 0x2070, B.EN), (0x2074, 0x2079, B.EN), (0x207A, 0x207B, B.ES), (0x207C, 0x207E, B.ON),
            (0x2080, 0x2089, B.EN), (0x208A, 0x208B, B.ES), (0x208C, 0x208E, B.ON), (0x20A0, 0x20CF, B.ET), (0x2212, 0x2212, B.ES), (0x2213, 0x2213, B.ET),
            (0x2488, 0x249B, B.EN), (0x3000, 0x3000, B.WS), (0xFB1D, 0xFB28, B.R), (0xFB29, 0xFB29, B.ES), (0xFB2A, 0xFB4F, B.R), (0xFB50, 0xFDFF, B.AL),
            (0xFE50, 0xFE50, B.CS), (0xFE52, 0xFE52, B.CS), (0xFE55, 0xFE55, B.CS), (0xFE5F, 0xFE5F, B.ET), (0xFE62, 0xFE63, B.ES), (0xFE69, 0xFE6A, B.ET),
            (0xFE70, 0xFEFE, B.AL), (0xFEFF, 0xFEFF, B.BN), (0xFF03, 0xFF05, B.ET), (0xFF0B, 0xFF0B, B.ES), (0xFF0C, 0xFF0C, B.CS), (0xFF0D, 0xFF0D, B.ES),
            (0xFF0E, 0xFF0F, B.CS), (0xFF10, 0xFF19, B.EN), (0xFF1A, 0xFF1A, B.CS), (0xFFE0, 0xFFE1, B.ET), (0xFFE5, 0xFFE6, B.ET),
            (0x10800, 0x10CFF, B.R), (0x10D00, 0x10D3F, B.AL), (0x10D40, 0x10EBF, B.R), (0x10EC0, 0x10EFF, B.AL), (0x10F00, 0x10F2F, B.R),
            (0x10F30, 0x10F6F, B.AL), (0x10F70, 0x10FFF, B.R), (0x1D7CE, 0x1D7FF, B.EN), (0x1E800, 0x1EC6F, B.R), (0x1EC70, 0x1ECBF, B.AL),
            (0x1ECC0, 0x1ECFF, B.R), (0x1ED00, 0x1ED4F, B.AL), (0x1ED50, 0x1EDFF, B.R), (0x1EE00, 0x1EEFF, B.AL), (0x1EF00, 0x1EFFF, B.R),
            (0x1F100, 0x1F10A, B.EN),
        };

        static B[] _initial = new B[64], _types = new B[64];
        static int[] _pdi = new int[64], _initiator = new int[64], _kept = new int[64], _runOf = new int[64];
        static readonly List<(int start, int end)> Runs = new();
        static readonly List<int> Sequence = new();
        static readonly List<(int open, int close)> Pairs = new();
        static readonly Stack<(int closer, int at)> Openers = new();
        static readonly byte[] StackLevel = new byte[MaxDepth + 2];
        static readonly B[] StackOverride = new B[MaxDepth + 2];
        static readonly bool[] StackIsolate = new bool[MaxDepth + 2];

        static MsdfBidi()
        {
            for (var c = 0; c < 128; c++)
                Ascii[c] = c switch
                {
                    0x09 or 0x0B or 0x1F => B.S,
                    0x0A or 0x0D or >= 0x1C and <= 0x1E => B.B,
                    0x0C or 0x20 => B.WS,
                    < 0x20 or 0x7F => B.BN,
                    >= 0x23 and <= 0x25 => B.ET,
                    0x2B or 0x2D => B.ES,
                    0x2C or 0x2E or 0x2F or 0x3A => B.CS,
                    >= '0' and <= '9' => B.EN,
                    >= 'A' and <= 'Z' or >= 'a' and <= 'z' => B.L,
                    _ => B.ON,
                };
        }

        public static UnicodeCategory Category(int c) =>
            IsHangulOrHan(c) ? UnicodeCategory.OtherLetter :
            c < 0x10000 ? CharUnicodeInfo.GetUnicodeCategory((char)c) : CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(c), 0);

        /// <summary>Korean syllables and the common Chinese characters: letters, left to right. Common enough to be known without looking them up.</summary>
        static bool IsHangulOrHan(int c) => c is >= 0xAC00 and <= 0xD7A3 or >= 0x4E00 and <= 0x9FFF;

        public static B ClassOf(int c)
        {
            if (c < 0x80)
                return Ascii[c];
            if (IsHangulOrHan(c))
                return B.L;
            var category = Category(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
                return B.NSM;
            int lo = 0, hi = Table.Length - 1;
            while (lo <= hi)
            {
                var mid = (lo + hi) >> 1;
                if (c < Table[mid].first)
                    hi = mid - 1;
                else if (c > Table[mid].last)
                    lo = mid + 1;
                else
                    return Table[mid].type;
            }
            return category switch
            {
                UnicodeCategory.Format or UnicodeCategory.Control => B.BN,
                UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator => B.WS,
                UnicodeCategory.ParagraphSeparator => B.B,
                UnicodeCategory.CurrencySymbol => B.ET,
                UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation or
                    UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation or
                    UnicodeCategory.MathSymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol => B.ON,
                _ => B.L,
            };
        }

        /// <summary>Is it written from right to left (Hebrew, Arabic and the like)?</summary>
        public static bool IsRightToLeft(int c) => c >= 0x0590 && ClassOf(c) is B.R or B.AL;

        /// <summary>The mirror image of a character that has one (brackets, angle quotes), used in right to left text.</summary>
        public static int Mirror(int c) => c switch
        {
            '(' => ')', ')' => '(', '<' => '>', '>' => '<', '[' => ']', ']' => '[', '{' => '}', '}' => '{',
            0xAB => 0xBB, 0xBB => 0xAB, 0x2039 => 0x203A, 0x203A => 0x2039, 0x2045 => 0x2046, 0x2046 => 0x2045, 0x207D => 0x207E, 0x207E => 0x207D,
            0x208D => 0x208E, 0x208E => 0x208D, 0x2208 => 0x220B, 0x220B => 0x2208, 0x2264 => 0x2265, 0x2265 => 0x2264, 0x226A => 0x226B, 0x226B => 0x226A,
            >= 0x3008 and <= 0x3011 or >= 0x3014 and <= 0x301B => c ^ 1,
            0xFF08 => 0xFF09, 0xFF09 => 0xFF08, 0xFF1C => 0xFF1E, 0xFF1E => 0xFF1C, 0xFF3B => 0xFF3D, 0xFF3D => 0xFF3B, 0xFF5B => 0xFF5D, 0xFF5D => 0xFF5B,
            0xFF5F => 0xFF60, 0xFF60 => 0xFF5F, 0xFF62 => 0xFF63, 0xFF63 => 0xFF62,
            _ => c,
        };

        /// <summary>The closing bracket of an opening one, else 0.</summary>
        static int Closer(int c) => c switch
        {
            '(' => ')', '[' => ']', '{' => '}', 0x2045 => 0x2046, 0x207D => 0x207E, 0x208D => 0x208E, 0x2329 => 0x3009,
            >= 0x3008 and <= 0x3011 or >= 0x3014 and <= 0x301B => (c & 1) == 0 ? c + 1 : 0,
            0xFF08 => 0xFF09, 0xFF3B => 0xFF3D, 0xFF5B => 0xFF5D, 0xFF5F => 0xFF60, 0xFF62 => 0xFF63,
            _ => 0,
        };

        static bool IsCloser(int c) => c is ')' or ']' or '}' or 0x2046 or 0x207E or 0x208E or 0x232A or 0xFF09 or 0xFF3D or 0xFF5D or 0xFF60 or 0xFF63 ||
                                       c is >= 0x3008 and <= 0x3011 or >= 0x3014 and <= 0x301B && (c & 1) == 1;

        static bool IsIsolate(B t) => t is B.LRI or B.RLI or B.FSI;

        // ── Levels ──────────────────────────────────────────────────

        /// <summary>
        /// The embedding level of each of count characters (even: left to right, odd: right to left). direction: -1 from the first strong character,
        /// 0 left to right, 1 right to left. Returns the level of the paragraph.
        /// </summary>
        public static int Resolve(int[] codes, int count, int direction, byte[] levels)
        {
            if (_initial.Length < count)
            {
                var size = Math.Max(count, _initial.Length * 2);
                _initial = new B[size];
                _types = new B[size];
                _pdi = new int[size];
                _initiator = new int[size];
                _kept = new int[size];
                _runOf = new int[size];
            }
            var simple = true;
            for (var i = 0; i < count; i++)
            {
                var t = _types[i] = _initial[i] = ClassOf(codes[i]);
                simple &= t is B.L or B.EN or B.ES or B.ET or B.CS or B.WS or B.ON or B.S or B.BN or B.NSM;
            }
            var paragraph = direction >= 0 ? direction : FirstStrong(0, count);
            if (paragraph < 0)
                paragraph = 0;
            // Left to right text with nothing that could turn it: all at level 0
            if (simple && paragraph == 0)
            {
                Array.Clear(levels, 0, count);
                return 0;
            }
            MatchIsolates(count);
            Explicit(count, paragraph, levels);

            // X9: embedding controls and boundary neutrals are left out
            var kept = 0;
            for (var i = 0; i < count; i++)
                if (_types[i] != B.BN)
                    _kept[kept++] = i;

            // X10: runs of one level, joined into sequences across isolates
            Runs.Clear();
            for (var k = 0; k < kept; k++)
            {
                if (k == 0 || levels[_kept[k]] != levels[_kept[k - 1]])
                    Runs.Add((k, k + 1));
                else
                    Runs[^1] = (Runs[^1].start, k + 1);
                _runOf[_kept[k]] = Runs.Count - 1;
            }
            foreach (var run in Runs)
            {
                var first = _kept[run.start];
                if (_initial[first] == B.PDI && _initiator[first] >= 0)
                    continue;
                Sequence.Clear();
                for (var current = run;;)
                {
                    for (var k = current.start; k < current.end; k++)
                        Sequence.Add(_kept[k]);
                    var last = _kept[current.end - 1];
                    if (!IsIsolate(_initial[last]) || _pdi[last] < 0 || _types[_pdi[last]] == B.BN)
                        break;
                    current = Runs[_runOf[_pdi[last]]];
                }
                ResolveSequence(codes, levels, paragraph, kept);
            }

            // Characters that were left out take the level before them
            for (var i = 0; i < count; i++)
                if (_types[i] == B.BN)
                    levels[i] = i > 0 ? levels[i - 1] : (byte)paragraph;
            return paragraph;
        }

        /// <summary>0 or 1 for the first L, or R and AL, from from to to, past isolates. -1 if there is none.</summary>
        static int FirstStrong(int from, int to)
        {
            for (var i = from; i < to; i++)
            {
                var t = _initial[i];
                if (t == B.L)
                    return 0;
                if (t is B.R or B.AL)
                    return 1;
                if (IsIsolate(t))
                {
                    // Skip to the matching PDI
                    var depth = 1;
                    while (++i < to && depth > 0)
                    {
                        if (IsIsolate(_initial[i]))
                            depth++;
                        else if (_initial[i] == B.PDI)
                            depth--;
                    }
                    i--;
                }
            }
            return -1;
        }

        /// <summary>BD9: the PDI that closes each isolate initiator, and the other way round.</summary>
        static void MatchIsolates(int count)
        {
            Openers.Clear();
            for (var i = 0; i < count; i++)
            {
                _pdi[i] = _initiator[i] = -1;
                if (IsIsolate(_initial[i]))
                    Openers.Push((0, i));
                else if (_initial[i] == B.PDI && Openers.Count > 0)
                {
                    var opener = Openers.Pop().at;
                    _pdi[opener] = i;
                    _initiator[i] = opener;
                }
            }
        }

        /// <summary>X1 to X8.</summary>
        static void Explicit(int count, int paragraph, byte[] levels)
        {
            var top = 0;
            StackLevel[0] = (byte)paragraph;
            StackOverride[0] = B.ON;
            StackIsolate[0] = false;
            int overflowIsolates = 0, overflowEmbeddings = 0, validIsolates = 0;
            for (var i = 0; i < count; i++)
            {
                var t = _initial[i];
                switch (t)
                {
                    case B.RLE or B.LRE or B.RLO or B.LRO:
                    {
                        var level = t is B.RLE or B.RLO ? (StackLevel[top] + 1) | 1 : (StackLevel[top] + 2) & ~1;
                        if (level <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                        {
                            top++;
                            StackLevel[top] = (byte)level;
                            StackOverride[top] = t == B.RLO ? B.R : t == B.LRO ? B.L : B.ON;
                            StackIsolate[top] = false;
                        }
                        else if (overflowIsolates == 0)
                            overflowEmbeddings++;
                        levels[i] = StackLevel[top];
                        _types[i] = B.BN;
                        break;
                    }
                    case B.RLI or B.LRI or B.FSI:
                    {
                        levels[i] = StackLevel[top];
                        if (StackOverride[top] != B.ON)
                            _types[i] = StackOverride[top];
                        var rtl = t == B.RLI || t == B.FSI && FirstStrong(i + 1, _pdi[i] >= 0 ? _pdi[i] : count) == 1;
                        var level = rtl ? (StackLevel[top] + 1) | 1 : (StackLevel[top] + 2) & ~1;
                        if (level <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                        {
                            validIsolates++;
                            top++;
                            StackLevel[top] = (byte)level;
                            StackOverride[top] = B.ON;
                            StackIsolate[top] = true;
                        }
                        else
                            overflowIsolates++;
                        break;
                    }
                    case B.PDI:
                        if (overflowIsolates > 0)
                            overflowIsolates--;
                        else if (validIsolates > 0)
                        {
                            overflowEmbeddings = 0;
                            while (!StackIsolate[top])
                                top--;
                            top--;
                            validIsolates--;
                        }
                        levels[i] = StackLevel[top];
                        if (StackOverride[top] != B.ON)
                            _types[i] = StackOverride[top];
                        break;
                    case B.PDF:
                        if (overflowIsolates == 0)
                        {
                            if (overflowEmbeddings > 0)
                                overflowEmbeddings--;
                            else if (!StackIsolate[top] && top > 0)
                                top--;
                        }
                        levels[i] = StackLevel[top];
                        _types[i] = B.BN;
                        break;
                    case B.BN:
                        levels[i] = StackLevel[top];
                        break;
                    default:
                        levels[i] = StackLevel[top];
                        if (StackOverride[top] != B.ON)
                            _types[i] = StackOverride[top];
                        break;
                }
            }
        }

        /// <summary>W1 to I2 for the characters in Sequence. kept is how many of _kept there are.</summary>
        static void ResolveSequence(int[] codes, byte[] levels, int paragraph, int kept)
        {
            var s = Sequence;
            int n = s.Count, first = s[0], last = s[n - 1], level = levels[first];
            var at = Array.IndexOf(_kept, first, 0, kept);
            var before = at > 0 ? levels[_kept[at - 1]] : paragraph;
            var lastAt = Array.IndexOf(_kept, last, 0, kept);
            var after = IsIsolate(_initial[last]) ? paragraph : lastAt + 1 < kept ? levels[_kept[lastAt + 1]] : paragraph;
            B sos = (Math.Max(before, level) & 1) != 0 ? B.R : B.L, eos = (Math.Max(after, level) & 1) != 0 ? B.R : B.L;
            var e = (level & 1) != 0 ? B.R : B.L;
            var t = _types;

            // W1
            for (var k = 0; k < n; k++)
                if (t[s[k]] == B.NSM)
                    t[s[k]] = k == 0 ? sos : t[s[k - 1]] is B.LRI or B.RLI or B.FSI or B.PDI ? B.ON : t[s[k - 1]];
            // W2, W3
            var strong = sos;
            for (var k = 0; k < n; k++)
            {
                var type = t[s[k]];
                if (type is B.L or B.R or B.AL)
                    strong = type;
                else if (type == B.EN && strong == B.AL)
                    t[s[k]] = B.AN;
            }
            for (var k = 0; k < n; k++)
                if (t[s[k]] == B.AL)
                    t[s[k]] = B.R;
            // W4
            for (var k = 1; k < n - 1; k++)
            {
                B type = t[s[k]], prev = t[s[k - 1]], next = t[s[k + 1]];
                if (type == B.ES && prev == B.EN && next == B.EN)
                    t[s[k]] = B.EN;
                else if (type == B.CS && prev == next && prev is B.EN or B.AN)
                    t[s[k]] = prev;
            }
            // W5
            for (var k = 0; k < n; k++)
            {
                if (t[s[k]] != B.ET)
                    continue;
                var end = k;
                while (end < n && t[s[end]] == B.ET)
                    end++;
                if (k > 0 && t[s[k - 1]] == B.EN || end < n && t[s[end]] == B.EN)
                    for (var j = k; j < end; j++)
                        t[s[j]] = B.EN;
                k = end - 1;
            }
            // W6
            for (var k = 0; k < n; k++)
                if (t[s[k]] is B.ES or B.ET or B.CS)
                    t[s[k]] = B.ON;
            // W7
            strong = sos;
            for (var k = 0; k < n; k++)
            {
                var type = t[s[k]];
                if (type is B.L or B.R)
                    strong = type;
                else if (type == B.EN && strong == B.L)
                    t[s[k]] = B.L;
            }

            Brackets(codes, sos, e);

            // N1, N2
            for (var k = 0; k < n; k++)
            {
                if (!IsNeutral(t[s[k]]))
                    continue;
                var end = k;
                while (end < n && IsNeutral(t[s[end]]))
                    end++;
                B left = k == 0 ? sos : Strong(t[s[k - 1]]), right = end == n ? eos : Strong(t[s[end]]);
                var type = left == right ? left : e;
                for (var j = k; j < end; j++)
                    t[s[j]] = type;
                k = end - 1;
            }
            // I1, I2
            for (var k = 0; k < n; k++)
            {
                var type = t[s[k]];
                var l = levels[s[k]];
                if ((l & 1) == 0)
                    levels[s[k]] = (byte)(type == B.R ? l + 1 : type is B.AN or B.EN ? l + 2 : l);
                else if (type is B.L or B.EN or B.AN)
                    levels[s[k]] = (byte)(l + 1);
            }
        }

        static bool IsNeutral(B t) => t is B.B or B.S or B.WS or B.ON or B.LRI or B.RLI or B.FSI or B.PDI;

        /// <summary>The direction a resolved type counts as: numbers count as right to left. ON for neutrals.</summary>
        static B Strong(B t) => t switch
        {
            B.L => B.L,
            B.R or B.AL or B.EN or B.AN => B.R,
            _ => B.ON,
        };

        /// <summary>N0: a pair of brackets takes the direction of what is inside, or of the text around it.</summary>
        static void Brackets(int[] codes, B sos, B e)
        {
            var s = Sequence;
            var t = _types;
            Pairs.Clear();
            Openers.Clear();
            for (var k = 0; k < s.Count; k++)
            {
                if (t[s[k]] != B.ON)
                    continue;
                var c = codes[s[k]];
                var closer = Closer(c);
                if (closer != 0)
                {
                    if (Openers.Count == 63)
                        break;
                    Openers.Push((closer, k));
                    continue;
                }
                if (!IsCloser(c))
                    continue;
                if (c == 0x232A)
                    c = 0x3009;
                var found = -1;
                foreach (var opener in Openers)
                    if (opener.closer == c)
                    {
                        found = opener.at;
                        break;
                    }
                if (found < 0)
                    continue;
                while (Openers.Pop().at != found)
                {
                }
                Pairs.Add((found, k));
            }
            Pairs.Sort((a, b) => a.open.CompareTo(b.open));
            var opposite = e == B.L ? B.R : B.L;
            foreach (var (open, close) in Pairs)
            {
                var inside = B.ON;
                for (var k = open + 1; k < close && inside != e; k++)
                {
                    var type = Strong(t[s[k]]);
                    if (type != B.ON)
                        inside = type;
                }
                if (inside == B.ON)
                    continue;
                var type2 = e;
                if (inside != e)
                {
                    var context = sos;
                    for (var k = open - 1; k >= 0; k--)
                    {
                        var strong = Strong(t[s[k]]);
                        if (strong == B.ON)
                            continue;
                        context = strong;
                        break;
                    }
                    type2 = context == opposite ? opposite : e;
                }
                t[s[open]] = t[s[close]] = type2;
                for (var k = open + 1; k < s.Count && _initial[s[k]] == B.NSM; k++)
                    t[s[k]] = type2;
                for (var k = close + 1; k < s.Count && _initial[s[k]] == B.NSM; k++)
                    t[s[k]] = type2;
            }
        }

        // ── Lines ───────────────────────────────────────────────────

        /// <summary>L2: order holds 0 to count - 1 and becomes the order on screen, from left to right. levels are those of the items in logical order.</summary>
        public static void Reorder(byte[] levels, int[] order, int count)
        {
            int highest = 0, lowestOdd = 255;
            for (var i = 0; i < count; i++)
            {
                order[i] = i;
                highest = Math.Max(highest, levels[i]);
                if ((levels[i] & 1) != 0)
                    lowestOdd = Math.Min(lowestOdd, levels[i]);
            }
            for (var level = highest; level >= lowestOdd; level--)
                for (var i = 0; i < count; i++)
                {
                    if (levels[order[i]] < level)
                        continue;
                    var end = i;
                    while (end < count && levels[order[end]] >= level)
                        end++;
                    Array.Reverse(order, i, end - i);
                    i = end;
                }
        }
    }
}
