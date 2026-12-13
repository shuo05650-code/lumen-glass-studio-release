using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace LumenGlassStudio.Editor
{
    internal static class ShapeGeometry
    {
        internal static GraphicsPath Outline(Shape shape)
        {
            var path = new GraphicsPath();
            switch (shape.Kind)
            {
                case Shape.Circle:
                    path.AddEllipse(-60, -60, 120, 120);
                    break;
                case Shape.Ellipse:
                    path.AddEllipse(-85, -50, 170, 100);
                    break;
                case Shape.RoundedRectangle:
                    path.AddArc(-85, -55, 40, 40, 180, 90);
                    path.AddArc(45, -55, 40, 40, 270, 90);
                    path.AddArc(45, 15, 40, 40, 0, 90);
                    path.AddArc(-85, 15, 40, 40, 90, 90);
                    break;
                case Shape.Blob:
                    path.AddBezier(-78, -12, -84, -54, -30, -76, 12, -60);
                    path.AddBezier(12, -60, 48, -48, 92, -54, 83, 1);
                    path.AddBezier(83, 1, 76, 56, 30, 69, -9, 59);
                    path.AddBezier(-9, 59, -60, 46, -66, 72, -78, -12);
                    break;
                case Shape.Path:
                    for (int i = 0; i < shape.Nodes.Count; i++)
                    {
                        PathNode a = shape.Nodes[i];
                        PathNode b = shape.Nodes[(i + 1) % shape.Nodes.Count];
                        path.AddBezier(Point(a.Anchor), Sum(a.Anchor, a.Out), Sum(b.Anchor, b.In), Point(b.Anchor));
                    }
                    break;
            }
            path.CloseFigure();
            return path;
        }

        internal static Matrix ToCanvas(Transform transform, PointF origin)
        {
            var matrix = new Matrix();
            matrix.Translate(origin.X + transform.Position.X, origin.Y + transform.Position.Y);
            matrix.Rotate(transform.RotationDegrees);
            matrix.Scale(transform.Scale.X, transform.Scale.Y);
            return matrix;
        }

        internal static PointF Apply(Matrix matrix, PointF point)
        {
            PointF[] points = { point };
            matrix.TransformPoints(points);
            return points[0];
        }

        internal static Shape CreatePath(IList<PointF> anchors)
        {
            RectangleF bounds;
            using (var outline = new GraphicsPath())
            {
                var points = new PointF[anchors.Count];
                anchors.CopyTo(points, 0);
                outline.AddPolygon(points);
                bounds = outline.GetBounds();
            }
            var center = new PointF(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
            var shape = new Shape { Kind = Shape.Path, Nodes = new List<PathNode>() };
            shape.Transform.Position = new Vector(center.X, center.Y);
            for (int i = 0; i < anchors.Count; i++)
            {
                PointF a = anchors[i];
                PointF previous = anchors[(i + anchors.Count - 1) % anchors.Count];
                PointF next = anchors[(i + 1) % anchors.Count];
                shape.Nodes.Add(new PathNode
                {
                    Anchor = new Vector(a.X - center.X, a.Y - center.Y),
                    In = new Vector((previous.X - a.X) / 3, (previous.Y - a.Y) / 3),
                    Out = new Vector((next.X - a.X) / 3, (next.Y - a.Y) / 3)
                });
            }
            return shape;
        }

        internal static PointF Point(Vector value) { return new PointF(value.X, value.Y); }
        internal static PointF Sum(Vector a, Vector b) { return new PointF(a.X + b.X, a.Y + b.Y); }
    }
}
