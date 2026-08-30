using System;
using System.Collections.Generic;

namespace KmsClientManager
{
    public sealed class ActionResult
    {
        private ActionResult(ProductTarget target, bool succeeded, string code, string message)
        {
            Target = target;
            Succeeded = succeeded;
            Code = code ?? string.Empty;
            Message = message ?? string.Empty;
        }

        public ProductTarget Target { get; private set; }

        public bool Succeeded { get; private set; }

        public string Code { get; private set; }

        public string Message { get; private set; }

        public static ActionResult Success(ProductTarget target, string code, string message)
        {
            return new ActionResult(target, true, code, message);
        }

        public static ActionResult Failure(ProductTarget target, string code, string message)
        {
            return new ActionResult(target, false, code, message);
        }
    }

    public static class ActionExitCode
    {
        public const int InvalidCommandLine = 64;
        public const int ElevationRequired = 65;
        public const int UnexpectedFailure = 70;

        public static int FromResults(IEnumerable<ActionResult> results)
        {
            if (results == null)
            {
                return UnexpectedFailure;
            }

            int exitCode = 0;
            foreach (ActionResult result in results)
            {
                if (result == null || result.Succeeded)
                {
                    continue;
                }

                if ((result.Target & ProductTarget.Windows) == ProductTarget.Windows)
                {
                    exitCode |= (int)ProductTarget.Windows;
                }

                if ((result.Target & ProductTarget.Office) == ProductTarget.Office)
                {
                    exitCode |= (int)ProductTarget.Office;
                }
            }

            return exitCode;
        }
    }
}
