using System;
using System.Globalization;
using System.Management;

namespace KmsClientManager
{
    internal class WindowsLicensingActions
    {
        private readonly WindowsWmiClient wmiClient;

        internal WindowsLicensingActions()
            : this(new WindowsWmiClient())
        {
        }

        internal WindowsLicensingActions(WindowsWmiClient wmiClient)
        {
            this.wmiClient = wmiClient ?? throw new ArgumentNullException("wmiClient");
        }

        internal virtual ActionResult Execute(
            ElevatedRequest request,
            InventorySnapshot initialInventory,
            Func<InventorySnapshot> readInventory)
        {
            Guid activationId;
            if (!Guid.TryParse(initialInventory.WindowsEligibility.ProductId, out activationId))
            {
                return ActionResult.Failure(
                    ProductTarget.Windows,
                    "WINDOWS_PRODUCT_ID_INVALID",
                    "The eligible Windows product identifier could not be verified.");
            }

            WindowsRouteState originalRoute;
            try
            {
                originalRoute = wmiClient.ReadRoute();
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                return ActionResult.Failure(
                    ProductTarget.Windows,
                    "WINDOWS_ROUTE_SNAPSHOT_FAILED",
                    "The current Windows KMS route could not be captured safely.");
            }

            bool routeMayHaveChanged = false;
            try
            {
                switch (request.Action)
                {
                    case ElevatedAction.SetActivate:
                        routeMayHaveChanged = true;
                        wmiClient.SetRoute(request.Host, request.Port);
                        VerifyDirectRoute(request.Host, request.Port);
                        VerifyInventoryRoute(readInventory(), request.Host, request.Port);
                        wmiClient.Activate(activationId);
                        VerifyLicensed(readInventory(), activationId);
                        return ActionResult.Success(
                            ProductTarget.Windows,
                            "WINDOWS_SET_AND_ACTIVATED",
                            "The Windows KMS route was verified and Windows is licensed.");

                    case ElevatedAction.Activate:
                        wmiClient.Activate(activationId);
                        VerifyLicensed(readInventory(), activationId);
                        return ActionResult.Success(
                            ProductTarget.Windows,
                            "WINDOWS_ACTIVATED",
                            "Windows activation was verified from the current licensing state.");

                    case ElevatedAction.Restore:
                        routeMayHaveChanged = true;
                        wmiClient.ClearRoute();
                        VerifyDirectDnsDiscovery();
                        VerifyInventoryDnsDiscovery(readInventory());
                        wmiClient.Activate(activationId);
                        VerifyLicensed(readInventory(), activationId);
                        return ActionResult.Success(
                            ProductTarget.Windows,
                            "WINDOWS_DNS_RESTORED",
                            "Windows DNS discovery was restored and activation was verified.");

                    default:
                        return ActionResult.Failure(
                            ProductTarget.Windows,
                            "WINDOWS_ACTION_UNSUPPORTED",
                            "The requested Windows licensing action is not supported.");
                }
            }
            catch (LicensingOperationException exception)
            {
                bool rollbackVerified = !routeMayHaveChanged || TryRollback(originalRoute);
                return ActionResult.Failure(
                    ProductTarget.Windows,
                    exception.SafeCode,
                    BuildFailureMessage("The Windows licensing operation did not complete.", rollbackVerified));
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                bool rollbackVerified = !routeMayHaveChanged || TryRollback(originalRoute);
                return ActionResult.Failure(
                    ProductTarget.Windows,
                    "WINDOWS_ACTION_FAILED",
                    BuildFailureMessage("The Windows licensing operation failed safely.", rollbackVerified));
            }
        }

        private void VerifyDirectRoute(string host, int port)
        {
            WindowsRouteState route = wmiClient.ReadRoute();
            if (!string.Equals(route.Host, host, StringComparison.OrdinalIgnoreCase)
                || !route.Port.HasValue
                || route.Port.Value != port)
            {
                throw new LicensingOperationException("WINDOWS_ROUTE_VERIFY_FAILED");
            }
        }

        private void VerifyDirectDnsDiscovery()
        {
            WindowsRouteState route = wmiClient.ReadRoute();
            if (!string.IsNullOrEmpty(route.Host) || route.Port.HasValue)
            {
                throw new LicensingOperationException("WINDOWS_DNS_VERIFY_FAILED");
            }
        }

        private static void VerifyInventoryRoute(InventorySnapshot inventory, string host, int port)
        {
            KmsRoute route = inventory == null ? null : inventory.WindowsRoute;
            if (route == null
                || route.IsAmbiguous
                || !string.Equals(route.Host, host, StringComparison.OrdinalIgnoreCase)
                || !route.Port.HasValue
                || route.Port.Value != port)
            {
                throw new LicensingOperationException("WINDOWS_ROUTE_REREAD_FAILED");
            }
        }

