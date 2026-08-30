using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace KmsClientManager
{
    internal static class LicenseValueMapper
    {
        internal static LicenseState MapState(uint value)
        {
            switch (value)
            {
                case 0:
                    return LicenseState.Unlicensed;
                case 1:
                    return LicenseState.Licensed;
                case 2:
                    return LicenseState.InitialGrace;
                case 3:
                    return LicenseState.AdditionalGrace;
                case 4:
                    return LicenseState.NonGenuineGrace;
                case 5:
                    return LicenseState.Notification;
                case 6:
                    return LicenseState.ExtendedGrace;
                default:
                    return LicenseState.Unknown;
            }
        }

        internal static LicenseChannel MapChannel(string name, string description)
        {
            string combined = ((name ?? string.Empty) + " " + (description ?? string.Empty)).ToUpperInvariant();

            if (combined.IndexOf("VOLUME_KMSCLIENT", StringComparison.Ordinal) >= 0 ||
                combined.IndexOf("KMS_CLIENT", StringComparison.Ordinal) >= 0 ||
                combined.IndexOf("GVLK", StringComparison.Ordinal) >= 0)
            {
                return LicenseChannel.VolumeKmsClient;
            }

            if (combined.IndexOf("VOLUME_MAK", StringComparison.Ordinal) >= 0 ||
                combined.IndexOf("MAK CHANNEL", StringComparison.Ordinal) >= 0)
            {
                return LicenseChannel.VolumeMak;
            }

            if (combined.IndexOf("SUBSCRIPTION", StringComparison.Ordinal) >= 0)
            {
                return LicenseChannel.Subscription;
            }

            if (combined.IndexOf("RETAIL", StringComparison.Ordinal) >= 0)
            {
                return LicenseChannel.Retail;
            }

            if (combined.IndexOf("OEM", StringComparison.Ordinal) >= 0)
            {
                return LicenseChannel.Oem;
            }

            if (combined.IndexOf("VOLUME", StringComparison.Ordinal) >= 0 ||
                combined.IndexOf("KMS", StringComparison.Ordinal) >= 0)
            {
                return LicenseChannel.VolumeOther;
            }

            return LicenseChannel.Unknown;
        }

        internal static string GetOfficeSupportWarning(string name, string description)
        {
            string combined = (name ?? string.Empty) + " " + (description ?? string.Empty);
            if (combined.IndexOf("2019", StringComparison.OrdinalIgnoreCase) >= 0 ||
                ContainsOfficeFamilyToken(combined, "19"))
            {
                return "Office 2019 is out of support.";
            }

            if (combined.IndexOf("2016", StringComparison.OrdinalIgnoreCase) >= 0 ||
                ContainsOfficeFamilyToken(combined, "16"))
            {
                return "Office 2016 is out of support.";
            }

            return string.Empty;
        }

        private static bool ContainsOfficeFamilyToken(string value, string generation)
        {
            foreach (string family in new[] { "Office", "Project", "Visio" })
            {
                if (value.IndexOf(family + generation, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    value.IndexOf(family + " " + generation, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal sealed class VNextParseResult
    {
        internal VNextParseResult(bool isReliable, string errorCode, IList<Microsoft365LicenseRecord> records)
        {
            IsReliable = isReliable;
            ErrorCode = errorCode ?? string.Empty;
            Records = new List<Microsoft365LicenseRecord>(records ?? new List<Microsoft365LicenseRecord>()).AsReadOnly();
        }

        internal bool IsReliable { get; private set; }

        internal string ErrorCode { get; private set; }

        internal IList<Microsoft365LicenseRecord> Records { get; private set; }
    }

    internal static class VNextDiagnosticParser
    {
        private const int MaximumFieldLength = 512;
        private const int MaximumRecords = 64;
        private const int MaximumInputLength = 256 * 1024;

        internal static VNextParseResult Parse(string output)
        {
            List<Microsoft365LicenseRecord> records = new List<Microsoft365LicenseRecord>();
            if (string.IsNullOrWhiteSpace(output))
            {
                return Failed("VNEXT_OUTPUT_EMPTY");
            }

            if (output.Length > MaximumInputLength)
            {
                return Failed("VNEXT_PARSE_INPUT_LIMIT");
            }

            string product = string.Empty;
            string licenseType = string.Empty;
            string state = string.Empty;
            bool sawAcceptedField = false;

            string[] lines = output.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index].Trim();
                if (line.Length == 0 || line == "}" || line == "},")
                {
                    if (HasAnyField(product, licenseType, state) &&
                        !TryFinishRecord(records, ref product, ref licenseType, ref state))
                    {
                        return Failed("VNEXT_RECORD_INCOMPLETE");
                    }

                    continue;
                }

                int separator = FindSeparator(line);
                if (separator <= 0)
                {
                    continue;
                }

                string key = NormalizeKey(line.Substring(0, separator));
                if (key == "version" || key == "licenseid")
                {
                    if (HasAnyField(product, licenseType, state) &&
                        !TryFinishRecord(records, ref product, ref licenseType, ref state))
                    {
                        return Failed("VNEXT_RECORD_INCOMPLETE");
                    }

                    continue;
                }

                bool isProduct = key == "product" || key == "productname";
                bool isType = key == "licensetype" || key == "type";
                bool isState = key == "licensestate" || key == "licensestatus" || key == "state";
                if (!isProduct && !isType && !isState)
                {
                    continue;
                }

                sawAcceptedField = true;
                string value;
                if (!TryCleanAcceptedValue(line.Substring(separator + 1), out value))
                {
                    return Failed("VNEXT_FIELD_INVALID");
                }

                if (SensitiveDataRedactor.ContainsSensitiveData(value))
                {
                    return Failed("VNEXT_SENSITIVE_FIELD");
                }

                if ((isProduct && product.Length != 0) ||
                    (isType && licenseType.Length != 0) ||
                    (isState && state.Length != 0))
                {
                    if (!TryFinishRecord(records, ref product, ref licenseType, ref state))
                    {
                        return Failed("VNEXT_RECORD_INCOMPLETE");
                    }
                }

                if (isProduct)
                {
                    product = value;
                }
                else if (isType)
                {
                    licenseType = value;
                }
                else
                {
                    string normalizedState;
                    if (!TryNormalizeState(value, out normalizedState))
                    {
                        return Failed("VNEXT_STATE_UNKNOWN");
                    }

                    state = normalizedState;
                }
            }

            if (HasAnyField(product, licenseType, state) &&
                !TryFinishRecord(records, ref product, ref licenseType, ref state))
            {
                return Failed("VNEXT_RECORD_INCOMPLETE");
            }

            if (!sawAcceptedField || records.Count == 0)
            {
                return Failed("VNEXT_OUTPUT_UNRECOGNIZED");
            }

            return new VNextParseResult(true, string.Empty, records);
        }

        private static int FindSeparator(string line)
        {
            int colon = line.IndexOf(':');
            int equals = line.IndexOf('=');
            if (colon < 0)
            {
                return equals;
            }

            if (equals < 0)
            {
                return colon;
            }

            return Math.Min(colon, equals);
        }

        private static string NormalizeKey(string key)
        {
            StringBuilder result = new StringBuilder();
            for (int index = 0; index < key.Length; index++)
            {
                char character = key[index];
                if ((character >= 'A' && character <= 'Z') || (character >= 'a' && character <= 'z'))
                {
                    result.Append(char.ToLowerInvariant(character));
                }
            }

            return result.ToString();
        }

        private static bool TryCleanAcceptedValue(string value, out string result)
        {
            string clean = (value ?? string.Empty).Trim();
            if (clean.EndsWith(",", StringComparison.Ordinal))
            {
                clean = clean.Substring(0, clean.Length - 1).TrimEnd();
            }

            if (clean.Length >= 2 &&
                ((clean[0] == '"' && clean[clean.Length - 1] == '"') ||
                 (clean[0] == '\'' && clean[clean.Length - 1] == '\'')))
            {
                clean = clean.Substring(1, clean.Length - 2);
            }

            if (clean.Length > MaximumFieldLength)
            {
                result = string.Empty;
                return false;
            }

            StringBuilder builder = new StringBuilder(clean.Length);
            for (int index = 0; index < clean.Length; index++)
            {
                char character = clean[index];
                if (character < 0x20 || character > 0x7e)
                {
                    result = string.Empty;
                    return false;
                }

                builder.Append(character);
            }

            result = builder.ToString();
            return result.Length != 0;
        }

        private static bool TryNormalizeState(string value, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            if (string.Equals(value, "Licensed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "Activated", StringComparison.OrdinalIgnoreCase))
            {
                normalized = "Licensed";
                return true;
            }

            if (string.Equals(value, "Unlicensed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "Not Licensed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "NotLicensed", StringComparison.OrdinalIgnoreCase))
            {
                normalized = "Unlicensed";
                return true;
            }

            if (string.Equals(value, "Grace", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "In Grace Period", StringComparison.OrdinalIgnoreCase))
            {
                normalized = "In grace period";
                return true;
            }

            if (string.Equals(value, "Expired", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "Disabled", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "Notification", StringComparison.OrdinalIgnoreCase))
            {
                normalized = char.ToUpperInvariant(value[0]) + value.Substring(1).ToLowerInvariant();
                return true;
            }

            return false;
        }

        private static bool HasAnyField(string product, string licenseType, string state)
        {
            return product.Length != 0 || licenseType.Length != 0 || state.Length != 0;
        }

        private static bool TryFinishRecord(
            ICollection<Microsoft365LicenseRecord> records,
            ref string product,
            ref string licenseType,
            ref string state)
        {
            if (product.Length == 0 || licenseType.Length == 0 || state.Length == 0 || records.Count >= MaximumRecords)
            {
                return false;
            }

            records.Add(new Microsoft365LicenseRecord(product, licenseType, state));
            product = string.Empty;
            licenseType = string.Empty;
            state = string.Empty;
            return true;
        }

        private static VNextParseResult Failed(string errorCode)
        {
            return new VNextParseResult(false, errorCode, new List<Microsoft365LicenseRecord>());
        }
    }

    internal static class SensitiveDataRedactor
    {
        private static readonly Regex EmailPattern = new Regex(
            @"(?<![A-Za-z0-9._%+\-])[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}(?![A-Za-z0-9._%+\-])",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex GuidPattern = new Regex(
            @"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex CompactIdentifierPattern = new Regex(
            @"\b[0-9a-fA-F]{32}\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        internal static bool ContainsSensitiveData(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            return EmailPattern.IsMatch(value) || GuidPattern.IsMatch(value) || CompactIdentifierPattern.IsMatch(value);
        }

        internal static string Redact(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            string redacted = EmailPattern.Replace(value, "[redacted email]");
            redacted = GuidPattern.Replace(redacted, "[redacted identifier]");
            return CompactIdentifierPattern.Replace(redacted, "[redacted identifier]");
        }
    }
}
