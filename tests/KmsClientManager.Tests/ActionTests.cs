using System;
using System.Collections.Generic;

namespace KmsClientManager.Tests
{
    internal static class ActionTests
    {
        internal static void Register(TestSuite suite)
        {
            suite.Add("Elevated command line accepts only the canonical set-activate form", ParsesSetActivate);
            suite.Add("Elevated command line accepts activate and restore", ParsesSimpleActions);
            suite.Add("Elevated command line rejects unknown and reordered arguments", RejectsUnknownArguments);
            suite.Add("Elevated command line rejects endpoint data for non-set actions", RejectsEndpointOnSimpleActions);
            suite.Add("Elevated command line serialization is canonical", SerializesCanonicalArguments);
            suite.Add("UAC cancellation is recognized by its native error code", RecognizesUacCancellation);
            suite.Add("Action exit code reports each failed target independently", CombinesActionExitCodes);
            suite.Add("Selected targets run independently when one target fails", RunsSelectedTargetsIndependently);
            suite.Add("Windows set-and-activate verifies the route and licensed state", VerifiesWindowsSuccess);
            suite.Add("Windows route is rolled back when activation fails", RollsBackWindowsFailure);
            suite.Add("Windows treats an absent WMI method return as indeterminate", AcceptsIndeterminateWindowsMethodReturn);
            suite.Add("Windows rejects a known nonzero WMI method return", RejectsKnownWindowsMethodFailure);
            suite.Add("Windows rejects a malformed WMI method return", RejectsMalformedWindowsMethodReturn);
            suite.Add("Windows rejects a silently unchanged route", RejectsUnchangedWindowsRoute);
            suite.Add("Windows rejects a silently unchanged DNS restore", RejectsUnchangedWindowsDnsRestore);
            suite.Add("Windows rejects a silently unchanged license state", RejectsUnchangedWindowsLicenseState);
            suite.Add("Windows reports an unverified rollback", ReportsUnverifiedWindowsRollback);
            suite.Add("Office set-and-activate verifies every volume product", VerifiesOfficeSuccess);
            suite.Add("Office route is rolled back when activation fails", RollsBackOfficeFailure);
            suite.Add("Office rollback restores the implicit default port", RestoresOfficeDefaultPort);
            suite.Add("Office rollback restores a DNS route with a custom port", RestoresOfficeDnsCustomPort);
            suite.Add("Office restore accepts an authoritative DNS-discovered host", AcceptsOfficeDnsDiscoveredRoute);
            suite.Add("Office route verification tolerates bounded provider synchronization delay", RetriesOfficeProviderRouteUntilSynchronized);
            suite.Add("Office route verification rejects an authoritative provider mismatch", RejectsOfficeProviderMismatch);
            suite.Add("Office route verification rejects registry-only rereads", RejectsRegistryOnlyOfficeRoute);
            suite.Add("Office action pins the original eligible product ID set", RejectsChangedOfficeProductSet);
            suite.Add("Office action rechecks non-route eligibility before activation", RejectsChangedOfficeEligibility);
            suite.Add("32-bit Office uses the SysWOW64 script host", Selects32BitOfficeScriptHost);
            suite.Add("Office script output retains only a safe hexadecimal error code", SanitizesOfficeOutput);
        }

        private static void ParsesSetActivate()
        {
            ElevatedRequest request;
            string error;
            AssertEx.True(ElevatedCommandLine.TryParse(
                new[] { "--elevated", "set-activate", "--targets", "windows,office", "--host", "KMS.EXAMPLE.COM", "--port", "1688" },
                out request,
                out error));
            AssertEx.Equal(ElevatedAction.SetActivate, request.Action);
            AssertEx.Equal(ProductTarget.Windows | ProductTarget.Office, request.Targets);
            AssertEx.Equal("kms.example.com", request.Host);
            AssertEx.Equal(1688, request.Port);
        }

