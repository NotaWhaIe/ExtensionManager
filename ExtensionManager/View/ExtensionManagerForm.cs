using System;
using System.Drawing;
using System.Windows.Forms;

namespace ExtensionManager
{
    public partial class ExtensionManagerForm : Form
    {
        internal readonly TabSettingsPanel SettingsPanel = new TabSettingsPanel();
        private Rectangle? collapsedBounds;
        private Point expandedLocation;

        public ExtensionManagerForm()
        {
            InitializeComponent();
            MinimumSize = new Size(Font.Height * 21, groupBox1.Height + Font.Height * 11);
            ClientSizeChanged += (s, e) => FitPanel();
        }

        internal void ToggleSettings()
        {
            var area = Screen.FromControl(this).WorkingArea;
            SuspendLayout();
            try
            {
                if (collapsedBounds.HasValue)
                {
                    SettingsPanel.Visible = false;
                    var original = collapsedBounds.Value;
                    var current = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                    collapsedBounds = null;
                    Bounds = CollapseOnScreen(original, expandedLocation, current.Location, area);
                }
                else
                {
                    collapsedBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                    if (WindowState == FormWindowState.Normal)
                    {
                        int extra = SettingsPanel.PreferredPanelWidth;
                        Bounds = FitToScreen(new Rectangle(Left - extra, Top, Width + extra, Height), area);
                    }
                    expandedLocation = WindowState == FormWindowState.Normal ? Location : RestoreBounds.Location;
                    FitPanel();
                    SettingsPanel.Visible = true;
                }
                toolStripButton5.Checked = SettingsPanel.Visible;
            }
            finally { ResumeLayout(true); }
        }

        private void FitPanel()
        {
            if (collapsedBounds.HasValue)
                SettingsPanel.Width = Math.Min(SettingsPanel.PreferredPanelWidth, ClientSize.Width / 2);
        }

        private static Rectangle CollapseOnScreen(Rectangle original, Point expanded, Point current, Rectangle area)
        {
            original.Offset(current.X - expanded.X, current.Y - expanded.Y);
            return FitToScreen(original, area);
        }

        private static Rectangle FitToScreen(Rectangle bounds, Rectangle area)
        {
            int width = Math.Min(bounds.Width, area.Width);
            int height = Math.Min(bounds.Height, area.Height);
            int left = Math.Max(area.Left, Math.Min(bounds.Left, area.Right - width));
            int top = Math.Max(area.Top, Math.Min(bounds.Top, area.Bottom - height));
            return new Rectangle(left, top, width, height);
        }

        internal void SetRole(bool visible)
        {
            toolStripButton1.Visible = toolStripSeparator1.Visible = visible;
            toolStripButton3.Visible = toolStripSeparator2.Visible = visible;
            toolStripButton4.Visible = toolStripSeparator3.Visible = visible;
        }
    }
}
