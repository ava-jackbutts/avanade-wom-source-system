# AVA Warehouse Source

AVA Warehouse Source is a Windows desktop prototype for entering **inbound and
outbound shipment orders** for Microsoft Dynamics 365 Supply Chain Management
warehouse management only mode. It represents an external source system; it
does not create traditional purchase orders or sales orders.

Both workflows use the same D365 connection and item catalog. Each supports
editable drafts, local validation and preview, local JSON export, and a
separately confirmed test submission to D365.

> **Prototype warning:** A test submission writes to the configured D365
> environment. Treat every environment as production until independently
> verified, and use a suitable test environment and fictional data. This is not
> a production-ready, multi-user integration.

![Example of outbound shipment order](docs/images/example.png)

*Example shown with fictional settings and a simulated connection status.*

## Download and run

1. Open the [latest release](https://github.com/ava-jackbutts/avanade-wom-source-system/releases/latest)
   and download the application ZIP from **Assets**. Do not select the
   automatically generated source-code ZIP.
2. Extract the entire ZIP to a folder, keeping the included files together.
3. Run `AvaWarehouseSource.exe`, then follow the connection steps below.

The application requires Windows and the .NET Framework 4.8 runtime. You do
not need a compiler, .NET SDK, or NuGet to run the release.

## Connect to D365

For an illustrated walkthrough, see the [connection setup guide](CONNECTION_SETUP.md).

You need a D365 warehouse management only environment, an accessible company,
and an Entra application registration mapped to an appropriately authorized
D365 user. Connection verification requires read access to at least one
warehouse location in the selected company. Order submission requires
additional write permissions. Source system `EXT` must be configured in that
company for order workflows.

1. Select **Edit D365 connection** on the main menu or beside the status in an
   order window.
2. Enter the HTTPS environment URL, company, tenant domain (for example
   `example.onmicrosoft.com`), application ID, and client secret **value**.
   A tenant ID GUID is also supported.
3. Select **Test connection** to check the entered values without saving them,
   then select **Save connection**.
4. When the main menu shows **Connected**, select an inbound or outbound
   workflow. Closing the order window returns to the menu.

Use only a trusted environment URL: the application requests an access token
for it and sends the token to that environment. The test requests a token from
Microsoft Entra and reads a warehouse location in the selected company; it does
not post orders or verify write permissions. A successful read with no location
returned does not establish company access.

The secret is saved in Windows Credential Manager for the current Windows user,
not in the connection settings file. Leave the secret blank to retain the
saved secret for the entered tenant and application IDs. Tenant domains and
GUIDs are treated as different identifiers, so switching between them requires
the secret again unless it is already saved for the new identifier. Old
credential entries are not automatically deleted.

The main menu and order window periodically recheck the saved connection. Hover
over the status for details. The menu enables the workflow buttons only when
the last check succeeded; the indicator is not a continuous connection monitor.
Once an order window is open, a lost connection does not prevent offline draft
editing or local export. Returning to the menu requires another successful
check before opening a workflow.

Changing the connection clears the current order window's draft and active
product list after confirmation; unsaved changes are lost, but saved drafts are
not changed. Saved drafts remain tied to their original environment and company.
Refresh items for the new target before entering another order.

## Create an order

1. From the connected main menu, select the appropriate workflow.
2. On **Order lines**, use **Refresh [company] items** to retrieve source-system
   item mappings for `EXT`. This is read-only and does not create products.
3. Enter the header, dates, and at least one line:
   - **Outbound:** enter the external order number and type, ship-from warehouse,
     customer/consignee, requested UTC ship and delivery dates, and ship-to
     address. Shipping and carrier codes are optional.
   - **Inbound:** enter the external order number and type, receiving warehouse,
     and planned UTC receipt start and end dates. Supplier/consigner and sender
     details are optional. `PO` is the default order type and can be changed.
     The optional source document fields can refer to a purchase order; they
     are separate from the shipment order's external identity and are not
     propagated during shipment-order processing.
4. For each line, choose a source-system item, positive whole quantity, unit,
   and inventory status. Optional details include batch, serial, owner,
   product variants, and tolerances.
5. Use **Save draft** to save an editable order, even if incomplete. Use
   **Open draft** to resume it in the matching workflow.
6. Select **Validate / preview** to check local rules and view the JSON.
7. Optionally select **Export to local outbox** to save the validated JSON
   locally. This does **not** send it to D365; save a separate draft if the
   order needs further editing.

New orders default language fields to `en-US` and country fields to `USA`.
For `USA`, state selectors offer the 50 US state codes; other countries allow
free-text state or province codes. Existing draft values are preserved, but a
non-state value paired with `USA` must be corrected before validation. Dates
are UTC, not local time. Outbound delivery starts at the beginning of the
requested ship date and ends at 23:59:59 on the deliver-by date; inbound
receipt dates similarly span the start through the end of the selected days.

The prototype accepts whole quantities in `EA`, `CS`, and `PL`; `UN` is not
offered. Products, units, conversions, and mappings must already be configured
in D365. Other codes are free text rather than live lookups. Local validation
does **not** prove that D365 setup, inventory, addresses, warehouses, or
fulfillment configuration are valid.

Use Ctrl+Tab or Ctrl+Shift+Tab to switch sections. When section navigation has
focus, the left and right arrow keys also switch sections.

## Submit a test order to D365

On **Message preview**, select **Review and send [company] test order**, check
the target and payload, and explicitly confirm. This is separate from local
export and performs real writes:

1. Check that source `EXT` and each source-item mapping are visible, and that
   no message or order already exists with the same external order number.
2. Create a local submission-attempt record before the first write.
3. Create the message header and lines in D365, call **Complete**, and report
   the observed message status when available.

Outbound test submission requires `DelayReservation`. Inbound submission does
not itself receive inventory; D365 automation may nevertheless act on a
message or created order in either direction. Processing is asynchronous:
review the appropriate shipment order messages page and actual order in D365.

If a request fails or times out, its outcome may be unknown. **Inspect and
reconcile D365 before retrying.** The app does not automatically retry, and its
local attempt record and preflight checks do not guarantee idempotency across
machines or simultaneous clients. No live order submission has been verified.

For production use, independently revalidate the current entity metadata,
permissions, mappings, submission protocol, processing outcomes, and
fulfillment behavior. A production integration also needs a protected
service-backed credential design and durable server-aware reconciliation and
idempotency.

## Local data and security

The default data directory is `%LOCALAPPDATA%\AVA\WarehouseSource`:

| Location | Contents |
| --- | --- |
| `Connection.json` | Saved connection settings, excluding the secret |
| `Drafts` | Default location for editable drafts; the save dialog can choose another location |
| `Outbox`, `InboundOutbox` | Separate outbound and inbound local JSON exports |
| `DostSubmissionAttempts`, `InboundDostSubmissionAttempts` | Separate records created before D365 submission writes |
| `Items-<hash>.json` | Cached source-system item list for a connection generation |

Drafts, exports, and attempt records contain order and address data in plain
text. Restrict access to these files and use fictional data for demonstrations.
Credentials are stored separately under `AVA.WarehouseSource.Connection.*` or
the legacy `AVA.WarehouseSource.DOST.*` in Windows Credential Manager. Other
code running as the same Windows user can access that user's credential.

Item lists start empty and can become stale. A successful refresh replaces the
active list; a failed refresh leaves it unchanged. Changing the connection
invalidates the active list, although old cache files remain on disk. Items in
an opened draft remain selectable.

Each local outbox prevents a second export of the same trimmed,
case-insensitive external order number for the same environment, company, and
source. Inbound and outbound are independent. Exports are never overwritten;
they are not a synchronization queue or server-side duplicate protection.
Removing or editing outbox files bypasses this local protection. A draft's
message ID survives save and reopen; a new order receives a new ID.

The `.gitignore` excludes generated binaries, restored packages, and the
default data file and folder names if they appear in this repository. It cannot
identify drafts saved with arbitrary names or elsewhere. **Review staged files
before pushing** and never commit credentials, real customer/order data, or
local exports.

## D365 message mapping

The preview and local export are custom JSON envelopes, not ready-to-post OData
`$batch` requests or DMF packages. Do not POST an entire export to D365.
The test-submission action sends header and line entities separately:

| Direction | Header entity | Line entity |
| --- | --- | --- |
| Outbound | `OutboundShipmentOrderMessages` | `OutboundShipmentOrderLineMessages` |
| Inbound | `InboundShipmentOrderMessages` | `InboundShipmentOrderLineMessages` |

Both use `dataAreaId`, `SourceSystemId`, `OrderNumber`, and `MessageId`; lines
also use `OrderLineNumber`. Item numbers are source-system item numbers.
Optional blank fields are omitted, and read-only `ProcessingStatus` is not set.
Validate field requirements and OData enum encoding against the target
environment before relying on the integration.

Reference: [Warehouse-only data exchange](https://learn.microsoft.com/en-us/dynamics365/supply-chain/warehousing/wms-only-mode-exchange-data).

## Developer notes

### Build from source

To build instead of downloading a release, use a Windows command prompt in the
project directory:

```bat
nuget restore packages.config -PackagesDirectory packages -NonInteractive
build.cmd
```

The build requires the .NET Framework C# compiler included with Windows and
NuGet CLI to restore dependencies. It creates `bin\AvaWarehouseSource.exe`
and copies the required DLL, configuration, and third-party license files to
`bin`. Keep those files together when running or distributing the application.
The application icon is embedded from `assets\WarehouseSource.ico` during the
build.

[`build.cmd`](build.cmd) uses the .NET Framework C# compiler with warnings as
errors. AntdUI 2.4.24 is pinned in [`packages.config`](packages.config); its
license and notice are in [`licenses`](licenses). Source is grouped under
`Orders`, `Storage`, `Items`, `D365`, `UI`, `ConnectionTest`, and `Tests`.
Add new source directories to the build script.

### Run offline self-tests

Run the application self-test from PowerShell after building:

```powershell
$report = Join-Path $env:TEMP 'AvaWarehouseSource-tests.txt'
$process = Start-Process '.\bin\AvaWarehouseSource.exe' -ArgumentList @('--self-test', ('"{0}"' -f $report)) -PassThru
if (-not $process.WaitForExit(120000)) {
    Stop-Process -Id $process.Id
    throw 'Application self-test timed out.'
}
Get-Content -LiteralPath $report
if ($process.ExitCode -ne 0) { throw 'Application self-test failed.' }
```

The self-test briefly opens and closes its own forms, uses temporary test
files, and does not submit to D365. To run the connection helper's offline
self-test and check its exit code:

```powershell
$process = Start-Process '.\bin\AvaWarehouseConnectionTest.exe' -ArgumentList '--self-test' -PassThru
if (-not $process.WaitForExit(120000)) {
    Stop-Process -Id $process.Id
    throw 'Connection helper self-test timed out.'
}
if ($process.ExitCode -ne 0) { throw 'Connection helper self-test failed.' }
```

The helper test creates and removes a temporary Credential Manager entry. It
does not validate real credentials, D365 permissions, or network connectivity.
