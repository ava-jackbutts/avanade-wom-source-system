using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Ava.WarehouseSource.ConnectionTest;

namespace Ava.WarehouseSource
{
    public static class LocalStore
    {
        public static string DataDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AVA", "WarehouseSource"); }
        }

        private static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        }

        public static string Json(object value) { return Pretty(Serializer().Serialize(value)); }

        public static void SaveDraft(string path, OrderDraft order)
        {
            WriteAtomic(path, Json(order), true);
        }

        public static OrderDraft LoadDraft(string path)
        {
            var info = new FileInfo(path);
            if (info.Length > 4 * 1024 * 1024) throw new InvalidDataException("Draft exceeds the 4 MB limit.");
            string json = File.ReadAllText(path, Encoding.UTF8);
            var raw = Serializer().DeserializeObject(json) as Dictionary<string, object>;
            string[] required = { "SchemaVersion", "EnvironmentUrl", "Company", "SourceSystemId", "MessageId",
                "ShipDateUtc", "DeliveryDateUtc", "ReservationPolicy", "Header", "Lines" };
            if (raw == null || Array.Exists(required, delegate(string key) { return !raw.ContainsKey(key); }) ||
                raw.ContainsKey("DeliveryStatus"))
                throw new InvalidDataException("Open an AVA draft, not an outbox export or an arbitrary JSON file.");
            OrderDraft order = Serializer().Deserialize<OrderDraft>(json);
            DateTime ship, delivery;
            Guid message;
            if (order == null || order.SchemaVersion != 1 || order.Header == null || order.Lines == null ||
                !ValidTarget(order) || order.SourceSystemId != "EXT" ||
                (order.Direction != "Inbound" && order.Direction != "Outbound") ||
                !OrderRules.TryDate(order.ShipDateUtc, out ship) || !OrderRules.TryDate(order.DeliveryDateUtc, out delivery) ||
                ship.Year < 1900 || ship.Year > 9998 || delivery.Year < 1900 || delivery.Year > 9998 ||
                !Guid.TryParse(order.MessageId, out message) ||
                !Array.Exists(OrderRules.ReservationPolicies, delegate(string p) { return p == order.ReservationPolicy; }) ||
                order.Lines.Exists(delegate(OrderLine l) { return l == null ||
                    !Array.Exists(OrderRules.Units, delegate(string u) { return u == l.OrderedUnitSymbol; }); }))
                throw new InvalidDataException("This is not a supported draft. Check its version, dates, units, target, and message ID.");
            foreach (string key in order.Header.Keys)
                if (!Array.Exists(OrderRules.FieldsFor(order), delegate(HeaderField f) { return f.Key == key; }))
                    throw new InvalidDataException("Unsupported header field: " + key + ".");
            return order;
        }

        private static bool ValidTarget(OrderDraft order)
        {
            try
            {
                ConnectionSettings.NormalizeUrl(order.EnvironmentUrl);
                ConnectionSettings.NormalizeCompany(order.Company);
                return true;
            }
            catch (ArgumentException) { return false; }
        }

        public static string Export(OrderDraft order, string root)
        {
            Dictionary<string, object> payload = OrderRules.Payload(order);
            string key = OrderRules.EnvironmentUrl + "|" + order.Company + "|" + order.SourceSystemId +
                "|" + OrderRules.Clean(order.Value("OrderNumber")).ToUpperInvariant();
            string hash;
            using (SHA256 sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "");
            string path = Path.Combine(root, OrderRules.IsInbound(order) ? "InboundOutbox" : "Outbox", hash + ".json");
            if (File.Exists(path))
                throw new IOException("This external order already exists in the local outbox. Nothing was overwritten or sent. Use a new external order number for a different order.");
            WriteAtomic(path, Json(payload), false);
            return path;
        }

        internal static void WriteAtomic(string path, string content, bool overwrite)
        {
            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            string temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(content);
                    writer.Flush();
                    stream.Flush(true);
                }
                if (overwrite && File.Exists(fullPath)) File.Replace(temporary, fullPath, null);
                else File.Move(temporary, fullPath);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static string Pretty(string json)
        {
            var result = new StringBuilder();
            bool quoted = false, escaped = false;
            int depth = 0;
            foreach (char c in json)
            {
                if (quoted)
                {
                    result.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') quoted = false;
                    continue;
                }
                if (c == '"') { quoted = true; result.Append(c); }
                else if (c == '{' || c == '[') { result.Append(c).AppendLine(); depth++; result.Append(' ', depth * 2); }
                else if (c == '}' || c == ']') { result.AppendLine(); depth--; result.Append(' ', depth * 2).Append(c); }
                else if (c == ',') result.Append(c).AppendLine().Append(' ', depth * 2);
                else if (c == ':') result.Append(": ");
                else result.Append(c);
            }
            return result.ToString();
        }
    }
}
