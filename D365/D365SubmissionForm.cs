using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Ava.WarehouseSource.ConnectionTest;

namespace Ava.WarehouseSource
{
    internal sealed class D365SubmissionForm : Form
    {
        private readonly TextBox tenant = new TextBox();
        private readonly TextBox client = new TextBox();
        private readonly TextBox result = new TextBox();
        private readonly AntdUI.Button send = new AntdUI.Button();
        private readonly OrderDraft order;
        private bool running;

        internal D365SubmissionForm(OrderDraft draft)
        {
            order = draft;
            WarehouseIcon.Apply(this);
            Text = "Review " + order.Company + " " + order.Direction.ToLowerInvariant() + " test submission";
            Size = new Size(800, 700);
            MinimumSize = new Size(700, 550);
            StartPosition = FormStartPosition.CenterParent;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 6 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            Controls.Add(layout);
            var warning = new Label { Dock = DockStyle.Fill, Text = "Treat this environment as PRODUCTION. " + order.Direction + " target: " + order.EnvironmentUrl +
                " | Company: " + order.Company + " | Source: EXT. Completing this message can trigger D365 processing or configured automation." };
            layout.Controls.Add(warning, 0, 0); layout.SetColumnSpan(warning, 2);
            layout.Controls.Add(new Label { Text = "Tenant domain / ID", AutoSize = true }, 0, 1);
            tenant.Dock = DockStyle.Fill; layout.Controls.Add(tenant, 1, 1);
            layout.Controls.Add(new Label { Text = "Application ID", AutoSize = true }, 0, 2);
            client.Dock = DockStyle.Fill; layout.Controls.Add(client, 1, 2);
            var review = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
                WordWrap = false, Dock = DockStyle.Fill, Text = LocalStore.Json(D365Submission.Payload(order)) };
            layout.Controls.Add(review, 0, 3); layout.SetColumnSpan(review, 2);
            send.Text = "Confirm and send to " + order.Company; send.Height = 36;
            send.AutoSizeMode = AntdUI.TAutoSize.Width; send.Type = AntdUI.TTypeMini.Warn;
            send.Click += delegate { Start(); };
            layout.Controls.Add(send, 1, 4);
            result.Multiline = true; result.ReadOnly = true; result.ScrollBars = ScrollBars.Vertical;
            result.Dock = DockStyle.Fill;
            result.Text = "Uses the secret already saved in Windows Credential Manager. No automatic retries. Source system and item mappings must exist in " + order.Company + ".";
            layout.Controls.Add(result, 0, 5); layout.SetColumnSpan(result, 2);
            string notice = ConnectionDefaults.Apply(tenant, client);
            if (notice.Length != 0) result.Text += " " + notice;
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (running) e.Cancel = true; };
        }

        private void Start()
        {
            string tenantText, clientText;
            try
            {
                tenantText = ConnectionSettings.NormalizeTenant(tenant.Text);
                clientText = ConnectionSettings.NormalizeClientId(client.Text);
            }
            catch (ArgumentException ex) { result.Text = ex.Message; return; }
            if (MessageBox.Show(this, "Send " + order.Direction.ToLowerInvariant() + " order " + order.Value("OrderNumber") +
                " to " + order.Company + " at " + order.EnvironmentUrl +
                "? Treat this environment as production. D365 processing or configured automation may follow.",
                "Confirm production test", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            string target = Vault.TargetFor(tenantText, clientText);
            running = true; send.Enabled = false;
            result.Text = "Checking prerequisites and submitting if they pass...";
            var worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e)
            {
                try
                {
                    string token = Probe.GetToken(tenantText, clientText, Vault.Read(target));
                    e.Result = D365Submission.Submit(order, new D365HttpTransport(token), LocalStore.DataDirectory);
                }
                catch (WebException ex) { e.Result = Probe.NetworkError(ex, "Authentication or preflight"); }
                catch (Win32Exception ex) { e.Result = "Credential Manager error: " + ex.Message; }
                catch (ArgumentException ex) { e.Result = ex.Message; }
                catch (IOException ex) { e.Result = "Submission or local record error: " + ex.Message + ". Check D365 before retrying."; }
                catch (InvalidOperationException ex) { e.Result = ex.Message; }
                catch (UnauthorizedAccessException ex) { e.Result = "Local record access error: " + ex.Message + ". Check D365 before retrying."; }
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                running = false;
                result.Text = e.Error == null ? (string)e.Result :
                    "Unexpected error: " + e.Error.GetType().Name + ". Check D365 before retrying.";
                send.Enabled = true;
                worker.Dispose();
            };
            worker.RunWorkerAsync();
        }
    }
}
