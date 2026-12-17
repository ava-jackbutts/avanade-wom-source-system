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


[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Ava.WarehouseSource.ConnectionTest
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--self-test") return SelfTest.Run();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (args.Length == 2 && args[0] == "--expected-connection")
                {
                    if (!String.Equals(args[1], ConnectionSettings.Current.Fingerprint(), StringComparison.Ordinal))
                        throw new InvalidOperationException("The saved connection changed. Reopen the application before testing it.");
                }
                else if (args.Length != 0) return 1;
                if (!ConnectionSettings.Current.IsConfigured)
                    throw new InvalidOperationException("Configure a D365 connection in the main application first.");
                Application.Run(new ConnectionForm());
                return 0;
            }
            catch (IOException ex) { return StartupFailed(ex); }
            catch (UnauthorizedAccessException ex) { return StartupFailed(ex); }
            catch (System.Security.SecurityException ex) { return StartupFailed(ex); }
            catch (InvalidOperationException ex) { return StartupFailed(ex); }
        }

        private static int StartupFailed(Exception error)
        {
            MessageBox.Show(error.Message, "Connection test could not start", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
