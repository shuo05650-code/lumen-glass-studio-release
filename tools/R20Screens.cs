using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;
using LumenGlassStudio.Editor;

internal class R20Screens
{
    static string output;
    static void Capture(Form w,string name)
    {
        w.Refresh();
        if (!(w is StudioWindow)) Application.DoEvents();
        Console.WriteLine("{0} {1} DPI={2}",name,w.ClientSize,w.CurrentAutoScaleDimensions);
        using (var b = new Bitmap(w.Width,w.Height))
        {
            w.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
            var rect = new Rectangle(w.PointToScreen(Point.Empty).X-w.Left,w.PointToScreen(Point.Empty).Y-w.Top,w.ClientSize.Width,w.ClientSize.Height);
            using (var client=b.Clone(rect,b.PixelFormat))
            {
                client.Save(Path.Combine(output,name+".png"),ImageFormat.Png);
                using (var icon = new Bitmap(client,Math.Min(900,client.Width),Math.Min(900,client.Width)*client.Height/client.Width))
                    icon.Save(Path.Combine(output,"mini-"+name+".png"),ImageFormat.Png);
            }
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        output=Directory.CreateDirectory(args[0]).FullName;
        try {
            foreach (var lng in new[]{UiLanguage.Chinese,UiLanguage.English})
            {
                string p = lng==UiLanguage.Chinese ? "zh-" : "en-";
                UiText.Use(lng);
                using (var editor=new EditorWindow(new LanguagePreference(Path.Combine(output,"test.ini"))))
                {
                    editor.Show();
                    editor.ShowFirstRunGuide();
                    var home=editor.OwnedForms.OfType<WelcomeWindow>().Single();
                    Capture(home,p+"welcome");
                    home.ShowExamples();
                    Capture(home,p+"examples");
                    home.Close();
                    editor.OpenSample("02-frost");
                    Capture(editor,p+"editor");
                    editor.OpenSample("03-twins");
                    Capture(editor,p+"twins");
                    editor.OpenSample("04-polaris");
                    Capture(editor,p+"polaris");
                    editor.OpenHelp();
                    var help=editor.OwnedForms.OfType<GuideWindow>().Single();
                    help.SelectTopic(5);
                    Capture(help,p+"help");
                    help.SelectTopic(9);
                    Capture(help,p+"about");
                    help.Close();
                    using(var studio=new StudioWindow(null))
                    {
                        studio.Show(editor);
                        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                        ((Timer)typeof(StudioWindow).GetField("timer",flags).GetValue(studio)).Stop();
                        typeof(StudioWindow).GetMethod("Preview",flags).Invoke(studio,null);
                        Capture(studio,p+"studio");
                    }
                    editor.StartBlank();
                    editor.BeginTour();
                    editor.Controls.OfType<ToolStrip>().SelectMany(t=>t.Items.Cast<ToolStripItem>()).First(i=>i.Name=="New Lens").PerformClick();
                    Capture(editor,p+"tour");
                    editor.Size=editor.MinimumSize;
                    Capture(editor,p+"narrow");
                }
            }
            return 0;
        } catch(Exception e) {Console.WriteLine(e);return 1;}
    }
}
