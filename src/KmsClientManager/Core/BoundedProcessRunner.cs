using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KmsClientManager
{
    internal sealed class BoundedProcessResult
    {
        internal bool Started { get; set; }

        internal bool TimedOut { get; set; }

        internal bool Cancelled { get; set; }

        internal bool OutputTruncated { get; set; }

        internal bool OutputIncomplete { get; set; }

        internal int ExitCode { get; set; }

        internal string Output { get; set; }
    }

    internal static class BoundedProcessRunner
    {
        internal static BoundedProcessResult Run(
            string executable,
            string arguments,
            string workingDirectory,
            TimeSpan timeout,
            int maximumOutputCharacters,
            CancellationToken cancellationToken)
        {
            BoundedProcessResult result = new BoundedProcessResult { Output = string.Empty, ExitCode = -1 };
            if (maximumOutputCharacters < 1)
            {
                return result;
            }

            object outputLock = new object();
            StringBuilder output = new StringBuilder(Math.Min(maximumOutputCharacters, 4096));
            bool truncated = false;

            using (Process process = new Process())
            {
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = arguments,
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                Task<bool> outputTask = null;
                Task<bool> errorTask = null;
                try
                {
                    result.Started = process.Start();
                    if (!result.Started)
                    {
                        return result;
                    }

                    outputTask = Task.Factory.StartNew(
                        () => DrainOutput(
                            process.StandardOutput,
                            output,
                            outputLock,
                            maximumOutputCharacters,
                            delegate { truncated = true; }),
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);
                    errorTask = Task.Factory.StartNew(
                        () => DrainWithoutRetention(process.StandardError),
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);

                    Stopwatch stopwatch = Stopwatch.StartNew();
                    while (!process.WaitForExit(100))
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            result.Cancelled = true;
                            TryKill(process);
                            break;
                        }

                        if (stopwatch.Elapsed >= timeout)
                        {
                            result.TimedOut = true;
                            TryKill(process);
                            break;
                        }
                    }

                    if (!result.Cancelled && !result.TimedOut)
                    {
                        process.WaitForExit();
                        result.ExitCode = process.ExitCode;
                    }
                    else
                    {
                        process.WaitForExit(2000);
                    }

                    result.OutputIncomplete = !WaitForReaders(outputTask, errorTask);
                }
                catch (InvalidOperationException)
                {
                    result.OutputIncomplete = result.Started;
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    result.OutputIncomplete = result.Started;
                }

                lock (outputLock)
                {
                    result.Output = output.ToString();
                    result.OutputTruncated = truncated;
                }
            }

            return result;
        }

        private static bool DrainOutput(
            TextReader reader,
            StringBuilder output,
            object outputLock,
            int maximumOutputCharacters,
            Action markTruncated)
        {
            char[] buffer = new char[4096];
            try
            {
                int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                {
                    lock (outputLock)
                    {
                        int remaining = maximumOutputCharacters - output.Length;
                        int count = Math.Min(Math.Max(remaining, 0), read);
                        if (count > 0)
                        {
                            output.Append(buffer, 0, count);
                        }

                        if (count < read)
                        {
                            markTruncated();
                        }
                    }
                }

                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static bool DrainWithoutRetention(TextReader reader)
        {
            char[] buffer = new char[4096];
            try
            {
                while (reader.Read(buffer, 0, buffer.Length) > 0)
                {
                    // Deliberately discard stderr to avoid retaining account or tenant data.
                }

                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static bool WaitForReaders(Task<bool> outputTask, Task<bool> errorTask)
        {
            if (outputTask == null || errorTask == null)
            {
                return false;
            }

            try
            {
                bool completed = Task.WaitAll(new Task[] { outputTask, errorTask }, 2000);
                return completed && outputTask.Result && errorTask.Result;
            }
            catch (AggregateException)
            {
                return false;
            }
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
        }
    }
}
