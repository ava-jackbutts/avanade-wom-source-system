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
    internal static class SelfTest
    {
        internal static int Run()
        {
            ConnectionSettings.SetCurrent(ConnectionSettings.Create("https://example.invalid", "ACME",
                Guid.Empty.ToString("D"), Guid.Empty.ToString("D"), Vault.CredentialPrefix + "test"));
            try
            {
                string success = Probe.Interpret("{\"value\":[{\"dataAreaId\":\"acme\",\"WarehouseId\":\"DEMO\",\"WarehouseLocationId\":\"A11\"}]}");
                if (success != "Connection successful") return 1;
                string empty = Probe.Interpret("{\"value\":[]}");
                if (empty.IndexOf("not verified", StringComparison.OrdinalIgnoreCase) < 0) return 1;
                if (!Reject("{\"value\":[{\"dataAreaId\":\"other\"}]}")) return 1;
                if (!Reject("{\"unexpected\":[]}")) return 1;
                if (AppDomain.CurrentDomain.SetupInformation.TargetFrameworkName != ".NETFramework,Version=v4.8") return 1;
                var socketError = new SocketException((int)SocketError.ConnectionReset);
                var networkError = new WebException("sensitive details", new IOException("private", socketError),
                    WebExceptionStatus.SendFailure, null);
                string diagnostic = Probe.NetworkError(networkError, "Identity token request");
                if (diagnostic.IndexOf("Identity token request", StringComparison.Ordinal) < 0 ||
                    diagnostic.IndexOf("ConnectionReset", StringComparison.Ordinal) < 0 ||
                    diagnostic.IndexOf("sensitive", StringComparison.Ordinal) >= 0 ||
                    diagnostic.IndexOf("private", StringComparison.Ordinal) >= 0) return 1;
                string target = "AVA.WarehouseSource.Test." + Guid.NewGuid().ToString("N");
                Vault.Write(target, "temporary-test-value");
                try { if (Vault.Read(target) != "temporary-test-value") return 1; }
                finally { Vault.Delete(target); }
                string firstTenant = Guid.NewGuid().ToString("D");
                string firstClient = Guid.NewGuid().ToString("D");
                string firstTarget = Vault.LegacyCredentialPrefix + firstTenant + "." + firstClient;
                string selectedTenant, selectedClient;
                bool multiple;
                if (!Vault.SelectLegacyIds(new[] { "unrelated", firstTarget, Vault.LegacyCredentialPrefix + "invalid" },
                    out selectedTenant, out selectedClient, out multiple) ||
                    selectedTenant != firstTenant || selectedClient != firstClient || multiple) return 1;
                if (Vault.SelectLegacyIds(new[] { firstTarget, Vault.LegacyCredentialPrefix + Guid.NewGuid().ToString("D") +
                    "." + Guid.NewGuid().ToString("D") }, out selectedTenant, out selectedClient, out multiple) ||
                    !multiple || selectedTenant != null || selectedClient != null) return 1;
                if (Vault.SelectLegacyIds(new string[0], out selectedTenant, out selectedClient, out multiple) ||
                    multiple) return 1;
                ConnectionSettings.SetCurrent(ConnectionSettings.Defaults());
                bool found = Vault.FindLegacyIds(out selectedTenant, out selectedClient, out multiple);
                using (var tenantField = new TextBox())
                using (var clientField = new TextBox())
                {
                    string notice = ConnectionDefaults.Apply(tenantField, clientField);
                    if (found && (tenantField.Text != selectedTenant || clientField.Text != selectedClient)) return 1;
                    if (!found && (tenantField.Text.Length != 0 || clientField.Text.Length != 0)) return 1;
                    if (multiple && notice.Length == 0) return 1;
                }
                return 0;
            }
            catch (InvalidOperationException) { return 1; }
            catch (Win32Exception) { return 1; }
        }

        private static bool Reject(string json)
        {
            try { Probe.Interpret(json); return false; }
            catch (InvalidOperationException) { return true; }
        }
    }
}
