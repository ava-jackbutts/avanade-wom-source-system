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
    internal static class Vault
    {
        internal const string LegacyCredentialPrefix = "AVA.WarehouseSource.DOST.";
        internal const string CredentialPrefix = "AVA.WarehouseSource.Connection.";
        internal static string TargetFor(string tenant, string client)
        {
            ConnectionSettings settings = ConnectionSettings.Current;
            if (!String.IsNullOrEmpty(settings.CredentialTarget) &&
                String.Equals(settings.TenantId, tenant, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(settings.ClientId, client, StringComparison.OrdinalIgnoreCase))
                return settings.CredentialTarget;
            return LegacyCredentialPrefix + tenant + "." + client;
        }
        private const int Generic = 1;
        private const int PersistLocalMachine = 2;
        private const int NotFound = 1168;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Credential
        {
            public int Flags;
            public int Type;
            public string TargetName;
            public string Comment;
            public long LastWritten;
            public int CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist;
            public int AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias;
            public string UserName;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredWrite(ref Credential credential, int flags);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredDelete(string target, int type, int flags);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CredEnumerate(string filter, int flags, out int count, out IntPtr credentials);
        [DllImport("advapi32.dll")]
        private static extern void CredFree(IntPtr buffer);

        internal static bool FindLegacyIds(out string tenant, out string client, out bool multiple)
        {
            int count;
            IntPtr credentials;
            if (!CredEnumerate(LegacyCredentialPrefix + "*", 0, out count, out credentials))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == NotFound)
                    return SelectLegacyIds(new string[0], out tenant, out client, out multiple);
                throw new Win32Exception(error);
            }
            try
            {
                var targets = new List<string>();
                for (int i = 0; i < count; i++)
                {
                    IntPtr pointer = Marshal.ReadIntPtr(credentials, i * IntPtr.Size);
                    var credential = (Credential)Marshal.PtrToStructure(pointer, typeof(Credential));
                    if (credential.Type == Generic) targets.Add(credential.TargetName);
                }
                return SelectLegacyIds(targets, out tenant, out client, out multiple);
            }
            finally { CredFree(credentials); }
        }

        internal static bool SelectLegacyIds(IEnumerable<string> targets, out string tenant, out string client, out bool multiple)
        {
            tenant = null;
            client = null;
            multiple = false;
            foreach (string target in targets)
            {
                if (target == null || !target.StartsWith(LegacyCredentialPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                string suffix = target.Substring(LegacyCredentialPrefix.Length);
                int separator = suffix.LastIndexOf('.');
                Guid clientId;
                if (separator <= 0 || !Guid.TryParseExact(suffix.Substring(separator + 1), "D", out clientId)) continue;
                string tenantText;
                try { tenantText = ConnectionSettings.NormalizeTenant(suffix.Substring(0, separator)); }
                catch (ArgumentException) { continue; }
                if (tenant != null)
                {
                    tenant = null;
                    client = null;
                    multiple = true;
                    return false;
                }
                tenant = tenantText;
                client = clientId.ToString("D");
            }
            return tenant != null;
        }

        internal static void Write(string target, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            if (bytes.Length > 2560) throw new ArgumentException("The client secret is too long for Credential Manager.");
            IntPtr blob = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, blob, bytes.Length);
                var credential = new Credential { Type = Generic, TargetName = target, CredentialBlobSize = bytes.Length,
                    CredentialBlob = blob, Persist = PersistLocalMachine, UserName = "client-secret" };
                if (!CredWrite(ref credential, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally
            {
                Array.Clear(bytes, 0, bytes.Length);
                for (int i = 0; i < bytes.Length; i++) Marshal.WriteByte(blob, i, 0);
                Marshal.FreeHGlobal(blob);
            }
        }

        internal static string Read(string target)
        {
            IntPtr pointer;
            if (!CredRead(target, Generic, 0, out pointer))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == NotFound) throw new ArgumentException("No secret saved for these IDs. Enter and save the client secret first.");
                throw new Win32Exception(error);
            }
            try
            {
                var credential = (Credential)Marshal.PtrToStructure(pointer, typeof(Credential));
                byte[] bytes = new byte[credential.CredentialBlobSize];
                try
                {
                    Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
                    return Encoding.UTF8.GetString(bytes);
                }
                finally { Array.Clear(bytes, 0, bytes.Length); }
            }
            finally { CredFree(pointer); }
        }

        internal static void Delete(string target)
        {
            if (!CredDelete(target, Generic, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }
}
