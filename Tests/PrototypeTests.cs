using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Ava.WarehouseSource.ConnectionTest;

namespace Ava.WarehouseSource
{
    internal static partial class PrototypeTests
    {
        internal static OrderDraft ValidOrder()
        {
            var order = new OrderDraft();
            order.Header["OrderNumber"] = "TEST-001";
            order.Header["ShipFromWarehouseId"] = "DEMO";
            order.Header["ConsigneeAccountNumber"] = "DEMO";
            order.Header["ConsigneeName"] = "Fictional Customer";
            order.Header["ReceiverName"] = "Fictional Warehouse";
            order.Header["ReceiverStreet"] = "123 Demo Street";
            order.Header["ReceiverCity"] = "Indianapolis";
            order.Header["ReceiverCountryRegionId"] = "USA";
            order.Header["ConsigneeCountryRegionId"] = "USA";
            order.Header["ReceiverState"] = "IN";
            order.Header["ReceiverZipCode"] = "46201";
            order.Lines.Add(new OrderLine { ItemNumber = "TEST-SKU", OrderedQuantity = 12 });
            return order;
        }

        internal static int Run(string reportPath)
        {
            ConnectionSettings testConnection = ConnectionSettings.Create("https://example.invalid", "ACME",
                Guid.Empty.ToString("D"), Guid.Empty.ToString("D"), Vault.CredentialPrefix + "test");
            ConnectionSettings.SetCurrent(testConnection);
            var report = new StringBuilder();
            int failed = 0;
            string root = Path.Combine(Path.GetTempPath(), "AvaWarehouseSourceTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Test(report, ref failed, "A fresh application requires a connection and starts without products", delegate
                {
                    try
                    {
                        ConnectionSettings.SetCurrent(ConnectionSettings.Defaults());
                        var draft = new OrderDraft();
                        Assert(String.IsNullOrEmpty(draft.Company) && String.IsNullOrEmpty(draft.EnvironmentUrl) &&
                            String.IsNullOrEmpty(draft.Value("ShipFromWarehouseId")) &&
                            String.IsNullOrEmpty(draft.Value("ReceiverCountryRegionId")) &&
                            String.IsNullOrEmpty(draft.Value("ConsigneeCountryRegionId")),
                            "Fresh draft assumes a target, warehouse or country.");
                        Assert(OrderRules.Validate(draft).Count > 0 &&
                            ItemCatalogStore.LoadOrCreate(Path.Combine(root, "unconfigured")).Items.Count == 0,
                            "Unconfigured application allowed ordering or contained products.");
                    }
                    finally { ConnectionSettings.SetCurrent(testConnection); }
                });
                Test(report, ref failed, "US state choices contain exactly the 50 states", delegate
                {
                    string[] expected = ("AL AK AZ AR CA CO CT DE FL GA HI ID IL IN IA KS KY LA ME MD " +
                        "MA MI MN MS MO MT NE NV NH NJ NM NY NC ND OH OK OR PA RI SC SD TN TX UT VT VA WA WV WI WY").Split(' ');
                    var states = new HashSet<string>(OrderRules.UsStates, StringComparer.Ordinal);
                    Assert(OrderRules.UsStates.Length == 50 && states.SetEquals(expected),
                        "The US state list is incomplete or contains unsupported codes.");
                });
                Test(report, ref failed, "First-run UI guides connection setup and unlocks after configuration", delegate
                {
                    try
                    {
                        ConnectionSettings.SetCurrent(ConnectionSettings.Defaults());
                        using (var form = new MainForm(Path.Combine(root, "first-run-ui"), delegate { return Probe.Success; }))
                        {
                            form.Show();
                            form.Size = form.MinimumSize;
                            Application.DoEvents();
                            form.VerifyFirstRunUi();
                            form.Close();
                        }
                    }
                    finally { ConnectionSettings.SetCurrent(testConnection); }
                });
                Test(report, ref failed, "Connection editor tests entered or saved credentials without saving settings", delegate
                {
                    string target = Vault.CredentialPrefix + Guid.NewGuid().ToString("N");
                    string tenant = Guid.NewGuid().ToString("D"), client = Guid.NewGuid().ToString("D");
                    Vault.Write(target, "saved-test-secret");
                    try
                    {
                        var saved = ConnectionSettings.Create("https://saved.invalid", "ACME", tenant, client, target);
                        ConnectionSettings.SetCurrent(saved);
                        ConnectionSettings tested = null;
                        string testedSecret = null;
                        using (var form = new ConnectionSettingsForm(root, delegate { return true; },
                            delegate(ConnectionSettings settings, string value)
                            {
                                tested = settings;
                                testedSecret = value;
                                return Probe.Success;
                            }))
                        {
                            form.Show();
                            Application.DoEvents();
                            var button = (AntdUI.Button)form.Controls.Find("testConnectionButton", true)[0];
                            var result = (Label)form.Controls.Find("connectionTestResult", true)[0];
                            Assert(button.Text == "Test connection" && button.Parent ==
                                form.Controls.Find("saveConnectionButton", true)[0].Parent, "Test button is not beside save.");
                            Assert(button.Parent.ClientRectangle.Contains(button.Bounds) &&
                                button.Parent.ClientRectangle.Contains(form.Controls.Find("saveConnectionButton", true)[0].Bounds),
                                "Connection buttons are clipped at the minimum window size: " + button.Bounds +
                                " / " + form.Controls.Find("saveConnectionButton", true)[0].Bounds +
                                " in " + button.Parent.ClientRectangle + ".");
                            button.PerformClick();
                            WaitForTest(button);
                            Assert(tested != null, "Connection test was not invoked. Result: " + result.Text);
                            Assert(result.Text == Probe.Success && testedSecret == "saved-test-secret" &&
                                tested.EnvironmentUrl == saved.EnvironmentUrl && ConnectionSettings.Current == saved,
                                "Testing saved credentials used the wrong settings or saved changes.");
                            ((TextBox)form.Controls.Find("environmentUrl", true)[0]).Text = "https://new.invalid";
                            ((TextBox)form.Controls.Find("company", true)[0]).Text = "BETA";
                            ((TextBox)form.Controls.Find("tenant", true)[0]).Text = "Example.OnMicrosoft.com";
                            ((TextBox)form.Controls.Find("secret", true)[0]).Text = "entered-test-secret";
                            Assert(result.Text != Probe.Success, "Editing settings left a stale success result.");
                            button.PerformClick();
                            WaitForTest(button);
                            Assert(result.Text == Probe.Success && testedSecret == "entered-test-secret" &&
                                tested.EnvironmentUrl == "https://new.invalid" && tested.Company == "BETA" &&
                                tested.TenantId == "example.onmicrosoft.com" &&
                                ConnectionSettings.Current == saved && Vault.Read(target) == "saved-test-secret",
                                "Test did not use unsaved values or changed the saved connection.");
                            ((TextBox)form.Controls.Find("environmentUrl", true)[0]).Text = "http://insecure.invalid";
                            tested = null;
                            button.PerformClick();
                            Assert(tested == null && result.Text.Contains("HTTPS"), "Invalid URL was tested.");
                            ((TextBox)form.Controls.Find("environmentUrl", true)[0]).Text = "https://new.invalid";
                            ((TextBox)form.Controls.Find("tenant", true)[0]).Text = Guid.NewGuid().ToString("D");
                            ((TextBox)form.Controls.Find("secret", true)[0]).Text = "";
                            button.PerformClick();
                            WaitForTest(button);
                            Assert(result.Text.Contains("No secret saved") && tested == null,
                                "A missing saved credential was not reported.");
                            form.Close();
                        }
                    }
                    finally
                    {
                        ConnectionSettings.SetCurrent(testConnection);
                        Vault.Delete(target);
                    }
                });
                Test(report, ref failed, "Tenant domains and GUIDs are validated and saved safely", delegate
                {
                    string client = Guid.NewGuid().ToString("D");
                    string tenantGuid = Guid.NewGuid().ToString("D");
                    Assert(ConnectionSettings.NormalizeTenant(tenantGuid.ToUpperInvariant()) == tenantGuid &&
                        ConnectionSettings.NormalizeTenant(" Example.OnMicrosoft.com ") == "example.onmicrosoft.com" &&
                        Probe.TokenUrl("Example.OnMicrosoft.com") ==
                            "https://login.microsoftonline.com/example.onmicrosoft.com/oauth2/v2.0/token",
                        "Tenant identity or token URL normalization failed.");
                    foreach (string invalid in new[] { "", "common", "https://example.onmicrosoft.com",
                        "example.onmicrosoft.com/path", "example.onmicrosoft.com?x=1", "example.onmicrosoft.com:443",
                        "a..com", "-invalid.example", "127.0.0.1" })
                    {
                        bool rejected = false;
                        try { ConnectionSettings.NormalizeTenant(invalid); }
                        catch (ArgumentException) { rejected = true; }
                        Assert(rejected, "Unsafe tenant was accepted: " + invalid);
                    }
                    string path = Path.Combine(root, "domain-connection.json");
                    string catalogRoot = Path.Combine(root, "domain-catalog");
                    ConnectionSettings settings = null;
                    try
                    {
                        ItemCatalog catalog;
                        settings = ConnectionManager.Save("https://example.invalid", "ACME",
                            "Example.OnMicrosoft.com", client, "temporary-domain-secret", catalogRoot, path, out catalog);
                        var loaded = ConnectionSettings.Load(path);
                        ConnectionSettings.SetCurrent(loaded);
                        Assert(loaded.TenantId == "example.onmicrosoft.com" &&
                            Vault.TargetFor("example.onmicrosoft.com", client) == settings.CredentialTarget &&
                            !ConnectionManager.HasChanges("https://example.invalid", "ACME", "EXAMPLE.ONMICROSOFT.COM", client, ""),
                            "Saved domain connection did not round-trip or preserve its credential.");
                        ItemCatalog unchanged;
                        ConnectionSettings savedAgain = ConnectionManager.Save("https://example.invalid", "ACME",
                            "example.onmicrosoft.com", client, "", catalogRoot, path, out unchanged);
                        Assert(savedAgain.CredentialTarget == settings.CredentialTarget &&
                            Vault.Read(savedAgain.CredentialTarget) == "temporary-domain-secret",
                            "Saving an unchanged domain lost the credential.");
                        string selectedTenant, selectedClient;
                        bool multiple;
                        Assert(Vault.SelectLegacyIds(new[] { Vault.LegacyCredentialPrefix + "example.onmicrosoft.com." + client },
                            out selectedTenant, out selectedClient, out multiple) &&
                            selectedTenant == "example.onmicrosoft.com" && selectedClient == client && !multiple,
                            "Domain-based helper credential was not found.");
                    }
                    finally
                    {
                        ConnectionSettings.SetCurrent(testConnection);
                        if (settings != null) Vault.Delete(settings.CredentialTarget);
                    }
                });
                Test(report, ref failed, "Valid order maps exact message keys, numeric quantities and UTC windows", delegate
                {
                    OrderDraft order = ValidOrder();
                    order.Lines[0].ItemBatchNumber = "LOT-1";
                    order.Lines[0].SourceSystemInventoryOwnerId = "OWNER";
                    order.Lines[0].ProductSizeId = "L";
                    var payload = OrderRules.Payload(order);
                    var header = (Dictionary<string, object>)payload["Header"];
                    var lines = (List<Dictionary<string, object>>)payload["Lines"];
                    Assert((string)payload["DeliveryStatus"] == "LocalOnlyNotSent", "Missing offline marker.");
                    Assert((string)payload["HeaderEntitySet"] == "OutboundShipmentOrderMessages", "Wrong header entity.");
                    Assert((string)payload["LineEntitySet"] == "OutboundShipmentOrderLineMessages", "Wrong line entity.");
                    Assert((string)header["dataAreaId"] == "ACME" && (string)header["SourceSystemId"] == "EXT", "Wrong target.");
                    Assert(!header.ContainsKey("ProcessingStatus"), "Read-only processing status must not be sent.");
                    Assert(!header.ContainsKey("ShippingCarrierId"), "Blank optional fields must be omitted.");
                    Assert((string)header["RequestedShippingPeriodStart"] == order.ShipDateUtc + "T00:00:00Z", "Wrong UTC date.");
                    Assert((string)header["ConsigneeCountryRegionId"] == "USA", "Consignee country is missing.");
                    Assert((string)header["RequestedDeliveryPeriodEnd"] == order.DeliveryDateUtc + "T23:59:59Z", "Wrong delivery window.");
                    Assert((string)lines[0]["MessageId"] == order.MessageId &&
                        (string)lines[0]["OrderNumber"] == order.Value("OrderNumber"), "Header/line keys differ.");
                    Assert((decimal)lines[0]["OrderedQuantity"] == 12 && (int)lines[0]["OrderLineNumber"] == 1, "Wrong quantity/line.");
                    Assert((string)lines[0]["SourceSystemInventoryOwnerId"] == "OWNER" &&
                        (string)lines[0]["ProductSizeId"] == "L", "Optional dimensions were lost.");
                    var parsed = new JavaScriptSerializer().DeserializeObject(LocalStore.Json(payload));
                    Assert(parsed != null, "Export isn't valid JSON.");
                });
                Test(report, ref failed, "Incomplete orders and malformed lines cannot export", delegate
                {
                    var order = new OrderDraft();
                    Assert(OrderRules.Validate(order).Count > 0, "Empty order passed.");
                    RejectPayload(order);
                    order = ValidOrder();
                    order.Lines[0].OrderedQuantity = 0;
                    RejectPayload(order);
                    order.Lines[0].OrderedQuantity = -1;
                    RejectPayload(order);
                    order.Lines[0].OrderedQuantity = 1.5m;
                    RejectPayload(order);
                    order.Lines[0].OrderedQuantity = 1;
                    order.Lines[0].OrderedUnitSymbol = "UN";
                    RejectPayload(order);
                    order.Lines[0].OrderedUnitSymbol = "EA";
                    order.Lines[0].UnderdeliveryPercentage = 101;
                    RejectPayload(order);
                    order.Lines[0].UnderdeliveryPercentage = 0;
                    order.Lines[0].OverdeliveryPercentage = -1;
                    RejectPayload(order);
                    order.Lines[0].OverdeliveryPercentage = 0;
                    order.Header["ConsigneeCountryRegionId"] = "";
                    RejectPayload(order);
                });
                Test(report, ref failed, "Header lengths, date ordering, carrier dependencies and target are enforced", delegate
                {
                    OrderDraft order = ValidOrder();
                    order.Header["OrderNumber"] = new String('x', 21);
                    RejectPayload(order);
                    order.Header["OrderNumber"] = "TEST-001";
                    order.DeliveryDateUtc = "2000-01-01";
                    RejectPayload(order);
                    order.DeliveryDateUtc = order.ShipDateUtc;
                    order.Header["ShippingCarrierServiceId"] = "GROUND";
                    RejectPayload(order);
                    order.Header["ShippingCarrierId"] = "DEMO";
                    Assert(OrderRules.Validate(order).Count == 0, "Valid carrier/date rejected.");
                    order.Company = "USMF";
                    RejectPayload(order);
                });
                Test(report, ref failed, "Drafts round-trip, retain message IDs, replace atomically and allow incomplete work", delegate
                {
                    OrderDraft order = ValidOrder();
                    string path = Path.Combine(root, "draft.json");
                    order.Header["ReceiverStreet"] = "Demo \"quoted\" address\nSecond line \\ test";
                    LocalStore.SaveDraft(path, order);
                    OrderDraft loaded = LocalStore.LoadDraft(path);
                    Assert(loaded.MessageId == order.MessageId, "Message ID changed.");
                    Assert(loaded.Value("ReceiverStreet") == order.Value("ReceiverStreet"), "Escaped address changed.");
                    Assert(loaded.Lines[0].OrderedQuantity == 12, "Quantity changed.");
                    loaded.Header["ConsigneeName"] = "";
                    LocalStore.SaveDraft(path, loaded);
                    Assert(LocalStore.LoadDraft(path).Value("ConsigneeName") == "", "Incomplete draft cannot be saved.");
                    Assert(Directory.GetFiles(root, "*.tmp").Length == 0, "Atomic-write temporary file leaked.");
                    order.Company = "OTHER";
                    LocalStore.SaveDraft(path, order);
                    OrderDraft legacy = LocalStore.LoadDraft(path);
                    Assert(legacy.Company == "OTHER", "Different-target draft was silently retargeted.");
                    RejectPayload(legacy);
                    legacy.Company = OrderRules.Company;
                    Assert((string)((Dictionary<string, object>)OrderRules.Payload(legacy)["Header"])["dataAreaId"] == "ACME",
                        "Explicitly retargeted draft has the wrong company.");
                });
                Test(report, ref failed, "Outbox is immutable and duplicate order IDs are rejected case-insensitively", delegate
                {
                    OrderDraft order = ValidOrder();
                    string path = LocalStore.Export(order, root);
                    string original = File.ReadAllText(path);
                    order.Header["OrderNumber"] = " test-001 ";
                    order.MessageId = Guid.NewGuid().ToString("D");
                    bool rejected = false;
                    try { LocalStore.Export(order, root); }
                    catch (IOException) { rejected = true; }
                    Assert(rejected, "Duplicate export was accepted.");
                    Assert(File.ReadAllText(path) == original, "Existing outbox file changed.");
                    Assert(Directory.GetFiles(Path.Combine(root, "Outbox")).Length == 1, "Unexpected extra export.");
                    bool exportRejectedAsDraft = false;
                    try { LocalStore.LoadDraft(path); }
                    catch (InvalidDataException) { exportRejectedAsDraft = true; }
                    Assert(exportRejectedAsDraft, "Outbox export accepted as editable draft.");
                });
                Test(report, ref failed, "Malformed, foreign and unsupported drafts are rejected", delegate
                {
                    string path = Path.Combine(root, "invalid.json");
                    File.WriteAllText(path, "{}");
                    bool rejected = false;
                    try { LocalStore.LoadDraft(path); }
                    catch (InvalidDataException) { rejected = true; }
                    Assert(rejected, "Arbitrary JSON accepted.");
                    OrderDraft order = ValidOrder();
                    order.SchemaVersion = 2;
                    LocalStore.SaveDraft(path, order);
                    rejected = false;
                    try { LocalStore.LoadDraft(path); }
                    catch (InvalidDataException) { rejected = true; }
                    Assert(rejected, "Unsupported version accepted.");
                });
                Test(report, ref failed, "Payload numbers remain JSON numbers under non-English culture", delegate
                {
                    CultureInfo previous = System.Threading.Thread.CurrentThread.CurrentCulture;
                    try
                    {
                        System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                        OrderDraft order = ValidOrder();
                        order.Lines[0].UnderdeliveryPercentage = 2.5m;
                        string json = LocalStore.Json(OrderRules.Payload(order));
                        Assert(json.Contains("\"UnderdeliveryPercentage\": 2.5"), "Culture changed numeric payload.");
                        new JavaScriptSerializer().DeserializeObject(json);
                    }
                    finally { System.Threading.Thread.CurrentThread.CurrentCulture = previous; }
                });
                Test(report, ref failed, "Inbound drafts, payloads and outbox preserve direction and inbound fields", delegate
                {
                    var order = new OrderDraft { Direction = "Inbound" };
                    order.Header["OrderNumber"] = "TEST-001";
                    order.Header["OrderType"] = "PO";
                    order.Header["ReceivingWarehouseId"] = "DEMO";
                    order.Header["SourceDocumentOrderNumber"] = "PURCHASE-1";
                    order.Header["ConsignerName"] = "Fictional supplier";
                    order.Header["SenderCity"] = "Example";
                    order.Lines.Add(new OrderLine { ItemNumber = "TEST-SKU", OrderedQuantity = 12,
                        ConsignerItemNumber = "SUPPLIER-SKU", CrossDockSourceId = "CROSS" });
                    string path = Path.Combine(root, "inbound-draft.json");
                    LocalStore.SaveDraft(path, order);
                    order = LocalStore.LoadDraft(path);
                    var payload = OrderRules.Payload(order);
                    var header = (Dictionary<string, object>)payload["Header"];
                    var line = ((List<Dictionary<string, object>>)payload["Lines"])[0];
                    Assert(order.Direction == "Inbound" && (string)payload["HeaderEntitySet"] == "InboundShipmentOrderMessages" &&
                        (string)payload["LineEntitySet"] == "InboundShipmentOrderLineMessages", "Inbound draft or entities lost direction.");
                    Assert((string)header["SourceDocumentOrderNumber"] == "PURCHASE-1" &&
                        (string)header["ReceivingWarehouseId"] == "DEMO" &&
                        (string)header["PlannedReceiptPeriodStart"] == order.ShipDateUtc + "T00:00:00Z" &&
                        !header.ContainsKey("ReservationAtImportPolicy"), "Inbound header mapping is incorrect.");
                    Assert((decimal)line["ExpectedQuantity"] == 12 && (string)line["ExpectedUnitSymbol"] == "EA" &&
                        (string)line["ConsignerItemNumber"] == "SUPPLIER-SKU" &&
                        !line.ContainsKey("OrderedQuantity") && !line.ContainsKey("ItemDescription"), "Inbound line mapping is incorrect.");
                    string export = LocalStore.Export(order, root);
                    Assert(Path.GetDirectoryName(export) == Path.Combine(root, "InboundOutbox") &&
                        Directory.GetFiles(Path.Combine(root, "Outbox"), "*.json").Length == 1,
                        "Inbound export collided with the outbound outbox.");
                    bool rejected = false;
                    try { LocalStore.Export(order, root); } catch (IOException) { rejected = true; }
                    Assert(rejected, "Duplicate inbound export accepted.");
                    order.Header["ReceivingWarehouseId"] = "";
                    RejectPayload(order);
                });
                Test(report, ref failed, "Inbound submission preflights and records attempts independently", delegate
                {
                    var order = new OrderDraft { Direction = "Inbound" };
                    order.Header["OrderType"] = "PO";
                    order.Header["ReceivingWarehouseId"] = "DEMO";
                    order.Header["OrderNumber"] = "TEST-001";
                    order.Lines.Add(new OrderLine { ItemNumber = "TEST-SKU" });
                    var missing = new FakeD365Transport { MissingMapping = true };
                    bool rejected = false;
                    try { D365Submission.Submit(order, missing, root); } catch (InvalidOperationException) { rejected = true; }
                    Assert(rejected && missing.Posts.Count == 0, "Inbound missing mapping did not stop submission.");
                    var existing = new FakeD365Transport { ExistingOrder = true };
                    rejected = false;
                    try { D365Submission.Submit(order, existing, root); } catch (InvalidOperationException) { rejected = true; }
                    Assert(rejected && existing.Posts.Count == 0, "Existing inbound order did not stop submission.");
                    var transport = new FakeD365Transport();
                    string status = D365Submission.Submit(order, transport, root);
                    Assert(status.Contains("Received") && transport.Posts.Count == 3 &&
                        transport.Posts[0] == "/data/InboundShipmentOrderMessages" &&
                        transport.Posts[1] == "/data/InboundShipmentOrderLineMessages" &&
                        transport.Posts[2].Contains("/data/InboundShipmentOrderMessages(") &&
                        transport.Gets.Exists(delegate(string path) { return path.Contains("InboundShipmentOrderHeaders"); }),
                        "Inbound submission used incorrect endpoints.");
                    rejected = false;
                    try { D365Submission.Submit(order, new FakeD365Transport(), root); } catch (IOException) { rejected = true; }
                    Assert(rejected, "Duplicate inbound submission accepted.");
                    order.Header["OrderNumber"] = "INBOUND-LINE-FAIL";
                    var failedTransport = new FakeD365Transport { FailLine = true };
                    rejected = false;
                    try { D365Submission.Submit(order, failedTransport, root); }
                    catch (InvalidOperationException ex) { rejected = ex.Message.Contains("do not retry"); }
                    Assert(rejected && failedTransport.Posts.Count == 2, "Inbound line failure did not stop completion.");
                    rejected = false;
                    try { D365Submission.Submit(order, new FakeD365Transport(), root); } catch (IOException) { rejected = true; }
                    Assert(rejected, "Failed inbound attempt was not retained.");
                });
                Test(report, ref failed, "Legacy outbound drafts remain readable without a direction field", delegate
                {
                    string path = Path.Combine(root, "legacy-outbound.json");
                    string json = LocalStore.Json(ValidOrder()).Replace("\"Direction\": \"Outbound\",", "");
                    File.WriteAllText(path, json);
                    Assert(LocalStore.LoadDraft(path).Direction == "Outbound", "Legacy draft did not default to outbound.");
                });
                Test(report, ref failed, "Inbound desktop form binds inbound order fields", delegate
                {
                    string uiRoot = Path.Combine(root, "inbound-ui");
                    var uiCatalog = ItemCatalogStore.Empty();
                    uiCatalog.Items.Add("TEST-SKU");
                    ItemCatalogStore.Save(uiRoot, uiCatalog);
                    using (var form = new MainForm(uiRoot, delegate { return Probe.Success; }, "Inbound"))
                    {
                        form.CaptureGridErrorsForTest = true;
                        form.Show();
                        Application.DoEvents();
                        form.VerifyInboundUi();
                        Application.DoEvents();
                        Assert(form.GridErrorForTest == null, "Inbound grid error: " + form.GridErrorForTest);
                        form.Close();
                    }
                });
                Test(report, ref failed, "Application windows use the embedded icon", delegate
                {
                    using (var expected = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                    using (var menu = new StartForm())
                    using (var order = new MainForm(Path.Combine(root, "icon-ui"), delegate { return Probe.Success; }))
                    using (var editor = new ConnectionSettingsForm(root, delegate { return true; }))
                    using (var refresh = new ItemSyncForm(root))
                    using (var submission = new D365SubmissionForm(ValidOrder()))
                    using (var helper = new ConnectionForm())
                    {
                        Assert(expected != null &&
                            IconsMatch(expected, menu.Icon) && IconsMatch(expected, order.Icon) &&
                            IconsMatch(expected, editor.Icon) && IconsMatch(expected, refresh.Icon) &&
                            IconsMatch(expected, submission.Icon) && IconsMatch(expected, helper.Icon),
                            "An application window does not use the executable icon.");
                    }
                });
                Test(report, ref failed, "Start menu opens each workflow and returns after closing", delegate
                {
                    string selected = null;
                    using (var menu = new StartForm(delegate(string direction)
                        {
                            selected = direction;
                            var form = new Form();
                            form.Shown += delegate { form.Close(); };
                            return form;
                        }, delegate { return Probe.Success; }, delegate { }))
                    {
                        menu.Show();
                        WaitForMenuStatus(menu, "Connected");
                        foreach (string direction in new[] { "Outbound", "Inbound" })
                        {
                            var button = menu.Controls.Find(direction + "Choice", true)[0] as AntdUI.Button;
                            selected = null;
                            button.PerformClick();
                            Assert(selected == direction && menu.Visible, "Start menu did not return from " + direction + ".");
                            WaitForMenuStatus(menu, "Connected");
                        }
                        menu.Close();
                    }
                });
                Test(report, ref failed, "Start menu gates workflows and recovers after editing or a failed check", delegate
                {
                    string result = Probe.Success;
                    int opened = 0;
                    try
                    {
                        ConnectionSettings.SetCurrent(ConnectionSettings.Defaults());
                        using (var menu = new StartForm(delegate
                            {
                                opened++;
                                var form = new Form();
                                form.Shown += delegate { form.Close(); };
                                return form;
                            }, delegate { return result; },
                            delegate { ConnectionSettings.SetCurrent(testConnection); }))
                        {
                            menu.Show();
                            menu.Size = menu.MinimumSize;
                            Application.DoEvents();
                            var outbound = (AntdUI.Button)menu.Controls.Find("OutboundChoice", true)[0];
                            var inbound = (AntdUI.Button)menu.Controls.Find("InboundChoice", true)[0];
                            var edit = (AntdUI.Button)menu.Controls.Find("menuEditConnectionButton", true)[0];
                            var status = menu.Controls.Find("menuConnectionStatus", true)[0];
                            Assert(status.Text == "Not configured" && !outbound.Enabled && !inbound.Enabled && edit.Enabled,
                                "Unconfigured menu did not gate the order workflows.");
                            Assert(edit.Text == "Edit D365 connection" &&
                                outbound.Parent.ClientRectangle.Contains(outbound.Bounds) &&
                                inbound.Parent.ClientRectangle.Contains(inbound.Bounds) &&
                                edit.Parent.ClientRectangle.Contains(edit.Bounds),
                                "Start menu controls are missing or clipped.");
                            outbound.PerformClick();
                            inbound.PerformClick();
                            Assert(opened == 0, "An unconfigured workflow opened.");
                            edit.PerformClick();
                            Assert(!outbound.Enabled && !inbound.Enabled, "Checking connection enabled workflows prematurely.");
                            WaitForMenuStatus(menu, "Connected");
                            Assert(outbound.Enabled && inbound.Enabled && edit.Enabled, "Connected menu did not enable workflows.");
                            result = "Read request failed.";
                            menu.RefreshConnection();
                            Assert(!outbound.Enabled && !inbound.Enabled, "Workflows remained enabled while checking.");
                            WaitForMenuStatus(menu, "Disconnected");
                            Assert(!outbound.Enabled && !inbound.Enabled && edit.Enabled,
                                "Disconnected menu did not gate workflows or allow editing.");
                            outbound.PerformClick();
                            inbound.PerformClick();
                            Assert(opened == 0, "A disconnected workflow opened.");
                            result = Probe.Success;
                            menu.RefreshConnection();
                            WaitForMenuStatus(menu, "Connected");
                            Assert(outbound.Enabled && inbound.Enabled, "Workflows did not recover after reconnection.");
                            menu.Close();
                        }
                    }
                    finally { ConnectionSettings.SetCurrent(testConnection); }
                });
                Test(report, ref failed, "Start menu ignores a previous connection's late result", delegate
                {
                    using (var started = new System.Threading.ManualResetEvent(false))
                    using (var release = new System.Threading.ManualResetEvent(false))
                    using (var completed = new System.Threading.ManualResetEvent(false))
                    {
                        try
                        {
                            using (var menu = new StartForm(delegate { return new Form(); },
                                delegate(ConnectionSettings settings)
                                {
                                    if (settings.Company == "ACME")
                                    {
                                        started.Set();
                                        if (!release.WaitOne(5000)) throw new InvalidOperationException("Old probe timed out.");
                                        completed.Set();
                                        return Probe.Success;
                                    }
                                    return "New connection failed.";
                                },
                                delegate
                                {
                                    ConnectionSettings.SetCurrent(ConnectionSettings.Create("https://changed.invalid", "BETA",
                                        Guid.Empty.ToString("D"), Guid.Empty.ToString("D"), Vault.CredentialPrefix + "test"));
                                }))
                            {
                                menu.Show();
                                Application.DoEvents();
                                Assert(started.WaitOne(5000), "Old connection check did not start.");
                                ((AntdUI.Button)menu.Controls.Find("menuEditConnectionButton", true)[0]).PerformClick();
                                WaitForMenuStatus(menu, "Disconnected");
                                release.Set();
                                Assert(completed.WaitOne(5000), "Old connection check did not finish.");
                                DateTime deadline = DateTime.UtcNow.AddMilliseconds(200);
                                while (DateTime.UtcNow < deadline) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                                Assert(menu.Controls.Find("menuConnectionStatus", true)[0].Text == "Disconnected" &&
                                    !menu.Controls.Find("OutboundChoice", true)[0].Enabled &&
                                    !menu.Controls.Find("InboundChoice", true)[0].Enabled,
                                    "An old successful check enabled workflows for a different connection.");
                                menu.Close();
                            }
                        }
                        finally { release.Set(); ConnectionSettings.SetCurrent(testConnection); }
                    }
                });
                Test(report, ref failed, "Preflight stops before writes when setup is missing", delegate
                {
                    var transport = new FakeD365Transport { MissingMapping = true };
                    bool rejected = false;
                    try { D365Submission.Submit(ValidOrder(), transport, root); }
                    catch (InvalidOperationException) { rejected = true; }
                    Assert(rejected && transport.Posts.Count == 0, "Missing mapping did not prevent writes.");
                    transport = new FakeD365Transport { ExistingOrder = true };
                    rejected = false;
                    try { D365Submission.Submit(ValidOrder(), transport, root); }
                    catch (InvalidOperationException) { rejected = true; }
                    Assert(rejected && transport.Posts.Count == 0, "Existing order did not prevent writes.");
                });
                Test(report, ref failed, "Submission orders requests and blocks a local duplicate", delegate
                {
                    var order = ValidOrder();
                    order.Header["OrderNumber"] = "T'&?#";
                    var transport = new FakeD365Transport();
                    string status = D365Submission.Submit(order, transport, root);
                    Assert(status.Contains("Received"), "Processing status missing.");
                    Assert(transport.Posts.Count == 3 && transport.Posts[0].StartsWith("/data/OutboundShipmentOrderMessages") &&
                        transport.Posts[1] == "/data/OutboundShipmentOrderLineMessages" &&
                        transport.Posts[2].Contains("DataEntities.Complete"), "Wrong submission sequence.");
                    Assert(transport.Posts[2].Contains("%26") && transport.Posts[2].Contains("%3F") &&
                        transport.Posts[2].Contains("%23"), "Order key was not safely encoded.");
                    Assert(transport.Bodies[0].Contains("\"dataAreaId\": \"ACME\"") &&
                        transport.Bodies[1].Contains("\"dataAreaId\": \"ACME\""), "Wrong destination.");
                    Assert(order.Company == "ACME", "Submission changed the draft target.");
                    bool rejected = false;
                    try { D365Submission.Submit(order, new FakeD365Transport(), root); }
                    catch (IOException) { rejected = true; }
                    Assert(rejected && transport.Posts.Count == 3, "Duplicate attempt was not blocked.");
                });
                Test(report, ref failed, "Line failure never completes the message", delegate
                {
                    var order = ValidOrder();
                    order.Header["OrderNumber"] = "TEST-LINE-FAIL";
                    var transport = new FakeD365Transport { FailLine = true };
                    bool rejected = false;
                    try { D365Submission.Submit(order, transport, root); }
                    catch (InvalidOperationException ex) { rejected = ex.Message.Contains("do not retry"); }
                    Assert(rejected && transport.Posts.Count == 2, "Line failure failed to stop completion.");
                    bool duplicate = false;
                    try { D365Submission.Submit(order, new FakeD365Transport(), root); }
                    catch (IOException) { duplicate = true; }
                    Assert(duplicate, "Failed attempt was not recorded.");
                });
                Test(report, ref failed, "Item catalog starts empty and persists complete paged mappings", delegate
                {
                    string catalogRoot = Path.Combine(root, "catalog");
                    ItemCatalog seed = ItemCatalogStore.LoadOrCreate(catalogRoot);
                    Assert(seed.Items.Count == 0 && seed.RefreshedUtc == null,
                        "Initial item list is incorrect.");
                    var transport = new FakeItemTransport();
                    ItemCatalog refreshed = ItemCatalogSync.Fetch(transport);
                    Assert(transport.Requests == 2 && refreshed.Items.Count == 2 &&
                        refreshed.Items.Contains("TEST-AVA-001") && refreshed.Items.Contains("TEST-SECOND"),
                        "Paged mappings were not combined.");
                    ItemCatalogStore.Save(catalogRoot, refreshed);
                    ItemCatalog loaded = ItemCatalogStore.LoadOrCreate(catalogRoot);
                    Assert(loaded.Items.Count == 2 && loaded.Items.Contains("TEST-SECOND") &&
                        !String.IsNullOrEmpty(loaded.RefreshedUtc), "Refreshed item list did not persist.");
                });
                Test(report, ref failed, "Failed or unsafe item refresh does not replace the local list", delegate
                {
                    string catalogRoot = Path.Combine(root, "failed-catalog");
                    var initial = ItemCatalogStore.LoadOrCreate(catalogRoot);
                    initial.Items.Add("EXISTING");
                    ItemCatalogStore.Save(catalogRoot, initial);
                    foreach (string response in new[] {
                        "{\"value\":[],\"@odata.nextLink\":\"https://untrusted.invalid/data/WarehouseIntegrationSourceSystemItems\"}",
                        "{\"value\":[],\"@odata.nextLink\":\"?$skiptoken=loop\"}",
                        "{\"value\":[{\"dataAreaId\":\"other\",\"SourceSystemId\":\"EXT\",\"SourceSystemItemNumber\":\"WRONG\"}]}",
                        "{\"unexpected\":[]}" })
                    {
                        bool rejected = false;
                        try { ItemCatalogStore.Save(catalogRoot, ItemCatalogSync.Fetch(new FakeItemTransport { Response = response })); }
                        catch (InvalidOperationException) { rejected = true; }
                        Assert(rejected, "Unsafe or invalid refresh was accepted.");
                        Assert(ItemCatalogStore.LoadOrCreate(catalogRoot).Items[0] == "EXISTING",
                            "Failed refresh changed the saved list.");
                    }
                });
                Test(report, ref failed, "Configured connection preserves draft targets and directs D365 operations", delegate
                {
                    string path = Path.Combine(root, "connection.json");
                    string catalogRoot = Path.Combine(root, "connection-catalog");
                    string secret = "temporary-" + Guid.NewGuid().ToString("N");
                    string tenant = Guid.NewGuid().ToString("D"), client = Guid.NewGuid().ToString("D");
                    OrderDraft oldDraft = ValidOrder();
                    ItemCatalog defaultCatalog = ItemCatalogStore.LoadOrCreate(catalogRoot);
                    defaultCatalog.Items.Add("ORIGINAL-ONLY");
                    ItemCatalogStore.Save(catalogRoot, defaultCatalog);
                    ConnectionSettings settings = null;
                    try
                    {
                        ItemCatalog otherCatalog;
                        settings = ConnectionManager.Save("https://example.operations.dynamics.com/", "usmf",
                            tenant, client, secret, catalogRoot, path, out otherCatalog);
                        Assert(!File.ReadAllText(path).Contains(secret) && Vault.Read(settings.CredentialTarget) == secret,
                            "Secret storage is incorrect.");
                        var loaded = ConnectionSettings.Load(path);
                        Assert(loaded.EnvironmentUrl == "https://example.operations.dynamics.com" && loaded.Company == "USMF" &&
                            loaded.TenantId == tenant && loaded.ClientId == client, "Connection did not round-trip.");
                        Assert(!otherCatalog.Items.Contains("ORIGINAL-ONLY"), "Item lists were shared across targets.");
                        ConnectionSettings.SetCurrent(loaded);
                        Assert(Vault.TargetFor(tenant, client) == settings.CredentialTarget, "Saved secret was not selected.");
                        var syncedCatalog = ItemCatalogStore.Empty();
                        syncedCatalog.Items.Add("SYNCED-USMF");
                        ItemCatalogStore.Save(catalogRoot, syncedCatalog);
                        ItemCatalog unchangedCatalog;
                        var unchanged = ConnectionManager.Save(loaded.EnvironmentUrl, loaded.Company, tenant, client, "",
                            catalogRoot, path, out unchangedCatalog);
                        Assert(unchanged.CredentialTarget == settings.CredentialTarget &&
                            Vault.Read(unchanged.CredentialTarget) == secret &&
                            unchangedCatalog.Items.Contains("SYNCED-USMF"), "Unchanged connection lost its secret or products.");
                        Assert(Uri.UnescapeDataString(Probe.TokenBody(client, "test")).Contains(
                            "scope=https://example.operations.dynamics.com/.default"), "Wrong token resource.");
                        Assert(Probe.Interpret("{\"value\":[{\"dataAreaId\":\"usmf\"}]}") == "Connection successful",
                            "Connection test ignored the configured company.");
                        string draftPath = Path.Combine(root, "old-target-draft.json");
                        LocalStore.SaveDraft(draftPath, oldDraft);
                        OrderDraft reopened = LocalStore.LoadDraft(draftPath);
                        Assert(reopened.Company == "ACME" && reopened.EnvironmentUrl == testConnection.EnvironmentUrl,
                            "A draft was silently retargeted.");
                        RejectPayload(reopened);
                        OrderDraft current = ValidOrder();
                        Assert(current.Company == "USMF" && current.EnvironmentUrl == loaded.EnvironmentUrl,
                            "New draft used the wrong target.");
                        using (var form = new MainForm(Path.Combine(root, "configured-ui"), delegate { return Probe.Success; }))
                        {
                            form.Show();
                            Application.DoEvents();
                            var summary = form.Controls.Find("connectionSummary", true)[0];
                            var target = form.Controls.Find("targetSummary", true)[0];
                            Assert(summary.Text.Contains("USMF") && target.Text.Contains(loaded.EnvironmentUrl),
                                "Main window did not display the configured target.");
                            Assert(form.Controls.Find("editConnectionButton", true).Length == 1,
                                "Connection editor button is missing.");
                            form.Close();
                        }
                        int confirmations = 0;
                        using (var form = new ConnectionSettingsForm(catalogRoot, delegate { confirmations++; return false; }))
                        {
                            form.Show();
                            Application.DoEvents();
                            ((TextBox)form.Controls.Find("environmentUrl", true)[0]).Text = "https://changed.invalid";
                            ((AntdUI.Button)form.Controls.Find("saveConnectionButton", true)[0]).PerformClick();
                            Assert(confirmations == 1 && ConnectionSettings.Current.EnvironmentUrl == loaded.EnvironmentUrl &&
                                ItemCatalogStore.LoadOrCreate(catalogRoot).Items.Contains("SYNCED-USMF"),
                                "Canceling a connection change altered the connection or products.");
                            form.Close();
                        }
                        var itemTransport = new FakeItemTransport { Response =
                            "{\"value\":[{\"dataAreaId\":\"usmf\",\"SourceSystemId\":\"EXT\",\"SourceSystemItemNumber\":\"SKU\"}]}" };
                        Assert(ItemCatalogSync.Fetch(itemTransport).Items.Contains("SKU") &&
                            Uri.UnescapeDataString(itemTransport.LastPath).Contains("dataAreaId eq 'usmf'"),
                            "Item refresh used the wrong company.");
                        var transport = new FakeD365Transport();
                        D365Submission.Submit(current, transport, root);
                        Assert(Uri.UnescapeDataString(transport.Gets[0]).Contains("dataAreaId eq 'usmf'") &&
                            transport.Bodies[0].Contains("\"dataAreaId\": \"USMF\"") &&
                            Uri.UnescapeDataString(transport.Posts[2]).Contains("dataAreaId='USMF'"),
                            "Submission used the wrong company.");
                        Assert(!ConnectionManager.HasChanges(loaded.EnvironmentUrl + "/", "usmf", tenant, client, "") &&
                            ConnectionManager.HasChanges(loaded.EnvironmentUrl, "OTHER", tenant, client, "") &&
                            ConnectionManager.HasChanges("https://other.invalid", "USMF", tenant, client, "") &&
                            ConnectionManager.HasChanges(loaded.EnvironmentUrl, "USMF", Guid.NewGuid().ToString("D"), client, "") &&
                            ConnectionManager.HasChanges(loaded.EnvironmentUrl, "USMF", tenant, client, "replacement"),
                            "Connection change detection is incorrect.");
                        ItemCatalog switchedCatalog;
                        ConnectionManager.Save(loaded.EnvironmentUrl, "OTHER", tenant, client, "",
                            catalogRoot, path, out switchedCatalog);
                        ConnectionSettings.SetCurrent(ConnectionSettings.Load(path));
                        Assert(switchedCatalog.Items.Count == 0 && ItemCatalogStore.LoadOrCreate(catalogRoot).Items.Count == 0,
                            "Changing company did not clear products after restart.");
                        switchedCatalog.Items.Add("OTHER-ITEM");
                        ItemCatalogStore.Save(catalogRoot, switchedCatalog);
                        var returned = ConnectionManager.Save(loaded.EnvironmentUrl, loaded.Company, tenant, client, "",
                            catalogRoot, path, out switchedCatalog);
                        ConnectionSettings.SetCurrent(ConnectionSettings.Load(path));
                        Assert(returned.CatalogGeneration != loaded.CatalogGeneration &&
                            switchedCatalog.Items.Count == 0 && ItemCatalogStore.LoadOrCreate(catalogRoot).Items.Count == 0,
                            "Returning to a previous target reused stale products.");
                        switchedCatalog.Items.Add("PREVIOUS-URL-ITEM");
                        ItemCatalogStore.Save(catalogRoot, switchedCatalog);
                        ConnectionManager.Save("https://another.invalid", "USMF", tenant, client, "",
                            catalogRoot, path, out switchedCatalog);
                        ConnectionSettings.SetCurrent(ConnectionSettings.Load(path));
                        Assert(switchedCatalog.Items.Count == 0 && ItemCatalogStore.LoadOrCreate(catalogRoot).Items.Count == 0,
                            "Changing URL did not clear products after restart.");
                        var nested = ConnectionSettings.Create("https://example.invalid:444/Finance", "USMF", tenant, client,
                            settings.CredentialTarget);
                        ConnectionSettings.SetCurrent(nested);
                        var paged = new FakeItemTransport {
                            Response = "{\"value\":[{\"dataAreaId\":\"usmf\",\"SourceSystemId\":\"EXT\",\"SourceSystemItemNumber\":\"ONE\"}]," +
                                "\"@odata.nextLink\":\"https://example.invalid:444/Finance/data/WarehouseIntegrationSourceSystemItems?$skiptoken=next\"}",
                            SecondResponse = "{\"value\":[{\"dataAreaId\":\"usmf\",\"SourceSystemId\":\"EXT\",\"SourceSystemItemNumber\":\"TWO\"}]}" };
                        Assert(ItemCatalogSync.Fetch(paged).Items.Count == 2 &&
                            paged.LastPath.StartsWith("/data/WarehouseIntegrationSourceSystemItems?"),
                            "Product paging failed for a URL with a port and base path.");
                        paged = new FakeItemTransport {
                            Response = "{\"value\":[],\"@odata.nextLink\":\"https://example.invalid:444/Other/data/WarehouseIntegrationSourceSystemItems?$skiptoken=next\"}" };
                        bool unsafePageRejected = false;
                        try { ItemCatalogSync.Fetch(paged); }
                        catch (InvalidOperationException) { unsafePageRejected = true; }
                        Assert(unsafePageRejected, "Paging escaped the configured environment path.");
                        bool rejected = false;
                        try { ConnectionSettings.NormalizeUrl("http://example.operations.dynamics.com"); }
                        catch (ArgumentException) { rejected = true; }
                        Assert(rejected, "Insecure URL was accepted.");
                        rejected = false;
                        try { ConnectionSettings.NormalizeCompany("USMF' or true"); }
                        catch (ArgumentException) { rejected = true; }
                        Assert(rejected, "Invalid company ID was accepted.");
                    }
                    finally
                    {
                        ConnectionSettings.SetCurrent(testConnection);
                        if (settings != null) Vault.Delete(settings.CredentialTarget);
                    }
                });
                Test(report, ref failed, "Connection status follows checks and ignores stale targets", delegate
                {
                    string probeResult = Probe.Success;
                    using (var form = new MainForm(Path.Combine(root, "monitor-ui"), delegate { return probeResult; }))
                    {
                        form.Show();
                        Application.DoEvents();
                        form.VerifyConnectionIndicator(delegate { probeResult = "Read request failed."; },
                            delegate { probeResult = Probe.Success; });
                        form.Close();
                    }
                });
                Test(report, ref failed, "Desktop form opens; tabs, draft binding and preview work", delegate
                {
                    string uiRoot = Path.Combine(root, "ui-catalog");
                    var uiCatalog = ItemCatalogStore.Empty();
                    uiCatalog.Items.Add("TEST-AVA-001");
                    ItemCatalogStore.Save(uiRoot, uiCatalog);
                    using (var form = new MainForm(uiRoot, delegate { return Probe.Success; }))
                    {
                        form.Show();
                        Application.DoEvents();
                        form.VerifyUi();
                        Application.DoEvents();
                        form.Close();
                    }
                    using (var form = new D365SubmissionForm(ValidOrder()))
                    {
                        form.Show();
                        Application.DoEvents();
                        form.Close();
                    }
                });
            }
            finally { Directory.Delete(root, true); }
            report.AppendLine(failed == 0 ? "PASS: All tests passed." : "FAIL: " + failed + " test(s) failed.");
            if (reportPath != null) File.WriteAllText(reportPath, report.ToString());
            return failed == 0 ? 0 : 1;
        }