        private static void VerifyInventoryDnsDiscovery(InventorySnapshot inventory)
        {
            KmsRoute route = inventory == null ? null : inventory.WindowsRoute;
            if (route == null
                || route.IsAmbiguous
                || (route.Source != KmsRouteSource.None && route.Source != KmsRouteSource.DnsDiscovered))
            {
                throw new LicensingOperationException("WINDOWS_DNS_REREAD_FAILED");
            }
        }

        private static void VerifyLicensed(InventorySnapshot inventory, Guid activationId)
        {
            if (inventory == null)
            {
                throw new LicensingOperationException("WINDOWS_STATE_REREAD_FAILED");
            }

            int matches = 0;
            bool isLicensed = false;
            string expectedId = activationId.ToString("D");
            foreach (ProductLicenseRecord product in inventory.WindowsProducts)
            {
                if (product != null
                    && string.Equals(product.ProductId, expectedId, StringComparison.OrdinalIgnoreCase))
                {
                    matches++;
                    isLicensed = product.State == LicenseState.Licensed;
                }
            }

            if (matches != 1 || !isLicensed)
            {
                throw new LicensingOperationException("WINDOWS_NOT_LICENSED");
            }
        }

        private bool TryRollback(WindowsRouteState originalRoute)
        {
            try
            {
                wmiClient.RestoreRoute(originalRoute);
                WindowsRouteState restoredRoute = wmiClient.ReadRoute();
                return originalRoute.Equals(restoredRoute);
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                return false;
            }
        }

        private static string BuildFailureMessage(string message, bool rollbackVerified)
        {
            return rollbackVerified
                ? message + " The previous KMS route was preserved or restored."
                : message + " The previous KMS route could not be verified after rollback.";
        }
    }

    internal sealed class WindowsRouteState : IEquatable<WindowsRouteState>
    {
        internal WindowsRouteState(string host, int? port)
        {
            Host = host ?? string.Empty;
            Port = port;
        }

        internal string Host { get; private set; }

        internal int? Port { get; private set; }

        public bool Equals(WindowsRouteState other)
        {
            return other != null
                && string.Equals(Host, other.Host, StringComparison.OrdinalIgnoreCase)
                && Port == other.Port;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as WindowsRouteState);
        }

