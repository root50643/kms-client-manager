using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Threading.Tasks;

namespace KmsClientManager
{
    public static class AdministratorContext
    {
        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    if (identity == null)
                    {
                        return false;
                    }

                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch (SystemException)
            {
                return false;
            }
        }
    }

    public sealed class ElevationResult
    {
        internal ElevationResult(bool started, bool cancelled, int exitCode, string error)
        {
            Started = started;
            Cancelled = cancelled;
            ExitCode = exitCode;
            Error = error;
        }

        public bool Started { get; private set; }

        public bool Cancelled { get; private set; }

        public int ExitCode { get; private set; }

        public string Error { get; private set; }
    }

    public static class ElevationLauncher
    {
        private const int ErrorCancelled = 1223;

        public static Task<ElevationResult> RunAsync(ElevatedRequest request)
        {
            string arguments = ElevatedCommandLine.CreateArguments(request);
            return Task.Run(() => Run(arguments));
        }

        private static ElevationResult Run(string arguments)
        {
            string executablePath = GetExecutablePath();
            if (string.IsNullOrEmpty(executablePath))
            {
                return new ElevationResult(false, false, ActionExitCode.UnexpectedFailure,
                    "The application executable path could not be resolved.");
            }

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                WindowStyle = ProcessWindowStyle.Normal
            };

            try
            {
                using (Process process = Process.Start(startInfo))
                {
                    if (process == null)
                    {
                        return new ElevationResult(false, false, ActionExitCode.UnexpectedFailure,
                            "The elevated process could not be started.");
                    }

                    process.WaitForExit();
                    return new ElevationResult(true, false, process.ExitCode, null);
                }
            }
            catch (Win32Exception exception)
            {
                if (IsUserCancellationError(exception.NativeErrorCode))
                {
                    return new ElevationResult(false, true, ActionExitCode.ElevationRequired,
                        "The administrator approval request was cancelled.");
                }

                return new ElevationResult(false, false, ActionExitCode.UnexpectedFailure,
                    "The elevated process could not be started.");
            }
            catch (InvalidOperationException)
            {
                return new ElevationResult(false, false, ActionExitCode.UnexpectedFailure,
                    "The elevated process could not be started.");
            }
        }

        internal static bool IsUserCancellationError(int nativeErrorCode)
        {
            return nativeErrorCode == ErrorCancelled;
        }

        private static string GetExecutablePath()
        {
            Assembly entryAssembly = Assembly.GetEntryAssembly();
            if (entryAssembly != null && !string.IsNullOrEmpty(entryAssembly.Location))
            {
                return entryAssembly.Location;
            }

            try
            {
                using (Process process = Process.GetCurrentProcess())
                {
                    return process.MainModule == null ? null : process.MainModule.FileName;
                }
            }
            catch (Exception exception) when (
                exception is InvalidOperationException
                || exception is Win32Exception
                || exception is NotSupportedException)
            {
                return null;
            }
        }
    }
}
