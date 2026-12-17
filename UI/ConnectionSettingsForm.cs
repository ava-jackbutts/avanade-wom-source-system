using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Ava.WarehouseSource.ConnectionTest;

namespace Ava.WarehouseSource
{
    internal sealed class ConnectionSettingsForm : Form
    {
        private readonly TextBox url = new TextBox();
        private readonly TextBox company = new TextBox();
        private readonly TextBox tenant = new TextBox();
        private readonly TextBox client = new TextBox();
        private readonly TextBox secret = new TextBox();
        private readonly Label testResult = new Label();
        private readonly AntdUI.Button test = new AntdUI.Button();
        private readonly AntdUI.Button save = new AntdUI.Button();
        private readonly AntdUI.Button cancel = new AntdUI.Button();
        private readonly string catalogRoot;
        private readonly Func<bool> confirmChange;
        private readonly Func<ConnectionSettings, string, string> connectionTest;
        private bool testing;
        internal ItemCatalog Catalog { get; private set; }
        internal bool ConnectionChanged { get; private set; }

        internal ConnectionSettingsForm(string root, Func<bool> confirm)
            : this(root, confirm, delegate(ConnectionSettings settings, string value)
                { return Probe.Run(settings, settings.TenantId, settings.ClientId, value); }) { }

        internal ConnectionSettingsForm(string root, Func<bool> confirm, Func<ConnectionSettings, string, string> probe)
        {
            if (probe == null) throw new ArgumentNullException("probe");
            catalogRoot = root;
            confirmChange = confirm;
            connectionTest = probe;
            WarehouseIcon.Apply(this);
            Text = "Edit D365 connection";
            ClientSize = new Size(760, 460);
            MinimumSize = new Size(700, 480);
            StartPosition = FormStartPosition.CenterParent;
            var settings = ConnectionSettings.Current;
            url.Name = "environmentUrl";
            url.Text = settings.EnvironmentUrl;
            company.Name = "company";
            company.Text = settings.Company;
            tenant.Name = "tenant";
            client.Name = "client";
            secret.Name = "secret";
            string notice = ConnectionDefaults.Apply(tenant, client);
            secret.UseSystemPasswordChar = true;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12),
                ColumnCount = 2, RowCount = 8 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 5; i++) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            Controls.Add(layout);
            AddField(layout, 0, "Environment URL", url);
            AddField(layout, 1, "Company", company);
            AddField(layout, 2, "Tenant domain / ID", tenant);
            AddField(layout, 3, "Application ID", client);
            AddField(layout, 4, "Client secret key", secret);
            var hint = new Label { Dock = DockStyle.Fill, Text =
                "The secret is stored in Windows Credential Manager. Leave it blank to keep the saved secret for these IDs.\n" +
                "Changing the connection clears the product list and any open draft. Only use a trusted D365 HTTPS URL." +
                (notice.Length == 0 ? "" : "\n" + notice) };
            layout.Controls.Add(hint, 0, 5);
            layout.SetColumnSpan(hint, 2);
            testResult.Name = "connectionTestResult";
            testResult.Dock = DockStyle.Fill;
            testResult.Text = "Test uses the entered settings without saving them.";
            layout.Controls.Add(testResult, 0, 6);
            layout.SetColumnSpan(testResult, 2);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            cancel.Text = "Cancel"; cancel.Width = 90; cancel.Height = 36; cancel.DialogResult = DialogResult.Cancel;
            save.Text = "Save connection"; save.Width = 150; save.Height = 36; save.Type = AntdUI.TTypeMini.Primary;
            save.Name = "saveConnectionButton";
            save.Click += delegate { Save(); };
            test.Name = "testConnectionButton";
            test.Text = "Test connection"; test.Width = 150; test.Height = 36;
            test.Click += delegate { StartTest(); };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            buttons.Controls.Add(test);
            layout.Controls.Add(buttons, 1, 7);
            CancelButton = cancel;
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (testing) e.Cancel = true; };
            foreach (TextBox field in new[] { url, company, tenant, client, secret })
                field.TextChanged += delegate { testResult.Text = "Settings changed. Test again to check these values."; };
        }

        private static void AddField(TableLayoutPanel layout, int row, string label, Control field)
        {
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            field.AccessibleName = label;
            field.Dock = DockStyle.Fill;
            layout.Controls.Add(field, 1, row);
        }

        private void Save()
        {
            try
            {
                bool changed = ConnectionManager.HasChanges(url.Text, company.Text, tenant.Text, client.Text, secret.Text);
                if (changed && !confirmChange()) return;
                ItemCatalog newCatalog;
                ConnectionSettings settings = ConnectionManager.Save(url.Text, company.Text, tenant.Text, client.Text,
                    secret.Text, catalogRoot, ConnectionSettings.SettingsPath, out newCatalog);
                ConnectionSettings.SetCurrent(settings);
                Catalog = newCatalog;
                ConnectionChanged = changed;
                secret.Clear();
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (ArgumentException ex) { ShowError(ex); }
            catch (IOException ex) { ShowError(ex); }
            catch (UnauthorizedAccessException ex) { ShowError(ex); }
            catch (Win32Exception ex) { ShowError(ex); }
            catch (System.Security.SecurityException ex) { ShowError(ex); }
        }

        private void StartTest()
        {
            string tenantText, clientText;
            try
            {
                tenantText = ConnectionSettings.NormalizeTenant(tenant.Text);
                clientText = ConnectionSettings.NormalizeClientId(client.Text);
            }
            catch (ArgumentException ex) { testResult.Text = ex.Message; return; }
            string target = Vault.TargetFor(tenantText, clientText);
            ConnectionSettings settings;
            try { settings = ConnectionSettings.Create(url.Text, company.Text, tenantText, clientText, target); }
            catch (ArgumentException ex) { testResult.Text = ex.Message; return; }
            string enteredSecret = secret.Text;
            testing = true;
            SetTestControlsEnabled(false);
            testResult.Text = "Testing authentication and read-only company access...";
            var worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e)
            {
                string value = enteredSecret.Length == 0 ? Vault.Read(target) : enteredSecret;
                e.Result = connectionTest(settings, value);
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                if (e.Error == null) testResult.Text = (string)e.Result;
                else if (e.Error is ArgumentException || e.Error is Win32Exception ||
                    e.Error is InvalidOperationException || e.Error is System.Security.SecurityException)
                    testResult.Text = "Connection test failed: " + e.Error.Message;
                else testResult.Text = "Connection test failed: " + e.Error.GetType().Name + ".";
                worker.Dispose();
                testing = false;
                SetTestControlsEnabled(true);
            };
            worker.RunWorkerAsync();
        }

        private void SetTestControlsEnabled(bool enabled)
        {
            foreach (Control control in new Control[] { url, company, tenant, client, secret, test, save, cancel })
                control.Enabled = enabled;
        }

        private void ShowError(Exception error)
        {
            MessageBox.Show(this, error.Message, "Connection was not saved", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
