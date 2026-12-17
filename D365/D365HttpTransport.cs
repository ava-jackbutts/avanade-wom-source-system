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
    internal sealed class D365HttpTransport : ID365Transport
    {
        private readonly string token;
        internal D365HttpTransport(string accessToken) { token = accessToken; }

        public string Get(string path) { return Request("GET", path, null); }
        public void Post(string path, string body) { Request("POST", path, body); }

        private string Request(string method, string path, string body)
        {
            var request = (HttpWebRequest)WebRequest.Create(OrderRules.EnvironmentUrl + path);
            request.Method = method;
            request.AllowAutoRedirect = false;
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            request.Accept = "application/json";
            request.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            if (body != null)
            {
                byte[] data = Encoding.UTF8.GetBytes(body);
                request.ContentType = "application/json";
                using (Stream stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
            }
            else if (method == "POST") request.ContentLength = 0;
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.Created &&
                    response.StatusCode != HttpStatusCode.NoContent)
                    throw new InvalidOperationException("Unexpected HTTP status " + (int)response.StatusCode + ".");
                using (var reader = new StreamReader(response.GetResponseStream())) return reader.ReadToEnd();
            }
        }
    }
}
