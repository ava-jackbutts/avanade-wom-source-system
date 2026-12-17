using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using Ava.WarehouseSource.ConnectionTest;

namespace Ava.WarehouseSource
{
    public sealed class MainForm : Form
    {
        private OrderDraft draft;
        private readonly Dictionary<string, Control> inputs = new Dictionary<string, Control>();
        private readonly DataGridView grid = new DataGridView();
        private readonly DateTimePicker ship = new DateTimePicker();
        private readonly DateTimePicker delivery = new DateTimePicker();
        private readonly ComboBox reservation = new ComboBox();
        private readonly AntdUI.Tabs tabs = new AntdUI.Tabs();
        private readonly TextBox preview = new TextBox();
        private readonly ListBox outbox = new ListBox();
        private readonly Label status = new Label();
        private readonly Label message = new Label();
        private readonly Label connectionSummary = new Label();
        private readonly Label targetSummary = new Label();
        private readonly Label connectionStatus = new Label();
        private readonly Timer connectionGlowTimer = new Timer();
        private readonly Timer connectionCheckTimer = new Timer();
        private readonly ToolTip connectionStatusTip = new ToolTip();
        private readonly Func<ConnectionSettings, string> connectionProbe;
        private FlowLayoutPanel toolbar;
        private AntdUI.Button editConnectionButton;
        private AntdUI.Button sendButton;
        private AntdUI.Button refreshItemsButton;
        private readonly BindingSource lineSource = new BindingSource();
        private readonly string catalogRoot;
        private readonly string direction;
        private ItemCatalog catalog;
        private bool loading;
        private bool dirty;
        internal bool CaptureGridErrorsForTest { get; set; }
        internal string GridErrorForTest { get; private set; }
        private int connectionGlowFrame;
        private int connectionCheckVersion;
        private bool connectionCheckRunning;
        private string draftPath;
        private readonly Color ink = Color.FromArgb(26, 44, 58);
        private readonly Color teal = Color.FromArgb(0, 100, 112);

        public MainForm() : this(LocalStore.DataDirectory, CheckConnection, "Outbound") { }
        internal MainForm(string orderDirection) : this(LocalStore.DataDirectory, CheckConnection, orderDirection) { }

        internal MainForm(string itemCatalogRoot, Func<ConnectionSettings, string> probe)
            : this(itemCatalogRoot, probe, "Outbound") { }

        internal MainForm(string itemCatalogRoot, Func<ConnectionSettings, string> probe, string orderDirection)
        {
            if (probe == null) throw new ArgumentNullException("probe");
            if (orderDirection != "Inbound" && orderDirection != "Outbound")
                throw new ArgumentException("Unsupported shipment direction.");
            direction = orderDirection;
            connectionProbe = probe;
            catalogRoot = itemCatalogRoot;
            catalog = ItemCatalogStore.LoadOrCreate(catalogRoot);
            WarehouseIcon.Apply(this);
            Text = "AVA Warehouse Source | " + direction + " | Local prototype";
            Size = new Size(1180, 820);
            MinimumSize = new Size(920, 660);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            BackColor = Color.FromArgb(245, 248, 250);
            ForeColor = ink;
            AutoScaleMode = AutoScaleMode.Dpi;
            AntdUI.Style.SetPrimary(teal);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(18) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 75));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            Controls.Add(layout);

            var heading = new Panel { Dock = DockStyle.Fill };
            heading.Controls.Add(new Label { Text = direction + " Warehouse Source", Font = new Font("Segoe UI", 23, FontStyle.Bold),
                ForeColor = teal, AutoSize = true, Location = new Point(0, 0) });
            connectionSummary.AutoSize = true;
            connectionSummary.Name = "connectionSummary";
            connectionSummary.Location = new Point(3, 46);
            heading.Controls.Add(connectionSummary);
            layout.Controls.Add(heading, 0, 0);
            targetSummary.Dock = DockStyle.Fill;
            targetSummary.Name = "targetSummary";
            targetSummary.Padding = new Padding(10, 5, 5, 0);
            targetSummary.BackColor = Color.FromArgb(255, 242, 207);
            targetSummary.ForeColor = Color.FromArgb(102, 68, 0);
            layout.Controls.Add(targetSummary, 0, 1);

            toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true,
                AutoScroll = true, Padding = new Padding(0, 8, 0, 0) };
            toolbar.Name = "orderToolbar";
            AddButton(toolbar, "New", NewDraft, false);
            AddButton(toolbar, "Open draft", OpenDraft, false);
            AddButton(toolbar, "Save draft", SaveDraft, false);
            AddButton(toolbar, "Validate / preview", ValidateAndPreview, false);
            AddButton(toolbar, "Export to local outbox", Export, true);
            connectionGlowTimer.Interval = 50;
            connectionGlowTimer.Tick += delegate { UpdateConnectionGlow(); };
            connectionCheckTimer.Interval = 60000;
            connectionCheckTimer.Tick += delegate { connectionCheckTimer.Stop(); StartConnectionCheck(); };
            layout.Controls.Add(toolbar, 0, 2);
            tabs.Dock = DockStyle.Fill;
            tabs.BackColor = Color.White;
            tabs.TabStop = true;
            tabs.AccessibleName = "Order sections";
            tabs.AccessibleDescription = "Use Control and Tab to switch sections.";
            tabs.EnablePageScrolling = false;
            layout.Controls.Add(tabs, 0, 3);
            foreach (string section in direction == "Inbound" ? new[] { "Order", "Consigner", "Sender" } :
                new[] { "Order", "Ship-to", "Shipping" }) AddHeaderTab(section);
            AddLinesTab();
            var payloadTab = new AntdUI.TabPage { Text = "Message preview", Padding = new Padding(10) };
            preview.Multiline = true;
            preview.ReadOnly = true;
            preview.WordWrap = false;
            preview.ScrollBars = ScrollBars.Both;
            preview.Font = new Font("Consolas", 10);
            preview.Dock = DockStyle.Fill;
            sendButton = new AntdUI.Button {
                Dock = DockStyle.Top, Height = 42, Type = AntdUI.TTypeMini.Warn };
            sendButton.Click += delegate { Execute(SendDost); };
            payloadTab.Controls.Add(preview);
            payloadTab.Controls.Add(sendButton);
            tabs.Pages.Add(payloadTab);
            AddOutboxTab();
            status.Dock = DockStyle.Fill;
            status.Padding = new Padding(2, 8, 0, 0);
            var footer = new TableLayoutPanel { Name = "connectionFooter", Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            connectionStatus.Name = "connectionStatus";
            connectionStatus.Dock = DockStyle.Fill;
            connectionStatus.Margin = new Padding(0, 5, 8, 5);
            connectionStatus.TextAlign = ContentAlignment.MiddleCenter;
            connectionStatus.Font = new Font(Font, FontStyle.Bold);
            footer.Controls.Add(connectionStatus, 0, 0);
            editConnectionButton = AddButton(footer, "Edit D365 connection", EditConnection, false);
            editConnectionButton.Name = "editConnectionButton";
            editConnectionButton.AccessibleName = "Edit D365 connection";
            footer.SetColumn(editConnectionButton, 1);
            footer.Controls.Add(status, 2, 0);
            layout.Controls.Add(footer, 0, 4);
            UpdateConnectionDisplay();
            SetConnectionIndicator("Not configured", Color.FromArgb(230, 233, 235), ink, "Configure a connection to begin.");
            FormClosing += delegate(object sender, FormClosingEventArgs e) { e.Cancel = !ConfirmDiscard(); };
            Shown += delegate
            {
                if (!ConnectionSettings.Current.IsConfigured) editConnectionButton.Focus();
                ResetConnectionCheck();
            };
            LoadOrder(NewOrder());
            RefreshOutbox();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                connectionGlowTimer.Dispose();
                connectionCheckTimer.Dispose();
                connectionStatusTip.Dispose();
            }
            base.Dispose(disposing);
        }

        private void AddHeaderTab(string section)
        {
            var page = new AntdUI.TabPage { Text = section, Padding = new Padding(16), AutoScroll = true };
            var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.Controls.Add(form);
            HeaderField[] fields = direction == "Inbound" ? OrderRules.InboundFields : OrderRules.Fields;
            foreach (HeaderField field in fields.Where(delegate(HeaderField f) { return f.Section == section; }))
            {
                Control input = field.Key.EndsWith("State", StringComparison.Ordinal)
                    ? (Control)new ComboBox() : new TextBox();
                input.Dock = DockStyle.Fill;
                input.Margin = new Padding(0, 5, 20, 7);
                string key = field.Key;
                input.TextChanged += delegate
                {
                    if (!loading && key.EndsWith("CountryRegionId", StringComparison.Ordinal))
                    {
                        string stateKey = key.Substring(0, key.Length - "CountryRegionId".Length) + "State";
                        Control state;
                        if (inputs.TryGetValue(stateKey, out state))
                            ConfigureState((ComboBox)state, input.Text, state.Text);
                    }
                    Changed();
                };
                inputs[field.Key] = input;
                AddField(form, field.Label, input);
            }
            if (section == "Order")
            {
                ConfigureDate(ship);
                ConfigureDate(delivery);
                AddField(form, direction == "Inbound" ? "Planned receipt start (UTC) *" : "Requested ship date (UTC) *", ship);
                AddField(form, direction == "Inbound" ? "Planned receipt end (UTC) *" : "Deliver by date (UTC) *", delivery);
                reservation.DropDownStyle = ComboBoxStyle.DropDownList;
                reservation.Items.AddRange(OrderRules.ReservationPolicies);
                reservation.Dock = DockStyle.Fill;
                reservation.Margin = new Padding(0, 5, 20, 7);
                reservation.SelectedIndexChanged += delegate { Changed(); };
                if (direction == "Outbound") AddField(form, "Reservation policy at import", reservation);
                message.AutoSize = true;
                message.Padding = new Padding(0, 8, 0, 0);
                AddField(form, "Message ID (preserved in draft)", message);
                AddHint(form, "Enter a warehouse configured for this target. Codes are not validated against live D365.\n" +
                    "Customer and address requirements here are prototype checks, not a complete list of D365 mandatory fields.");
            }
            if (section == "Ship-to")
                AddHint(form, "Use D365 reference codes (for example USA, not an assumed ISO-2 code).\n" +
                    "Receiver is the physical ship-to address; consignee is the ordering party and has a separate address.\n" +
                    "Use fictional demo details. Drafts and exports are stored unencrypted on this PC.");
            if (section == "Shipping")
                AddHint(form, "Optional: leave unused codes blank. Carrier/service, delivery mode and terms must exist in D365 when connected.\n" +
                    "Exporting does not reserve inventory, release an order, create work, or confirm shipment.");
            if (section == "Consigner" || section == "Sender")
                AddHint(form, "Optional details. Use D365 country/region codes such as USA and fictional demo data.");
            tabs.Pages.Add(page);
        }

        private void ConfigureDate(DateTimePicker picker)
        {
            picker.Format = DateTimePickerFormat.Custom;
            picker.CustomFormat = "yyyy-MM-dd";
            picker.MinDate = new DateTime(1900, 1, 1);
            picker.MaxDate = new DateTime(9998, 12, 31);
            picker.Dock = DockStyle.Fill;
            picker.Margin = new Padding(0, 5, 20, 7);
            picker.ValueChanged += delegate { Changed(); };
        }

        private static void ConfigureState(ComboBox state, string country, string value)
        {
            bool usa = String.Equals(OrderRules.Clean(country), "USA", StringComparison.OrdinalIgnoreCase);
            state.BeginUpdate();
            try
            {
                state.DropDownStyle = usa ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown;
                state.Items.Clear();
                state.Items.Add("");
                state.Items.AddRange(OrderRules.UsStates);
                if (usa)
                {
                    if (!state.Items.Contains(value)) state.Items.Add(value);
                    state.SelectedItem = value;
                }
                else state.Text = value;
            }
            finally { state.EndUpdate(); }
        }

        private static void AddField(TableLayoutPanel form, string label, Control control)
        {
            int row = form.RowCount++;
            form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            form.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 8, 8, 4) }, 0, row);
            form.Controls.Add(control, 1, row);
        }

        private static void AddHint(TableLayoutPanel form, string text)
        {
            int row = form.RowCount++;
            var hint = new Label { Text = text, AutoSize = true, MaximumSize = new Size(780, 0),
                ForeColor = Color.FromArgb(90, 105, 118), Padding = new Padding(0, 16, 0, 10) };
            form.Controls.Add(hint, 0, row);
            form.SetColumnSpan(hint, 2);
        }

        private void AddLinesTab()
        {
            var page = new AntdUI.TabPage { Text = "Order lines", Padding = new Padding(10) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(new Label { Dock = DockStyle.Fill,
                Text = "Select a source-system item. Refresh reads the configured company's EXT mappings; the local list may be out of date.\n" +
                    "EA / CS / PL require whole quantities. Scroll right for optional batch, serial, owner, variants and tolerances.\n" +
                    "Packaging conversions and source-item mappings must be configured for each real product." }, 0, 0);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill };
            AddButton(buttons, "Add line", AddLine, false).Name = "addLineButton";
            AddButton(buttons, "Remove selected", RemoveLines, false);
            refreshItemsButton = AddButton(buttons, "", RefreshItems, false);
            layout.Controls.Add(buttons, 0, 1);
            grid.Dock = DockStyle.Fill;
            grid.AutoGenerateColumns = false;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.RowHeadersVisible = true;
            grid.RowHeadersWidth = 55;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(235, 243, 244);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = ink;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(235, 243, 244);
            grid.ColumnHeadersHeight = 34;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0, 100, 112);
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(242, 247, 249);
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "ItemNumber", DataPropertyName = "ItemNumber",
                HeaderText = "Source item *", Width = 180, FlatStyle = FlatStyle.Flat });
            if (direction == "Outbound") Column("ItemDescription", "Description", 180);
            Column("OrderedQuantity", direction == "Inbound" ? "Expected quantity *" : "Quantity *",
                direction == "Inbound" ? 185 : 120);
            grid.Columns.Add(new DataGridViewComboBoxColumn { DataPropertyName = "OrderedUnitSymbol",
                Name = "OrderedUnitSymbol", HeaderText = "Unit *", Width = 70, DataSource = OrderRules.Units,
                FlatStyle = FlatStyle.Flat });
            Column("OrderedInventoryStatusId", direction == "Inbound" ? "Expected inventory status *" : "Inventory status *",
                direction == "Inbound" ? 250 : 150);
            Column("ItemBatchNumber", "Batch", 110);
            Column("ItemSerialNumber", "Serial", 110);
            Column("SourceSystemInventoryOwnerId", "External owner", 120);
            Column("ProductConfigurationId", "Configuration", 110);
            Column("ProductSizeId", "Size", 75);
            Column("ProductColorId", "Color", 75);
            Column("ProductStyleId", "Style", 75);
            Column("ProductVersionId", "Version", 75);
            Column("UnderdeliveryPercentage", "Under %", 85);
            Column("OverdeliveryPercentage", "Over %", 85);
            Column("ConsigneeReference", "Line reference", 140);
            if (direction == "Inbound")
            {
                Column("ConsignerItemNumber", "Consigner item", 140);
                Column("CrossDockSourceId", "Cross dock source", 140);
            }
            grid.CellValueChanged += delegate { Changed(); };
            grid.CurrentCellDirtyStateChanged += delegate { if (grid.IsCurrentCellDirty) Changed(); };
            grid.DataError += delegate(object sender, DataGridViewDataErrorEventArgs e)
            {
                e.ThrowException = false;
                e.Cancel = true;
                status.Text = "Invalid cell value. Select an item and unit; quantity and tolerances must be numbers.";
                if (CaptureGridErrorsForTest)
                {
                    GridErrorForTest = e.Exception == null ? status.Text : e.Exception.ToString();
                    return;
                }
                MessageBox.Show(this, status.Text, "Correct the order line", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            grid.RowPostPaint += delegate(object sender, DataGridViewRowPostPaintEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, (e.RowIndex + 1).ToString(CultureInfo.InvariantCulture),
                    grid.Font, new Rectangle(e.RowBounds.Left, e.RowBounds.Top, grid.RowHeadersWidth - 8, e.RowBounds.Height),
                    ink, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            };
            grid.DataSource = lineSource;
            layout.Controls.Add(grid, 0, 2);
            page.Controls.Add(layout);
            tabs.Pages.Add(page);
        }

        private void Column(string property, string label, int width)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = property, DataPropertyName = property,
                HeaderText = label, Width = width, SortMode = DataGridViewColumnSortMode.NotSortable });
        }

        private void AddOutboxTab()
        {
            var page = new AntdUI.TabPage { Text = "Local outbox", Padding = new Padding(12) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(new Label { Dock = DockStyle.Fill, Text =
                "LOCAL ONLY / NOT SENT - These files have not been accepted by D365.\n" +
                "Each export is immutable here. The same external order number cannot be exported twice to this target.\n" +
                "Outbox: " + Path.Combine(LocalStore.DataDirectory, OutboxFolder) }, 0, 0);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill };
            AddButton(buttons, "Refresh", RefreshOutbox, false);
            AddButton(buttons, "View selected JSON", ViewOutbox, false);
            AddButton(buttons, "Open data folder", OpenDataFolder, false);
            layout.Controls.Add(buttons, 0, 1);
            outbox.Dock = DockStyle.Fill;
            outbox.HorizontalScrollbar = true;
            outbox.DoubleClick += delegate { ViewOutbox(); };
            layout.Controls.Add(outbox, 0, 2);
            page.Controls.Add(layout);
            tabs.Pages.Add(page);
        }

        private AntdUI.Button AddButton(Control parent, string text, Action action, bool primary)
        {
            var button = new AntdUI.Button { Text = text, Height = 36,
                AutoSizeMode = AntdUI.TAutoSize.Width, Padding = new Padding(8, 0, 8, 0),
                Margin = new Padding(0, 0, 8, 0), Radius = 6,
                Type = primary ? AntdUI.TTypeMini.Primary : AntdUI.TTypeMini.Default };
            button.Click += delegate { Execute(action); };
            parent.Controls.Add(button);
            return button;
        }

        private void Execute(Action action)
        {
            try { action(); }
            catch (IOException ex) { ReportError(ex); }
            catch (UnauthorizedAccessException ex) { ReportError(ex); }
            catch (ArgumentException ex) { ReportError(ex); }
            catch (InvalidOperationException ex) { ReportError(ex); }
            catch (System.Security.SecurityException ex) { ReportError(ex); }
            catch (Win32Exception ex) { ReportError(ex); }
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            int direction = 0;
            if (keyData == (Keys.Control | Keys.Tab)) direction = 1;
            else if (keyData == (Keys.Control | Keys.Shift | Keys.Tab)) direction = -1;
            else if (tabs.Focused && keyData == Keys.Right) direction = 1;
            else if (tabs.Focused && keyData == Keys.Left) direction = -1;
            if (direction != 0 && tabs.Enabled && tabs.Pages.Count > 0)
            {
                tabs.SelectedIndex = (tabs.SelectedIndex + direction + tabs.Pages.Count) % tabs.Pages.Count;
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        private void ReportError(Exception error)
        {
            status.Text = "Action failed. If a submission was in progress, check D365 before retrying.";
            MessageBox.Show(this, error.Message, "AVA Warehouse Source - action failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void Changed()
        {
            if (loading) return;
            dirty = true;
            preview.Clear();
            status.Text = "Unsaved changes - current edits have not been sent.";
        }

        private void LoadOrder(OrderDraft order)
        {
            loading = true;
            try
            {
                draft = order;
                foreach (var pair in inputs)
                    if (!(pair.Value is ComboBox)) pair.Value.Text = order.Value(pair.Key);
                foreach (var pair in inputs)
                {
                    var state = pair.Value as ComboBox;
                    if (state == null) continue;
                    string country = pair.Key.Substring(0, pair.Key.Length - "State".Length) + "CountryRegionId";
                    ConfigureState(state, order.Value(country), order.Value(pair.Key));
                }
                ship.Value = DateTime.ParseExact(order.ShipDateUtc, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                delivery.Value = DateTime.ParseExact(order.DeliveryDateUtc, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                reservation.SelectedItem = order.ReservationPolicy;
                message.Text = order.MessageId;
                BindLines(order);
                preview.Clear();
                dirty = false;
                UpdateConnectionDisplay();
                status.Text = !ConnectionSettings.Current.IsConfigured ? "Configure a D365 connection to begin." :
                    DraftMatchesConnection() ? "Draft ready. Check D365 for any previous submission of this order." :
                    "Draft target: " + order.EnvironmentUrl + " / " + order.Company +
                    ". It differs from the connection; save it or start a new draft.";
            }
            finally { loading = false; }
        }

        private string OutboxFolder { get { return direction == "Inbound" ? "InboundOutbox" : "Outbox"; } }

        private OrderDraft NewOrder()
        {
            var order = new OrderDraft();
            order.Direction = direction;
            if (direction == "Inbound") order.Header["OrderType"] = "PO";
            foreach (HeaderField field in OrderRules.FieldsFor(order))
            {
                if (field.Key.EndsWith("CountryRegionId", StringComparison.Ordinal)) order.Header[field.Key] = "USA";
                else if (field.Key == "LanguageId") order.Header[field.Key] = "en-US";
            }
            return order;
        }

        private void BindLines(OrderDraft order)
        {
            lineSource.DataSource = null;
            var column = (DataGridViewComboBoxColumn)grid.Columns["ItemNumber"];
            column.Items.Clear();
            var choices = new HashSet<string>(StringComparer.Ordinal);
            choices.Add("");
            column.Items.Add("");
            foreach (string item in catalog.Items)
                if (choices.Add(item)) column.Items.Add(item);
            foreach (OrderLine line in order.Lines)
                if (!String.IsNullOrEmpty(line.ItemNumber) && choices.Add(line.ItemNumber))
                    column.Items.Add(line.ItemNumber);
            lineSource.DataSource = new BindingList<OrderLine>(order.Lines);
        }

        private bool CaptureOrder()
        {
            if (!grid.EndEdit()) return false;
            lineSource.EndEdit();
            foreach (var pair in inputs) draft.Header[pair.Key] = pair.Value.Text;
            draft.ShipDateUtc = ship.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            draft.DeliveryDateUtc = delivery.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            draft.ReservationPolicy = reservation.SelectedItem as string;
            return true;
        }

        private bool CheckOrder()
        {
            if (!CaptureOrder()) return false;
            List<string> errors = OrderRules.Validate(draft);
            if (errors.Count == 0) return true;
            status.Text = errors.Count + " validation issue(s). Nothing exported or sent.";
            using (var dialog = new Form { Text = "Order validation", Size = new Size(760, 500),
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false })
            {
                dialog.Controls.Add(new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                    Dock = DockStyle.Fill, Font = Font, Text = String.Join("\r\n\r\n", errors) });
                dialog.ShowDialog(this);
            }
            return false;
        }

        private bool ConfirmDiscard()
        {
            if (grid.IsCurrentCellDirty) Changed();
            if (!dirty) return true;
            DialogResult result = MessageBox.Show(this, "Save your draft before continuing?",
                "Unsaved order", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (result == DialogResult.Cancel) return false;
            if (result == DialogResult.No) return true;
            Execute(SaveDraft);
            return !dirty;
        }

        private void NewDraft()
        {
            if (!ConfirmDiscard()) return;
            draftPath = null;
            LoadOrder(NewOrder());
            tabs.SelectedIndex = 0;
        }

        private void OpenDraft()
        {
            if (!ConfirmDiscard()) return;
            using (var dialog = new OpenFileDialog { Filter = "AVA order draft (*.json)|*.json",
                InitialDirectory = Path.Combine(LocalStore.DataDirectory, "Drafts") })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                OrderDraft loaded = LocalStore.LoadDraft(dialog.FileName);
                if (loaded.Direction != direction)
                    throw new InvalidDataException("This is an " + loaded.Direction.ToLowerInvariant() +
                        " draft. Open it from the matching workflow.");
                LoadOrder(loaded);
                draftPath = dialog.FileName;
                tabs.SelectedIndex = 0;
                if (DraftMatchesConnection()) status.Text = "Opened draft: " + draftPath + " - not sent.";
            }
        }

        private void SaveDraft()
        {
            if (!CaptureOrder()) return;
            if (String.IsNullOrEmpty(draft.EnvironmentUrl) || String.IsNullOrEmpty(draft.Company))
                throw new InvalidOperationException("Configure a D365 connection before saving a new draft.");
            string folder = Path.Combine(LocalStore.DataDirectory, "Drafts");
            Directory.CreateDirectory(folder);
            using (var dialog = new SaveFileDialog { Filter = "AVA order draft (*.json)|*.json", DefaultExt = "json",
                AddExtension = true, InitialDirectory = draftPath == null ? folder : Path.GetDirectoryName(draftPath),
                FileName = draftPath == null ? draft.Company + "-order-" + draft.MessageId + ".json" : Path.GetFileName(draftPath) })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                LocalStore.SaveDraft(dialog.FileName, draft);
                draftPath = dialog.FileName;
                dirty = false;
                status.Text = "Draft saved: " + draftPath + " - not sent.";
            }
        }

        private void ValidateAndPreview()
        {
            if (!CheckOrder()) return;
            preview.Text = LocalStore.Json(OrderRules.Payload(draft));
            tabs.SelectedIndex = 4;
            status.Text = "Local validation passed. D365 products, mappings, codes, stock and setup have NOT been checked.";
        }

        private void Export()
        {
            if (!CheckOrder()) return;
            string path = LocalStore.Export(draft, LocalStore.DataDirectory);
            RefreshOutbox();
            preview.Text = File.ReadAllText(path);
            tabs.SelectedIndex = 4;
            status.Text = "Exported locally / NOT SENT: " + draft.Value("OrderNumber");
            MessageBox.Show(this, "Saved to the local outbox only. Nothing was sent to D365.\n\n" + path +
                "\n\nSave a draft too if you want to reopen this order for editing.",
                "Local export complete - NOT SENT", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void AddLine()
        {
            if (!grid.EndEdit()) return;
            var lines = (BindingList<OrderLine>)lineSource.DataSource;
            lines.Add(new OrderLine());
            Changed();
            grid.CurrentCell = grid.Rows[grid.Rows.Count - 1].Cells[0];
            grid.BeginEdit(true);
        }

        private void RemoveLines()
        {
            if (!grid.EndEdit()) return;
            var lines = (BindingList<OrderLine>)lineSource.DataSource;
            int[] indices = grid.SelectedRows.Cast<DataGridViewRow>().Select(delegate(DataGridViewRow r) { return r.Index; })
                .OrderByDescending(delegate(int i) { return i; }).ToArray();
            if (indices.Length == 0) { status.Text = "Select a line to remove."; return; }
            foreach (int i in indices) lines.RemoveAt(i);
            Changed();
        }

        private void RefreshItems()
        {
            if (!DraftMatchesConnection())
                throw new InvalidOperationException("This draft belongs to another target. Start a new draft before refreshing items.");
            if (!CaptureOrder()) return;
            using (var form = new ItemSyncForm(catalogRoot))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;
                catalog = form.Catalog;
            }
            loading = true;
            try { BindLines(draft); }
            finally { loading = false; }
            status.Text = "Refreshed " + catalog.Items.Count + " " + OrderRules.Company + " EXT item(s). Existing draft items remain selectable.";
        }

        private void RefreshOutbox()
        {
            string folder = Path.Combine(LocalStore.DataDirectory, OutboxFolder);
            outbox.Items.Clear();
            if (!Directory.Exists(folder)) return;
            foreach (string path in Directory.GetFiles(folder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
                outbox.Items.Add(path);
        }

        private void ViewOutbox()
        {
            string path = outbox.SelectedItem as string;
            if (path == null) { status.Text = "Select a local outbox file."; return; }
            preview.Text = File.ReadAllText(path);
            tabs.SelectedIndex = 4;
            status.Text = "Viewing a saved local export, not the current draft. NOT SENT.";
        }

        private void OpenDataFolder()
        {
            Directory.CreateDirectory(LocalStore.DataDirectory);
            Process.Start(new ProcessStartInfo { FileName = LocalStore.DataDirectory, UseShellExecute = true });
        }

        internal static string CheckConnection(ConnectionSettings settings)
        {
            try { return Probe.Run(settings, settings.TenantId, settings.ClientId, Vault.Read(settings.CredentialTarget)); }
            catch (Win32Exception ex) { return "Credential Manager error: " + ex.Message; }
            catch (ArgumentException ex) { return ex.Message; }
            catch (InvalidOperationException ex) { return ex.Message; }
            catch (IOException) { return "Connection failed while reading the server response."; }
            catch (System.Security.SecurityException) { return "Connection failed: access to the saved credential was denied."; }
        }

        private void SetConnectionIndicator(string text, Color background, Color foreground, string detail)
        {
            connectionStatus.Text = text;
            connectionStatus.BackColor = background;
            connectionStatus.ForeColor = foreground;
            connectionStatus.AccessibleName = text;
            connectionStatus.AccessibleDescription = detail;
            connectionStatusTip.SetToolTip(connectionStatus, detail);
        }

        private void ResetConnectionCheck()
        {
            connectionCheckVersion++;
            connectionCheckRunning = false;
            connectionCheckTimer.Stop();
            if (!ConnectionSettings.Current.IsConfigured)
            {
                SetConnectionIndicator("Not configured", Color.FromArgb(230, 233, 235), ink, "Configure a connection to begin.");
                return;
            }
            SetConnectionIndicator("Checking...", Color.FromArgb(230, 233, 235), ink, "Checking the configured D365 connection.");
            StartConnectionCheck();
        }

        private void StartConnectionCheck()
        {
            if (connectionCheckRunning || !ConnectionSettings.Current.IsConfigured) return;
            connectionCheckTimer.Stop();
            connectionCheckRunning = true;
            int version = connectionCheckVersion;
            ConnectionSettings settings = ConnectionSettings.Current;
            var worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e) { e.Result = connectionProbe(settings); };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                string result = e.Error == null ? (string)e.Result : "Connection check failed: " + e.Error.GetType().Name + ".";
                worker.Dispose();
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (!IsDisposed && !Disposing) CompleteConnectionCheck(version, result);
                    }));
                }
                catch (InvalidOperationException)
                {
                    if (!IsDisposed && !Disposing && IsHandleCreated) throw;
                }
            };
            worker.RunWorkerAsync();
        }

        private void CompleteConnectionCheck(int version, string result)
        {
            if (version != connectionCheckVersion) return;
            connectionCheckRunning = false;
            if (result == Probe.Success)
                SetConnectionIndicator("Connected", Color.FromArgb(220, 244, 226), Color.FromArgb(20, 100, 45),
                    "The last read-only connection check succeeded.");
            else
                SetConnectionIndicator("Disconnected", Color.FromArgb(255, 227, 226), Color.FromArgb(150, 30, 30),
                    String.IsNullOrEmpty(result) ? "The connection check returned no result." : result);
            connectionCheckTimer.Start();
        }

        private bool DraftMatchesConnection()
        {
            return draft != null && ConnectionSettings.Current.Matches((draft.EnvironmentUrl ?? "").TrimEnd('/'), draft.Company);
        }

        private void UpdateConnectionDisplay()
        {
            bool configured = ConnectionSettings.Current.IsConfigured;
            foreach (AntdUI.Button button in toolbar.Controls.OfType<AntdUI.Button>()) button.Enabled = configured;
            tabs.Enabled = configured;
            if (configured)
            {
                connectionGlowTimer.Stop();
                editConnectionButton.Type = AntdUI.TTypeMini.Default;
                editConnectionButton.BackColor = null;
                editConnectionButton.ForeColor = null;
            }
            else if (!connectionGlowTimer.Enabled)
            {
                editConnectionButton.Type = AntdUI.TTypeMini.Primary;
                editConnectionButton.ForeColor = Color.White;
                connectionGlowFrame = 0;
                UpdateConnectionGlow();
                connectionGlowTimer.Start();
            }
            connectionSummary.Text = direction + " order entry   |   Company " + (configured ? OrderRules.Company : "not configured") + "   |   Source EXT";
            targetSummary.Text = "Drafts and exports are local. Treat the configured environment as PRODUCTION when submitting.\nTarget: " +
                (configured ? OrderRules.EnvironmentUrl : "not configured") + (draft != null &&
                !String.IsNullOrEmpty(draft.EnvironmentUrl) && !DraftMatchesConnection() ?
                    "\nDraft target: " + draft.EnvironmentUrl + " / " + draft.Company + " (different from connection)" : "");
            sendButton.Text = configured ? "Review and send " + OrderRules.Company + " test order" : "Review and send test order";
            sendButton.Enabled = configured;
            refreshItemsButton.Text = configured ? "Refresh " + OrderRules.Company + " items" : "Refresh items";
            refreshItemsButton.Enabled = configured;
        }

        private void UpdateConnectionGlow()
        {
            double intensity = (1 - Math.Cos(connectionGlowFrame * Math.PI / 30)) / 2;
            editConnectionButton.BackColor = Color.FromArgb((int)(8 * intensity), 100 + (int)(25 * intensity),
                112 + (int)(21 * intensity));
            connectionGlowFrame = (connectionGlowFrame + 1) % 60;
        }

        private void EditConnection()
        {
            if (!CaptureOrder()) return;
            bool changed;
            ItemCatalog newCatalog;
            using (var form = new ConnectionSettingsForm(catalogRoot, ConfirmConnectionChange))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;
                newCatalog = form.Catalog;
                changed = form.ConnectionChanged;
            }
            ApplyConnectionChange(newCatalog, changed);
        }

        private void ApplyConnectionChange(ItemCatalog newCatalog, bool changed)
        {
            catalog = newCatalog;
            if (changed)
            {
                draftPath = null;
                LoadOrder(NewOrder());
                tabs.SelectedIndex = 0;
                if (Visible) ResetConnectionCheck();
                status.Text = "Connection saved. The current draft and product list were cleared; refresh products before ordering.";
            }
            else status.Text = "Connection unchanged. Current draft and product list were kept.";
        }

        private bool ConfirmConnectionChange()
        {
            return MessageBox.Show(this, "Changing the connection clears the current draft and product list. " +
                "Unsaved edits will be lost; saved drafts are not changed. Continue?", "Change D365 connection",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void SendDost()
        {
            if (!CheckOrder()) return;
            if (direction == "Outbound" && draft.ReservationPolicy != "DelayReservation")
                throw new InvalidOperationException("Test submission requires DelayReservation.");
            using (var form = new D365SubmissionForm(draft)) form.ShowDialog(this);
            status.Text = OrderRules.Company + " submission window closed. Check D365 before retrying an attempted order.";
        }

        internal void VerifyUi()
        {
            VerifyAddressDefaults();
            LoadOrder(PrototypeTests.ValidOrder());
            Show();
            Size = MinimumSize;
            Application.DoEvents();
            var toolbar = Controls.Find("orderToolbar", true).Single() as FlowLayoutPanel;
            if (toolbar == null || toolbar.Controls.Cast<Control>().Any(delegate(Control c) {
                return c.Right > toolbar.ClientSize.Width || c.Bottom > toolbar.ClientSize.Height; }))
                throw new InvalidOperationException("Toolbar actions are clipped at the minimum window size.");
            var editButton = Controls.Find("editConnectionButton", true).SingleOrDefault() as AntdUI.Button;
            var footer = Controls.Find("connectionFooter", true).SingleOrDefault() as TableLayoutPanel;
            if (editButton == null || footer == null || editButton.Parent != footer ||
                connectionStatus.Parent != footer || footer.GetColumn(editButton) != footer.GetColumn(connectionStatus) + 1 ||
                editButton.Right > footer.ClientSize.Width ||
                toolbar.Controls.Cast<Control>().Any(delegate(Control c) { return c.Text.Contains("connection"); }))
                throw new InvalidOperationException("Connection editor is missing, clipped, or not next to the status indicator.");
            foreach (AntdUI.TabPage page in tabs.Pages) { tabs.SelectedTab = page; page.CreateControl(); }
            var keyMessage = new Message();
            if (!ProcessCmdKey(ref keyMessage, Keys.Control | Keys.Tab) || tabs.SelectedIndex != 0 ||
                !ProcessCmdKey(ref keyMessage, Keys.Control | Keys.Shift | Keys.Tab) ||
                tabs.SelectedIndex != tabs.Pages.Count - 1)
                throw new InvalidOperationException("Keyboard navigation between sections failed.");
            if (!CaptureOrder() || OrderRules.Validate(draft).Count != 0)
                throw new InvalidOperationException("UI did not preserve a valid order.");
            var lines = (BindingList<OrderLine>)lineSource.DataSource;
            tabs.SelectedIndex = 3;
            var addButton = tabs.Pages[3].Controls.Find("addLineButton", true).Single() as AntdUI.Button;
            if (addButton == null) throw new InvalidOperationException("Add line button is missing.");
            addButton.PerformClick();
            if (draft.Lines.Count != 2) throw new InvalidOperationException("UI add line action failed.");
            grid.EndEdit();
            lines.RemoveAt(1);
            dirty = false;
            grid.CurrentCell = grid.Rows[0].Cells["ItemNumber"];
            if (!grid.BeginEdit(true)) throw new InvalidOperationException("UI cannot edit a line.");
            var editor = grid.EditingControl as ComboBox;
            if (editor == null) throw new InvalidOperationException("UI line editor missing.");
            if (!editor.Items.Contains("TEST-SKU") || !editor.Items.Contains("TEST-AVA-001"))
                throw new InvalidOperationException("Saved draft item or catalog item missing from selector.");
            editor.SelectedItem = "TEST-AVA-001";
            if (!dirty) throw new InvalidOperationException("In-progress line edits were not tracked.");
            tabs.SelectedIndex = 4;
            if (!CaptureOrder() || draft.Lines[0].ItemNumber != "TEST-AVA-001")
                throw new InvalidOperationException("Navigation lost an in-progress line edit.");
            catalog.Items.Clear();
            BindLines(draft);
            if (!CaptureOrder() || draft.Lines[0].ItemNumber != "TEST-AVA-001" ||
                !((DataGridViewComboBoxColumn)grid.Columns["ItemNumber"]).Items.Contains("TEST-AVA-001"))
                throw new InvalidOperationException("Refreshing the item list lost an existing draft item.");
            preview.Text = LocalStore.Json(OrderRules.Payload(draft));
            if (!preview.Text.Contains("LocalOnlyNotSent")) throw new InvalidOperationException("UI preview failed.");
            ApplyConnectionChange(catalog, false);
            if (draft.Lines.Count != 1) throw new InvalidOperationException("An unchanged connection cleared the draft.");
            ConnectionSettings previous = ConnectionSettings.Current;
            string previousMessage = draft.MessageId;
            try
            {
                ConnectionSettings.SetCurrent(ConnectionSettings.Create("https://changed.invalid", "BETA",
                    Guid.Empty.ToString("D"), Guid.Empty.ToString("D"), Vault.CredentialPrefix + "test"));
                ApplyConnectionChange(ItemCatalogStore.Empty(), true);
                var choices = (DataGridViewComboBoxColumn)grid.Columns["ItemNumber"];
                if (draft.Company != "BETA" || draft.Lines.Count != 0 || draft.MessageId == previousMessage ||
                    inputs["ConsigneeName"].Text.Length != 0 || choices.Items.Contains("TEST-AVA-001") ||
                    targetSummary.Text.Contains("different from connection"))
                    throw new InvalidOperationException("Changing connection did not clear and retarget the current draft.");
            }
            finally { ConnectionSettings.SetCurrent(previous); }
            dirty = false;
        }

        internal void VerifyInboundUi()
        {
            VerifyAddressDefaults();
            if (draft.Direction != "Inbound" || !inputs.ContainsKey("ReceivingWarehouseId") ||
                !inputs.ContainsKey("SourceDocumentOrderNumber") || inputs.ContainsKey("ShipFromWarehouseId") ||
                grid.Columns["CrossDockSourceId"] == null || grid.Columns["ItemDescription"] != null)
                throw new InvalidOperationException("Inbound fields are not displayed correctly.");
            tabs.SelectedIndex = 3;
            Application.DoEvents();
            foreach (string name in new[] { "OrderedQuantity", "OrderedInventoryStatusId" })
            {
                DataGridViewColumn column = grid.Columns[name];
                int textWidth = TextRenderer.MeasureText(column.HeaderText,
                    grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font, Size.Empty, TextFormatFlags.SingleLine).Width;
                if (column.Width < textWidth + 8)
                    throw new InvalidOperationException("Inbound column header does not fit on one line: " + column.HeaderText);
            }
            inputs["ReceivingWarehouseId"].Text = "DEMO";
            if (!((DataGridViewComboBoxColumn)grid.Columns["ItemNumber"]).Items.Contains("TEST-SKU"))
                throw new InvalidOperationException("Inbound test item is missing from the item selector.");
            var lines = (BindingList<OrderLine>)lineSource.DataSource;
            lines.Add(new OrderLine { ItemNumber = "TEST-SKU" });
            if (!CaptureOrder() || OrderRules.Validate(draft).Count != 0 ||
                !LocalStore.Json(OrderRules.Payload(draft)).Contains("\"ExpectedQuantity\""))
                throw new InvalidOperationException("Inbound form did not capture a valid order.");
            dirty = false;
        }

        private void VerifyAddressDefaults()
        {
            LoadOrder(NewOrder());
            if (inputs.ContainsKey("LanguageId") && inputs["LanguageId"].Text != "en-US")
                throw new InvalidOperationException("New order language is not en-US.");
            foreach (var pair in inputs.Where(delegate(KeyValuePair<string, Control> p) {
                return p.Key.EndsWith("State", StringComparison.Ordinal); }))
            {
                var state = (ComboBox)pair.Value;
                string countryKey = pair.Key.Substring(0, pair.Key.Length - "State".Length) + "CountryRegionId";
                Control country = inputs[countryKey];
                if (country.Text != "USA" || state.DropDownStyle != ComboBoxStyle.DropDownList ||
                    state.Items.Count != 51 || !state.Items.Contains("CA") || !state.Items.Contains("WY"))
                    throw new InvalidOperationException("New order does not offer the 50 US states: " + pair.Key);
                state.SelectedItem = "CA";
                if (!CaptureOrder() || draft.Value(pair.Key) != "CA")
                    throw new InvalidOperationException("Selected US state was not captured: " + pair.Key);
                country.Text = "CAN";
                if (state.DropDownStyle != ComboBoxStyle.DropDown)
                    throw new InvalidOperationException("Non-US province must be editable: " + pair.Key);
                state.Text = "ON";
                if (!CaptureOrder() || draft.Value(pair.Key) != "ON")
                    throw new InvalidOperationException("Non-US province was not preserved: " + pair.Key);
                country.Text = "USA";
                if (state.DropDownStyle != ComboBoxStyle.DropDownList || state.Text != "ON" ||
                    !CaptureOrder() || !OrderRules.Validate(draft).Any(delegate(string error) {
                        return error.Contains("50 US state codes"); }))
                    throw new InvalidOperationException("Invalid US state was lost or accepted: " + pair.Key);
                state.SelectedItem = "";
            }
            OrderDraft old = NewOrder();
            foreach (string key in inputs.Keys.Where(delegate(string k) {
                return k.EndsWith("CountryRegionId", StringComparison.Ordinal) || k == "LanguageId"; }))
                old.Header.Remove(key);
            LoadOrder(old);
            foreach (var pair in inputs.Where(delegate(KeyValuePair<string, Control> p) {
                return p.Key.EndsWith("CountryRegionId", StringComparison.Ordinal) || p.Key == "LanguageId"; }))
                if (pair.Value.Text != "") throw new InvalidOperationException("Opening an old draft changed " + pair.Key + ".");
            string legacyState = direction == "Inbound" ? "ConsignerState" : "ReceiverState";
            string legacyCountry = direction == "Inbound" ? "ConsignerCountryRegionId" : "ReceiverCountryRegionId";
            old.Header[legacyCountry] = "USA";
            old.Header[legacyState] = "DC";
            LoadOrder(old);
            if (inputs[legacyState].Text != "DC" || !CaptureOrder() || draft.Value(legacyState) != "DC" ||
                !OrderRules.Validate(draft).Any(delegate(string error) { return error.Contains("50 US state codes"); }))
                throw new InvalidOperationException("An existing non-state value was lost or accepted.");
            LoadOrder(NewOrder());
        }

        internal void VerifyFirstRunUi()
        {
            if (!editConnectionButton.Enabled || tabs.Enabled ||
                toolbar.Controls.OfType<AntdUI.Button>().Any(delegate(AntdUI.Button button) { return button.Enabled; }) ||
                !connectionGlowTimer.Enabled || connectionStatus.Text != "Not configured" || connectionCheckTimer.Enabled)
                throw new InvalidOperationException("First-run controls are not correctly gated.");
            using (var before = new Bitmap(editConnectionButton.Width, editConnectionButton.Height))
            using (var after = new Bitmap(editConnectionButton.Width, editConnectionButton.Height))
            {
                editConnectionButton.DrawToBitmap(before, editConnectionButton.ClientRectangle);
                for (int i = 0; i < 30; i++) UpdateConnectionGlow();
                editConnectionButton.DrawToBitmap(after, editConnectionButton.ClientRectangle);
                bool changed = false;
                for (int x = 0; x < before.Width && !changed; x++)
                    for (int y = 0; y < before.Height && !changed; y++)
                        changed = before.GetPixel(x, y) != after.GetPixel(x, y);
                if (!changed) throw new InvalidOperationException("Connection button glow is not visible.");
            }
            var keyMessage = new Message();
            int selected = tabs.SelectedIndex;
            ProcessCmdKey(ref keyMessage, Keys.Control | Keys.Tab);
            if (tabs.SelectedIndex != selected) throw new InvalidOperationException("Disabled sections allow keyboard navigation.");

            ConnectionSettings.SetCurrent(ConnectionSettings.Create("https://example.invalid", "ACME",
                Guid.Empty.ToString("D"), Guid.Empty.ToString("D"), Vault.CredentialPrefix + "test"));
            ApplyConnectionChange(ItemCatalogStore.Empty(), true);
            if (!tabs.Enabled || !editConnectionButton.Enabled || !sendButton.Enabled || !refreshItemsButton.Enabled ||
                toolbar.Controls.OfType<AntdUI.Button>().Any(delegate(AntdUI.Button button) { return !button.Enabled; }) ||
                connectionGlowTimer.Enabled || editConnectionButton.BackColor != null)
                throw new InvalidOperationException("Saving a connection did not restore the normal controls.");
        }

        internal void VerifyConnectionIndicator(Action failProbe, Action recoverProbe)
        {
            WaitForConnectionCheck();
            if (connectionStatus.Text != "Connected" || !connectionCheckTimer.Enabled || connectionCheckTimer.Interval != 60000)
                throw new InvalidOperationException("Connection monitoring did not report a successful check.");
            int previousVersion = connectionCheckVersion;
            failProbe();
            StartConnectionCheck();
            WaitForConnectionCheck();
            if (connectionStatus.Text != "Disconnected" ||
                connectionStatusTip.GetToolTip(connectionStatus) != "Read request failed.")
                throw new InvalidOperationException("Connection monitoring did not report a failed check.");
            recoverProbe();
            StartConnectionCheck();
            WaitForConnectionCheck();
            if (connectionStatus.Text != "Connected") throw new InvalidOperationException("Connection status did not recover.");

            ConnectionSettings previous = ConnectionSettings.Current;
            try
            {
                ConnectionSettings.SetCurrent(ConnectionSettings.Create("https://changed.invalid", "BETA",
                    Guid.Empty.ToString("D"), Guid.Empty.ToString("D"), Vault.CredentialPrefix + "test"));
                ResetConnectionCheck();
                CompleteConnectionCheck(previousVersion, Probe.Success);
                if (connectionStatus.Text != "Checking...")
                    throw new InvalidOperationException("An old target's check changed the new connection status.");
            }
            finally { ConnectionSettings.SetCurrent(previous); }
        }

        private void WaitForConnectionCheck()
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (connectionCheckRunning && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            if (connectionCheckRunning) throw new InvalidOperationException("Connection check did not finish.");
        }
    }
}
