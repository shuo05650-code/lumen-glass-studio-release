using System.Reflection;
using System.Runtime.Versioning;

[assembly: AssemblyTitle("Lumen Glass Studio Editor")]
[assembly: AssemblyProduct("Lumen Glass Studio")]
[assembly: AssemblyCompany(LumenGlassStudio.Editor.UiText.Creator)]
[assembly: AssemblyCopyright("Copyright (c) 2026 " + LumenGlassStudio.Editor.UiText.Creator + ". AI development collaboration: " +
    LumenGlassStudio.Editor.UiText.AiCollaboration + ".")]
[assembly: AssemblyDescription("Lumen Glass Studio Editor for Windows")]
[assembly: AssemblyVersion(LumenGlassStudio.Editor.EditorVersion.Number)]
[assembly: AssemblyFileVersion(LumenGlassStudio.Editor.EditorVersion.Number)]
[assembly: AssemblyInformationalVersion(LumenGlassStudio.Editor.EditorVersion.ProductVersion)]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace LumenGlassStudio.Editor
{
    internal static class EditorVersion
    {
        internal const string Number = "1.0.0";
        internal const string ProductVersion = Number + "-rc.4";
    }
}
