using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Text;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Windows.Forms;


namespace Ava.WarehouseSource.ConnectionTest
{
    internal sealed class ConnectionForm : Form
    {
        private readonly TextBox tenant = new TextBox();
        private readonly TextBox client = new TextBox();
        private readonly TextBox secret = new TextBox();
        private readonly Button test = new Button();
        private readonly Label result = new Label();

        internal ConnectionForm()
        {
            WarehouseIcon.Apply(this);
            Text = ConnectionSettings.Current.Company + " read-only connection test";
            ClientSize = new Size(620, 370);
            MinimumSize = new Size(620, 410);
            StartPosition = FormStartPosition.CenterScreen;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 7 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 4; i++) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(layout);
            AddField(layout, 0, "Tenant domain / ID", tenant);
            AddField(layout, 1, "Application ID", client);
            secret.UseSystemPasswordChar = true;
            AddField(layout, 2, "Client secret", secret);
            var save = new Button { Text = "Save secret locally", AutoSize = true, Dock = DockStyle.Left };
            save.Click += delegate { SaveSecret(); };
            layout.Controls.Add(save, 1, 3);
            test.Text = "Test " + ConnectionSettings.Current.Company + " read-only";
            test.AutoSize = true;
            test.Dock = DockStyle.Left;
            test.Click += delegate { StartTest(); };
            layout.Controls.Add(test, 1, 4);
            result.Dock = DockStyle.Fill;
            result.Text = "Target: " + ConnectionSettings.Current.EnvironmentUrl + " / " + ConnectionSettings.Current.Company +
                ". The secret is stored in Windows Credential Manager. No order is sent.";
            layout.Controls.Add(result, 0, 5);
            layout.SetColumnSpan(result, 2);
            string notice = ConnectionDefaults.Apply(tenant, client);
            if (notice.Length != 0) result.Text += " " + notice;
        }

        private static void AddField(TableLayoutPanel layout, int row, string label, Control field)
        {
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            field.Dock = DockStyle.Fill;
            layout.Controls.Add(field, 1, row);
        }

        private string Target()
        {
            return Vault.TargetFor(ConnectionSettings.NormalizeTenant(tenant.Text),
                ConnectionSettings.NormalizeClientId(client.Text));
        }

        private void SaveSecret()
        {
            try
            {
                string target = Target();
                if (secret.Text.Length == 0) throw new ArgumentException("Enter the client secret value.");
                Vault.Write(target, secret.Text);
                secret.Clear();
                result.Text = "Secret saved for this Windows user. Select the read-only test.";
            }
            catch (ArgumentException ex) { result.Text = ex.Message; }
            catch (Win32Exception ex) { result.Text = "Credential Manager error: " + ex.Message; }
        }

        private void StartTest()
        {
            string target;
            try { target = Target(); }
            catch (ArgumentException ex) { result.Text = ex.Message; return; }
            string tenantId = ConnectionSettings.NormalizeTenant(tenant.Text);
            string clientId = ConnectionSettings.NormalizeClientId(client.Text);
            test.Enabled = false;
            result.Text = "Testing authentication and read-only access to " + ConnectionSettings.Current.Company + "...";
            var worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e)
            {
                try { e.Result = Probe.Run(tenantId, clientId, Vault.Read(target)); }
                catch (Win32Exception ex) { e.Result = "Credential Manager error: " + ex.Message; }
                catch (ArgumentException ex) { e.Result = ex.Message; }
                catch (WebException ex) { e.Result = Probe.NetworkError(ex, "Connection"); }
                catch (InvalidOperationException ex) { e.Result = ex.Message; }
                catch (IOException) { e.Result = "Connection failed while reading the server response."; }
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                test.Enabled = true;
                result.Text = e.Error == null ? (string)e.Result : "Unexpected connection test failure: " + e.Error.GetType().Name;
                worker.Dispose();
            };
            worker.RunWorkerAsync();
        }
    }
}
