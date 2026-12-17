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
    internal interface ID365Transport
    {
        string Get(string path);
        void Post(string path, string body);
    }
}
