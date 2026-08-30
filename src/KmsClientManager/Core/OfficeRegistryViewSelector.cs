using System;
using System.IO;
using Microsoft.Win32;

namespace KmsClientManager
{
    internal static class OfficeRegistryViewSelector
    {
        internal static RegistryView? SelectForCurrentSystem(string officeScriptPath)
        {
            return Select(
                officeScriptPath,
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.Is64BitOperatingSystem);
        }

        internal static RegistryView? Select(
            string officeScriptPath,
            string programFilesPath,
            string programFilesX86Path,
            bool is64BitOperatingSystem)
        {
            if (string.IsNullOrEmpty(officeScriptPath))
            {
                return null;
            }

            if (is64BitOperatingSystem && IsStrictDescendant(programFilesX86Path, officeScriptPath))
            {
                return RegistryView.Registry32;
            }

            if (IsStrictDescendant(programFilesPath, officeScriptPath))
            {
                return is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32;
            }

            return null;
        }

        private static bool IsStrictDescendant(string rootValue, string pathValue)
        {
            if (string.IsNullOrEmpty(rootValue) || string.IsNullOrEmpty(pathValue))
            {
                return false;
            }

            try
            {
                string root = Path.GetFullPath(rootValue).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string path = Path.GetFullPath(pathValue);
                return path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (NotSupportedException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }
        }
    }
}
