using System;
using System.Drawing;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal sealed class MaterialPanel : UserControl
    {
        private static readonly string[] Types = { Material.Flat, Material.ClearGlass, Material.FrostedGlass,
            Material.Gradient, Material.Crystal, Material.Pearlescent, Material.Lens };
        private static readonly LensPreset[] LensPresets =
        {
            new LensPreset("Clear Lens", refraction: 0.30f, thickness: 0.20f, tint: 0, edge: 0.25f),
            new LensPreset("Crystal Lens", refraction: 0.85f, thickness: 0.80f, tint: 0, edge: 0.85f),
            new LensPreset("Tinted Lens", refraction: 0.60f, thickness: 0.45f, tint: 0.35f, edge: 0.50f, color: "#B9DBF7")
        };
        private readonly ShapeCanvas canvas;
        private readonly TableLayoutPanel fields = new TableLayoutPanel();
        private readonly ComboBox type = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = UiText.T("Material Type") };
        private readonly TextBox hex = new TextBox { MaxLength = 7, AccessibleName = UiText.T("Color (HEX)") };
        private readonly TextBox secondaryHex = new TextBox { MaxLength = 7, AccessibleName = UiText.T("Second Color (HEX)") };
        private readonly Button lensPresets = new Button { Text = UiText.T("Lens Presets") + " ▾", AccessibleName = UiText.T("Lens Presets"),
            AutoSize = true, Dock = DockStyle.Fill };
        private readonly Control[] primaryColorRows;
        private readonly Control[] secondaryColorRows;
        private readonly MaterialSlider opacity;
        private readonly MaterialSlider highlight;
        private readonly MaterialSlider edge;
        private readonly MaterialSlider lightDirection;
        private readonly MaterialSlider gradientDirection;
        private readonly MaterialSlider gradientMix;
        private readonly CheckBox animationEnabled = new CheckBox { Text = UiText.T("Animation Enabled"),
            AccessibleName = UiText.T("Animation Enabled"), AutoSize = true };
        private readonly CheckBox physicalLens = new CheckBox { Text = UiText.T("Experimental physical lens"),
            AccessibleName = UiText.T("Experimental physical lens"), AutoSize = true };
        private readonly MaterialSlider animationSpeed;
        private readonly MaterialSlider refractionStrength;
        private readonly MaterialSlider edgeThickness;
        private readonly MaterialSlider tintOpacity;
        private bool synchronizing;

        internal MaterialPanel(ShapeCanvas canvas)
        {
            this.canvas = canvas;
            Dock = DockStyle.Right;
            Font = SystemFonts.MessageBoxFont;
            Width = Math.Max(248, TextRenderer.MeasureText(UiText.T("Edge Strength") + "  100%", Font).Width + 52);
            AutoScroll = true;
            BackColor = Color.White;
            ForeColor = Finish.Ink;
            lensPresets.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Finish.Style(lensPresets);
            fields.BackColor = Color.White;
            fields.Dock = DockStyle.Top;
            fields.AutoSize = true;
            fields.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            fields.ColumnCount = 2;
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.Padding = new Padding(10);
            Controls.Add(fields);

            AddRow(new Label { Text = UiText.T("Material Type"), ForeColor = Finish.Blue,
                Font = new Font(Font, FontStyle.Bold), AutoSize = true, Margin = new Padding(3,6,3,6) });
            type.Items.AddRange(Array.ConvertAll(new[] { "Flat", "Clear Glass", "Frosted Glass", "Two-Color Gradient",
                "Crystal", "Pearlescent", "Lens" }, UiText.T));
            type.Dock = DockStyle.Fill;
            type.SelectedIndexChanged += delegate
            {
                if (!synchronizing && type.SelectedIndex >= 0)
                    Apply(material => material.Type = Types[type.SelectedIndex]);
            };
            AddRow(type);

            var presets = new ContextMenuStrip();
            foreach (LensPreset preset in LensPresets)
                presets.Items.Add(UiText.T(preset.Name), null, delegate
                {
                    Material selected = canvas.SelectedMaterial;
                    if (selected == null || selected.Type != Material.Lens)
                        return;
                    canvas.CommitMaterial();
                    Apply(preset.ApplyTo);
                }).Name = preset.Name;
            lensPresets.ContextMenuStrip = presets;
            lensPresets.Click += delegate { presets.Show(lensPresets, new Point(0, lensPresets.Height)); };
            lensPresets.Disposed += delegate { presets.Dispose(); };
            AddRow(lensPresets);
            physicalLens.CheckedChanged += delegate
            {
                if (!synchronizing) Apply(material => material.PhysicalLens = physicalLens.Checked);
            };
            AddRow(physicalLens);

            primaryColorRows = AddColorRows(hex, "Choose color", material => material.Color, (material, color) => material.Color = color);
            secondaryColorRows = AddColorRows(secondaryHex, "Choose second color",
                material => material.SecondaryColor, (material, color) => material.SecondaryColor = color);
            opacity = AddSlider("Opacity", (material, value) => material.Opacity = value);
            refractionStrength = AddSlider("Refraction Strength", (material, value) => material.RefractionStrength = value);
            edgeThickness = AddSlider("Edge Thickness", (material, value) => material.EdgeThickness = value);
            tintOpacity = AddSlider("Tint Opacity", (material, value) => material.TintOpacity = value);
            animationEnabled.CheckedChanged += delegate
            {
                if (!synchronizing)
                    Apply(material => material.AnimationEnabled = animationEnabled.Checked);
            };
            AddRow(animationEnabled);
            animationSpeed = AddSlider("Animation Speed", (material, value) => material.AnimationSpeed = value,
                minimum: Percent(Material.MinAnimationSpeed), maximum: Percent(Material.MaxAnimationSpeed));
            highlight = AddSlider("Highlight Intensity", (material, value) => material.HighlightIntensity = value);
            edge = AddSlider("Edge Strength", (material, value) => material.EdgeStrength = value);
            lightDirection = AddSlider("Light Direction", (material, value) => material.LightDirection = value, true);
            gradientDirection = AddSlider("Gradient Direction", (material, value) => material.GradientDirection = value, true);
            gradientMix = AddSlider("Second Color Mix", (material, value) => material.GradientMix = value);
        }

        private Control[] AddColorRows(TextBox box, string pickerName, Func<Material, string> read,
            Action<Material, string> change)
        {
            var label = new Label { Text = box.AccessibleName, AutoSize = true, Margin = new Padding(3, 9, 3, 0) };
            AddRow(label);
            box.Dock = DockStyle.Fill;
            box.TextChanged += delegate { PreviewHex(box, change); };
            box.Leave += delegate { FinishHex(); };
            box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    FinishHex();
                    e.SuppressKeyPress = true;
                }
            };
            var choose = new Button { Text = UiText.T("Choose…"), AutoSize = true, AccessibleName = UiText.T(pickerName) };
            choose.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            choose.Padding = new Padding(6,1,6,1);
            Finish.Style(choose);
            choose.Click += delegate { ChooseColor(read, change); };
            AddRow(box, choose);
            return new Control[] { label, box, choose };
        }

        private void AddRow(Control a, Control b = null)
        {
            int row = fields.RowCount++;
            fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            fields.Controls.Add(a, 0, row);
            if (b == null)
                fields.SetColumnSpan(a, 2);
            else
                fields.Controls.Add(b, 1, row);
        }

        private MaterialSlider AddSlider(string name, Action<Material, float> change, bool degrees = false,
            int minimum = 0, int maximum = 100)
        {
            name = UiText.T(name);
            var value = new Label { Text = name, AutoSize = true, Margin = new Padding(3, 6, 3, 0) };
            AddRow(value);
            var slider = new MaterialSlider { Dock = DockStyle.Fill, AccessibleName = name, TickStyle = TickStyle.None,
                Minimum = minimum, Maximum = degrees ? 360 : maximum, SmallChange = 1, LargeChange = degrees ? 15 : 10, AutoSize = false,
                Height = 26, Margin = new Padding(3, 0, 3, 0) };
            slider.Caption = value;
            value.Text = name + (degrees ? "  0°" : "  0%");
            slider.ValueChanged += delegate
            {
                value.Text = name + "  " + slider.Value + (degrees ? "°" : "%");
                if (!synchronizing)
                {
                    canvas.PreviewMaterial(material => change(material, degrees ? slider.Value : slider.Value / 100f));
                    if (!slider.Adjusting)
                        canvas.CommitMaterial();
                }
            };
            slider.GestureEnded += delegate { canvas.CommitMaterial(); };
            AddRow(slider);
            return slider;
        }

        internal void RefreshSelection()
        {
            Material selected = canvas.SelectedMaterial;
            synchronizing = true;
            try
            {
                fields.Enabled = selected != null;
                type.SelectedIndex = selected == null ? -1 : Array.IndexOf(Types, selected.Type);
                hex.Text = selected == null ? "" : selected.Color;
                hex.BackColor = SystemColors.Window;
                secondaryHex.Text = selected == null ? "" : selected.SecondaryColor;
                secondaryHex.BackColor = SystemColors.Window;
                bool gradient = selected != null && selected.Type == Material.Gradient;
                bool lens = selected != null && selected.Type == Material.Lens;
                bool glass = selected != null && selected.Type != Material.Flat && !gradient;
                lensPresets.Visible = lens;
                physicalLens.Visible = lens;
                physicalLens.Checked = lens && selected.PhysicalLens;
                primaryColorRows[0].Text = lens ? UiText.T("Tint Color (HEX)") : hex.AccessibleName;
                foreach (Control control in secondaryColorRows)
                    control.Visible = gradient;
                gradientDirection.ShowRow(gradient);
                gradientMix.ShowRow(gradient);
                lightDirection.ShowRow(glass);
                highlight.ShowRow(!gradient && !lens);
                edge.ShowRow(!gradient);
                refractionStrength.ShowRow(lens);
                edgeThickness.ShowRow(lens);
                tintOpacity.ShowRow(lens);
                bool supportsAnimation = selected != null && selected.SupportsAnimation;
                animationEnabled.Visible = supportsAnimation;
                animationEnabled.Checked = supportsAnimation && selected.AnimationEnabled;
                animationSpeed.ShowRow(supportsAnimation);
                animationSpeed.Enabled = animationEnabled.Checked;
                if (selected != null)
                {
                    opacity.Value = Percent(selected.Opacity);
                    refractionStrength.Value = Percent(selected.RefractionStrength);
                    edgeThickness.Value = Percent(selected.EdgeThickness);
                    tintOpacity.Value = Percent(selected.TintOpacity);
                    highlight.Value = Percent(selected.HighlightIntensity);
                    edge.Value = Percent(selected.EdgeStrength);
                    lightDirection.Value = (int)Math.Round(selected.LightDirection);
                    gradientDirection.Value = (int)Math.Round(selected.GradientDirection);
                    gradientMix.Value = Percent(selected.GradientMix);
                    animationSpeed.Value = Percent(selected.AnimationSpeed);
                }
            }
            finally { synchronizing = false; }
        }

        private Control emphasized;
        internal void Emphasize(string key)
        {
            Control target = key == "type" ? (Control)fields.GetControlFromPosition(0,0) :
                key == "bend" ? refractionStrength.Caption : key == "rim" ? edgeThickness.Caption :
                key == "opacity" ? opacity.Caption : key == "light" ? (Control)animationEnabled : null;
            if (emphasized == target) return;
            if (emphasized != null)
            {
                emphasized.ResetBackColor();
                emphasized.ResetForeColor();
                if (emphasized == fields.GetControlFromPosition(0,0)) emphasized.ForeColor = Finish.Blue;
            }
            emphasized = target;
            if (target == null) return;
            target.BackColor = Finish.Blue;
            target.ForeColor = Color.White;
            AutoScrollPosition = new Point(0,Math.Max(0,target.Top - Font.Height*2));
        }

        private static int Percent(float value) { return (int)Math.Round(value * 100); }

        private void PreviewHex(TextBox box, Action<Material, string> change)
        {
            if (synchronizing)
                return;
            string color = box.Text.StartsWith("#", StringComparison.Ordinal) ? box.Text : "#" + box.Text;
            bool valid = Material.IsHexColor(color);
            box.BackColor = valid ? SystemColors.Window : Color.MistyRose;
            if (valid)
                canvas.PreviewMaterial(material => change(material, color.ToUpperInvariant()));
            else
                canvas.ClearMaterialPreview();
        }

        private void FinishHex()
        {
            if (!synchronizing)
            {
                canvas.CommitMaterial();
                RefreshSelection();
            }
        }

        private void ChooseColor(Func<Material, string> read, Action<Material, string> change)
        {
            Material selected = canvas.SelectedMaterial;
            if (selected == null)
                return;
            using (var dialog = new ColorDialog { FullOpen = true, Color = ColorTranslator.FromHtml(read(selected)) })
            {
                if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
                {
                    Color color = dialog.Color;
                    Apply(material => change(material, String.Format("#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B)));
                }
            }
        }

        private void Apply(Action<Material> change)
        {
            canvas.PreviewMaterial(change);
            canvas.CommitMaterial();
        }

        private sealed class LensPreset
        {
            internal readonly string Name;
            private readonly float refraction, thickness, tint, edge;
            private readonly string color;

            internal LensPreset(string name, float refraction, float thickness, float tint, float edge, string color = null)
            {
                Name = name;
                this.refraction = refraction;
                this.thickness = thickness;
                this.tint = tint;
                this.edge = edge;
                this.color = color;
            }

            internal void ApplyTo(Material material)
            {
                material.RefractionStrength = refraction;
                material.EdgeThickness = thickness;
                material.TintOpacity = tint;
                material.EdgeStrength = edge;
                if (color != null)
                    material.Color = color;
            }
        }

        private sealed class MaterialSlider : TrackBar
        {
            internal Label Caption { get; set; }
            internal bool Adjusting { get; private set; }
            internal event EventHandler GestureEnded;

            internal void ShowRow(bool visible)
            {
                Caption.Visible = visible;
                Visible = visible;
            }

            protected override void WndProc(ref Message message)
            {
                if (message.Msg == 0x0201) // WM_LBUTTONDOWN, before the native control changes its value.
                    Adjusting = true;
                base.WndProc(ref message);
                if (Adjusting && (message.Msg == 0x0202 || message.Msg == 0x0215)) // Button up or capture loss.
                {
                    Adjusting = false;
                    if (GestureEnded != null)
                        GestureEnded(this, EventArgs.Empty);
                }
            }
        }
    }
}
