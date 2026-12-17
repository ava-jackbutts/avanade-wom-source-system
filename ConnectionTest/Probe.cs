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
    internal static class Probe
    {
        internal const string Success = "Connection successful";

        internal static string Run(string tenant, string client, string secret)
        {
            return Run(ConnectionSettings.Current, tenant, client, secret);
        }

        internal static string Run(ConnectionSettings settings, string tenant, string client, string secret)
        {
            string token;
            try { token = GetToken(settings, tenant, client, secret); }
            catch (WebException ex) { return NetworkError(ex, "Identity token request"); }
            try { return ReadLocation(settings, token); }
            catch (WebException ex) { return NetworkError(ex, "D365 read request"); }
        }

        internal static string GetToken(string tenant, string client, string secret)
        {
            return GetToken(ConnectionSettings.Current, tenant, client, secret);
        }

        private static string GetToken(ConnectionSettings settings, string tenant, string client, string secret)
        {
            string body = TokenBody(settings, client, secret);
            var request = (HttpWebRequest)WebRequest.Create(TokenUrl(tenant));
            request.Method = "POST";
            request.AllowAutoRedirect = false;
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            request.ContentType = "application/x-www-form-urlencoded";
            byte[] data = Encoding.UTF8.GetBytes(body);
            using (Stream stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
            string tokenJson;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream())) tokenJson = reader.ReadToEnd();
            var json = new JavaScriptSerializer();
            var token = json.DeserializeObject(tokenJson) as Dictionary<string, object>;
            object accessToken;
            if (token == null || !token.TryGetValue("access_token", out accessToken) || !(accessToken is string))
                throw new InvalidOperationException("The identity service response did not contain an access token.");
            return (string)accessToken;
        }

        internal static string TokenBody(string client, string secret)
        {
            return TokenBody(ConnectionSettings.Current, client, secret);
        }

        internal static string TokenUrl(string tenant)
        {
            return "https://login.microsoftonline.com/" +
                Uri.EscapeDataString(ConnectionSettings.NormalizeTenant(tenant)) + "/oauth2/v2.0/token";
        }

        private static string TokenBody(ConnectionSettings settings, string client, string secret)
        {
            return "client_id=" + Uri.EscapeDataString(client) +
                "&client_secret=" + Uri.EscapeDataString(secret) +
                "&scope=" + Uri.EscapeDataString(settings.EnvironmentUrl + "/.default") + "&grant_type=client_credentials";
        }

        private static string ReadLocation(ConnectionSettings settings, string accessToken)
        {
            string filter = "dataAreaId eq '" + settings.Company.ToLowerInvariant() + "'";
            var query = (HttpWebRequest)WebRequest.Create(settings.EnvironmentUrl +
                "/data/WarehouseLocations?$select=dataAreaId,WarehouseId,WarehouseLocationId&$filter=" +
                Uri.EscapeDataString(filter) + "&cross-company=true&$top=1");
            query.Method = "GET";
            query.AllowAutoRedirect = false;
            query.Timeout = 30000;
            query.ReadWriteTimeout = 30000;
            query.Headers[HttpRequestHeader.Authorization] = "Bearer " + accessToken;
            string responseJson;
            using (var response = (HttpWebResponse)query.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream())) responseJson = reader.ReadToEnd();
            return Interpret(settings, responseJson);
        }

        internal static string Interpret(string responseJson)
        {
            return Interpret(ConnectionSettings.Current, responseJson);
        }

        private static string Interpret(ConnectionSettings settings, string responseJson)
        {
            var data = new JavaScriptSerializer().DeserializeObject(responseJson) as Dictionary<string, object>;
            object values;
            if (data == null || !data.TryGetValue("value", out values) || !(values is object[]))
                throw new InvalidOperationException("D365 returned an unexpected response; company access was not verified.");
            var rows = (object[])values;
            if (rows.Length == 0)
                return "Authentication and read request succeeded, but no " + settings.Company + " location was returned. Company access was not verified.";
            var row = rows[0] as Dictionary<string, object>;
            object company;
            if (row == null || !row.TryGetValue("dataAreaId", out company) ||
                !String.Equals(company as string, settings.Company, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("D365 returned an unexpected company; company access was not verified.");
            return Success;
        }

        internal static string NetworkError(WebException error, string stage)
        {
            var response = error.Response as HttpWebResponse;
            if (response == null)
            {
                string detail = "";
                for (Exception inner = error.InnerException; inner != null; inner = inner.InnerException)
                {
                    if (inner is AuthenticationException) detail += "; TLS authentication error";
                    var socket = inner as SocketException;
                    if (socket != null) detail += "; socket error " + socket.SocketErrorCode;
                }
                return stage + " failed: " + error.Status + detail + ".";
            }
            using (response)
                return stage + " failed with HTTP " + (int)response.StatusCode +
                    ". Check the tenant domain or ID, app ID, secret, D365 app registration and company permissions.";
        }
    }
}
