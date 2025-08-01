using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Autodesk.Revit.UI;
using ExtensionManager.Model;

namespace ExtensionManager
{
    public partial class ExtensionManagerForm : Form
    {
        public ExtensionManagerForm()
        {
            InitializeComponent();
            TempFiles tempFiles = new TempFiles();
            ConfigManager configManager = new ConfigManager(tempFiles, Const.UiApplication);

            if (configManager.Post == "user")
            {
                this.toolStripButton1.Visible = false;
                this.toolStripSeparator1.Visible = false;
                this.toolStripSeparator2.Visible = false;
                this.toolStripButton3.Visible = false;
                this.toolStripSeparator3.Visible = false;
                this.toolStripButton4.Visible = false;
            }
        }
    }
}
