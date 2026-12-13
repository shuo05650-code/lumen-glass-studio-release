using System;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class EditorProgram
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            LanguagePreference preference = LanguagePreference.ForCurrentUser();
            UiText.Use(preference.Read());
            string project = null;
            bool firstWindow = true;
            while (true)
            {
                using (var window = new EditorWindow(preference))
                {
                    if (project != null)
                        window.Shown += delegate { window.OpenProjectFile(project); };
                    if (firstWindow) window.Shown += delegate { window.ShowFirstRunGuide(); };
                    firstWindow = false;
                    Application.Run(window);
                    if (!window.RestartLanguage.HasValue)
                        return;
                    project = window.ProjectPath;
                    UiText.Use(window.RestartLanguage.Value);
                }
            }
        }
    }
}
