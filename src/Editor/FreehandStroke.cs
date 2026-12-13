using System;
using System.Collections.Generic;
using System.Drawing;

namespace LumenGlassStudio.Editor
{
    internal enum FreehandSmoothing { Off, Light, Strong }

    internal sealed class FreehandStroke
    {
        internal const int MaxSamples = 4096;
        private const float SampleDistanceSquared = 2.25f;
        private readonly List<PointF> samples = new List<PointF>();

        internal bool Add(PointF point)
        {
            if (float.IsNaN(point.X) || float.IsNaN(point.Y) ||
                float.IsInfinity(point.X) || float.IsInfinity(point.Y))
                return false;
            point = new PointF(ClampCoordinate(point.X), ClampCoordinate(point.Y));
            if (samples.Count != 0 && DistanceSquared(samples[samples.Count - 1], point) < SampleDistanceSquared)
                return false;

            // Retain the entire stroke, including both ends, when input is unusually dense.
            if (samples.Count == MaxSamples)
            {
                int write = 1;
                for (int read = 2; read < samples.Count - 1; read += 2)
                    samples[write++] = samples[read];
                samples[write++] = samples[samples.Count - 1];
                samples.RemoveRange(write, samples.Count - write);
            }
            samples.Add(point);
            return true;
        }

        internal PointF[] PreviewPoints() { return samples.ToArray(); }

        internal Shape CreateShape(FreehandSmoothing smoothing)
        {
            if (samples.Count < 3)
                return null;

            var ring = new List<PointF>(samples);
            float snap = smoothing == FreehandSmoothing.Off ? 2 : 6;
            PointF first = ring[0];
            PointF last = ring[ring.Count - 1];
            if (DistanceSquared(first, last) <= snap * snap)
            {
                if (smoothing != FreehandSmoothing.Off)
                    ring[0] = new PointF((first.X + last.X) / 2, (first.Y + last.Y) / 2);
                ring.RemoveAt(ring.Count - 1);
            }
            if (ring.Count < 3 || !HasExtent(ring))
                return null;

            // Break the closed ring into open RDP ranges at three non-collinear anchors.
            int opposite = FurthestFrom(ring, 0);
            float dx = ring[opposite].X - ring[0].X, dy = ring[opposite].Y - ring[0].Y;
            int third = 0;
            float deviation = 0;
            for (int i = 1; i < ring.Count; i++)
            {
                float distance = Math.Abs(dx * (ring[i].Y - ring[0].Y) - dy * (ring[i].X - ring[0].X));
                if (distance > deviation)
                {
                    third = i;
                    deviation = distance;
                }
            }
            if (third == 0)
                return null;
            int[] anchors = { 0, Math.Min(opposite, third), Math.Max(opposite, third), ring.Count };
            ring.Add(ring[0]);

            float tolerance = smoothing == FreehandSmoothing.Strong ? 3f :
                smoothing == FreehandSmoothing.Light ? 1.3f : 0.45f;
            List<PointF> reduced = Simplify(ring, anchors, tolerance);
            while (reduced.Count > Shape.MaxNodes)
            {
                tolerance *= 1.5f;
                reduced = Simplify(ring, anchors, tolerance);
            }
            if (reduced.Count < 3)
                return null;

            Shape shape = ShapeGeometry.CreatePath(reduced);
            if (smoothing != FreehandSmoothing.Off)
                Smooth(shape.Nodes, smoothing == FreehandSmoothing.Strong ? 1f : 0.55f);
            return shape;
        }

        private static bool HasExtent(List<PointF> ring)
        {
            int a = FurthestFrom(ring, 0);
            int b = FurthestFrom(ring, a);
            PointF start = ring[a], end = ring[b];
            float length = (float)Math.Sqrt(DistanceSquared(start, end));
            if (length < 10)
                return false;
            float low = 0, high = 0;
            foreach (PointF point in ring)
            {
                float cross = (end.X - start.X) * (point.Y - start.Y) - (end.Y - start.Y) * (point.X - start.X);
                low = Math.Min(low, cross);
                high = Math.Max(high, cross);
            }
            return high - low >= 4 * length;
        }

