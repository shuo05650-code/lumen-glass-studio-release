using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class PowerPointSendCommand
    {
        internal const string Name = "Send to PowerPoint";
        private static bool busy;

        internal static string Run(IWin32Window owner, Func<Bitmap> render)
        {
            // Office can pump STA messages while it is answering. A second click must not insert twice.
            if (busy) return null;
            busy = true;
            try
            {
                int index = PowerPointSend.Send(render);
                return UiText.Format("Picture sent to slide {0}.", index);
            }
            catch (InvalidOperationException error)
            {
                MessageBox.Show(owner, error.Message, UiText.T(Name), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException || error is ExternalException ||
                    error is OutOfMemoryException || error is SecurityException)) throw;
                MessageBox.Show(owner, UiText.T("Could not prepare the picture. Try exporting a visual PNG from the desktop shape."),
                    UiText.T(Name), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { busy = false; }
            return null;
        }
    }
}
