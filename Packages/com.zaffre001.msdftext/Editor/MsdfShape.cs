// A C# port of the core of msdfgen (https://github.com/chlumsky/msdfgen, MIT, Copyright (c) 2014-2026 Viktor Chlumsky).
// In this file: Vector2, equation-solver, edge-segments, Contour, Shape, convergent-curve-ordering, edge-coloring (simple).
// The full license is in Third Party Notices.md.
using System;
using System.Collections.Generic;

namespace Zaffre.UI.EditorTools
{
    /// <summary>Double precision vector for glyph coordinates (font units, y up).</summary>
    public readonly struct V2 : IEquatable<V2>
    {
        public readonly double X, Y;

        public V2(double x, double y)
        {
            X = x;
            Y = y;
        }

        public bool IsZero => X == 0 && Y == 0;
        public double Length => Math.Sqrt(X * X + Y * Y);

        /// <summary>Length 1. A zero vector gives (0, 1), or stays zero with allowZero.</summary>
        public V2 Normalize(bool allowZero = false)
        {
            var len = Length;
            return len != 0 ? new V2(X / len, Y / len) : new V2(0, allowZero ? 0 : 1);
        }

        public V2 Orthogonal(bool polarity) => polarity ? new V2(-Y, X) : new V2(Y, -X);

        public static double Dot(V2 a, V2 b) => a.X * b.X + a.Y * b.Y;
        public static double Cross(V2 a, V2 b) => a.X * b.Y - a.Y * b.X;
        public static V2 Mix(V2 a, V2 b, double t) => new((1 - t) * a.X + t * b.X, (1 - t) * a.Y + t * b.Y);

        public static V2 operator +(V2 a, V2 b) => new(a.X + b.X, a.Y + b.Y);
        public static V2 operator -(V2 a, V2 b) => new(a.X - b.X, a.Y - b.Y);
        public static V2 operator -(V2 a) => new(-a.X, -a.Y);
        public static V2 operator *(double s, V2 a) => new(s * a.X, s * a.Y);
        public static bool operator ==(V2 a, V2 b) => a.X == b.X && a.Y == b.Y;
        public static bool operator !=(V2 a, V2 b) => !(a == b);
        public bool Equals(V2 other) => this == other;
        public override bool Equals(object obj) => obj is V2 v && this == v;
        public override int GetHashCode() => HashCode.Combine(X, Y);
    }

    static class Solver
    {
        /// <summary>The sign, with 0 counting as -1.</summary>
        public static int NonZeroSign(double n) => n > 0 ? 1 : -1;

        /// <summary>ax² + bx + c = 0. Returns the number of solutions (-1 if everything is one).</summary>
        public static int Quadratic(Span<double> x, double a, double b, double c)
        {
            if (a == 0 || Math.Abs(b) > 1e12 * Math.Abs(a))
            {
                if (b == 0)
                    return c == 0 ? -1 : 0;
                x[0] = -c / b;
                return 1;
            }
            var dscr = b * b - 4 * a * c;
            if (dscr > 0)
            {
                dscr = Math.Sqrt(dscr);
                x[0] = (-b + dscr) / (2 * a);
                x[1] = (-b - dscr) / (2 * a);
                return 2;
            }
            if (dscr == 0)
            {
                x[0] = -b / (2 * a);
                return 1;
            }
            return 0;
        }

        static int CubicNormed(Span<double> x, double a, double b, double c)
        {
            var a2 = a * a;
            var q = 1 / 9.0 * (a2 - 3 * b);
            var r = 1 / 54.0 * (a * (2 * a2 - 9 * b) + 27 * c);
            var r2 = r * r;
            var q3 = q * q * q;
            a *= 1 / 3.0;
            if (r2 < q3)
            {
                var t = Math.Acos(Math.Clamp(r / Math.Sqrt(q3), -1, 1));
                q = -2 * Math.Sqrt(q);
                x[0] = q * Math.Cos(1 / 3.0 * t) - a;
                x[1] = q * Math.Cos(1 / 3.0 * (t + 2 * Math.PI)) - a;
                x[2] = q * Math.Cos(1 / 3.0 * (t - 2 * Math.PI)) - a;
                return 3;
            }
            var u = (r < 0 ? 1 : -1) * Math.Pow(Math.Abs(r) + Math.Sqrt(r2 - q3), 1 / 3.0);
            var v = u == 0 ? 0 : q / u;
            x[0] = u + v - a;
            if (u == v || Math.Abs(u - v) < 1e-12 * Math.Abs(u + v))
            {
                x[1] = -.5 * (u + v) - a;
                return 2;
            }
            return 1;
        }

