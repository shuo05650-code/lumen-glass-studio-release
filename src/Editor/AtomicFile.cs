using System;
using System.IO;

namespace LumenGlassStudio.Editor
{
    internal static class AtomicFile
    {
        internal static void Write(string filename, Action<Stream> write, bool allowReplace)
        {
            filename = Path.GetFullPath(filename);
            string temporary = Path.Combine(Path.GetDirectoryName(filename), "." + Guid.NewGuid().ToString("N") + ".tmp");
            bool ownsTemporary = false;
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsTemporary = true;
                    write(stream);
                    stream.Flush(true);
                }
                if (allowReplace && File.Exists(filename))
                    File.Replace(temporary, filename, null);
                else
                    File.Move(temporary, filename);
            }
            catch
            {
                if (ownsTemporary)
                {
                    // Keep the original write failure if cleanup also fails.
                    try { File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    catch (System.Security.SecurityException) { }
                }
                throw;
            }
        }
    }
}
