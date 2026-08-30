using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace KmsClientManager
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (ElevatedCommandLine.IsElevatedInvocation(args))
            {
                return RunElevated(args);
            }

            if (args != null && args.Length != 0)
            {
                MessageBox.Show(
                    "This application does not accept public command-line operations.",
                    "Invalid command line",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return ActionExitCode.InvalidCommandLine;
            }

            Application.Run(new MainForm());
            return 0;
        }

        private static int RunElevated(string[] args)
        {
            ElevatedRequest request;
            string parseError;
            if (!ElevatedCommandLine.TryParse(args, out request, out parseError))
            {
                MessageBox.Show(
                    parseError,
                    "Invalid elevated request",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return ActionExitCode.InvalidCommandLine;
            }

            if (!AdministratorContext.IsAdministrator())
            {
                MessageBox.Show(
                    "Administrator approval is required for licensing changes.",
                    "Administrator approval required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return ActionExitCode.ElevationRequired;
            }

            try
            {
                IReadOnlyList<ActionResult> results = new PrivilegedActionRunner().Run(request);
                int exitCode = ActionExitCode.FromResults(results);
                ShowActionResults(results, exitCode);
                return exitCode;
            }
            catch (Exception exception) when (ExceptionPolicy.IsExpected(exception))
            {
                MessageBox.Show(
                    "UNEXPECTED_ACTION_FAILURE: The licensing operation stopped safely without exposing system details.",
                    "KMS Client Manager",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return ActionExitCode.UnexpectedFailure;
            }
        }

        private static void ShowActionResults(IReadOnlyList<ActionResult> results, int exitCode)
        {
            StringBuilder message = new StringBuilder();
            if (results == null || results.Count == 0)
            {
                message.AppendLine("No target operation was performed.");
            }
            else
            {
                foreach (ActionResult result in results)
                {
                    string target = result.Target == ProductTarget.Windows
                        ? "Windows"
                        : result.Target == ProductTarget.Office ? "Office" : "Selected targets";
                    message.Append(target);
                    message.Append(": ");
                    message.AppendLine(result.Succeeded ? "Succeeded" : "Failed");
                    message.Append("  ");
                    message.Append(result.Code);
                    message.Append(": ");
                    message.AppendLine(result.Message);
                }
            }

            message.AppendLine();
            message.Append("Exit code: ");
            message.Append(exitCode.ToString(CultureInfo.InvariantCulture));

            MessageBox.Show(
                message.ToString(),
                "KMS Client Manager operation result",
                MessageBoxButtons.OK,
                exitCode == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
    }
}
