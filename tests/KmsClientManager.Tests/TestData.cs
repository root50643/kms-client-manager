using System;
using System.Collections.Generic;

namespace KmsClientManager.Tests
{
    internal static class TestData
    {
        internal const string WindowsId = "11111111-1111-1111-1111-111111111111";
        internal const string OfficeId = "22222222-2222-2222-2222-222222222222";
        internal const string OfficeIdTwo = "33333333-3333-3333-3333-333333333333";

        internal static ProductLicenseRecord Product(
            string id,
            LicenseChannel channel,
            LicenseState state = LicenseState.Licensed,
            bool addOn = false,
            LicenseSource source = LicenseSource.WindowsSoftwareProtection,
            string name = "Fixture product")
        {
            return new ProductLicenseRecord(
                id,
                name,
                channel.ToString(),
                state,
                channel,
                state == LicenseState.Licensed ? (int?)null : 120,
                addOn,
                source,
                string.Empty);
        }

        internal static InventorySnapshot Snapshot(
            IList<ProductLicenseRecord> windowsProducts = null,
            IList<ProductLicenseRecord> officeProducts = null,
            KmsRoute windowsRoute = null,
            KmsRoute officeRoute = null,
            EligibilityInfo windowsEligibility = null,
            EligibilityInfo officeEligibility = null,
            string officeScriptPath = null,
            IList<Microsoft365LicenseRecord> microsoft365Products = null,
            IList<InventoryError> errors = null)
        {
            IList<ProductLicenseRecord> windows = windowsProducts ?? new List<ProductLicenseRecord>();
            IList<ProductLicenseRecord> office = officeProducts ?? new List<ProductLicenseRecord>();
            return new InventorySnapshot(
                DateTime.UtcNow,
                new WindowsSystemInfo("Fixture Windows", "10.0", "99999", true),
                windows,
                office,
                microsoft365Products ?? new List<Microsoft365LicenseRecord>(),
                windowsRoute ?? KmsRoute.DnsDiscovery(),
                officeRoute ?? KmsRoute.DnsDiscovery(),
                officeScriptPath ?? string.Empty,
                windowsEligibility ?? LicenseEligibilityEvaluator.EvaluateWindows(windows, true),
                officeEligibility ?? LicenseEligibilityEvaluator.EvaluateOffice(office, true, false, 1, false),
                errors ?? new List<InventoryError>());
        }
    }
}
