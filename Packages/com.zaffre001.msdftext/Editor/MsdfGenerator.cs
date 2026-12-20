// A C# port of the core of msdfgen (https://github.com/chlumsky/msdfgen, MIT, Copyright (c) 2014-2026 Viktor Chlumsky).
// In this file: edge-selectors, contour-combiners, ShapeDistanceFinder, generateMTSDF, distanceSignCorrection, MSDFErrorCorrection.
// The full license is in Third Party Notices.md.
using System;
using System.Collections.Generic;

namespace Zaffre.UI.EditorTools
{
    /// <summary>
    /// Turns a shape into a multi-channel distance field (MTSDF). Each of R, G and B is the distance to different edges, and their median keeps
    /// corners sharp. A is the plain distance to the nearest edge (round corners, for outlines and shadows). The edge is at 0.5, inside is larger.
    /// </summary>
    public static class MsdfGenerator
    {
        /// <summary>
        /// Returns w x h texels (bottom row first, RGBA each). A point p in font units lands on texel scale * (p + translate).
        /// range is the width of the distance field in texels, inside and outside together. The shape must have been through Normalize, FixWinding and ColorEdges.
        /// </summary>
        public static float[] Generate(Shape shape, int w, int h, double scale, V2 translate, double range)
        {
            var field = new float[w * h * 4];
            var unitRange = range / scale;
            var finder = new DistanceFinder(shape, false);
            for (var y = 0; y < h; y++)
            for (var i = 0; i < w; i++)
            {
                // Going back and forth lets the result of the previous point rule out edges that are far away
                var x = (y & 1) == 0 ? i : w - 1 - i;
                var d = finder.Distance(new V2((x + .5) / scale - translate.X, (y + .5) / scale - translate.Y));
                var at = (y * w + x) * 4;
                field[at] = (float)(d.R / unitRange + .5);
                field[at + 1] = (float)(d.G / unitRange + .5);
                field[at + 2] = (float)(d.B / unitRange + .5);
                field[at + 3] = (float)(d.A / unitRange + .5);
            }
            CorrectSigns(field, shape, w, h, scale, translate);
            new ErrorCorrection(field, shape, w, h, scale, translate, range).Run();
            return field;
        }

