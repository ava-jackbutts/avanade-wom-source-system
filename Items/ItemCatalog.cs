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
    internal sealed class ItemCatalog
    {
        public int SchemaVersion { get; set; }
        public List<string> Items { get; set; }
        public string RefreshedUtc { get; set; }
    }
}