        /// <summary>ax³ + bx² + cx + d = 0.</summary>
        public static int Cubic(Span<double> x, double a, double b, double c, double d)
        {
            if (a != 0)
            {
                var bn = b / a;
                if (Math.Abs(bn) < 1e6)
                    return CubicNormed(x, bn, c / a, d / a);
            }
            return Quadratic(x, b, c, d);
        }
    }

    /// <summary>A signed distance, and the value that picks the edge facing the point more directly when distances are equal.</summary>
    struct SignedDistance
    {
        public double Distance, Dot;

        public SignedDistance(double distance, double dot)
        {
            Distance = distance;
            Dot = dot;
        }

        public static readonly SignedDistance Far = new(-double.MaxValue, 0);

        public readonly bool NearerThan(in SignedDistance b)
        {
            double x = Math.Abs(Distance), y = Math.Abs(b.Distance);
            return x < y || (x == y && Dot < b.Dot);
        }
    }

    /// <summary>The channels that an edge goes into (bits).</summary>
    [Flags]
    public enum EdgeColor { Black = 0, Red = 1, Green = 2, Yellow = 3, Blue = 4, Magenta = 5, Cyan = 6, White = 7 }

    /// <summary>One edge of a contour: a line, or a quadratic or cubic Bezier curve.</summary>
    public sealed class Edge
    {
        const int CubicStarts = 4, CubicSteps = 4;

        public int Order;
        public V2 P0, P1, P2, P3;
        public EdgeColor Color = EdgeColor.White;

        Edge(int order, V2 p0, V2 p1, V2 p2, V2 p3, EdgeColor color)
        {
            Order = order;
            P0 = p0;
            P1 = p1;
            P2 = p2;
            P3 = p3;
            Color = color;
        }

        static Edge RawLine(V2 a, V2 b, EdgeColor c) => new(1, a, b, default, default, c);
        static Edge RawQuad(V2 a, V2 b, V2 d, EdgeColor c) => new(2, a, b, d, default, c);
        static Edge RawCubic(V2 a, V2 b, V2 d, V2 e, EdgeColor c) => new(3, a, b, d, e, c);

        public static Edge Line(V2 p0, V2 p1) => RawLine(p0, p1, EdgeColor.White);

        public static Edge Quadratic(V2 p0, V2 p1, V2 p2) =>
            V2.Cross(p1 - p0, p2 - p1) == 0 ? Line(p0, p2) : RawQuad(p0, p1, p2, EdgeColor.White);

        public static Edge Cubic(V2 p0, V2 p1, V2 p2, V2 p3)
        {
            var p12 = p2 - p1;
            if (V2.Cross(p1 - p0, p12) == 0 && V2.Cross(p12, p3 - p2) == 0)
                return Line(p0, p3);
            p12 = 1.5 * p1 - .5 * p0;
            return p12 == 1.5 * p2 - .5 * p3 ? RawQuad(p0, p12, p3, EdgeColor.White) : RawCubic(p0, p1, p2, p3, EdgeColor.White);
        }

        public V2 Start => P0;
        public V2 End => Order == 1 ? P1 : Order == 2 ? P2 : P3;

        internal V2 Control(int i) => i switch { 0 => P0, 1 => P1, 2 => P2, _ => P3 };

        public V2 Point(double t)
        {
            switch (Order)
            {
                case 1:
                    return V2.Mix(P0, P1, t);
                case 2:
                    return V2.Mix(V2.Mix(P0, P1, t), V2.Mix(P1, P2, t), t);
                default:
                    var p12 = V2.Mix(P1, P2, t);
                    return V2.Mix(V2.Mix(V2.Mix(P0, P1, t), p12, t), V2.Mix(p12, V2.Mix(P2, P3, t), t), t);
            }
        }

