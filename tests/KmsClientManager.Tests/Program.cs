using System;

namespace KmsClientManager.Tests
{
    internal static class Program
    {
        private static int Main()
        {
            TestSuite suite = new TestSuite();
            CoreTests.Register(suite);
            ActionTests.Register(suite);
            RepositoryTests.Register(suite);
            return suite.Execute();
        }
    }
}
