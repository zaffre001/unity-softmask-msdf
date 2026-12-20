using System;
using System.Collections.Generic;

namespace Zaffre.UI.EditorTools
{
    /// <summary>
    /// Reads glyph outlines and widths from a font file (TTF, OTF, TTC). Unity does not give access to outlines, so this reads them itself.
    /// Knows TrueType (glyf) and CFF version 1 outlines. Variable fonts give their default shape only. CFF2, bitmap and color fonts are not supported.
    /// Coordinates are in font units (<see cref="UnitsPerEm"/>), y up.
    /// </summary>
    public sealed partial class SfntFont
    {
        readonly byte[] _d;
        readonly Dictionary<string, (int at, int length)> _tables = new();
        readonly Dictionary<int, int> _cmap = new();
        readonly int _glyphCount, _hmtx, _longMetrics;
        readonly int _glyf, _loca;
        readonly bool _longLoca;
        readonly Cff _cff;

        public int UnitsPerEm { get; }
        public int Ascender { get; }
        public int Descender { get; }
        public int LineGap { get; }

        public SfntFont(byte[] data, int faceIndex = 0)
        {
            _d = data;
            var at = 0;
            if (Tag(0) == "ttcf")
                at = (int)U32(12 + 4 * Math.Clamp(faceIndex, 0, (int)U32(8) - 1));
            var count = U16(at + 4);
            for (var i = 0; i < count; i++)
            {
                var r = at + 12 + i * 16;
                _tables[Tag(r)] = ((int)U32(r + 8), (int)U32(r + 12));
            }
            var head = Need("head");
            UnitsPerEm = U16(head + 18);
            _longLoca = S16(head + 50) != 0;
            var hhea = Need("hhea");
            Ascender = S16(hhea + 4);
            Descender = S16(hhea + 6);
            LineGap = S16(hhea + 8);
            _longMetrics = U16(hhea + 34);
            _glyphCount = U16(Need("maxp") + 4);
            _hmtx = Need("hmtx");
            ReadCmap(Need("cmap"));
            if (_tables.TryGetValue("CFF ", out var cff))
            {
                _cff = new Cff(data, cff.at);
            }
            else if (_tables.ContainsKey("glyf"))
            {
                _glyf = Need("glyf");
                _loca = Need("loca");
            }
            else
            {
                throw new NotSupportedException("Only fonts with glyf or CFF outlines can be baked (not CFF2, bitmap or color fonts).");
            }
        }

        /// <summary>Glyph index of a character, 0 if the font does not have it.</summary>
        public int GlyphIndex(int codepoint) => _cmap.TryGetValue(codepoint, out var g) && g < _glyphCount ? g : 0;

        /// <summary>Number of glyphs in the font.</summary>
        public int GlyphCount => _glyphCount;

        /// <summary>A copy of a table of the font (tag of four letters, such as "GSUB"), or null if it has none.</summary>
        public byte[] Table(string tag)
        {
            if (!_tables.TryGetValue(tag, out var t) || t.length <= 0 || t.at + t.length > _d.Length)
                return null;
            var table = new byte[t.length];
            Array.Copy(_d, t.at, table, 0, t.length);
            return table;
        }

        public int Advance(int glyph) => U16(_hmtx + 4 * Math.Min(glyph, _longMetrics - 1));

        public Shape Outline(int glyph)
        {
            var pen = new Pen();
            if (_cff != null)
                _cff.Draw(glyph, pen);
            else
                DrawGlyf(glyph, pen, 1, 0, 0, 1, 0, 0, 0);
            return pen.Finish();
        }

        // ── Bytes ───────────────────────────────────────────────────

        int U16(int at) => _d[at] << 8 | _d[at + 1];
        int S16(int at) => (short)(_d[at] << 8 | _d[at + 1]);
        uint U32(int at) => (uint)(_d[at] << 24 | _d[at + 1] << 16 | _d[at + 2] << 8 | _d[at + 3]);
        string Tag(int at) => new(new[] { (char)_d[at], (char)_d[at + 1], (char)_d[at + 2], (char)_d[at + 3] });

