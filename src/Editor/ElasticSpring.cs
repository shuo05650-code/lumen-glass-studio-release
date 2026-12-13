using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace LumenGlassStudio.Editor
{
    internal sealed class ElasticSpring
    {
        private const double Frequency = 18; // Natural angular frequency in radians per second.
        private const double DriveHold = 0.070;
        private const double FullStrengthSpeed = 900; // Screen pixels per second.
        private double time, lastMove, driveUntil;
        private double x, y, velocityX, velocityY, targetX, targetY;

        internal double Strength = 0.5;
        internal double Damping = 0.5;
        internal bool Active { get; private set; }

        internal void BeginDrag(double now)
        {
            lastMove = now;
        }

        internal void Move(double now, int dx, int dy)
        {
            Advance(now);
            double interval = Math.Max(0.012, Math.Min(0.075, now - lastMove));
            lastMove = now;
            double length = Math.Sqrt((double)dx * dx + (double)dy * dy);
            double drive = Strength * Math.Min(1, length / (interval * FullStrengthSpeed));
            targetX = dx / length * drive;
            targetY = dy / length * drive;
            driveUntil = now + DriveHold;
            Active = true;
        }

        internal void Release(double now)
        {
            Advance(now);
            targetX = targetY = 0;
            driveUntil = now;
        }

        internal void Advance(double now)
        {
            if (Active)
            {
                double drivenEnd = Math.Min(now, driveUntil);
                if (drivenEnd > time)
                    Integrate(drivenEnd - time);
                if (now >= driveUntil)
                {
                    targetX = targetY = 0;
                    Integrate(now - Math.Max(time, drivenEnd));
                    if (x * x + y * y < 0.000025 &&
                        velocityX * velocityX + velocityY * velocityY < 0.0025)
                        Reset();
                }
            }
            time = now;
        }

        private void Integrate(double seconds)
        {
            // Solve the underdamped spring for elapsed time so a delayed UI frame stays stable.
            double decay = Frequency * (0.24 + 0.54 * Damping);
            double frequency = Math.Sqrt(Frequency * Frequency - decay * decay);
            double envelope = Math.Exp(-decay * seconds);
            double sine = envelope * Math.Sin(frequency * seconds) / frequency;
            double cosine = envelope * Math.Cos(frequency * seconds);
            IntegrateAxis(ref x, ref velocityX, targetX, decay, sine, cosine);
            IntegrateAxis(ref y, ref velocityY, targetY, decay, sine, cosine);
        }

        private static void IntegrateAxis(ref double position, ref double velocity, double target,
            double decay, double sine, double cosine)
        {
            double displacement = position - target;
            position = target + (cosine + decay * sine) * displacement + sine * velocity;
            velocity = (cosine - decay * sine) * velocity - Frequency * Frequency * sine * displacement;
        }

        internal Matrix CreateTransform(RectangleF bounds, int margin)
        {
            double length = Math.Sqrt(x * x + y * y);
            if (length < 0.001 || margin == 0)
                return null;

            // Use the spring direction for a longitudinal stretch and lag the visual center.
            // Their combined displacement fits inside the transparent margin at any angle.
            float ux = (float)(x / length), uy = (float)(y / length);
            float distance = (float)Math.Min(1, length) * margin;
            float radius = (float)Math.Sqrt(bounds.Width * bounds.Width + bounds.Height * bounds.Height) / 2;
            float strain = Math.Min(0.18f, 0.7f * distance / Math.Max(1, radius));
            float cross = strain * ux * uy;
            float xx = strain * ux * ux, yy = strain * uy * uy;
            float centerX = bounds.Left + bounds.Width / 2, centerY = bounds.Top + bounds.Height / 2;
            float lag = 0.3f * distance;
            return new Matrix(1 + xx, cross, cross, 1 + yy,
                -xx * centerX - cross * centerY - lag * ux,
                -cross * centerX - yy * centerY - lag * uy);
        }

        internal void Reset()
        {
            x = y = velocityX = velocityY = targetX = targetY = 0;
            Active = false;
        }
    }
}
