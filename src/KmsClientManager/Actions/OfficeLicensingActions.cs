using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace KmsClientManager
{
    internal class OfficeLicensingActions
    {
        private readonly OfficeScriptExecutor scriptExecutor;

        internal OfficeLicensingActions()
            : this(new OfficeScriptExecutor())
        {
        }

        internal OfficeLicensingActions(OfficeScriptExecutor scriptExecutor)
        {
            this.scriptExecutor = scriptExecutor ?? throw new ArgumentNullException("scriptExecutor");
        }

        internal virtual ActionResult Execute(
            ElevatedRequest request,
            InventorySnapshot initialInventory,
            string trustedScriptPath,
            Func<InventorySnapshot> readInventory)
        {
            KmsRoute originalRoute = initialInventory.OfficeRoute;
            bool routeMayHaveChanged = false;

            try
            {
                switch (request.Action)
                {
                    case ElevatedAction.SetActivate:
                        routeMayHaveChanged = true;
                        EnsureSucceeded(scriptExecutor.SetHost(trustedScriptPath, request.Host), "OFFICE_SET_HOST_FAILED");
                        EnsureSucceeded(scriptExecutor.SetPort(trustedScriptPath, request.Port), "OFFICE_SET_PORT_FAILED");
                        VerifyConfiguredRoute(readInventory(), request.Host, request.Port);
                        EnsureSucceeded(scriptExecutor.Activate(trustedScriptPath), "OFFICE_ACTIVATION_FAILED");
                        VerifyLicensed(readInventory());
                        return ActionResult.Success(
                            ProductTarget.Office,
                            "OFFICE_SET_AND_ACTIVATED",
                            "The Office KMS route was verified and Office is licensed.");

                    case ElevatedAction.Activate:
                        EnsureSucceeded(scriptExecutor.Activate(trustedScriptPath), "OFFICE_ACTIVATION_FAILED");
                        VerifyLicensed(readInventory());
                        return ActionResult.Success(
                            ProductTarget.Office,
                            "OFFICE_ACTIVATED",
                            "Office activation was verified from the current licensing state.");

                    case ElevatedAction.Restore:
                        routeMayHaveChanged = true;
                        EnsureSucceeded(scriptExecutor.RemoveHost(trustedScriptPath), "OFFICE_CLEAR_HOST_FAILED");
                        VerifyDnsDiscovery(readInventory());
                        EnsureSucceeded(scriptExecutor.Activate(trustedScriptPath), "OFFICE_ACTIVATION_FAILED");
                        VerifyLicensed(readInventory());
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
                    || TryRollback(trustedScriptPath, originalRoute, readInventory);
                return ActionResult.Failure(
                    ProductTarget.Office,
                    exception.SafeCode,
                    BuildFailureMessage("The Office licensing operation did not complete.", rollbackVerified));
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                bool rollbackVerified = !routeMayHaveChanged
                    || TryRollback(trustedScriptPath, originalRoute, readInventory);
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

        private static void VerifyConfiguredRoute(InventorySnapshot inventory, string host, int port)
        {
            KmsRoute route = inventory == null ? null : inventory.OfficeRoute;
            if (route == null
                || route.IsAmbiguous
                || !string.Equals(route.Host, host, StringComparison.OrdinalIgnoreCase)
                || !route.Port.HasValue
                || route.Port.Value != port)
            {
                throw new LicensingOperationException("OFFICE_ROUTE_REREAD_FAILED");
            }
        }

        private static void VerifyDnsDiscovery(InventorySnapshot inventory)
        {
            KmsRoute route = inventory == null ? null : inventory.OfficeRoute;
            if (route == null
                || route.IsAmbiguous
                || (route.Source != KmsRouteSource.None && route.Source != KmsRouteSource.DnsDiscovered))
            {
                throw new LicensingOperationException("OFFICE_DNS_REREAD_FAILED");
            }
        }

        private static void VerifyLicensed(InventorySnapshot inventory)
        {
            if (inventory == null)
            {
                throw new LicensingOperationException("OFFICE_STATE_REREAD_FAILED");
            }

            int matches = 0;
            foreach (ProductLicenseRecord product in inventory.OfficeProducts)
            {
                if (product == null || product.Channel != LicenseChannel.VolumeKmsClient)
                {
                    throw new LicensingOperationException("OFFICE_STATE_REREAD_FAILED");
                }

                matches++;
                if (product.State != LicenseState.Licensed)
                {
                    throw new LicensingOperationException("OFFICE_NOT_LICENSED");
                }
            }

            if (matches == 0)
            {
                throw new LicensingOperationException("OFFICE_STATE_REREAD_FAILED");
            }
        }

        private bool TryRollback(
            string scriptPath,
            KmsRoute originalRoute,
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

                    InventorySnapshot restored = readInventory();
                    KmsRoute restoredRoute = restored == null ? null : restored.OfficeRoute;
                    return restoredRoute != null
                        && !restoredRoute.IsAmbiguous
                        && string.Equals(restoredRoute.Host, normalizedHost, StringComparison.OrdinalIgnoreCase)
                        && (restoredRoute.Port ?? 1688) == expectedPort;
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

                InventorySnapshot dnsInventory = readInventory();
                KmsRoute dnsRoute = dnsInventory == null ? null : dnsInventory.OfficeRoute;
                return dnsRoute != null
                    && !dnsRoute.IsAmbiguous
                    && string.IsNullOrEmpty(dnsRoute.Host)
                    && (!IsPortOnlyRoute(originalRoute) || dnsRoute.Port == originalRoute.Port)
                    && (dnsRoute.Source == KmsRouteSource.None || dnsRoute.Source == KmsRouteSource.DnsDiscovered);
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                return false;
            }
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

            string cscriptPath = Path.Combine(Environment.SystemDirectory, "cscript.exe");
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