        public V2 Direction(double t)
        {
            switch (Order)
            {
                case 1:
                    return P1 - P0;
                case 2:
                {
                    var tangent = V2.Mix(P1 - P0, P2 - P1, t);
                    return tangent.IsZero ? P2 - P0 : tangent;
                }
                default:
                {
                    var tangent = V2.Mix(V2.Mix(P1 - P0, P2 - P1, t), V2.Mix(P2 - P1, P3 - P2, t), t);
                    if (tangent.IsZero)
                    {
                        if (t == 0) return P2 - P0;
                        if (t == 1) return P3 - P1;
                    }
                    return tangent;
                }
            }
        }

        internal SignedDistance Distance(V2 origin, out double param) => Order switch
        {
            1 => LineDistance(origin, out param),
            2 => QuadraticDistance(origin, out param),
            _ => CubicDistance(origin, out param),
        };

        SignedDistance LineDistance(V2 origin, out double param)
        {
            var aq = origin - P0;
            var ab = P1 - P0;
            param = V2.Dot(aq, ab) / V2.Dot(ab, ab);
            var eq = (param > .5 ? P1 : P0) - origin;
            var endpoint = eq.Length;
            if (param > 0 && param < 1)
            {
                var ortho = V2.Dot(ab.Normalize().Orthogonal(false), aq);
                if (Math.Abs(ortho) < endpoint)
                    return new SignedDistance(ortho, 0);
            }
            return new SignedDistance(Solver.NonZeroSign(V2.Cross(aq, ab)) * endpoint, Math.Abs(V2.Dot(ab.Normalize(), eq.Normalize())));
        }

        SignedDistance QuadraticDistance(V2 origin, out double param)
        {
            var qa = P0 - origin;
            var ab = P1 - P0;
            var br = P2 - P1 - ab;
            Span<double> t = stackalloc double[3];
            var n = Solver.Cubic(t, V2.Dot(br, br), 3 * V2.Dot(ab, br), 2 * V2.Dot(ab, ab) + V2.Dot(qa, br), V2.Dot(qa, ab));

            var ep = Direction(0);
            var min = Solver.NonZeroSign(V2.Cross(ep, qa)) * qa.Length;
            param = -V2.Dot(qa, ep) / V2.Dot(ep, ep);
            var toEnd = (P2 - origin).Length;
            if (toEnd < Math.Abs(min))
            {
                ep = Direction(1);
                min = Solver.NonZeroSign(V2.Cross(ep, P2 - origin)) * toEnd;
                param = V2.Dot(origin - P1, ep) / V2.Dot(ep, ep);
            }
            for (var i = 0; i < n; i++)
            {
                if (!(t[i] > 0 && t[i] < 1))
                    continue;
                var qe = qa + 2 * t[i] * ab + t[i] * t[i] * br;
                var distance = qe.Length;
                if (distance <= Math.Abs(min))
                {
                    min = Solver.NonZeroSign(V2.Cross(ab + t[i] * br, qe)) * distance;
                    param = t[i];
                }
            }
            return Finish(origin, min, param, qa, P2);
        }

