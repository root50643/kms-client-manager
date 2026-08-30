using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace KmsClientManager
{
    [Flags]
    public enum ProductTarget
    {
        None = 0,
        Windows = 1,
        Office = 2
    }

    public enum LicenseState
    {
        Unknown = -1,
        Unlicensed = 0,
        Licensed = 1,
        InitialGrace = 2,
        AdditionalGrace = 3,
        NonGenuineGrace = 4,
        Notification = 5,
        ExtendedGrace = 6
    }

    public enum LicenseChannel
    {
        Unknown = 0,
        Retail,
        Oem,
        VolumeKmsClient,
        VolumeMak,
        VolumeOther,
        Subscription
    }

    public enum LicenseSource
    {
        WindowsSoftwareProtection = 0,
        OfficeSoftwareProtection,
        Microsoft365
    }

    public enum KmsRouteSource
    {
        None = 0,
        Configured,
        DnsDiscovered,
        Registry
    }

    public sealed class WindowsSystemInfo
    {
        internal WindowsSystemInfo(string caption, string version, string buildNumber, bool isReadReliable)
        {
            Caption = caption ?? string.Empty;
            Version = version ?? string.Empty;
            BuildNumber = buildNumber ?? string.Empty;
            IsReadReliable = isReadReliable;
        }

        public string Caption { get; private set; }

        public string Version { get; private set; }

        public string BuildNumber { get; private set; }

        public bool IsReadReliable { get; private set; }

        internal static WindowsSystemInfo Unavailable()
        {
            return new WindowsSystemInfo("Unable to read reliably", string.Empty, string.Empty, false);
        }
    }

    public sealed class ProductLicenseRecord
    {
        internal ProductLicenseRecord(
            string productId,
            string name,
            string description,
            LicenseState state,
            LicenseChannel channel,
            int? gracePeriodMinutes,
            bool isAddOn,
            LicenseSource source,
            string warning)
        {
            ProductId = productId ?? string.Empty;
            Name = name ?? string.Empty;
            Description = description ?? string.Empty;
            State = state;
            Channel = channel;
            GracePeriodMinutes = gracePeriodMinutes;
            IsAddOn = isAddOn;
            Source = source;
            Warning = warning ?? string.Empty;
        }

        public string ProductId { get; private set; }

        public string Name { get; private set; }

        public string Description { get; private set; }

        public LicenseState State { get; private set; }

        public LicenseChannel Channel { get; private set; }

        public int? GracePeriodMinutes { get; private set; }

        public bool IsAddOn { get; private set; }

        public LicenseSource Source { get; private set; }

        public string Warning { get; private set; }
    }

    public sealed class Microsoft365LicenseRecord
    {
        internal Microsoft365LicenseRecord(string product, string licenseType, string state)
        {
            Product = product ?? string.Empty;
            LicenseType = licenseType ?? string.Empty;
            State = state ?? string.Empty;
        }

        public string Product { get; private set; }

        public string LicenseType { get; private set; }

        public string State { get; private set; }
    }

    public sealed class KmsRoute
    {
        internal KmsRoute(string host, int? port, KmsRouteSource source, bool isAmbiguous)
        {
            Host = host ?? string.Empty;
            Port = port;
            Source = source;
            IsAmbiguous = isAmbiguous;
        }

        public string Host { get; private set; }

        public int? Port { get; private set; }

        public KmsRouteSource Source { get; private set; }

        public bool IsAmbiguous { get; private set; }

        public bool IsConfigured
        {
            get
            {
                return !IsAmbiguous &&
                       !string.IsNullOrEmpty(Host) &&
                       (Source == KmsRouteSource.Configured || Source == KmsRouteSource.Registry);
            }
        }

        public string DisplayText
        {
            get
            {
                if (IsAmbiguous)
                {
                    return "Ambiguous KMS route";
                }

                if (string.IsNullOrEmpty(Host))
                {
                    return Port.HasValue ? "DNS discovery (port " + Port.Value + ")" : "DNS discovery";
                }

                return Port.HasValue ? Host + ":" + Port.Value : Host;
            }
        }

        internal static KmsRoute DnsDiscovery()
        {
            return new KmsRoute(string.Empty, null, KmsRouteSource.None, false);
        }

        internal static KmsRoute Ambiguous()
        {
            return new KmsRoute(string.Empty, null, KmsRouteSource.Registry, true);
        }
    }

    public sealed class EligibilityInfo
    {
        internal EligibilityInfo(bool isEligible, string reasonCode, string reason, string productId)
        {
            IsEligible = isEligible;
            ReasonCode = reasonCode ?? string.Empty;
            Reason = reason ?? string.Empty;
            ProductId = productId ?? string.Empty;
        }

        public bool IsEligible { get; private set; }

        public string ReasonCode { get; private set; }

        public string Reason { get; private set; }

        public string ProductId { get; private set; }

        internal static EligibilityInfo Eligible(string productId, string reason)
        {
            return new EligibilityInfo(true, "ELIGIBLE", reason, productId);
        }

        internal static EligibilityInfo Ineligible(string reasonCode, string reason)
        {
            return new EligibilityInfo(false, reasonCode, reason, string.Empty);
        }
    }

    public sealed class InventoryError
    {
        internal InventoryError(string code, string message)
        {
            Code = code ?? "INVENTORY_ERROR";
            Message = message ?? "Unable to read reliably.";
        }

        public string Code { get; private set; }

        public string Message { get; private set; }
    }

    public sealed class InventorySnapshot
    {
        internal InventorySnapshot(
            DateTime capturedAtUtc,
            WindowsSystemInfo windows,
            IList<ProductLicenseRecord> windowsProducts,
            IList<ProductLicenseRecord> officeProducts,
            IList<Microsoft365LicenseRecord> microsoft365Products,
            KmsRoute windowsRoute,
            KmsRoute officeRoute,
            bool officeRouteIsAuthoritative,
            string officeScriptPath,
            EligibilityInfo windowsEligibility,
            EligibilityInfo officeEligibility,
            IList<InventoryError> errors)
        {
            CapturedAtUtc = capturedAtUtc;
            Windows = windows ?? WindowsSystemInfo.Unavailable();
            WindowsProducts = Freeze(windowsProducts);
            OfficeProducts = Freeze(officeProducts);
            Microsoft365Products = Freeze(microsoft365Products);
            WindowsRoute = windowsRoute ?? KmsRoute.DnsDiscovery();
            OfficeRoute = officeRoute ?? KmsRoute.DnsDiscovery();
            OfficeRouteIsAuthoritative = officeRouteIsAuthoritative;
            OfficeScriptPath = officeScriptPath ?? string.Empty;
            WindowsEligibility = windowsEligibility ?? EligibilityInfo.Ineligible("WINDOWS_UNKNOWN", "Windows eligibility could not be determined.");
            OfficeEligibility = officeEligibility ?? EligibilityInfo.Ineligible("OFFICE_UNKNOWN", "Office eligibility could not be determined.");
            Errors = Freeze(errors);
        }

        public DateTime CapturedAtUtc { get; private set; }

        public WindowsSystemInfo Windows { get; private set; }

        public IReadOnlyList<ProductLicenseRecord> WindowsProducts { get; private set; }

        public IReadOnlyList<ProductLicenseRecord> OfficeProducts { get; private set; }

        public IReadOnlyList<Microsoft365LicenseRecord> Microsoft365Products { get; private set; }

        public KmsRoute WindowsRoute { get; private set; }

        public KmsRoute OfficeRoute { get; private set; }

        public bool OfficeRouteIsAuthoritative { get; private set; }

        public string OfficeScriptPath { get; private set; }

        public EligibilityInfo WindowsEligibility { get; private set; }

        public EligibilityInfo OfficeEligibility { get; private set; }

        public IReadOnlyList<InventoryError> Errors { get; private set; }

        private static IReadOnlyList<T> Freeze<T>(IList<T> source)
        {
            if (source == null || source.Count == 0)
            {
                return new ReadOnlyCollection<T>(new List<T>());
            }

            return new ReadOnlyCollection<T>(new List<T>(source));
        }
    }
}
