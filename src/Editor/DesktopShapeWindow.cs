using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal sealed class DesktopShapeWindow : Form
    {
        private const int PaddingPixels = 2;
        private const int MaxSurface = 4096;
        private const int LensFrameSide = 1024;
        private const int LensDragSide = 480;
        private const int LensDragInterval = 38;
        private const int LensSettleInterval = 1;
        private const int LensIdleInterval = 250;
        private const int LensQuietInterval = 500;
        private readonly IReadOnlyList<Shape> shapes;
        private readonly IShapeRenderer renderer;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private ToolTip sendFeedback;
        private readonly ToolStripMenuItem topmost;
        private readonly bool hasHighlights;
        private readonly bool allowsVisualExport;
        private readonly ElasticSpring elastic;
        private readonly ToolStripMenuItem elasticToggle;
        private HighlightClock animation;
        private List<GraphicsPath> surfaceOutlines;
        private Timer lensRefresh;
        private bool lensRefreshPending;
        private bool lensCanAutoRefresh;
        private bool lensFrameDirty;
        private bool lensMovedDuringDrag;
        private bool lensDragScheduled;
        private double lastLensDragCapture = double.NegativeInfinity;
        private int lensUnchangedSamples;
        private Bitmap lensTexture;
        private LensEdgeField lensEdge;
        private LensEdgeField lensSampleEdge;
        private Rectangle lensSampleBounds;
        private Rectangle lensSourceRegion;
        private Size lensSourceSize;
        private int lensSampleSide;
        private int[] lensSourcePixels;
        private int elasticMargin;
        private bool elasticFrame;
        private float zoom = 1;
        private float minZoom = 0.1f;
        private float maxZoom;
        private Point? dragOffset;

        internal DesktopShapeWindow(Shape snapshot, IShapeRenderer renderer, string title)
            : this(new[] { snapshot }, renderer, title, false)
        {
        }

        internal DesktopShapeWindow(IReadOnlyList<Shape> snapshots, IShapeRenderer renderer, string title,
            bool isGroup = true, string menuLabel = null)
        {
            shapes = snapshots;
            this.renderer = renderer;
            allowsVisualExport = !isGroup && snapshots.Count == 1;
            SamplesDesktop = allowsVisualExport && snapshots[0].Material.Type == Material.Lens &&
                snapshots[0].Material.Opacity > 0;
            hasHighlights = snapshots.Any(shape => shape.Material.HasAnimatedHighlight);
            if (!isGroup && snapshots.Count == 1 && snapshots[0].Material.Opacity > 0 &&
                (snapshots[0].Kind == Shape.Blob || snapshots[0].Kind == Shape.Path))
                elastic = new ElasticSpring();
            if (hasHighlights || elastic != null)
                animation = new HighlightClock(() => DrawAnimationFrame());
            Text = title;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;

            topmost = new ToolStripMenuItem(UiText.T(isGroup ? "Group topmost" : "Topmost")) { Checked = true };
            topmost.Click += delegate
            {
                RunWindowAction(delegate
                {
                    bool enabled = !Native.HasStyle(Handle, Native.Topmost);
                    Native.SetTopmost(Handle, enabled);
                    topmost.Checked = enabled;
                    QueueLensRefresh();
                });
            };
            CloseMenuLabel = UiText.T(isGroup ? "Close group" : "Close");
            menu.Items.Add(topmost);
            menu.Items.Add(CloseMenuLabel, null, delegate { Close(); });
            if (menuLabel != null)
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(new ToolStripMenuItem(menuLabel) { Enabled = false });
            }
            if (elastic != null)
            {
                menu.Items.Add(new ToolStripSeparator());
                elasticToggle = new ToolStripMenuItem(UiText.T("Elastic Enabled")) { Name = "Elastic Enabled" };
                elasticToggle.Click += delegate { RunWindowAction(ToggleElastic); };
                menu.Items.Add(elasticToggle);
                AddElasticSetting("Elastic Strength", value => elastic.Strength = value);
                AddElasticSetting("Damping", value => elastic.Damping = value);
            }
            if (SamplesDesktop)
            {
                lensRefresh = new Timer();
                lensRefresh.Tick += delegate { OnLensRefreshTick(); };
                menu.Closed += delegate { ResumeLensRefresh(); };
                menu.Items.Add(new ToolStripSeparator());
                var refresh = new ToolStripMenuItem(UiText.T("Refresh Lens Background")) { Name = "Refresh Lens Background" };
                refresh.Click += delegate { QueueLensRefresh(); };
                menu.Items.Add(refresh);
            }
            if (allowsVisualExport)
            {
                menu.Items.Add(new ToolStripSeparator());
                var send = new ToolStripMenuItem(UiText.T(PowerPointSendCommand.Name)) { Name = PowerPointSendCommand.Name };
                send.Click += delegate
                {
                    menu.Close(ToolStripDropDownCloseReason.ItemClicked);
                    if (sendFeedback != null) sendFeedback.Hide(this);
                    string result = PowerPointSendCommand.Run(this, CreateVisualSnapshot);
                    if (result == null || !CanRender) return;
                    if (sendFeedback == null) sendFeedback = new ToolTip { ShowAlways = true };
                    sendFeedback.Show(result, this, new Point(Width / 2, Height), 3000);
                };
                menu.Items.Add(send);
                var export = new ToolStripMenuItem(UiText.T("Export Visual PNG...")) { Name = "Export Visual PNG..." };
                export.Click += delegate { ExportVisualPng(); };
                menu.Items.Add(export);
                var copy = new ToolStripMenuItem(UiText.T("Copy Visual to Clipboard")) { Name = "Copy Visual to Clipboard" };
                copy.Click += delegate
                {
                    WithVisualSnapshot("Copy Visual to Clipboard",
                        "Could not copy the visual. Check whether the clipboard is busy and try again.",
                        image => VisualClipboard.Copy(Handle, image));
                };
                menu.Items.Add(copy);
            }
            ContextMenuStrip = menu;
        }

        internal event Action VisualSaved;
        internal string CloseMenuLabel { get; private set; }
        internal bool SamplesDesktop { get; private set; }

        private static double Now { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }
        private bool CanRender { get { return !Disposing && !IsDisposed && Visible && IsHandleCreated; } }

        private void AddElasticSetting(string label, Action<double> change)
        {
            var setting = new ToolStripMenuItem(UiText.T(label)) { Name = label };
            foreach (int percent in new[] { 25, 50, 75, 100 })
            {
                double value = percent / 100.0;
                var option = new ToolStripMenuItem(percent + "%") { Checked = percent == 50 };
                option.Click += delegate
                {
                    foreach (ToolStripMenuItem item in setting.DropDownItems)
                        item.Checked = item == option;
                    elastic.Advance(Now);
                    change(value);
                };
                setting.DropDownItems.Add(option);
            }
            menu.Items.Add(setting);
        }

        private void ToggleElastic()
        {
            EndDrag();
            Point center = new Point(Left + Width / 2, Top + Height / 2);
            DrawSurface(zoom, center, false, !elasticToggle.Checked);
            elasticToggle.Checked = !elasticToggle.Checked;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams options = base.CreateParams;
                options.ExStyle |= Native.Layered | Native.ToolWindow;
                return options;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        internal void ShowOnDesktop(Point center)
        {
            DrawSurface(1, center, true);
            Native.SetTopmost(Handle, true);
            Show();
        }

        internal void MoveToWorkArea(Rectangle workArea)
        {
            if (!CanRender)
                return;
            EndDrag();
            int padding = PaddingPixels * 2;
            if (workArea.Width <= padding + 1 || workArea.Height <= padding + 1)
                return;
            var center = new Point(workArea.Left + workArea.Width / 2, workArea.Top + workArea.Height / 2);
            RunWindowAction(delegate
            {
                if (workArea.Width >= Width && workArea.Height >= Height)
                {
                    Location = new Point(center.X - Width / 2, center.Y - Height / 2);
                    if (elastic != null && (elastic.Active || elasticFrame))
                    {
                        elastic.Reset();
                        DrawAnimationFrame();
                    }
                }
                else
                {
                    // Reserve the fixed alpha padding and a pixel for rounding.
                    float fit = Math.Min((workArea.Width - padding - 1) / (float)Math.Max(1, Width - padding),
                        (workArea.Height - padding - 1) / (float)Math.Max(1, Height - padding));
                    DrawSurface(zoom * fit, center, false, surfaceLimit: workArea.Size);
                    minZoom = Math.Min(minZoom, zoom);
                }
                Native.RaiseWithoutActivation(Handle);
                QueueLensRefresh();
            });
        }

        private void DrawSurface(float scale, Point center, bool opening, bool? elasticEnabled = null, Size? surfaceLimit = null)
        {
            if (shapes.Count == 0)
                throw new InvalidOperationException(UiText.T("The canvas is empty. Add a shape first."));

            var outlines = new List<GraphicsPath>(shapes.Count);
            try
            {
                RectangleF bounds = RectangleF.Empty;
                foreach (Shape shape in shapes)
                {
                    GraphicsPath outline = ShapeGeometry.Outline(shape);
                    outlines.Add(outline);
                    using (Matrix world = ShapeGeometry.ToCanvas(shape.Transform, PointF.Empty))
                        outline.Transform(world);
                    RectangleF shapeBounds = outline.GetBounds();
                    bounds = outlines.Count == 1 ? shapeBounds : RectangleF.Union(bounds, shapeBounds);
                }

                float extent = Math.Max(bounds.Width, bounds.Height);
                if (opening)
                    maxZoom = Math.Max(1, Math.Min(12, (MaxSurface - PaddingPixels * 2 - 1) / extent));

                var size = new Size(
                    (int)Math.Ceiling(bounds.Width * scale) + PaddingPixels * 2,
                    (int)Math.Ceiling(bounds.Height * scale) + PaddingPixels * 2);
                if (size.Width > MaxSurface || size.Height > MaxSurface)
                    throw new InvalidOperationException(UiText.Format(
                        "The projection requires {0} × {1} pixels. The limit is 4096 per side. Shrink the shapes or move them closer together.",
                        size.Width, size.Height));

                int margin = 0;
                if (elastic != null && (elasticEnabled ?? elasticToggle.Checked))
                {
                    int longestSide = Math.Max(size.Width, size.Height);
                    margin = Math.Min((MaxSurface - longestSide) / 2,
                        Math.Min(36, (int)Math.Ceiling(longestSide * 0.13)));
                    if (surfaceLimit.HasValue)
                        margin = Math.Max(0, Math.Min(margin,
                            Math.Min(surfaceLimit.Value.Width - size.Width, surfaceLimit.Value.Height - size.Height) / 2));
                    size += new Size(margin * 2, margin * 2);
                }
                Point position = new Point(center.X - size.Width / 2, center.Y - size.Height / 2);
                using (var surface = new Matrix())
                {
                    surface.Translate(PaddingPixels + margin - bounds.Left * scale, PaddingPixels + margin - bounds.Top * scale);
                    surface.Scale(scale, scale);
                    foreach (GraphicsPath outline in outlines)
                        outline.Transform(surface);
                }
                var nextLensEdge = SamplesDesktop ? new LensEdgeField(outlines[0], size, shapes[0].Material) : null;
                if (opening)
                {
                    Bounds = new Rectangle(position, size);
                    if (SamplesDesktop)
                        SampleLens(Bounds, outlines[0], LensFrameSide, true, nextLensEdge);
                }
                DrawFrame(outlines, size, position);
                // UpdateLayeredWindow can change the HWND bounds without refreshing WinForms' cache.
                UpdateBounds();
                zoom = scale;
                elasticMargin = margin;
                lensEdge = nextLensEdge;
                if (elastic != null)
                    elastic.Reset();
                if (animation != null || allowsVisualExport)
                {
                    DisposeOutlines(surfaceOutlines);
                    surfaceOutlines = outlines;
                    outlines = null;
                }
                if (!opening)
                    QueueLensRefresh();
                UpdateClock();
            }
            finally
            {
                DisposeOutlines(outlines);
            }
        }

        private void DrawFrame(List<GraphicsPath> outlines, Size size, Point? position, GraphicsPath deformed = null)
        {
            double seconds = animation == null ? 0 : animation.Seconds;
            Native.DrawLayered(Handle, size, position,
                graphics => PaintFrame(graphics, outlines, size, deformed, lensTexture, seconds));
            elasticFrame = deformed != null;
            lensFrameDirty = false;
        }

        private void PaintFrame(Graphics graphics, List<GraphicsPath> outlines, Size size, GraphicsPath deformed,
            Bitmap texture, double seconds)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.CompositingMode = CompositingMode.SourceOver;
            if (texture != null)
                LensRenderer.Draw(graphics, deformed ?? outlines[0], texture, size);
            else
                for (int i = 0; i < outlines.Count; i++)
                    renderer.Draw(graphics, deformed ?? outlines[i], shapes[i].Material, seconds);
        }

        private GraphicsPath CreateDeformedOutline()
        {
            if (elastic == null || !elastic.Active)
                return null;
            GraphicsPath original = surfaceOutlines[0];
            using (Matrix transform = elastic.CreateTransform(original.GetBounds(), elasticMargin))
            {
                if (transform == null)
                    return null;
                var deformed = (GraphicsPath)original.Clone();
                try
                {
                    deformed.Transform(transform);
                    return deformed;
                }
                catch
                {
                    deformed.Dispose();
                    throw;
                }
            }
        }

        private void DrawAnimationFrame(bool forceDraw = false)
        {
            if (animation == null || surfaceOutlines == null || !CanRender)
                return;
            try
            {
                if (elastic != null)
                    elastic.Advance(Now);
                if (forceDraw || hasHighlights || (elastic != null && elastic.Active) || elasticFrame)
                {
                    // Keep the cached outline untouched and leave HWND positioning to the drag handler.
                    using (var deformed = CreateDeformedOutline())
                    {
                        if (forceDraw || hasHighlights || deformed != null || elasticFrame)
                            DrawFrame(surfaceOutlines, Size, null, deformed);
                    }
                }
                UpdateClock();
            }
            catch (ExternalException error)
            {
                if (forceDraw)
                    throw;
                animation.SetRunning(false);
                if (elastic != null)
                    elastic.Reset();
                Trace.TraceWarning("Desktop animation paused after a rendering failure: {0}", error.Message);
            }
        }

        internal Bitmap CreateVisualSnapshot()
        {
            if (!allowsVisualExport || !CanRender || surfaceOutlines == null)
                throw new InvalidOperationException(UiText.T("Send one shape to the desktop first."));
            Rectangle area = Bounds;
            if (area.Width > MaxSurface || area.Height > MaxSurface)
                throw new InvalidOperationException(UiText.T("The export limit is 4096 × 4096 pixels. Shrink the shape and try again."));

            double seconds = animation == null ? 0 : animation.Seconds;
            using (GraphicsPath deformed = CreateDeformedOutline())
            using (Bitmap texture = SamplesDesktop ? CaptureVisualLensTexture(area) : null)
                return VisualPng.Render(area.Size,
                    graphics => PaintFrame(graphics, surfaceOutlines, area.Size, deformed, texture, seconds));
        }

        private Bitmap CaptureVisualLensTexture(Rectangle area)
        {
            Rectangle region;
            bool automatic;
            using (Bitmap source = DesktopLensCapture.Capture(area, LensFrameSide, true, out region, out automatic,
                requireCompleteCoverage: true))
            {
                if (source == null)
                    throw new InvalidOperationException(UiText.T(
                        "Could not capture the Lens background at this position. Move the whole Lens onto the screen, refresh the background, and try again."));
                return LensRenderer.Warp(LensRenderer.ReadPixels(source), source.Size, region, area.Size, surfaceOutlines[0],
                    shapes[0].Material, LensFrameSide, lensEdge);
            }
        }

        private void ExportVisualPng()
        {
            WithVisualSnapshot("Export Visual PNG",
                "Could not export PNG. Check whether the file is in use, choose a writable folder, or shrink the shape and try again.",
                delegate(Bitmap image)
            {
                using (var dialog = new SaveFileDialog
                {
                    Title = UiText.T("Export Visual PNG"),
                    Filter = UiText.T("PNG image (*.png)|*.png"),
                    DefaultExt = "png",
                    AddExtension = true,
                    OverwritePrompt = false,
                    RestoreDirectory = true,
                    FileName = "Lumen-" + shapes[0].Kind + ".png"
                })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK || !CanRender)
                        return;
                    string filename = dialog.FileName;
                    if (!String.Equals(Path.GetExtension(filename), ".png", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(UiText.T("Choose a filename ending in .png."));
                    bool replace = File.Exists(filename);
                    if (replace && MessageBox.Show(this, UiText.T("This PNG already exists. Replace it?"), dialog.Title,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        return;
                    VisualPng.Save(filename, image, replace);
                    if (VisualSaved != null) VisualSaved();
                }
            });
        }

        private void WithVisualSnapshot(string title, string failure, Action<Bitmap> useSnapshot)
        {
            // Capture after the menu disappears and before a dialog can cover the background.
            menu.Close(ToolStripDropDownCloseReason.ItemClicked);
            try
            {
                using (Bitmap image = CreateVisualSnapshot())
                    useSnapshot(image);
            }
            catch (InvalidOperationException error)
            {
                MessageBox.Show(this, error.Message, UiText.T(title), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException || error is ExternalException ||
                    error is OutOfMemoryException || error is System.Security.SecurityException))
                    throw;
                Trace.TraceWarning("Visual export failed: {0}", error.Message);
                MessageBox.Show(this, UiText.T(failure), UiText.T(title), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void QueueLensRefresh()
        {
            if (lensRefresh == null || !CanRender)
                return;
            lensRefreshPending = true;
            StartLensTimer(LensSettleInterval);
        }

        private void StartLensTimer(int interval)
        {
            lensDragScheduled = false;
            lensRefresh.Stop();
            lensRefresh.Interval = interval;
            lensRefresh.Start();
        }

        private void QueueDragLensRefresh()
        {
            if (lensDragScheduled)
                return;
            if (!lensCanAutoRefresh && lensTexture == null)
                return;
            double remaining = LensDragInterval - (Now - lastLensDragCapture) * 1000;
            StartLensTimer((int)Math.Max(1, Math.Ceiling(remaining)));
            lensDragScheduled = true;
        }

        private void ResumeLensRefresh()
        {
            if (lensRefresh == null || !CanRender || dragOffset.HasValue)
                return;
            if (lensRefreshPending)
                StartLensTimer(LensSettleInterval);
            else if (lensCanAutoRefresh || lensFrameDirty)
                StartLensTimer(lensUnchangedSamples >= 3 ? LensQuietInterval : LensIdleInterval);
        }

        private void OnLensRefreshTick()
        {
            if (lensRefresh == null)
                return;
            lensRefresh.Stop();
            lensDragScheduled = false;
            if (!CanRender || menu.Visible || surfaceOutlines == null)
                return;

            bool dragging = dragOffset.HasValue;
            bool force = lensRefreshPending && !dragging;
            bool stale = lensSampleBounds != Bounds;
            if (!force && !lensFrameDirty && (dragging ? !stale : !lensCanAutoRefresh))
                return;
            if (force)
                lensRefreshPending = false;

            try
            {
                bool changed = false;
                if (force || lensCanAutoRefresh)
                {
                    if (dragging)
                        lastLensDragCapture = Now;
                    changed = SampleLens(Bounds, surfaceOutlines[0], dragging ? LensDragSide : LensFrameSide, force, lensEdge);
                }
                else if (dragging)
                    ClearStaleLensTexture(Bounds);
                lensUnchangedSamples = changed ? 0 : Math.Min(3, lensUnchangedSamples + 1);
                if (lensFrameDirty)
                {
                    if (elastic != null && (elastic.Active || elasticFrame))
                        DrawAnimationFrame(forceDraw: true);
                    else
                        DrawFrame(surfaceOutlines, Size, null);
                }
            }
            catch (ExternalException error)
            {
                // Keep the last composited frame and retry at the quiet interval without a modal dialog.
                lensUnchangedSamples = 3;
                Trace.TraceWarning("Lens refresh failed: {0}", error.Message);
            }
            finally
            {
                // Mouse motion starts the next drag tick. Idle probes back off after unchanged frames.
                ResumeLensRefresh();
            }
        }

        private void ClearStaleLensTexture(Rectangle bounds)
        {
            if (lensTexture == null || lensSampleBounds == bounds)
                return;
            lensTexture.Dispose();
            lensTexture = null;
            lensSampleEdge = null;
            lensSourcePixels = null;
            lensFrameDirty = true;
        }

        private bool SampleLens(Rectangle bounds, GraphicsPath outline, int maxSide, bool force, LensEdgeField edge)
        {
            Rectangle sourceRegion;
            bool canAutoRefresh;
            using (Bitmap source = DesktopLensCapture.Capture(bounds, maxSide, force, out sourceRegion, out canAutoRefresh))
            {
                lensCanAutoRefresh = canAutoRefresh;
                if (source == null)
                {
                    // Keep the last frame only while it matches this screen position.
                    ClearStaleLensTexture(bounds);
                    return false;
                }

                Size sourceSize = source.Size;
                int side = Math.Min(maxSide, Math.Max(bounds.Width, bounds.Height));
                if (bounds == lensSampleBounds && sourceRegion == lensSourceRegion && sourceSize == lensSourceSize &&
                    lensSampleSide == side && lensSampleEdge == edge && LensRenderer.MatchesPixels(source, lensSourcePixels))
                    return false;

                int[] pixels = LensRenderer.ReadPixels(source);
                Bitmap next = LensRenderer.Warp(pixels, sourceSize, sourceRegion, bounds.Size, outline,
                    shapes[0].Material, maxSide, edge);
                if (lensTexture != null)
                    lensTexture.Dispose();
                lensTexture = next;
                lensSampleBounds = bounds;
                lensSampleEdge = edge;
                lensSampleSide = side;
                lensSourceRegion = sourceRegion;
                lensSourceSize = sourceSize;
                lensSourcePixels = pixels;
                lensFrameDirty = true;
                return true;
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible)
            {
                EndDrag();
                if (lensRefresh != null)
                    lensRefresh.Stop();
                lensDragScheduled = false;
                lensRefreshPending = false;
                lensSampleBounds = Rectangle.Empty;
                if (elastic != null)
                    elastic.Reset();
            }
            else
            {
                if (elasticFrame && IsHandleCreated)
                    DrawAnimationFrame();
                if (lensSampleBounds != Bounds)
                    QueueLensRefresh();
                else
                    ResumeLensRefresh();
            }
            UpdateClock();
        }

        private void UpdateClock()
        {
            if (animation != null)
                animation.SetRunning(CanRender && surfaceOutlines != null &&
                    (hasHighlights || elasticFrame || (elastic != null && elastic.Active)));
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (animation != null)
                animation.SetRunning(false);
            if (lensRefresh != null)
                lensRefresh.Stop();
            lensDragScheduled = false;
            base.OnHandleDestroyed(e);
        }

        private static void DisposeOutlines(List<GraphicsPath> outlines)
        {
            if (outlines != null)
                foreach (GraphicsPath outline in outlines)
                    outline.Dispose();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Capture = true;
                if (Capture)
                {
                    dragOffset = e.Location;
                    if (lensRefresh != null)
                    {
                        lensRefresh.Stop();
                        lensDragScheduled = false;
                        lastLensDragCapture = double.NegativeInfinity;
                    }
                    if (elasticMargin > 0)
                        elastic.BeginDrag(Now);
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragOffset.HasValue)
            {
                if (!Capture)
                {
                    EndDrag();
                    return;
                }
                Point screen = PointToScreen(e.Location);
                Point destination = new Point(screen.X - dragOffset.Value.X, screen.Y - dragOffset.Value.Y);
                if (destination == Location)
                    return;
                if (elasticMargin > 0)
                {
                    elastic.Move(Now, destination.X - Left, destination.Y - Top);
                    UpdateClock();
                }
                Location = destination;
                if (lensRefresh != null)
                {
                    lensMovedDuringDrag = true;
                    QueueDragLensRefresh();
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
                EndDrag();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture)
                EndDrag();
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            EndDrag();
            base.OnDeactivate(e);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == Keys.Escape && dragOffset.HasValue)
            {
                EndDrag();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        protected override void WndProc(ref Message message)
        {
            // Use the button state attached to WM_MOUSEMOVE. WinForms can report the later global state.
            bool moveWithoutLeft = message.Msg == 0x0200 && (message.WParam.ToInt64() & 0x0001) == 0;
            if (message.Msg == 0x001F || moveWithoutLeft) // WM_CANCELMODE or no MK_LBUTTON.
                EndDrag();
            base.WndProc(ref message);
            if (message.Msg == 0x007E && lensRefresh != null) // WM_DISPLAYCHANGE
            {
                lensSampleBounds = Rectangle.Empty;
                QueueLensRefresh();
            }
        }

        private void EndDrag()
        {
            if (!dragOffset.HasValue)
                return;
            dragOffset = null;
            if (elasticMargin > 0)
                elastic.Release(Now);
            if (Capture)
                Capture = false;
            if (lensRefresh != null)
            {
                if (lensMovedDuringDrag || lensRefreshPending)
                    QueueLensRefresh();
                else
                    ResumeLensRefresh();
                lensMovedDuringDrag = false;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (dragOffset.HasValue)
                return;
            float scale = (float)(zoom * Math.Pow(1.15, e.Delta / 120.0));
            scale = Math.Max(minZoom, Math.Min(maxZoom, scale));
            if (scale == zoom)
                return;
            Point center = new Point(Left + Width / 2, Top + Height / 2);
            RunWindowAction(delegate { DrawSurface(scale, center, false); });
        }

        private void RunWindowAction(Action action)
        {
            try { action(); }
            catch (ExternalException error) { ShowError(error); }
        }

        private void ShowError(Exception error)
        {
            Trace.TraceWarning("Desktop window operation failed: {0}", error.Message);
            MessageBox.Show(this, UiText.T("Could not update the desktop window. Try again or close it and project the shape again."),
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (animation != null)
                {
                    animation.Dispose();
                    animation = null;
                }
                if (lensRefresh != null)
                    lensRefresh.Dispose();
                lensRefresh = null;
                if (lensTexture != null)
                    lensTexture.Dispose();
                lensTexture = null;
                lensEdge = null;
                lensSampleEdge = null;
                lensSourcePixels = null;
                DisposeOutlines(surfaceOutlines);
                surfaceOutlines = null;
                EndDrag();
                if (sendFeedback != null) sendFeedback.Dispose();
                menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
