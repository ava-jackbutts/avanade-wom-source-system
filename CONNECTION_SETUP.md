# Set up your D365 connection

This guide walks through the first connection to Dynamics 365 Supply Chain
Management from AVA Warehouse Source. Inbound and outbound orders share the
same connection.

The screenshots show the application with blank example settings; they do not
contain a real environment or credentials.

## Before you begin

Ask your D365 or IT administrator for the following:

- The **HTTPS URL** of the D365 environment and the **company** (legal entity)
  to use.
- The Microsoft Entra **tenant domain**, **application (client) ID**, and
  **client secret value** for an approved integration application.
- A D365 user associated with that application and authorized for the
  selected company. The user needs read access to at least one warehouse
  location for the connection test. Submitting orders requires additional
  permissions for the appropriate shipment message entities and Complete
  action.

The selected company also needs warehouse management only mode, source system
`EXT`, and source-system item mappings to use the order workflows. The
connection test alone does not verify that setup.

Use a suitable test environment and a restricted service user. Only enter a
trusted D365 URL: the application obtains an access token for that URL and
sends the token to it. Never put a real secret in a screenshot, email, Git
repository, or support message.

## 1. Open the connection editor

Run `AvaWarehouseSource.exe`. On the main menu, select **Edit D365 connection**.
On a fresh setup, the status is **Not configured** and the two order buttons
are disabled.

![Main menu with Not configured status and Edit D365 connection button](docs/images/connection-main-menu.png)

## 2. Enter the connection details

![Blank Edit D365 connection form with fields and Test connection and Save connection buttons](docs/images/connection-editor.png)

| Field | What to enter |
| --- | --- |
| **Environment URL** | Your D365 environment's HTTPS URL, for example `https://example.operations.dynamics.com`. Do not include `/data`, a query string, or credentials. |
| **Company** | The D365 legal entity ID, for example `USMF`, not its display name. |
| **Tenant domain / ID** | Your Microsoft Entra tenant domain, for example `example.onmicrosoft.com`, or the tenant ID GUID. Enter the domain only, not a URL. |
| **Application ID** | The application registration's **Application (client) ID** GUID. |
| **Client secret key** | The client secret **value**, not its secret ID. Enter the actual value provided securely by your administrator. |

These are examples only; replace them with values for your own environment.
The tenant domain is not the D365 environment URL or necessarily the serial
number shown in D365.

Your administrator can find the application ID in the app registration's
**Overview** page in Microsoft Entra. Client secrets are managed under
**Certificates & secrets**. A new secret's value is displayed only when it is
created, so it must be transferred and stored securely. The D365 administrator
must also associate the application ID with an appropriately authorized D365
user; registering an app in Entra alone is not sufficient.

## 3. Test, then save

1. Select **Test connection**. The result appears above the buttons.
2. Resolve any reported authentication or company-access problem and test
   again. A successful test authenticates with Microsoft Entra and reads a
   warehouse location for the selected company; it does not post an order.
3. Select **Save connection** and confirm the change if prompted. Testing does
   **not** save the entered values.
4. Back on the main menu, wait for **Connected**. You can then choose
   **Outbound shipment orders** or **Inbound shipment orders**. The menu
   checks the saved settings independently of the editor's test.

The connection check does not verify submission permissions, item mappings,
or whether D365 will accept an order. See the [README](README.md) for the
order workflow and test-submission precautions.

## Troubleshooting

- **Authentication fails:** Check the tenant domain, application ID, and
  secret value. Confirm that the secret has not expired and that the app is
  registered in the correct tenant.
- **No location returned / company access not verified:** Confirm the company
  ID, the D365 user's company access and location read permissions, and that
  the company has a warehouse location.
- **The menu remains Disconnected:** Hover over the status for details. Make
  sure you saved the tested settings and that the environment is reachable.
  The indicator reflects the most recent periodic check.
- **The secret field is blank when editing:** This is expected. Leave it blank
  to keep the saved secret for the same tenant and application IDs, or enter a
  new value to replace it. A domain and GUID are treated as different tenant
  identifiers, so switching between them may require entering the secret again.

Connection settings are stored under
`%LOCALAPPDATA%\AVA\WarehouseSource\Connection.json`; the secret is stored
separately in Windows Credential Manager for the current Windows user. This
desktop prototype is not a protected multi-user backend: other code running as
that Windows user can access the credential.

Changing the connection from an open order window clears the current unsaved
draft and active product list after confirmation. Saved draft files are not
changed.

For administrator details, see Microsoft's documentation on
[application credentials](https://learn.microsoft.com/en-us/entra/identity-platform/how-to-add-credentials)
and [warehouse-only data exchange](https://learn.microsoft.com/en-us/dynamics365/supply-chain/warehousing/wms-only-mode-exchange-data).
