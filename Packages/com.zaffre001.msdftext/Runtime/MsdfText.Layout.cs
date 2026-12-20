using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Zaffre.UI
{
    // Layout: the text is read into characters (tags taken out), shaped into glyphs once, and broken into lines for each width.
    // Shaping goes paragraph by paragraph: bidi levels, scripts, Arabic joining and line break chances for the characters, then runs of one
    // level, script and source (baked font, fallback, sprite) are shaped. Glyphs stay in logical order until a line is put on screen.
    public sealed partial class MsdfText
    {
        struct Char
        {
            public int Code;
            public MsdfStyle Style;
            public byte Level, Script, Form;
            /// <summary>A line may break before it. Glued: never, not even inside a word that is too long.</summary>
            public bool Break, Glued;
            /// <summary>Where the glyph of the character to draw (<see cref="MsdfText.CodeOf"/>) is in the font asset. -1: not baked.</summary>
            public int Slot;
        }

        /// <summary>A glyph of the shaped text, in logical order. Sizes in canvas pixels.</summary>
        struct Shaped
        {
            public MsdfFont.Glyph Glyph;
            /// <summary>The first character it stands for.</summary>
            public int Char;
            /// <summary>Gap: letter spacing after it. X and Y: where it is drawn from where it stands (marks: from the glyph they sit on).</summary>
            public float Advance, Gap, X, Y;
            /// <summary>Marks: how many glyphs back the one they sit on is (0: none).</summary>
            public int Attach;
            public byte Level;
            public bool Space, Mark, Sprite;
        }

        struct Paragraph
        {
            /// <summary>Its glyphs. Size: the font size where it is, for the height of an empty line.</summary>
            public int Start, End;
            public byte Level;
            public float Size;
        }

        enum Source
        {
            Baked,
            Fallback,
            Sprite,
        }

        // Lists of structs that are changed where they are: List would copy each of them on every read
        readonly RefList<Char> _chars = new();
        readonly RefList<Shaped> _shaped = new();
        readonly List<Paragraph> _paragraphs = new();
        readonly List<string> _links = new();
        bool _shapeDirty = true, _hasSprites;
        /// <summary>The first glyph of the paragraph that is being shaped.</summary>
        int _paragraphStart;
        float _arranged = float.NaN, _natural;

        static readonly OtBuffer Buffer = new();
        static int[] _codes = new int[64], _order = new int[64];
        static byte[] _levels = new byte[64];
        static bool[] _joinsBefore = new bool[64], _joinsAfter = new bool[64];
        static float[] _x = new float[64], _y = new float[64];

        static void Fit<T>(ref T[] array, int count)
        {
            if (array.Length < count)
                array = new T[Math.Max(count, array.Length * 2)];
        }

        MsdfStyleSheet StyleSheetInUse => styleSheet != null ? styleSheet : MsdfStyleSheet.Default;

        // ── Shaping ─────────────────────────────────────────────────

        void Shape()
        {
            if (!_shapeDirty)
                return;
            _shapeDirty = false;
            _arranged = float.NaN;
            _chars.Clear();
            _shaped.Clear();
            _paragraphs.Clear();
            _links.Clear();
            _natural = 0f;
            if (font == null || string.IsNullOrEmpty(text))
                return;
            _hasSprites = sprites != null;
            var end = Read(richText ? MsdfStyleSheet.Expand(text, StyleSheetInUse) : text);
            var start = 0;
            var count = _chars.Count;
            for (var i = 0; i <= count; i++)
            {
                if (i < count && _chars[i].Code != '\n')
                    continue;
                AddParagraph(start, i, i < count ? _chars[i].Style.Size : end);
                start = i + 1;
            }
            MsdfFallback.Upload();
        }

        /// <summary>Fills _chars. Returns the font size at the end.</summary>
        float Read(string source)
        {
            var style = MsdfTags.Begin(fontSize);
            for (var i = 0; i < source.Length; i++)
            {
                int c = source[i];
                var own = style;
                if (richText && c == '<')
                {
                    var next = style;
                    if (MsdfTags.TryRead(source, i, fontSize, sprites, _links, ref next, out var tagEnd, out var kind))
                    {
                        i = tagEnd;
                        if (kind == MsdfTags.Kind.Style)
                        {
                            style = next;
                            continue;
                        }
                        if (kind == MsdfTags.Kind.Break)
                            c = '\n';
                        else
                        {
                            c = 0xFFFC;
                            own = next;
                        }
                    }
                }
                else if (char.IsHighSurrogate(source[i]) && i + 1 < source.Length && char.IsLowSurrogate(source[i + 1]))
                    c = char.ConvertToUtf32(source[i], source[++i]);
                if (c == '\r')
                    continue;
                if (MsdfScripts.IsSaraAm(c))
                {
                    // NIKHAHIT goes in front of the marks above the consonant, SARA AA stays
                    var at = _chars.Count;
                    while (at > 0 && MsdfScripts.IsAboveMark(_chars[at - 1].Code))
                        at--;
                    _chars.Insert(at, new Char { Code = MsdfScripts.Nikhahit(c), Style = own });
                    c--;
                }
                ref var added = ref _chars.AddNew();
                added.Code = c;
                added.Style = own;
            }
            return style.Size;
        }

        void AddParagraph(int start, int end, float size)
        {
            var n = end - start;
            var glyphs = _shaped.Count;
            var level = 0;
            if (n > 0)
            {
                Fit(ref _codes, n);
                Fit(ref _levels, n);
                for (var k = 0; k < n; k++)
                    _codes[k] = _chars[start + k].Code;
                level = MsdfBidi.Resolve(_codes, n, direction switch { MsdfDirection.LeftToRight => 0, MsdfDirection.RightToLeft => 1, _ => -1 }, _levels);

                // Signs and marks take the script before them, and at the start the first one there is
                var script = MsdfScripts.Common;
                var first = -1;
                var joins = false;
                for (var k = 0; k < n; k++)
                {
                    ref var c = ref _chars[start + k];
                    c.Level = _levels[k];
                    var own = MsdfScripts.ScriptOf(c.Code);
                    if (own > MsdfScripts.Inherited)
                    {
                        script = own;
                        if (first < 0)
                            first = k;
                    }
                    c.Script = script;
                    // Only letters of Arabic and the scripts after it join
                    joins |= c.Code is >= 0x0620 and <= 0x08FF;
                    c.Slot = font.SlotOf(CodeOf(start + k));
                }
                for (var k = 0; k < first; k++)
                    _chars[start + k].Script = _chars[start + first].Script;

                if (joins)
                    Join(start, end);
                FindBreaks(start, end);
                _paragraphStart = glyphs;
                ShapeRuns(start, end);
                for (var g = glyphs; g < _shaped.Count; g++)
                    ToPixels(g);
            }
            _paragraphs.Add(new Paragraph { Start = glyphs, End = _shaped.Count, Level = (byte)level, Size = size });

            // Without wrapping, a paragraph is one line
            float width = 0f, gap = 0f;
            var last = _shaped.Count;
            while (last > glyphs && _shaped[last - 1].Space)
                last--;
            for (var g = glyphs; g < last; g++)
            {
                ref readonly var s = ref _shaped[g];
                width += s.Advance + s.Gap;
                if (s.Advance + s.Gap > 0f)
                    gap = s.Gap;
            }
            _natural = Mathf.Max(_natural, width - gap);
        }

        /// <summary>The forms of Arabic letters, from the letters they join (ArabicShaping.txt).</summary>
        void Join(int start, int end)
        {
            var n = end - start;
            Fit(ref _joinsBefore, n);
            Fit(ref _joinsAfter, n);
            Array.Clear(_joinsBefore, 0, n);
            Array.Clear(_joinsAfter, 0, n);
            int before = -1;
            var beforeType = 'U';
            for (var k = 0; k < n; k++)
            {
                var type = MsdfScripts.Joining(_chars[start + k].Code);
                if (type == 'T')
                    continue;
                if (before >= 0 && type is 'R' or 'D' or 'C' && beforeType is 'D' or 'L' or 'C')
                {
                    _joinsBefore[k] = true;
                    _joinsAfter[before] = true;
                }
                before = k;
                beforeType = type;
            }
            for (var k = 0; k < n; k++)
            {
                ref var c = ref _chars[start + k];
                c.Form = MsdfScripts.Joining(c.Code) is 'R' or 'D' or 'L'
                    ? (_joinsBefore[k], _joinsAfter[k]) switch
                    {
                        (true, true) => MsdfScripts.Medial,
                        (true, false) => MsdfScripts.Final,
                        (false, true) => MsdfScripts.Initial,
                        _ => MsdfScripts.Isolated,
                    }
                    : MsdfScripts.NoForm;
            }
        }

        void FindBreaks(int start, int end)
        {
            var keepHangul = lineBreak == MsdfLineBreak.Word;
            for (var i = start; i < end; i++)
            {
                ref var c = ref _chars[i];
                if (i == start)
                    continue;
                int before = _chars[i - 1].Code, beforeBefore = i > start + 1 ? _chars[i - 2].Code : 0;
                c.Glued = MsdfScripts.IsGlued(c.Code, before);
                c.Break = MsdfScripts.CanBreak(beforeBefore, before, c.Code, keepHangul);
            }
        }

        static bool IsJoiner(int c) => c is 0x200C or 0x200D;

        /// <summary>Characters that are not shaped at all. Joiners are, for they change the shapes of their neighbors.</summary>
        static bool IsDropped(int c) => MsdfScripts.IsIgnorable(c) && !IsJoiner(c);

        static bool IsMark(int c) => c >= 0x0300 && MsdfBidi.Category(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;

        /// <summary>The character to draw: a tab is a wide space, and in right to left text brackets turn around.</summary>
        int CodeOf(int i)
        {
            ref readonly var c = ref _chars[i];
            if (c.Code == '\t')
                return ' ';
            if ((c.Level & 1) == 0)
                return c.Code;
            var mirror = MsdfBidi.Mirror(c.Code);
            return mirror != c.Code && (font.HasCharacter(mirror) || !font.HasCharacter(c.Code)) ? mirror : c.Code;
        }

        Source SourceOf(int i)
        {
            ref readonly var c = ref _chars[i];
            if (c.Style.Sprite > 0 && _hasSprites)
                return Source.Sprite;
            return c.Slot >= 0 ? Source.Baked : Source.Fallback;
        }

        /// <summary>Splits the paragraph into runs of one level, script and source, and shapes each.</summary>
        void ShapeRuns(int start, int end)
        {
            for (var i = start; i < end;)
            {
                // A run starts at a character that is drawn. Joiners go with the run they are in
                var first = i;
                while (first < end && MsdfScripts.IsIgnorable(_chars[first].Code))
                    first++;
                if (first == end)
                    break;
                ref readonly var model = ref _chars[first];
                var source = SourceOf(first);
                var j = first + 1;
                for (; j < end; j++)
                {
                    ref readonly var c = ref _chars[j];
                    if (MsdfScripts.IsIgnorable(c.Code))
                        continue;
                    if (c.Level != model.Level || c.Script != model.Script || SourceOf(j) != source)
                        break;
                }
                switch (source)
                {
                    case Source.Baked:
                        ShapeBaked(i, j, model.Script, model.Level);
                        break;
                    case Source.Fallback:
                        ShapeFallback(i, j, model.Level);
                        break;
                    default:
                        for (var k = first; k < j; k++)
                            if (_chars[k].Style.Sprite > 0 && sprites.TryGlyph(_chars[k].Style.Sprite - 1, out var picture))
                                _shaped.Add(new Shaped { Glyph = picture, Char = k, Advance = picture.Advance, Level = model.Level, Sprite = true });
                        break;
                }
                i = j;
            }
        }

        void ShapeBaked(int from, int to, byte script, byte level)
        {
            var layout = font.Layout;
            var classes = layout != null && layout.HasClasses;
            var b = Buffer;
            b.Clear();
            var hidden = false;
            for (var k = from; k < to; k++)
            {
                ref readonly var c = ref _chars[k];
                if (IsDropped(c.Code))
                    continue;
                ref var g = ref b.AddNew();
                g.Cluster = k;
                g.Code = c.Code;
                g.Mask = OtLayout.Everywhere;
                if (IsJoiner(c.Code))
                {
                    g.Id = -1;
                    g.Slot = -1;
                    g.Hidden = true;
                    hidden = true;
                    continue;
                }
                g.Slot = c.Slot;
                g.Id = c.Slot >= 0 ? font.GlyphAt(c.Slot).Id : 0;
                if (script == MsdfScripts.Arabic && c.Form != MsdfScripts.NoForm)
                    g.Mask |= c.Form switch
                    {
                        MsdfScripts.Isolated => OtLayout.Isol,
                        MsdfScripts.Final => OtLayout.Fina,
                        MsdfScripts.Medial => OtLayout.Medi,
                        _ => OtLayout.Init,
                    };
                g.Class = (byte)(classes ? layout.GlyphClass(g.Id) : IsMark(c.Code) ? 3 : 1);
            }
            var tag = MsdfScripts.TagOf(script);
            var substituted = layout != null && layout.HasSubstitutions;
            if (substituted)
                layout.Substitute(b, layout.PlanFor(false, tag, ligatures ? OtLayout.Substitutions : OtLayout.Substitutions & ~(OtLayout.Liga | OtLayout.Clig)));
            // Joiners only took part in matching
            if (hidden)
            {
                var kept = 0;
                for (var k = 0; k < b.Count; k++)
                    if (!b[k].Hidden)
                    {
                        if (kept != k)
                            b[kept] = b[k];
                        kept++;
                    }
                b.Count = kept;
            }

            // Substitutions change the glyph but not where it is in the asset. A glyph that is not there is drawn as □
            var missing = default(MsdfFont.Glyph);
            var hasMissing = false;
            for (var k = 0; k < b.Count; k++)
            {
                ref var g = ref b[k];
                if (substituted && (g.Slot < 0 || font.GlyphAt(g.Slot).Id != g.Id))
                    g.Slot = font.SlotOfId(g.Id);
                if (g.Slot >= 0)
                    g.Advance = font.GlyphAt(g.Slot).Advance;
                else
                {
                    if (!hasMissing)
                        font.TryGlyph('□', out missing);
                    hasMissing = true;
                    g.Advance = missing.Advance;
                }
            }
            var positioned = layout != null && layout.HasPositions;
            if (positioned)
                layout.Position(b, layout.PlanFor(true, tag, OtLayout.Mark | OtLayout.Mkmk | OtLayout.Dist | OtLayout.Abvm | OtLayout.Blwm | (kerning ? OtLayout.Kern : 0)));
            // Fonts without a kern feature may have a table of pairs (fonts baked before 0.3 have only that)
            if (kerning && (level & 1) == 0 && font.HasKerningTable && (layout == null || !layout.Has(true, OtLayout.Kern)))
                for (int k = 1, before = 0; k < b.Count; k++)
                {
                    if (b[k].Class == 3)
                        continue;
                    b[before].Advance += font.KerningOfSlots(b[before].Slot, b[k].Slot);
                    before = k;
                }

            var start = _shaped.Count;
            for (var k = 0; k < b.Count; k++)
            {
                ref readonly var g = ref b[k];
                // Marks take no room
                var mark = g.Class == 3;
                var code = _chars[g.Cluster].Code;
                ref var shaped = ref _shaped.AddNew();
                shaped.Glyph = g.Slot >= 0 ? font.GlyphAt(g.Slot) : missing;
                shaped.Char = g.Cluster;
                shaped.Advance = mark ? 0f : code == '\t' ? g.Advance * 4f : g.Advance;
                shaped.X = g.X;
                shaped.Y = g.Y;
                shaped.Attach = g.Attach;
                shaped.Level = level;
                shaped.Mark = mark;
                shaped.Space = MsdfScripts.IsSpace(code) && shaped.Glyph.Plane.width <= 0f;
                if (mark && !positioned)
                    CenterOnBase(_shaped.Count - 1);
            }
            // Clusters only go forward: a glyph moved before the ones of an earlier character takes theirs
            for (var k = _shaped.Count - 2; k >= start; k--)
                if (_shaped[k].Char > _shaped[k + 1].Char)
                    _shaped[k].Char = _shaped[k + 1].Char;
        }

        /// <summary>Characters from the fallback have no layout tables: Arabic takes the presentation forms that device fonts have.</summary>
        void ShapeFallback(int from, int to, byte level)
        {
            for (var k = from; k < to; k++)
            {
                ref readonly var c = ref _chars[k];
                if (MsdfScripts.IsIgnorable(c.Code))
                    continue;
                var code = CodeOf(k);
                if (c.Script == MsdfScripts.Arabic && c.Form != MsdfScripts.NoForm)
                {
                    var next = k + 1;
                    while (next < to && IsDropped(_chars[next].Code))
                        next++;
                    var both = code == 0x0644 && next < to ? MsdfScripts.LamAlef(_chars[next].Code, c.Form) : 0;
                    if (both != 0)
                    {
                        code = both;
                        to = Math.Max(to, next + 1);
                        AddFallback(k, code, level);
                        k = next;
                        continue;
                    }
                    code = MsdfScripts.PresentationForm(code, c.Form);
                }
                AddFallback(k, code, level);
            }
        }

        void AddFallback(int k, int code, byte level)
        {
            font.TryGlyph(code, out var glyph);
            var shaped = new Shaped { Glyph = glyph, Char = k, Advance = glyph.Advance, Level = level };
            if (_chars[k].Code == '\t')
                shaped.Advance *= 4f;
            shaped.Space = MsdfScripts.IsSpace(_chars[k].Code) && glyph.Plane.width <= 0f;
            shaped.Mark = IsMark(code);
            if (shaped.Mark)
                shaped.Advance = 0f;
            _shaped.Add(shaped);
            if (shaped.Mark)
                CenterOnBase(_shaped.Count - 1);
        }

        /// <summary>
        /// A mark that the font does not place (no GPOS, or from the fallback) goes over the middle of the glyph before it, as HarfBuzz does without GPOS.
        /// The font still says how high it is.
        /// </summary>
        void CenterOnBase(int at)
        {
            for (var b = at - 1; b >= _paragraphStart; b--)
            {
                ref readonly var base_ = ref _shaped[b];
                if (base_.Mark)
                    continue;
                if (base_.Sprite || base_.Space)
                    return;
                ref var mark = ref _shaped[at];
                mark.Attach = at - b;
                mark.X = base_.Glyph.Plane.center.x - mark.Glyph.Plane.center.x;
                mark.Y = 0f;
                return;
            }
        }

        /// <summary>From font size 1 to canvas pixels, with bold and letter spacing. Joined Arabic letters get no spacing.</summary>
        void ToPixels(int g)
        {
            ref var s = ref _shaped[g];
            ref readonly var c = ref _chars[s.Char];
            var size = c.Style.Size;
            s.Advance *= size;
            s.X *= size;
            s.Y *= size;
            if (!s.Mark && !s.Sprite && c.Style.Bold)
                s.Advance += BoldGrow * 2f * size;
            s.Gap = s.Mark || c.Script == MsdfScripts.Arabic ? 0f : letterSpacing * size;
        }

        // ── Lines ───────────────────────────────────────────────────

        /// <summary>Breaks the shaped text into lines of at most maxWidth, and puts each on screen.</summary>
        void Arrange(float maxWidth)
        {
            Shape();
            if (maxWidth == _arranged)
                return;
            _arranged = maxWidth;
            _placed.Clear();
            _lines.Clear();
            if (font == null)
                return;
            foreach (var p in _paragraphs)
            {
                if (p.End == p.Start)
                {
                    _lines.Add(new Line { Start = _placed.Count, End = _placed.Count, Size = p.Size });
                    continue;
                }
                int lineStart = p.Start, lastBreak = -1;
                var x = 0f;
                for (var g = p.Start; g < p.End; g++)
                {
                    ref readonly var s = ref _shaped[g];
                    var starts = g == p.Start || _shaped[g - 1].Char != s.Char;
                    if (g > lineStart && starts && _chars[s.Char].Break)
                        lastBreak = g;
                    if (!s.Space && s.Advance > 0f && x + s.Advance > maxWidth && g > lineStart)
                    {
                        // Move the word to the next line, or break a word that is longer than the line
                        var cut = lastBreak > lineStart ? lastBreak : ForcedBreak(lineStart, g, p.Start);
                        if (cut > lineStart)
                        {
                            AddLine(lineStart, cut, p);
                            lineStart = cut;
                            lastBreak = -1;
                            x = 0f;
                            for (var k = cut; k < g; k++)
                                x += _shaped[k].Advance + _shaped[k].Gap;
                        }
                    }
                    x += s.Advance + s.Gap;
                }
                AddLine(lineStart, p.End, p);
            }
            PlaceLines();
        }

        /// <summary>Where to break a word that does not fit: the last glyph that starts a character, best one that may start a line.</summary>
        int ForcedBreak(int lineStart, int g, int paragraphStart)
        {
            bool Starts(int k) => k == paragraphStart || _shaped[k - 1].Char != _shaped[k].Char;

            for (var pass = 0; pass < 2; pass++)
                for (var k = g; k > lineStart; k--)
                {
                    if (!Starts(k))
                        continue;
                    ref readonly var c = ref _chars[_shaped[k].Char];
                    if (c.Glued)
                        continue;
                    if (pass == 0 && (MsdfScripts.CannotStartLine(c.Code) || _shaped[k].Char > 0 && MsdfScripts.CannotEndLine(_chars[_shaped[k].Char - 1].Code)))
                        continue;
                    return k;
                }
            return g;
        }

        /// <summary>Puts glyphs from to to (logical order) on screen as one line: in the order of their levels, marks on the glyphs they belong to.</summary>
        void AddLine(int from, int to, in Paragraph paragraph)
        {
            var line = new Line { Start = _placed.Count };
            // Spaces at the end take no room
            while (to > from && _shaped[to - 1].Space)
                to--;
            var n = to - from;
            Fit(ref _levels, n);
            Fit(ref _order, n);
            Fit(ref _x, n);
            Fit(ref _y, n);
            for (var k = 0; k < n; k++)
                _levels[k] = _shaped[from + k].Level;
            // L1: a tab and the spaces before it go the way of the paragraph
            for (var k = n - 1; k >= 0; k--)
                if (_chars[_shaped[from + k].Char].Code == '\t')
                    for (var j = k; j >= 0 && (j == k || _shaped[from + j].Space); j--)
                        _levels[j] = paragraph.Level;
            MsdfBidi.Reorder(_levels, _order, n);

            float pen = 0f, gap = 0f;
            for (var v = 0; v < n; v++)
            {
                var k = _order[v];
                ref readonly var s = ref _shaped[from + k];
                if (s.Attach != 0 && k >= s.Attach)
                    continue;
                _x[k] = pen + s.X;
                _y[k] = s.Y;
                if (s.Advance + s.Gap > 0f)
                    gap = s.Gap;
                pen += s.Advance + s.Gap;
            }
            // Marks after the glyphs they sit on, which come before them in logical order
            for (var k = 0; k < n; k++)
            {
                ref readonly var s = ref _shaped[from + k];
                if (s.Attach == 0 || k < s.Attach)
                    continue;
                _x[k] = _x[k - s.Attach] + s.X;
                _y[k] = _y[k - s.Attach] + s.Y;
            }
            for (var v = 0; v < n; v++)
            {
                var k = _order[v];
                ref readonly var s = ref _shaped[from + k];
                ref var placed = ref _placed.AddNew();
                placed.Glyph = s.Glyph;
                placed.Style = _chars[s.Char].Style;
                placed.Char = s.Char;
                placed.X = _x[k];
                placed.Y = _y[k];
                placed.Advance = s.Advance;
                placed.Mark = s.Mark || s.Attach != 0;
                placed.Sprite = s.Sprite;
                line.Size = Mathf.Max(line.Size, placed.Style.Size);
            }
            line.End = _placed.Count;
            line.Width = Mathf.Max(0f, pen - gap);
            if (n == 0)
                line.Size = _chars[_shaped[from].Char].Style.Size;
            _lines.Add(line);
        }

        // ── Links ───────────────────────────────────────────────────

        /// <summary>The link at a point on the screen, if there is one (eventCamera: null for a canvas in Screen Space - Overlay).</summary>
        public bool TryGetLink(Vector2 screenPoint, Camera eventCamera, out string link)
        {
            link = null;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out var local) && TryGetLinkAt(local, out link);
        }

        /// <summary>The link at a point in the rectangle of this text (its local coordinates), if there is one.</summary>
        public bool TryGetLinkAt(Vector2 point, out string link)
        {
            link = null;
            if (font == null)
                return false;
            Arrange(WrapWidth);
            var top = Top;
            foreach (var line in _lines)
            {
                float left = LeftOf(line), baseline = top - line.Baseline;
                for (var i = line.Start; i < line.End; i++)
                {
                    ref readonly var placed = ref _placed[i];
                    if (placed.Style.Link == 0 || placed.Mark)
                        continue;
                    var size = placed.Style.Size;
                    if (point.x >= left + placed.X && point.x < left + placed.X + placed.Advance &&
                        point.y >= baseline + font.Descender * size && point.y <= baseline + font.Ascender * size)
                    {
                        link = _links[placed.Style.Link - 1];
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>For tests: the glyphs as they are put on screen, line by line from the left. Char counts the characters of the text, tags left out.</summary>
        internal List<(int Id, int Char, int Line, float X, float Y)> PlacedGlyphs()
        {
            Arrange(WrapWidth);
            var list = new List<(int, int, int, float, float)>();
            for (var l = 0; l < _lines.Count; l++)
                for (var i = _lines[l].Start; i < _lines[l].End; i++)
                    list.Add((_placed[i].Glyph.Id, _placed[i].Char, l, _placed[i].X, _placed[i].Y));
            return list;
        }

        /// <summary>For tests: the characters as they were read, tags left out.</summary>
        internal string ReadCharacters()
        {
            Shape();
            var text = new System.Text.StringBuilder();
            for (var i = 0; i < _chars.Count; i++)
                text.Append(char.ConvertFromUtf32(_chars[i].Code));
            return text.ToString();
        }

        /// <summary>Names of the links in the text, in order.</summary>
        public IReadOnlyList<string> Links
        {
            get
            {
                Shape();
                return _links;
            }
        }
    }
}
