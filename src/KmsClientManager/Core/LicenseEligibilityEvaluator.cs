using System;
using System.Collections.Generic;

namespace KmsClientManager
{
    internal static class LicenseEligibilityEvaluator
    {
        internal static EligibilityInfo EvaluateWindows(IList<ProductLicenseRecord> products, bool inventoryReliable)
        {
            if (!inventoryReliable)
            {
                return EligibilityInfo.Ineligible(
                    "WINDOWS_INVENTORY_UNRELIABLE",
                    "Windows licensing information could not be read reliably.");
            }

            List<ProductLicenseRecord> primaryProducts = new List<ProductLicenseRecord>();
            List<ProductLicenseRecord> kmsClients = new List<ProductLicenseRecord>();
            for (int index = 0; index < products.Count; index++)
            {
                ProductLicenseRecord product = products[index];
                if (product.IsAddOn)
                {
                    continue;
                }

                if (product.Channel == LicenseChannel.Unknown || product.State == LicenseState.Unknown)
                {
                    return EligibilityInfo.Ineligible(
                        "WINDOWS_LICENSE_UNKNOWN",
                        "Windows has a licensing record that could not be classified reliably.");
                }

                primaryProducts.Add(product);
                if (product.Channel == LicenseChannel.VolumeKmsClient)
                {
                    kmsClients.Add(product);
                }
            }

            if (kmsClients.Count == 0)
            {
                return EligibilityInfo.Ineligible(
                    "WINDOWS_NOT_KMS_CLIENT",
                    "Windows is not an existing Volume KMS client.");
            }

            if (kmsClients.Count != 1 || primaryProducts.Count != 1)
            {
                return EligibilityInfo.Ineligible(
                    "WINDOWS_LICENSE_AMBIGUOUS",
                    "Windows has multiple or mixed installed licensing records.");
            }

            Guid productId;
            if (!Guid.TryParse(kmsClients[0].ProductId, out productId))
            {
                return EligibilityInfo.Ineligible(
                    "WINDOWS_PRODUCT_ID_INVALID",
                    "The Windows activation product identifier could not be validated.");
            }

            return EligibilityInfo.Eligible(
                kmsClients[0].ProductId,
                "One existing Windows Volume KMS client was found.");
        }

        internal static EligibilityInfo EvaluateOffice(
            IList<ProductLicenseRecord> products,
            bool inventoryReliable,
            bool providerConflict,
            int trustedScriptCount,
            bool routeAmbiguous)
        {
            if (!inventoryReliable)
            {
                return EligibilityInfo.Ineligible(
                    "OFFICE_INVENTORY_UNRELIABLE",
                    "Office licensing information could not be read reliably.");
            }

            if (providerConflict)
            {
                return EligibilityInfo.Ineligible(
                    "OFFICE_PROVIDER_CONFLICT",
                    "Office licensing providers returned conflicting records.");
            }

            if (trustedScriptCount == 0)
            {
                return EligibilityInfo.Ineligible(
                    "OFFICE_OSPP_NOT_FOUND",
                    "A trusted Office16 OSPP.VBS script was not found.");
            }

            if (trustedScriptCount != 1)
            {
                return EligibilityInfo.Ineligible(
                    "OFFICE_OSPP_AMBIGUOUS",
                    "More than one trusted Office16 OSPP.VBS script was found.");
            }

            if (routeAmbiguous)
            {
                return EligibilityInfo.Ineligible(
                    "OFFICE_ROUTE_AMBIGUOUS",
                    "The 32-bit and 64-bit Office KMS routes do not agree.");
            }

            if (products.Count == 0)
            {
                return EligibilityInfo.Ineligible(
                    "OFFICE_VOLUME_NOT_FOUND",
                    "No installed Office volume-license record was found.");
            }

            ProductLicenseRecord singleKmsProduct = null;
            int kmsCount = 0;
            for (int index = 0; index < products.Count; index++)
            {
                ProductLicenseRecord product = products[index];
                Guid productId;
                if (!Guid.TryParse(product.ProductId, out productId))
                {
                    return EligibilityInfo.Ineligible(
                        "OFFICE_PRODUCT_ID_INVALID",
                        "An Office licensing product identifier could not be validated.");
                }

                if (product.Channel != LicenseChannel.VolumeKmsClient || product.State == LicenseState.Unknown)
                {
                    return EligibilityInfo.Ineligible(
                        "OFFICE_LICENSE_MIXED",
                        "Office has a Retail, MAK, mixed, or unknown licensing record.");
                }

                kmsCount++;
                singleKmsProduct = product;
            }

            if (kmsCount == 0)
            {
                return EligibilityInfo.Ineligible(
                    "OFFICE_VOLUME_NOT_FOUND",
                    "No installed Office Volume KMS client was found.");
            }

            return EligibilityInfo.Eligible(
                kmsCount == 1 && singleKmsProduct != null ? singleKmsProduct.ProductId : string.Empty,
                "Existing Office Volume KMS client records were found.");
        }
    }
}
