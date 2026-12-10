using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ExtensionManager
{
    internal sealed class RoleSwitch : CheckBox
    {
        private int? pressX;
        private float? dragPosition;

        internal RoleSwitch()
        {
            Name = "administrator";
            AccessibleName = "Режим администратора";
            AccessibleDescription = "Слева — пользователь, справа — администратор";
            AutoSize = false;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // ButtonBase может переиспользовать буфер. Закрашиваем также область вокруг тумблера.
            var g = e.Graphics;
            g.Clear(BackColor);
            float margin = Math.Max(2, Height / 10f);
            float diameter = Math.Min(Height - 2 * margin, (Width - 2 * margin) / 1.8f);
            if (diameter <= 0) return;
            float left = margin + diameter / 2;
            float right = Width - left;
            float centerY = Height / 2f;
            float position = dragPosition ?? (Checked ? 1f : 0f);
            float centerX = left + (right - left) * position;
            var track = Checked ? Color.FromArgb(48, 176, 82) : Color.FromArgb(145, 148, 155);
            var knob = Color.White;
            if (SystemInformation.HighContrast || !Enabled)
            {
                track = Enabled && Checked ? SystemColors.Highlight : SystemColors.GrayText;
                knob = Enabled && Checked ? SystemColors.HighlightText : SystemColors.Control;
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(track, diameter) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, left, centerY, right, centerY);
            float radius = diameter * 0.41f;
            using var brush = new SolidBrush(knob);
            g.FillEllipse(brush, centerX - radius, centerY - radius, 2 * radius, 2 * radius);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -1, -1));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) pressX = e.X;
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!pressX.HasValue || e.Button != MouseButtons.Left) return;
            if (!dragPosition.HasValue && Math.Abs(e.X - pressX.Value) < SystemInformation.DragSize.Width / 2)
                return;
            float travel = Math.Max(1, Width - Height);
            dragPosition = Math.Max(0f, Math.Min(1f, 0.5f + (e.X - Width / 2f) / travel));
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !dragPosition.HasValue)
            {
                base.OnMouseUp(e);
                return;
            }

            // При перетаскивании положение задаёт точка отпускания, при щелчке — сам CheckBox.
            AutoCheck = false;
            try
            {
                base.OnMouseUp(e);
                Checked = e.X >= Width / 2f;
            }
            finally { AutoCheck = true; }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture) return;
            pressX = null;
            dragPosition = null;
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData == Keys.Left || e.KeyData == Keys.Right)
            {
                Checked = e.KeyData == Keys.Right;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }
    }
}