        SignedDistance CubicDistance(V2 origin, out double param)
        {
            var qa = P0 - origin;
            var ab = P1 - P0;
            var br = P2 - P1 - ab;
            var cs = P3 - P2 - (P2 - P1) - br;

            var ep = Direction(0);
            var min = Solver.NonZeroSign(V2.Cross(ep, qa)) * qa.Length;
            param = -V2.Dot(qa, ep) / V2.Dot(ep, ep);
            var toEnd = (P3 - origin).Length;
            if (toEnd < Math.Abs(min))
            {
                ep = Direction(1);
                min = Solver.NonZeroSign(V2.Cross(ep, P3 - origin)) * toEnd;
                param = V2.Dot(ep - (P3 - origin), ep) / V2.Dot(ep, ep);
            }
            for (var i = 0; i <= CubicStarts; i++)
            {
                var t = 1.0 / CubicStarts * i;
                var qe = qa + 3 * t * ab + 3 * t * t * br + t * t * t * cs;
                var d1 = 3 * ab + 6 * t * br + 3 * t * t * cs;
                var d2 = 6 * br + 6 * t * cs;
                var next = t - V2.Dot(qe, d1) / (V2.Dot(d1, d1) + V2.Dot(qe, d2));
                if (!(next > 0 && next < 1))
                    continue;
                var steps = CubicSteps;
                do
                {
                    t = next;
                    qe = qa + 3 * t * ab + 3 * t * t * br + t * t * t * cs;
                    d1 = 3 * ab + 6 * t * br + 3 * t * t * cs;
                    if (--steps == 0)
                        break;
                    d2 = 6 * br + 6 * t * cs;
                    next = t - V2.Dot(qe, d1) / (V2.Dot(d1, d1) + V2.Dot(qe, d2));
                } while (next > 0 && next < 1);
                var distance = qe.Length;
                if (distance < Math.Abs(min))
                {
                    min = Solver.NonZeroSign(V2.Cross(d1, qe)) * distance;
                    param = t;
                }
            }
            return Finish(origin, min, param, qa, P3);
        }

        SignedDistance Finish(V2 origin, double min, double param, V2 qa, V2 end)
        {
            if (param >= 0 && param <= 1)
                return new SignedDistance(min, 0);
            return param < .5
                ? new SignedDistance(min, Math.Abs(V2.Dot(Direction(0).Normalize(), qa.Normalize())))
                : new SignedDistance(min, Math.Abs(V2.Dot(Direction(1).Normalize(), (end - origin).Normalize())));
        }

        /// <summary>Past an end point, uses the distance to the straight extension of the edge instead (the distance that keeps corners sharp).</summary>
        internal void ToPerpendicular(ref SignedDistance distance, V2 origin, double param)
        {
            if (param < 0)
            {
                var dir = Direction(0).Normalize();
                var aq = origin - Start;
                if (V2.Dot(aq, dir) < 0)
                    Take(ref distance, V2.Cross(aq, dir));
            }
            else if (param > 1)
            {
                var dir = Direction(1).Normalize();
                var bq = origin - End;
                if (V2.Dot(bq, dir) > 0)
                    Take(ref distance, V2.Cross(bq, dir));
            }

            static void Take(ref SignedDistance d, double perpendicular)
            {
                if (Math.Abs(perpendicular) <= Math.Abs(d.Distance))
                    d = new SignedDistance(perpendicular, 0);
            }
        }

