using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal sealed class ShapeCanvas : Control
    {
        private enum ActionKind { Move, Scale, Rotate, Anchor, Incoming, Outgoing }

        private readonly EditHistory history;
        private readonly IShapeRenderer renderer;
        private HighlightClock animation;
        private readonly List<PointF> draft = new List<PointF>();
        private int selected = -1;
        private int activeNode = -1;
        private bool editingNodes;
        private bool drawing;
        private FreehandStroke freehandStroke;
        private ProjectDocument preview;
        private Material materialDraft;
        private ActionKind action;
        private PointF start;
        private bool moved;

        internal event EventHandler Changed;

        internal ShapeCanvas(EditHistory history, IShapeRenderer renderer)
        {
            this.history = history;
            this.renderer = renderer;
            animation = new HighlightClock(Invalidate);
            Smoothing = FreehandSmoothing.Light;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(232, 239, 248);
            Dock = DockStyle.Fill;
        }

        private PointF Origin { get { return new PointF(ClientSize.Width / 2f, ClientSize.Height / 2f); } }
        private ProjectDocument Display { get { return preview ?? history.Current; } }
        internal bool HasSelection { get { return selected >= 0 && selected < Display.Shapes.Count; } }
        internal bool HasShapes { get { return history.Current.Shapes.Count > 0; } }
        internal bool CanDuplicate { get { return HasSelection && !DrawingShape && preview == null &&
            history.Current.Shapes.Count < ProjectDocument.MaxShapes; } }
        internal bool CanEditNodes { get { return HasSelection && Display.Shapes[selected].Kind == Shape.Path; } }
        internal bool Drawing { get { return drawing; } }
        internal bool FreehandActive { get; private set; }
        internal bool FreehandRejected { get; private set; }
        internal bool IsFreehandDrawing { get { return freehandStroke != null; } }
        internal bool DrawingShape { get { return Drawing || FreehandActive; } }
        internal bool CanStartFreehand { get { return history.Current.Shapes.Count < ProjectDocument.MaxShapes; } }
        internal bool HasMaterialChanges
        {
            get { return materialDraft != null && HasSelection && !DrawingShape &&
                !materialDraft.SameValues(history.Current.Shapes[selected].Material); }
        }
        internal FreehandSmoothing Smoothing { get; set; }
        internal Material SelectedMaterial
        {
            get { return HasSelection && !DrawingShape ? materialDraft ?? history.Current.Shapes[selected].Material : null; }
        }

        internal void PreviewMaterial(Action<Material> change)
        {
            Material current = SelectedMaterial;
            if (current == null)
                return;
            if (materialDraft == null)
                materialDraft = current.Copy();
            change(materialDraft);
            UpdateAnimation();
            Invalidate();
        }

        internal void ClearMaterialPreview()
        {
            materialDraft = null;
            UpdateAnimation();
            Invalidate();
        }

        internal void CommitMaterial()
        {
            if (materialDraft == null)
                return;
            if (HasMaterialChanges)
            {
                ProjectDocument document = history.Current.Copy();
                document.Shapes[selected].Material = materialDraft;
                history.Commit(document);
            }
            materialDraft = null;
            RefreshCanvas();
        }
        internal bool EditingNodes { get { return editingNodes; } }
        internal bool CanClosePath { get { return draft.Count >= 3; } }

        internal Shape CopySelectedShape()
        {
            return HasSelection && !DrawingShape ? history.Current.Shapes[selected].Copy() : null;
        }

        internal Shape StableLensSource
        {
            get
            {
                if (!HasSelection || DrawingShape || preview != null || HasMaterialChanges) return null;
                Shape shape = history.Current.Shapes[selected];
                return shape.Material.Type == Material.Lens ? shape : null;
            }
        }

        internal List<Shape> CopyAllShapes()
        {
            return history.Current.Shapes.ConvertAll(shape => shape.Copy());
        }

        // Freeze the displayed shape, including an uncommitted material preview, at the click.
        // Office can then validate the target before rendering, without changing editor history.
        internal Func<Bitmap> FreezeSelectedVisual()
        {
            Shape shape = Display.Shapes[selected].Copy();
            shape.Material = DisplayMaterial(selected).Copy();
            double seconds = animation.Seconds;
            return delegate
            {
                using (GraphicsPath outline = ShapeGeometry.Outline(shape))
                using (Matrix world = ShapeGeometry.ToCanvas(shape.Transform, PointF.Empty))
                using (var local = new Matrix())
                {
                    outline.Transform(world);
                    RectangleF bounds = outline.GetBounds();
                    const int padding = 2;
                    if (bounds.Width > 4096 - 2 * padding || bounds.Height > 4096 - 2 * padding)
                        throw new InvalidOperationException(UiText.T("The export limit is 4096 × 4096 pixels. Shrink the shape and try again."));
                    var size = new Size((int)Math.Ceiling(bounds.Width) + 2 * padding, (int)Math.Ceiling(bounds.Height) + 2 * padding);
                    local.Translate(padding - bounds.Left, padding - bounds.Top);
                    outline.Transform(local);
                    return VisualPng.Render(size, delegate(Graphics g)
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        renderer.Draw(g, outline, shape.Material, seconds);
                    });
                }
            };
        }

        internal int SelectedIndex { get { return selected; } }
        internal void SelectShape(int index)
        {
            selected = index;
            RefreshCanvas();
        }

        internal void AddLens()
        {
            var shape = new Shape { Kind = Shape.Path, Material = new Material { Type = Material.Lens, Color = "#388BE6" },
                Nodes = new List<PathNode>() };
            float radius = Math.Max(35,Math.Min(155,Math.Min(Width,Height)*.22f));
            for (int i=0; i<4; i++)
            {
                double angle = Math.PI*i/2;
                float x = radius*(float)Math.Cos(angle), y = radius*(float)Math.Sin(angle);
                const float k = .55228475f;
                shape.Nodes.Add(new PathNode { Anchor = new Vector(x,y), In = new Vector(y*k,-x*k), Out = new Vector(-y*k,x*k) });
            }
            Add(shape);
        }

        internal bool GuideHandles { get; set; }

        internal void AddPreset(string kind)
        {
            float offset = (history.Current.Shapes.Count % 7) * 16;
            var shape = new Shape { Kind = kind };
            shape.Transform.Position = new Vector(offset, offset);
            Add(shape);
        }

        internal void DuplicateSelectedShape()
        {
            if (!CanDuplicate)
                return;
            CommitMaterial();
            Shape duplicate = CopySelectedShape();
            Vector position = duplicate.Transform.Position;
            const float offset = 16;
            float limit = ProjectDocument.CoordinateLimit;
            // Step back into the valid coordinate range when the usual offset would go past it.
            position.X += position.X + offset <= limit ? offset : -offset;
            position.Y += position.Y + offset <= limit ? offset : -offset;
            duplicate.Transform.Position = position;
            Add(duplicate);
        }

        private void Add(Shape shape)
        {
            CancelInteraction();
            if (history.Current.Shapes.Count == ProjectDocument.MaxShapes)
                return;
            ProjectDocument document = history.Current.Copy();
            document.Shapes.Add(shape);
            history.Commit(document);
            selected = document.Shapes.Count - 1;
            RefreshCanvas();
        }

        internal void StartPath()
        {
            if (history.Current.Shapes.Count == ProjectDocument.MaxShapes)
                return;
            CancelInteraction();
            drawing = true;
            RefreshCanvas();
        }

        internal void ToggleFreehand()
        {
            bool enable = !FreehandActive && CanStartFreehand;
            CancelInteraction();
            FreehandActive = enable;
            RefreshCanvas();
        }

        internal void ClosePath()
        {
            if (!CanClosePath)
                return;
            Add(ShapeGeometry.CreatePath(draft));
            if (CanEditNodes)
                editingNodes = true;
            RefreshCanvas();
        }

        internal void ToggleNodes()
        {
            if (!CanEditNodes || DrawingShape)
                return;
            editingNodes = !editingNodes;
            activeNode = -1;
            RefreshCanvas();
        }

        internal void CancelInteraction()
        {
            preview = null;
            materialDraft = null;
            freehandStroke = null;
            Capture = false;
            draft.Clear();
            drawing = false;
            FreehandActive = false;
            FreehandRejected = false;
            editingNodes = false;
            activeNode = -1;
            RefreshCanvas();
        }

        internal void RefreshDocument(bool keepSelection = false)
        {
            if (!keepSelection)
                selected = -1;
            CancelInteraction();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (!HasShapes && !DrawingShape)
            {
                var area = ClientRectangle;
                TextRenderer.DrawText(graphics,Finish.L("选择「新透镜」开始创作","Choose New Lens to begin"),Font,area,Finish.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            double seconds = animation.Seconds;
            for (int i = 0; i < Display.Shapes.Count; i++)
            {
                Shape shape = Display.Shapes[i];
                using (GraphicsPath outline = ShapeGeometry.Outline(shape))
                using (Matrix world = ShapeGeometry.ToCanvas(shape.Transform, Origin))
                {
                    outline.Transform(world);
                    renderer.Draw(graphics, outline, DisplayMaterial(i), seconds);
                }
            }
            if (HasSelection && !DrawingShape)
                DrawSelection(graphics, Display.Shapes[selected]);
            if (drawing)
                DrawDraft(graphics);
            if (freehandStroke != null)
                DrawFreehand(graphics);
        }

        private Material DisplayMaterial(int index)
        {
            return index == selected && materialDraft != null ? materialDraft : Display.Shapes[index].Material;
        }

        internal void UpdateAnimation()
        {
            if (animation == null)
                return;
            Form form = FindForm();
            bool shouldRun = false;
            if (Visible && IsHandleCreated && (form == null || form.WindowState != FormWindowState.Minimized))
            {
                for (int i = 0; i < Display.Shapes.Count; i++)
                    if (DisplayMaterial(i).HasAnimatedHighlight)
                    {
                        shouldRun = true;
                        break;
                    }
            }
            animation.SetRunning(shouldRun);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateAnimation();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (animation != null)
                animation.SetRunning(false);
            base.OnHandleDestroyed(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateAnimation();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animation != null)
            {
                animation.Dispose();
                animation = null;
            }
            base.Dispose(disposing);
        }

        private void DrawSelection(Graphics graphics, Shape shape)
        {
            using (Matrix world = ShapeGeometry.ToCanvas(shape.Transform, Origin))
            using (var pen = new Pen(GuideHandles ? Finish.Blue : Color.FromArgb(39, 74, 128), GuideHandles ? 3 : 1))
            {
                if (editingNodes)
                {
                    for (int i = 0; i < shape.Nodes.Count; i++)
                        DrawHandle(graphics, pen, ShapeGeometry.Apply(world, ShapeGeometry.Point(shape.Nodes[i].Anchor)));
                    if (activeNode >= 0)
                    {
                        PathNode node = shape.Nodes[activeNode];
                        PointF a = ShapeGeometry.Apply(world, ShapeGeometry.Point(node.Anchor));
                        PointF incoming = ControlHandle(world, node, true);
                        PointF outgoing = ControlHandle(world, node, false);
                        graphics.DrawLines(pen, new[] { incoming, a, outgoing });
                        DrawHandle(graphics, pen, incoming);
                        DrawHandle(graphics, pen, outgoing);
                    }
                    return;
                }

                PointF[] box = BoundsCorners(shape);
                world.TransformPoints(box);
                graphics.DrawPolygon(pen, box);
                PointF top = Midpoint(box[0], box[1]);
                PointF rotate = RotationHandle(box);
                graphics.DrawLine(pen, top, rotate);
                DrawHandle(graphics, pen, box[2]);
                DrawHandle(graphics, pen, rotate);
            }
        }

        private void DrawDraft(Graphics graphics)
        {
            PointF[] points = draft.ConvertAll(point => new PointF(point.X + Origin.X, point.Y + Origin.Y)).ToArray();
            using (var pen = new Pen(Color.SteelBlue))
            {
                if (points.Length > 1)
                    graphics.DrawLines(pen, points);
                foreach (PointF point in points)
                    DrawHandle(graphics, pen, point);
            }
        }

        private void DrawFreehand(Graphics graphics)
        {
            PointF[] points = freehandStroke.PreviewPoints();
            if (points.Length < 2)
                return;
            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(Origin.X, Origin.Y);
            using (var pen = new Pen(Color.SteelBlue, 2) { LineJoin = LineJoin.Round })
                graphics.DrawLines(pen, points);
            graphics.Restore(state);
        }

        private PointF FreehandPoint(Point location)
        {
            int x = Math.Max(0, Math.Min(ClientSize.Width - 1, location.X));
            int y = Math.Max(0, Math.Min(ClientSize.Height - 1, location.Y));
            return new PointF(x - Origin.X, y - Origin.Y);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;
            CommitMaterial();
            if (FreehandActive)
            {
                Focus();
                freehandStroke = new FreehandStroke();
                freehandStroke.Add(FreehandPoint(e.Location));
                FreehandRejected = false;
                Capture = true;
                RefreshCanvas();
                return;
            }
            if (drawing)
            {
                var point = new PointF(ClampCoordinate(e.X - Origin.X), ClampCoordinate(e.Y - Origin.Y));
                if (draft.Count < Shape.MaxNodes && !draft.Contains(point))
                    draft.Add(point);
                RefreshCanvas();
                return;
            }
            if (HasSelection && TryHandle(e.Location))
                return;

            int hit = HitShape(e.Location);
            if (hit != selected)
            {
                editingNodes = false;
                activeNode = -1;
            }
            selected = hit;
            if (HasSelection && !editingNodes)
                Begin(ActionKind.Move, e.Location);
            RefreshCanvas();
        }

        private bool TryHandle(PointF point)
        {
            Shape shape = Display.Shapes[selected];
            using (Matrix world = ShapeGeometry.ToCanvas(shape.Transform, Origin))
            {
                if (editingNodes)
                {
                    for (int i = shape.Nodes.Count - 1; i >= 0; i--)
                    {
                        if (!Near(point, ShapeGeometry.Apply(world, ShapeGeometry.Point(shape.Nodes[i].Anchor))))
                            continue;
                        activeNode = i;
                        Begin(ActionKind.Anchor, point);
                        RefreshCanvas();
                        return true;
                    }
                    if (activeNode < 0)
                        return false;
                    PathNode node = shape.Nodes[activeNode];
                    if (Near(point, ControlHandle(world, node, true)))
                        Begin(ActionKind.Incoming, point);
                    else if (Near(point, ControlHandle(world, node, false)))
                        Begin(ActionKind.Outgoing, point);
                    else
                        return false;
                    return true;
                }

                PointF[] box = BoundsCorners(shape);
                world.TransformPoints(box);
                if (Near(point, RotationHandle(box)))
                    Begin(ActionKind.Rotate, point);
                else if (Near(point, box[2]))
                    Begin(ActionKind.Scale, point);
                else
                    return false;
                return true;
            }
        }

        private int HitShape(Point point)
        {
            using (var edge = new Pen(Color.Black, 5))
            {
                for (int i = Display.Shapes.Count - 1; i >= 0; i--)
                {
                    Shape shape = Display.Shapes[i];
                    using (var outline = ShapeGeometry.Outline(shape))
                    using (var world = ShapeGeometry.ToCanvas(shape.Transform, Origin))
                    {
                        outline.Transform(world);
                        if (outline.IsVisible(point) || outline.IsOutlineVisible(point, edge))
                            return i;
                    }
                }
            }
            return -1;
        }

        private void Begin(ActionKind kind, PointF point)
        {
            action = kind;
            start = point;
            moved = false;
            preview = history.Current.Copy();
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (freehandStroke != null)
            {
                if (freehandStroke.Add(FreehandPoint(e.Location)))
                    Invalidate();
                return;
            }
            if (preview != null && (moved || e.X != start.X || e.Y != start.Y))
                UpdateDrag(e.Location);
        }

        private void UpdateDrag(PointF point)
        {
            moved = true;
            Shape initial = history.Current.Shapes[selected];
            Shape shape = preview.Shapes[selected];
            Transform before = initial.Transform;
            Transform transform = shape.Transform;
            var center = new PointF(Origin.X + before.Position.X, Origin.Y + before.Position.Y);
            switch (action)
            {
                case ActionKind.Move:
                    transform.Position = Offset(before.Position, point.X - start.X, point.Y - start.Y);
                    break;
                case ActionKind.Rotate:
                    transform.RotationDegrees = (before.RotationDegrees + Angle(center, point) - Angle(center, start)) % 360;
                    break;
                case ActionKind.Scale:
                case ActionKind.Anchor:
                case ActionKind.Incoming:
                case ActionKind.Outgoing:
                    using (Matrix world = ShapeGeometry.ToCanvas(before, Origin))
                    {
                        world.Invert();
                        PointF from = ShapeGeometry.Apply(world, start);
                        PointF to = ShapeGeometry.Apply(world, point);
                        if (action == ActionKind.Scale)
                        {
                            // Radial drag keeps the aspect ratio and avoids axis flips.
                            float radius = from.X * from.X + from.Y * from.Y;
                            if (radius > 0.001f)
                            {
                                float factor = (to.X * from.X + to.Y * from.Y) / radius;
                                factor = Math.Max(ProjectDocument.MinScale / Math.Min(before.Scale.X, before.Scale.Y),
                                    Math.Min(ProjectDocument.MaxScale / Math.Max(before.Scale.X, before.Scale.Y), factor));
                                transform.Scale = new Vector(ClampScale(before.Scale.X * factor), ClampScale(before.Scale.Y * factor));
                            }
                            break;
                        }
                        PathNode old = initial.Nodes[activeNode];
                        PathNode node = shape.Nodes[activeNode];
                        if (action == ActionKind.Anchor)
                            node.Anchor = Offset(old.Anchor, to.X - from.X, to.Y - from.Y);
                        else
                        {
                            Vector control = Offset(new Vector(), to.X - old.Anchor.X, to.Y - old.Anchor.Y);
                            if (action == ActionKind.Incoming) node.In = control;
                            else node.Out = control;
                        }
                    }
                    break;
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (freehandStroke != null && e.Button == MouseButtons.Left)
            {
                FreehandStroke stroke = freehandStroke;
                freehandStroke = null;
                Capture = false;
                stroke.Add(FreehandPoint(e.Location));
                Shape shape = stroke.CreateShape(Smoothing);
                if (shape != null)
                    Add(shape);
                else
                {
                    FreehandRejected = true;
                    RefreshCanvas();
                }
                return;
            }
            if (preview == null || e.Button != MouseButtons.Left)
                return;
            if (moved || e.X != start.X || e.Y != start.Y)
            {
                UpdateDrag(e.Location);
                if (e.X != start.X || e.Y != start.Y)
                    history.Commit(preview);
            }
            preview = null;
            Capture = false;
            RefreshCanvas();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && freehandStroke != null)
            {
                freehandStroke = null;
                RefreshCanvas();
            }
            if (!Capture && preview != null)
            {
                preview = null;
                RefreshCanvas();
            }
        }

        private void RefreshCanvas()
        {
            UpdateAnimation();
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        private static PointF[] BoundsCorners(Shape shape)
        {
            RectangleF box;
            using (GraphicsPath outline = ShapeGeometry.Outline(shape))
                box = outline.GetBounds();
            // Keep handles reachable for thin or collapsed custom paths.
            if (box.Width < 24) box.Inflate((24 - box.Width) / 2, 0);
            if (box.Height < 24) box.Inflate(0, (24 - box.Height) / 2);
            return new[] { new PointF(box.Left, box.Top), new PointF(box.Right, box.Top),
                new PointF(box.Right, box.Bottom), new PointF(box.Left, box.Bottom) };
        }

        private static PointF RotationHandle(PointF[] box)
        {
            PointF top = Midpoint(box[0], box[1]);
            float dx = box[1].X - box[0].X;
            float dy = box[1].Y - box[0].Y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            return new PointF(top.X + dy * 26 / length, top.Y - dx * 26 / length);
        }

        private static PointF ControlHandle(Matrix world, PathNode node, bool incoming)
        {
            PointF anchor = ShapeGeometry.Apply(world, ShapeGeometry.Point(node.Anchor));
            PointF end = ShapeGeometry.Apply(world, ShapeGeometry.Sum(node.Anchor, incoming ? node.In : node.Out));
            if (Near(anchor, end))
                return new PointF(anchor.X + (incoming ? -18 : 18), anchor.Y);
            return end;
        }

        private static PointF Midpoint(PointF a, PointF b) { return new PointF((a.X + b.X) / 2, (a.Y + b.Y) / 2); }
        private static bool Near(PointF a, PointF b) { return Math.Abs(a.X - b.X) <= 7 && Math.Abs(a.Y - b.Y) <= 7; }
        private static float Angle(PointF pivot, PointF point)
        {
            return (float)(Math.Atan2(point.Y - pivot.Y, point.X - pivot.X) * 180 / Math.PI);
        }

        private static Vector Offset(Vector value, float x, float y)
        {
            return new Vector(ClampCoordinate(value.X + x), ClampCoordinate(value.Y + y));
        }

        private static float ClampCoordinate(float value)
        {
            return Math.Max(-ProjectDocument.CoordinateLimit, Math.Min(ProjectDocument.CoordinateLimit, value));
        }

        private static float ClampScale(float value)
        {
            return Math.Max(ProjectDocument.MinScale, Math.Min(ProjectDocument.MaxScale, value));
        }

        private void DrawHandle(Graphics graphics, Pen pen, PointF point)
        {
            if (GuideHandles)
            {
                using (var glow = new SolidBrush(Color.FromArgb(80,49,139,255)))
                    graphics.FillEllipse(glow,point.X-14,point.Y-14,28,28);
            }
            graphics.FillRectangle(Brushes.White, point.X - 4, point.Y - 4, 8, 8);
            graphics.DrawRectangle(pen, point.X - 4, point.Y - 4, 8, 8);
        }
    }
}
