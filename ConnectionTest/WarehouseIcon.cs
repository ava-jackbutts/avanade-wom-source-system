using System;
using System.Drawing;
using System.Windows.Forms;

namespace Ava.WarehouseSource.ConnectionTest
{
    internal static class WarehouseIcon
    {
        internal static void Apply(Form form)
        {
            Icon icon = Icon.ExtractAssociatedIcon(typeof(WarehouseIcon).Assembly.Location);
            if (icon == null) throw new InvalidOperationException("The application icon could not be loaded.");
            form.Icon = icon;
            form.Disposed += delegate { icon.Dispose(); };
        }
    }
}