        int Need(string tag) => _tables.TryGetValue(tag, out var t)
            ? t.at
            : throw new NotSupportedException($"The font has no '{tag}' table.");

        // ── Characters to glyphs ────────────────────────────────────

        void ReadCmap(int cmap)
        {
            int best = -1, score = -1;
            for (int i = 0, n = U16(cmap + 2); i < n; i++)
            {
                int r = cmap + 4 + i * 8, platform = U16(r), encoding = U16(r + 2), at = cmap + (int)U32(r + 4), format = U16(at);
                if (format != 4 && format != 12)
                    continue;
                var s = platform == 3 && encoding == 10 ? 4 : platform == 0 && format == 12 ? 3 :
                    platform == 3 && encoding == 1 ? 2 : platform == 0 ? 1 : -1;
                if (s > score)
                    (best, score) = (at, s);
            }
            if (best < 0)
                throw new NotSupportedException("The font has no Unicode cmap (format 4 or 12).");
            if (U16(best) == 12)
            {
                for (int i = 0, n = (int)U32(best + 12); i < n; i++)
                {
                    var r = best + 16 + i * 12;
                    uint first = U32(r), last = U32(r + 4), glyph = U32(r + 8);
                    for (var c = first; c <= last; c++)
                        _cmap[(int)c] = (int)(glyph + c - first);
                }
                return;
            }
            int segs = U16(best + 6) / 2, ends = best + 14, starts = ends + segs * 2 + 2, deltas = starts + segs * 2, offsets = deltas + segs * 2;
            for (var i = 0; i < segs; i++)
            {
                int start = U16(starts + i * 2), end = U16(ends + i * 2), delta = U16(deltas + i * 2), offset = U16(offsets + i * 2);
                for (var c = start; c <= end && c != 0xFFFF; c++)
                {
                    var g = offset == 0 ? c : U16(offsets + i * 2 + offset + (c - start) * 2);
                    if (offset != 0 && g == 0)
                        continue;
                    g = (g + delta) & 0xFFFF;
                    if (g != 0)
                        _cmap[c] = g;
                }
            }
        }

        // ── TrueType outlines ───────────────────────────────────────

        void DrawGlyf(int glyph, Pen pen, double a, double b, double c, double d, double e, double f, int depth)
        {
            if (glyph < 0 || glyph >= _glyphCount || depth > 8)
                return;
            int from = _longLoca ? (int)U32(_loca + glyph * 4) : U16(_loca + glyph * 2) * 2;
            int to = _longLoca ? (int)U32(_loca + glyph * 4 + 4) : U16(_loca + glyph * 2 + 2) * 2;
            if (to <= from)
                return;
            var at = _glyf + from;
            int contours = S16(at);
            at += 10;
            if (contours < 0)
            {
                DrawComposite(at, pen, a, b, c, d, e, f, depth);
                return;
            }

            var ends = new int[contours];
            for (var i = 0; i < contours; i++, at += 2)
                ends[i] = U16(at);
            var points = contours > 0 ? ends[^1] + 1 : 0;
            at += 2 + U16(at);
            var flags = new byte[points];
            for (var i = 0; i < points;)
            {
                var flag = _d[at++];
                flags[i++] = flag;
                if ((flag & 8) == 0)
                    continue;
                for (var repeat = _d[at++]; repeat > 0 && i < points; repeat--)
                    flags[i++] = flag;
            }
            var xs = ReadDeltas(flags, 2, 16, ref at);
            var ys = ReadDeltas(flags, 4, 32, ref at);

            var first = 0;
            var ring = new List<(V2 p, bool on)>();
            foreach (var last in ends)
            {
                ring.Clear();
                for (var i = first; i <= last; i++)
                    ring.Add((new V2(a * xs[i] + c * ys[i] + e, b * xs[i] + d * ys[i] + f), (flags[i] & 1) != 0));
                first = last + 1;
                if (ring.Count < 2)
                    continue;
                // Starts at a point on the curve. If there is none, the middle of two neighboring control points is one
                var s = ring.FindIndex(r => r.on);
                if (s < 0)
                {
                    ring.Insert(0, (V2.Mix(ring[^1].p, ring[0].p, .5), true));
                    s = 0;
                }
                var n = ring.Count;
                pen.Move(ring[s].p);
                for (var i = 1; i <= n; i++)
                {
                    var (p, on) = ring[(s + i) % n];
                    if (on)
                    {
                        pen.Line(p);
                        continue;
                    }
                    var (next, nextOn) = ring[(s + i + 1) % n];
                    pen.Quad(p, nextOn ? next : V2.Mix(p, next, .5));
                    if (nextOn)
                        i++;
                }
                pen.Close();
            }
        }

