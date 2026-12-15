namespace Test.Nunit
{
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using NUnit.Framework;
    using Test.Shared;
    using Touchstone.Core;
    using Touchstone.NunitAdapter;

    /// <summary>
    /// NUnit host for all shared PythonSharp Touchstone suites.
    /// </summary>
    [TestFixture]
    public sealed class PythonSharpNunitFactTests : TouchstoneNunitFactBase
    {
        /// <summary>
        /// Shared PythonSharp test suites.
        /// </summary>
        protected override IReadOnlyList<TestSuiteDescriptor> Suites
        {
            get
            {
                return PythonSharpTestSuites.All;
            }
        }

        /// <summary>
        /// Execute every shared PythonSharp descriptor through the Touchstone NUnit adapter.
        /// </summary>
        /// <returns>Task.</returns>
        [Test]
        public async Task RunAll()
        {
            await RunAllAsync().ConfigureAwait(false);
        }
    }
}
