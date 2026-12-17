using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Ava.WarehouseSource.ConnectionTest
{
    public sealed class ConnectionSettings
    {
        private static ConnectionSettings current;

        public string EnvironmentUrl { get; set; }
        public string Company { get; set; }
        public string TenantId { get; set; }
        public string ClientId { get; set; }
        public string CredentialTarget { get; set; }
        public string CatalogGeneration { get; set; }
        [ScriptIgnore]
        public bool IsConfigured { get { return !String.IsNullOrEmpty(EnvironmentUrl) && !String.IsNullOrEmpty(Company); } }

        public static string SettingsPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AVA", "WarehouseSource", "Connection.json"); }
        }

        public static ConnectionSettings Current
        {
            get { return current ?? (current = Load(SettingsPath)); }
        }

        public static ConnectionSettings Defaults()
        {
            return new ConnectionSettings { EnvironmentUrl = "", Company = "" };
        }

        public static string NormalizeUrl(string value)
        {
            Uri uri;
            if (!Uri.TryCreate((value ?? "").Trim(), UriKind.Absolute, out uri) ||
                uri.Scheme != Uri.UriSchemeHttps || uri.HostNameType == UriHostNameType.Unknown ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                throw new ArgumentException("Enter an HTTPS D365 environment URL without credentials, a query, or a fragment.");
            return uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant() + uri.AbsolutePath.TrimEnd('/');
        }

        public static string NormalizeCompany(string value)
        {
            string company = (value ?? "").Trim().ToUpperInvariant();
            if (company.Length == 0 || company.Length > 10)
                throw new ArgumentException("Enter a company ID of up to 10 letters, digits, hyphens or underscores.");
            foreach (char c in company)
                if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_'))
                    throw new ArgumentException("The company ID contains unsupported characters.");
            return company;
        }

        public static string NormalizeTenant(string value)
        {
            string tenant = (value ?? "").Trim();
            Guid tenantId;
            if (Guid.TryParse(tenant, out tenantId)) return tenantId.ToString("D");
            if (tenant.Length == 0 || tenant.Length > 253 || Uri.CheckHostName(tenant) != UriHostNameType.Dns)
                throw new ArgumentException("Enter a tenant domain such as example.onmicrosoft.com or a tenant ID GUID.");
            string[] labels = tenant.Split('.');
            if (labels.Length < 2)
                throw new ArgumentException("Enter a tenant domain such as example.onmicrosoft.com or a tenant ID GUID.");
            foreach (string label in labels)
            {
                if (label.Length == 0 || label.Length > 63 || label[0] == '-' || label[label.Length - 1] == '-')
                    throw new ArgumentException("Enter a valid tenant domain without a URL, port, or path.");
                foreach (char c in label)
                    if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') ||
                        (c >= '0' && c <= '9') || c == '-'))
                        throw new ArgumentException("Enter a valid tenant domain without a URL, port, or path.");
            }
            return tenant.ToLowerInvariant();
        }

        public static string NormalizeClientId(string value)
        {
            Guid clientId;
            if (!Guid.TryParse((value ?? "").Trim(), out clientId))
                throw new ArgumentException("Enter a valid application ID GUID.");
            return clientId.ToString("D");
        }

        public static ConnectionSettings Create(string url, string company, string tenant, string client, string target)
        {
            string tenantText = NormalizeTenant(tenant), clientText = NormalizeClientId(client);
            if (String.IsNullOrEmpty(target) ||
                (!target.StartsWith(Vault.CredentialPrefix, StringComparison.Ordinal) &&
                 !target.StartsWith(Vault.LegacyCredentialPrefix, StringComparison.Ordinal)))
                throw new ArgumentException("The saved connection has an invalid credential reference.");
            return new ConnectionSettings { EnvironmentUrl = NormalizeUrl(url), Company = NormalizeCompany(company),
                TenantId = tenantText, ClientId = clientText, CredentialTarget = target };
        }

        public static ConnectionSettings Load(string path)
        {
            try
            {
                if (new FileInfo(path).Length > 65536) throw new InvalidDataException("Connection settings are too large.");
                var saved = new JavaScriptSerializer().Deserialize<ConnectionSettings>(File.ReadAllText(path));
                if (saved == null) throw new InvalidDataException("Connection settings are empty.");
                var settings = Create(saved.EnvironmentUrl, saved.Company, saved.TenantId, saved.ClientId, saved.CredentialTarget);
                Guid generation;
                if (!String.IsNullOrEmpty(saved.CatalogGeneration))
                {
                    if (!Guid.TryParseExact(saved.CatalogGeneration, "N", out generation))
                        throw new InvalidDataException("Connection settings contain an invalid product cache identifier.");
                    settings.CatalogGeneration = generation.ToString("N");
                }
                return settings;
            }
            catch (FileNotFoundException) { return Defaults(); }
            catch (DirectoryNotFoundException) { return Defaults(); }
            catch (ArgumentException ex) { throw new InvalidDataException("Connection settings are invalid.", ex); }
            catch (InvalidOperationException ex) { throw new InvalidDataException("Connection settings are invalid.", ex); }
        }

        public static void SetCurrent(ConnectionSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            current = settings;
        }

        public bool Matches(string url, string company)
        {
            if (!IsConfigured) return false;
            try
            {
                return String.Equals(EnvironmentUrl, NormalizeUrl(url), StringComparison.Ordinal) &&
                    String.Equals(Company, company, StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { return false; }
        }

        public string Fingerprint()
        {
            string value = EnvironmentUrl + "|" + Company + "|" + TenantId + "|" + ClientId + "|" + CredentialTarget + "|" + CatalogGeneration;
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }
    }
}