        int[] ReadDeltas(byte[] flags, int shortBit, int sameBit, ref int at)
        {
            var v = new int[flags.Length];
            var sum = 0;
            for (var i = 0; i < flags.Length; i++)
            {
                if ((flags[i] & shortBit) != 0)
                {
                    sum += (flags[i] & sameBit) != 0 ? _d[at] : -_d[at];
                    at++;
                }
                else if ((flags[i] & sameBit) == 0)
                {
                    sum += S16(at);
                    at += 2;
                }
                v[i] = sum;
            }
            return v;
        }

        void DrawComposite(int at, Pen pen, double a, double b, double c, double d, double e, double f, int depth)
        {
            int flags;
            do
            {
                flags = U16(at);
                var glyph = U16(at + 2);
                at += 4;
                double dx = 0, dy = 0;
                if ((flags & 1) != 0)
                {
                    if ((flags & 2) != 0)
                        (dx, dy) = (S16(at), S16(at + 2));
                    at += 4;
                }
                else
                {
                    if ((flags & 2) != 0)
                        (dx, dy) = ((sbyte)_d[at], (sbyte)_d[at + 1]);
                    at += 2;
                }
                double xx = 1, xy = 0, yx = 0, yy = 1;
                if ((flags & 8) != 0)
                {
                    xx = yy = S16(at) / 16384.0;
                    at += 2;
                }
                else if ((flags & 0x40) != 0)
                {
                    xx = S16(at) / 16384.0;
                    yy = S16(at + 2) / 16384.0;
                    at += 4;
                }
                else if ((flags & 0x80) != 0)
                {
                    xx = S16(at) / 16384.0;
                    xy = S16(at + 2) / 16384.0;
                    yx = S16(at + 4) / 16384.0;
                    yy = S16(at + 6) / 16384.0;
                    at += 8;
                }
                DrawGlyf(glyph, pen, a * xx + c * xy, b * xx + d * xy, a * yx + c * yy, b * yx + d * yy,
                    a * dx + c * dy + e, b * dx + d * dy + f, depth + 1);
            } while ((flags & 0x20) != 0);
        }

        /// <summary>Collects drawing commands into contours.</summary>
        internal sealed class Pen
        {
            readonly Shape _shape = new();
            Contour _contour;
            V2 _start;

            public V2 At { get; private set; }

            public void Move(V2 p)
            {
                Close();
                _contour = new Contour();
                _start = At = p;
            }

            public void Line(V2 p)
            {
                if (p != At)
                    Add(Edge.Line(At, p));
                At = p;
            }

            public void Quad(V2 c, V2 p)
            {
                if (p != At || V2.Cross(c - p, c - At) != 0)
                    Add(Edge.Quadratic(At, c, p));
                At = p;
            }

            public void Cubic(V2 c1, V2 c2, V2 p)
            {
                if (p != At || V2.Cross(c1 - p, c2 - p) != 0)
                    Add(Edge.Cubic(At, c1, c2, p));
                At = p;
            }

