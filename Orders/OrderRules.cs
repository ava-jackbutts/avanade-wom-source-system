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
    public static class OrderRules
    {
        public static string EnvironmentUrl { get { return ConnectionSettings.Current.EnvironmentUrl; } }
        public static string Company { get { return ConnectionSettings.Current.Company; } }
        public static readonly string[] Units = { "EA", "CS", "PL" };
        public static readonly string[] UsStates = {
            "AL", "AK", "AZ", "AR", "CA", "CO", "CT", "DE", "FL", "GA",
            "HI", "ID", "IL", "IN", "IA", "KS", "KY", "LA", "ME", "MD",
            "MA", "MI", "MN", "MS", "MO", "MT", "NE", "NV", "NH", "NJ",
            "NM", "NY", "NC", "ND", "OH", "OK", "OR", "PA", "RI", "SC",
            "SD", "TN", "TX", "UT", "VT", "VA", "WA", "WV", "WI", "WY"
        };
        public static readonly string[] ReservationPolicies =
            { "DelayReservation", "AllowPartialReservation", "RequireFullReservation" };
        public static readonly HeaderField[] Fields =
        {
            new HeaderField("OrderNumber", "External order number *", 20, true, "Order"),
            new HeaderField("OrderType", "External order type *", 20, true, "Order"),
            new HeaderField("ShipFromWarehouseId", "Ship-from warehouse *", 10, true, "Order"),
            new HeaderField("ConsigneeAccountNumber", "Customer / consignee account *", 20, true, "Order"),
            new HeaderField("ConsigneeName", "Customer / consignee name *", 160, true, "Order"),
            new HeaderField("ConsigneePurchaseOrderNumber", "Customer PO / requisition", 20, false, "Order"),
            new HeaderField("ConsigneeReference", "Customer reference", 60, false, "Order"),
            new HeaderField("LanguageId", "Language", 7, false, "Order"),
            new HeaderField("ReceiverName", "Ship-to recipient *", 160, true, "Ship-to"),
            new HeaderField("ReceiverStreet", "Street address *", 250, true, "Ship-to"),
            new HeaderField("ReceiverCity", "City *", 60, true, "Ship-to"),
            new HeaderField("ReceiverState", "State / province code", 10, false, "Ship-to"),
            new HeaderField("ReceiverZipCode", "ZIP / postal code", 10, false, "Ship-to"),
            new HeaderField("ReceiverCountryRegionId", "D365 country/region code *", 10, true, "Ship-to"),
            new HeaderField("ReceiverContactName", "Delivery contact", 160, false, "Ship-to"),
            new HeaderField("ReceiverTelephone", "Delivery phone", 20, false, "Ship-to"),
            new HeaderField("ReceiverEmail", "Delivery email", 80, false, "Ship-to"),
            new HeaderField("ConsigneeStreet", "Consignee street address", 250, false, "Ship-to"),
            new HeaderField("ConsigneeCity", "Consignee city", 60, false, "Ship-to"),
            new HeaderField("ConsigneeState", "Consignee state / province code", 10, false, "Ship-to"),
            new HeaderField("ConsigneeZipCode", "Consignee ZIP / postal code", 10, false, "Ship-to"),
            new HeaderField("ConsigneeCountryRegionId", "Consignee D365 country/region code *", 10, true, "Ship-to"),
            new HeaderField("DeliveryModeCode", "Mode of delivery code", 10, false, "Shipping"),
            new HeaderField("DeliveryTermsCode", "Delivery terms code", 10, false, "Shipping"),
            new HeaderField("ShippingCarrierId", "Carrier ID", 20, false, "Shipping"),
            new HeaderField("ShippingCarrierServiceId", "Carrier service ID", 20, false, "Shipping"),
            new HeaderField("TransportationModeId", "Transportation mode ID", 20, false, "Shipping"),
            new HeaderField("TransportationRoutePlanId", "Route plan ID", 20, false, "Shipping"),
            new HeaderField("PlannedTransportationId", "Planned transportation ID", 20, false, "Shipping")
        };
        public static readonly HeaderField[] InboundFields =
        {
            new HeaderField("OrderNumber", "External order number *", 20, true, "Order"),
            new HeaderField("OrderType", "External order type *", 20, true, "Order"),
            new HeaderField("ReceivingWarehouseId", "Receiving warehouse *", 10, true, "Order"),
            new HeaderField("SourceDocumentOrderNumber", "Source document / purchase order number", 20, false, "Order"),
            new HeaderField("SourceDocumentOrderType", "Source document order type", 20, false, "Order"),
            new HeaderField("OrderOrigin", "Order origin", 10, false, "Order"),
            new HeaderField("OrderChannel", "Order channel", 10, false, "Order"),
            new HeaderField("ConsignerAccountNumber", "Supplier / consigner account", 20, false, "Consigner"),
            new HeaderField("ConsignerName", "Supplier / consigner name", 160, false, "Consigner"),
            new HeaderField("ConsignerReference", "Consigner reference", 60, false, "Consigner"),
            new HeaderField("ConsignerStreet", "Consigner street", 250, false, "Consigner"),
            new HeaderField("ConsignerCity", "Consigner city", 60, false, "Consigner"),
            new HeaderField("ConsignerState", "Consigner state / province", 10, false, "Consigner"),
            new HeaderField("ConsignerZipCode", "Consigner ZIP / postal code", 10, false, "Consigner"),
            new HeaderField("ConsignerCountryRegionId", "Consigner country/region code", 10, false, "Consigner"),
            new HeaderField("ConsignerContactName", "Consigner contact", 160, false, "Consigner"),
            new HeaderField("ConsignerTelephone", "Consigner phone", 20, false, "Consigner"),
            new HeaderField("ConsignerEmail", "Consigner email", 80, false, "Consigner"),
            new HeaderField("SenderName", "Sender name", 160, false, "Sender"),
            new HeaderField("SenderStreet", "Sender street", 250, false, "Sender"),
            new HeaderField("SenderCity", "Sender city", 60, false, "Sender"),
            new HeaderField("SenderState", "Sender state / province", 10, false, "Sender"),
            new HeaderField("SenderZipCode", "Sender ZIP / postal code", 10, false, "Sender"),
            new HeaderField("SenderCountryRegionId", "Sender country/region code", 10, false, "Sender")
        };

        public static bool IsInbound(OrderDraft order) { return order.Direction == "Inbound"; }
        public static HeaderField[] FieldsFor(OrderDraft order) { return IsInbound(order) ? InboundFields : Fields; }

        public static string Clean(string value) { return (value ?? "").Trim(); }

        public static bool TryDate(string value, out DateTime date)
        {
            return DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out date) && date.Year >= 1900 && date.Year <= 9998;
        }

        public static List<string> Validate(OrderDraft order)
        {
            var errors = new List<string>();
            if (order == null)
            {
                errors.Add("The draft is empty.");
                return errors;
            }
            if (order.SchemaVersion != 1) errors.Add("Unsupported draft schema version.");
            if (order.Direction != "Inbound" && order.Direction != "Outbound")
                errors.Add("Unsupported shipment direction.");
            if (!ConnectionSettings.Current.IsConfigured)
                errors.Add("Configure a D365 connection before validating or submitting an order.");
            else if (!ConnectionSettings.Current.Matches(order.EnvironmentUrl, Company))
                errors.Add("This draft targets a different environment. Switch back to its target or start a new draft for " + EnvironmentUrl + ".");
            if (order.Company != Company || order.SourceSystemId != "EXT")
                errors.Add("The draft must target company " + Company + " and source system EXT.");
            Guid messageId;
            if (!Guid.TryParse(order.MessageId, out messageId))
                errors.Add("The draft must have a valid message ID.");
            if (order.Header == null) errors.Add("The draft has no header.");
            foreach (HeaderField field in FieldsFor(order))
            {
                CheckText(errors, field.Label.TrimEnd(' ', '*'), order.Value(field.Key),
                    field.MaximumLength, field.Required);
                if (field.Key.EndsWith("State", StringComparison.Ordinal))
                {
                    string countryKey = field.Key.Substring(0, field.Key.Length - "State".Length) + "CountryRegionId";
                    string state = Clean(order.Value(field.Key));
                    if (String.Equals(Clean(order.Value(countryKey)), "USA", StringComparison.OrdinalIgnoreCase) &&
                        state.Length != 0 && !Array.Exists(UsStates, delegate(string code) {
                            return String.Equals(code, state, StringComparison.OrdinalIgnoreCase); }))
                        errors.Add(field.Label + " must be one of the 50 US state codes when the country is USA.");
                }
            }
            if (order.Header != null)
            {
                foreach (string key in order.Header.Keys)
                    if (!Array.Exists(FieldsFor(order), delegate(HeaderField f) { return f.Key == key; }))
                        errors.Add("Unsupported header field: " + key + ".");
            }
            DateTime ship, delivery;
            bool shipValid = TryDate(order.ShipDateUtc, out ship);
            bool deliveryValid = TryDate(order.DeliveryDateUtc, out delivery);
            if (!shipValid) errors.Add(IsInbound(order) ? "Receipt start date must be a valid yyyy-MM-dd date." :
                "Ship date must be a valid yyyy-MM-dd date.");
            if (!deliveryValid) errors.Add(IsInbound(order) ? "Receipt end date must be a valid yyyy-MM-dd date." :
                "Delivery date must be a valid yyyy-MM-dd date.");
            if (shipValid && deliveryValid && delivery < ship)
                errors.Add(IsInbound(order) ? "Receipt end date cannot be before receipt start date." :
                    "Delivery date cannot be before ship date.");
            if (!Array.Exists(ReservationPolicies, delegate(string p) { return p == order.ReservationPolicy; }))
                errors.Add("Select a supported reservation policy.");
            if (Clean(order.Value("ShippingCarrierServiceId")).Length > 0 &&
                Clean(order.Value("ShippingCarrierId")).Length == 0)
                errors.Add("A carrier service requires a carrier ID.");
            if (order.Lines == null || order.Lines.Count == 0)
                errors.Add("Add at least one order line.");
            if (order.Lines != null)
                for (int i = 0; i < order.Lines.Count; i++)
                {
                    OrderLine line = order.Lines[i];
                    string prefix = "Line " + (i + 1) + ": ";
                    if (line == null) { errors.Add(prefix + "line is empty."); continue; }
                    CheckText(errors, prefix + "source-system item number", line.ItemNumber, 70, true);
                    CheckText(errors, prefix + "description", line.ItemDescription, 1000, false);
                    CheckText(errors, prefix + "inventory status", line.OrderedInventoryStatusId, 10, true);
                    CheckText(errors, prefix + "batch", line.ItemBatchNumber, 20, false);
                    CheckText(errors, prefix + "serial", line.ItemSerialNumber, 20, false);
                    CheckText(errors, prefix + "external owner", line.SourceSystemInventoryOwnerId, 40, false);
                    CheckText(errors, prefix + "configuration", line.ProductConfigurationId, 50, false);
                    CheckText(errors, prefix + "size", line.ProductSizeId, 10, false);
                    CheckText(errors, prefix + "color", line.ProductColorId, 10, false);
                    CheckText(errors, prefix + "style", line.ProductStyleId, 10, false);
                    CheckText(errors, prefix + "version", line.ProductVersionId, 10, false);
                    CheckText(errors, prefix + "reference", line.ConsigneeReference, 60, false);
                    if (IsInbound(order))
                    {
                        CheckText(errors, prefix + "cross dock source", line.CrossDockSourceId, 20, false);
                        CheckText(errors, prefix + "consigner item", line.ConsignerItemNumber, 20, false);
                    }
                    if (!Array.Exists(Units, delegate(string u) { return u == line.OrderedUnitSymbol; }))
                        errors.Add(prefix + "unit must be EA, CS, or PL.");
                    if (line.OrderedQuantity <= 0 || Decimal.Truncate(line.OrderedQuantity) != line.OrderedQuantity)
                        errors.Add(prefix + "quantity must be a positive whole number (current units have zero decimals).");
                    if (line.UnderdeliveryPercentage < 0 || line.UnderdeliveryPercentage > 100)
                        errors.Add(prefix + "underdelivery must be between 0 and 100 percent.");
                    if (line.OverdeliveryPercentage < 0)
                        errors.Add(prefix + "overdelivery cannot be negative.");
                }
            return errors;
        }

        private static void CheckText(List<string> errors, string label, string value, int max, bool required)
        {
            string text = Clean(value);
            if (required && text.Length == 0) errors.Add(label + " is required.");
            if (text.Length > max) errors.Add(label + " exceeds " + max + " characters.");
        }

        public static Dictionary<string, object> Payload(OrderDraft order)
        {
            List<string> errors = Validate(order);
            if (errors.Count != 0) throw new InvalidDataException(String.Join(Environment.NewLine, errors));
            var header = Keys(order);
            bool inbound = IsInbound(order);
            foreach (HeaderField field in FieldsFor(order)) Add(header, field.Key, order.Value(field.Key));
            if (inbound)
            {
                header["PlannedReceiptPeriodStart"] = order.ShipDateUtc + "T00:00:00Z";
                header["PlannedReceiptPeriodEnd"] = order.DeliveryDateUtc + "T23:59:59Z";
            }
            else
            {
                header["ReservationAtImportPolicy"] = order.ReservationPolicy;
                header["RequestedShippingPeriodStart"] = order.ShipDateUtc + "T00:00:00Z";
                header["RequestedShippingPeriodEnd"] = order.ShipDateUtc + "T23:59:59Z";
                header["RequestedDeliveryPeriodStart"] = order.ShipDateUtc + "T00:00:00Z";
                header["RequestedDeliveryPeriodEnd"] = order.DeliveryDateUtc + "T23:59:59Z";
            }
            var lines = new List<Dictionary<string, object>>();
            for (int i = 0; i < order.Lines.Count; i++)
            {
                OrderLine line = order.Lines[i];
                var row = Keys(order);
                row["OrderLineNumber"] = i + 1;
                Add(row, "ItemNumber", line.ItemNumber);
                if (!inbound) Add(row, "ItemDescription", line.ItemDescription);
                row[inbound ? "ExpectedQuantity" : "OrderedQuantity"] = line.OrderedQuantity;
                Add(row, inbound ? "ExpectedUnitSymbol" : "OrderedUnitSymbol", line.OrderedUnitSymbol);
                Add(row, inbound ? "ExpectedInventoryStatus" : "OrderedInventoryStatusId", line.OrderedInventoryStatusId);
                Add(row, "ItemBatchNumber", line.ItemBatchNumber);
                Add(row, "ItemSerialNumber", line.ItemSerialNumber);
                Add(row, "SourceSystemInventoryOwnerId", line.SourceSystemInventoryOwnerId);
                Add(row, "ProductConfigurationId", line.ProductConfigurationId);
                Add(row, "ProductSizeId", line.ProductSizeId);
                Add(row, "ProductColorId", line.ProductColorId);
                Add(row, "ProductStyleId", line.ProductStyleId);
                Add(row, "ProductVersionId", line.ProductVersionId);
                Add(row, inbound ? "ConsignerReference" : "ConsigneeReference", line.ConsigneeReference);
                if (inbound)
                {
                    Add(row, "CrossDockSourceId", line.CrossDockSourceId);
                    Add(row, "ConsignerItemNumber", line.ConsignerItemNumber);
                }
                row["UnderdeliveryPercentage"] = line.UnderdeliveryPercentage;
                row["OverdeliveryPercentage"] = line.OverdeliveryPercentage;
                lines.Add(row);
            }
            return new Dictionary<string, object>
            {
                { "SchemaVersion", 1 },
                { "DeliveryStatus", "LocalOnlyNotSent" },
                { "EnvironmentUrl", EnvironmentUrl },
                { "HeaderEntitySet", inbound ? "InboundShipmentOrderMessages" : "OutboundShipmentOrderMessages" },
                { "LineEntitySet", inbound ? "InboundShipmentOrderLineMessages" : "OutboundShipmentOrderLineMessages" },
                { "Header", header },
                { "Lines", lines },
                { "Notice", "Offline preview only. Not an OData batch request. No D365 submission, queueing, reservation, release, or shipment has occurred." }
            };
        }

        private static Dictionary<string, object> Keys(OrderDraft order)
        {
            return new Dictionary<string, object>
            {
                { "dataAreaId", order.Company }, { "SourceSystemId", order.SourceSystemId },
                { "OrderNumber", Clean(order.Value("OrderNumber")) }, { "MessageId", order.MessageId }
            };
        }

        private static void Add(Dictionary<string, object> target, string key, string value)
        {
            if (Clean(value).Length != 0) target[key] = Clean(value);
        }
    }
}