        private static void ParsesSimpleActions()
        {
            ElevatedRequest request;
            string error;
            AssertEx.True(ElevatedCommandLine.TryParse(
                new[] { "--elevated", "activate", "--targets", "windows" }, out request, out error));
            AssertEx.Equal(ElevatedAction.Activate, request.Action);
            AssertEx.True(ElevatedCommandLine.TryParse(
                new[] { "--elevated", "restore", "--targets", "office" }, out request, out error));
            AssertEx.Equal(ElevatedAction.Restore, request.Action);
        }

        private static void RejectsUnknownArguments()
        {
            foreach (string[] arguments in new[]
            {
                new[] { "--elevated", "run", "--targets", "windows" },
                new[] { "--elevated", "activate", "--target", "windows" },
                new[] { "--elevated", "activate", "--targets", "all" },
                new[] { "--elevated", "activate", "--targets", "office,windows" },
                new[] { "--elevated", "activate", "--targets", "windows", "--extra" }
            })
            {
                ElevatedRequest request;
                string error;
                AssertEx.False(ElevatedCommandLine.TryParse(arguments, out request, out error));
            }
        }

        private static void RejectsEndpointOnSimpleActions()
        {
            ElevatedRequest request;
            string error;
            AssertEx.False(ElevatedCommandLine.TryParse(
                new[] { "--elevated", "activate", "--targets", "windows", "--host", "kms", "--port", "1688" },
                out request,
                out error));
            AssertEx.False(ElevatedCommandLine.TryValidateRequest(
                new ElevatedRequest(ElevatedAction.Restore, ProductTarget.Windows, "kms", 1688),
                out error));
        }

        private static void SerializesCanonicalArguments()
        {
            string arguments = ElevatedCommandLine.CreateArguments(
                ElevatedRequest.CreateSetActivate(ProductTarget.Windows | ProductTarget.Office, "KMS.Example.com", 1688));
            AssertEx.Equal(
                "--elevated set-activate --targets windows,office --host kms.example.com --port 1688",
                arguments);
        }

        private static void RecognizesUacCancellation()
        {
            AssertEx.True(ElevationLauncher.IsUserCancellationError(1223));
            AssertEx.False(ElevationLauncher.IsUserCancellationError(5));
        }

        private static void CombinesActionExitCodes()
        {
            AssertEx.Equal(0, ActionExitCode.FromResults(new[]
            {
                ActionResult.Success(ProductTarget.Windows, "OK", "Done")
            }));
            AssertEx.Equal(1, ActionExitCode.FromResults(new[]
            {
                ActionResult.Failure(ProductTarget.Windows, "FAILED", "Failed")
            }));
            AssertEx.Equal(3, ActionExitCode.FromResults(new[]
            {
                ActionResult.Failure(ProductTarget.Windows, "FAILED", "Failed"),
                ActionResult.Failure(ProductTarget.Office, "FAILED", "Failed")
            }));
            AssertEx.Equal(2, ActionExitCode.FromResults(new[]
            {
                ActionResult.Success(ProductTarget.Windows, "OK", "Done"),
                ActionResult.Failure(ProductTarget.Office, "FAILED", "Failed")
            }));
        }

        private static void RunsSelectedTargetsIndependently()
        {
            int windowsRuns = 0;
            int officeRuns = 0;
            IReadOnlyList<ActionResult> results = TargetActionOrchestrator.Run(
                ProductTarget.Windows | ProductTarget.Office,
                delegate
                {
                    windowsRuns++;
                    return ActionResult.Success(ProductTarget.Windows, "WINDOWS_OK", "Windows succeeded.");
                },
                delegate
                {
                    officeRuns++;
                    return ActionResult.Failure(ProductTarget.Office, "OFFICE_FAILED", "Office failed.");
                });

            AssertEx.Equal(1, windowsRuns);
            AssertEx.Equal(1, officeRuns);
            AssertEx.Equal(2, results.Count);
            AssertEx.True(results[0].Succeeded);
            AssertEx.False(results[1].Succeeded);
            AssertEx.Equal(2, ActionExitCode.FromResults(results));
        }

