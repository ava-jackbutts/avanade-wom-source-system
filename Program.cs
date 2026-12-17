using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Ava.WarehouseSource
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length != 0 && args[0] == "--self-test")
                return PrototypeTests.Run(args.Length > 1 ? args[1] : null);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show("The action failed. If a submission was in progress, check D365 before retrying.\n\n" + e.Exception.Message,
                    "AVA Warehouse Source - error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            try
            {
                using (var form = new StartForm()) Application.Run(form);
            }
            catch (IOException ex) { return StartupFailed(ex); }
            catch (UnauthorizedAccessException ex) { return StartupFailed(ex); }
            catch (System.Security.SecurityException ex) { return StartupFailed(ex); }
            return 0;
        }

        private static int StartupFailed(Exception error)
        {
            MessageBox.Show("The application could not start. Nothing was sent to D365.\n\n" + error.Message,
                "AVA Warehouse Source - startup failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
