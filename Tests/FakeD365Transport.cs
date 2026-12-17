using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Ava.WarehouseSource
{
    internal static partial class PrototypeTests
    {
        private sealed class FakeD365Transport : ID365Transport
        {
            internal bool MissingMapping;
            internal bool FailLine;
            internal bool ExistingOrder;
            internal readonly List<string> Posts = new List<string>();
            internal readonly List<string> Bodies = new List<string>();
            internal readonly List<string> Gets = new List<string>();

            public string Get(string path)
            {
                Gets.Add(path);
                if (path.Contains("WarehouseIntegrationSourceSystems")) return "{\"value\":[{}]}";
                if (path.Contains("WarehouseIntegrationSourceSystemItems"))
                    return MissingMapping ? "{\"value\":[]}" : "{\"value\":[{}]}";
                if (path.Contains("ShipmentOrderHeaders")) return ExistingOrder ? "{\"value\":[{}]}" : "{\"value\":[]}";
                return Posts.Count == 0 ? "{\"value\":[]}" : "{\"value\":[{\"ProcessingStatus\":\"Received\"}]}";
            }

            public void Post(string path, string body)
            {
                Posts.Add(path);
                Bodies.Add(body);
                if (FailLine && path.Contains("LineMessages")) throw new IOException("simulated failure");
            }
        }
    }
}
