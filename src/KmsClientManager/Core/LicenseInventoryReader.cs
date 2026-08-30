using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace KmsClientManager
{
    public sealed class LicenseInventoryReader
    {
        internal const string WindowsApplicationId = "55c92734-d682-4d71-983e-d6ec3f16059f";
        internal const string OfficeApplicationId = "0ff1ce15-a989-479d-af46-f275c6370663";

        internal const string OperatingSystemQuery =
            "SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem";

        internal const string WindowsProductQuery =
            "SELECT ID, ApplicationID, Name, Description, LicenseIsAddon, LicenseStatus, GracePeriodRemaining " +
            "FROM SoftwareLicensingProduct " +
            "WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND LicenseStatusReason <> 3221549076";

        internal const string OfficeProductQuery =
            "SELECT ID, ApplicationID, Name, Description, LicenseIsAddon, LicenseStatus, GracePeriodRemaining " +
            "FROM SoftwareLicensingProduct " +
            "WHERE ApplicationID='0ff1ce15-a989-479d-af46-f275c6370663' AND LicenseStatusReason <> 3221549076";

        internal const string LegacyOfficeProductQuery =
            "SELECT ID, ApplicationID, Name, Description, LicenseIsAddon, LicenseStatus, GracePeriodRemaining " +
            "FROM OfficeSoftwareProtectionProduct " +
            "WHERE ApplicationID='0ff1ce15-a989-479d-af46-f275c6370663' AND LicenseStatusReason <> 3221549076";

        internal const string WindowsRouteQuery =
            "SELECT KeyManagementServiceMachine, KeyManagementServicePort, " +
            "DiscoveredKeyManagementServiceMachineName, DiscoveredKeyManagementServiceMachinePort " +
            "FROM SoftwareLicensingService";

        internal const string OfficeRouteProjection =
            "SELECT ID, KeyManagementServiceMachine, KeyManagementServicePort, " +
            "DiscoveredKeyManagementServiceMachineName, DiscoveredKeyManagementServiceMachinePort ";

        private const string OfficeProtectionRegistryPath = @"SOFTWARE\Microsoft\OfficeSoftwareProtectionPlatform";
        private static readonly TimeSpan WmiTimeout = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan VNextTimeout = TimeSpan.FromSeconds(15);
        private const int VNextOutputLimit = 256 * 1024;
        private static readonly string[] OperatingSystemFields = { "Caption", "Version", "BuildNumber" };
        private static readonly string[] ProductFields =
        {
            "ID", "ApplicationID", "Name", "Description", "LicenseIsAddon", "LicenseStatus", "GracePeriodRemaining"
        };
        private static readonly string[] WindowsRouteFields =
        {
            "KeyManagementServiceMachine",
            "KeyManagementServicePort",
            "DiscoveredKeyManagementServiceMachineName",
            "DiscoveredKeyManagementServiceMachinePort"
        };
        private static readonly string[] OfficeRouteFields =
        {
            "ID",
            "KeyManagementServiceMachine",
            "KeyManagementServicePort",
            "DiscoveredKeyManagementServiceMachineName",
            "DiscoveredKeyManagementServiceMachinePort"
        };

        public LicenseInventoryReader()
        {
        }

        public InventorySnapshot Read()
        {
            return ReadCore(CancellationToken.None, true);
        }

        public Task<InventorySnapshot> ReadAsync(CancellationToken cancellationToken)
        {
            return Task.Run(() => ReadCore(cancellationToken, true), cancellationToken);
        }

        internal InventorySnapshot ReadForPrivilegedAction()
        {
            return ReadCore(CancellationToken.None, false);
        }

        private static InventorySnapshot ReadCore(CancellationToken cancellationToken, bool includeMicrosoft365)
        {
            List<InventoryError> errors = new List<InventoryError>();
            cancellationToken.ThrowIfCancellationRequested();

            WindowsSystemInfo windows = ReadWindowsSystemInfo(errors, cancellationToken);

            List<ProductLicenseRecord> windowsProducts;
            bool windowsProductTimedOut;
            bool windowsReliable = TryReadProducts(
                WindowsProductQuery,
                LicenseSource.WindowsSoftwareProtection,
                false,
                out windowsProducts,
                out windowsProductTimedOut,
                cancellationToken);
            if (!windowsReliable)
            {
                AddError(
                    errors,
                    windowsProductTimedOut ? "WINDOWS_LICENSE_TIMEOUT" : "WINDOWS_LICENSE_READ_FAILED",
                    windowsProductTimedOut
                        ? "The Windows licensing query timed out."
                        : "Windows licensing information could not be read reliably.");
            }

            KmsRoute windowsRoute;
            bool windowsRouteTimedOut;
            bool windowsRouteReliable = TryReadWindowsRoute(out windowsRoute, out windowsRouteTimedOut, cancellationToken);
            if (!windowsRouteReliable)
            {
                windowsRoute = new KmsRoute(string.Empty, null, KmsRouteSource.Configured, true);
                AddError(
                    errors,
                    windowsRouteTimedOut ? "WINDOWS_ROUTE_TIMEOUT" : "WINDOWS_ROUTE_READ_FAILED",
                    windowsRouteTimedOut
                        ? "The Windows KMS route query timed out."
                        : "The Windows KMS route could not be read reliably.");
            }

            List<ProductLicenseRecord> modernOfficeProducts;
            bool modernOfficeTimedOut;
            bool modernOfficeReliable = TryReadProducts(
                OfficeProductQuery,
                LicenseSource.OfficeSoftwareProtection,
                false,
                out modernOfficeProducts,
                out modernOfficeTimedOut,
                cancellationToken);

            List<ProductLicenseRecord> legacyOfficeProducts;
            bool legacyOfficeTimedOut;
            bool legacyOfficeReliable = TryReadProducts(
                LegacyOfficeProductQuery,
                LicenseSource.OfficeSoftwareProtection,
                true,
                out legacyOfficeProducts,
                out legacyOfficeTimedOut,
                cancellationToken);

            bool officeReliable = modernOfficeReliable && legacyOfficeReliable;
            if (!officeReliable)
            {
                bool officeTimedOut = modernOfficeTimedOut || legacyOfficeTimedOut;
                AddError(
                    errors,
                    officeTimedOut ? "OFFICE_LICENSE_TIMEOUT" : "OFFICE_LICENSE_READ_FAILED",
                    officeTimedOut
                        ? "The Office licensing query timed out."
                        : "Office licensing information could not be read reliably.");
            }

            bool officeProviderConflict;
            IList<ProductLicenseRecord> officeProducts = OfficeProviderMerger.Merge(
                modernOfficeProducts,
                legacyOfficeProducts,
                out officeProviderConflict);
            if (officeProviderConflict)
            {
                AddError(errors, "OFFICE_PROVIDER_CONFLICT", "Office licensing providers returned conflicting records.");
            }

            TrustedToolSelection officeScripts = TrustedPathResolver.FindOfficeScripts();
            if (officeScripts.IsAmbiguous)
            {
                AddError(errors, "OFFICE_OSPP_AMBIGUOUS", "More than one trusted Office16 OSPP.VBS script was found.");
            }

            KmsRoute officeRoute;
            bool officeRouteIsAuthoritative;
            bool officeRouteTimedOut = false;
            if (HasOfficeKmsProducts(officeProducts)
                && TryReadOfficeProductRoute(
                    officeProducts,
                    out officeRoute,
                    out officeRouteTimedOut,
                    cancellationToken))
            {
                officeRouteIsAuthoritative = true;
            }
            else
            {
                officeRouteIsAuthoritative = false;
                if (!TryReadOfficeRegistryRoute(officeScripts.UniquePath, out officeRoute))
                {
                    officeRoute = KmsRoute.Ambiguous();
                }

                if (HasOfficeKmsProducts(officeProducts))
                {
                    AddError(
                        errors,
                        officeRouteTimedOut ? "OFFICE_ROUTE_TIMEOUT" : "OFFICE_ROUTE_READ_FAILED",
                        officeRouteTimedOut
                            ? "The authoritative Office KMS route query timed out."
                            : "The authoritative Office KMS route could not be read reliably.");
                }
            }

            if (officeRoute.IsAmbiguous)
            {
                AddError(errors, "OFFICE_ROUTE_AMBIGUOUS", "The eligible Office products do not report one common KMS route.");
            }

            IList<Microsoft365LicenseRecord> microsoft365Products = includeMicrosoft365
                ? ReadMicrosoft365(errors, cancellationToken)
                : new List<Microsoft365LicenseRecord>();

            EligibilityInfo windowsEligibility = LicenseEligibilityEvaluator.EvaluateWindows(windowsProducts, windowsReliable);
            if (windowsEligibility.IsEligible && (!windowsRouteReliable || windowsRoute.IsAmbiguous))
            {
                windowsEligibility = EligibilityInfo.Ineligible(
                    "WINDOWS_ROUTE_UNRELIABLE",
                    "The Windows KMS route could not be read reliably.");
            }
            EligibilityInfo officeEligibility = LicenseEligibilityEvaluator.EvaluateOffice(
                officeProducts,
                officeReliable,
                officeProviderConflict,
                officeScripts.Candidates.Count,
                officeRoute.IsAmbiguous);
            if (officeEligibility.IsEligible && !officeRouteIsAuthoritative)
            {
                officeEligibility = EligibilityInfo.Ineligible(
                    "OFFICE_ROUTE_UNRELIABLE",
                    "The Office KMS route could not be verified from the active licensing provider.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new InventorySnapshot(
                DateTime.UtcNow,
                windows,
                windowsProducts,
                officeProducts,
                microsoft365Products,
                windowsRoute,
                officeRoute,
                officeRouteIsAuthoritative,
                officeScripts.UniquePath,
                windowsEligibility,
                officeEligibility,
                errors);
        }

        private static WindowsSystemInfo ReadWindowsSystemInfo(
            ICollection<InventoryError> errors,
            CancellationToken cancellationToken)
        {
            WmiQueryResult queryResult = BoundedWmiQuery.Execute(
                OperatingSystemQuery,
                OperatingSystemFields,
                WmiTimeout,
                cancellationToken);
            if (queryResult.Succeeded && queryResult.Rows.Count == 1)
            {
                WmiQueryRow item = queryResult.Rows[0];
                return new WindowsSystemInfo(
                    ReadSafeString(item, "Caption"),
                    ReadSafeString(item, "Version"),
                    ReadSafeString(item, "BuildNumber"),
                    true);
            }

            AddError(
                errors,
                queryResult.TimedOut ? "WINDOWS_SYSTEM_TIMEOUT" : "WINDOWS_SYSTEM_READ_FAILED",
                queryResult.TimedOut
                    ? "The Windows version query timed out."
                    : "Windows version information could not be read reliably.");
            return WindowsSystemInfo.Unavailable();
        }

        private static bool TryReadProducts(
            string query,
            LicenseSource source,
            bool allowMissingClass,
            out List<ProductLicenseRecord> products,
            out bool timedOut,
            CancellationToken cancellationToken)
        {
            products = new List<ProductLicenseRecord>();
            WmiQueryResult queryResult = BoundedWmiQuery.Execute(
                query,
                ProductFields,
                WmiTimeout,
                cancellationToken);
            timedOut = queryResult.TimedOut;
            if (!queryResult.Succeeded)
            {
                if (allowMissingClass && queryResult.IsClassMissing)
                {
                    return true;
                }

                return false;
            }

            for (int index = 0; index < queryResult.Rows.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WmiQueryRow item = queryResult.Rows[index];
                string name = ReadSafeString(item, "Name");
                string description = ReadSafeString(item, "Description");
                uint status;
                int? grace = null;
                uint graceValue;
                if (TryReadUInt32(item, "GracePeriodRemaining", out graceValue))
                {
                    grace = graceValue > int.MaxValue ? int.MaxValue : (int)graceValue;
                }

                LicenseState state = TryReadUInt32(item, "LicenseStatus", out status)
                    ? LicenseValueMapper.MapState(status)
                    : LicenseState.Unknown;
                bool isAddOn;
                if (!TryReadRequiredBoolean(item, "LicenseIsAddon", out isAddOn))
                {
                    products.Clear();
                    return false;
                }

                products.Add(new ProductLicenseRecord(
                    ReadSafeString(item, "ID"),
                    name,
                    description,
                    state,
                    LicenseValueMapper.MapChannel(name, description),
                    grace,
                    isAddOn,
                    source,
                    source == LicenseSource.OfficeSoftwareProtection
                        ? LicenseValueMapper.GetOfficeSupportWarning(name, description)
                        : string.Empty));
            }

            return true;
        }

        private static bool TryReadWindowsRoute(
            out KmsRoute route,
            out bool timedOut,
            CancellationToken cancellationToken)
        {
            route = KmsRoute.DnsDiscovery();
            WmiQueryResult queryResult = BoundedWmiQuery.Execute(
                WindowsRouteQuery,
                WindowsRouteFields,
                WmiTimeout,
                cancellationToken);
            timedOut = queryResult.TimedOut;
            if (!queryResult.Succeeded || queryResult.Rows.Count != 1)
            {
                route = new KmsRoute(string.Empty, null, KmsRouteSource.Configured, true);
                return false;
            }

            WmiQueryRow item = queryResult.Rows[0];
            string configuredHost = ReadRouteString(item, "KeyManagementServiceMachine");
            int? configuredPort = ReadNullablePort(item, "KeyManagementServicePort");
            string discoveredHost = ReadRouteString(item, "DiscoveredKeyManagementServiceMachineName");
            int? discoveredPort = ReadNullablePort(item, "DiscoveredKeyManagementServiceMachinePort");

            if (!string.IsNullOrEmpty(configuredHost))
            {
                return TryCreateRoute(configuredHost, configuredPort, KmsRouteSource.Configured, out route);
            }

            if (!string.IsNullOrEmpty(discoveredHost))
            {
                return TryCreateRoute(discoveredHost, discoveredPort, KmsRouteSource.DnsDiscovered, out route);
            }

            return TryCreateRoute(
                string.Empty,
                configuredPort ?? discoveredPort,
                KmsRouteSource.None,
                out route);
        }

        private static bool TryReadOfficeRegistryRoute(string officeScriptPath, out KmsRoute route)
        {
            route = KmsRoute.DnsDiscovery();
            List<OfficeRegistryRouteRecord> records = new List<OfficeRegistryRouteRecord>();
            try
            {
                records.Add(ReadOfficeRouteView(RegistryView.Registry32));
                if (Environment.Is64BitOperatingSystem)
                {
                    records.Add(ReadOfficeRouteView(RegistryView.Registry64));
                }
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (System.Security.SecurityException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }

            RegistryView? activeView = OfficeRegistryViewSelector.SelectForCurrentSystem(officeScriptPath);
            if (activeView.HasValue)
            {
                for (int index = 0; index < records.Count; index++)
                {
                    if (records[index].View == activeView.Value)
                    {
                        route = records[index].KeyExists
                            ? records[index].Route
                            : KmsRoute.DnsDiscovery();
                        return !route.IsAmbiguous;
                    }
                }

                return false;
            }

            List<KmsRoute> candidates = new List<KmsRoute>();
            for (int index = 0; index < records.Count; index++)
            {
                if (records[index].KeyExists)
                {
                    candidates.Add(records[index].Route);
                }
            }

            if (candidates.Count == 0)
            {
                return true;
            }

            KmsRoute first = candidates[0];
            if (first.IsAmbiguous)
            {
                route = KmsRoute.Ambiguous();
                return true;
            }

            for (int index = 1; index < candidates.Count; index++)
            {
                KmsRoute candidate = candidates[index];
                if (candidate.IsAmbiguous ||
                    !string.Equals(first.Host, candidate.Host, StringComparison.OrdinalIgnoreCase) ||
                    first.Port != candidate.Port)
                {
                    route = KmsRoute.Ambiguous();
                    return true;
                }
            }

            route = first;
            return true;
        }

        private static bool HasOfficeKmsProducts(IList<ProductLicenseRecord> products)
        {
            if (products == null)
            {
                return false;
            }

            for (int index = 0; index < products.Count; index++)
            {
                ProductLicenseRecord product = products[index];
                if (product != null && product.Channel == LicenseChannel.VolumeKmsClient)
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool TryBuildOfficeRouteQuery(
            IList<ProductLicenseRecord> products,
            out string query,
            out IList<string> expectedProductIds)
        {
            query = string.Empty;
            List<string> identifiers = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (products != null)
            {
                for (int index = 0; index < products.Count; index++)
                {
                    ProductLicenseRecord product = products[index];
                    if (product == null || product.Channel != LicenseChannel.VolumeKmsClient)
                    {
                        continue;
                    }

                    Guid parsed;
                    if (!Guid.TryParse(product.ProductId, out parsed))
                    {
                        expectedProductIds = identifiers;
                        return false;
                    }

                    string canonical = parsed.ToString("D");
                    if (seen.Add(canonical))
                    {
                        identifiers.Add(canonical);
                    }
                }
            }

            expectedProductIds = identifiers;
            if (identifiers.Count == 0)
            {
                return false;
            }

            List<string> predicates = new List<string>();
            for (int index = 0; index < identifiers.Count; index++)
            {
                predicates.Add("ID='" + identifiers[index] + "'");
            }

            query = OfficeRouteProjection
                + "FROM SoftwareLicensingProduct "
                + "WHERE ApplicationID='" + OfficeApplicationId + "' AND ("
                + string.Join(" OR ", predicates.ToArray())
                + ")";
            return true;
        }

        private static bool TryReadOfficeProductRoute(
            IList<ProductLicenseRecord> products,
            out KmsRoute route,
            out bool timedOut,
            CancellationToken cancellationToken)
        {
            route = KmsRoute.Ambiguous();
            timedOut = false;
            string query;
            IList<string> expectedProductIds;
            if (!TryBuildOfficeRouteQuery(products, out query, out expectedProductIds))
            {
                return false;
            }

            WmiQueryResult queryResult = BoundedWmiQuery.Execute(
                query,
                OfficeRouteFields,
                WmiTimeout,
                cancellationToken);
            timedOut = queryResult.TimedOut;
            if (!queryResult.Succeeded)
            {
                return false;
            }

            return TryResolveOfficeProductRoutes(expectedProductIds, queryResult.Rows, out route);
        }

        internal static bool TryResolveOfficeProductRoutesForTest(
            IList<ProductLicenseRecord> products,
            IList<WmiQueryRow> rows,
            out KmsRoute route)
        {
            route = KmsRoute.Ambiguous();
            string ignoredQuery;
            IList<string> expectedProductIds;
            if (!TryBuildOfficeRouteQuery(products, out ignoredQuery, out expectedProductIds)
                || rows == null
                || rows.Count != expectedProductIds.Count)
            {
                return false;
            }

            return TryResolveOfficeProductRoutes(expectedProductIds, rows, out route);
        }

        private static bool TryResolveOfficeProductRoutes(
            IList<string> expectedProductIds,
            IList<WmiQueryRow> rows,
            out KmsRoute route)
        {
            route = KmsRoute.Ambiguous();
            if (expectedProductIds == null
                || expectedProductIds.Count == 0
                || rows == null
                || rows.Count != expectedProductIds.Count)
            {
                return false;
            }

            HashSet<string> expected = new HashSet<string>(expectedProductIds, StringComparer.OrdinalIgnoreCase);
            HashSet<string> returned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            KmsRoute agreedRoute = null;
            for (int index = 0; index < rows.Count; index++)
            {
                WmiQueryRow row = rows[index];
                Guid parsed;
                if (!Guid.TryParse(ReadSafeString(row, "ID"), out parsed))
                {
                    return false;
                }

                string canonical = parsed.ToString("D");
                if (!expected.Contains(canonical) || !returned.Add(canonical))
                {
                    return false;
                }

                KmsRoute candidate;
                if (!TryReadRouteFields(row, out candidate))
                {
                    return false;
                }

                if (agreedRoute == null)
                {
                    agreedRoute = candidate;
                }
                else if (!AreEquivalentRoutes(agreedRoute, candidate))
                {
                    if (IsDefaultDnsRoute(agreedRoute) && IsDefaultDnsRoute(candidate))
                    {
                        agreedRoute = KmsRoute.DnsDiscovery();
                    }
                    else
                    {
                        route = KmsRoute.Ambiguous();
                        return true;
                    }
                }
            }

            route = agreedRoute;
            return agreedRoute != null && returned.Count == expected.Count;
        }

        private static bool TryReadRouteFields(WmiQueryRow row, out KmsRoute route)
        {
            string configuredHost = ReadRouteString(row, "KeyManagementServiceMachine");
            int? configuredPort = ReadNullablePort(row, "KeyManagementServicePort");
            string discoveredHost = ReadRouteString(row, "DiscoveredKeyManagementServiceMachineName");
            int? discoveredPort = ReadNullablePort(row, "DiscoveredKeyManagementServiceMachinePort");

            if (!string.IsNullOrEmpty(configuredHost))
            {
                return TryCreateRoute(configuredHost, configuredPort, KmsRouteSource.Configured, out route);
            }

            if (configuredPort.HasValue && configuredPort.Value != 1688)
            {
                return TryCreateRoute(string.Empty, configuredPort, KmsRouteSource.None, out route);
            }

            if (!string.IsNullOrEmpty(discoveredHost))
            {
                return TryCreateRoute(discoveredHost, discoveredPort, KmsRouteSource.DnsDiscovered, out route);
            }

            return TryCreateRoute(
                string.Empty,
                configuredPort ?? discoveredPort,
                KmsRouteSource.None,
                out route);
        }

        private static bool AreEquivalentRoutes(KmsRoute left, KmsRoute right)
        {
            if (left == null
                || right == null
                || left.Source != right.Source
                || !string.Equals(left.Host, right.Host, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (left.Source == KmsRouteSource.Configured)
            {
                return (left.Port ?? 1688) == (right.Port ?? 1688);
            }

            return left.Port == right.Port;
        }

        private static bool IsDefaultDnsRoute(KmsRoute route)
        {
            return route != null
                && (route.Source == KmsRouteSource.DnsDiscovered
                    || (route.Source == KmsRouteSource.None
                        && string.IsNullOrEmpty(route.Host)
                        && (!route.Port.HasValue || route.Port.Value == 1688)));
        }

        private static OfficeRegistryRouteRecord ReadOfficeRouteView(RegistryView view)
        {
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (RegistryKey key = baseKey.OpenSubKey(OfficeProtectionRegistryPath, false))
            {
                if (key == null)
                {
                    return new OfficeRegistryRouteRecord(view, false, KmsRoute.DnsDiscovery());
                }

                object hostValue = key.GetValue("KeyManagementServiceName", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                object portValue = key.GetValue("KeyManagementServicePort", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                string host = BoundExternalString(Convert.ToString(hostValue, CultureInfo.InvariantCulture));
                int? port;
                if (!TryConvertPort(portValue, out port))
                {
                    return new OfficeRegistryRouteRecord(view, true, KmsRoute.Ambiguous());
                }

                if (host.Length == 0 && !port.HasValue)
                {
                    return new OfficeRegistryRouteRecord(view, true, KmsRoute.DnsDiscovery());
                }

                KmsRoute candidate;
                KmsRouteSource source = host.Length == 0 ? KmsRouteSource.None : KmsRouteSource.Registry;
                if (!TryCreateRoute(host, port, source, out candidate))
                {
                    return new OfficeRegistryRouteRecord(view, true, KmsRoute.Ambiguous());
                }

                return new OfficeRegistryRouteRecord(view, true, candidate);
            }
        }

        private sealed class OfficeRegistryRouteRecord
        {
            internal OfficeRegistryRouteRecord(RegistryView view, bool keyExists, KmsRoute route)
            {
                View = view;
                KeyExists = keyExists;
                Route = route;
            }

            internal RegistryView View { get; private set; }

            internal bool KeyExists { get; private set; }

            internal KmsRoute Route { get; private set; }
        }

        private static IList<Microsoft365LicenseRecord> ReadMicrosoft365(
            ICollection<InventoryError> errors,
            CancellationToken cancellationToken)
        {
            TrustedToolSelection scripts = TrustedPathResolver.FindVNextDiagnosticScripts();
            if (scripts.IsAmbiguous)
            {
                AddError(errors, "VNEXT_SCRIPT_AMBIGUOUS", "More than one trusted vnextdiag.ps1 script was found.");
                return new List<Microsoft365LicenseRecord>();
            }

            if (string.IsNullOrEmpty(scripts.UniquePath))
            {
                return new List<Microsoft365LicenseRecord>();
            }

            string powerShell = TrustedPathResolver.FindTrustedWindowsPowerShell();
            if (string.IsNullOrEmpty(powerShell))
            {
                AddError(errors, "VNEXT_POWERSHELL_NOT_FOUND", "Trusted Windows PowerShell could not be located.");
                return new List<Microsoft365LicenseRecord>();
            }

            string arguments = "-NoLogo -NoProfile -NonInteractive -File " + QuoteArgument(scripts.UniquePath) + " -action list";
            BoundedProcessResult result = BoundedProcessRunner.Run(
                powerShell,
                arguments,
                Path.GetDirectoryName(scripts.UniquePath),
                VNextTimeout,
                VNextOutputLimit,
                cancellationToken);

            if (result.Cancelled)
            {
                cancellationToken.ThrowIfCancellationRequested();
                AddError(errors, "VNEXT_CANCELLED", "Microsoft 365 licensing inventory was cancelled.");
                return new List<Microsoft365LicenseRecord>();
            }

            if (!result.Started)
            {
                AddError(errors, "VNEXT_START_FAILED", "Microsoft 365 licensing information could not be read reliably.");
                return new List<Microsoft365LicenseRecord>();
            }

            if (result.TimedOut)
            {
                AddError(errors, "VNEXT_TIMEOUT", "Microsoft 365 licensing inventory timed out.");
                return new List<Microsoft365LicenseRecord>();
            }

            if (result.OutputTruncated)
            {
                AddError(errors, "VNEXT_OUTPUT_LIMIT", "Microsoft 365 licensing output exceeded the safe size limit.");
                return new List<Microsoft365LicenseRecord>();
            }

            if (result.OutputIncomplete)
            {
                AddError(errors, "VNEXT_OUTPUT_INCOMPLETE", "Microsoft 365 licensing output was incomplete.");
                return new List<Microsoft365LicenseRecord>();
            }

            if (result.ExitCode != 0)
            {
                AddError(errors, "VNEXT_READ_FAILED", "Microsoft 365 licensing information could not be read reliably.");
                return new List<Microsoft365LicenseRecord>();
            }

            VNextParseResult parseResult = VNextDiagnosticParser.Parse(result.Output);
            if (!parseResult.IsReliable)
            {
                AddError(
                    errors,
                    string.IsNullOrEmpty(parseResult.ErrorCode) ? "VNEXT_OUTPUT_UNRECOGNIZED" : parseResult.ErrorCode,
                    "Microsoft 365 licensing output could not be parsed reliably.");
                return new List<Microsoft365LicenseRecord>();
            }

            return parseResult.Records;
        }

        private static bool TryCreateRoute(string rawHost, int? port, KmsRouteSource source, out KmsRoute route)
        {
            route = null;
            string host = string.Empty;
            if (!string.IsNullOrEmpty(rawHost))
            {
                string error;
                if (!EndpointValidator.TryValidateHost(rawHost, out host, out error))
                {
                    return false;
                }
            }

            if (port.HasValue && (port.Value < 1 || port.Value > 65535))
            {
                return false;
            }

            route = new KmsRoute(host, port, source, false);
            return true;
        }

        private static bool TryConvertPort(object value, out int? port)
        {
            port = null;
            if (value == null)
            {
                return true;
            }

            string text = BoundExternalString(Convert.ToString(value, CultureInfo.InvariantCulture));
            if (text.Length == 0)
            {
                return true;
            }

            int parsed;
            string error;
            if (!EndpointValidator.TryValidatePort(text, out parsed, out error))
            {
                return false;
            }

            port = parsed;
            return true;
        }

        private static int? ReadNullablePort(WmiQueryRow item, string propertyName)
        {
            object value = ReadValue(item, propertyName);
            if (value == null)
            {
                return null;
            }

            uint converted;
            try
            {
                converted = Convert.ToUInt32(value, CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
                return -1;
            }
            catch (InvalidCastException)
            {
                return -1;
            }
            catch (OverflowException)
            {
                return -1;
            }

            if (converted == 0)
            {
                return null;
            }

            return converted > 65535 ? -1 : (int)converted;
        }

        private static string ReadSafeString(WmiQueryRow item, string propertyName)
        {
            return CleanExternalString(Convert.ToString(ReadValue(item, propertyName), CultureInfo.InvariantCulture));
        }

        private static string ReadRouteString(WmiQueryRow item, string propertyName)
        {
            return BoundExternalString(Convert.ToString(ReadValue(item, propertyName), CultureInfo.InvariantCulture));
        }

        internal static bool TryConvertRequiredBoolean(object value, out bool result)
        {
            if (value is bool)
            {
                result = (bool)value;
                return true;
            }

            result = false;
            return false;
        }

        private static bool TryReadRequiredBoolean(WmiQueryRow item, string propertyName, out bool result)
        {
            return TryConvertRequiredBoolean(ReadValue(item, propertyName), out result);
        }

        private static bool TryReadUInt32(WmiQueryRow item, string propertyName, out uint result)
        {
            result = 0;
            object value = ReadValue(item, propertyName);
            if (value == null)
            {
                return false;
            }

            try
            {
                result = Convert.ToUInt32(value, CultureInfo.InvariantCulture);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
            catch (InvalidCastException)
            {
                return false;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        private static object ReadValue(WmiQueryRow item, string propertyName)
        {
            return item == null ? null : item.GetValue(propertyName);
        }

        private static string CleanExternalString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            string trimmed = value.Trim();
            int maximum = Math.Min(trimmed.Length, 512);
            char[] buffer = new char[maximum];
            int length = 0;
            for (int index = 0; index < maximum; index++)
            {
                if (!char.IsControl(trimmed[index]))
                {
                    buffer[length++] = trimmed[index];
                }
            }

            return new string(buffer, 0, length);
        }

        private static string BoundExternalString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value.Length <= 512 ? value : value.Substring(0, 512);
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static void AddError(ICollection<InventoryError> errors, string code, string message)
        {
            foreach (InventoryError existing in errors)
            {
                if (string.Equals(existing.Code, code, StringComparison.Ordinal))
                {
                    return;
                }
            }

            errors.Add(new InventoryError(code, message));
        }
    }
}
