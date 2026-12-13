using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class GuideTests
    {
        internal static void Register(Action<string, Action> run)
        {
            run("R20 welcome skip, hide, reopen and restore across language changes", FirstRun);
            run("R20 F1, Help and About share one bilingual center", Help);
            run("R20 four editable untitled copies", Examples);
            run("R20 drag, reshape, optics, animation, projection and save advance the tour", Tour);
        }

        private static void FirstRun()
        {
            EditorTests.WithTemporaryProject(path =>
            {
                var pref = new LanguagePreference(path);
                using (var editor = new EditorWindow(pref))
                {
                    editor.Show();
                    editor.ShowFirstRunGuide();
                    var home = editor.OwnedForms.OfType<WelcomeWindow>().Single();
                    if (!home.Visible || pref.HasSeenGuide) throw new Exception("New preference");
                    ((Button)home.Controls.Find("Skip",true).Single()).PerformClick();
                    if (pref.HasSeenGuide || home.Visible) throw new Exception("Skip must not opt out.");
                    editor.ShowFirstRunGuide();
                    home = editor.OwnedForms.OfType<WelcomeWindow>().Single();
                    MaterialTests.Find<CheckBox>(home,null).Checked = true;
                    home.Close();
                }
                pref.Write(UiLanguage.Chinese);
                using (var editor = new EditorWindow(new LanguagePreference(path)))
                {
                    editor.Show();
                    editor.ShowFirstRunGuide();
                    if (editor.OwnedForms.Length != 0 || pref.Read() != UiLanguage.Chinese)
                        throw new Exception("Opt out or language lost");
                    DesktopExportTests.Command(editor,UiText.T("Welcome")).PerformClick();
                    var home = editor.OwnedForms.OfType<WelcomeWindow>().Single();
                    MaterialTests.Find<CheckBox>(home,null).Checked = false;
                    home.Close();
                    if (pref.HasSeenGuide) throw new Exception("Restore failed");
                }
            });
        }

        private static void Help()
        {
            try
            {
                foreach (var language in new[] { UiLanguage.Chinese, UiLanguage.English })
                {
                    UiText.Use(language);
                    using (var editor = new EditorWindow())
                    {
                        editor.Show();
                        var command = typeof(EditorWindow).GetMethod("ProcessCmdKey", BindingFlags.NonPublic | BindingFlags.Instance);
                        bool handled = (bool)command.Invoke(editor, new object[] { new Message(), Keys.F1 });
                        var guide = editor.OwnedForms.OfType<GuideWindow>().Single();
                        DesktopExportTests.Command(editor, UiText.T("Help")).PerformClick();
                        if (!handled || editor.OwnedForms.Length != 1 || guide.Topics.Items.Count != 11 ||
                            guide.Topics.SelectedIndex != 0) throw new Exception("Help navigation");
                        guide.SelectTopic(6);
                        if (!guide.Article.Text.Contains(UiText.T("Copy Visual to Clipboard"))) throw new Exception("Translation");
                        DesktopExportTests.Command(editor,UiText.T("About")).PerformClick();
                        if (!guide.Article.Text.Contains(EditorVersion.ProductVersion) ||
                            !guide.Article.Text.Contains("OpenAI") || !guide.Article.Text.Contains("Copyright (c) 2026 shuo") ||
                            !guide.Article.Text.Contains("MIT")) throw new Exception("About");
                        guide.SelectTopic(10);
                        if (!guide.Article.Text.Contains("https://github.com/shuo05650-code/lumen-glass-studio-release/issues/new/choose")) throw new Exception("Feedback");
                        guide.Close();
                        DesktopExportTests.Command(editor, UiText.T("Help")).PerformClick();
                        if (!editor.OwnedForms.OfType<GuideWindow>().Single().Visible) throw new Exception("Help did not reopen.");
                    }
                }
            }
            finally { UiText.Use(UiLanguage.English); }
        }

        private static void Examples()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                foreach (var sample in WelcomeWindow.Samples)
                {
                    editor.OpenSample(sample);
                    if (editor.ProjectPath != null || !MaterialTests.Find<ShapeCanvas>(editor,null).HasSelection)
                        throw new Exception("Missing copy " + sample);
                }
            }
        }

        private static void Tour()
        {
            EditorTests.WithTemporaryProject(path =>
            {
                ProjectFile.Save(path,new ProjectDocument());
                using (var editor = new EditorWindow())
                {
                    editor.Show();
                    editor.OpenProjectFile(path);
                    var canvas = MaterialTests.Find<ShapeCanvas>(editor,null);
                    Action<string> click = name => DesktopExportTests.Command(editor,name).PerformClick();
                    Action<int> step = expected => { if (editor.Step != expected) throw new Exception("Expected "+expected+", got "+editor.Step); };
                    editor.BeginTour();
                    step(1);
                    editor.EndTour();
                    step(0);
                    editor.BeginTour();
                    click("New Lens");
                    step(2);
                    int x = canvas.Width/2, y = canvas.Height/2;
                    int r = (int)Math.Round(canvas.CopySelectedShape().Nodes[0].Anchor.X);
                    EditorTests.Drag(canvas,x,y,x+20,y);
                    x += 20;
                    EditorTests.Drag(canvas,x+r,y+r,x+r-18,y+r-18);
                    step(2);
                    click("Edit nodes");
                    EditorTests.Drag(canvas,x+r-18,y,x+r-35,y-15);
                    step(3);
                    MaterialTests.Find<TrackBar>(editor,"Refraction Strength").Value = 80;
                    step(3);
                    MaterialTests.Find<TrackBar>(editor,"Edge Thickness").Value = 61;
                    step(4);
                    var type = MaterialTests.Find<ComboBox>(editor,"Material Type");
                    type.SelectedIndex = 4;
                    step(4);
                    MaterialTests.Find<CheckBox>(editor,"Animation Enabled").Checked = true;
                    step(5);
                    type.SelectedIndex = 6;
                    click("Send to desktop");
                    step(6);
                    click("Save");
                    step(7);
                    if (ProjectFile.Load(path).Shapes.Single().Material.Type != Material.Lens) throw new Exception("Saved material");
                    editor.BeginTour();
                    step(1);
                    editor.EndTour();
                }
            });
        }
    }
}
