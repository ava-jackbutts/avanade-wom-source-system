using System;
using Ava.WarehouseSource.ConnectionTest;

namespace Ava.WarehouseSource
{
    internal static class ConnectionManager
    {
        internal static bool HasChanges(string url, string company, string tenant, string client, string secret)
        {
            string tenantText = ConnectionSettings.NormalizeTenant(tenant);
            string clientText = ConnectionSettings.NormalizeClientId(client);
            string normalizedUrl = ConnectionSettings.NormalizeUrl(url);
            string normalizedCompany = ConnectionSettings.NormalizeCompany(company);
            var current = ConnectionSettings.Current;
            return !current.Matches(normalizedUrl, normalizedCompany) ||
                !String.Equals(current.TenantId, tenantText, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(current.ClientId, clientText, StringComparison.OrdinalIgnoreCase) ||
                !String.IsNullOrEmpty(secret);
        }

        internal static ConnectionSettings Save(string url, string company, string tenant, string client,
            string secret, string catalogRoot, string settingsPath, out ItemCatalog catalog)
        {
            string tenantText = ConnectionSettings.NormalizeTenant(tenant);
            string clientText = ConnectionSettings.NormalizeClientId(client);
            bool newSecret = !String.IsNullOrEmpty(secret);
            bool changed = HasChanges(url, company, tenant, client, secret);
            string target = newSecret ? Vault.CredentialPrefix + Guid.NewGuid().ToString("N") :
                Vault.TargetFor(tenantText, clientText);
            var settings = ConnectionSettings.Create(url, company, tenantText, clientText, target);
            settings.CatalogGeneration = changed ? Guid.NewGuid().ToString("N") : ConnectionSettings.Current.CatalogGeneration;
            if (!newSecret) Vault.Read(target);
            else Vault.Write(target, secret);
            bool saved = false;
            try
            {
                catalog = changed ? ItemCatalogStore.Empty() : ItemCatalogStore.LoadOrCreate(catalogRoot, settings);
                LocalStore.WriteAtomic(settingsPath, LocalStore.Json(settings), true);
                saved = true;
                return settings;
            }
            finally
            {
                if (newSecret && !saved) Vault.Delete(target);
            }
        }
    }
}
