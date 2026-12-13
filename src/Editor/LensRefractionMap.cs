using System;
using System.Drawing;
using System.Runtime.CompilerServices;

namespace LumenGlassStudio.Editor
{
    // Inputs and output use surface pixels. The renderer converts the result to a captured-image coordinate.
    internal interface ILensRefractionMap
    {
        PointF Map(float surfaceX, float surfaceY);
    }

    internal static class ScreenSpaceLensRefraction
    {
        // Keep the original scalar path for the default model.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float Bend(float nx, float ny, float strength)
        {
            float falloff = Math.Max(0, 1 - nx * nx - ny * ny);
            return strength * falloff * falloff;
        }
    }
}
