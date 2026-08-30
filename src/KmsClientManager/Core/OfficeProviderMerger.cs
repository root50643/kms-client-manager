using System;
using System.Collections.Generic;

namespace KmsClientManager
{
    internal static class OfficeProviderMerger
    {
        internal static IList<ProductLicenseRecord> Merge(
            IList<ProductLicenseRecord> modernRecords,
            IList<ProductLicenseRecord> legacyRecords,
            out bool conflict)
        {
            conflict = false;
            List<ProductLicenseRecord> result = new List<ProductLicenseRecord>();
            Dictionary<string, ProductLicenseRecord> recordsByIdentity =
                new Dictionary<string, ProductLicenseRecord>(StringComparer.OrdinalIgnoreCase);

            AddRecords(modernRecords, result, recordsByIdentity, ref conflict);
            AddRecords(legacyRecords, result, recordsByIdentity, ref conflict);
            return result;
        }

        private static void AddRecords(
            IList<ProductLicenseRecord> source,
            ICollection<ProductLicenseRecord> result,
            IDictionary<string, ProductLicenseRecord> recordsByIdentity,
            ref bool conflict)
        {
            if (source == null)
            {
                return;
            }

            for (int index = 0; index < source.Count; index++)
            {
                ProductLicenseRecord candidate = source[index];
                Guid productId;
                if (!Guid.TryParse(candidate.ProductId, out productId))
                {
                    conflict = true;
                    result.Add(candidate);
                    continue;
                }

                string identity = "id:" + productId.ToString("D");
                ProductLicenseRecord existing;
                if (!recordsByIdentity.TryGetValue(identity, out existing))
                {
                    recordsByIdentity.Add(identity, candidate);
                    result.Add(candidate);
                    continue;
                }

                if (existing.Channel != candidate.Channel ||
                    existing.State != candidate.State ||
                    existing.IsAddOn != candidate.IsAddOn)
                {
                    conflict = true;
                }
            }
        }

    }
}
