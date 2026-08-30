using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Management;
using System.Threading;

namespace KmsClientManager
{
    internal sealed class WmiQueryRow
    {
        private readonly IDictionary<string, object> values;

        internal WmiQueryRow(IDictionary<string, object> values)
        {
            this.values = new Dictionary<string, object>(values, StringComparer.OrdinalIgnoreCase);
        }

        internal object GetValue(string propertyName)
        {
            object value;
            return values.TryGetValue(propertyName, out value) ? value : null;
        }
    }

    internal sealed class WmiQueryResult
    {
        internal WmiQueryResult(bool succeeded, bool timedOut, bool isClassMissing, IList<WmiQueryRow> rows)
        {
            Succeeded = succeeded;
            TimedOut = timedOut;
            IsClassMissing = isClassMissing;
            Rows = new ReadOnlyCollection<WmiQueryRow>(new List<WmiQueryRow>(rows ?? new List<WmiQueryRow>()));
        }

        internal bool Succeeded { get; private set; }

        internal bool TimedOut { get; private set; }

        internal bool IsClassMissing { get; private set; }

        internal IList<WmiQueryRow> Rows { get; private set; }
    }

    internal static class BoundedWmiQuery
    {
        private const int MaximumRows = 256;

        internal static WmiQueryResult Execute(
            string query,
            string[] projectedProperties,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(query))
            {
                throw new ArgumentException("A fixed WMI query is required.", "query");
            }

            if (projectedProperties == null || projectedProperties.Length == 0)
            {
                throw new ArgumentException("Explicit WMI projection fields are required.", "projectedProperties");
            }

            WmiObserverOperation operation = new WmiObserverOperation(query, projectedProperties, MaximumRows);
            operation.Start();

            WmiWaitOutcome outcome = operation.Wait(timeout, cancellationToken);
            if (outcome == WmiWaitOutcome.Completed)
            {
                return operation.GetResult();
            }

