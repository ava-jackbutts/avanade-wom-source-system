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
    internal static class ItemCatalogSync
    {
        internal static ItemCatalog Fetch(ID365Transport transport)
        {
            if (!ConnectionSettings.Current.IsConfigured)
                throw new InvalidOperationException("Configure a D365 connection before refreshing products.");
            var baseUri = new Uri(OrderRules.EnvironmentUrl);
            string prefix = baseUri.AbsolutePath.TrimEnd('/');
            const string entityPath = "/data/WarehouseIntegrationSourceSystemItems";
            string path = entityPath + "?cross-company=true&$select=dataAreaId,SourceSystemId,SourceSystemItemNumber&$filter=" +
                Uri.EscapeDataString("dataAreaId eq '" + OrderRules.Company.ToLowerInvariant() + "' and SourceSystemId eq 'EXT'");
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var items = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            while (path != null)
            {
                if (visited.Count >= 1000 || !visited.Add(path))
                    throw new InvalidOperationException("D365 item paging did not complete safely; the local list was not changed.");
                var data = serializer.DeserializeObject(transport.Get(path)) as Dictionary<string, object>;
                object value;
                if (data == null || !data.TryGetValue("value", out value) || !(value is object[]))
                    throw new InvalidOperationException("D365 returned an invalid item list; the local list was not changed.");
                foreach (object entry in (object[])value)
                {
                    var row = entry as Dictionary<string, object>;
                    object company, source, item;
                    if (row == null || !row.TryGetValue("dataAreaId", out company) ||
                        !row.TryGetValue("SourceSystemId", out source) || !row.TryGetValue("SourceSystemItemNumber", out item) ||
                        !String.Equals(company as string, OrderRules.Company, StringComparison.OrdinalIgnoreCase) ||
                        !String.Equals(source as string, "EXT", StringComparison.OrdinalIgnoreCase) ||
                        !(item is string) || String.IsNullOrWhiteSpace((string)item) ||
                        ((string)item).Trim() != (string)item || ((string)item).Length > 70)
                        throw new InvalidOperationException("D365 returned an invalid or unexpected item mapping; the local list was not changed.");
                    items.Add((string)item);
                }
                object next;
                Uri currentPage = new Uri(OrderRules.EnvironmentUrl + path);
                path = null;
                if (data.TryGetValue("@odata.nextLink", out next))
                {
                    var link = next as string;
                    Uri uri;
                    if (String.IsNullOrWhiteSpace(link) || !Uri.TryCreate(currentPage, link, out uri) ||
                        uri.Scheme != Uri.UriSchemeHttps || uri.Authority != baseUri.Authority ||
                        !String.IsNullOrEmpty(uri.UserInfo) || !String.IsNullOrEmpty(uri.Fragment) ||
                        uri.AbsolutePath != prefix + entityPath)
                        throw new InvalidOperationException("D365 returned an unsafe item page link; the local list was not changed.");
                    path = uri.PathAndQuery.Substring(prefix.Length);
                }
            }
            return new ItemCatalog { SchemaVersion = 1, Items = new List<string>(items),
                RefreshedUtc = DateTime.UtcNow.ToString("o") };
        }
    }
}
