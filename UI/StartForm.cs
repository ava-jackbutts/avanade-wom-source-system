using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Ava.WarehouseSource.ConnectionTest;

namespace Ava.WarehouseSource
{
    internal sealed class StartForm : Form
    {
        private readonly Func<string, Form> createOrderForm;
        private readonly Func<ConnectionSettings, string> connectionProbe;
        private readonly Action<IWin32Window> editConnection;
        private readonly Label connectionStatus = new Label();
        private readonly ToolTip statusTip = new ToolTip();
        private readonly Timer checkTimer = new Timer();
        private readonly AntdUI.Button outbound;
        private readonly AntdUI.Button inbound;
        private int checkVersion;
        private bool checkRunning;

        internal StartForm() : this(delegate(string direction) { return new MainForm(direction); },
            MainForm.CheckConnection, EditSavedConnection) { }

        internal StartForm(Func<string, Form> createForm, Func<ConnectionSettings, string> probe,
            Action<IWin32Window> edit)
        {
            if (createForm == null) throw new ArgumentNullException("createForm");
            if (probe == null) throw new ArgumentNullException("probe");
            if (edit == null) throw new ArgumentNullException("edit");
            createOrderForm = createForm;
            connectionProbe = probe;
            editConnection = edit;
            WarehouseIcon.Apply(this);
            Text = "AVA Warehouse Source";
            ClientSize = new Size(520, 345);
            MinimumSize = new Size(520, 380);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24),
                ColumnCount = 1, RowCount = 5 };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
            layout.Controls.Add(new Label { Text = "Choose a shipment order workflow",
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 16, FontStyle.Bold) }, 0, 0);
            connectionStatus.Name = "menuConnectionStatus";
            connectionStatus.Dock = DockStyle.Fill;
            connectionStatus.TextAlign = ContentAlignment.MiddleCenter;
            connectionStatus.Font = new Font(Font, FontStyle.Bold);
            layout.Controls.Add(connectionStatus, 0, 1);
            outbound = AddChoice(layout, "Outbound shipment orders", "Outbound", 2);
            inbound = AddChoice(layout, "Inbound shipment orders", "Inbound", 3);
            var editButton = new AntdUI.Button { Name = "menuEditConnectionButton", Text = "Edit D365 connection",
                Dock = DockStyle.Fill, Height = 44 };
            editButton.Click += delegate
            {
                PauseCheck();
                SetStatus("Checking...", "Rechecking the saved connection.");
                try { editConnection(this); }
                finally { if (!IsDisposed && !Disposing) RefreshConnection(); }
            };
            layout.Controls.Add(editButton, 0, 4);
            Controls.Add(layout);
            checkTimer.Interval = 60000;
            checkTimer.Tick += delegate { checkTimer.Stop(); StartCheck(); };
            SetStatus("Not configured", "Configure a connection to begin.");
            Shown += delegate { RefreshConnection(); };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                PauseCheck();
                checkTimer.Dispose();
                statusTip.Dispose();
            }
            base.Dispose(disposing);
        }

        private AntdUI.Button AddChoice(TableLayoutPanel layout, string text, string direction, int row)
        {
            var button = new AntdUI.Button { Name = direction + "Choice", Text = text, Dock = DockStyle.Fill, Height = 44,
                Type = AntdUI.TTypeMini.Primary };
            button.Click += delegate
            {
                if (connectionStatus.Text != "Connected") return;
                PauseCheck();
                SetStatus("Checking...", "Rechecking the saved connection.");
                Hide();
                try { using (var form = createOrderForm(direction)) form.ShowDialog(this); }
                finally
                {
                    if (!IsDisposed && !Disposing)
                    {
                        Show();
                        RefreshConnection();
                    }
                }
            };
            layout.Controls.Add(button, 0, row);
            return button;
        }

        private static void EditSavedConnection(IWin32Window owner)
        {
            using (var form = new ConnectionSettingsForm(LocalStore.DataDirectory, delegate
            {
                return MessageBox.Show(owner, "Changing the connection clears the current product list. " +
                    "Saved drafts are not changed. Continue?", "Change D365 connection",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            }))
                form.ShowDialog(owner);
        }

        private void SetStatus(string text, string detail)
        {
            connectionStatus.Text = text;
            connectionStatus.AccessibleName = text;
            connectionStatus.AccessibleDescription = detail;
            statusTip.SetToolTip(connectionStatus, detail);
            connectionStatus.BackColor = text == "Connected" ? Color.FromArgb(220, 244, 226) :
                text == "Disconnected" ? Color.FromArgb(255, 227, 226) : Color.FromArgb(230, 233, 235);
            connectionStatus.ForeColor = text == "Connected" ? Color.FromArgb(20, 100, 45) :
                text == "Disconnected" ? Color.FromArgb(150, 30, 30) : Color.FromArgb(26, 44, 58);
            outbound.Enabled = text == "Connected";
            inbound.Enabled = text == "Connected";
        }

        private void PauseCheck()
        {
            checkVersion++;
            checkRunning = false;
            checkTimer.Stop();
        }

        internal void RefreshConnection()
        {
            PauseCheck();
            if (!ConnectionSettings.Current.IsConfigured)
            {
                SetStatus("Not configured", "Configure a connection to begin.");
                return;
            }
            SetStatus("Checking...", "Checking the configured D365 connection.");
            StartCheck();
        }

        private void StartCheck()
        {
            if (checkRunning || !ConnectionSettings.Current.IsConfigured) return;
            checkTimer.Stop();
            checkRunning = true;
            int version = checkVersion;
            ConnectionSettings settings = ConnectionSettings.Current;
            var worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e) { e.Result = connectionProbe(settings); };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                string result = e.Error == null ? (string)e.Result : "Connection check failed: " + e.Error.GetType().Name + ".";
                worker.Dispose();
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || Disposing || version != checkVersion) return;
                        checkRunning = false;
                        if (result == Probe.Success)
                            SetStatus("Connected", "The last read-only connection check succeeded.");
                        else
                            SetStatus("Disconnected", String.IsNullOrEmpty(result) ?
                                "The connection check returned no result." : result);
                        checkTimer.Start();
                    }));
                }
                catch (InvalidOperationException)
                {
                    if (!IsDisposed && !Disposing && IsHandleCreated) throw;
                }
            };
            worker.RunWorkerAsync();
        }
    }
}
