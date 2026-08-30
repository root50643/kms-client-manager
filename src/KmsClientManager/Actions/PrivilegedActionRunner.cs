using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace KmsClientManager
{
    public sealed class PrivilegedActionRunner
    {
        private readonly Func<InventorySnapshot> readInventory;
        private readonly WindowsLicensingActions windowsActions;
        private readonly OfficeLicensingActions officeActions;

        public PrivilegedActionRunner()
            : this(
                () => new LicenseInventoryReader().ReadForPrivilegedAction(),
                new WindowsLicensingActions(),
                new OfficeLicensingActions())
        {
        }

        internal PrivilegedActionRunner(
            Func<InventorySnapshot> readInventory,
            WindowsLicensingActions windowsActions,
            OfficeLicensingActions officeActions)
        {
            if (readInventory == null)
            {
                throw new ArgumentNullException("readInventory");
            }

            this.readInventory = readInventory;
            this.windowsActions = windowsActions ?? throw new ArgumentNullException("windowsActions");
            this.officeActions = officeActions ?? throw new ArgumentNullException("officeActions");
        }

        public IReadOnlyList<ActionResult> Run(ElevatedRequest request)
        {
            List<ActionResult> results = new List<ActionResult>();
            string requestError;
            if (!ElevatedCommandLine.TryValidateRequest(request, out requestError))
            {
                results.Add(ActionResult.Failure(
                    ProductTarget.Windows | ProductTarget.Office,
                    "INVALID_ELEVATED_REQUEST",
                    requestError));
                return new ReadOnlyCollection<ActionResult>(results);
            }

            if (!AdministratorContext.IsAdministrator())
            {
                AddSelectedFailures(
                    request.Targets,
                    results,
                    "ELEVATION_REQUIRED",
                    "Administrator approval is required for licensing changes.");
                return new ReadOnlyCollection<ActionResult>(results);
            }

            return TargetActionOrchestrator.Run(
                request.Targets,
                delegate { return RunWindows(request); },
                delegate { return RunOffice(request); });
        }

        private ActionResult RunWindows(ElevatedRequest request)
        {
            try
            {
                InventorySnapshot snapshot = readInventory();
                if (snapshot == null || snapshot.WindowsEligibility == null)
                {
                    return ActionResult.Failure(
                        ProductTarget.Windows,
                        "WINDOWS_INVENTORY_UNAVAILABLE",
                        "Windows licensing information could not be read reliably.");
                }

                EligibilityInfo eligibility = snapshot.WindowsEligibility;
                if (!eligibility.IsEligible || !HasExactEligibleWindowsProduct(snapshot, eligibility.ProductId))
                {
                    return ActionResult.Failure(
                        ProductTarget.Windows,
                        "WINDOWS_NOT_ELIGIBLE",
                        "Windows is not an unambiguous Volume KMS client.");
                }

                return windowsActions.Execute(request, snapshot, readInventory);
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                return ActionResult.Failure(
                    ProductTarget.Windows,
                    "WINDOWS_ACTION_FAILED",
                    "The Windows licensing operation failed safely.");
            }
        }

        private ActionResult RunOffice(ElevatedRequest request)
        {
            try
            {
                InventorySnapshot snapshot = readInventory();
                if (snapshot == null || snapshot.OfficeEligibility == null)
                {
                    return ActionResult.Failure(
                        ProductTarget.Office,
                        "OFFICE_INVENTORY_UNAVAILABLE",
                        "Office licensing information could not be read reliably.");
                }

                EligibilityInfo eligibility = snapshot.OfficeEligibility;
                if (!eligibility.IsEligible || !HasEligibleOfficeProducts(snapshot))
                {
                    return ActionResult.Failure(
                        ProductTarget.Office,
                        "OFFICE_NOT_ELIGIBLE",
                        "Office is not an unambiguous Volume KMS client installation.");
                }

                string trustedScriptPath;
                if (!OfficeScriptPolicy.TryResolve(snapshot.OfficeScriptPath, out trustedScriptPath))
                {
                    return ActionResult.Failure(
                        ProductTarget.Office,
                        "OFFICE_SCRIPT_NOT_TRUSTED",
                        "The trusted Office licensing script could not be resolved.");
                }

                return officeActions.Execute(request, snapshot, trustedScriptPath, readInventory);
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                return ActionResult.Failure(
                    ProductTarget.Office,
                    "OFFICE_ACTION_FAILED",
                    "The Office licensing operation failed safely.");
            }
        }

        private static bool HasExactEligibleWindowsProduct(InventorySnapshot snapshot, string productId)
        {
            if (string.IsNullOrEmpty(productId))
            {
                return false;
            }

            int matches = 0;
            foreach (ProductLicenseRecord product in snapshot.WindowsProducts)
            {
                if (product != null
                    && !product.IsAddOn
                    && product.Channel == LicenseChannel.VolumeKmsClient
                    && string.Equals(product.ProductId, productId, StringComparison.OrdinalIgnoreCase))
                {
                    matches++;
                }
            }

            return matches == 1;
        }

        private static bool HasEligibleOfficeProducts(InventorySnapshot snapshot)
        {
            int count = 0;
            foreach (ProductLicenseRecord product in snapshot.OfficeProducts)
            {
                if (product == null || product.Channel != LicenseChannel.VolumeKmsClient)
                {
                    return false;
                }

                count++;
            }

            return count > 0;
        }

        private static void AddSelectedFailures(
            ProductTarget targets,
            IList<ActionResult> results,
            string code,
            string message)
        {
            if ((targets & ProductTarget.Windows) == ProductTarget.Windows)
            {
                results.Add(ActionResult.Failure(ProductTarget.Windows, code, message));
            }

            if ((targets & ProductTarget.Office) == ProductTarget.Office)
            {
                results.Add(ActionResult.Failure(ProductTarget.Office, code, message));
            }
        }
    }

    internal static class TargetActionOrchestrator
    {
        internal static IReadOnlyList<ActionResult> Run(
            ProductTarget targets,
            Func<ActionResult> runWindows,
            Func<ActionResult> runOffice)
        {
            if (runWindows == null)
            {
                throw new ArgumentNullException("runWindows");
            }

            if (runOffice == null)
            {
                throw new ArgumentNullException("runOffice");
            }

            List<ActionResult> results = new List<ActionResult>();
            if ((targets & ProductTarget.Windows) == ProductTarget.Windows)
            {
                results.Add(runWindows());
            }

            if ((targets & ProductTarget.Office) == ProductTarget.Office)
            {
                results.Add(runOffice());
            }

            return new ReadOnlyCollection<ActionResult>(results);
        }
    }

    internal static class ExceptionPolicy
    {
        internal static bool IsExpected(Exception exception)
        {
            return !(exception is OutOfMemoryException)
                && !(exception is StackOverflowException)
                && !(exception is AccessViolationException)
                && !(exception is AppDomainUnloadedException)
                && !(exception is BadImageFormatException);
        }
    }
}