        private static bool IconsMatch(Icon expected, Icon actual)
        {
            using (Bitmap left = expected.ToBitmap())
            using (Bitmap right = actual.ToBitmap())
            {
                if (left.Size != right.Size) return false;
                for (int y = 0; y < left.Height; y++)
                    for (int x = 0; x < left.Width; x++)
                        if (left.GetPixel(x, y).ToArgb() != right.GetPixel(x, y).ToArgb()) return false;
                return true;
            }
        }

        private static void RejectPayload(OrderDraft order)
        {
            bool rejected = false;
            try { OrderRules.Payload(order); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "Invalid order was allowed to export.");
        }

        private static void WaitForTest(Control button)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (!button.Enabled && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            Assert(button.Enabled, "Connection test did not finish.");
        }

        private static void WaitForMenuStatus(Form menu, string expected)
        {
            Control status = menu.Controls.Find("menuConnectionStatus", true)[0];
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (status.Text != expected && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            Assert(status.Text == expected, "Menu connection status was " + status.Text + ", not " + expected + ".");
        }



        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Test(StringBuilder report, ref int failures, string name, Action action)
        {
            try { action(); report.AppendLine("PASS: " + name); }
            catch (Exception ex)
            {
                failures++;
                report.AppendLine("FAIL: " + name + "\r\n" + ex.ToString());
            }
        }
    }
}
