using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Ava.WarehouseSource
{
    public sealed class OrderDraft
    {
        public int SchemaVersion { get; set; }
        public string Direction { get; set; }
        public string EnvironmentUrl { get; set; }
        public string Company { get; set; }
        public string SourceSystemId { get; set; }
        public string MessageId { get; set; }
        public string ShipDateUtc { get; set; }
        public string DeliveryDateUtc { get; set; }
        public string ReservationPolicy { get; set; }
        public Dictionary<string, string> Header { get; set; }
        public List<OrderLine> Lines { get; set; }

        public OrderDraft()
        {
            SchemaVersion = 1;
            Direction = "Outbound";
            EnvironmentUrl = OrderRules.EnvironmentUrl;
            Company = OrderRules.Company;
            SourceSystemId = "EXT";
            MessageId = Guid.NewGuid().ToString("D");
            ShipDateUtc = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            DeliveryDateUtc = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            ReservationPolicy = "DelayReservation";
            Header = new Dictionary<string, string>(StringComparer.Ordinal);
            Lines = new List<OrderLine>();
            Header["OrderNumber"] = "EXT-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            Header["OrderType"] = "SO";
        }

        public string Value(string key)
        {
            string value;
            return Header != null && Header.TryGetValue(key, out value) ? value ?? "" : "";
        }
    }
}