        /// <summary>x and direction (up or down) of the points where it crosses the horizontal line at y (three at most).</summary>
        internal int Scanline(Span<double> x, Span<int> dy, double y)
        {
            if (Order == 1)
            {
                if ((y >= P0.Y && y < P1.Y) || (y >= P1.Y && y < P0.Y))
                {
                    var t = (y - P0.Y) / (P1.Y - P0.Y);
                    x[0] = (1 - t) * P0.X + t * P1.X;
                    dy[0] = Math.Sign(P1.Y - P0.Y);
                    return 1;
                }
                return 0;
            }

            var cubic = Order == 3;
            var end = End;
            int max = Order, total = 0, next = y > P0.Y ? 1 : -1;
            x[0] = P0.X;
            if (P0.Y == y)
            {
                var rises = cubic
                    ? P0.Y < P1.Y || (P0.Y == P1.Y && (P0.Y < P2.Y || (P0.Y == P2.Y && P0.Y < P3.Y)))
                    : P0.Y < P1.Y || (P0.Y == P1.Y && P0.Y < P2.Y);
                if (rises)
                    dy[total++] = 1;
                else
                    next = 1;
            }
            {
                var ab = P1 - P0;
                var br = P2 - P1 - ab;
                var cs = cubic ? P3 - P2 - (P2 - P1) - br : default;
                Span<double> t = stackalloc double[3];
                var n = cubic
                    ? Solver.Cubic(t, cs.Y, 3 * br.Y, 3 * ab.Y, P0.Y - y)
                    : Solver.Quadratic(t, br.Y, 2 * ab.Y, P0.Y - y);
                if (n >= 2)
                {
                    if (t[0] > t[1])
                        (t[0], t[1]) = (t[1], t[0]);
                    if (n >= 3 && t[1] > t[2])
                    {
                        (t[1], t[2]) = (t[2], t[1]);
                        if (t[0] > t[1])
                            (t[0], t[1]) = (t[1], t[0]);
                    }
                }
                for (var i = 0; i < n && total < max; i++)
                {
                    var s = t[i];
                    if (!(s >= 0 && s <= 1))
                        continue;
                    x[total] = cubic
                        ? P0.X + 3 * s * ab.X + 3 * s * s * br.X + s * s * s * cs.X
                        : P0.X + 2 * s * ab.X + s * s * br.X;
                    var slope = cubic ? ab.Y + 2 * s * br.Y + s * s * cs.Y : ab.Y + s * br.Y;
                    if (next * slope >= 0)
                    {
                        dy[total++] = next;
                        next = -next;
                    }
                }
            }
            if (end.Y == y)
            {
                if (next > 0 && total > 0)
                {
                    total--;
                    next = -1;
                }
                var falls = cubic
                    ? P3.Y < P2.Y || (P3.Y == P2.Y && (P3.Y < P1.Y || (P3.Y == P1.Y && P3.Y < P0.Y)))
                    : P2.Y < P1.Y || (P2.Y == P1.Y && P2.Y < P0.Y);
                if (falls && total < max)
                {
                    x[total] = end.X;
                    if (next < 0)
                    {
                        dy[total++] = -1;
                        next = 1;
                    }
                }
            }
            if (next != (y >= end.Y ? 1 : -1))
            {
                if (total > 0)
                {
                    total--;
                }
                else
                {
                    if (Math.Abs(end.Y - y) < Math.Abs(P0.Y - y))
                        x[total] = end.X;
                    dy[total++] = next;
                }
            }
            return total;
        }

        internal void Bound(ref Bounds b)
        {
            b.Add(Start);
            b.Add(End);
            if (Order == 2)
            {
                var bot = P1 - P0 - (P2 - P1);
                if (bot.X != 0)
                    AddInside(ref b, (P1.X - P0.X) / bot.X);
                if (bot.Y != 0)
                    AddInside(ref b, (P1.Y - P0.Y) / bot.Y);
            }
            else if (Order == 3)
            {
                var a0 = P1 - P0;
                var a1 = 2 * (P2 - P1 - a0);
                var a2 = P3 - 3 * P2 + 3 * P1 - P0;
                Span<double> t = stackalloc double[2];
                var n = Solver.Quadratic(t, a2.X, a1.X, a0.X);
                for (var i = 0; i < n; i++)
                    AddInside(ref b, t[i]);
                n = Solver.Quadratic(t, a2.Y, a1.Y, a0.Y);
                for (var i = 0; i < n; i++)
                    AddInside(ref b, t[i]);
            }
        }

        void AddInside(ref Bounds b, double t)
        {
            if (t > 0 && t < 1)
                b.Add(Point(t));
        }

        internal void Reverse()
        {
            switch (Order)
            {
                case 1:
                    (P0, P1) = (P1, P0);
                    break;
                case 2:
                    (P0, P2) = (P2, P0);
                    break;
                default:
                    (P0, P1, P2, P3) = (P3, P2, P1, P0);
                    break;
            }
        }

