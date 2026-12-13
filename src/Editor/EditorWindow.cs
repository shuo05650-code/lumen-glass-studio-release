using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Windows.Forms;
using System.Xml;

namespace LumenGlassStudio.Editor
{
    internal sealed partial class EditorWindow : Form
    {
        private readonly EditHistory history = new EditHistory();
        private readonly IShapeRenderer renderer = new MaterialRenderer();
        private readonly List<DesktopShapeWindow> desktopWindows = new List<DesktopShapeWindow>();
        private sealed class LensLink
        {
            internal Shape Source;
            internal long Revision;
            internal Func<bool> Available;
            internal Func<Bitmap> Capture;
        }
        private readonly List<LensLink> lensLinks = new List<LensLink>();
        private const string LensRouteHint = "This Lens has no unique current desktop projection. Project it over the intended background, then right-click that Lens and choose Send to PowerPoint.";
        private readonly ShapeCanvas canvas;
        private readonly MaterialPanel materialPanel;
        private readonly ToolStrip toolbar = new ToolStrip();
        private readonly ToolStrip shapeToolbar = new ToolStrip();
        private readonly ToolStripStatusLabel status = new ToolStripStatusLabel();
        private readonly ToolStripButton undo;
        private readonly ToolStripButton redo;
        private readonly ToolStripButton duplicate;
        private readonly ToolStripButton drawPath;
        private readonly ToolStripButton closePath;
        private readonly ToolStripButton freehand;
        private readonly ToolStripComboBox smoothing = new ToolStripComboBox();
        private readonly ToolStripButton nodes;
        private readonly ToolStripButton sendToDesktop;
        private readonly ToolStripButton sendToPowerPoint;
        private readonly ToolStripButton sendGroup;
        private readonly ToolStripDropDownButton desktopMenu = new ToolStripDropDownButton(UiText.T("Desktop windows")) { Enabled = false };
        private readonly LanguagePreference preference;
        private int nextDesktopId;
        private string filename;
        private GuideWindow guide;
        private WelcomeWindow welcome;

        internal UiLanguage? RestartLanguage { get; private set; }
        internal string ProjectPath { get { return filename; } }

        internal EditorWindow(LanguagePreference preference = null)
        {
            SuspendLayout();
            Font = SystemFonts.MessageBoxFont;
            this.preference = preference ?? LanguagePreference.ForCurrentUser();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1100, 700);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Load += delegate { Finish.Fit(this); };
            MinimumSize = new Size(700, 568);
            StartPosition = FormStartPosition.CenterScreen;
            canvas = new ShapeCanvas(history, renderer);
            materialPanel = new MaterialPanel(canvas);
            canvas.Changed += delegate { RefreshCommands(); };