            void Add(Edge edge)
            {
                _contour ??= new Contour();
                _contour.Edges.Add(edge);
            }

            public void Close()
            {
                if (_contour == null)
                    return;
                Line(_start);
                if (_contour.Edges.Count > 0 && !IsFlat(_contour))
                    _shape.Contours.Add(_contour);
                _contour = null;
            }

            /// <summary>
            /// A contour of nothing but lines that go back over themselves (no width or no height). It fills nothing and only spoils the distance field, so it is dropped
            /// (the Korean font Jua has one in U+C618, and the original msdfgen also makes a hole in that glyph).
            /// </summary>
            static bool IsFlat(Contour contour)
            {
                var b = Bounds.Empty;
                foreach (var edge in contour.Edges)
                    edge.Bound(ref b);
                return b.R - b.L <= 0 || b.T - b.B <= 0;
            }

            public Shape Finish()
            {
                Close();
                return _shape;
            }
        }

        /// <summary>Runs the glyph programs (Type 2 charstrings) of a CFF version 1 font and draws the outlines.</summary>
        sealed class Cff
        {
            readonly byte[] _d;
            readonly int[] _chars, _global;
            readonly int[][] _locals;
            readonly byte[] _fdOf;

            public Cff(byte[] d, int at)
            {
                _d = d;
                var p = at + d[at + 2];
                Index(p, out p);
                var tops = Index(p, out p);
                Index(p, out p);
                _global = Index(p, out _);
                var top = Dict(tops[0], tops[1]);
                _chars = Index(at + (int)top[17][0], out _);
                if (top.TryGetValue(1236, out var fdArray))
                {
                    var fds = Index(at + (int)fdArray[0], out _);
                    _locals = new int[fds.Length - 1][];
                    for (var i = 0; i < _locals.Length; i++)
                        _locals[i] = Locals(at, Dict(fds[i], fds[i + 1]));
                    _fdOf = FdSelect(at + (int)top[1237][0], _chars.Length - 1);
                }
                else
                {
                    _locals = new[] { Locals(at, top) };
                }
            }

            int[] Locals(int cff, Dictionary<int, double[]> dict)
            {
                if (!dict.TryGetValue(18, out var p) || p.Length < 2)
                    return Array.Empty<int>();
                int size = (int)p[0], at = cff + (int)p[1];
                return Dict(at, at + size).TryGetValue(19, out var subrs) ? Index(at + (int)subrs[0], out _) : Array.Empty<int>();
            }

            /// <summary>Bounds of the entries of an INDEX (entry i is [r[i], r[i+1])).</summary>
            int[] Index(int at, out int end)
            {
                var count = _d[at] << 8 | _d[at + 1];
                if (count == 0)
                {
                    end = at + 2;
                    return Array.Empty<int>();
                }
                int size = _d[at + 2], data = at + 3 + (count + 1) * size - 1;
                var r = new int[count + 1];
                for (var i = 0; i <= count; i++)
                {
                    var v = 0;
                    for (var k = 0; k < size; k++)
                        v = v << 8 | _d[at + 3 + i * size + k];
                    r[i] = data + v;
                }
                end = r[count];
                return r;
            }

            Dictionary<int, double[]> Dict(int at, int end)
            {
                var r = new Dictionary<int, double[]>();
                var args = new List<double>();
                while (at < end)
                {
                    int b = _d[at++];
                    if (b <= 21)
                    {
                        if (b == 12)
                            b = 1200 + _d[at++];
                        r[b] = args.ToArray();
                        args.Clear();
                    }
                    else if (b == 28)
                    {
                        args.Add((short)(_d[at] << 8 | _d[at + 1]));
                        at += 2;
                    }
                    else if (b == 29)
                    {
                        args.Add(_d[at] << 24 | _d[at + 1] << 16 | _d[at + 2] << 8 | _d[at + 3]);
                        at += 4;
                    }
                    else if (b == 30)
                    {
                        // A real number (FontMatrix and so on): not used, so it is skipped
                        while ((_d[at] & 15) != 15 && _d[at] >> 4 != 15)
                            at++;
                        at++;
                        args.Add(0);
                    }
                    else if (b <= 246)
                    {
                        args.Add(b - 139);
                    }
                    else if (b <= 250)
                    {
                        args.Add((b - 247) * 256 + _d[at++] + 108);
                    }
                    else
                    {
                        args.Add(-(b - 251) * 256 - _d[at++] - 108);
                    }
                }
                return r;
            }

