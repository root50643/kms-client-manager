using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace KmsClientManager.Tests
{
    internal static class CoreTests
    {
        internal static void Register(TestSuite suite)
        {
            suite.Add("Endpoint accepts a single-label DNS host", AcceptsSingleLabelHost);
            suite.Add("Endpoint normalizes an FQDN", NormalizesFqdn);
            suite.Add("Endpoint accepts canonical IPv4", AcceptsIpv4);
            suite.Add("Endpoint rejects URLs, paths, shell text, IPv6, and Unicode", RejectsUnsafeHosts);
            suite.Add("Endpoint rejects malformed DNS and IPv4", RejectsMalformedHosts);
            suite.Add("Port accepts the complete valid boundary", AcceptsPortBoundaries);
            suite.Add("Port rejects invalid values", RejectsInvalidPorts);
            suite.Add("License status values map without guessing", MapsLicenseStates);
            suite.Add("License channels map to supported categories", MapsLicenseChannels);
            suite.Add("Office 2016 and 2019 product families show support warnings", MapsOfficeSupportWarnings);
            suite.Add("Windows eligibility requires exactly one primary KMS client", EvaluatesWindowsEligibility);
            suite.Add("Windows add-ons do not create ambiguity", IgnoresWindowsAddOns);
            suite.Add("Missing or invalid add-on metadata fails closed", RejectsUnknownAddOnMetadata);
            suite.Add("Office eligibility accepts multiple KMS volume products", EvaluatesOfficeVolumeProducts);
            suite.Add("Office eligibility rejects mixed and ambiguous installations", RejectsOfficeAmbiguity);
            suite.Add("Initial target selection remains empty when products are eligible", KeepsInitialTargetSelectionEmpty);
            suite.Add("Refresh retains only explicitly selected targets with the same identity", RetainsExplicitTargetSelection);
            suite.Add("Refresh clears target selection when product identity changes", ClearsChangedTargetIdentity);
            suite.Add("Refresh clears an explicitly selected target that becomes ineligible", ClearsIneligibleTargetSelection);
            suite.Add("Refresh rejects malformed target identities", RejectsMalformedTargetIdentity);
            suite.Add("Modern and legacy Office providers are deduplicated", DeduplicatesOfficeProviders);
            suite.Add("Conflicting Office provider records fail closed", DetectsOfficeProviderConflicts);
            suite.Add("No Office and Microsoft 365-only scenarios remain read-only", KeepsSubscriptionScenariosReadOnly);
            suite.Add("Microsoft 365 and Office Volume coexist without expanding subscription actions", KeepsCoexistingSubscriptionReadOnly);
            suite.Add("Inventory failures are not presented as absent products", PresentsInventoryFailuresReliably);
            suite.Add("Visible refresh time remains English across Windows locales", FormatsRefreshTimeInvariantly);
            suite.Add("Microsoft 365 parser drops account and tenant fields", DropsVNextAccountData);
            suite.Add("Microsoft 365 parser rejects incomplete or sensitive accepted fields", RejectsUnreliableVNextOutput);
            suite.Add("Sensitive diagnostic data is redacted", RedactsSensitiveData);
            suite.Add("Trusted path resolver accepts only files beneath the trusted root", ChecksTrustedRoots);
            suite.Add("Trusted path resolver rejects low-privilege write ACLs", RejectsLowPrivilegeWriteRules);
            suite.Add("Trusted path resolver rejects custom caller-group write ACLs", RejectsCustomCallerGroupWriteRules);
            suite.Add("Office route view follows the trusted 32-bit or 64-bit installation root", SelectsOfficeRegistryView);
            suite.Add("Office route query is pinned to exact eligible product IDs", PinsOfficeRouteQueryToEligibleIds);
            suite.Add("Office provider route accepts an authoritative WMI result without registry data", ResolvesOfficeProviderRouteWithoutRegistry);
            suite.Add("Office provider route fails closed when exact products disagree", RejectsDisagreeingOfficeProviderRoutes);
            suite.Add("Office provider route tolerates different DNS discoveries", ToleratesDifferentOfficeDnsDiscoveries);
            suite.Add("Office provider route preserves DNS discovery and custom configured ports", PreservesOfficeDnsAndCustomPortRoutes);
            suite.Add("Office UI hides an unverified registry route", HidesUnverifiedOfficeRegistryRoute);
            suite.Add("Office UI marks routes not applicable without a KMS client", MarksOfficeRouteNotApplicable);
            suite.Add("WMI deadline waiter completes, times out, and cancels", EnforcesWmiDeadline);
            suite.Add("External process runner enforces its timeout", EnforcesProcessTimeout);
        }

        private static void AcceptsSingleLabelHost()
        {
            string host;
            string error;
            AssertEx.True(EndpointValidator.TryValidateHost("kms-host", out host, out error));
            AssertEx.Equal("kms-host", host);
        }

        private static void NormalizesFqdn()
        {
            string host;
            string error;
            AssertEx.True(EndpointValidator.TryValidateHost("KMS.Example.COM.", out host, out error));
            AssertEx.Equal("kms.example.com", host);
        }

        private static void AcceptsIpv4()
        {
            string host;
            string error;
            AssertEx.True(EndpointValidator.TryValidateHost("192.0.2.10", out host, out error));
            AssertEx.Equal("192.0.2.10", host);
        }

        private static void RejectsUnsafeHosts()
        {
            foreach (string value in new[]
            {
                "https://kms.example.com",
                "kms.example.com/path",
                "kms.example.com & whoami",
                "kms.example.com;whoami",
                "2001:db8::1",
                "kms_host",
                "kéms.example.com",
                " kms.example.com"
            })
            {
                string host;
                string error;
                AssertEx.False(EndpointValidator.TryValidateHost(value, out host, out error), value);
            }
        }

        private static void RejectsMalformedHosts()
        {
            foreach (string value in new[] { "", ".", "host..example", "-host", "host-", "256.1.1.1", "01.2.3.4" })
            {
                string host;
                string error;
                AssertEx.False(EndpointValidator.TryValidateHost(value, out host, out error), value);
            }
        }

        private static void AcceptsPortBoundaries()
        {
            foreach (string value in new[] { "1", "1688", "65535" })
            {
                int port;
                string error;
                AssertEx.True(EndpointValidator.TryValidatePort(value, out port, out error), value);
                AssertEx.Equal(int.Parse(value), port);
            }
        }

        private static void RejectsInvalidPorts()
        {
            foreach (string value in new[] { "", "0", "65536", "-1", "+1688", "1688 ", "1.5" })
            {
                int port;
                string error;
                AssertEx.False(EndpointValidator.TryValidatePort(value, out port, out error), value);
            }
        }

        private static void MapsLicenseStates()
        {
            AssertEx.Equal(LicenseState.Unlicensed, LicenseValueMapper.MapState(0));
            AssertEx.Equal(LicenseState.Licensed, LicenseValueMapper.MapState(1));
            AssertEx.Equal(LicenseState.Notification, LicenseValueMapper.MapState(5));
            AssertEx.Equal(LicenseState.Unknown, LicenseValueMapper.MapState(99));
        }

        private static void MapsLicenseChannels()
        {
            AssertEx.Equal(LicenseChannel.VolumeKmsClient, LicenseValueMapper.MapChannel(null, "VOLUME_KMSCLIENT channel"));
            AssertEx.Equal(LicenseChannel.VolumeMak, LicenseValueMapper.MapChannel("Volume_MAK", null));
            AssertEx.Equal(LicenseChannel.Retail, LicenseValueMapper.MapChannel("Retail", null));
            AssertEx.Equal(LicenseChannel.Oem, LicenseValueMapper.MapChannel("OEM_DM", null));
            AssertEx.Equal(LicenseChannel.Subscription, LicenseValueMapper.MapChannel("Subscription", null));
            AssertEx.Equal(LicenseChannel.Unknown, LicenseValueMapper.MapChannel("Unrecognized", null));
        }

        private static void MapsOfficeSupportWarnings()
        {
            AssertEx.Contains("2016", LicenseValueMapper.GetOfficeSupportWarning("Office 16 ProPlus", null));
            AssertEx.Contains("2016", LicenseValueMapper.GetOfficeSupportWarning("Visio16Pro", null));
            AssertEx.Contains("2019", LicenseValueMapper.GetOfficeSupportWarning("Project 19 Professional", null));
            AssertEx.Equal(string.Empty, LicenseValueMapper.GetOfficeSupportWarning("Office 21 LTSC", null));
            AssertEx.Equal(string.Empty, LicenseValueMapper.GetOfficeSupportWarning("Office 24 LTSC", null));
        }

        private static void EvaluatesWindowsEligibility()
        {
            IList<ProductLicenseRecord> oneKms = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.WindowsId, LicenseChannel.VolumeKmsClient)
            };
            AssertEx.True(LicenseEligibilityEvaluator.EvaluateWindows(oneKms, true).IsEligible);

            IList<ProductLicenseRecord> retail = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.WindowsId, LicenseChannel.Retail)
            };
            AssertEx.False(LicenseEligibilityEvaluator.EvaluateWindows(retail, true).IsEligible);

            IList<ProductLicenseRecord> mak = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.WindowsId, LicenseChannel.VolumeMak)
            };
            AssertEx.False(LicenseEligibilityEvaluator.EvaluateWindows(mak, true).IsEligible);

            IList<ProductLicenseRecord> mixed = new List<ProductLicenseRecord>(oneKms)
            {
                TestData.Product("44444444-4444-4444-4444-444444444444", LicenseChannel.Retail)
            };
            AssertEx.Equal("WINDOWS_LICENSE_AMBIGUOUS", LicenseEligibilityEvaluator.EvaluateWindows(mixed, true).ReasonCode);
            AssertEx.False(LicenseEligibilityEvaluator.EvaluateWindows(oneKms, false).IsEligible);

            IList<ProductLicenseRecord> missingId = new List<ProductLicenseRecord>
            {
                TestData.Product(string.Empty, LicenseChannel.VolumeKmsClient)
            };
            AssertEx.Equal("WINDOWS_PRODUCT_ID_INVALID", LicenseEligibilityEvaluator.EvaluateWindows(missingId, true).ReasonCode);
        }

        private static void IgnoresWindowsAddOns()
        {
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.WindowsId, LicenseChannel.VolumeKmsClient),
                TestData.Product("55555555-5555-5555-5555-555555555555", LicenseChannel.VolumeKmsClient, addOn: true)
            };
            AssertEx.True(LicenseEligibilityEvaluator.EvaluateWindows(products, true).IsEligible);
        }

        private static void RejectsUnknownAddOnMetadata()
        {
            bool result;
            AssertEx.True(LicenseInventoryReader.TryConvertRequiredBoolean(true, out result));
            AssertEx.True(result);
            AssertEx.True(LicenseInventoryReader.TryConvertRequiredBoolean(false, out result));
            AssertEx.False(result);
            AssertEx.False(LicenseInventoryReader.TryConvertRequiredBoolean(null, out result));
            AssertEx.False(LicenseInventoryReader.TryConvertRequiredBoolean("false", out result));
            AssertEx.False(LicenseInventoryReader.TryConvertRequiredBoolean(0, out result));
        }

        private static void EvaluatesOfficeVolumeProducts()
        {
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.OfficeId, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection),
                TestData.Product(TestData.OfficeIdTwo, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection)
            };
            AssertEx.True(LicenseEligibilityEvaluator.EvaluateOffice(products, true, false, 1, false).IsEligible);
        }

        private static void RejectsOfficeAmbiguity()
        {
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.OfficeId, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection),
                TestData.Product(TestData.OfficeIdTwo, LicenseChannel.Retail, source: LicenseSource.OfficeSoftwareProtection)
            };
            AssertEx.Equal("OFFICE_LICENSE_MIXED", LicenseEligibilityEvaluator.EvaluateOffice(products, true, false, 1, false).ReasonCode);
            AssertEx.Equal("OFFICE_PROVIDER_CONFLICT", LicenseEligibilityEvaluator.EvaluateOffice(products, true, true, 1, false).ReasonCode);
            AssertEx.Equal("OFFICE_OSPP_NOT_FOUND", LicenseEligibilityEvaluator.EvaluateOffice(products, true, false, 0, false).ReasonCode);
            AssertEx.Equal("OFFICE_OSPP_AMBIGUOUS", LicenseEligibilityEvaluator.EvaluateOffice(products, true, false, 2, false).ReasonCode);
            AssertEx.Equal("OFFICE_ROUTE_AMBIGUOUS", LicenseEligibilityEvaluator.EvaluateOffice(products, true, false, 1, true).ReasonCode);
        }

        private static void KeepsInitialTargetSelectionEmpty()
        {
            InventorySnapshot current = TargetSelectionSnapshot(
                TestData.WindowsId,
                TestData.OfficeId,
                TestData.OfficeIdTwo);

            AssertEx.Equal(
                ProductTarget.None,
                TargetSelectionPolicy.Retain(ProductTarget.None, null, current));
            AssertEx.Equal(
                ProductTarget.None,
                TargetSelectionPolicy.Retain(ProductTarget.None, current, current));
        }

        private static void RetainsExplicitTargetSelection()
        {
            InventorySnapshot previous = TargetSelectionSnapshot(
                TestData.WindowsId,
                TestData.OfficeId,
                TestData.OfficeIdTwo);
            InventorySnapshot sameProductsInDifferentOrder = TargetSelectionSnapshot(
                new Guid(TestData.WindowsId).ToString("B").ToUpperInvariant(),
                new Guid(TestData.OfficeIdTwo).ToString("B").ToUpperInvariant(),
                new Guid(TestData.OfficeId).ToString("D").ToUpperInvariant());

            AssertEx.Equal(
                ProductTarget.Windows | ProductTarget.Office,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Windows | ProductTarget.Office,
                    previous,
                    sameProductsInDifferentOrder));
            AssertEx.Equal(
                ProductTarget.Office,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Office,
                    previous,
                    sameProductsInDifferentOrder));

            InventorySnapshot officeBecameEligible = TargetSelectionSnapshot(
                TestData.WindowsId,
                TestData.OfficeId);
            InventorySnapshot windowsOnly = TargetSelectionSnapshot(TestData.WindowsId);
            AssertEx.Equal(
                ProductTarget.Windows,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Windows | ProductTarget.Office,
                    windowsOnly,
                    officeBecameEligible));
        }

        private static void ClearsChangedTargetIdentity()
        {
            const string changedWindowsId = "44444444-4444-4444-4444-444444444444";
            const string changedOfficeId = "55555555-5555-5555-5555-555555555555";
            InventorySnapshot previous = TargetSelectionSnapshot(
                TestData.WindowsId,
                TestData.OfficeId,
                TestData.OfficeIdTwo);

            InventorySnapshot changedWindows = TargetSelectionSnapshot(
                changedWindowsId,
                TestData.OfficeId,
                TestData.OfficeIdTwo);
            AssertEx.Equal(
                ProductTarget.Office,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Windows | ProductTarget.Office,
                    previous,
                    changedWindows));

            InventorySnapshot changedOfficeSet = TargetSelectionSnapshot(
                TestData.WindowsId,
                TestData.OfficeId,
                changedOfficeId);
            AssertEx.Equal(
                ProductTarget.Windows,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Windows | ProductTarget.Office,
                    previous,
                    changedOfficeSet));

            InventorySnapshot duplicateOfficeId = TargetSelectionSnapshot(
                TestData.WindowsId,
                TestData.OfficeId,
                TestData.OfficeId);
            AssertEx.Equal(
                ProductTarget.Windows,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Windows | ProductTarget.Office,
                    previous,
                    duplicateOfficeId));
        }

        private static void ClearsIneligibleTargetSelection()
        {
            InventorySnapshot previous = TargetSelectionSnapshot(
                TestData.WindowsId,
                TestData.OfficeId,
                TestData.OfficeIdTwo);
            InventorySnapshot windowsBecameIneligible = TargetSelectionSnapshot(
                null,
                TestData.OfficeId,
                TestData.OfficeIdTwo);
            InventorySnapshot officeBecameIneligible = TargetSelectionSnapshot(TestData.WindowsId);

            AssertEx.Equal(
                ProductTarget.Office,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Windows | ProductTarget.Office,
                    previous,
                    windowsBecameIneligible));
            AssertEx.Equal(
                ProductTarget.Windows,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Windows | ProductTarget.Office,
                    previous,
                    officeBecameIneligible));
        }

        private static void RejectsMalformedTargetIdentity()
        {
            InventorySnapshot previous = TargetSelectionSnapshot(
                TestData.WindowsId,
                TestData.OfficeId,
                TestData.OfficeIdTwo);
            IList<ProductLicenseRecord> validWindows = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.WindowsId, LicenseChannel.VolumeKmsClient)
            };
            IList<ProductLicenseRecord> validOffice = new List<ProductLicenseRecord>
            {
                TestData.Product(
                    TestData.OfficeId,
                    LicenseChannel.VolumeKmsClient,
                    source: LicenseSource.OfficeSoftwareProtection),
                TestData.Product(
                    TestData.OfficeIdTwo,
                    LicenseChannel.VolumeKmsClient,
                    source: LicenseSource.OfficeSoftwareProtection)
            };
            InventorySnapshot malformedWindowsIdentity = TestData.Snapshot(
                windowsProducts: validWindows,
                officeProducts: validOffice,
                windowsEligibility: EligibilityInfo.Eligible(
                    "not-a-guid",
                    "Fixture eligibility with a malformed Windows identity."));
            InventorySnapshot malformedOfficeIdentity = TestData.Snapshot(
                windowsProducts: validWindows,
                officeProducts: new List<ProductLicenseRecord>
                {
                    TestData.Product(
                        "not-a-guid",
                        LicenseChannel.VolumeKmsClient,
                        source: LicenseSource.OfficeSoftwareProtection),
                    TestData.Product(
                        TestData.OfficeIdTwo,
                        LicenseChannel.VolumeKmsClient,
                        source: LicenseSource.OfficeSoftwareProtection)
                },
                officeEligibility: EligibilityInfo.Eligible(
                    string.Empty,
                    "Fixture eligibility with a malformed Office identity."));

            AssertEx.Equal(
                ProductTarget.Office,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Windows | ProductTarget.Office,
                    previous,
                    malformedWindowsIdentity));
            AssertEx.Equal(
                ProductTarget.Windows,
                TargetSelectionPolicy.Retain(
                    ProductTarget.Windows | ProductTarget.Office,
                    previous,
                    malformedOfficeIdentity));
        }

        private static InventorySnapshot TargetSelectionSnapshot(
            string windowsProductId,
            params string[] officeProductIds)
        {
            IList<ProductLicenseRecord> windows = new List<ProductLicenseRecord>();
            if (!string.IsNullOrWhiteSpace(windowsProductId))
            {
                windows.Add(TestData.Product(windowsProductId, LicenseChannel.VolumeKmsClient));
            }

            IList<ProductLicenseRecord> office = new List<ProductLicenseRecord>();
            foreach (string productId in officeProductIds)
            {
                office.Add(TestData.Product(
                    productId,
                    LicenseChannel.VolumeKmsClient,
                    source: LicenseSource.OfficeSoftwareProtection));
            }

            return TestData.Snapshot(windowsProducts: windows, officeProducts: office);
        }

        private static void DeduplicatesOfficeProviders()
        {
            ProductLicenseRecord modern = TestData.Product(
                TestData.OfficeId,
                LicenseChannel.VolumeKmsClient,
                source: LicenseSource.OfficeSoftwareProtection);
            ProductLicenseRecord legacy = TestData.Product(
                new Guid(TestData.OfficeId).ToString("B").ToUpperInvariant(),
                LicenseChannel.VolumeKmsClient,
                source: LicenseSource.OfficeSoftwareProtection);
            bool conflict;
            IList<ProductLicenseRecord> merged = OfficeProviderMerger.Merge(
                new List<ProductLicenseRecord> { modern },
                new List<ProductLicenseRecord> { legacy },
                out conflict);
            AssertEx.Equal(1, merged.Count);
            AssertEx.False(conflict);
        }

        private static void DetectsOfficeProviderConflicts()
        {
            ProductLicenseRecord modern = TestData.Product(
                TestData.OfficeId,
                LicenseChannel.VolumeKmsClient,
                source: LicenseSource.OfficeSoftwareProtection);
            ProductLicenseRecord legacy = TestData.Product(
                new Guid(TestData.OfficeId).ToString("B").ToUpperInvariant(),
                LicenseChannel.Retail,
                source: LicenseSource.OfficeSoftwareProtection);
            bool conflict;
            OfficeProviderMerger.Merge(
                new List<ProductLicenseRecord> { modern },
                new List<ProductLicenseRecord> { legacy },
                out conflict);
            AssertEx.True(conflict);

            OfficeProviderMerger.Merge(
                new List<ProductLicenseRecord>
                {
                    TestData.Product(string.Empty, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection)
                },
                new List<ProductLicenseRecord>(),
                out conflict);
            AssertEx.True(conflict);
        }

        private static void KeepsSubscriptionScenariosReadOnly()
        {
            IList<ProductLicenseRecord> noOffice = new List<ProductLicenseRecord>();
            EligibilityInfo eligibility = LicenseEligibilityEvaluator.EvaluateOffice(noOffice, true, false, 0, false);
            AssertEx.False(eligibility.IsEligible);
            Microsoft365LicenseRecord subscription = new Microsoft365LicenseRecord(
                "Microsoft 365 Apps",
                "User",
                "Licensed");
            AssertEx.Equal("Licensed", subscription.State);
        }

        private static void KeepsCoexistingSubscriptionReadOnly()
        {
            IList<ProductLicenseRecord> office = new List<ProductLicenseRecord>
            {
                TestData.Product(
                    TestData.OfficeId,
                    LicenseChannel.VolumeKmsClient,
                    source: LicenseSource.OfficeSoftwareProtection)
            };
            IList<Microsoft365LicenseRecord> subscriptions = new List<Microsoft365LicenseRecord>
            {
                new Microsoft365LicenseRecord("Microsoft 365 Apps", "User", "Licensed")
            };
            InventorySnapshot snapshot = TestData.Snapshot(
                officeProducts: office,
                microsoft365Products: subscriptions);

            AssertEx.True(snapshot.OfficeEligibility.IsEligible);
            AssertEx.Equal(1, snapshot.Microsoft365Products.Count);
            AssertEx.Equal("None,Windows,Office", string.Join(",", Enum.GetNames(typeof(ProductTarget))));
        }

        private static void PresentsInventoryFailuresReliably()
        {
            InventorySnapshot windowsFailure = TestData.Snapshot(
                errors: new List<InventoryError>
                {
                    new InventoryError("WINDOWS_LICENSE_TIMEOUT", "Unable to read reliably.")
                });
            InventorySnapshot officeFailure = TestData.Snapshot(
                errors: new List<InventoryError>
                {
                    new InventoryError("OFFICE_PROVIDER_CONFLICT", "Unable to read reliably.")
                });
            InventorySnapshot subscriptionFailure = TestData.Snapshot(
                errors: new List<InventoryError>
                {
                    new InventoryError("VNEXT_TIMEOUT", "Unable to read reliably.")
                });
            InventorySnapshot empty = TestData.Snapshot();

            AssertEx.Contains("Unable to read", InventoryPresentation.GetWindowsEmptyMessage(windowsFailure));
            AssertEx.Contains("Unable to read", InventoryPresentation.GetOfficeEmptyMessage(officeFailure));
            AssertEx.Contains("Unable to read", InventoryPresentation.GetMicrosoft365EmptyMessage(subscriptionFailure));
            AssertEx.Contains("No Windows", InventoryPresentation.GetWindowsEmptyMessage(empty));
            AssertEx.Contains("No Office", InventoryPresentation.GetOfficeEmptyMessage(empty));
            AssertEx.Contains("No Microsoft 365", InventoryPresentation.GetMicrosoft365EmptyMessage(empty));
            AssertEx.Contains(
                "[WINDOWS_NOT_KMS_CLIENT]",
                InventoryPresentation.FormatEligibility(
                    "Windows",
                    EligibilityInfo.Ineligible("WINDOWS_NOT_KMS_CLIENT", "Read-only.")));
            AssertEx.Contains(
                "Read-only.",
                InventoryPresentation.FormatEligibility(
                    "Windows",
                    EligibilityInfo.Ineligible("WINDOWS_NOT_KMS_CLIENT", "Read-only.")));
        }

        private static void FormatsRefreshTimeInvariantly()
        {
            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("zh-TW");
                AssertEx.Equal(
                    "13:05:09",
                    InventoryPresentation.FormatRefreshTime(new DateTime(2026, 8, 30, 13, 5, 9)));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
            }
        }

        private static void DropsVNextAccountData()
        {
            string output =
                "License Id: subscription-1\r\n" +
                "Product: Microsoft 365 Apps\r\n" +
                "License Type: User\r\n" +
                "State: Licensed\r\n" +
                "Email: person@example.invalid\r\n" +
                "Tenant Id: aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\n\r\n";

            VNextParseResult result = VNextDiagnosticParser.Parse(output);
            AssertEx.True(result.IsReliable, result.ErrorCode);
            AssertEx.Equal(1, result.Records.Count);
            AssertEx.Equal("Microsoft 365 Apps", result.Records[0].Product);
            string modelText = result.Records[0].Product + result.Records[0].LicenseType + result.Records[0].State;
            AssertEx.DoesNotContain("person@", modelText);
            AssertEx.DoesNotContain("aaaaaaaa-", modelText);
        }

        private static void RejectsUnreliableVNextOutput()
        {
            VNextParseResult incomplete = VNextDiagnosticParser.Parse(
                "Product: Microsoft 365 Apps\r\nState: Licensed\r\n");
            AssertEx.False(incomplete.IsReliable);
            AssertEx.Equal(0, incomplete.Records.Count);

            VNextParseResult sensitive = VNextDiagnosticParser.Parse(
                "Product: person@example.invalid\r\nLicense Type: User\r\nState: Licensed\r\n");
            AssertEx.False(sensitive.IsReliable);
            AssertEx.Equal("VNEXT_SENSITIVE_FIELD", sensitive.ErrorCode);
            AssertEx.Equal(0, sensitive.Records.Count);
        }

        private static void RedactsSensitiveData()
        {
            string redacted = SensitiveDataRedactor.Redact(
                "User person@example.invalid tenant aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            AssertEx.DoesNotContain("person@example.invalid", redacted);
            AssertEx.DoesNotContain("aaaaaaaa-aaaa", redacted);
            AssertEx.Contains("[redacted email]", redacted);
            AssertEx.Contains("[redacted identifier]", redacted);
        }

        private static void ChecksTrustedRoots()
        {
            string root = Path.Combine(Path.GetTempPath(), "KmsClientManagerTests-" + Guid.NewGuid().ToString("N"));
            string outside = Path.Combine(Path.GetTempPath(), "KmsClientManagerOutside-" + Guid.NewGuid().ToString("N") + ".tmp");
            Directory.CreateDirectory(root);
            string inside = Path.Combine(root, "tool.tmp");
            try
            {
                File.WriteAllText(inside, "fixture");
                File.WriteAllText(outside, "fixture");
                AssertEx.False(
                    TrustedPathResolver.IsTrustedExistingFile(root, inside),
                    "A user-owned writable temp file must not be trusted for elevation.");
                AssertEx.False(TrustedPathResolver.IsTrustedExistingFile(root, outside));
                AssertEx.False(TrustedPathResolver.IsTrustedExistingFile(root, Path.Combine(root, "missing.tmp")));
                string powerShell = TrustedPathResolver.FindTrustedWindowsPowerShell();
                AssertEx.True(!string.IsNullOrEmpty(powerShell) && File.Exists(powerShell));
            }
            finally
            {
                if (File.Exists(inside)) File.Delete(inside);
                if (Directory.Exists(root)) Directory.Delete(root);
                if (File.Exists(outside)) File.Delete(outside);
            }
        }

        private static void RejectsLowPrivilegeWriteRules()
        {
            SecurityIdentifier users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            SecurityIdentifier system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            FileSystemAccessRule writable = new FileSystemAccessRule(
                users,
                FileSystemRights.WriteData,
                AccessControlType.Allow);
            FileSystemAccessRule readable = new FileSystemAccessRule(
                users,
                FileSystemRights.ReadAndExecute,
                AccessControlType.Allow);

            AssertEx.True(TrustedPathResolver.IsDangerousLowPrivilegeWriteRule(writable, users));
            AssertEx.False(TrustedPathResolver.IsDangerousLowPrivilegeWriteRule(readable, users));
            AssertEx.True(TrustedPathResolver.IsTrustedOwner(system));
            AssertEx.False(TrustedPathResolver.IsTrustedOwner(users));
        }

        private static void RejectsCustomCallerGroupWriteRules()
        {
            SecurityIdentifier customGroup = new SecurityIdentifier("S-1-5-21-111111111-222222222-333333333-1001");
            SecurityIdentifier administrators = new SecurityIdentifier(
                WellKnownSidType.BuiltinAdministratorsSid,
                null);
            IList<SecurityIdentifier> callerSids = new List<SecurityIdentifier> { customGroup };

            FileSystemAccessRule customGroupWrite = new FileSystemAccessRule(
                customGroup,
                FileSystemRights.Modify,
                AccessControlType.Allow);
            AssertEx.True(TrustedPathResolver.IsDangerousCallerWriteRule(customGroupWrite, callerSids));
            AssertEx.True(TrustedPathResolver.IsDangerousUntrustedWriteRule(customGroupWrite));

            FileSystemAccessRule trustedAdministratorWrite = new FileSystemAccessRule(
                administrators,
                FileSystemRights.FullControl,
                AccessControlType.Allow);
            AssertEx.False(TrustedPathResolver.IsDangerousCallerWriteRule(
                trustedAdministratorWrite,
                new List<SecurityIdentifier> { administrators }));
            AssertEx.False(TrustedPathResolver.IsDangerousUntrustedWriteRule(trustedAdministratorWrite));

            FileSystemAccessRule inheritOnlyTemplate = new FileSystemAccessRule(
                customGroup,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.InheritOnly,
                AccessControlType.Allow);
            AssertEx.False(TrustedPathResolver.IsDangerousCallerWriteRule(inheritOnlyTemplate, callerSids));
            AssertEx.False(TrustedPathResolver.IsDangerousUntrustedWriteRule(inheritOnlyTemplate));
        }

        private static void SelectsOfficeRegistryView()
        {
            const string programFiles = @"C:\Program Files";
            const string programFilesX86 = @"C:\Program Files (x86)";
            AssertEx.Equal(
                (RegistryView?)RegistryView.Registry64,
                OfficeRegistryViewSelector.Select(
                    @"C:\Program Files\Microsoft Office\root\Office16\OSPP.VBS",
                    programFiles,
                    programFilesX86,
                    true));
            AssertEx.Equal(
                (RegistryView?)RegistryView.Registry32,
                OfficeRegistryViewSelector.Select(
                    @"C:\Program Files (x86)\Microsoft Office\Office16\OSPP.VBS",
                    programFiles,
                    programFilesX86,
                    true));
            AssertEx.Equal(
                (RegistryView?)RegistryView.Registry32,
                OfficeRegistryViewSelector.Select(
                    @"C:\Program Files\Microsoft Office\Office16\OSPP.VBS",
                    programFiles,
                    string.Empty,
                    false));
            AssertEx.Equal(
                (RegistryView?)null,
                OfficeRegistryViewSelector.Select(
                    @"D:\Untrusted\Office16\OSPP.VBS",
                    programFiles,
                    programFilesX86,
                    true));
            AssertEx.Equal(
                (RegistryView?)null,
                OfficeRegistryViewSelector.Select(programFiles, programFiles, programFilesX86, true));
        }

        private static void PinsOfficeRouteQueryToEligibleIds()
        {
            const string retailId = "44444444-4444-4444-4444-444444444444";
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.OfficeId, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection),
                TestData.Product(TestData.OfficeIdTwo, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection),
                TestData.Product(retailId, LicenseChannel.Retail, source: LicenseSource.OfficeSoftwareProtection)
            };

            string query;
            IList<string> productIds;
            AssertEx.True(LicenseInventoryReader.TryBuildOfficeRouteQuery(products, out query, out productIds));
            AssertEx.Equal(2, productIds.Count);
            AssertEx.Contains("FROM SoftwareLicensingProduct", query);
            AssertEx.Contains("ApplicationID='" + LicenseInventoryReader.OfficeApplicationId + "'", query);
            AssertEx.Contains(TestData.OfficeId, query);
            AssertEx.Contains(TestData.OfficeIdTwo, query);
            AssertEx.DoesNotContain(retailId, query);
            AssertEx.DoesNotContain("SELECT *", query);
        }

        private static void ResolvesOfficeProviderRouteWithoutRegistry()
        {
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.OfficeId, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection),
                TestData.Product(TestData.OfficeIdTwo, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection)
            };
            IList<WmiQueryRow> rows = new List<WmiQueryRow>
            {
                OfficeRouteRow(TestData.OfficeId, "kms.example.test", 1700, string.Empty, null),
                OfficeRouteRow(TestData.OfficeIdTwo, "KMS.EXAMPLE.TEST", 1700, string.Empty, null)
            };

            KmsRoute route;
            AssertEx.True(LicenseInventoryReader.TryResolveOfficeProductRoutesForTest(products, rows, out route));
            AssertEx.False(route.IsAmbiguous);
            AssertEx.Equal(KmsRouteSource.Configured, route.Source);
            AssertEx.Equal("kms.example.test", route.Host);
            AssertEx.Equal((int?)1700, route.Port);
        }

        private static void RejectsDisagreeingOfficeProviderRoutes()
        {
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.OfficeId, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection),
                TestData.Product(TestData.OfficeIdTwo, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection)
            };
            IList<WmiQueryRow> rows = new List<WmiQueryRow>
            {
                OfficeRouteRow(TestData.OfficeId, "one.example.test", 1688, string.Empty, null),
                OfficeRouteRow(TestData.OfficeIdTwo, "two.example.test", 1688, string.Empty, null)
            };

            KmsRoute route;
            AssertEx.True(LicenseInventoryReader.TryResolveOfficeProductRoutesForTest(products, rows, out route));
            AssertEx.True(route.IsAmbiguous);

            rows.RemoveAt(1);
            AssertEx.False(LicenseInventoryReader.TryResolveOfficeProductRoutesForTest(products, rows, out route));
        }

        private static void ToleratesDifferentOfficeDnsDiscoveries()
        {
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.OfficeId, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection),
                TestData.Product(TestData.OfficeIdTwo, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection)
            };
            IList<WmiQueryRow> rows = new List<WmiQueryRow>
            {
                OfficeRouteRow(TestData.OfficeId, string.Empty, 1688, "one.example.test", 1688),
                OfficeRouteRow(TestData.OfficeIdTwo, string.Empty, 1688, "two.example.test", 1688)
            };

            KmsRoute route;
            AssertEx.True(LicenseInventoryReader.TryResolveOfficeProductRoutesForTest(products, rows, out route));
            AssertEx.False(route.IsAmbiguous);
            AssertEx.Equal(KmsRouteSource.None, route.Source);
            AssertEx.Equal(string.Empty, route.Host);
        }

        private static void PreservesOfficeDnsAndCustomPortRoutes()
        {
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.OfficeId, LicenseChannel.VolumeKmsClient, source: LicenseSource.OfficeSoftwareProtection)
            };
            KmsRoute route;
            AssertEx.True(LicenseInventoryReader.TryResolveOfficeProductRoutesForTest(
                products,
                new List<WmiQueryRow>
                {
                    OfficeRouteRow(TestData.OfficeId, string.Empty, 1688, "dns.example.test", 1688)
                },
                out route));
            AssertEx.Equal(KmsRouteSource.DnsDiscovered, route.Source);
            AssertEx.Equal("dns.example.test", route.Host);

            AssertEx.True(LicenseInventoryReader.TryResolveOfficeProductRoutesForTest(
                products,
                new List<WmiQueryRow>
                {
                    OfficeRouteRow(TestData.OfficeId, string.Empty, 1700, "dns.example.test", 1688)
                },
                out route));
            AssertEx.Equal(KmsRouteSource.None, route.Source);
            AssertEx.Equal(string.Empty, route.Host);
            AssertEx.Equal((int?)1700, route.Port);
        }

        private static void HidesUnverifiedOfficeRegistryRoute()
        {
            InventorySnapshot snapshot = TestData.Snapshot(
                officeProducts: new List<ProductLicenseRecord>
                {
                    TestData.Product(
                        TestData.OfficeId,
                        LicenseChannel.VolumeKmsClient,
                        source: LicenseSource.OfficeSoftwareProtection)
                },
                officeRoute: new KmsRoute("internal.example.test", 1688, KmsRouteSource.Registry, false),
                officeRouteIsAuthoritative: false);

            string visible = InventoryPresentation.FormatOfficeRoute(snapshot);
            AssertEx.Equal("Unable to read reliably", visible);
            AssertEx.DoesNotContain("internal.example.test", visible);
        }

        private static void MarksOfficeRouteNotApplicable()
        {
            InventorySnapshot noOffice = TestData.Snapshot(officeRouteIsAuthoritative: false);
            InventorySnapshot retailOnly = TestData.Snapshot(
                officeProducts: new List<ProductLicenseRecord>
                {
                    TestData.Product(
                        TestData.OfficeId,
                        LicenseChannel.Retail,
                        source: LicenseSource.OfficeSoftwareProtection)
                },
                officeRouteIsAuthoritative: false);

            AssertEx.Equal("Not applicable", InventoryPresentation.FormatOfficeRoute(noOffice));
            AssertEx.Equal("Not applicable", InventoryPresentation.FormatOfficeRoute(retailOnly));
        }

        private static WmiQueryRow OfficeRouteRow(
            string id,
            string configuredHost,
            int? configuredPort,
            string discoveredHost,
            int? discoveredPort)
        {
            return new WmiQueryRow(new Dictionary<string, object>
            {
                { "ID", id },
                { "KeyManagementServiceMachine", configuredHost },
                { "KeyManagementServicePort", configuredPort },
                { "DiscoveredKeyManagementServiceMachineName", discoveredHost },
                { "DiscoveredKeyManagementServiceMachinePort", discoveredPort }
            });
        }

        private static void EnforcesWmiDeadline()
        {
            object completedGate = new object();
            AssertEx.Equal(
                WmiWaitOutcome.Completed,
                WmiDeadlineWaiter.Wait(completedGate, delegate { return true; }, TimeSpan.FromSeconds(1), CancellationToken.None));

            object timeoutGate = new object();
            AssertEx.Equal(
                WmiWaitOutcome.TimedOut,
                WmiDeadlineWaiter.Wait(timeoutGate, delegate { return false; }, TimeSpan.FromMilliseconds(20), CancellationToken.None));

            using (CancellationTokenSource cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                object cancelledGate = new object();
                AssertEx.Equal(
                    WmiWaitOutcome.Cancelled,
                    WmiDeadlineWaiter.Wait(cancelledGate, delegate { return false; }, TimeSpan.FromSeconds(1), cancellation.Token));
            }
        }

        private static void EnforcesProcessTimeout()
        {
            string command = Environment.GetEnvironmentVariable("ComSpec");
            AssertEx.True(!string.IsNullOrEmpty(command) && File.Exists(command), "The Windows command processor was not found.");
            BoundedProcessResult result = BoundedProcessRunner.Run(
                command,
                "/d /c ping 127.0.0.1 -n 6 >nul",
                Path.GetTempPath(),
                TimeSpan.FromMilliseconds(150),
                128,
                CancellationToken.None);
            AssertEx.True(result.Started);
            AssertEx.True(result.TimedOut);
        }
    }
}
