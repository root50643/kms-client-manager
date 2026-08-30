using System;
using System.Globalization;

namespace KmsClientManager
{
    public enum ElevatedAction
    {
        SetActivate,
        Activate,
        Restore
    }

    public sealed class ElevatedRequest
    {
        public ElevatedRequest(ElevatedAction action, ProductTarget targets, string host, int port)
        {
            Action = action;
            Targets = targets;
            Host = host;
            Port = port;
        }

        public ElevatedAction Action { get; private set; }

        public ProductTarget Targets { get; private set; }

        public string Host { get; private set; }

        public int Port { get; private set; }

        public static ElevatedRequest CreateSetActivate(ProductTarget targets, string host, int port)
        {
            return new ElevatedRequest(ElevatedAction.SetActivate, targets, host, port);
        }

        public static ElevatedRequest CreateActivate(ProductTarget targets)
        {
            return new ElevatedRequest(ElevatedAction.Activate, targets, null, 0);
        }

        public static ElevatedRequest CreateRestore(ProductTarget targets)
        {
            return new ElevatedRequest(ElevatedAction.Restore, targets, null, 0);
        }
    }

    public static class ElevatedCommandLine
    {
        public static bool IsElevatedInvocation(string[] arguments)
        {
            return arguments != null
                && arguments.Length > 0
                && string.Equals(arguments[0], "--elevated", StringComparison.Ordinal);
        }

        public static bool TryParse(string[] arguments, out ElevatedRequest request, out string error)
        {
            request = null;
            error = null;

            if (arguments == null)
            {
                error = "No elevated arguments were supplied.";
                return false;
            }

            if (arguments.Length != 4 && arguments.Length != 8)
            {
                error = "The elevated command line has an invalid number of arguments.";
                return false;
            }

            if (!string.Equals(arguments[0], "--elevated", StringComparison.Ordinal))
            {
                error = "The elevated marker is missing.";
                return false;
            }

            ElevatedAction action;
            if (!TryParseAction(arguments[1], out action))
            {
                error = "The elevated action is not supported.";
                return false;
            }

            if (!string.Equals(arguments[2], "--targets", StringComparison.Ordinal))
            {
                error = "The target option is missing or out of order.";
                return false;
            }

            ProductTarget targets;
            if (!TryParseTargets(arguments[3], out targets))
            {
                error = "The elevated target selection is invalid.";
                return false;
            }

            if (action != ElevatedAction.SetActivate)
            {
                if (arguments.Length != 4)
                {
                    error = "Host and port are allowed only for set-activate.";
                    return false;
                }

                request = new ElevatedRequest(action, targets, null, 0);
                return true;
            }

            if (arguments.Length != 8
                || !string.Equals(arguments[4], "--host", StringComparison.Ordinal)
                || !string.Equals(arguments[6], "--port", StringComparison.Ordinal))
            {
                error = "Set-activate requires host and port in the canonical order.";
                return false;
            }

            KmsEndpoint endpoint;
            if (!EndpointValidator.TryValidate(arguments[5], arguments[7], out endpoint, out error))
            {
                return false;
            }

            request = new ElevatedRequest(action, targets, endpoint.Host, endpoint.Port);
            return true;
        }

        public static string CreateArguments(ElevatedRequest request)
        {
            string actionName;
            string targetName;
            string normalizedHost;
            int normalizedPort;
            string error;

            if (!TryValidateRequest(
                request,
                out actionName,
                out targetName,
                out normalizedHost,
                out normalizedPort,
                out error))
            {
                throw new ArgumentException(error, "request");
            }

            string arguments = "--elevated " + actionName + " --targets " + targetName;
            if (request.Action == ElevatedAction.SetActivate)
            {
                arguments += " --host " + normalizedHost
                    + " --port " + normalizedPort.ToString(CultureInfo.InvariantCulture);
            }

            return arguments;
        }

        internal static bool TryValidateRequest(ElevatedRequest request, out string error)
        {
            string actionName;
            string targetName;
            string normalizedHost;
            int normalizedPort;
            return TryValidateRequest(
                request,
                out actionName,
                out targetName,
                out normalizedHost,
                out normalizedPort,
                out error);
        }

        private static bool TryValidateRequest(
            ElevatedRequest request,
            out string actionName,
            out string targetName,
            out string normalizedHost,
            out int normalizedPort,
            out string error)
        {
            actionName = null;
            targetName = null;
            normalizedHost = null;
            normalizedPort = 0;
            error = null;

            if (request == null)
            {
                error = "The elevated request is missing.";
                return false;
            }

            actionName = GetActionName(request.Action);
            if (actionName == null)
            {
                error = "The elevated action is not supported.";
                return false;
            }

            targetName = GetTargetName(request.Targets);
            if (targetName == null)
            {
                error = "The elevated target selection is invalid.";
                return false;
            }

            if (request.Action != ElevatedAction.SetActivate)
            {
                if (!string.IsNullOrEmpty(request.Host) || request.Port != 0)
                {
                    error = "Host and port are allowed only for set-activate.";
                    return false;
                }

                return true;
            }

            KmsEndpoint endpoint;
            if (!EndpointValidator.TryValidate(
                request.Host,
                request.Port.ToString(CultureInfo.InvariantCulture),
                out endpoint,
                out error))
            {
                return false;
            }

            normalizedHost = endpoint.Host;
            normalizedPort = endpoint.Port;
            return true;
        }

        private static bool TryParseAction(string value, out ElevatedAction action)
        {
            if (string.Equals(value, "set-activate", StringComparison.Ordinal))
            {
                action = ElevatedAction.SetActivate;
                return true;
            }

            if (string.Equals(value, "activate", StringComparison.Ordinal))
            {
                action = ElevatedAction.Activate;
                return true;
            }

            if (string.Equals(value, "restore", StringComparison.Ordinal))
            {
                action = ElevatedAction.Restore;
                return true;
            }

            action = default(ElevatedAction);
            return false;
        }

        private static bool TryParseTargets(string value, out ProductTarget targets)
        {
            if (string.Equals(value, "windows", StringComparison.Ordinal))
            {
                targets = ProductTarget.Windows;
                return true;
            }

            if (string.Equals(value, "office", StringComparison.Ordinal))
            {
                targets = ProductTarget.Office;
                return true;
            }

            if (string.Equals(value, "windows,office", StringComparison.Ordinal))
            {
                targets = ProductTarget.Windows | ProductTarget.Office;
                return true;
            }

            targets = ProductTarget.None;
            return false;
        }

        private static string GetActionName(ElevatedAction action)
        {
            switch (action)
            {
                case ElevatedAction.SetActivate:
                    return "set-activate";
                case ElevatedAction.Activate:
                    return "activate";
                case ElevatedAction.Restore:
                    return "restore";
                default:
                    return null;
            }
        }

        private static string GetTargetName(ProductTarget targets)
        {
            if (targets == ProductTarget.Windows)
            {
                return "windows";
            }

            if (targets == ProductTarget.Office)
            {
                return "office";
            }

            if (targets == (ProductTarget.Windows | ProductTarget.Office))
            {
                return "windows,office";
            }

            return null;
        }
    }
}