        internal static float Median(float a, float b, float c) => Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));
        internal static double Median(double a, double b, double c) => Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));

        struct Crossing
        {
            public double X;
            public int Direction;
        }

        /// <summary>Fixes texels whose inside and outside are swapped by overlapping contours (scans each row to see what is really filled, nonzero rule).</summary>
        static void CorrectSigns(float[] field, Shape shape, int w, int h, double scale, V2 translate)
        {
            var line = new List<Crossing>();
            var match = new sbyte[w * h];
            var ambiguous = false;
            Span<double> xs = stackalloc double[3];
            Span<int> dy = stackalloc int[3];
            for (var y = 0; y < h; y++)
            {
                line.Clear();
                var sy = (y + .5) / scale - translate.Y;
                foreach (var contour in shape.Contours)
                    foreach (var edge in contour.Edges)
                    {
                        var n = edge.Scanline(xs, dy, sy);
                        for (var k = 0; k < n; k++)
                            line.Add(new Crossing { X = xs[k], Direction = dy[k] });
                    }
                line.Sort((a, b) => a.X.CompareTo(b.X));

                int next = 0, winding = 0;
                for (var x = 0; x < w; x++)
                {
                    var sx = (x + .5) / scale - translate.X;
                    while (next < line.Count && line[next].X <= sx)
                        winding += line[next++].Direction;
                    var fill = winding != 0;
                    var at = (y * w + x) * 4;
                    var sd = Median(field[at], field[at + 1], field[at + 2]);
                    if (sd == .5f)
                    {
                        ambiguous = true;
                    }
                    else if (sd > .5f != fill)
                    {
                        Flip(field, at);
                        match[y * w + x] = -1;
                    }
                    else
                    {
                        match[y * w + x] = 1;
                    }
                    if (field[at + 3] > .5f != fill)
                        field[at + 3] = 1f - field[at + 3];
                }
            }
            if (!ambiguous)
                return;
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var m = y * w + x;
                if (match[m] != 0)
                    continue;
                var sum = 0;
                if (x > 0) sum += match[m - 1];
                if (x < w - 1) sum += match[m + 1];
                if (y > 0) sum += match[m - w];
                if (y < h - 1) sum += match[m + w];
                if (sum < 0)
                    Flip(field, m * 4);
            }
        }

        static void Flip(float[] field, int at)
        {
            field[at] = 1f - field[at];
            field[at + 1] = 1f - field[at + 1];
            field[at + 2] = 1f - field[at + 2];
        }
    }

    struct MultiDistance
    {
        public double R, G, B, A;
        public readonly double Resolve() => MsdfGenerator.Median(R, G, B);
    }

    /// <summary>The nearest edge in one channel (PerpendicularDistanceSelectorBase).</summary>
    struct Channel
    {
        public SignedDistance True;
        double _negative, _positive;
        Edge _near;
        double _nearParam;

        public void Init()
        {
            True = SignedDistance.Far;
            Reset(0);
        }

        public void Reset(double delta)
        {
            True.Distance += Solver.NonZeroSign(True.Distance) * delta;
            _negative = -Math.Abs(True.Distance);
            _positive = Math.Abs(True.Distance);
            _near = null;
            _nearParam = 0;
        }

        public readonly bool Relevant(in EdgeCache c, double delta) =>
            c.AbsDistance - delta <= Math.Abs(True.Distance) ||
            Math.Abs(c.ADomain) < delta || Math.Abs(c.BDomain) < delta ||
            (c.ADomain > 0 && (c.APerpendicular < 0 ? c.APerpendicular + delta >= _negative : c.APerpendicular - delta <= _positive)) ||
            (c.BDomain > 0 && (c.BPerpendicular < 0 ? c.BPerpendicular + delta >= _negative : c.BPerpendicular - delta <= _positive));

        public void AddTrue(Edge edge, in SignedDistance distance, double param)
        {
            if (!distance.NearerThan(True))
                return;
            True = distance;
            _near = edge;
            _nearParam = param;
        }

        public void AddPerpendicular(double d)
        {
            if (d <= 0 && d > _negative)
                _negative = d;
            if (d >= 0 && d < _positive)
                _positive = d;
        }

        public void Merge(in Channel other)
        {
            if (other.True.NearerThan(True))
            {
                True = other.True;
                _near = other._near;
                _nearParam = other._nearParam;
            }
            if (other._negative > _negative)
                _negative = other._negative;
            if (other._positive < _positive)
                _positive = other._positive;
        }

        public readonly double Compute(V2 p)
        {
            var min = True.Distance < 0 ? _negative : _positive;
            if (_near != null)
            {
                var d = True;
                _near.ToPerpendicular(ref d, p, _nearParam);
                if (Math.Abs(d.Distance) < Math.Abs(min))
                    min = d.Distance;
            }
            return min;
        }
    }

    /// <summary>What was measured last time for an edge. Tells which edges need no new measurement after a small move of the point.</summary>
    struct EdgeCache
    {
        public V2 Point;
        public double AbsDistance, ADomain, BDomain, APerpendicular, BPerpendicular;
    }

    /// <summary>An edge and the constants that come from its neighbors.</summary>
    readonly struct EdgeInfo
    {
        public readonly Edge Edge;
        public readonly int Color;
        public readonly V2 A, B, ADir, BDir, ASplit, BSplit;

        public EdgeInfo(Edge prev, Edge edge, Edge next, bool single)
        {
            Edge = edge;
            Color = single ? 1 : (int)edge.Color;
            A = edge.Start;
            B = edge.End;
            ADir = edge.Direction(0).Normalize(true);
            BDir = edge.Direction(1).Normalize(true);
            ASplit = (prev.Direction(1).Normalize(true) + ADir).Normalize(true);
            BSplit = (BDir + next.Direction(0).Normalize(true)).Normalize(true);
        }
    }

    sealed class Selector
    {
        const double DeltaFactor = 1.001;

        readonly bool _single;
        V2 _p;
        Channel _r, _g, _b;

        public Selector(bool single)
        {
            _single = single;
            Clear();
        }

        public void Clear()
        {
            _r.Init();
            _g.Init();
            _b.Init();
        }

        public void SetPoint(V2 p) => _p = p;

        public void Reset(V2 p)
        {
            var delta = DeltaFactor * (p - _p).Length;
            _r.Reset(delta);
            if (!_single)
            {
                _g.Reset(delta);
                _b.Reset(delta);
            }
            _p = p;
        }

        public void Add(ref EdgeCache cache, in EdgeInfo e)
        {
            bool r = (e.Color & 1) != 0, g = (e.Color & 2) != 0, b = (e.Color & 4) != 0;
            var delta = DeltaFactor * (_p - cache.Point).Length;
            if (!((r && _r.Relevant(cache, delta)) || (g && _g.Relevant(cache, delta)) || (b && _b.Relevant(cache, delta))))
                return;
            var distance = e.Edge.Distance(_p, out var param);
            if (r) _r.AddTrue(e.Edge, distance, param);
            if (g) _g.AddTrue(e.Edge, distance, param);
            if (b) _b.AddTrue(e.Edge, distance, param);
            cache.Point = _p;
            cache.AbsDistance = Math.Abs(distance.Distance);

            V2 ap = _p - e.A, bp = _p - e.B;
            double add = V2.Dot(ap, e.ASplit), bdd = -V2.Dot(bp, e.BSplit);
            if (add > 0)
            {
                var pd = distance.Distance;
                if (Perpendicular(ref pd, ap, -e.ADir))
                {
                    pd = -pd;
                    AddPerpendicular(pd, r, g, b);
                }
                cache.APerpendicular = pd;
            }
            if (bdd > 0)
            {
                var pd = distance.Distance;
                if (Perpendicular(ref pd, bp, e.BDir))
                    AddPerpendicular(pd, r, g, b);
                cache.BPerpendicular = pd;
            }
            cache.ADomain = add;
            cache.BDomain = bdd;
        }

        void AddPerpendicular(double pd, bool r, bool g, bool b)
        {
            if (r) _r.AddPerpendicular(pd);
            if (g) _g.AddPerpendicular(pd);
            if (b) _b.AddPerpendicular(pd);
        }

        static bool Perpendicular(ref double distance, V2 ep, V2 dir)
        {
            if (V2.Dot(ep, dir) <= 0)
                return false;
            var pd = V2.Cross(ep, dir);
            if (Math.Abs(pd) >= Math.Abs(distance))
                return false;
            distance = pd;
            return true;
        }

        public void Merge(Selector other)
        {
            _r.Merge(other._r);
            if (_single)
                return;
            _g.Merge(other._g);
            _b.Merge(other._b);
        }

        public MultiDistance Distance()
        {
            var d = new MultiDistance { R = _r.Compute(_p) };
            if (_single)
            {
                d.G = d.B = d.A = d.R;
                return d;
            }
            d.G = _g.Compute(_p);
            d.B = _b.Compute(_p);
            var min = _r.True;
            if (_g.True.NearerThan(min)) min = _g.True;
            if (_b.True.NearerThan(min)) min = _b.True;
            d.A = min.Distance;
            return d;
        }
    }

    /// <summary>Distance from a point to the shape (OverlappingContourCombiner). With single, one distance not split into channels (what error correction compares with).</summary>
    sealed class DistanceFinder
    {
        readonly EdgeInfo[][] _edges;
        readonly EdgeCache[][] _cache;
        readonly int[] _windings;
        readonly Selector[] _selectors;
        readonly MultiDistance[] _distances;
        readonly Selector _shape, _inner, _outer;

        public DistanceFinder(Shape shape, bool single)
        {
            var n = shape.Contours.Count;
            _edges = new EdgeInfo[n][];
            _cache = new EdgeCache[n][];
            _windings = new int[n];
            _selectors = new Selector[n];
            _distances = new MultiDistance[n];
            _shape = new Selector(single);
            _inner = new Selector(single);
            _outer = new Selector(single);
            for (var i = 0; i < n; i++)
            {
                var edges = shape.Contours[i].Edges;
                var m = edges.Count;
                _windings[i] = shape.Contours[i].Winding();
                _selectors[i] = new Selector(single);
                _edges[i] = new EdgeInfo[m];
                _cache[i] = new EdgeCache[m];
                for (var k = 0; k < m; k++)
                    _edges[i][k] = new EdgeInfo(edges[(k + m - 1) % m], edges[k], edges[(k + 1) % m], single);
            }
        }

        public MultiDistance Distance(V2 p)
        {
            var n = _selectors.Length;
            for (var i = 0; i < n; i++)
            {
                var selector = _selectors[i];
                selector.Reset(p);
                var edges = _edges[i];
                var cache = _cache[i];
                for (var k = 0; k < edges.Length; k++)
                    selector.Add(ref cache[k], edges[k]);
                _distances[i] = selector.Distance();
            }
            if (n == 1)
                return _distances[0];
            return Combine(p);
        }

        MultiDistance Combine(V2 p)
        {
            var n = _selectors.Length;
            _shape.Clear();
            _inner.Clear();
            _outer.Clear();
            _shape.SetPoint(p);
            _inner.SetPoint(p);
            _outer.SetPoint(p);
            for (var i = 0; i < n; i++)
            {
                var d = _distances[i].Resolve();
                _shape.Merge(_selectors[i]);
                if (_windings[i] > 0 && d >= 0)
                    _inner.Merge(_selectors[i]);
                if (_windings[i] < 0 && d <= 0)
                    _outer.Merge(_selectors[i]);
            }
            MultiDistance whole = _shape.Distance(), inner = _inner.Distance(), outer = _outer.Distance();
            double innerD = inner.Resolve(), outerD = outer.Resolve();
            MultiDistance result;
            int winding;
            if (innerD >= 0 && Math.Abs(innerD) <= Math.Abs(outerD))
            {
                result = inner;
                winding = 1;
                for (var i = 0; i < n; i++)
                {
                    if (_windings[i] <= 0)
                        continue;
                    var d = _distances[i].Resolve();
                    if (Math.Abs(d) < Math.Abs(outerD) && d > result.Resolve())
                        result = _distances[i];
                }
            }
            else if (outerD <= 0 && Math.Abs(outerD) < Math.Abs(innerD))
            {
                result = outer;
                winding = -1;
                for (var i = 0; i < n; i++)
                {
                    if (_windings[i] >= 0)
                        continue;
                    var d = _distances[i].Resolve();
                    if (Math.Abs(d) < Math.Abs(innerD) && d < result.Resolve())
                        result = _distances[i];
                }
            }
            else
            {
                return whole;
            }
            for (var i = 0; i < n; i++)
            {
                if (_windings[i] == winding)
                    continue;
                double d = _distances[i].Resolve(), r = result.Resolve();
                if (d * r >= 0 && Math.Abs(d) < Math.Abs(r))
                    result = _distances[i];
            }
            return result.Resolve() == whole.Resolve() ? whole : result;
        }
    }

    /// <summary>
    /// Finds specks and notches that appear between texels where channels cross, and makes the three channels of those texels equal (MSDFErrorCorrection).
    /// Same as the msdfgen defaults: protects corners and edges (EDGE_PRIORITY) and compares with the true distance at edges (CHECK_DISTANCE_AT_EDGE).
    /// </summary>
    sealed class ErrorCorrection
    {
        const byte Error = 1, Protected = 2;
        const int Candidate = 1, Artifact = 2;
        const double TEpsilon = .01, RadiusTolerance = 1.001, MinDeviation = 1.11111111111111111, MinImprove = 1.11111111111111111;
        static readonly double Sqrt2 = Math.Sqrt(2);

        readonly float[] _f;
        readonly Shape _shape;
        readonly int _w, _h;
        readonly double _scale, _range;
        readonly V2 _translate;
        readonly byte[] _stencil;

        // Used only in the second pass, which compares with the true distance
        DistanceFinder _finder;
        int _x, _y, _at;
        bool _protected;
        V2 _direction;
        double _span;

        public ErrorCorrection(float[] field, Shape shape, int w, int h, double scale, V2 translate, double range)
        {
            _f = field;
            _shape = shape;
            _w = w;
            _h = h;
            _scale = scale;
            _translate = translate;
            _range = range;
            _stencil = new byte[w * h];
        }

        public void Run()
        {
            ProtectCorners();
            ProtectEdges();
            FindErrors();
            for (var i = 0; i < _stencil.Length; i++)
                _stencil[i] |= Protected;
            _finder = new DistanceFinder(_shape, true);
            FindErrors();
            for (var i = 0; i < _stencil.Length; i++)
            {
                if ((_stencil[i] & Error) == 0)
                    continue;
                var m = Med(i * 4);
                _f[i * 4] = _f[i * 4 + 1] = _f[i * 4 + 2] = m;
            }
        }

        float Med(int at) => MsdfGenerator.Median(_f[at], _f[at + 1], _f[at + 2]);
        static float Mix(float a, float b, double t) => (float)((1 - t) * a + t * b);

        void ProtectCorners()
        {
            foreach (var contour in _shape.Contours)
            {
                if (contour.Edges.Count == 0)
                    continue;
                var prev = contour.Edges[^1];
                foreach (var edge in contour.Edges)
                {
                    var common = (int)(prev.Color & edge.Color);
                    if ((common & (common - 1)) == 0)
                    {
                        var p = edge.Start;
                        int l = (int)Math.Floor(_scale * (p.X + _translate.X) - .5), b = (int)Math.Floor(_scale * (p.Y + _translate.Y) - .5);
                        Protect(l, b);
                        Protect(l + 1, b);
                        Protect(l, b + 1);
                        Protect(l + 1, b + 1);
                    }
                    prev = edge;
                }
            }
        }

        void Protect(int x, int y)
        {
            if (x >= 0 && y >= 0 && x < _w && y < _h)
                _stencil[y * _w + x] |= Protected;
        }

        void ProtectEdges()
        {
            float near = (float)(RadiusTolerance / _range), diagonal = (float)(RadiusTolerance * Sqrt2 / _range);
            for (var y = 0; y < _h; y++)
            for (var x = 0; x < _w; x++)
            {
                var i = y * _w + x;
                if (x < _w - 1)
                    ProtectPair(i, i + 1, near);
                if (y < _h - 1)
                    ProtectPair(i, i + _w, near);
                if (x < _w - 1 && y < _h - 1)
                {
                    ProtectPair(i, i + _w + 1, diagonal);
                    ProtectPair(i + 1, i + _w, diagonal);
                }
            }
        }

        void ProtectPair(int i, int j, float radius)
        {
            int a = i * 4, b = j * 4;
            float am = Med(a), bm = Med(b);
            if (!(Math.Abs(am - .5f) + Math.Abs(bm - .5f) < radius))
                return;
            for (var c = 0; c < 3; c++)
            {
                if (!EdgeBetween(a, b, c))
                    continue;
                if (_f[a + c] != am)
                    _stencil[i] |= Protected;
                if (_f[b + c] != bm)
                    _stencil[j] |= Protected;
            }
        }

        bool EdgeBetween(int a, int b, int channel)
        {
            var t = (_f[a + channel] - .5) / (_f[a + channel] - _f[b + channel]);
            if (!(t > 0 && t < 1))
                return false;
            float c0 = Mix(_f[a], _f[b], t), c1 = Mix(_f[a + 1], _f[b + 1], t), c2 = Mix(_f[a + 2], _f[b + 2], t);
            return MsdfGenerator.Median(c0, c1, c2) == (channel == 0 ? c0 : channel == 1 ? c1 : c2);
        }

        void FindErrors()
        {
            double near = MinDeviation / _range, diagonal = MinDeviation * Sqrt2 / _range;
            for (var y = 0; y < _h; y++)
            for (var k = 0; k < _w; k++)
            {
                var x = (y & 1) == 0 ? k : _w - 1 - k;
                var i = y * _w + x;
                if ((_stencil[i] & Error) != 0)
                    continue;
                _x = x;
                _y = y;
                _at = i * 4;
                _protected = (_stencil[i] & Protected) != 0;
                var cm = Med(_at);
                if (Linear(cm, -1, 0, near) || Linear(cm, 0, -1, near) || Linear(cm, 1, 0, near) || Linear(cm, 0, 1, near) ||
                    Diagonal(cm, -1, -1, diagonal) || Diagonal(cm, 1, -1, diagonal) || Diagonal(cm, -1, 1, diagonal) ||
                    Diagonal(cm, 1, 1, diagonal))
                    _stencil[i] |= Error;
            }
        }

        bool Inside(int x, int y) => x >= 0 && y >= 0 && x < _w && y < _h;

        int RangeTest(double at, double bt, double xt, float am, float bm, float xm)
        {
            if (!((am > .5f && bm > .5f && xm <= .5f) || (am < .5f && bm < .5f && xm >= .5f) ||
                  (!_protected && MsdfGenerator.Median(am, bm, xm) != xm)))
                return 0;
            double a = (xt - at) * _span, b = (bt - xt) * _span;
            return xm >= am - a && xm <= am + a && xm >= bm - b && xm <= bm + b ? Candidate : Candidate | Artifact;
        }

        bool Evaluate(double t, int flags)
        {
            if ((flags & Artifact) != 0)
                return true;
            if (_finder == null || (flags & Candidate) == 0)
                return false;
            // Which is closer to the true distance here: what shows now or what would show after the fix
            var v = t * _direction;
            Span<float> before = stackalloc float[3], after = stackalloc float[3];
            Interpolate(before, _x + .5 + v.X, _y + .5 + v.Y);
            var weight = (1 - Math.Abs(v.X)) * (1 - Math.Abs(v.Y));
            var m = Med(_at);
            for (var c = 0; c < 3; c++)
                after[c] = (float)(before[c] + weight * (m - _f[_at + c]));
            var p = new V2((_x + .5 + v.X) / _scale - _translate.X, (_y + .5 + v.Y) / _scale - _translate.Y);
            var real = (float)(_finder.Distance(p).R * _scale / _range + .5);
            float was = MsdfGenerator.Median(before[0], before[1], before[2]), now = MsdfGenerator.Median(after[0], after[1], after[2]);
            return MinImprove * Math.Abs(now - real) < Math.Abs(was - real);
        }

        void Interpolate(Span<float> o, double px, double py)
        {
            px = Math.Clamp(px, 0, _w) - .5;
            py = Math.Clamp(py, 0, _h) - .5;
            int l = (int)Math.Floor(px), b = (int)Math.Floor(py);
            double lr = px - l, bt = py - b;
            int r = Math.Clamp(l + 1, 0, _w - 1), t = Math.Clamp(b + 1, 0, _h - 1);
            l = Math.Clamp(l, 0, _w - 1);
            b = Math.Clamp(b, 0, _h - 1);
            int lb = (b * _w + l) * 4, rb = (b * _w + r) * 4, lt = (t * _w + l) * 4, rt = (t * _w + r) * 4;
            for (var c = 0; c < 3; c++)
                o[c] = Mix(Mix(_f[lb + c], _f[rb + c], lr), Mix(_f[lt + c], _f[rt + c], lr), bt);
        }

        /// <summary>Between a texel and its horizontal or vertical neighbor b: does the median jump where two channels meet?</summary>
        bool Linear(float am, int dx, int dy, double span)
        {
            if (!Inside(_x + dx, _y + dy))
                return false;
            int a = _at, b = ((_y + dy) * _w + _x + dx) * 4;
            var bm = Med(b);
            if (!(Math.Abs(am - .5f) >= Math.Abs(bm - .5f)))
                return false;
            _direction = new V2(dx, dy);
            _span = span;
            return LinearInner(am, bm, a, b, _f[a + 1] - _f[a], _f[b + 1] - _f[b]) ||
                   LinearInner(am, bm, a, b, _f[a + 2] - _f[a + 1], _f[b + 2] - _f[b + 1]) ||
                   LinearInner(am, bm, a, b, _f[a] - _f[a + 2], _f[b] - _f[b + 2]);
        }

        bool LinearInner(float am, float bm, int a, int b, float dA, float dB)
        {
            var t = (double)dA / (dA - dB);
            if (!(t > TEpsilon && t < 1 - TEpsilon))
                return false;
            var xm = MsdfGenerator.Median(Mix(_f[a], _f[b], t), Mix(_f[a + 1], _f[b + 1], t), Mix(_f[a + 2], _f[b + 2], t));
            return Evaluate(t, RangeTest(0, 1, t, am, bm, xm));
        }

        /// <summary>Between a texel and its diagonal neighbor d (b and c are on the other diagonal).</summary>
        bool Diagonal(float am, int dx, int dy, double span)
        {
            if (!Inside(_x + dx, _y + dy))
                return false;
            int a = _at, b = (_y * _w + _x + dx) * 4, c = ((_y + dy) * _w + _x) * 4, d = ((_y + dy) * _w + _x + dx) * 4;
            var dm = Med(d);
            if (!(Math.Abs(am - .5f) >= Math.Abs(dm - .5f)))
                return false;
            _direction = new V2(dx, dy);
            _span = span;
            Span<float> l = stackalloc float[3], q = stackalloc float[3];
            Span<double> ex = stackalloc double[3];
            for (var i = 0; i < 3; i++)
            {
                var abc = _f[a + i] - _f[b + i] - _f[c + i];
                l[i] = -_f[a + i] - abc;
                q[i] = _f[d + i] + abc;
                ex[i] = -.5 * l[i] / q[i];
            }
            for (var i = 0; i < 3; i++)
            {
                var j = (i + 1) % 3;
                if (DiagonalInner(am, dm, a, l, q, _f[a + j] - _f[a + i], _f[b + j] - _f[b + i] + _f[c + j] - _f[c + i],
                        _f[d + j] - _f[d + i], ex[i], ex[j]))
                    return true;
            }
            return false;
        }

        float Curve(int a, Span<float> l, Span<float> q, double t) => (float)MsdfGenerator.Median(
            t * (t * q[0] + l[0]) + _f[a], t * (t * q[1] + l[1]) + _f[a + 1], t * (t * q[2] + l[2]) + _f[a + 2]);

        bool DiagonalInner(float am, float dm, int a, Span<float> l, Span<float> q, float dA, float dBC, float dD, double ex0, double ex1)
        {
            Span<double> t = stackalloc double[2];
            var n = Solver.Quadratic(t, dD - dBC + dA, dBC - dA - dA, dA);
            for (var i = 0; i < n; i++)
            {
                if (!(t[i] > TEpsilon && t[i] < 1 - TEpsilon))
                    continue;
                var xm = Curve(a, l, q, t[i]);
                var flags = RangeTest(0, 1, t[i], am, dm, xm);
                flags |= AtExtreme(am, dm, a, l, q, ex0, t[i], xm);
                flags |= AtExtreme(am, dm, a, l, q, ex1, t[i], xm);
                if (Evaluate(t[i], flags))
                    return true;
            }
            return false;
        }

        int AtExtreme(float am, float dm, int a, Span<float> l, Span<float> q, double ex, double t, float xm)
        {
            if (!(ex > 0 && ex < 1))
                return 0;
            var em = Curve(a, l, q, ex);
            return ex > t ? RangeTest(0, ex, t, am, em, xm) : RangeTest(ex, 1, t, em, dm, xm);
        }
    }
}