        internal void SplitInThirds(List<Edge> into)
        {
            const double a = 1 / 3.0, b = 2 / 3.0;
            V2 pa = Point(a), pb = Point(b);
            switch (Order)
            {
                case 1:
                    into.Add(RawLine(P0, pa, Color));
                    into.Add(RawLine(pa, pb, Color));
                    into.Add(RawLine(pb, P1, Color));
                    break;
                case 2:
                    into.Add(RawQuad(P0, V2.Mix(P0, P1, a), pa, Color));
                    into.Add(RawQuad(pa, V2.Mix(V2.Mix(P0, P1, 5 / 9.0), V2.Mix(P1, P2, 4 / 9.0), .5), pb, Color));
                    into.Add(RawQuad(pb, V2.Mix(P1, P2, b), P2, Color));
                    break;
                default:
                    into.Add(RawCubic(P0, P0 == P1 ? P0 : V2.Mix(P0, P1, a), V2.Mix(V2.Mix(P0, P1, a), V2.Mix(P1, P2, a), a), pa, Color));
                    into.Add(RawCubic(pa,
                        V2.Mix(V2.Mix(V2.Mix(P0, P1, a), V2.Mix(P1, P2, a), a), V2.Mix(V2.Mix(P1, P2, a), V2.Mix(P2, P3, a), a), b),
                        V2.Mix(V2.Mix(V2.Mix(P0, P1, b), V2.Mix(P1, P2, b), b), V2.Mix(V2.Mix(P1, P2, b), V2.Mix(P2, P3, b), b), a),
                        pb, Color));
                    into.Add(RawCubic(pb, V2.Mix(V2.Mix(P1, P2, b), V2.Mix(P2, P3, b), b), P2 == P3 ? P3 : V2.Mix(P2, P3, b), P3, Color));
                    break;
            }
        }

        /// <summary>Spreads two edges that turn back almost onto each other (pushes the control point near the end param along vector).</summary>
        internal void Deconverge(int param, V2 vector)
        {
            if (Order == 2)
            {
                var mid = P1;
                P3 = P2;
                P2 = V2.Mix(mid, P3, 1 / 3.0);
                P1 = V2.Mix(P0, mid, 2 / 3.0);
                Order = 3;
            }
            if (Order != 3)
                return;
            if (param == 0)
                P1 += (P1 - P0).Length * vector;
            else
                P2 += (P2 - P3).Length * vector;
        }
    }

    public struct Bounds
    {
        public double L, B, R, T;
        public static readonly Bounds Empty = new() { L = 1e240, B = 1e240, R = -1e240, T = -1e240 };

        internal void Add(V2 p)
        {
            if (p.X < L) L = p.X;
            if (p.Y < B) B = p.Y;
            if (p.X > R) R = p.X;
            if (p.Y > T) T = p.Y;
        }
    }

    /// <summary>One closed contour.</summary>
    public sealed class Contour
    {
        public readonly List<Edge> Edges = new();

        static double Shoelace(V2 a, V2 b) => (b.X - a.X) * (a.Y + b.Y);

        public int Winding()
        {
            var n = Edges.Count;
            if (n == 0)
                return 0;
            double total = 0;
            if (n == 1)
            {
                V2 a = Edges[0].Point(0), b = Edges[0].Point(1 / 3.0), c = Edges[0].Point(2 / 3.0);
                total = Shoelace(a, b) + Shoelace(b, c) + Shoelace(c, a);
            }
            else if (n == 2)
            {
                V2 a = Edges[0].Point(0), b = Edges[0].Point(.5), c = Edges[1].Point(0), d = Edges[1].Point(.5);
                total = Shoelace(a, b) + Shoelace(b, c) + Shoelace(c, d) + Shoelace(d, a);
            }
            else
            {
                var prev = Edges[n - 1].Start;
                foreach (var edge in Edges)
                {
                    total += Shoelace(prev, edge.Start);
                    prev = edge.Start;
                }
            }
            return Math.Sign(total);
        }

        internal void Reverse()
        {
            Edges.Reverse();
            foreach (var edge in Edges)
                edge.Reverse();
        }
    }

    /// <summary>The shape of one glyph (several contours).</summary>
    public sealed class Shape
    {
        const double CornerDotEpsilon = .000001, DeconvergeOvershoot = 1.11111111111111111;

        public readonly List<Contour> Contours = new();

        public bool IsEmpty => Contours.Count == 0;

        public Bounds GetBounds()
        {
            var b = Bounds.Empty;
            foreach (var contour in Contours)
                foreach (var edge in contour.Edges)
                    edge.Bound(ref b);
            return b;
        }

