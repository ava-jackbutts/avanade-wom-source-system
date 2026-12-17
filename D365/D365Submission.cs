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
    internal static class D365Submission
    {
        private const string Source = "EXT";

        internal static Dictionary<string, object> Payload(OrderDraft order)
        {
            if (!OrderRules.IsInbound(order) && order.ReservationPolicy != "DelayReservation")
                throw new InvalidOperationException("Test submission requires DelayReservation.");
            var envelope = OrderRules.Payload(order);
            envelope["DeliveryStatus"] = "ReviewBeforeDostSubmission";
            envelope["Notice"] = "Review only. The header and lines are submitted separately, followed by Complete.";
            return envelope;
        }

        private static string Literal(string value) { return "'" + value.Replace("'", "''") + "'"; }
        private static string Query(string entity, string filter)
        {
            return "/data/" + entity + "?cross-company=true&$top=2&$filter=" + Uri.EscapeDataString(filter);
        }

        private static object[] Rows(string json)
        {
            var data = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            object value;
            if (data == null || !data.TryGetValue("value", out value) || !(value is object[]))
                throw new InvalidOperationException("D365 returned an unexpected response. Submission stopped.");
            return (object[])value;
        }

        internal static string Submit(OrderDraft order, ID365Transport transport, string root)
        {
            var envelope = Payload(order);
            var header = (Dictionary<string, object>)envelope["Header"];
            var lines = (List<Dictionary<string, object>>)envelope["Lines"];
            string orderNumber = (string)header["OrderNumber"];
            string direction = OrderRules.IsInbound(order) ? "Inbound" : "Outbound";
            string messages = direction + "ShipmentOrderMessages";
            string lineMessages = direction + "ShipmentOrderLineMessages";
            string headers = direction + "ShipmentOrderHeaders";
            string baseFilter = "dataAreaId eq " + Literal(order.Company.ToLowerInvariant()) + " and SourceSystemId eq 'EXT'";

            if (Rows(transport.Get(Query("WarehouseIntegrationSourceSystems", baseFilter))).Length != 1)
                throw new InvalidOperationException(order.Company + " source system EXT was not found or is not uniquely visible. No order was submitted.");
            foreach (var line in lines)
                if (Rows(transport.Get(Query("WarehouseIntegrationSourceSystemItems",
                    baseFilter + " and SourceSystemItemNumber eq " + Literal((string)line["ItemNumber"])))).Length != 1)
                    throw new InvalidOperationException("A " + order.Company + " source-system item mapping is missing or not uniquely visible: " +
                        line["ItemNumber"] + ". No order was submitted.");
            if (Rows(transport.Get(Query(messages,
                baseFilter + " and OrderNumber eq " + Literal(orderNumber)))).Length != 0)
                throw new InvalidOperationException("A " + order.Company + " message already exists for this source order number. No order was submitted.");
            if (Rows(transport.Get(Query(headers,
                baseFilter + " and SourceSystemOrderNumber eq " + Literal(orderNumber)))).Length != 0)
                throw new InvalidOperationException("A " + order.Company + " order already exists for this source order number. No order was submitted.");

            string folder = Path.Combine(root, OrderRules.IsInbound(order) ? "InboundDostSubmissionAttempts" : "DostSubmissionAttempts");
            Directory.CreateDirectory(folder);
            string hash;
            using (var sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(
                    OrderRules.EnvironmentUrl + "|" + order.Company + "|EXT|" + orderNumber.ToUpperInvariant()))).Replace("-", "");
            string marker = Path.Combine(folder, hash + ".json");
            using (var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(LocalStore.Json(envelope));
                writer.Flush();
                stream.Flush(true);
            }

            string stage = "creating the header";
            try
            {
                transport.Post("/data/" + messages, LocalStore.Json(header));
                for (int i = 0; i < lines.Count; i++)
                {
                    stage = "creating line " + (i + 1);
                    transport.Post("/data/" + lineMessages, LocalStore.Json(lines[i]));
                }
                stage = "completing the message";
                string key = "MessageId=" + Uri.EscapeDataString(Literal(order.MessageId)) + ",dataAreaId=" +
                    Uri.EscapeDataString(Literal(order.Company)) + ",SourceSystemId=" + Uri.EscapeDataString(Literal(Source)) +
                    ",OrderNumber=" + Uri.EscapeDataString(Literal(orderNumber));
                string action = "/data/" + messages + "(" + key + ")/Microsoft.Dynamics.DataEntities.Complete?cross-company=true";
                transport.Post(action, null);
                stage = "checking processing status";
                object[] rows = Rows(transport.Get(Query(messages,
                    baseFilter + " and OrderNumber eq " + Literal(orderNumber) + " and MessageId eq " + Literal(order.MessageId))));
                var row = rows.Length == 1 ? rows[0] as Dictionary<string, object> : null;
                object status;
                if (row == null || !row.TryGetValue("ProcessingStatus", out status) || !(status is string))
                    return "Complete was acknowledged, but processing status could not be verified. Check D365. Attempt: " + marker;
                return "Complete was acknowledged. D365 message status: " + status +
                    ". Accepted means the message was processed; other statuses require D365 review. Attempt: " + marker;
            }
            catch (WebException ex)
            {
                throw new InvalidOperationException("Submission stopped while " + stage + ". Outcome may be unknown; " +
                    "do not retry until D365 is reconciled. " + Probe.NetworkError(ex, "D365 request") +
                    " Attempt: " + marker, ex);
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException("Submission stopped while " + stage + ". Outcome may be unknown; " +
                    "do not retry until D365 is reconciled. Attempt: " + marker, ex);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException("Submission stopped while " + stage + ". Outcome may be unknown; " +
                    "do not retry until D365 is reconciled. Attempt: " + marker + " " + ex.Message, ex);
            }
        }
    }
}