        public override int GetHashCode()
        {
            return StringComparer.OrdinalIgnoreCase.GetHashCode(Host) ^ (Port ?? 0);
        }
    }

    internal class WindowsWmiClient
    {
        private const string LocalScopePath = @"\\.\root\cimv2";
        private static readonly TimeSpan WmiTimeout = TimeSpan.FromSeconds(8);
        private const string ServiceQuery =
            "SELECT Version, KeyManagementServiceMachine, KeyManagementServicePort "
            + "FROM SoftwareLicensingService";

        internal virtual WindowsRouteState ReadRoute()
        {
            using (ManagementObject service = FindSingle(ServiceQuery, "WINDOWS_SERVICE_NOT_UNIQUE"))
            {
                service.Get();
                string host = Convert.ToString(
                    service["KeyManagementServiceMachine"],
                    CultureInfo.InvariantCulture) ?? string.Empty;
                int? port = ToNullablePort(service["KeyManagementServicePort"]);
                return new WindowsRouteState(host.Trim(), port);
            }
        }

        internal virtual void SetRoute(string host, int port)
        {
            InvokeServiceMethod(
                "SetKeyManagementServiceMachine",
                "MachineName",
                host,
                "WINDOWS_SET_HOST_FAILED");
            InvokeServiceMethod(
                "SetKeyManagementServicePort",
                "PortNumber",
                Convert.ToUInt32(port, CultureInfo.InvariantCulture),
                "WINDOWS_SET_PORT_FAILED");
        }

        internal virtual void ClearRoute()
        {
            InvokeServiceMethod("ClearKeyManagementServiceMachine", null, null, "WINDOWS_CLEAR_HOST_FAILED");
            InvokeServiceMethod("ClearKeyManagementServicePort", null, null, "WINDOWS_CLEAR_PORT_FAILED");
        }

        internal virtual void RestoreRoute(WindowsRouteState route)
        {
            if (route == null)
            {
                throw new ArgumentNullException("route");
            }

            if (string.IsNullOrEmpty(route.Host))
            {
                InvokeServiceMethod("ClearKeyManagementServiceMachine", null, null, "WINDOWS_ROLLBACK_HOST_FAILED");
            }
            else
            {
                InvokeServiceMethod(
                    "SetKeyManagementServiceMachine",
                    "MachineName",
                    route.Host,
                    "WINDOWS_ROLLBACK_HOST_FAILED");
            }

            if (route.Port.HasValue && route.Port.Value > 0)
            {
                InvokeServiceMethod(
                    "SetKeyManagementServicePort",
                    "PortNumber",
                    Convert.ToUInt32(route.Port.Value, CultureInfo.InvariantCulture),
                    "WINDOWS_ROLLBACK_PORT_FAILED");
            }
            else
            {
                InvokeServiceMethod("ClearKeyManagementServicePort", null, null, "WINDOWS_ROLLBACK_PORT_FAILED");
            }
        }

        internal virtual void Activate(Guid activationId)
        {
            string canonicalId = activationId.ToString("D");
            string query = "SELECT ID, LicenseStatus FROM SoftwareLicensingProduct WHERE ID = '"
                + canonicalId + "'";
            using (ManagementObject product = FindSingle(query, "WINDOWS_PRODUCT_NOT_UNIQUE"))
            {
                InvokeAndCheck(product, "Activate", null, "WINDOWS_ACTIVATION_FAILED");
            }
        }

        private static void InvokeServiceMethod(
            string methodName,
            string parameterName,
            object parameterValue,
            string failureCode)
        {
            using (ManagementObject service = FindSingle(ServiceQuery, "WINDOWS_SERVICE_NOT_UNIQUE"))
            {
                ManagementBaseObject input = null;
                try
                {
                    if (parameterName != null)
                    {
                        input = service.GetMethodParameters(methodName);
                        input[parameterName] = parameterValue;
                    }

                    InvokeAndCheck(service, methodName, input, failureCode);
                }
                finally
                {
                    if (input != null)
                    {
                        input.Dispose();
                    }
                }
            }
        }

        private static void InvokeAndCheck(
            ManagementObject instance,
            string methodName,
            ManagementBaseObject input,
            string failureCode)
        {
            InvokeMethodOptions options = new InvokeMethodOptions { Timeout = WmiTimeout };
            using (ManagementBaseObject output = instance.InvokeMethod(methodName, input, options))
            {
                object returnValue = null;
                if (output != null)
                {
                    PropertyData property = output.Properties["ReturnValue"];
                    if (property != null)
                    {
                        returnValue = property.Value;
                    }
                }

                RejectKnownMethodFailure(returnValue, failureCode);
            }
        }

        internal static void RejectKnownMethodFailure(object returnValue, string failureCode)
        {
            // A Software Protection Platform provider may return without populating
            // ReturnValue. Absence is therefore indeterminate, not success; every
            // caller independently verifies the requested route or licensing postcondition.
            if (returnValue == null || returnValue == DBNull.Value)
            {
                return;
            }

            uint numericReturnValue = Convert.ToUInt32(returnValue, CultureInfo.InvariantCulture);
            if (numericReturnValue != 0)
            {
                throw new LicensingOperationException(
                    failureCode + "_0x" + numericReturnValue.ToString("X8", CultureInfo.InvariantCulture));
            }
        }

        private static ManagementObject FindSingle(string query, string failureCode)
        {
            ConnectionOptions connectionOptions = new ConnectionOptions { Timeout = WmiTimeout };
            ManagementScope scope = new ManagementScope(LocalScopePath, connectionOptions);
            scope.Connect();

            string relativePath = null;
            int matches = 0;
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                scope,
                new ObjectQuery(query),
                new EnumerationOptions
                {
                    ReturnImmediately = true,
                    Rewindable = false,
                    Timeout = WmiTimeout
                }))
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementObject result in results)
                {
                    using (result)
                    {
                        matches++;
                        if (matches == 1)
                        {
                            relativePath = result.Path.RelativePath;
                        }
                    }
                }
            }

            if (matches != 1 || string.IsNullOrEmpty(relativePath))
            {
                throw new LicensingOperationException(failureCode);
            }

            return new ManagementObject(
                scope,
                new ManagementPath(relativePath),
                new ObjectGetOptions { Timeout = WmiTimeout });
        }

        private static int? ToNullablePort(object value)
        {
            if (value == null || value == DBNull.Value)
            {
                return null;
            }

            int port = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            return port <= 0 ? (int?)null : port;
        }
    }

    internal sealed class LicensingOperationException : Exception
    {
        internal LicensingOperationException(string safeCode)
            : base("A licensing operation failed.")
        {
            SafeCode = string.IsNullOrEmpty(safeCode) ? "LICENSING_OPERATION_FAILED" : safeCode;
        }

        internal string SafeCode { get; private set; }
    }
}
