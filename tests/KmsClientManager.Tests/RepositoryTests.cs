using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace KmsClientManager.Tests
{
    internal static class RepositoryTests
    {
        internal static void Register(TestSuite suite)
        {
            suite.Add("WMI queries use explicit projections", UsesExplicitWmiQueries);
            suite.Add("Windows service action query projects its instance key", ProjectsWindowsServiceInstanceKey);
            suite.Add("WMI product queries include installed unlicensed clients without key fields", IncludesInstalledUnlicensedProducts);
            suite.Add("Source never queries or stores product-key fields", ExcludesProductKeyFields);
            suite.Add("Office action source contains only approved OSPP switches", RestrictsOsppSwitches);
            suite.Add("Trusted tool source rejects reparse points", ChecksReparsePoints);
            suite.Add("Application and GitHub surface text is English", ChecksEnglishSurfaceText);
            suite.Add("Bilingual documentation links remain navigable", ChecksBilingualDocumentationLinks);
            suite.Add("README application image remains available and bounded", ChecksReadmeApplicationImage);
            suite.Add("GitHub Actions references are immutable", ChecksPinnedActions);
            suite.Add("CI and release workflows preserve publication boundaries", ChecksWorkflowPolicy);
            suite.Add("Projects use one exact build-only NuGet dependency", ChecksDependencyPolicy);
            suite.Add("Build cleanup is limited to known non-reparse output trees", ChecksBuildCleanupPolicy);
        }

        private static void UsesExplicitWmiQueries()
        {
            string inventorySource = ReadProjectFile("src", "KmsClientManager", "Core", "LicenseInventoryReader.cs");
            string actionSource = ReadProjectFile("src", "KmsClientManager", "Actions", "WindowsLicensingActions.cs");
            AssertEx.DoesNotContain("SELECT *", inventorySource);
            AssertEx.DoesNotContain("SELECT *", actionSource);
            AssertEx.Contains("SELECT Caption, Version, BuildNumber", inventorySource);
            AssertEx.Contains("SELECT ID, ApplicationID, Name, Description", inventorySource);
        }

        private static void ProjectsWindowsServiceInstanceKey()
        {
            string source = ReadProjectFile("src", "KmsClientManager", "Actions", "WindowsLicensingActions.cs");
            AssertEx.Contains(
                "SELECT Version, KeyManagementServiceMachine, KeyManagementServicePort",
                source);
            AssertEx.Contains("FROM SoftwareLicensingService", source);
        }

        private static void IncludesInstalledUnlicensedProducts()
        {
            string source = ReadProjectFile("src", "KmsClientManager", "Core", "LicenseInventoryReader.cs");
            AssertEx.Contains("LicenseStatusReason <> 3221549076", source);
            AssertEx.DoesNotContain("LicenseStatus > 0", source);
        }

        private static void ExcludesProductKeyFields()
        {
            string source = ReadAllFiles(Path.Combine(ProjectRoot(), "src"), "*.cs");
            AssertEx.DoesNotContain("PartialProductKey", source);
            AssertEx.DoesNotContain("ProductKeyID", source);
            AssertEx.DoesNotContain("ProductKeyId", source);
        }

        private static void RestrictsOsppSwitches()
        {
            string source = ReadProjectFile("src", "KmsClientManager", "Actions", "OfficeLicensingActions.cs");
            AssertEx.Contains("/sethst:", source);
            AssertEx.Contains("/setprt:", source);
            AssertEx.Contains("/remhst", source);
            AssertEx.Contains("/act", source);
            foreach (string forbidden in new[] { "/ipk", "/inpkey", "/upk", "/rearm", "/inslic", "/unpkey" })
            {
                AssertEx.DoesNotContain(forbidden, source);
            }
        }

        private static void ChecksReparsePoints()
        {
            string corePolicy = ReadProjectFile("src", "KmsClientManager", "Core", "TrustedPathResolver.cs");
            string actionPolicy = ReadProjectFile("src", "KmsClientManager", "Actions", "OfficeLicensingActions.cs");
            AssertEx.Contains("FileAttributes.ReparsePoint", corePolicy);
            AssertEx.Contains("TrustedPathResolver.IsTrustedExistingFile", actionPolicy);
            AssertEx.Contains(@"Microsoft Office\root\Office16\OSPP.VBS", actionPolicy);
            AssertEx.Contains(@"Microsoft Office\Office16\OSPP.VBS", actionPolicy);
        }

        private static void ChecksEnglishSurfaceText()
        {
            Regex cjk = new Regex("[\\u3000-\\u30ff\\u3400-\\u9fff\\uac00-\\ud7af]", RegexOptions.CultureInvariant);
            List<string> files = new List<string>();
            foreach (string folder in new[] { "src", "tests", ".github" })
            {
                string path = Path.Combine(ProjectRoot(), folder);
                if (Directory.Exists(path))
                {
                    files.AddRange(Directory.GetFiles(path, "*", SearchOption.AllDirectories)
                        .Where(IsTextSurfaceFile));
                }
            }

            foreach (string name in new[] { "README.en.md", "MAINTENANCE.en.md", "SECURITY.md", "CONTRIBUTING.md" })
            {
                string path = Path.Combine(ProjectRoot(), name);
                if (File.Exists(path)) files.Add(path);
            }

            foreach (string file in files)
            {
                AssertEx.False(cjk.IsMatch(File.ReadAllText(file)), "Unexpected CJK text in " + file);
            }
        }

        private static void ChecksBilingualDocumentationLinks()
        {
            string readme = ReadProjectFile("README.md");
            string englishReadme = ReadProjectFile("README.en.md");
            string maintenance = ReadProjectFile("MAINTENANCE.md");
            string englishMaintenance = ReadProjectFile("MAINTENANCE.en.md");

            AssertMarkdownLink(readme, "MAINTENANCE.md", "README.md must link to the Traditional Chinese maintenance manual.");
            AssertMarkdownLink(englishReadme, "MAINTENANCE.en.md", "README.en.md must link to the English maintenance manual.");
            AssertMarkdownLink(maintenance, "MAINTENANCE.en.md", "MAINTENANCE.md must link to the English maintenance manual.");
            AssertMarkdownLink(englishMaintenance, "MAINTENANCE.md", "MAINTENANCE.en.md must link to the Traditional Chinese maintenance manual.");
        }

        private static void ChecksReadmeApplicationImage()
        {
            const string imageTarget = "docs/images/kms-client-manager-safe-v2.jpg";
            const long maximumImageBytes = 300L * 1024L;

            AssertMarkdownImage(
                ReadProjectFile("README.md"),
                imageTarget,
                "README.md must show the application image.");
            AssertMarkdownImage(
                ReadProjectFile("README.en.md"),
                imageTarget,
                "README.en.md must show the application image.");

            string imagePath = Path.Combine(ProjectRoot(), "docs", "images", "kms-client-manager-safe-v2.jpg");
            AssertEx.True(File.Exists(imagePath), "The README application image was not found: " + imagePath);

            FileInfo image = new FileInfo(imagePath);
            AssertEx.True(image.Length > 0, "The README application image must not be empty.");
            AssertEx.True(
                image.Length <= maximumImageBytes,
                "The README application image must not exceed 300 KiB.");

            byte[] signature = new byte[3];
            using (FileStream stream = File.OpenRead(imagePath))
            {
                AssertEx.Equal(
                    signature.Length,
                    stream.Read(signature, 0, signature.Length),
                    "The README application image is too short to be a JPEG.");
            }

            AssertEx.True(
                signature[0] == 0xff && signature[1] == 0xd8 && signature[2] == 0xff,
                "The README application image does not have a JPEG signature.");
        }

        private static void ChecksPinnedActions()
        {
            string workflowRoot = Path.Combine(ProjectRoot(), ".github", "workflows");
            AssertEx.True(Directory.Exists(workflowRoot), "Workflow files were not found.");
            Regex actionLine = new Regex(@"^\s*-?\s*uses:\s*[^@\s]+@([^\s#]+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
            Regex fullSha = new Regex("^[0-9a-f]{40}$", RegexOptions.CultureInvariant);
            int count = 0;
            foreach (string workflow in Directory.GetFiles(workflowRoot, "*.yml"))
            {
                string text = File.ReadAllText(workflow);
                foreach (Match match in actionLine.Matches(text))
                {
                    count++;
                    AssertEx.True(fullSha.IsMatch(match.Groups[1].Value), "Action is not pinned in " + workflow);
                }
            }

            AssertEx.True(count > 0, "No GitHub Action references were found.");
        }

        private static void ChecksWorkflowPolicy()
        {
            string ci = ReadProjectFile(".github", "workflows", "ci.yml");
            AssertEx.Contains("runs-on: windows-2022", ci);
            AssertEx.Contains("run: ./build.ps1", ci);
            AssertEx.Contains("branches:\n      - main", ci);
            AssertEx.DoesNotContain("upload-artifact", ci);

            string release = ReadProjectFile(".github", "workflows", "release.yml");
            AssertEx.Contains("contents: read", release);
            AssertEx.Contains("contents: write", release);
            AssertEx.Contains("^v(0|[1-9][0-9]*)", release);
            AssertEx.Contains("./build.ps1 -Version $env:RELEASE_VERSION -KeepBuildOutput", release);
            AssertEx.Contains("Get-FileHash", release);
            AssertEx.Contains("SHA256SUMS.txt", release);
            AssertEx.Contains("gh release create", release);
        }

        private static void ChecksDependencyPolicy()
        {
            foreach (string project in new[]
            {
                Path.Combine(ProjectRoot(), "src", "KmsClientManager", "KmsClientManager.csproj"),
                Path.Combine(ProjectRoot(), "tests", "KmsClientManager.Tests", "KmsClientManager.Tests.csproj")
            })
            {
                string text = File.ReadAllText(project);
                AssertEx.Equal(1, Regex.Matches(text, "<PackageReference\\s", RegexOptions.CultureInvariant).Count);
                AssertEx.Contains("Microsoft.NETFramework.ReferenceAssemblies.net462", text);
                AssertEx.Contains("Version=\"[1.0.3]\"", text);
                AssertEx.Contains("PrivateAssets=\"all\"", text);
            }
        }

        private static void ChecksBuildCleanupPolicy()
        {
            string script = ReadProjectFile("build.ps1");
            AssertEx.Contains("Assert-SafeDeletionTree", script);
            AssertEx.Contains("FileAttributes]::ReparsePoint", script);
            AssertEx.Contains(@"src\KmsClientManager\bin", script);
            AssertEx.Contains(@"src\KmsClientManager\obj", script);
            AssertEx.Contains(@"tests\KmsClientManager.Tests\bin", script);
            AssertEx.Contains(@"tests\KmsClientManager.Tests\obj", script);
            AssertEx.DoesNotContain("Where-Object { $_.Name -eq 'bin'", script);
        }

        private static bool IsTextSurfaceFile(string path)
        {
            string extension = Path.GetExtension(path);
            return extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".md", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".yml", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".yaml", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".xml", StringComparison.OrdinalIgnoreCase);
        }

        private static void AssertMarkdownLink(string text, string target, string message)
        {
            string pattern = @"\[[^\]\r\n]+\]\(\s*(?:\./)?" + Regex.Escape(target) + @"(?:#[^\)\s]+)?\s*\)";
            AssertEx.True(Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), message);
        }

        private static void AssertMarkdownImage(string text, string target, string message)
        {
            string pattern = @"!\[[^\]\r\n]*\]\(\s*(?:\./)?" + Regex.Escape(target) + @"\s*\)";
            AssertEx.True(Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant), message);
        }

        private static string ReadAllFiles(string root, string pattern)
        {
            return string.Join("\n", Directory.GetFiles(root, pattern, SearchOption.AllDirectories).Select(File.ReadAllText));
        }

        private static string ReadProjectFile(params string[] parts)
        {
            string path = ProjectRoot();
            foreach (string part in parts)
            {
                path = Path.Combine(path, part);
            }

            return File.ReadAllText(path);
        }

        private static string ProjectRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(current.FullName, "KmsClientManager.sln")))
                {
                    return current.FullName;
                }

                current = current.Parent;
            }

            throw new InvalidOperationException("The project root could not be located.");
        }
    }
}
