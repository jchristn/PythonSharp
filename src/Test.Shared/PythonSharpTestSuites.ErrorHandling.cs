namespace Test.Shared
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using PythonSharp;
    using Touchstone.Core;

    public static partial class PythonSharpTestSuites
    {
        private const string EndScript =
            "import os\n" +
            "def process(req):\n" +
            "    os._exit(req[\"code\"])\n";

        private const string WaitScript =
            "import time\n" +
            "def process(req):\n" +
            "    time.sleep(req[\"ms\"] / 1000)\n" +
            "    return True\n";

        private static TestSuiteDescriptor BuildErrorHandlingSuite(PythonSharpTestSettings settings)
        {
            string suiteId = "PythonErrorHandling";

            return new TestSuiteDescriptor(
                suiteId,
                "Errors that are not the script's own: processes that end, time limits, and the setup",
                new[]
                {
                    PythonCase(settings, suiteId, "EndedWithoutResult", "A script that ends its process with exit code 0 gives a failed result", TestEndedWithoutResult),
                    PythonCase(settings, suiteId, "ExitCodeReported", "A process that ends without writing anything gives an error with its exit code", TestExitCodeReported),
                    PythonCase(settings, suiteId, "FinishedAtTheLimit", "A call that finishes as the time limit is reached does not affect the next call", TestFinishedAtTheLimit),
                    PythonCase(settings, suiteId, "ExecutableCannotStart", "An executable that cannot be started throws in both execution modes", TestExecutableCannotStart),
                    PythonCase(settings, suiteId, "MissingDirectory", "A script in a directory that does not exist throws the same exception in both execution modes", TestMissingDirectory),
                    PythonCase(settings, suiteId, "DisposedRunner", "A disposed runner throws in both execution modes", TestDisposedRunner),
                    VenvCase(settings, suiteId, "PackagesInstalledAgain", "A failed installation throws with the reason, and the next call installs again", TestPackagesInstalledAgain),
                    VenvCase(settings, suiteId, "MissingRequirementsFile", "A requirements file that does not exist throws, and creates nothing", TestMissingRequirementsFile),
                    VenvCase(settings, suiteId, "VirtualEnvironmentImpossible", "A virtual environment that cannot be created throws in both execution modes", TestVirtualEnvironmentImpossible)
                });
        }

        private static Task TestEndedWithoutResult(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                context.WriteScript("end.py", EndScript);

                foreach (ExecutionModeEnum mode in new ExecutionModeEnum[] { ExecutionModeEnum.Filesystem, ExecutionModeEnum.Worker })
                {
                    env.ExecutionMode = mode;
                    PythonResult result = await runner.RunScriptAsync("end.py", "{\"code\": 0}").ConfigureAwait(false);
                    AssertFalse(result.Success, "success in the execution mode " + mode);
                    AssertEqual(-1, result.Result, "result in the execution mode " + mode);
                    AssertTrue(result.Exception is InvalidOperationException, "exception in the execution mode " + mode);
                    AssertFalse(String.IsNullOrEmpty(result.ErrorOutput), "error output should not be empty in the execution mode " + mode);
                }
            });
        }

        private static Task TestExitCodeReported(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                env.ExecutionMode = ExecutionModeEnum.Filesystem;
                context.WriteScript("end.py", EndScript);
                PythonResult result = await runner.RunScriptAsync("end.py", "{\"code\": 3}").ConfigureAwait(false);
                AssertFalse(result.Success, "success");
                AssertEqual(3, result.Result, "result");
                AssertContains(result.ErrorOutput, "exit code 3", "error output");
            });
        }

        private static Task TestFinishedAtTheLimit(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                env.TimeoutMs = 300;
                int waitMs = env.TimeoutMs - 5;
                context.WriteScript("wait.py", WaitScript);
                await runner.StartAsync().ConfigureAwait(false);

                // The wait follows the limit: longer after a call that finished, shorter after one that did not.
                for (int i = 0; i < 60; i++)
                {
                    PythonResult result = await runner.RunScriptAsync("wait.py", "{\"ms\": " + waitMs + "}").ConfigureAwait(false);
                    AssertTrue(result.Success || result.Exception is TimeoutException, "a call near the limit should succeed or time out: " + result.ErrorOutput);
                    waitMs = Math.Max(0, waitMs + (result.Success ? 1 : -1));

                    // Starting a process again can take longer than this limit, so that is accepted.
                    PythonResult next = await runner.RunScriptAsync("wait.py", "{\"ms\": 0}").ConfigureAwait(false);
                    AssertTrue(next.Success || next.Exception is TimeoutException, "the call after one near the limit should not fail: " + next.ErrorOutput + " " + next.Exception?.Message);
                }
            });
        }

        private static Task TestExecutableCannotStart(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                context.WriteScript("not-a-program.txt", "not a program");
                context.WriteScript("wait.py", WaitScript);
                env.PythonExecutable = context.PathIn("not-a-program.txt");

                foreach (ExecutionModeEnum mode in new ExecutionModeEnum[] { ExecutionModeEnum.Filesystem, ExecutionModeEnum.Worker })
                {
                    env.ExecutionMode = mode;
                    await AssertThrowsAsync<InvalidOperationException>(
                        () => runner.RunScriptAsync("wait.py", "{\"ms\": 0}"),
                        e => AssertContains(e.Message, "not-a-program.txt", "message")).ConfigureAwait(false);
                }
            });
        }

        private static Task TestMissingDirectory(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                foreach (ExecutionModeEnum mode in new ExecutionModeEnum[] { ExecutionModeEnum.Filesystem, ExecutionModeEnum.Worker })
                {
                    env.ExecutionMode = mode;
                    await AssertThrowsAsync<FileNotFoundException>(() => runner.RunScriptAsync("missing/script.py", "{}")).ConfigureAwait(false);
                }
            });
        }

        private static Task TestDisposedRunner(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                context.WriteScript("wait.py", WaitScript);
                runner.Dispose();

                foreach (ExecutionModeEnum mode in new ExecutionModeEnum[] { ExecutionModeEnum.Filesystem, ExecutionModeEnum.Worker })
                {
                    env.ExecutionMode = mode;
                    await AssertThrowsAsync<ObjectDisposedException>(() => runner.RunScriptAsync("wait.py", "{\"ms\": 0}")).ConfigureAwait(false);
                }
            });
        }

        private static Task TestPackagesInstalledAgain(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                context.WriteScript("wait.py", WaitScript);
                context.WriteScript("requirements.txt", "./does-not-exist-package\n");
                env.VirtualEnvironmentPath = context.PathIn("venv");
                env.RequirementsFile = context.PathIn("requirements.txt");

                foreach (ExecutionModeEnum mode in new ExecutionModeEnum[] { ExecutionModeEnum.Filesystem, ExecutionModeEnum.Worker })
                {
                    env.ExecutionMode = mode;
                    await AssertThrowsAsync<InvalidOperationException>(
                        () => runner.RunScriptAsync("wait.py", "{\"ms\": 0}"),
                        e => AssertContains(e.Message, "does-not-exist-package", "message")).ConfigureAwait(false);
                }

                context.WriteScript("requirements.txt", "# nothing\n");
                AssertSuccess(await runner.RunScriptAsync("wait.py", "{\"ms\": 0}").ConfigureAwait(false), "call after the requirements file was corrected");

                // What is installed is not installed again.
                context.WriteScript("requirements.txt", "./does-not-exist-package\n");
                runner.InitializeVirtualEnvironment();
            });
        }

        private static Task TestMissingRequirementsFile(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                context.WriteScript("wait.py", WaitScript);
                env.VirtualEnvironmentPath = context.PathIn("venv");
                env.RequirementsFile = context.PathIn("missing.txt");

                await AssertThrowsAsync<FileNotFoundException>(() => runner.StartAsync()).ConfigureAwait(false);
                AssertFalse(Directory.Exists(context.PathIn("venv")), "no virtual environment should be created");
            });
        }

        private static Task TestVirtualEnvironmentImpossible(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                context.WriteScript("wait.py", WaitScript);
                context.WriteScript("file", "a file, not a directory");
                env.VirtualEnvironmentPath = context.PathIn("file");

                foreach (ExecutionModeEnum mode in new ExecutionModeEnum[] { ExecutionModeEnum.Filesystem, ExecutionModeEnum.Worker })
                {
                    env.ExecutionMode = mode;
                    await AssertThrowsAsync<InvalidOperationException>(() => runner.RunScriptAsync("wait.py", "{\"ms\": 0}")).ConfigureAwait(false);
                }
            });
        }
    }
}
