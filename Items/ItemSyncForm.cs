using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Ava.WarehouseSource.ConnectionTest;

namespace Ava.WarehouseSource
{
    internal sealed class ItemSyncForm : Form
    {
        private readonly TextBox tenant = new TextBox();
        private readonly TextBox client = new TextBox();
        private readonly Label result = new Label();
        private readonly AntdUI.Button refresh = new AntdUI.Button();
        private readonly string root;
        private bool running;
        internal ItemCatalog Catalog { get; private set; }

        internal ItemSyncForm(string rootDirectory)
        {
            root = rootDirectory;
            WarehouseIcon.Apply(this);
            Text = "Refresh " + OrderRules.Company + " items";
            ClientSize = new Size(620, 250);
            StartPosition = FormStartPosition.CenterParent;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(layout);
            var hint = new Label { Dock = DockStyle.Fill, Text = "Read " + OrderRules.Company + " source system EXT item mappings and replace the local item list. No data is written to D365." };
            layout.Controls.Add(hint, 0, 0); layout.SetColumnSpan(hint, 2);
            layout.Controls.Add(new Label { Text = "Tenant domain / ID", AutoSize = true }, 0, 1);
            tenant.Dock = DockStyle.Fill; layout.Controls.Add(tenant, 1, 1);
            layout.Controls.Add(new Label { Text = "Application ID", AutoSize = true }, 0, 2);
            client.Dock = DockStyle.Fill; layout.Controls.Add(client, 1, 2);
            refresh.Text = "Refresh items"; refresh.Height = 36;
            refresh.AutoSizeMode = AntdUI.TAutoSize.Width; refresh.Type = AntdUI.TTypeMini.Primary;
            refresh.Click += delegate { StartRefresh(); };
            layout.Controls.Add(refresh, 1, 3);
            result.Dock = DockStyle.Fill;
            result.Text = "Uses your saved Windows Credential Manager secret.";
            layout.Controls.Add(result, 0, 4); layout.SetColumnSpan(result, 2);
            string notice = ConnectionDefaults.Apply(tenant, client);
            if (notice.Length != 0) result.Text += " " + notice;
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (running) e.Cancel = true; };
        }

        private void StartRefresh()
        {
            string tenantText, clientText;
            try
            {
                tenantText = ConnectionSettings.NormalizeTenant(tenant.Text);
                clientText = ConnectionSettings.NormalizeClientId(client.Text);
            }
            catch (ArgumentException ex) { result.Text = ex.Message; return; }
            string target = Vault.TargetFor(tenantText, clientText);
            running = true;
            refresh.Enabled = false;
            result.Text = "Reading " + OrderRules.Company + " item mappings...";
            var worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e)
            {
                string token = Probe.GetToken(tenantText, clientText, Vault.Read(target));
                ItemCatalog catalog = ItemCatalogSync.Fetch(new D365HttpTransport(token));
                ItemCatalogStore.Save(root, catalog);
                e.Result = catalog;
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                running = false;
                refresh.Enabled = true;
                if (e.Error != null)
                {
                    var web = e.Error as WebException;
                    result.Text = web != null ? Probe.NetworkError(web, "Item refresh") :
                        "Item refresh failed: " + e.Error.Message;
                }
                else
                {
                    Catalog = (ItemCatalog)e.Result;
                    DialogResult = DialogResult.OK;
                    Close();
                }
                worker.Dispose();
            };
            worker.RunWorkerAsync();
        }
    }
}