        private static int FurthestFrom(List<PointF> ring, int origin)
        {
            int result = origin;
            float best = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                float distance = DistanceSquared(ring[i], ring[origin]);
                if (distance > best)
                {
                    result = i;
                    best = distance;
                }
            }
            return result;
        }

        private static List<PointF> Simplify(List<PointF> ring, int[] anchors, float tolerance)
        {
            var keep = new bool[ring.Count];
            var ranges = new Stack<Range>();
            for (int i = 1; i < anchors.Length; i++)
            {
                keep[anchors[i - 1]] = true;
                ranges.Push(new Range(anchors[i - 1], anchors[i]));
            }
            float epsilon = tolerance * tolerance;
            while (ranges.Count != 0)
            {
                Range range = ranges.Pop();
                float maximum = epsilon;
                int split = -1;
                for (int i = range.Start + 1; i < range.End; i++)
                {
                    float distance = SegmentDistanceSquared(ring[i], ring[range.Start], ring[range.End]);
                    if (distance > maximum)
                    {
                        maximum = distance;
                        split = i;
                    }
                }
                if (split >= 0)
                {
                    keep[split] = true;
                    ranges.Push(new Range(range.Start, split));
                    ranges.Push(new Range(split, range.End));
                }
            }

            var points = new List<PointF>();
            for (int i = 0; i < ring.Count - 1; i++)
                if (keep[i] && (points.Count == 0 || points[points.Count - 1] != ring[i]))
                    points.Add(ring[i]);
            if (points.Count > 1 && points[0] == points[points.Count - 1])
                points.RemoveAt(points.Count - 1);
            return points;
        }

        private static void Smooth(List<PathNode> nodes, float strength)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                PathNode node = nodes[i];
                Vector previous = nodes[(i + nodes.Count - 1) % nodes.Count].Anchor;
                Vector next = nodes[(i + 1) % nodes.Count].Anchor;
                Vector incoming = new Vector(node.Anchor.X - previous.X, node.Anchor.Y - previous.Y);
                Vector outgoing = new Vector(next.X - node.Anchor.X, next.Y - node.Anchor.Y);
                float inLength = Length(incoming), outLength = Length(outgoing);
                if (inLength == 0 || outLength == 0)
                    continue;
                incoming = new Vector(incoming.X / inLength, incoming.Y / inLength);
                outgoing = new Vector(outgoing.X / outLength, outgoing.Y / outLength);
                // Preserve turns sharper than 60 degrees, including an intentional corner at the seam.
                if (incoming.X * outgoing.X + incoming.Y * outgoing.Y < 0.5f)
                    continue;
                var tangent = new Vector(incoming.X + outgoing.X, incoming.Y + outgoing.Y);
                float length = Length(tangent);
                float left = HandleLength(inLength, outLength, strength) / length;
                float right = HandleLength(outLength, inLength, strength) / length;
                node.In = new Vector(-tangent.X * left, -tangent.Y * left);
                node.Out = new Vector(tangent.X * right, tangent.Y * right);
            }
        }

        private static float HandleLength(float adjacent, float other, float strength)
        {
            return Math.Min(ProjectDocument.CoordinateLimit - 1, Math.Min(adjacent, other * 2) * strength / 3);
        }

        private static float SegmentDistanceSquared(PointF point, PointF a, PointF b)
        {
            float length = DistanceSquared(a, b);
            if (length == 0)
                return DistanceSquared(point, a);
            float x = b.X - a.X, y = b.Y - a.Y;
            float t = Math.Max(0, Math.Min(1, ((point.X - a.X) * x + (point.Y - a.Y) * y) / length));
            return DistanceSquared(point, new PointF(a.X + t * x, a.Y + t * y));
        }

        private static float DistanceSquared(PointF a, PointF b)
        {
            float x = a.X - b.X, y = a.Y - b.Y;
            return x * x + y * y;
        }

        private static float Length(Vector vector) { return (float)Math.Sqrt(vector.X * vector.X + vector.Y * vector.Y); }

        private static float ClampCoordinate(float value)
        {
            return Math.Max(-ProjectDocument.CoordinateLimit, Math.Min(ProjectDocument.CoordinateLimit, value));
        }

        private struct Range
        {
            internal readonly int Start, End;
            internal Range(int start, int end) { Start = start; End = end; }
        }
    }
}