            operation.Abandon();
            if (outcome == WmiWaitOutcome.Cancelled)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            return new WmiQueryResult(false, true, false, new List<WmiQueryRow>());
        }
    }

    internal enum WmiWaitOutcome
    {
        Completed = 0,
        TimedOut,
        Cancelled
    }

    internal static class WmiDeadlineWaiter
    {
        internal static WmiWaitOutcome Wait(object gate, Func<bool> isCompleted, TimeSpan timeout, CancellationToken cancellationToken)
        {
            if (gate == null)
            {
                throw new ArgumentNullException("gate");
            }

            if (isCompleted == null)
            {
                throw new ArgumentNullException("isCompleted");
            }

            if (timeout <= TimeSpan.Zero)
            {
                return WmiWaitOutcome.TimedOut;
            }

            DateTime deadline = DateTime.UtcNow.Add(timeout);
            lock (gate)
            {
                while (!isCompleted())
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return WmiWaitOutcome.Cancelled;
                    }

                    TimeSpan remaining = deadline - DateTime.UtcNow;
                    if (remaining <= TimeSpan.Zero)
                    {
                        return WmiWaitOutcome.TimedOut;
                    }

                    int waitMilliseconds = (int)Math.Min(100, Math.Max(1, remaining.TotalMilliseconds));
                    Monitor.Wait(gate, waitMilliseconds);
                }
            }

            return WmiWaitOutcome.Completed;
        }
    }

    internal sealed class WmiObserverOperation
    {
        private readonly object gate = new object();
        private readonly string query;
        private readonly string[] projectedProperties;
        private readonly int maximumRows;
        private readonly List<WmiQueryRow> rows = new List<WmiQueryRow>();
        private ManagementOperationObserver observer;
        private ManagementObjectSearcher searcher;
        private bool completed;
        private bool succeeded;
        private bool abandoned;
        private bool classMissing;

        internal WmiObserverOperation(string query, string[] projectedProperties, int maximumRows)
        {
            this.query = query;
            this.projectedProperties = (string[])projectedProperties.Clone();
            this.maximumRows = maximumRows;
        }

        internal void Start()
        {
            ThreadPool.QueueUserWorkItem(delegate { StartOnWorker(); });
        }

        internal WmiWaitOutcome Wait(TimeSpan timeout, CancellationToken cancellationToken)
        {
            return WmiDeadlineWaiter.Wait(gate, delegate { return completed; }, timeout, cancellationToken);
        }

        internal WmiQueryResult GetResult()
        {
            lock (gate)
            {
                return new WmiQueryResult(succeeded, false, classMissing, succeeded ? rows : new List<WmiQueryRow>());
            }
        }

        internal void Abandon()
        {
            ManagementOperationObserver observerToCancel;
            ManagementObjectSearcher searcherToDispose;
            lock (gate)
            {
                abandoned = true;
                succeeded = false;
                rows.Clear();
                observerToCancel = observer;
                searcherToDispose = searcher;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                TryCancel(observerToCancel);
                TryDispose(searcherToDispose);
            });
        }

        private void StartOnWorker()
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\cimv2");
                EnumerationOptions options = new EnumerationOptions();
                ManagementObjectSearcher localSearcher = new ManagementObjectSearcher(
                    scope,
                    new ObjectQuery(query),
                    options);
                ManagementOperationObserver localObserver = new ManagementOperationObserver();
                localObserver.ObjectReady += OnObjectReady;
                localObserver.Completed += OnCompleted;

                lock (gate)
                {
                    if (abandoned)
                    {
                        TryDispose(localSearcher);
                        return;
                    }

                    searcher = localSearcher;
                    observer = localObserver;
                }

                localSearcher.Get(localObserver);
            }
            catch (ManagementException exception)
            {
                Finish(false, exception.ErrorCode == ManagementStatus.InvalidClass);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Finish(false, false);
            }
            catch (UnauthorizedAccessException)
            {
                Finish(false, false);
            }
            catch (InvalidOperationException)
            {
                Finish(false, false);
            }
        }

        private void OnObjectReady(object sender, ObjectReadyEventArgs eventArgs)
        {
            bool overflow = false;
            ManagementBaseObject returnedObject = eventArgs.NewObject;
            try
            {
                Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                for (int index = 0; index < projectedProperties.Length; index++)
                {
                    string propertyName = projectedProperties[index];
                    PropertyData property = returnedObject.Properties[propertyName];
                    values[propertyName] = property == null ? null : property.Value;
                }

                lock (gate)
                {
                    if (completed || abandoned)
                    {
                        return;
                    }

                    if (rows.Count >= maximumRows)
                    {
                        overflow = true;
                    }
                    else
                    {
                        rows.Add(new WmiQueryRow(values));
                    }
                }
            }
            catch (ManagementException)
            {
                overflow = true;
            }
            catch (InvalidOperationException)
            {
                overflow = true;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                overflow = true;
            }
            finally
            {
                if (returnedObject != null)
                {
                    try
                    {
                        returnedObject.Dispose();
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    catch (System.Runtime.InteropServices.COMException)
                    {
                    }
                }
            }

            if (overflow)
            {
                Finish(false, false);
                ManagementOperationObserver currentObserver;
                lock (gate)
                {
                    currentObserver = observer;
                }

                ThreadPool.QueueUserWorkItem(delegate { TryCancel(currentObserver); });
            }
        }

        private void OnCompleted(object sender, CompletedEventArgs eventArgs)
        {
            Finish(
                eventArgs.Status == ManagementStatus.NoError,
                eventArgs.Status == ManagementStatus.InvalidClass);
        }

        private void Finish(bool operationSucceeded, bool operationClassMissing)
        {
            ManagementObjectSearcher searcherToDispose;
            lock (gate)
            {
                if (completed || abandoned)
                {
                    return;
                }

                succeeded = operationSucceeded;
                classMissing = operationClassMissing;
                if (!succeeded)
                {
                    rows.Clear();
                }

                completed = true;
                searcherToDispose = searcher;
                Monitor.PulseAll(gate);
            }

            ThreadPool.QueueUserWorkItem(delegate { TryDispose(searcherToDispose); });
        }

        private static void TryCancel(ManagementOperationObserver value)
        {
            if (value == null)
            {
                return;
            }

            try
            {
                value.Cancel();
            }
            catch (ManagementException)
            {
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.Runtime.InteropServices.COMException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static void TryDispose(ManagementObjectSearcher value)
        {
            if (value == null)
            {
                return;
            }

            try
            {
                value.Dispose();
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.Runtime.InteropServices.COMException)
            {
            }
        }
    }
}
