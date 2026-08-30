using System;
using System.Globalization;

namespace KmsClientManager
{
    internal sealed class KmsEndpoint
    {
        internal KmsEndpoint(string host, int port)
        {
            Host = host;
            Port = port;
        }

        internal string Host { get; private set; }

        internal int Port { get; private set; }
    }

    internal static class EndpointValidator
    {
        internal static bool TryValidate(string hostValue, string portValue, out KmsEndpoint endpoint, out string error)
        {
            endpoint = null;
            string host;
            if (!TryValidateHost(hostValue, out host, out error))
            {
                return false;
            }

            int port;
            if (!TryValidatePort(portValue, out port, out error))
            {
                return false;
            }

            endpoint = new KmsEndpoint(host, port);
            error = string.Empty;
            return true;
        }

        internal static bool TryValidateHost(string value, out string normalizedHost, out string error)
        {
            normalizedHost = string.Empty;
            error = string.Empty;

            if (string.IsNullOrEmpty(value))
            {
                error = "Enter a KMS host name or IPv4 address.";
                return false;
            }

            if (!string.Equals(value, value.Trim(), StringComparison.Ordinal))
            {
                error = "The KMS host must not contain whitespace.";
                return false;
            }

            if (value.Length > 254)
            {
                error = "The KMS host is too long.";
                return false;
            }

            for (int index = 0; index < value.Length; index++)
            {
                char character = value[index];
                bool allowed = (character >= 'A' && character <= 'Z') ||
                               (character >= 'a' && character <= 'z') ||
                               (character >= '0' && character <= '9') ||
                               character == '-' || character == '.';
                if (!allowed)
                {
                    error = "The KMS host must be an ASCII DNS name or IPv4 address.";
                    return false;
                }
            }

            string candidate = value;
            if (candidate.EndsWith(".", StringComparison.Ordinal))
            {
                candidate = candidate.Substring(0, candidate.Length - 1);
            }

            if (candidate.Length == 0 || candidate.Length > 253)
            {
                error = "The KMS host is not a valid DNS name.";
                return false;
            }

            string ipv4;
            if (TryNormalizeIpv4(candidate, out ipv4))
            {
                normalizedHost = ipv4;
                return true;
            }

            if (ContainsOnlyDigitsAndDots(candidate) && candidate.IndexOf('.') >= 0)
            {
                error = "The KMS host is not a valid IPv4 address.";
                return false;
            }

            string[] labels = candidate.Split('.');
            for (int index = 0; index < labels.Length; index++)
            {
                string label = labels[index];
                if (label.Length == 0 || label.Length > 63 ||
                    label[0] == '-' || label[label.Length - 1] == '-')
                {
                    error = "The KMS host is not a valid DNS name.";
                    return false;
                }
            }

            normalizedHost = candidate.ToLowerInvariant();
            return true;
        }

        internal static bool TryValidatePort(string value, out int port, out string error)
        {
            port = 0;
            error = string.Empty;

            if (string.IsNullOrEmpty(value))
            {
                error = "Enter a KMS port from 1 through 65535.";
                return false;
            }

            for (int index = 0; index < value.Length; index++)
            {
                if (value[index] < '0' || value[index] > '9')
                {
                    error = "The KMS port must contain digits only.";
                    return false;
                }
            }

            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535)
            {
                port = 0;
                error = "The KMS port must be from 1 through 65535.";
                return false;
            }

            return true;
        }

        private static bool TryNormalizeIpv4(string value, out string normalized)
        {
            normalized = string.Empty;
            string[] parts = value.Split('.');
            if (parts.Length != 4)
            {
                return false;
            }

            int[] octets = new int[4];
            for (int index = 0; index < parts.Length; index++)
            {
                string part = parts[index];
                if (part.Length == 0 || part.Length > 3 || (part.Length > 1 && part[0] == '0'))
                {
                    return false;
                }

                for (int characterIndex = 0; characterIndex < part.Length; characterIndex++)
                {
                    if (part[characterIndex] < '0' || part[characterIndex] > '9')
                    {
                        return false;
                    }
                }

                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out octets[index]) || octets[index] > 255)
                {
                    return false;
                }
            }

            normalized = string.Format(
                CultureInfo.InvariantCulture,
                "{0}.{1}.{2}.{3}",
                octets[0],
                octets[1],
                octets[2],
                octets[3]);
            return true;
        }

        private static bool ContainsOnlyDigitsAndDots(string value)
        {
            for (int index = 0; index < value.Length; index++)
            {
                if ((value[index] < '0' || value[index] > '9') && value[index] != '.')
                {
                    return false;
                }
            }

            return true;
        }
    }
}