            byte[] FdSelect(int at, int glyphs)
            {
                var r = new byte[glyphs];
                if (_d[at] == 0)
                {
                    Array.Copy(_d, at + 1, r, 0, glyphs);
                    return r;
                }
                var n = _d[at + 1] << 8 | _d[at + 2];
                for (var i = 0; i < n; i++)
                {
                    var e = at + 3 + i * 3;
                    int first = _d[e] << 8 | _d[e + 1], next = _d[e + 3] << 8 | _d[e + 4];
                    for (var g = first; g < next && g < glyphs; g++)
                        r[g] = _d[e + 2];
                }
                return r;
            }

            public void Draw(int glyph, Pen pen)
            {
                if (glyph < 0 || glyph >= _chars.Length - 1)
                    return;
                var locals = _locals[_fdOf != null ? _fdOf[glyph] : 0];
                new Machine { D = _d, Pen = pen, Global = _global, Local = locals }.Run(_chars[glyph], _chars[glyph + 1], 0);
            }

            sealed class Machine
            {
                public byte[] D;
                public Pen Pen;
                public int[] Global, Local;
                readonly double[] _s = new double[64];
                int _n, _hints;

                static int Bias(int[] subrs) => subrs.Length - 1 < 1240 ? 107 : subrs.Length - 1 < 33900 ? 1131 : 32768;

                void Move(double dx, double dy)
                {
                    Pen.Move(Pen.At + new V2(dx, dy));
                    _n = 0;
                }

                void Line(double dx, double dy) => Pen.Line(Pen.At + new V2(dx, dy));

                void Curve(double x1, double y1, double x2, double y2, double x3, double y3)
                {
                    var a = Pen.At + new V2(x1, y1);
                    var b = a + new V2(x2, y2);
                    Pen.Cubic(a, b, b + new V2(x3, y3));
                }

                bool Call(int[] subrs, int depth)
                {
                    if (_n == 0 || subrs.Length < 2)
                        return false;
                    var i = (int)_s[--_n] + Bias(subrs);
                    return i >= 0 && i < subrs.Length - 1 && depth < 10 && Run(subrs[i], subrs[i + 1], depth + 1);
                }

