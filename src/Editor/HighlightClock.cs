using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal sealed class HighlightClock : IDisposable
    {
        private readonly Timer timer = new Timer { Interval = 40 };
        private readonly Stopwatch watch = new Stopwatch();

        internal HighlightClock(Action drawFrame)
        {
            timer.Tick += delegate { drawFrame(); };
        }

        internal double Seconds { get { return watch.Elapsed.TotalSeconds; } }

        internal void SetRunning(bool running)
        {
            if (timer.Enabled == running)
                return;
            if (running)
            {
                watch.Restart();
                timer.Start();
            }
            else
            {
                timer.Stop();
                watch.Reset();
            }
        }

        public void Dispose()
        {
            SetRunning(false);
            timer.Dispose();
        }
    }
}
