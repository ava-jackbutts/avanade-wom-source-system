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
    internal static class ConnectionDefaults
    {
        internal static string Apply(TextBox tenant, TextBox client)
        {
            try
            {
                ConnectionSettings settings = ConnectionSettings.Current;
                if (!String.IsNullOrEmpty(settings.TenantId))
                {
                    tenant.Text = settings.TenantId;
                    client.Text = settings.ClientId;
                    return "";
                }
                string tenantId, clientId;
                bool multiple;
                if (Vault.FindLegacyIds(out tenantId, out clientId, out multiple))
                {
                    tenant.Text = tenantId;
                    client.Text = clientId;
                }
                return multiple ? "Multiple legacy credentials are saved; enter the IDs for the desired connection." : "";
            }
            catch (Win32Exception ex) { return "Could not load saved connection IDs: " + ex.Message; }
        }
    }
}