            toolbar.GripStyle = ToolStripGripStyle.Hidden;
            toolbar.CanOverflow = true;
            shapeToolbar.GripStyle = ToolStripGripStyle.Hidden;
            var pathToolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
            Button(toolbar, "Welcome", ShowWelcome);
            Button(toolbar, "New", NewProject);
            Button(toolbar, "Open", OpenProject);
            save = Button(toolbar, "Save", delegate { SaveProject(false); });
            Button(toolbar, "Save As", delegate { SaveProject(true); });
            toolbar.Items.Add(new ToolStripSeparator());
            lens = Button(shapeToolbar,"New Lens",CreateLens);
            shapeToolbar.Items.Add(new ToolStripSeparator());
            sendToDesktop = Button(toolbar, "Send to desktop", SendToDesktop);
            sendGroup = Button(toolbar, "Send group to desktop", delegate { ShowDesktopWindow(canvas.CopyAllShapes(), UiText.T("Group"), true); });
            toolbar.Items.Add(desktopMenu);
            toolbar.Items.Add(new ToolStripSeparator());
            var languages = new ToolStripDropDownButton(UiText.T("Language"));
            AddLanguage(languages, "简体中文", UiLanguage.Chinese);
            AddLanguage(languages, "English", UiLanguage.English);
            toolbar.Items.Add(languages);
            Button(toolbar, "Help", OpenHelp).ToolTipText = UiText.T("Help") + " (F1)";
            Button(toolbar, "About", delegate { ShowGuide(true); });
            undo = Button(shapeToolbar, "Undo", Undo);
            redo = Button(shapeToolbar, "Redo", Redo);
            shapeToolbar.Items.Add(new ToolStripSeparator());
            Button(shapeToolbar, "Circle", delegate { canvas.AddPreset(Shape.Circle); });
            Button(shapeToolbar, "Ellipse", delegate { canvas.AddPreset(Shape.Ellipse); });
            Button(shapeToolbar, "Rounded rectangle", delegate { canvas.AddPreset(Shape.RoundedRectangle); });
            Button(shapeToolbar, "Blob", delegate { canvas.AddPreset(Shape.Blob); });
            nodes = Button(shapeToolbar, "Edit nodes", canvas.ToggleNodes);
            freehand = Button(pathToolbar, "Freehand", canvas.ToggleFreehand);
            pathToolbar.Items.Add(new ToolStripLabel(UiText.T("Smoothing")));
            smoothing.DropDownStyle = ComboBoxStyle.DropDownList;
            smoothing.Items.AddRange(new object[] { UiText.T("Off"), UiText.T("Light"), UiText.T("Strong") });
            smoothing.SelectedIndexChanged += delegate { canvas.Smoothing = (FreehandSmoothing)smoothing.SelectedIndex; };
            smoothing.SelectedIndex = (int)FreehandSmoothing.Light;
            pathToolbar.Items.Add(smoothing);
            pathToolbar.Items.Add(new ToolStripSeparator());
            drawPath = Button(pathToolbar, "Draw path", canvas.StartPath);
            closePath = Button(pathToolbar, "Close path", canvas.ClosePath);
            pathToolbar.Items.Add(new ToolStripSeparator());
            duplicate = Button(pathToolbar, "Duplicate", canvas.DuplicateSelectedShape);
            pathToolbar.Items.Add(new ToolStripSeparator());
            Button(pathToolbar, "Studio Mode", OpenStudio);
            sendToPowerPoint = Button(pathToolbar, PowerPointSendCommand.Name, SendToPowerPoint);
            sendToPowerPoint.ToolTipText = UiText.T("Insert the selected shape as a static picture on the selected PowerPoint slide.");
            duplicate.ToolTipText = UiText.T("Duplicate") + " (Ctrl+D)";

            var strip = new StatusStrip { SizingGrip = false };
            strip.Items.Add(status);
            Finish.Bar(toolbar,true);
            Finish.Bar(pathToolbar);
            Finish.Bar(shapeToolbar);
            Finish.Bar(strip);
            strip.BackColor = Finish.Paper;
            status.Spring = true;
            status.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(canvas);
            Controls.Add(materialPanel);
            Controls.Add(strip);
            BuildCoach();
            Controls.Add(pathToolbar);
            Controls.Add(shapeToolbar);
            Controls.Add(toolbar);
            ResumeLayout(true);
            RefreshCommands();
        }

        private static ToolStripButton Button(ToolStrip tools, string text, Action click)
        {
            var button = new ToolStripButton(UiText.T(text)) { Name = text };
            if (text == "New Lens" || text == "Circle" || text == "Ellipse" || text == "Rounded rectangle" || text == "Studio Mode")
            {
                button.Image = Finish.Symbol(text,32);
                button.Disposed += delegate { button.Image.Dispose(); };
            }
            button.Click += delegate { click(); };
            tools.Items.Add(button);
            return button;
        }

        private void AddLanguage(ToolStripDropDownButton menu, string label, UiLanguage language)
        {
            var item = new ToolStripMenuItem(label) { Checked = UiText.Language == language };
            item.Click += delegate { ChangeLanguage(language); };
            menu.DropDownItems.Add(item);
        }

        internal void ShowFirstRunGuide()
        {
            if (!preference.HasSeenGuide) ShowWelcome();
        }

        internal void StartBlank() { NewProject(); }
        internal void Browse() { OpenProject(); }
        internal void OpenHelp() { ShowGuide(false); }
        internal void OpenStudio()
        {
            using (var studio = new StudioWindow(canvas.CopySelectedShape())) studio.ShowDialog(this);
        }