        /// <summary>Prepares the shape for a distance field: splits contours of a single edge in three and spreads edges that turn back on themselves.</summary>
        public void Normalize()
        {
            foreach (var contour in Contours)
            {
                var edges = contour.Edges;
                if (edges.Count == 1)
                {
                    var only = edges[0];
                    edges.Clear();
                    only.SplitInThirds(edges);
                    continue;
                }
                if (edges.Count == 0)
                    continue;
                var prev = edges[^1];
                foreach (var edge in edges)
                {
                    var prevDir = prev.Direction(1).Normalize();
                    var curDir = edge.Direction(0).Normalize();
                    if (V2.Dot(prevDir, curDir) < CornerDotEpsilon - 1)
                    {
                        const double k = CornerDotEpsilon - 1;
                        var factor = DeconvergeOvershoot * Math.Sqrt(1 - k * k) / k;
                        var axis = factor * (curDir - prevDir).Normalize();
                        if (CurveOrdering.Compare(prev, edge) < 0)
                            axis = -axis;
                        prev.Deconverge(1, axis.Orthogonal(true));
                        edge.Deconverge(0, axis.Orthogonal(false));
                    }
                    prev = edge;
                }
            }
        }

        /// <summary>
        /// Makes outer contours clockwise (positive inside). TrueType is clockwise and CFF counterclockwise, so it depends on the font.
        /// All contours flip together, to keep their directions relative to each other (holes). The same method as msdf-atlas-gen.
        /// </summary>
        public void FixWinding()
        {
            var b = GetBounds();
            var outside = new V2(b.L - (b.R - b.L) - 1, b.B - (b.T - b.B) - 1);
            var min = SignedDistance.Far;
            foreach (var contour in Contours)
                foreach (var edge in contour.Edges)
                {
                    var d = edge.Distance(outside, out _);
                    if (d.NearerThan(min))
                        min = d;
                }
            if (min.Distance <= 0)
                return;
            foreach (var contour in Contours)
                contour.Reverse();
        }

        static int Trichotomy(int position, int n) => (3 * position + 1) / n - 1;

        static void Switch(ref EdgeColor color, ref ulong seed, EdgeColor banned = EdgeColor.Black)
        {
            var combined = color & banned;
            if (combined is EdgeColor.Red or EdgeColor.Green or EdgeColor.Blue)
            {
                color = combined ^ EdgeColor.White;
                return;
            }
            var shifted = (int)color << (1 + (int)(seed & 1));
            seed >>= 1;
            color = (EdgeColor)((shifted | shifted >> 3) & 7);
        }

        /// <summary>Colors the edges so that the channels change at every corner (edgeColoringSimple). This is what keeps corners sharp.</summary>
        public void ColorEdges(double angleThreshold = 3.0)
        {
            var crossThreshold = Math.Sin(angleThreshold);
            ulong seed = 0;
            var color = EdgeColor.Cyan;
            var corners = new List<int>();
            foreach (var contour in Contours)
            {
                var edges = contour.Edges;
                if (edges.Count == 0)
                    continue;
                corners.Clear();
                var prev = edges[^1].Direction(1);
                for (var i = 0; i < edges.Count; i++)
                {
                    V2 a = prev.Normalize(), b = edges[i].Direction(0).Normalize();
                    if (V2.Dot(a, b) <= 0 || Math.Abs(V2.Cross(a, b)) > crossThreshold)
                        corners.Add(i);
                    prev = edges[i].Direction(1);
                }

                if (corners.Count == 0)
                {
                    Switch(ref color, ref seed);
                    foreach (var edge in edges)
                        edge.Color = color;
                }
                else if (corners.Count == 1)
                {
                    // Teardrop: only one corner, so it is colored in three parts
                    Switch(ref color, ref seed);
                    var first = color;
                    Switch(ref color, ref seed);
                    var last = color;
                    var corner = corners[0];
                    if (edges.Count < 3)
                    {
                        var parts = new List<Edge>();
                        for (var i = 0; i < edges.Count; i++)
                            edges[(corner + i) % edges.Count].SplitInThirds(parts);
                        edges.Clear();
                        edges.AddRange(parts);
                        corner = 0;
                    }
                    var m = edges.Count;
                    for (var i = 0; i < m; i++)
                        edges[(corner + i) % m].Color = Trichotomy(i, m) switch { -1 => first, 0 => EdgeColor.White, _ => last };
                }
                else
                {
                    int spline = 0, start = corners[0], m = edges.Count;
                    Switch(ref color, ref seed);
                    var initial = color;
                    for (var i = 0; i < m; i++)
                    {
                        var index = (start + i) % m;
                        if (spline + 1 < corners.Count && corners[spline + 1] == index)
                        {
                            spline++;
                            Switch(ref color, ref seed, spline == corners.Count - 1 ? initial : EdgeColor.Black);
                        }
                        edges[index].Color = color;
                    }
                }
            }
        }
    }

