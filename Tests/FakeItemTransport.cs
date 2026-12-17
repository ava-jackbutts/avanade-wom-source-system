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
        private sealed class FakeItemTransport : ID365Transport
        {
            internal int Requests;
            internal string Response;
            internal string SecondResponse;
            internal string LastPath;
            public string Get(string path)
            {
                Requests++;
                LastPath = path;
                if (Response != null) return Requests > 1 && SecondResponse != null ? SecondResponse : Response;
                if (Requests == 1)
                    return "{\"value\":[{\"dataAreaId\":\"acme\",\"SourceSystemId\":\"EXT\",\"SourceSystemItemNumber\":\"TEST-AVA-001\"}]," +
                        "\"@odata.nextLink\":\"?$skiptoken=next\"}";
                return "{\"value\":[{\"dataAreaId\":\"acme\",\"SourceSystemId\":\"EXT\",\"SourceSystemItemNumber\":\"TEST-SECOND\"}]}";
            }
            public void Post(string path, string body) { throw new InvalidOperationException("Item refresh must not post."); }
        }
    }
}