        internal void OpenSample(string name)
        {
            ProjectDocument sample = null;
            if (FileOperation(delegate { sample = ProjectFile.Load(WelcomeWindow.SamplePath(name)); },
                "Could not open the project.", "Check that the file is accessible and contains a valid Lumen project.") && ConfirmReplace())
            {
                UseDocument(sample,null);
                canvas.SelectShape(sample.Shapes.Count-1);
            }
        }

        private void ShowWelcome()
        {
            if (welcome == null || welcome.IsDisposed)
            {
                welcome = new WelcomeWindow(this,preference);
                welcome.Show(this);
            }
            else welcome.Activate();
        }

        private void ShowGuide(bool about)
        {
            if (guide == null || guide.IsDisposed)
            {
                guide = new GuideWindow(this,about);
                guide.Show(this);
            }
            else
            {
                guide.SelectTopic(about ? 9 : 0);
                guide.Activate();
            }
        }

        private void ChangeLanguage(UiLanguage language)
        {
            if (language == UiText.Language ||
                MessageBox.Show(this, UiText.T("Restart the editor to switch languages? Open desktop projections will close."),
                    UiText.T("Language"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK ||
                !ConfirmReplace())
                return;

            if (!FileOperation(() => preference.Write(language),
                "Could not save the language preference. Check that the application data folder is writable.", null))
                return;
            RestartLanguage = language;
            Close();
        }

        private void RefreshCommands()
        {
            Text = (filename == null ? UiText.T("Untitled") : Path.GetFileName(filename)) +
                (history.Dirty ? " *" : "") + " - Lumen Glass Studio";
            undo.Enabled = history.CanUndo;
            redo.Enabled = history.CanRedo;
            duplicate.Enabled = canvas.CanDuplicate;
            drawPath.Checked = canvas.Drawing;
            closePath.Enabled = canvas.CanClosePath;
            freehand.Enabled = canvas.CanStartFreehand;
            freehand.Checked = canvas.FreehandActive;
            smoothing.Enabled = !canvas.IsFreehandDrawing;
            nodes.Enabled = canvas.CanEditNodes && !canvas.DrawingShape;
            nodes.Checked = canvas.EditingNodes;
            sendToDesktop.Enabled = canvas.HasSelection && !canvas.DrawingShape;
            sendToPowerPoint.Enabled = sendToDesktop.Enabled;
            sendGroup.Enabled = canvas.HasShapes;
            materialPanel.RefreshSelection();
            UpdateCoach();
            string hint = canvas.Drawing ? "Click to add points. Enter closes the path. Esc cancels." :
                canvas.FreehandRejected ? "Stroke too small or too straight. Draw a wider loop or press Esc." :
                canvas.FreehandActive ? "Hold the left button to draw. Release to close. Esc cancels." :
                canvas.EditingNodes ? "Drag an anchor. Select it to reveal its two Bezier handles." :
                canvas.HasSelection ? "Drag the shape to move, the corner to scale, and the top handle to rotate." :
                "Choose a shape or start a closed path.";
            status.Text = UiText.Format("{0} / {1} shapes. {2}", history.Current.Shapes.Count, ProjectDocument.MaxShapes, UiText.T(hint));
        }

        private void SendToDesktop()
        {
            Shape snapshot = canvas.CopySelectedShape();
            if (snapshot == null) return;
            long revision = history.Revision;
            Shape source = canvas.StableLensSource;
            var window = ShowDesktopWindow(new[] { snapshot }, ShapeCaption(snapshot.Kind), false);
            if (window != null && window.SamplesDesktop && source != null && revision == history.Revision &&
                ReferenceEquals(source, canvas.StableLensSource))
            {
                TrackProjection(window);
                Action unlink = LinkSelectedLens(
                    () => !window.IsDisposed && !window.Disposing && window.IsHandleCreated &&
                        window.Visible && window.WindowState != FormWindowState.Minimized,
                    window.CreateVisualSnapshot);
                window.Disposed += delegate { unlink(); };
            }
        }

        internal Action LinkSelectedLens(Func<bool> available, Func<Bitmap> capture)
        {
            Shape source = canvas.StableLensSource;
            if (source == null) throw new InvalidOperationException(UiText.T(LensRouteHint));
            var item = new LensLink { Source = source, Revision = history.Revision, Available = available, Capture = capture };
            lensLinks.Add(item);
            return delegate { lensLinks.Remove(item); };
        }

        private LensLink UniqueLensLink()
        {
            Shape source = canvas.StableLensSource;
            if (source == null) return null;
            LensLink match = null;
            foreach (LensLink link in lensLinks)
            {
                if (link.Revision != history.Revision || !ReferenceEquals(source, link.Source)) continue;
                // Even a second hidden copy is ambiguous until it is closed.
                if (match != null) return null;
                match = link;
            }
            return match != null && match.Available() ? match : null;
        }

        internal Func<Bitmap> FreezeSelectedLensProjection()
        {
            LensLink link = UniqueLensLink();
            if (link == null) return null;
            return delegate
            {
                // Office calls may pump messages before our snapshot callback runs.
                if (!ReferenceEquals(link, UniqueLensLink()))
                    throw new InvalidOperationException(UiText.T(LensRouteHint));
                return link.Capture();
            };
        }

        private void SendToPowerPoint()
        {
            if (!canvas.HasSelection || canvas.DrawingShape) return;
            Func<Bitmap> render;
            if (canvas.SelectedMaterial.Type == Material.Lens)
            {
                render = FreezeSelectedLensProjection();
                if (render == null)
                {
                    MessageBox.Show(this, UiText.T(LensRouteHint), UiText.T(PowerPointSendCommand.Name),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            else render = canvas.FreezeSelectedVisual();
            string result = PowerPointSendCommand.Run(this, render);
            if (result != null) status.Text = result;
        }

        private static string ShapeCaption(string kind)
        {
            switch (kind)
            {
                case Shape.Circle: return UiText.T("Circle");
                case Shape.Ellipse: return UiText.T("Ellipse");
                case Shape.RoundedRectangle: return UiText.T("Rounded rectangle");
                case Shape.Blob: return UiText.T("Blob");
                default: return UiText.T("Path");
            }
        }

        private DesktopShapeWindow ShowDesktopWindow(IReadOnlyList<Shape> snapshots, string caption, bool isGroup)
        {
            if (snapshots.Count == 0)
                return null;

            int id = ++nextDesktopId;
            string title = UiText.Format("Lumen Desktop #{0} - {1}", id, caption);
            string label = isGroup ? UiText.Format("#{0} Group · {1} shapes", id, snapshots.Count) :
                UiText.Format("#{0} Single · {1}", id, caption);
            DesktopShapeWindow window = null;
            try
            {
                window = new DesktopShapeWindow(snapshots, renderer, title, isGroup, label);
                Rectangle work = Screen.FromControl(this).WorkingArea;
                int offset = ((id - 1) % 7) * 24;
                window.ShowOnDesktop(new Point(work.Left + work.Width / 2 + offset, work.Top + work.Height / 2 + offset));
            }
            catch (Exception error)
            {
                if (window != null)
                    window.Dispose();
                if (!(error is InvalidOperationException || error is ExternalException))
                    throw;
                string message = error is InvalidOperationException ? error.Message :
                    UiText.T("Could not create the desktop window. Shrink the shapes or close other projections and try again.");
                MessageBox.Show(this, message, UiText.T("Send to desktop"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return null;
            }

            desktopWindows.Add(window);
            var item = new ToolStripMenuItem(label);
            item.DropDownItems.Add(UiText.T("Move to current screen"), null, delegate { window.MoveToWorkArea(Screen.FromControl(this).WorkingArea); });
            item.DropDownItems.Add(window.CloseMenuLabel, null, delegate { window.Close(); });
            desktopMenu.DropDownItems.Add(item);
            desktopMenu.Enabled = true;
            window.Disposed += delegate
            {
                desktopWindows.Remove(window);
                desktopMenu.DropDownItems.Remove(item);
                item.Dispose();
                desktopMenu.Enabled = desktopWindows.Count != 0;
            };
            return window;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                foreach (DesktopShapeWindow window in desktopWindows.ToArray()) window.Dispose();
                if (Icon != null) Icon.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (canvas != null)
                canvas.UpdateAnimation();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.F1: ShowGuide(false); return true;
                case Keys.Control | Keys.N: NewProject(); return true;
                case Keys.Control | Keys.O: OpenProject(); return true;
                case Keys.Control | Keys.S: SaveProject(false); return true;
                case Keys.Control | Keys.Shift | Keys.S: SaveProject(true); return true;
                case Keys.Control | Keys.Z: Undo(); return true;
                case Keys.Control | Keys.Y: Redo(); return true;
                case Keys.Control | Keys.D: canvas.DuplicateSelectedShape(); return true;
                case Keys.Escape: canvas.CancelInteraction(); return true;
                case Keys.Enter:
                    if (canvas.Drawing)
                    {
                        canvas.ClosePath();
                        return true;
                    }
                    break;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        private void Undo()
        {
            if (history.CanUndo)
            {
                int count = history.Current.Shapes.Count;
                history.Undo();
                canvas.RefreshDocument(count == history.Current.Shapes.Count);
            }
        }

        private void Redo()
        {
            if (history.CanRedo)
            {
                int count = history.Current.Shapes.Count;
                history.Redo();
                canvas.RefreshDocument(count == history.Current.Shapes.Count);
            }
        }

        private void NewProject()
        {
            if (ConfirmReplace())
                UseDocument(new ProjectDocument(), null);
        }

        private void OpenProject()
        {
            using (var dialog = new OpenFileDialog { Filter = UiText.T(ProjectFilter), Title = UiText.T("Open"),
                CheckFileExists = true, RestoreDirectory = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                OpenProjectFile(dialog.FileName);
            }
        }

        internal void OpenProjectFile(string path)
        {
            ProjectDocument document = null;
            bool saved;
            if (FileOperation(delegate { document = ProjectFile.Load(path); }, "Could not open the project.",
                "Check that the file is accessible and contains a valid Lumen project.") && ConfirmReplace(out saved))
            {
                // Saving while opening the same file makes the preflight document obsolete.
                if (saved && String.Equals(Path.GetFullPath(path), Path.GetFullPath(filename), StringComparison.OrdinalIgnoreCase))
                    document = history.Current;
                UseDocument(document, path);
            }
        }

        private void UseDocument(ProjectDocument document, string path)
        {
            EndTour();
            history.Reset(document);
            filename = path;
            canvas.RefreshDocument();
        }

        private bool SaveProject(bool chooseFile)
        {
            string destination = filename;
            if (chooseFile || destination == null)
            {
                using (var dialog = new SaveFileDialog
                {
                    Filter = UiText.T(ProjectFilter),
                    Title = UiText.T(chooseFile ? "Save As" : "Save"),
                    DefaultExt = "json",
                    FileName = filename == null ? "project.json" : Path.GetFileName(filename),
                    RestoreDirectory = true
                })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK)
                        return false;
                    destination = dialog.FileName;
                }
            }
            canvas.CommitMaterial();
            if (!FileOperation(delegate { ProjectFile.Save(destination, history.Current); }, "Could not save the project.",
                "Close other programs using the file, check available disk space, or use Save As to choose a writable folder."))
                return false;
            filename = destination;
            history.MarkSaved();
            FinishTour();
            RefreshCommands();
            return true;
        }

        private const string ProjectFilter = "Lumen project (*.json)|*.json";

        private bool ConfirmReplace()
        {
            bool saved;
            return ConfirmReplace(out saved);
        }

        private bool ConfirmReplace(out bool saved)
        {
            saved = false;
            if (!history.Dirty && !canvas.HasMaterialChanges)
                return true;
            DialogResult answer = MessageBox.Show(this, UiText.T("Save changes before continuing?"), Text,
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            saved = answer == DialogResult.Yes && SaveProject(false);
            return answer == DialogResult.No || saved;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!e.Cancel && e.CloseReason == CloseReason.UserClosing && !RestartLanguage.HasValue)
                e.Cancel = !ConfirmReplace();
            base.OnFormClosing(e);
        }

        private bool FileOperation(Action operation, string failure, string recovery)
        {
            try
            {
                operation();
                return true;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is InvalidDataException ||
                    error is UnauthorizedAccessException || error is SerializationException ||
                    error is XmlException || error is FormatException || error is System.Security.SecurityException))
                    throw;
                string message = UiText.T(failure);
                if (error is InvalidDataException)
                    message += "\n\n" + error.Message;
                if (recovery != null)
                    message += "\n\n" + UiText.T(recovery);
                MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }
    }
}
