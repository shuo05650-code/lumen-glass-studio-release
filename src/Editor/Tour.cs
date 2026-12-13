using System;
using System.Drawing;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal sealed partial class EditorWindow
    {
        private readonly Panel coach = new Panel { Dock = DockStyle.Top, Height = 66, BackColor = Finish.Soft, Visible = false };
        private readonly Label hint = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Finish.Ink };
        private readonly Label progress = new Label { Dock = DockStyle.Left, Width = 72, TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Finish.Blue, ForeColor = Color.White };
        private ToolStripButton focus;
        private ToolStripButton lens, save;
        private Shape original;
        private int practice = -1;
        internal int Step { get; private set; }
        private DesktopShapeWindow projected;
        private bool skipped;
        private Button skipStep;

        private void BuildCoach()
        {
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Right, WrapContents = false, Padding = new Padding(4,10,5,0) };
            skipStep = Finish.Action(Finish.L("跳过","Skip"),delegate {
                skipped = true;
                if (Step == 1) EndTour(); else { Step++; UpdateCoach(); }
            });
            buttons.Controls.AddRange(new Control[] { skipStep, Finish.Action(Finish.L("重来","Restart"),BeginTour),
                Finish.Action(Finish.L("退出","Exit"),EndTour) });
            hint.Padding = new Padding(12,0,3,0);
            coach.Controls.AddRange(new Control[]{hint,buttons,progress});
            Controls.Add(coach);
        }

        internal void BeginTour()
        {
            EndTour();
            if (history.Current.Shapes.Count >= ProjectDocument.MaxShapes)
            {
                MessageBox.Show(this,Finish.L("项目已满。请先保存并新建项目。","Project full. Save and create a new project first."));
                return;
            }
            Step = 1;
            coach.Visible = true;
            UpdateCoach();
        }

        internal void EndTour()
        {
            Step = 0;
            practice = -1;
            original = null;
            projected = null;
            skipped = false;
            coach.Visible = false;
            PointTo(null);
        }

        private void CreateLens()
        {
            if (history.Current.Shapes.Count >= ProjectDocument.MaxShapes) return;
            canvas.AddLens();
            if (Step != 1) return;
            practice = canvas.SelectedIndex;
            original = canvas.CopySelectedShape();
            Step = 2;
            UpdateCoach();
        }

        private void PointTo(ToolStripButton item, string field = null, bool handles = false)
        {
            if (focus != null) { focus.ResetBackColor(); focus.ResetForeColor(); }
            focus = item;
            if (item != null) { item.BackColor = Finish.Blue; item.ForeColor = Color.White; }
            if (canvas.GuideHandles != handles) { canvas.GuideHandles = handles; canvas.Invalidate(); }
            materialPanel.Emphasize(field);
        }

        private void Tip(string zh, string en, ToolStripButton item = null, string field = null, bool handles = false)
        {
            progress.Text = Step > 6 ? "✓" : Step + " / 6";
            skipStep.Visible = Step <= 6;
            hint.Text = Finish.L(zh,en);
            PointTo(item,field,handles);
        }

        private void UpdateCoach()
        {
            if (Step == 0) return;
            if (Step == 7)
            {
                if (skipped) Tip("练习已结束。可随时重新开始。","Tour ended with steps skipped. Restart anytime.");
                else Tip("已完成！项目或图片已保存。点「退出」继续编辑。","Done! Project or image saved. Exit to keep editing.");
                return;
            }
            if (Step == 1)
            {
                Tip("点「新透镜」，添加一块可编辑轮廓的圆形透镜。","Choose New Lens to add a circle with editable nodes.",lens);
                return;
            }
            if (practice >= history.Current.Shapes.Count || history.Current.Shapes[practice].Kind != Shape.Path)
            {
                Step = 1;
                UpdateCoach();
                return;
            }
            if (Step == 6)
            {
                if (projected == null || projected.IsDisposed)
                    Tip("按 Ctrl+S 保存当前项目。","Press Ctrl+S to save your project.",save);
                else
                    Tip("按 Ctrl+S 保存项目，或右键刚投放的透镜导出视觉 PNG。","Save with Ctrl+S or right-click your projection to export Visual PNG.",save);
                return;
            }
            if (canvas.SelectedIndex != practice || canvas.DrawingShape)
            {
                Tip("按 Esc 结束绘制，再选中练习透镜。","Press Esc, then select your practice Lens again.");
                return;
            }
            var shape = history.Current.Shapes[practice];
            var m = shape.Material;
            if (Step == 2)
            {
                var a = shape.Transform;
                var b = original.Transform;
                if (a.Position.Equals(b.Position) || a.Scale.Equals(b.Scale))
                {
                    if (canvas.EditingNodes) Tip("点「编辑节点」退出节点模式。","Toggle Edit nodes off to move or scale.",nodes);
                    else if (a.Position.Equals(b.Position)) Tip("拖动透镜中心，松开鼠标改变位置。","Drag the center of your Lens to move it.",handles:true);
                    else Tip("拖动右下角的方形手柄，调整大小。","Drag the lower-right handle to resize.",handles:true);
                    return;
                }
                bool changed = false;
                for (int i=0;i<shape.Nodes.Count && i<original.Nodes.Count;i++)
                    changed |= !shape.Nodes[i].Anchor.Equals(original.Nodes[i].Anchor);
                if (!changed)
                {
                    if (canvas.EditingNodes) Tip("拖动轮廓上的任一方形锚点，改变形状。","Drag any square anchor to reshape the Lens.",handles:true);
                    else Tip("点「编辑节点」显示轮廓锚点。","Choose Edit nodes to reveal the anchors.",nodes);
                    return;
                }
                Step++;
            }
            if (Step == 3)
            {
                if (m.Type != Material.Lens) { Tip("请把材质切回「透镜」。","Set Material Type to Lens.",field:"type"); return; }
                if (m.RefractionStrength == original.Material.RefractionStrength)
                { Tip("拖动右侧「折射强度」，松开确认。","Adjust Refraction Strength, then release.",field:"bend"); return; }
                if (m.EdgeThickness == original.Material.EdgeThickness)
                { Tip("拖动「边缘厚度」。投放后可以看到背景折射。","Adjust Edge Thickness. Projection reveals the refraction.",field:"rim"); return; }
                Step++;
            }
            if (Step == 4)
            {
                if (!m.SupportsAnimation) { Tip("把材质切换到「晶亮玻璃」或「珠光玻璃」。","Choose Crystal or Pearlescent under Material Type.",field:"type"); return; }
                if (!m.AnimationEnabled) { Tip("勾选「启用动态高光」，观察表面光泽。","Check Animation Enabled to see highlights move.",field:"light"); return; }
                Step++;
            }
            if (m.Type != Material.Lens) Tip("高光体验完毕后，将材质切回「透镜」。","After watching the highlights, switch back to Lens.",field:"type");
            else if (m.Opacity == 0) Tip("调高不透明度，让透镜可见。","Raise opacity to make the Lens visible.",field:"opacity");
            else Tip("点「发送到桌面」，将透镜拖到文字上试试。","Choose Send to desktop. Try dragging the Lens over text.",sendToDesktop);
        }

        private void TrackProjection(DesktopShapeWindow window)
        {
            if (Step != 5 || practice != canvas.SelectedIndex || !window.SamplesDesktop) return;
            projected = window;
            window.Disposed += delegate { if (window == projected && Step == 6 && !Disposing) { projected = null; UpdateCoach(); } };
            window.VisualSaved += delegate { if (window == projected) FinishTour(); };
            Step = 6;
            UpdateCoach();
        }

        private void FinishTour()
        {
            if (Step != 6) return;
            Step = 7;
            UpdateCoach();
        }
    }
}
