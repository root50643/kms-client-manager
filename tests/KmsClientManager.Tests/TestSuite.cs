using System;
using System.Collections.Generic;
using System.Globalization;

namespace KmsClientManager.Tests
{
    internal sealed class TestSuite
    {
        private readonly IList<TestCase> tests = new List<TestCase>();

        internal void Add(string name, Action body)
        {
            tests.Add(new TestCase(name, body));
        }

        internal int Execute()
        {
            int failures = 0;
            Console.WriteLine("Running {0} tests...", tests.Count.ToString(CultureInfo.InvariantCulture));
            foreach (TestCase test in tests)
            {
                try
                {
                    test.Body();
                    Console.WriteLine("PASS  " + test.Name);
                }
                catch (Exception exception)
                {
                    failures++;
                    Console.WriteLine("FAIL  " + test.Name);
                    Console.WriteLine("      " + exception.Message);
                }
            }

            Console.WriteLine();
            Console.WriteLine(
                "Result: {0} passed, {1} failed.",
                (tests.Count - failures).ToString(CultureInfo.InvariantCulture),
                failures.ToString(CultureInfo.InvariantCulture));
            return failures == 0 ? 0 : 1;
        }

        private sealed class TestCase
        {
            internal TestCase(string name, Action body)
            {
                Name = name;
                Body = body;
            }

            internal string Name { get; private set; }

            internal Action Body { get; private set; }
        }
    }

    internal static class AssertEx
    {
        internal static void True(bool condition, string message = null)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message ?? "Expected the condition to be true.");
            }
        }

        internal static void False(bool condition, string message = null)
        {
            True(!condition, message ?? "Expected the condition to be false.");
        }

        internal static void Equal<T>(T expected, T actual, string message = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    message ?? string.Format(
                        CultureInfo.InvariantCulture,
                        "Expected <{0}> but found <{1}>.",
                        expected,
                        actual));
            }
        }

        internal static void Contains(string expected, string actual)
        {
            if (actual == null || actual.IndexOf(expected, StringComparison.Ordinal) < 0)
            {
                throw new InvalidOperationException("Expected text was not found: " + expected);
            }
        }

        internal static void DoesNotContain(string unexpected, string actual)
        {
            if (actual != null && actual.IndexOf(unexpected, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                throw new InvalidOperationException("Unexpected text was found: " + unexpected);
            }
        }
    }
}