    /// <summary>Of two curves that leave a point in the same direction, which one is on the left? (convergent-curve-ordering)</summary>
    static class CurveOrdering
    {
        static int Simplify(Span<V2> p, int order)
        {
            if (order == 3 && (p[1] == p[0] || p[1] == p[3]) && (p[2] == p[0] || p[2] == p[3]))
            {
                p[1] = p[3];
                order = 1;
            }
            if (order == 2 && (p[1] == p[0] || p[1] == p[2]))
            {
                p[1] = p[2];
                order = 1;
            }
            if (order == 1 && p[0] == p[1])
                order = 0;
            return order;
        }

        public static int Compare(Edge a, Edge b)
        {
            Span<V2> before = stackalloc V2[4], after = stackalloc V2[4];
            int na = a.Order, nb = b.Order;
            for (var i = 0; i <= na; i++)
                before[i] = a.Control(i);
            for (var i = 0; i <= nb; i++)
                after[i] = b.Control(i);
            if (before[na] != after[0])
                return 0;
            na = Simplify(before, na);
            nb = Simplify(after, nb);
            if (na == 0 || nb == 0)
                return 0;
            // In order away from the corner: A[0] = B[0] = the corner
            Span<V2> pa = stackalloc V2[4];
            pa[0] = after[0];
            for (var i = 1; i <= na; i++)
                pa[i] = before[na - i];
            Derivatives(pa, na, out var a1, out var a2, out var a3);
            Derivatives(after, nb, out var b1, out var b2, out var b3);

            double d;
            if (!a1.IsZero && !b1.IsZero)
            {
                double s = a1.Length, t = b1.Length;
                if ((d = s * V2.Cross(a1, b2) + t * V2.Cross(a2, b1)) != 0) return Math.Sign(d);
                if ((d = s * s * V2.Cross(a1, b3) + s * t * V2.Cross(a2, b2) + t * t * V2.Cross(a3, b1)) != 0) return Math.Sign(d);
                if ((d = s * V2.Cross(a2, b3) + t * V2.Cross(a3, b2)) != 0) return Math.Sign(d);
                return Math.Sign(V2.Cross(a3, b3));
            }
            var sign = 1;
            if (!a1.IsZero)
            {
                b1 = a1;
                (a2, b2) = (b2, a2);
                (a3, b3) = (b3, a3);
                sign = -1;
            }
            if (!b1.IsZero)
            {
                if ((d = V2.Cross(a3, b1)) != 0) return sign * Math.Sign(d);
                if ((d = V2.Cross(a2, b2)) != 0) return sign * Math.Sign(d);
                if ((d = V2.Cross(a3, b2)) != 0) return sign * Math.Sign(d);
                if ((d = V2.Cross(a2, b3)) != 0) return sign * Math.Sign(d);
                return sign * Math.Sign(V2.Cross(a3, b3));
            }
            if ((d = Math.Sqrt(a2.Length) * V2.Cross(a2, b3) + Math.Sqrt(b2.Length) * V2.Cross(a3, b2)) != 0) return Math.Sign(d);
            return Math.Sign(V2.Cross(a3, b3));
        }

        static void Derivatives(Span<V2> p, int n, out V2 d1, out V2 d2, out V2 d3)
        {
            d1 = p[1] - p[0];
            d2 = d3 = default;
            if (n >= 2)
                d2 = p[2] - p[1] - d1;
            if (n >= 3)
            {
                d3 = p[3] - p[2] - (p[2] - p[1]) - d2;
                d2 = 3 * d2;
            }
            d1 = n * d1;
        }
    }
}