        private static void VerifiesWindowsSuccess()
        {
            FakeWindowsWmiClient client = new FakeWindowsWmiClient("old.example.test", 1688, false);
            WindowsLicensingActions actions = new WindowsLicensingActions(client);
            InventorySnapshot initial = CreateWindowsSnapshot(client, LicenseState.InitialGrace);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Windows, "new.example.test", 1700),
                initial,
                () => CreateWindowsSnapshot(client, client.Activated ? LicenseState.Licensed : LicenseState.InitialGrace));

            AssertEx.True(result.Succeeded, result.Code);
            AssertEx.Equal("new.example.test", client.Route.Host);
            AssertEx.Equal((int?)1700, client.Route.Port);
            AssertEx.True(client.Activated);
        }

        private static void RollsBackWindowsFailure()
        {
            FakeWindowsWmiClient client = new FakeWindowsWmiClient("old.example.test", 1688, true);
            WindowsLicensingActions actions = new WindowsLicensingActions(client);
            InventorySnapshot initial = CreateWindowsSnapshot(client, LicenseState.InitialGrace);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Windows, "new.example.test", 1700),
                initial,
                () => CreateWindowsSnapshot(client, LicenseState.InitialGrace));

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("old.example.test", client.Route.Host);
            AssertEx.Equal((int?)1688, client.Route.Port);
            AssertEx.Contains("restored", result.Message);
        }

        private static void AcceptsIndeterminateWindowsMethodReturn()
        {
            WindowsWmiClient.RejectKnownMethodFailure(null, "WINDOWS_FIXTURE_FAILED");
            WindowsWmiClient.RejectKnownMethodFailure(DBNull.Value, "WINDOWS_FIXTURE_FAILED");
            WindowsWmiClient.RejectKnownMethodFailure(0U, "WINDOWS_FIXTURE_FAILED");
        }

        private static void RejectsKnownWindowsMethodFailure()
        {
            try
            {
                WindowsWmiClient.RejectKnownMethodFailure(0xC004F074U, "WINDOWS_FIXTURE_FAILED");
                AssertEx.True(false, "A known WMI failure code must be rejected.");
            }
            catch (LicensingOperationException exception)
            {
                AssertEx.Equal("WINDOWS_FIXTURE_FAILED_0xC004F074", exception.SafeCode);
            }
        }

        private static void RejectsMalformedWindowsMethodReturn()
        {
            try
            {
                WindowsWmiClient.RejectKnownMethodFailure("not-a-number", "WINDOWS_FIXTURE_FAILED");
                AssertEx.True(false, "A malformed WMI return value must not be accepted.");
            }
            catch (FormatException)
            {
                // Conversion failure is handled by the action boundary as a safe failure.
            }
        }

        private static void RejectsUnchangedWindowsRoute()
        {
            FakeWindowsWmiClient client = new FakeWindowsWmiClient(
                "old.example.test",
                1688,
                false,
                true);
            WindowsLicensingActions actions = new WindowsLicensingActions(client);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Windows, "new.example.test", 1700),
                CreateWindowsSnapshot(client, LicenseState.InitialGrace),
                () => CreateWindowsSnapshot(client, LicenseState.InitialGrace));

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("WINDOWS_ROUTE_VERIFY_FAILED", result.Code);
            AssertEx.Equal("old.example.test", client.Route.Host);
            AssertEx.Equal((int?)1688, client.Route.Port);
            AssertEx.False(client.Activated);
        }

        private static void RejectsUnchangedWindowsDnsRestore()
        {
            FakeWindowsWmiClient client = new FakeWindowsWmiClient(
                "old.example.test",
                1688,
                failActivationValue: false,
                ignoreClearRouteValue: true);
            WindowsLicensingActions actions = new WindowsLicensingActions(client);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateRestore(ProductTarget.Windows),
                CreateWindowsSnapshot(client, LicenseState.InitialGrace),
                () => CreateWindowsSnapshot(client, LicenseState.InitialGrace));

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("WINDOWS_DNS_VERIFY_FAILED", result.Code);
            AssertEx.Equal("old.example.test", client.Route.Host);
            AssertEx.Equal((int?)1688, client.Route.Port);
            AssertEx.False(client.Activated);
        }

        private static void RejectsUnchangedWindowsLicenseState()
        {
            FakeWindowsWmiClient client = new FakeWindowsWmiClient(
                "old.example.test",
                1688,
                false,
                false,
                true);
            WindowsLicensingActions actions = new WindowsLicensingActions(client);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateActivate(ProductTarget.Windows),
                CreateWindowsSnapshot(client, LicenseState.InitialGrace),
                () => CreateWindowsSnapshot(client, LicenseState.InitialGrace));

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("WINDOWS_NOT_LICENSED", result.Code);
            AssertEx.False(client.Activated);
        }

        private static void ReportsUnverifiedWindowsRollback()
        {
            FakeWindowsWmiClient client = new FakeWindowsWmiClient(
                "old.example.test",
                1688,
                failActivationValue: true,
                ignoreRestoreRouteValue: true);
            WindowsLicensingActions actions = new WindowsLicensingActions(client);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Windows, "new.example.test", 1700),
                CreateWindowsSnapshot(client, LicenseState.InitialGrace),
                () => CreateWindowsSnapshot(client, LicenseState.InitialGrace));

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("FIXTURE_ACTIVATION_FAILURE", result.Code);
            AssertEx.Equal("new.example.test", client.Route.Host);
            AssertEx.Equal((int?)1700, client.Route.Port);
            AssertEx.Contains("could not be verified after rollback", result.Message);
        }

        private static void VerifiesOfficeSuccess()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor("old.example.test", 1688, false);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor);
            InventorySnapshot initial = CreateOfficeSnapshot(executor, LicenseState.InitialGrace);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Office, "new.example.test", 1700),
                initial,
                "fixture-ospp.vbs",
                () => CreateOfficeSnapshot(executor, executor.Activated ? LicenseState.Licensed : LicenseState.InitialGrace));

            AssertEx.True(result.Succeeded, result.Code);
            AssertEx.Equal("new.example.test", executor.Host);
            AssertEx.Equal((int?)1700, executor.Port);
            AssertEx.True(executor.Activated);
        }

        private static void RollsBackOfficeFailure()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor("old.example.test", 1688, true);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor);
            InventorySnapshot initial = CreateOfficeSnapshot(executor, LicenseState.InitialGrace);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Office, "new.example.test", 1700),
                initial,
                "fixture-ospp.vbs",
                () => CreateOfficeSnapshot(executor, LicenseState.InitialGrace));

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("old.example.test", executor.Host);
            AssertEx.Equal((int?)1688, executor.Port);
            AssertEx.Contains("restored", result.Message);
        }

        private static void RestoresOfficeDefaultPort()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor("old.example.test", null, true);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor);
            InventorySnapshot initial = CreateOfficeSnapshot(executor, LicenseState.InitialGrace);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Office, "new.example.test", 1700),
                initial,
                "fixture-ospp.vbs",
                () => CreateOfficeSnapshot(executor, LicenseState.InitialGrace));

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("old.example.test", executor.Host);
            AssertEx.Equal((int?)1688, executor.Port);
            AssertEx.Contains("restored", result.Message);
        }

        private static void RestoresOfficeDnsCustomPort()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor(string.Empty, 1700, true);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor);
            InventorySnapshot initial = CreateOfficeSnapshot(executor, LicenseState.InitialGrace);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Office, "new.example.test", 1800),
                initial,
                "fixture-ospp.vbs",
                () => CreateOfficeSnapshot(executor, LicenseState.InitialGrace));

            AssertEx.False(result.Succeeded);
            AssertEx.Equal(string.Empty, executor.Host);
            AssertEx.Equal((int?)1700, executor.Port);
            AssertEx.Contains("restored", result.Message);
        }

        private static void AcceptsOfficeDnsDiscoveredRoute()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor("old.example.test", 1688, false);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor, delegate { });
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateRestore(ProductTarget.Office),
                CreateOfficeSnapshot(executor, LicenseState.InitialGrace),
                "fixture-ospp.vbs",
                () => CreateOfficeSnapshot(
                    "dns.example.test",
                    1688,
                    executor.Activated ? LicenseState.Licensed : LicenseState.InitialGrace,
                    true,
                    KmsRouteSource.DnsDiscovered));

            AssertEx.True(result.Succeeded, result.Code);
            AssertEx.True(executor.Activated);
        }

        private static void RetriesOfficeProviderRouteUntilSynchronized()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor("old.example.test", 1688, false);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor, delegate { });
            InventorySnapshot initial = CreateOfficeSnapshot(executor, LicenseState.InitialGrace);
            int reads = 0;
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Office, "new.example.test", 1700),
                initial,
                "fixture-ospp.vbs",
                delegate
                {
                    reads++;
                    if (reads <= 2)
                    {
                        return CreateOfficeSnapshot(
                            "old.example.test",
                            1688,
                            LicenseState.InitialGrace,
                            true);
                    }

                    return CreateOfficeSnapshot(
                        executor.Host,
                        executor.Port,
                        executor.Activated ? LicenseState.Licensed : LicenseState.InitialGrace,
                        true);
                });

            AssertEx.True(result.Succeeded, result.Code);
            AssertEx.Equal(4, reads);
            AssertEx.True(executor.Activated);
        }

        private static void RejectsOfficeProviderMismatch()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor("old.example.test", 1688, false);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor, delegate { });
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Office, "new.example.test", 1700),
                CreateOfficeSnapshot(executor, LicenseState.InitialGrace),
                "fixture-ospp.vbs",
                () => CreateOfficeSnapshot("different.example.test", 1700, LicenseState.InitialGrace, true));

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("OFFICE_ROUTE_HOST_MISMATCH", result.Code);
            AssertEx.False(executor.Activated);
        }

        private static void RejectsRegistryOnlyOfficeRoute()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor("old.example.test", 1688, false);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor, delegate { });
            InventorySnapshot registryOnly = CreateOfficeSnapshot(
                "old.example.test",
                1688,
                LicenseState.InitialGrace,
                false,
                KmsRouteSource.Registry);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Office, "new.example.test", 1700),
                registryOnly,
                "fixture-ospp.vbs",
                () => registryOnly);

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("OFFICE_ROUTE_PROVIDER_UNAVAILABLE", result.Code);
            AssertEx.Equal("old.example.test", executor.Host);
            AssertEx.False(executor.Activated);
        }

        private static void RejectsChangedOfficeProductSet()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor("old.example.test", 1688, false);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor, delegate { });
            IList<ProductLicenseRecord> changedProducts = new List<ProductLicenseRecord>
            {
                TestData.Product(
                    TestData.OfficeId,
                    LicenseChannel.VolumeKmsClient,
                    LicenseState.InitialGrace,
                    source: LicenseSource.OfficeSoftwareProtection)
            };
            InventorySnapshot changed = TestData.Snapshot(
                officeProducts: changedProducts,
                officeRoute: new KmsRoute("new.example.test", 1700, KmsRouteSource.Configured, false),
                officeRouteIsAuthoritative: true);
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Office, "new.example.test", 1700),
                CreateOfficeSnapshot(executor, LicenseState.InitialGrace),
                "fixture-ospp.vbs",
                () => changed);

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("OFFICE_PRODUCT_SET_CHANGED", result.Code);
            AssertEx.False(executor.Activated);
        }

        private static void RejectsChangedOfficeEligibility()
        {
            FakeOfficeScriptExecutor executor = new FakeOfficeScriptExecutor("old.example.test", 1688, false);
            OfficeLicensingActions actions = new OfficeLicensingActions(executor, delegate { });
            IReadOnlyList<ProductLicenseRecord> sameProducts = CreateOfficeSnapshot(
                executor,
                LicenseState.InitialGrace).OfficeProducts;
            InventorySnapshot conflicted = TestData.Snapshot(
                officeProducts: new List<ProductLicenseRecord>(sameProducts),
                officeRoute: new KmsRoute("new.example.test", 1700, KmsRouteSource.Configured, false),
                officeRouteIsAuthoritative: true,
                officeEligibility: EligibilityInfo.Ineligible(
                    "OFFICE_PROVIDER_CONFLICT",
                    "The providers no longer agree."));
            ActionResult result = actions.Execute(
                ElevatedRequest.CreateSetActivate(ProductTarget.Office, "new.example.test", 1700),
                CreateOfficeSnapshot(executor, LicenseState.InitialGrace),
                "fixture-ospp.vbs",
                () => conflicted);

            AssertEx.False(result.Succeeded);
            AssertEx.Equal("OFFICE_ELIGIBILITY_CHANGED", result.Code);
            AssertEx.False(executor.Activated);
        }

        private static void Selects32BitOfficeScriptHost()
        {
            string selected = OfficeCscriptPathSelector.Select(
                @"C:\Program Files (x86)\Microsoft Office\root\Office16\OSPP.VBS",
                @"C:\Program Files",
                @"C:\Program Files (x86)",
                @"C:\Windows",
                @"C:\Windows\System32",
                true);
            AssertEx.Equal(@"C:\Windows\SysWOW64\cscript.exe", selected);

            selected = OfficeCscriptPathSelector.Select(
                @"C:\Program Files\Microsoft Office\root\Office16\OSPP.VBS",
                @"C:\Program Files",
                @"C:\Program Files (x86)",
                @"C:\Windows",
                @"C:\Windows\System32",
                true);
            AssertEx.Equal(@"C:\Windows\System32\cscript.exe", selected);
        }

        private static void SanitizesOfficeOutput()
        {
            SafeOfficeErrorCodeCollector collector = new SafeOfficeErrorCodeCollector();
            collector.Observe("Last 5 characters of installed product key: ABCDE");
            collector.Observe("User person@example.invalid completed with 0x00000000");
            collector.Observe("Tenant aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa failed with 0xc004f074");
            collector.Observe("A later error 0xDEADBEEF must not replace the first failure.");

            AssertEx.Equal("0xC004F074", collector.SafeErrorCode);
            AssertEx.DoesNotContain("ABCDE", collector.SafeErrorCode);
            AssertEx.DoesNotContain("person@example.invalid", collector.SafeErrorCode);
            AssertEx.DoesNotContain("aaaaaaaa-aaaa", collector.SafeErrorCode);

            SafeOfficeErrorCodeCollector successOnly = new SafeOfficeErrorCodeCollector();
            successOnly.Observe("Completed with 0x00000000 and no licensing error.");
            AssertEx.Equal(null, successOnly.SafeErrorCode);

            SafeOfficeErrorCodeCollector invalidBoundary = new SafeOfficeErrorCodeCollector();
            invalidBoundary.Observe("Do not accept 0xC004F074AA as a truncated HRESULT.");
            AssertEx.Equal(null, invalidBoundary.SafeErrorCode);
        }

        private static InventorySnapshot CreateWindowsSnapshot(FakeWindowsWmiClient client, LicenseState state)
        {
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.WindowsId, LicenseChannel.VolumeKmsClient, state)
            };
            return TestData.Snapshot(
                windowsProducts: products,
                windowsRoute: new KmsRoute(client.Route.Host, client.Route.Port, KmsRouteSource.Configured, false));
        }

        private static InventorySnapshot CreateOfficeSnapshot(FakeOfficeScriptExecutor executor, LicenseState state)
        {
            return CreateOfficeSnapshot(executor.Host, executor.Port, state, true);
        }

        private static InventorySnapshot CreateOfficeSnapshot(
            string host,
            int? port,
            LicenseState state,
            bool isAuthoritative,
            KmsRouteSource? sourceOverride = null)
        {
            IList<ProductLicenseRecord> products = new List<ProductLicenseRecord>
            {
                TestData.Product(TestData.OfficeId, LicenseChannel.VolumeKmsClient, state, source: LicenseSource.OfficeSoftwareProtection),
                TestData.Product(TestData.OfficeIdTwo, LicenseChannel.VolumeKmsClient, state, source: LicenseSource.OfficeSoftwareProtection)
            };
            KmsRouteSource source = sourceOverride
                ?? (string.IsNullOrEmpty(host) ? KmsRouteSource.None : KmsRouteSource.Configured);
            KmsRoute route = new KmsRoute(host, port, source, false);
            return TestData.Snapshot(
                officeProducts: products,
                officeRoute: route,
                officeRouteIsAuthoritative: isAuthoritative);
        }

        private sealed class FakeWindowsWmiClient : WindowsWmiClient
        {
            private readonly bool failActivation;
            private readonly bool ignoreSetRoute;
            private readonly bool ignoreActivation;
            private readonly bool ignoreClearRoute;
            private readonly bool ignoreRestoreRoute;

            internal FakeWindowsWmiClient(
                string host,
                int? port,
                bool failActivationValue,
                bool ignoreSetRouteValue = false,
                bool ignoreActivationValue = false,
                bool ignoreClearRouteValue = false,
                bool ignoreRestoreRouteValue = false)
            {
                Route = new WindowsRouteState(host, port);
                failActivation = failActivationValue;
                ignoreSetRoute = ignoreSetRouteValue;
                ignoreActivation = ignoreActivationValue;
                ignoreClearRoute = ignoreClearRouteValue;
                ignoreRestoreRoute = ignoreRestoreRouteValue;
            }

            internal WindowsRouteState Route { get; private set; }

            internal bool Activated { get; private set; }

            internal override WindowsRouteState ReadRoute()
            {
                return new WindowsRouteState(Route.Host, Route.Port);
            }

            internal override void SetRoute(string host, int port)
            {
                if (ignoreSetRoute)
                {
                    return;
                }

                Route = new WindowsRouteState(host, port);
            }

            internal override void ClearRoute()
            {
                if (ignoreClearRoute)
                {
                    return;
                }

                Route = new WindowsRouteState(string.Empty, null);
            }

            internal override void RestoreRoute(WindowsRouteState route)
            {
                if (ignoreRestoreRoute)
                {
                    return;
                }

                Route = new WindowsRouteState(route.Host, route.Port);
            }

            internal override void Activate(Guid activationId)
            {
                if (failActivation)
                {
                    throw new LicensingOperationException("FIXTURE_ACTIVATION_FAILURE");
                }

                if (ignoreActivation)
                {
                    return;
                }

                Activated = true;
            }
        }

        private sealed class FakeOfficeScriptExecutor : OfficeScriptExecutor
        {
            private readonly bool failActivation;

            internal FakeOfficeScriptExecutor(string host, int? port, bool failActivationValue)
                : base(1000)
            {
                Host = host;
                Port = port;
                failActivation = failActivationValue;
            }

            internal string Host { get; private set; }

            internal int? Port { get; private set; }

            internal bool Activated { get; private set; }

            internal override OfficeProcessResult SetHost(string scriptPath, string host)
            {
                Host = host;
                return OfficeProcessResult.Completed(0, null);
            }

            internal override OfficeProcessResult SetPort(string scriptPath, int port)
            {
                Port = port;
                return OfficeProcessResult.Completed(0, null);
            }

            internal override OfficeProcessResult RemoveHost(string scriptPath)
            {
                Host = string.Empty;
                Port = null;
                return OfficeProcessResult.Completed(0, null);
            }

            internal override OfficeProcessResult Activate(string scriptPath)
            {
                if (failActivation)
                {
                    // OSPP can report a licensing HRESULT in output even when cscript exits zero.
                    return OfficeProcessResult.Completed(0, "0xC004F074");
                }

                Activated = true;
                return OfficeProcessResult.Completed(0, null);
            }
        }
    }
}
