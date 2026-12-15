namespace Test.Xunit
{
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Test.Shared;
    using Touchstone.Core;
    using Touchstone.Xunit2Adapter;
    using Xunit;

    /// <summary>
    /// xUnit host for all shared PythonSharp Touchstone suites.
    /// </summary>
    public sealed class PythonSharpFactTests : TouchstoneXunit2FactBase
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
        /// Execute every shared PythonSharp descriptor through the Touchstone xUnit adapter.
        /// </summary>
        /// <returns>Task.</returns>
        [Fact]
        public async Task RunAll()
        {
            await RunAllAsync();
        }
    }
}