                /// <summary>True once it meets endchar.</summary>
                public bool Run(int at, int end, int depth)
                {
                    var s = _s;
                    while (at < end)
                    {
                        int op = D[at++];
                        if (op >= 32 || op == 28)
                        {
                            double v;
                            if (op == 28)
                            {
                                v = (short)(D[at] << 8 | D[at + 1]);
                                at += 2;
                            }
                            else if (op <= 246)
                            {
                                v = op - 139;
                            }
                            else if (op <= 250)
                            {
                                v = (op - 247) * 256 + D[at++] + 108;
                            }
                            else if (op <= 254)
                            {
                                v = -(op - 251) * 256 - D[at++] - 108;
                            }
                            else
                            {
                                v = (D[at] << 24 | D[at + 1] << 16 | D[at + 2] << 8 | D[at + 3]) / 65536.0;
                                at += 4;
                            }
                            if (_n < s.Length)
                                s[_n++] = v;
                            continue;
                        }

                        var i = 0;
                        switch (op)
                        {
                            case 1: case 3: case 18: case 23: // hints
                                _hints += _n / 2;
                                break;
                            case 19: case 20:
                                _hints += _n / 2;
                                at += (_hints + 7) / 8;
                                break;
                            case 21:
                                Move(s[_n - 2], s[_n - 1]);
                                break;
                            case 22:
                                Move(s[_n - 1], 0);
                                break;
                            case 4:
                                Move(0, s[_n - 1]);
                                break;
                            case 5:
                                for (; i + 1 < _n; i += 2)
                                    Line(s[i], s[i + 1]);
                                break;
                            case 6: case 7:
                                for (var horizontal = op == 6; i < _n; i++, horizontal = !horizontal)
                                    Line(horizontal ? s[i] : 0, horizontal ? 0 : s[i]);
                                break;
                            case 8: case 24:
                                for (; i + 5 < _n; i += 6)
                                    Curve(s[i], s[i + 1], s[i + 2], s[i + 3], s[i + 4], s[i + 5]);
                                if (op == 24)
                                    Line(s[i], s[i + 1]);
                                break;
                            case 25:
                                for (; i + 7 < _n; i += 2)
                                    Line(s[i], s[i + 1]);
                                Curve(s[i], s[i + 1], s[i + 2], s[i + 3], s[i + 4], s[i + 5]);
                                break;
                            case 26:
                            {
                                var dx = (_n & 1) != 0 ? s[i++] : 0;
                                for (; i + 3 < _n; i += 4, dx = 0)
                                    Curve(dx, s[i], s[i + 1], s[i + 2], 0, s[i + 3]);
                                break;
                            }
                            case 27:
                            {
                                var dy = (_n & 1) != 0 ? s[i++] : 0;
                                for (; i + 3 < _n; i += 4, dy = 0)
                                    Curve(s[i], dy, s[i + 1], s[i + 2], s[i + 3], 0);
                                break;
                            }
                            case 30: case 31:
                                for (var horizontal = op == 31; i + 3 < _n; i += 4, horizontal = !horizontal)
                                {
                                    var tail = _n - i == 5 ? s[i + 4] : 0;
                                    if (horizontal)
                                        Curve(s[i], 0, s[i + 1], s[i + 2], tail, s[i + 3]);
                                    else
                                        Curve(0, s[i], s[i + 1], s[i + 2], s[i + 3], tail);
                                }
                                break;
                            case 10:
                                if (Call(Local, depth))
                                    return true;
                                continue;
                            case 29:
                                if (Call(Global, depth))
                                    return true;
                                continue;
                            case 11:
                                return false;
                            case 14:
                                return true;
                            case 12:
                                Flex(D[at++]);
                                break;
                        }
                        _n = 0;
                    }
                    return false;
                }

                void Flex(int op)
                {
                    var s = _s;
                    switch (op)
                    {
                        case 34: // hflex
                            Curve(s[0], 0, s[1], s[2], s[3], 0);
                            Curve(s[4], 0, s[5], -s[2], s[6], 0);
                            break;
                        case 35: // flex
                            Curve(s[0], s[1], s[2], s[3], s[4], s[5]);
                            Curve(s[6], s[7], s[8], s[9], s[10], s[11]);
                            break;
                        case 36: // hflex1
                            Curve(s[0], s[1], s[2], s[3], s[4], 0);
                            Curve(s[5], 0, s[6], s[7], s[8], -(s[1] + s[3] + s[7]));
                            break;
                        case 37: // flex1
                        {
                            double dx = s[0] + s[2] + s[4] + s[6] + s[8], dy = s[1] + s[3] + s[5] + s[7] + s[9];
                            Curve(s[0], s[1], s[2], s[3], s[4], s[5]);
                            if (Math.Abs(dx) > Math.Abs(dy))
                                Curve(s[6], s[7], s[8], s[9], s[10], -dy);
                            else
                                Curve(s[6], s[7], s[8], s[9], -dx, s[10]);
                            break;
                        }
                        default:
                            throw new NotSupportedException($"The font program uses an arithmetic operator (12 {op}) that is not supported.");
                    }
                }
            }
        }
    }
}
