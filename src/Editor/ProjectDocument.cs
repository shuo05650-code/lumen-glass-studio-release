using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace LumenGlassStudio.Editor
{
    [DataContract]
    internal struct Vector
    {
        [DataMember(Name = "x", IsRequired = true)] public float X;
        [DataMember(Name = "y", IsRequired = true)] public float Y;

        public Vector(float x, float y) { X = x; Y = y; }
    }

    [DataContract]
    internal sealed class PathNode
    {
        [DataMember(Name = "anchor", IsRequired = true)] public Vector Anchor;
        [DataMember(Name = "in", IsRequired = true)] public Vector In;
        [DataMember(Name = "out", IsRequired = true)] public Vector Out;

        internal PathNode Copy() { return (PathNode)MemberwiseClone(); }
    }

    [DataContract]
    internal sealed class Transform
    {
        [DataMember(Name = "position", IsRequired = true)] public Vector Position;
        [DataMember(Name = "scale", IsRequired = true)] public Vector Scale = new Vector(1, 1);
        [DataMember(Name = "rotationDegrees", IsRequired = true)] public float RotationDegrees;

        internal Transform Copy() { return (Transform)MemberwiseClone(); }
    }

    [DataContract]
    internal sealed class Material
    {
        internal const string Flat = "flat";
        internal const string ClearGlass = "clearGlass";
        internal const string FrostedGlass = "frostedGlass";
        internal const string Gradient = "gradient";
        internal const string Crystal = "crystal";
        internal const string Pearlescent = "pearlescent";
        internal const string Lens = "lens";
        internal const float DefaultRefractionStrength = 0.75f;
        internal const float DefaultTintOpacity = 0.35f;
        internal const float DefaultEdgeThickness = 0.45f;
        private const float DefaultHighlight = 0.65f;
        private const float DefaultEdge = 0.70f;
        private const string DefaultSecondaryColor = "#C29AEE";
        private const float DefaultLightDirection = 60;
        internal const float MinAnimationSpeed = 0.25f;
        internal const float MaxAnimationSpeed = 2f;

        [DataMember(Name = "type")] public string Type = Flat;
        [DataMember(Name = "color", IsRequired = true)] public string Color = "#416DB2";
        [DataMember(Name = "opacity", IsRequired = true)] public float Opacity = 0.85f;
        [DataMember(Name = "highlightIntensity")] public float HighlightIntensity = DefaultHighlight;
        [DataMember(Name = "edgeStrength")] public float EdgeStrength = DefaultEdge;
        [DataMember(Name = "secondaryColor")] public string SecondaryColor = DefaultSecondaryColor;
        [DataMember(Name = "gradientDirection")] public float GradientDirection;
        [DataMember(Name = "gradientMix")] public float GradientMix = 0.5f;
        [DataMember(Name = "lightDirection")] public float LightDirection = DefaultLightDirection;
        [DataMember(Name = "animationEnabled", EmitDefaultValue = false)] public bool AnimationEnabled;
        [DataMember(Name = "animationSpeed")] public float AnimationSpeed = 1;
        [DataMember(Name = "refractionStrength")] public float RefractionStrength = DefaultRefractionStrength;
        [DataMember(Name = "physicalLens", EmitDefaultValue = false)] public bool PhysicalLens;
        [DataMember(Name = "tintOpacity")] public float TintOpacity = DefaultTintOpacity;
        [DataMember(Name = "edgeThickness")] public float EdgeThickness = DefaultEdgeThickness;

        [OnDeserializing]
        private void SetLegacyDefaults(StreamingContext context)
        {
            Type = Flat;
            HighlightIntensity = DefaultHighlight;
            EdgeStrength = DefaultEdge;
            SecondaryColor = DefaultSecondaryColor;
            GradientMix = 0.5f;
            LightDirection = DefaultLightDirection;
            AnimationSpeed = 1;
            RefractionStrength = DefaultRefractionStrength;
            TintOpacity = DefaultTintOpacity;
            EdgeThickness = DefaultEdgeThickness;
        }

        internal Material Copy() { return (Material)MemberwiseClone(); }
        internal bool SupportsAnimation { get { return Type == Crystal || Type == Pearlescent; } }
        internal bool HasAnimatedHighlight { get { return SupportsAnimation && AnimationEnabled && Opacity > 0; } }

        internal bool SameValues(Material other)
        {
            return Type == other.Type && String.Equals(Color, other.Color, StringComparison.OrdinalIgnoreCase) &&
                Opacity == other.Opacity && HighlightIntensity == other.HighlightIntensity && EdgeStrength == other.EdgeStrength &&
                String.Equals(SecondaryColor, other.SecondaryColor, StringComparison.OrdinalIgnoreCase) &&
                GradientDirection == other.GradientDirection && GradientMix == other.GradientMix && LightDirection == other.LightDirection &&
                AnimationEnabled == other.AnimationEnabled && AnimationSpeed == other.AnimationSpeed &&
                RefractionStrength == other.RefractionStrength && TintOpacity == other.TintOpacity &&
                EdgeThickness == other.EdgeThickness && PhysicalLens == other.PhysicalLens;
        }

        internal static bool IsHexColor(string color)
        {
            int rgb;
            return color != null && color.Length == 7 && color[0] == '#' &&
                int.TryParse(color.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
        }
    }

    [DataContract]
    internal sealed class Shape
    {
        internal const string Circle = "circle";
        internal const string Ellipse = "ellipse";
        internal const string RoundedRectangle = "roundedRectangle";
        internal const string Blob = "blob";
        internal const string Path = "path";
        internal const int MaxNodes = 512;

        [DataMember(Name = "kind", IsRequired = true)] public string Kind;
        [DataMember(Name = "material", IsRequired = true)] public Material Material = new Material();
        [DataMember(Name = "transform", IsRequired = true)] public Transform Transform = new Transform();
        [DataMember(Name = "nodes", EmitDefaultValue = false)] public List<PathNode> Nodes;

        internal Shape Copy()
        {
            return new Shape
            {
                Kind = Kind,
                Material = Material.Copy(),
                Transform = Transform.Copy(),
                Nodes = Nodes == null ? null : Nodes.ConvertAll(node => node.Copy())
            };
        }
    }

    [DataContract]
    internal sealed class ProjectDocument
    {
        internal const int CurrentVersion = 1;
        internal const int MaxShapes = 128;
        internal const float CoordinateLimit = 10000;
        internal const float MinScale = 0.1f;
        internal const float MaxScale = 20;
        internal const int MaxFileBytes = 16 * 1024 * 1024;

        [DataMember(Name = "schemaVersion", IsRequired = true, Order = 0)] public int SchemaVersion = CurrentVersion;
        [DataMember(Name = "shapes", IsRequired = true, Order = 1)] public List<Shape> Shapes = new List<Shape>();

        internal ProjectDocument Copy()
        {
            return new ProjectDocument { SchemaVersion = SchemaVersion, Shapes = Shapes.ConvertAll(shape => shape.Copy()) };
        }

        internal void Validate()
        {
            if (SchemaVersion != CurrentVersion)
                throw new InvalidDataException(UiText.Format("Unsupported schemaVersion: {0}. This version of Lumen Glass Studio supports schemaVersion {1}.",
                    SchemaVersion, CurrentVersion));
            if (Shapes == null || Shapes.Count > MaxShapes)
                throw new InvalidDataException(UiText.Format("A project can contain up to {0} shapes.", MaxShapes));
            foreach (Shape shape in Shapes)
            {
                if (shape == null || shape.Transform == null || shape.Material == null)
                    throw new InvalidDataException(UiText.T("Each shape needs a transform and a material."));
                Transform transform = shape.Transform;
                if (!ValidPoint(transform.Position) ||
                    !InRange(transform.Scale.X, MinScale, MaxScale) || !InRange(transform.Scale.Y, MinScale, MaxScale) ||
                    !InRange(transform.RotationDegrees, -360, 360))
                    throw new InvalidDataException(UiText.T("Invalid transform value."));
                Material material = shape.Material;
                if (material.Type != Material.Flat && material.Type != Material.ClearGlass && material.Type != Material.FrostedGlass &&
                    material.Type != Material.Gradient && material.Type != Material.Crystal &&
                    material.Type != Material.Pearlescent && material.Type != Material.Lens)
                    throw new InvalidDataException(UiText.T("Unknown material type."));
                if (!Material.IsHexColor(material.Color) || !InRange(material.Opacity, 0, 1) ||
                    !InRange(material.HighlightIntensity, 0, 1) || !InRange(material.EdgeStrength, 0, 1))
                    throw new InvalidDataException(UiText.T("Material needs a #RRGGBB color and opacity, highlight and edge values between 0 and 1."));
                if (!Material.IsHexColor(material.SecondaryColor) || !InRange(material.GradientMix, 0, 1) ||
                    !InRange(material.GradientDirection, 0, 360) || !InRange(material.LightDirection, 0, 360))
                    throw new InvalidDataException(UiText.T("Material needs a second #RRGGBB color, a mix from 0 to 1 and directions from 0 to 360 degrees."));
                if (!InRange(material.AnimationSpeed, Material.MinAnimationSpeed, Material.MaxAnimationSpeed))
                    throw new InvalidDataException(UiText.T("Animation speed must be between 0.25 and 2."));
                if (!InRange(material.RefractionStrength, 0, 1))
                    throw new InvalidDataException(UiText.T("Refraction strength must be between 0 and 1."));
                if (!InRange(material.TintOpacity, 0, 1))
                    throw new InvalidDataException(UiText.T("Tint opacity must be between 0 and 1."));
                if (!InRange(material.EdgeThickness, 0, 1))
                    throw new InvalidDataException(UiText.T("Edge thickness must be between 0 and 1."));

                switch (shape.Kind)
                {
                    case Shape.Circle:
                    case Shape.Ellipse:
                    case Shape.RoundedRectangle:
                    case Shape.Blob:
                        if (shape.Nodes != null)
                            throw new InvalidDataException(UiText.T("Only a custom path may contain nodes."));
                        break;
                    case Shape.Path:
                        if (shape.Nodes == null || shape.Nodes.Count < 3 || shape.Nodes.Count > Shape.MaxNodes ||
                            shape.Nodes.Exists(node => node == null || !ValidPoint(node.Anchor) ||
                                !ValidPoint(node.In) || !ValidPoint(node.Out)))
                            throw new InvalidDataException(UiText.Format("A closed path needs 3 to {0} valid nodes.", Shape.MaxNodes));
                        break;
                    default:
                        throw new InvalidDataException(UiText.T("Unknown shape kind."));
                }
            }
        }

        private static bool ValidPoint(Vector point)
        {
            return InRange(point.X, -CoordinateLimit, CoordinateLimit) && InRange(point.Y, -CoordinateLimit, CoordinateLimit);
        }

        private static bool InRange(float value, float min, float max) { return value >= min && value <= max; }
    }

    internal static class ProjectFile
    {
        internal static ProjectDocument Load(string filename)
        {
            using (var stream = File.OpenRead(filename))
            {
                if (stream.Length > ProjectDocument.MaxFileBytes)
                    throw new InvalidDataException(UiText.T("Project files must be 16 MiB or smaller."));
                var document = (ProjectDocument)Serializer().ReadObject(stream);
                if (document == null)
                    throw new InvalidDataException(UiText.T("The project is empty."));
                document.Validate();
                return document;
            }
        }

        internal static void Save(string filename, ProjectDocument document)
        {
            document.Validate();
            AtomicFile.Write(filename, stream => Serializer().WriteObject(stream, document), true);
        }

        private static DataContractJsonSerializer Serializer()
        {
            return new DataContractJsonSerializer(typeof(ProjectDocument), new DataContractJsonSerializerSettings
            {
                MaxItemsInObjectGraph = 1200000
            });
        }
    }
}
