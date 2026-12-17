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
    internal static class ItemCatalogStore
    {
        private static string PathFor(string root, ConnectionSettings settings)
        {
            string key = settings.EnvironmentUrl + "|" + settings.Company + "|EXT|" + (settings.CatalogGeneration ?? "legacy");
            using (var sha = SHA256.Create())
                return Path.Combine(root, "Items-" +
                    BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "") + ".json");
        }

        internal static ItemCatalog LoadOrCreate(string root)
        {
            return LoadOrCreate(root, ConnectionSettings.Current);
        }

        internal static ItemCatalog LoadOrCreate(string root, ConnectionSettings settings)
        {
            if (!settings.IsConfigured) return Empty();
            string path = PathFor(root, settings);
            if (!File.Exists(path))
                return Empty();
            if (new FileInfo(path).Length > 4 * 1024 * 1024)
                throw new InvalidDataException("The local item list exceeds 4 MB.");
            ItemCatalog catalog;
            try { catalog = new JavaScriptSerializer().Deserialize<ItemCatalog>(File.ReadAllText(path)); }
            catch (ArgumentException ex) { throw new InvalidDataException("The local item list is invalid.", ex); }
            Validate(catalog);
            return catalog;
        }

        internal static void Save(string root, ItemCatalog catalog)
        {
            if (!ConnectionSettings.Current.IsConfigured)
                throw new InvalidOperationException("Configure a D365 connection before saving products.");
            Save(root, catalog, ConnectionSettings.Current);
        }

        internal static ItemCatalog Empty()
        {
            return new ItemCatalog { SchemaVersion = 1, Items = new List<string>() };
        }

        private static void Save(string root, ItemCatalog catalog, ConnectionSettings settings)
        {
            Validate(catalog);
            LocalStore.WriteAtomic(PathFor(root, settings), LocalStore.Json(catalog), true);
        }

        private static void Validate(ItemCatalog catalog)
        {
            if (catalog == null || catalog.SchemaVersion != 1 || catalog.Items == null)
                throw new InvalidDataException("The local item list has an unsupported format.");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string item in catalog.Items)
                if (String.IsNullOrWhiteSpace(item) || item != item.Trim() || item.Length > 70 || !seen.Add(item))
                    throw new InvalidDataException("The local item list contains an invalid or duplicate item ID.");
        }
    }
}
