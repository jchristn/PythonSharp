namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Touchstone.Core;

    /// <summary>
    /// Shared Touchstone test suites for PythonSharp.  These descriptors are the single source of truth
    /// exercised by the console runner (Test.Automated), the xUnit adapter (Test.Xunit), and the NUnit
    /// adapter (Test.Nunit).
    /// </summary>
    public static partial class PythonSharpTestSuites
    {
        internal const string NoPythonReason =
            "No Python interpreter was located. Set PYTHONSHARP_TEST_PYTHON or ensure python is on PATH to run this test.";

        internal const string NoPipReason =
            "No pip executable was located. Set PYTHONSHARP_TEST_PIP or ensure pip is on PATH to run this test.";

        internal const string VenvTestsDisabledReason =
            "Virtual environment tests were disabled through configuration.";

        internal const string VenvExecutionDisabledReason =
            "Virtual environment execution tests are disabled by default. Enable PYTHONSHARP_TEST_RUN_VENV_EXECUTION to run this test.";

        internal const string RequirementsDisabledReason =
            "Requirements-installation tests are disabled by default. Enable PYTHONSHARP_TEST_RUN_REQUIREMENTS to run this test.";

        /// <summary>
        /// All PythonSharp test suites created from the current active settings.
        /// </summary>
        public static IReadOnlyList<TestSuiteDescriptor> All
        {
            get
            {
                PythonSharpTestSettings settings = PythonSharpTestSettings.Current;

                return new List<TestSuiteDescriptor>
                {
                    BuildEnvironmentSuite(),
                    BuildResultSuite(),
                    BuildLoggingSuite(),
                    BuildRunnerGuardSuite(),
                    BuildExecutionSuite(settings),
                    BuildWorkerSuite(settings),
                    BuildErrorHandlingSuite(settings),
                    BuildVirtualEnvironmentSuite(settings)
                };
            }
        }

        private static TestCaseDescriptor Case(
            string suiteId,
            string caseId,
            string displayName,
            Func<CancellationToken, Task> executeAsync)
        {
            return new TestCaseDescriptor(suiteId, caseId, displayName, executeAsync);
        }

        private static TestCaseDescriptor SyncCase(
            string suiteId,
            string caseId,
            string displayName,
            Action execute)
        {
            return new TestCaseDescriptor(
                suiteId,
                caseId,
                displayName,
                _ =>
                {
                    execute();
                    return Task.CompletedTask;
                });
        }

        private static TestCaseDescriptor SkipCase(
            string suiteId,
            string caseId,
            string displayName,
            string skipReason)
        {
            return new TestCaseDescriptor(
                suiteId,
                caseId,
                displayName,
                _ => Task.CompletedTask,
                skipReason: skipReason);
        }
    }
}
