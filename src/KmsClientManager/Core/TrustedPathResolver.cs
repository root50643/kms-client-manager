using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace KmsClientManager
{
    internal sealed class TrustedToolSelection
    {
        internal TrustedToolSelection(IList<string> candidates)
        {
            Candidates = new List<string>(candidates ?? new List<string>()).AsReadOnly();
            UniquePath = Candidates.Count == 1 ? Candidates[0] : string.Empty;
        }

        internal IList<string> Candidates { get; private set; }

        internal string UniquePath { get; private set; }

        internal bool IsAmbiguous
        {
            get { return Candidates.Count > 1; }
        }
    }

    internal static class TrustedPathResolver
    {
        private const string OfficeDirectory = "Microsoft Office";

        // These primitive rights cover writing file contents, creating or deleting children,
        // replacing metadata, changing the DACL, and taking ownership. Composite values such
        // as Write, Modify, and FullControl contain one or more of these bits.
        private const FileSystemRights DangerousWriteRights =
            FileSystemRights.WriteData |
            FileSystemRights.AppendData |
            FileSystemRights.WriteExtendedAttributes |
            FileSystemRights.WriteAttributes |
            FileSystemRights.DeleteSubdirectoriesAndFiles |
            FileSystemRights.Delete |
            FileSystemRights.ChangePermissions |
            FileSystemRights.TakeOwnership;

        private static readonly SecurityIdentifier TrustedInstallerSid = new SecurityIdentifier(
            "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

        internal static TrustedToolSelection FindOfficeScripts()
        {
            return FindOfficeFiles(
                Path.Combine(OfficeDirectory, "Office16", "OSPP.VBS"),
                Path.Combine(OfficeDirectory, "root", "Office16", "OSPP.VBS"));
        }

        internal static TrustedToolSelection FindVNextDiagnosticScripts()
        {
            return FindOfficeFiles(Path.Combine(OfficeDirectory, "Office16", "vnextdiag.ps1"));
        }

        internal static string FindTrustedWindowsPowerShell()
        {
            string windowsDirectory = GetWindowsDirectoryPath();
            if (string.IsNullOrEmpty(windowsDirectory))
            {
                return string.Empty;
            }

            string candidate = Path.Combine(
                windowsDirectory,
                "System32",
                "WindowsPowerShell",
                "v1.0",
                "powershell.exe");
            return IsTrustedExistingFile(windowsDirectory, candidate) ? Path.GetFullPath(candidate) : string.Empty;
        }

        internal static bool IsTrustedExistingFile(string trustedRoot, string candidate)
        {
            try
            {
                if (string.IsNullOrEmpty(trustedRoot) || string.IsNullOrEmpty(candidate))
                {
                    return false;
                }

                string root = Path.GetFullPath(trustedRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string path = Path.GetFullPath(candidate);
                string rootPrefix = root + Path.DirectorySeparatorChar;
                if (!path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) ||
                    !Directory.Exists(root) ||
                    !File.Exists(path))
                {
                    return false;
                }

                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                {
                    return false;
                }

                SecurityIdentifier currentUserSid;
                IList<SecurityIdentifier> callerSids = GetCurrentCallerSids(out currentUserSid);
                if (currentUserSid == null || callerSids == null ||
                    !HasTrustedAccessControl(path, false, currentUserSid, callerSids))
                {
                    return false;
                }

                string current = Path.GetDirectoryName(path);
                while (!string.IsNullOrEmpty(current))
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    {
                        return false;
                    }

                    if (!HasTrustedAccessControl(current, true, currentUserSid, callerSids))
                    {
                        return false;
                    }

                    if (string.Equals(current.TrimEnd(Path.DirectorySeparatorChar), root, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    string parent = Path.GetDirectoryName(current);
                    if (string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }

                    current = parent;
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (ArgumentException)
            {
            }
            catch (NotSupportedException)
            {
            }
            catch (SecurityException)
            {
            }
            catch (IdentityNotMappedException)
            {
            }
            catch (InvalidOperationException)
            {
            }

            return false;
        }

        // Pure rule-level policy used by the resolver and by tests. The resolver asks the ACL
        // APIs for SID-based rules, so a non-SID rule is handled as an invalid ACL before this
        // helper is called.
        internal static bool IsDangerousLowPrivilegeWriteRule(
            FileSystemAccessRule rule,
            SecurityIdentifier currentUserSid)
        {
            if (!IsActuallyAppliedDangerousWriteRule(rule))
            {
                return false;
            }

            SecurityIdentifier ruleSid = rule.IdentityReference as SecurityIdentifier;
            if (ruleSid == null || !IsLowPrivilegeSid(ruleSid, currentUserSid))
            {
                return false;
            }

            return (rule.FileSystemRights & DangerousWriteRights) != 0;
        }

        internal static bool IsDangerousCallerWriteRule(
            FileSystemAccessRule rule,
            IEnumerable<SecurityIdentifier> callerSids)
        {
            if (!IsActuallyAppliedDangerousWriteRule(rule) || callerSids == null)
            {
                return false;
            }

            SecurityIdentifier ruleSid = rule.IdentityReference as SecurityIdentifier;
            if (ruleSid == null || IsTrustedOwner(ruleSid))
            {
                return false;
            }

            foreach (SecurityIdentifier callerSid in callerSids)
            {
                if (callerSid != null && ruleSid.Equals(callerSid))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool IsDangerousUntrustedWriteRule(FileSystemAccessRule rule)
        {
            if (!IsActuallyAppliedDangerousWriteRule(rule))
            {
                return false;
            }

            SecurityIdentifier ruleSid = rule.IdentityReference as SecurityIdentifier;
            return ruleSid == null || !IsTrustedOwner(ruleSid);
        }

        internal static bool IsTrustedOwner(SecurityIdentifier ownerSid)
        {
            return ownerSid != null &&
                (ownerSid.IsWellKnown(WellKnownSidType.LocalSystemSid) ||
                 ownerSid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
                 ownerSid.Equals(TrustedInstallerSid));
        }

        private static bool HasTrustedAccessControl(
            string path,
            bool isDirectory,
            SecurityIdentifier currentUserSid,
            IEnumerable<SecurityIdentifier> callerSids)
        {
            FileSystemSecurity security = isDirectory
                ? (FileSystemSecurity)Directory.GetAccessControl(
                    path,
                    AccessControlSections.Access | AccessControlSections.Owner)
                : File.GetAccessControl(
                    path,
                    AccessControlSections.Access | AccessControlSections.Owner);

            byte[] descriptorBytes = security.GetSecurityDescriptorBinaryForm();
            RawSecurityDescriptor descriptor = new RawSecurityDescriptor(descriptorBytes, 0);
            if ((descriptor.ControlFlags & ControlFlags.DiscretionaryAclPresent) == 0 ||
                descriptor.DiscretionaryAcl == null)
            {
                // A missing/null DACL grants access to everyone.
                return false;
            }

            SecurityIdentifier ownerSid = security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if (!IsTrustedOwner(ownerSid))
            {
                return false;
            }

            AuthorizationRuleCollection rules = security.GetAccessRules(
                true,
                true,
                typeof(SecurityIdentifier));
            foreach (AuthorizationRule authorizationRule in rules)
            {
                FileSystemAccessRule rule = authorizationRule as FileSystemAccessRule;
                if (rule == null || !(rule.IdentityReference is SecurityIdentifier))
                {
                    return false;
                }

                if (IsDangerousLowPrivilegeWriteRule(rule, currentUserSid) ||
                    IsDangerousCallerWriteRule(rule, callerSids) ||
                    IsDangerousUntrustedWriteRule(rule))
                {
                    return false;
                }
            }

            return true;
        }

        private static IList<SecurityIdentifier> GetCurrentCallerSids(
            out SecurityIdentifier currentUserSid)
        {
            currentUserSid = null;
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                if (identity == null || identity.User == null)
                {
                    return null;
                }

                currentUserSid = new SecurityIdentifier(identity.User.Value);
                List<SecurityIdentifier> callerSids = new List<SecurityIdentifier>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                AddCallerSid(currentUserSid, callerSids, seen);

                IdentityReferenceCollection groups = identity.Groups;
                if (groups == null)
                {
                    return null;
                }

                foreach (IdentityReference group in groups)
                {
                    SecurityIdentifier groupSid = group as SecurityIdentifier;
                    if (groupSid == null)
                    {
                        groupSid = group.Translate(typeof(SecurityIdentifier)) as SecurityIdentifier;
                    }

                    if (groupSid == null)
                    {
                        return null;
                    }

                    AddCallerSid(groupSid, callerSids, seen);
                }

                return callerSids;
            }
        }

        private static void AddCallerSid(
            SecurityIdentifier sid,
            ICollection<SecurityIdentifier> callerSids,
            ISet<string> seen)
        {
            if (sid != null && seen.Add(sid.Value))
            {
                callerSids.Add(sid);
            }
        }

        private static bool IsActuallyAppliedDangerousWriteRule(FileSystemAccessRule rule)
        {
            return rule != null &&
                rule.AccessControlType == AccessControlType.Allow &&
                (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0 &&
                (rule.FileSystemRights & DangerousWriteRights) != 0;
        }

        private static bool IsLowPrivilegeSid(
            SecurityIdentifier sid,
            SecurityIdentifier currentUserSid)
        {
            if (sid == null)
            {
                return false;
            }

            return sid.IsWellKnown(WellKnownSidType.WorldSid) ||
                sid.IsWellKnown(WellKnownSidType.AuthenticatedUserSid) ||
                sid.IsWellKnown(WellKnownSidType.BuiltinUsersSid) ||
                sid.IsWellKnown(WellKnownSidType.BuiltinGuestsSid) ||
                sid.IsWellKnown(WellKnownSidType.AnonymousSid) ||
                sid.IsWellKnown(WellKnownSidType.InteractiveSid) ||
                (currentUserSid != null &&
                 !IsTrustedOwner(currentUserSid) &&
                 sid.Equals(currentUserSid));
        }

        private static TrustedToolSelection FindOfficeFiles(params string[] relativePaths)
        {
            List<string> candidates = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IList<string> roots = GetProgramFilesRoots();

            for (int rootIndex = 0; rootIndex < roots.Count; rootIndex++)
            {
                string root = roots[rootIndex];
                for (int pathIndex = 0; pathIndex < relativePaths.Length; pathIndex++)
                {
                    string candidate = Path.Combine(root, relativePaths[pathIndex]);
                    if (IsTrustedExistingFile(root, candidate))
                    {
                        string fullPath = Path.GetFullPath(candidate);
                        if (seen.Add(fullPath))
                        {
                            candidates.Add(fullPath);
                        }
                    }
                }
            }

            return new TrustedToolSelection(candidates);
        }

        private static IList<string> GetProgramFilesRoots()
        {
            List<string> roots = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), roots, seen);
            AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), roots, seen);
            return roots;
        }

        private static void AddRoot(string value, ICollection<string> roots, ISet<string> seen)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            try
            {
                string fullPath = Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (Directory.Exists(fullPath) && seen.Add(fullPath))
                {
                    roots.Add(fullPath);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (ArgumentException)
            {
            }
            catch (NotSupportedException)
            {
            }
            catch (SecurityException)
            {
            }
            catch (IdentityNotMappedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static string GetWindowsDirectoryPath()
        {
            StringBuilder buffer = new StringBuilder(260);
            uint length = GetWindowsDirectory(buffer, (uint)buffer.Capacity);
            if (length == 0 || length >= buffer.Capacity)
            {
                return string.Empty;
            }

            return buffer.ToString();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetWindowsDirectory(StringBuilder buffer, uint size);
    }
}
