using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace KmsClientManager
{
    internal class OfficeLicensingActions
    {
        private const int RouteReadAttempts = 3;
        private const int RouteReadDelayMilliseconds = 150;
        private readonly OfficeScriptExecutor scriptExecutor;
        private readonly Action<int> delay;

        internal OfficeLicensingActions()
            : this(new OfficeScriptExecutor(), Thread.Sleep)
        {
        }

        internal OfficeLicensingActions(OfficeScriptExecutor scriptExecutor)
            : this(scriptExecutor, Thread.Sleep)
        {
        }

        internal OfficeLicensingActions(OfficeScriptExecutor scriptExecutor, Action<int> delay)
        {
            this.scriptExecutor = scriptExecutor ?? throw new ArgumentNullException("scriptExecutor");
            this.delay = delay ?? throw new ArgumentNullException("delay");
        }

        internal virtual ActionResult Execute(
            ElevatedRequest request,
            InventorySnapshot initialInventory,
            string trustedScriptPath,
            Func<InventorySnapshot> readInventory)
        {
            KmsRoute originalRoute = initialInventory.OfficeRoute;
            IList<string> expectedProductIds = GetExactEligibleProductIds(initialInventory);
            bool routeMayHaveChanged = false;

            try
            {
                if (expectedProductIds.Count == 0 || !initialInventory.OfficeRouteIsAuthoritative)
                {
                    throw new LicensingOperationException("OFFICE_ROUTE_PROVIDER_UNAVAILABLE");
                }

                if (initialInventory.OfficeEligibility == null || !initialInventory.OfficeEligibility.IsEligible)
                {
                    throw new LicensingOperationException("OFFICE_ELIGIBILITY_CHANGED");
                }

                switch (request.Action)
                {
                    case ElevatedAction.SetActivate:
                        routeMayHaveChanged = true;
                        EnsureSucceeded(scriptExecutor.SetHost(trustedScriptPath, request.Host), "OFFICE_SET_HOST_FAILED");
                        EnsureSucceeded(scriptExecutor.SetPort(trustedScriptPath, request.Port), "OFFICE_SET_PORT_FAILED");
                        VerifyConfiguredRoute(readInventory, expectedProductIds, request.Host, request.Port);
                        EnsureSucceeded(scriptExecutor.Activate(trustedScriptPath), "OFFICE_ACTIVATION_FAILED");
                        VerifyLicensed(readInventory(), expectedProductIds);
                        return ActionResult.Success(
                            ProductTarget.Office,
                            "OFFICE_SET_AND_ACTIVATED",
                            "The Office KMS route was verified and Office is licensed.");

                    case ElevatedAction.Activate:
                        EnsureSucceeded(scriptExecutor.Activate(trustedScriptPath), "OFFICE_ACTIVATION_FAILED");
                        VerifyLicensed(readInventory(), expectedProductIds);
                        return ActionResult.Success(
                            ProductTarget.Office,
                            "OFFICE_ACTIVATED",
                            "Office activation was verified from the current licensing state.");

                    case ElevatedAction.Restore:
                        routeMayHaveChanged = true;
                        EnsureSucceeded(scriptExecutor.RemoveHost(trustedScriptPath), "OFFICE_CLEAR_HOST_FAILED");
                        VerifyDnsDiscovery(readInventory, expectedProductIds);
                        EnsureSucceeded(scriptExecutor.Activate(trustedScriptPath), "OFFICE_ACTIVATION_FAILED");
                        VerifyLicensed(readInventory(), expectedProductIds);
                        return ActionResult.Success(
                            ProductTarget.Office,
                            "OFFICE_DNS_RESTORED",
                            "Office DNS discovery was restored and activation was verified.");

                    default:
                        return ActionResult.Failure(
                            ProductTarget.Office,
                            "OFFICE_ACTION_UNSUPPORTED",
                            "The requested Office licensing action is not supported.");
                }
            }
            catch (LicensingOperationException exception)
            {
                bool rollbackVerified = !routeMayHaveChanged
                    || TryRollback(trustedScriptPath, originalRoute, expectedProductIds, readInventory);
                return ActionResult.Failure(
                    ProductTarget.Office,
                    exception.SafeCode,
                    BuildFailureMessage("The Office licensing operation did not complete.", rollbackVerified));
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                bool rollbackVerified = !routeMayHaveChanged
                    || TryRollback(trustedScriptPath, originalRoute, expectedProductIds, readInventory);
                return ActionResult.Failure(
                    ProductTarget.Office,
                    "OFFICE_ACTION_FAILED",
                    BuildFailureMessage("The Office licensing operation failed safely.", rollbackVerified));
            }
        }

        private static void EnsureSucceeded(OfficeProcessResult result, string failureCode)
        {
            if (result == null)
            {
                throw new LicensingOperationException(failureCode);
            }

            if (result.TimedOut)
            {
                throw new LicensingOperationException("OFFICE_SCRIPT_TIMEOUT");
            }

            if (!result.Started)
            {
                throw new LicensingOperationException("OFFICE_SCRIPT_START_FAILED");
            }

            if (!string.IsNullOrEmpty(result.SafeErrorCode))
            {
                throw new LicensingOperationException(failureCode + "_" + result.SafeErrorCode);
            }

            if (result.ExitCode != 0)
            {
                throw new LicensingOperationException(failureCode);
            }
        }

        private void VerifyConfiguredRoute(
            Func<InventorySnapshot> readInventory,
            IList<string> expectedProductIds,
            string host,
            int port)
        {
            string failureCode = "OFFICE_ROUTE_PROVIDER_UNAVAILABLE";
            for (int attempt = 0; attempt < RouteReadAttempts; attempt++)
            {
                InventorySnapshot inventory = readInventory();
                failureCode = GetConfiguredRouteFailureCode(inventory, expectedProductIds, host, port);
                if (failureCode == null)
                {
                    return;
                }

                DelayBeforeRetry(attempt);
            }

            throw new LicensingOperationException(failureCode);
        }

        private void VerifyDnsDiscovery(
            Func<InventorySnapshot> readInventory,
            IList<string> expectedProductIds)
        {
            string failureCode = "OFFICE_ROUTE_PROVIDER_UNAVAILABLE";
            for (int attempt = 0; attempt < RouteReadAttempts; attempt++)
            {
                InventorySnapshot inventory = readInventory();
                failureCode = GetDnsRouteFailureCode(inventory, expectedProductIds);
                if (failureCode == null)
                {
                    return;
                }

                DelayBeforeRetry(attempt);
            }

            throw new LicensingOperationException(failureCode);
        }

        private static void VerifyLicensed(InventorySnapshot inventory, IList<string> expectedProductIds)
        {
            string productFailure = GetProductIdentityFailureCode(inventory, expectedProductIds);
            if (productFailure != null)
            {
                throw new LicensingOperationException(productFailure);
            }

            if (inventory.OfficeEligibility == null || !inventory.OfficeEligibility.IsEligible)
            {
                throw new LicensingOperationException("OFFICE_ELIGIBILITY_CHANGED");
            }

            foreach (ProductLicenseRecord product in inventory.OfficeProducts)
            {
                if (product.State != LicenseState.Licensed)
                {
                    throw new LicensingOperationException("OFFICE_NOT_LICENSED");
                }
            }
        }

        private bool TryRollback(
            string scriptPath,
            KmsRoute originalRoute,
            IList<string> expectedProductIds,
            Func<InventorySnapshot> readInventory)
        {
            try
            {
                if (IsExplicitRoute(originalRoute))
                {
                    string normalizedHost;
                    string validationError;
                    if (!EndpointValidator.TryValidateHost(
                        originalRoute.Host,
                        out normalizedHost,
                        out validationError))
                    {
                        return false;
                    }

                    EnsureSucceeded(scriptExecutor.SetHost(scriptPath, normalizedHost), "OFFICE_ROLLBACK_HOST_FAILED");
                    int expectedPort = originalRoute.Port ?? 1688;
                    string portText = expectedPort.ToString(CultureInfo.InvariantCulture);
                    int validatedPort;
                    if (!EndpointValidator.TryValidatePort(portText, out validatedPort, out validationError))
                    {
                        return false;
                    }

                    EnsureSucceeded(scriptExecutor.SetPort(scriptPath, validatedPort), "OFFICE_ROLLBACK_PORT_FAILED");

                    return TryVerifyConfiguredRoute(
                        readInventory,
                        expectedProductIds,
                        normalizedHost,
                        expectedPort);
                }

                EnsureSucceeded(scriptExecutor.RemoveHost(scriptPath), "OFFICE_ROLLBACK_DNS_FAILED");
                if (IsPortOnlyRoute(originalRoute))
                {
                    string validationError;
                    int validatedPort;
                    if (!EndpointValidator.TryValidatePort(
                        originalRoute.Port.Value.ToString(CultureInfo.InvariantCulture),
                        out validatedPort,
                        out validationError))
                    {
                        return false;
                    }

                    EnsureSucceeded(
                        scriptExecutor.SetPort(scriptPath, validatedPort),
                        "OFFICE_ROLLBACK_PORT_FAILED");
                }

                return TryVerifyDnsRoute(
                    readInventory,
                    expectedProductIds,
                    IsPortOnlyRoute(originalRoute) ? originalRoute.Port : null);
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                return false;
            }
        }

        private bool TryVerifyConfiguredRoute(
            Func<InventorySnapshot> readInventory,
            IList<string> expectedProductIds,
            string host,
            int port)
        {
            for (int attempt = 0; attempt < RouteReadAttempts; attempt++)
            {
                if (GetConfiguredRouteFailureCode(readInventory(), expectedProductIds, host, port) == null)
                {
                    return true;
                }

                DelayBeforeRetry(attempt);
            }

            return false;
        }

        private bool TryVerifyDnsRoute(
            Func<InventorySnapshot> readInventory,
            IList<string> expectedProductIds,
            int? expectedPort)
        {
            for (int attempt = 0; attempt < RouteReadAttempts; attempt++)
            {
                InventorySnapshot inventory = readInventory();
                if (GetDnsRouteFailureCode(inventory, expectedProductIds) == null
                    && (!expectedPort.HasValue || inventory.OfficeRoute.Port == expectedPort))
                {
                    return true;
                }

                DelayBeforeRetry(attempt);
            }

            return false;
        }

        private void DelayBeforeRetry(int completedAttempt)
        {
            if (completedAttempt + 1 < RouteReadAttempts)
            {
                delay(RouteReadDelayMilliseconds);
            }
        }

        private static string GetConfiguredRouteFailureCode(
            InventorySnapshot inventory,
            IList<string> expectedProductIds,
            string host,
            int port)
        {
            string productFailure = GetProductIdentityFailureCode(inventory, expectedProductIds);
            if (productFailure != null)
            {
                return productFailure;
            }

            if (!inventory.OfficeRouteIsAuthoritative || inventory.OfficeRoute == null)
            {
                return "OFFICE_ROUTE_PROVIDER_UNAVAILABLE";
            }

            KmsRoute route = inventory.OfficeRoute;
            if (route.IsAmbiguous)
            {
                return "OFFICE_ROUTE_PROVIDER_AMBIGUOUS";
            }

            if (route.Source != KmsRouteSource.Configured)
            {
                return "OFFICE_ROUTE_SOURCE_MISMATCH";
            }

            if (string.IsNullOrEmpty(route.Host))
            {
                return "OFFICE_ROUTE_HOST_MISSING";
            }

            if (!string.Equals(route.Host, host, StringComparison.OrdinalIgnoreCase))
            {
                return "OFFICE_ROUTE_HOST_MISMATCH";
            }

            if (!route.Port.HasValue)
            {
                return "OFFICE_ROUTE_PORT_MISSING";
            }

            if (route.Port.Value != port)
            {
                return "OFFICE_ROUTE_PORT_MISMATCH";
            }

            return inventory.OfficeEligibility == null || !inventory.OfficeEligibility.IsEligible
                ? "OFFICE_ELIGIBILITY_CHANGED"
                : null;
        }

        private static string GetDnsRouteFailureCode(
            InventorySnapshot inventory,
            IList<string> expectedProductIds)
        {
            string productFailure = GetProductIdentityFailureCode(inventory, expectedProductIds);
            if (productFailure != null)
            {
                return productFailure;
            }

            if (!inventory.OfficeRouteIsAuthoritative || inventory.OfficeRoute == null)
            {
                return "OFFICE_ROUTE_PROVIDER_UNAVAILABLE";
            }

            KmsRoute route = inventory.OfficeRoute;
            if (route.IsAmbiguous)
            {
                return "OFFICE_ROUTE_PROVIDER_AMBIGUOUS";
            }

            if (route.Source == KmsRouteSource.None)
            {
                if (!string.IsNullOrEmpty(route.Host))
                {
                    return "OFFICE_DNS_ROUTE_MISMATCH";
                }
            }
            else if (route.Source != KmsRouteSource.DnsDiscovered)
            {
                return "OFFICE_DNS_ROUTE_MISMATCH";
            }

            return inventory.OfficeEligibility == null || !inventory.OfficeEligibility.IsEligible
                ? "OFFICE_ELIGIBILITY_CHANGED"
                : null;
        }

        private static string GetProductIdentityFailureCode(
            InventorySnapshot inventory,
            IList<string> expectedProductIds)
        {
            if (inventory == null || expectedProductIds == null || expectedProductIds.Count == 0)
            {
                return "OFFICE_STATE_REREAD_FAILED";
            }

            HashSet<string> expected = new HashSet<string>(expectedProductIds, StringComparer.OrdinalIgnoreCase);
            HashSet<string> actual = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ProductLicenseRecord product in inventory.OfficeProducts)
            {
                Guid parsed;
                if (product == null
                    || product.Channel != LicenseChannel.VolumeKmsClient
                    || !Guid.TryParse(product.ProductId, out parsed)
                    || !actual.Add(parsed.ToString("D")))
                {
                    return "OFFICE_PRODUCT_SET_CHANGED";
                }
            }

            return actual.SetEquals(expected) ? null : "OFFICE_PRODUCT_SET_CHANGED";
        }

        private static IList<string> GetExactEligibleProductIds(InventorySnapshot inventory)
        {
            List<string> identifiers = new List<string>();
            if (inventory == null)
            {
                return identifiers;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ProductLicenseRecord product in inventory.OfficeProducts)
            {
                Guid parsed;
                if (product == null
                    || product.Channel != LicenseChannel.VolumeKmsClient
                    || !Guid.TryParse(product.ProductId, out parsed))
                {
                    return new List<string>();
                }

                string canonical = parsed.ToString("D");
                if (!seen.Add(canonical))
                {
                    return new List<string>();
                }

                identifiers.Add(canonical);
            }

            return identifiers;
        }

        private static bool IsExplicitRoute(KmsRoute route)
        {
            return route != null
                && !route.IsAmbiguous
                && !string.IsNullOrEmpty(route.Host)
                && route.Source != KmsRouteSource.None
                && route.Source != KmsRouteSource.DnsDiscovered;
        }

        private static bool IsPortOnlyRoute(KmsRoute route)
        {
            return route != null
                && !route.IsAmbiguous
                && string.IsNullOrEmpty(route.Host)
                && route.Port.HasValue
                && route.Port.Value >= 1
                && route.Port.Value <= 65535;
        }

        private static string BuildFailureMessage(string message, bool rollbackVerified)
        {
            return rollbackVerified
                ? message + " The previous KMS route was preserved or restored."
                : message + " The previous KMS route could not be verified after rollback.";
        }
    }

    internal static class OfficeScriptPolicy
    {
        private static readonly string[] OfficeRelativePaths =
        {
            @"Microsoft Office\Office16\OSPP.VBS",
            @"Microsoft Office\root\Office16\OSPP.VBS"
        };

        internal static bool TryResolve(string coreProvidedPath, out string trustedPath)
        {
            trustedPath = null;
            if (string.IsNullOrWhiteSpace(coreProvidedPath))
            {
                return false;
            }

            string candidate;
            try
            {
                candidate = Path.GetFullPath(coreProvidedPath);
            }
            catch (Exception exception) when (
                exception is ArgumentException
                || exception is NotSupportedException
                || exception is PathTooLongException)
            {
                return false;
            }

            foreach (string programFilesRoot in GetProgramFilesRoots())
            {
                foreach (string relativePath in OfficeRelativePaths)
                {
                    string allowedPath = Path.GetFullPath(Path.Combine(programFilesRoot, relativePath));
                    if (!string.Equals(candidate, allowedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!TrustedPathResolver.IsTrustedExistingFile(programFilesRoot, candidate))
                    {
                        return false;
                    }

                    trustedPath = candidate;
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<string> GetProgramFilesRoots()
        {
            HashSet<string> roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrWhiteSpace(programFiles))
            {
                roots.Add(Path.GetFullPath(programFiles));
            }

            if (!string.IsNullOrWhiteSpace(programFilesX86))
            {
                roots.Add(Path.GetFullPath(programFilesX86));
            }

            return roots;
        }

    }

    internal class OfficeScriptExecutor
    {
        private const int DefaultTimeoutMilliseconds = 60000;

        private readonly int timeoutMilliseconds;

        internal OfficeScriptExecutor()
            : this(DefaultTimeoutMilliseconds)
        {
        }

        internal OfficeScriptExecutor(int timeoutMilliseconds)
        {
            if (timeoutMilliseconds <= 0 || timeoutMilliseconds > DefaultTimeoutMilliseconds)
            {
                throw new ArgumentOutOfRangeException("timeoutMilliseconds");
            }

            this.timeoutMilliseconds = timeoutMilliseconds;
        }

        internal virtual OfficeProcessResult SetHost(string scriptPath, string host)
        {
            string normalizedHost;
            string error;
            if (!EndpointValidator.TryValidateHost(host, out normalizedHost, out error))
            {
                return OfficeProcessResult.NotStarted();
            }

            return Run(scriptPath, "/sethst:" + normalizedHost);
        }

        internal virtual OfficeProcessResult SetPort(string scriptPath, int port)
        {
            int normalizedPort;
            string error;
            if (!EndpointValidator.TryValidatePort(
                port.ToString(CultureInfo.InvariantCulture),
                out normalizedPort,
                out error))
            {
                return OfficeProcessResult.NotStarted();
            }

            return Run(scriptPath, "/setprt:" + normalizedPort.ToString(CultureInfo.InvariantCulture));
        }

        internal virtual OfficeProcessResult RemoveHost(string scriptPath)
        {
            return Run(scriptPath, "/remhst");
        }

        internal virtual OfficeProcessResult Activate(string scriptPath)
        {
            return Run(scriptPath, "/act");
        }

        private OfficeProcessResult Run(string scriptPath, string fixedOfficeArgument)
        {
            string trustedPath;
            if (!OfficeScriptPolicy.TryResolve(scriptPath, out trustedPath))
            {
                return OfficeProcessResult.NotStarted();
            }

            string cscriptPath = OfficeCscriptPathSelector.SelectForCurrentSystem(trustedPath);
            if (!File.Exists(cscriptPath))
            {
                return OfficeProcessResult.NotStarted();
            }

            SafeOfficeErrorCodeCollector errorCodeCollector = new SafeOfficeErrorCodeCollector();
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = cscriptPath,
                Arguments = "//B //NoLogo " + Quote(trustedPath) + " " + fixedOfficeArgument,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(trustedPath)
            };

            try
            {
                using (Process process = new Process { StartInfo = startInfo })
                {
                    process.OutputDataReceived += (sender, eventArgs) => errorCodeCollector.Observe(eventArgs.Data);
                    process.ErrorDataReceived += (sender, eventArgs) => errorCodeCollector.Observe(eventArgs.Data);

                    if (!process.Start())
                    {
                        return OfficeProcessResult.NotStarted();
                    }

                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(timeoutMilliseconds))
                    {
                        TryKill(process);
                        return OfficeProcessResult.Timeout();
                    }

                    process.WaitForExit();
                    return OfficeProcessResult.Completed(process.ExitCode, errorCodeCollector.SafeErrorCode);
                }
            }
            catch (Exception exception) when (
                exception is Win32Exception
                || exception is InvalidOperationException
                || exception is IOException
                || exception is UnauthorizedAccessException)
            {
                return OfficeProcessResult.NotStarted();
            }
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
            catch (Exception exception) when (
                exception is InvalidOperationException
                || exception is Win32Exception
                || exception is NotSupportedException)
            {
                // The caller still receives a timeout result. No process output is retained.
            }
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", string.Empty) + "\"";
        }
    }

    internal static class OfficeCscriptPathSelector
    {
        internal static string SelectForCurrentSystem(string trustedOfficeScriptPath)
        {
            return Select(
                trustedOfficeScriptPath,
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.SystemDirectory,
                Environment.Is64BitOperatingSystem);
        }

        internal static string Select(
            string officeScriptPath,
            string programFiles,
            string programFilesX86,
            string windowsDirectory,
            string systemDirectory,
            bool is64BitOperatingSystem)
        {
            RegistryView? view = OfficeRegistryViewSelector.Select(
                officeScriptPath,
                programFiles,
                programFilesX86,
                is64BitOperatingSystem);
            if (!view.HasValue
                || string.IsNullOrWhiteSpace(systemDirectory)
                || string.IsNullOrWhiteSpace(windowsDirectory))
            {
                return string.Empty;
            }

            if (is64BitOperatingSystem && view.Value == RegistryView.Registry32)
            {
                return Path.Combine(windowsDirectory, "SysWOW64", "cscript.exe");
            }

            return Path.Combine(systemDirectory, "cscript.exe");
        }
    }

    internal sealed class SafeOfficeErrorCodeCollector
    {
        private static readonly Regex ErrorCodePattern = new Regex(
            @"(?<![0-9A-Fa-f])0[xX][0-9A-Fa-f]{8}(?![0-9A-Fa-f])",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private readonly object gate = new object();
        private string safeErrorCode;

        internal string SafeErrorCode
        {
            get
            {
                lock (gate)
                {
                    return safeErrorCode;
                }
            }
        }

        internal void Observe(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            lock (gate)
            {
                if (safeErrorCode != null)
                {
                    return;
                }

                foreach (Match match in ErrorCodePattern.Matches(value))
                {
                    string candidate = "0x" + match.Value.Substring(2).ToUpperInvariant();
                    if (!string.Equals(candidate, "0x00000000", StringComparison.Ordinal))
                    {
                        safeErrorCode = candidate;
                        return;
                    }
                }
            }
        }
    }

    internal sealed class OfficeProcessResult
    {
        private OfficeProcessResult(bool started, bool timedOut, int exitCode, string safeErrorCode)
        {
            Started = started;
            TimedOut = timedOut;
            ExitCode = exitCode;
            SafeErrorCode = safeErrorCode;
        }

        internal bool Started { get; private set; }

        internal bool TimedOut { get; private set; }

        internal int ExitCode { get; private set; }

        internal string SafeErrorCode { get; private set; }

        internal static OfficeProcessResult Completed(int exitCode, string safeErrorCode)
        {
            return new OfficeProcessResult(true, false, exitCode, safeErrorCode);
        }

        internal static OfficeProcessResult Timeout()
        {
            return new OfficeProcessResult(true, true, -1, null);
        }

        internal static OfficeProcessResult NotStarted()
        {
            return new OfficeProcessResult(false, false, -1, null);
        }
    }

}
