namespace Test.Shared
{
    using System;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using PythonSharp;
    using Touchstone.Core;

    public static partial class PythonSharpTestSuites
    {
        private static TestSuiteDescriptor BuildVirtualEnvironmentSuite(PythonSharpTestSettings settings)
        {
            string suiteId = "PythonVirtualEnvironment";

            return new TestSuiteDescriptor(
                suiteId,
                "Virtual environment creation, idempotency, and execution",
                new[]
                {
                    VenvCase(settings, suiteId, "CreatesVirtualEnvironment", "InitializeVirtualEnvironment creates a usable virtual environment", TestVenvCreation),
                    VenvCase(settings, suiteId, "CreationIsIdempotent", "InitializeVirtualEnvironment is idempotent when the environment already exists", TestVenvIdempotent),
                    VenvExecutionCase(settings, suiteId, "ExecutesScriptWithinVirtualEnvironment", "RunScript executes a script with a configured virtual environment", TestVenvExecuteScript),
                    VenvCase(settings, suiteId, "UsesVirtualEnvironmentInterpreter", "RunScript runs the virtual environment's own interpreter", TestVenvInterpreter),
                    VenvCase(settings, suiteId, "FailureReportedWithinVirtualEnvironment", "A raised exception inside a virtual environment yields a failed result", TestVenvFailure),
                    RequirementsCase(settings, suiteId, "InstallsRequirements", "InitializeVirtualEnvironment installs a requirements file", TestRequirementsInstall)
                });
        }

        private static TestCaseDescriptor VenvCase(
            PythonSharpTestSettings settings,
            string suiteId,
            string caseId,
            string displayName,
            Func<CancellationToken, Task> executeAsync)
        {
            if (!settings.HasPython) return SkipCase(suiteId, caseId, displayName, NoPythonReason);
            if (settings.SkipVenvTests) return SkipCase(suiteId, caseId, displayName, VenvTestsDisabledReason);
            return new TestCaseDescriptor(suiteId, caseId, displayName, executeAsync);
        }

        private static TestCaseDescriptor VenvExecutionCase(
            PythonSharpTestSettings settings,
            string suiteId,
            string caseId,
            string displayName,
            Func<CancellationToken, Task> executeAsync)
        {
            if (!settings.HasPython) return SkipCase(suiteId, caseId, displayName, NoPythonReason);
            if (settings.SkipVenvTests) return SkipCase(suiteId, caseId, displayName, VenvTestsDisabledReason);
            if (!settings.RunVenvExecutionTests) return SkipCase(suiteId, caseId, displayName, VenvExecutionDisabledReason);
            return new TestCaseDescriptor(suiteId, caseId, displayName, executeAsync);
        }

        private static TestCaseDescriptor RequirementsCase(
            PythonSharpTestSettings settings,
            string suiteId,
            string caseId,
            string displayName,
            Func<CancellationToken, Task> executeAsync)
        {
            if (!settings.HasPython) return SkipCase(suiteId, caseId, displayName, NoPythonReason);
            if (!settings.HasPip) return SkipCase(suiteId, caseId, displayName, NoPipReason);
            if (!settings.RunRequirementsTests) return SkipCase(suiteId, caseId, displayName, RequirementsDisabledReason);
            return new TestCaseDescriptor(suiteId, caseId, displayName, executeAsync);
        }

        private static string VenvPythonPath(string venvPath)
        {
            return RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? Path.Combine(venvPath, "Scripts", "python.exe")
                : Path.Combine(venvPath, "bin", "python");
        }

        private static Task TestVenvCreation(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string venvPath = context.PathIn("venv");
                PythonEnvironment env = context.BuildEnvironment(virtualEnvironmentPath: venvPath);
                PythonRunner runner = context.BuildRunner(env);

                runner.InitializeVirtualEnvironment();

                AssertTrue(Directory.Exists(env.VirtualEnvironmentPath), "virtual environment directory should exist after initialization");
                AssertTrue(File.Exists(VenvPythonPath(env.VirtualEnvironmentPath)), "virtual environment interpreter should exist after initialization");
                return Task.CompletedTask;
            });
        }

        private static Task TestVenvIdempotent(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string venvPath = context.PathIn("venv");
                PythonEnvironment env = context.BuildEnvironment(virtualEnvironmentPath: venvPath);
                PythonRunner runner = context.BuildRunner(env);

                runner.InitializeVirtualEnvironment();
                // A second call must not throw and must leave the environment intact.
                runner.InitializeVirtualEnvironment();

                AssertTrue(Directory.Exists(env.VirtualEnvironmentPath), "virtual environment directory should still exist after a second initialization");
                return Task.CompletedTask;
            });
        }

        private static Task TestVenvExecuteScript(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string venvPath = context.PathIn("venv");
                string script = context.WriteScript("echo.py", EchoScript);
                PythonEnvironment env = context.BuildEnvironment(virtualEnvironmentPath: venvPath);
                PythonRunner runner = context.BuildRunner(env);

                PythonResult result = runner.RunScript(script, "{\"venv\": true}");

                AssertSuccess(result, "venv execution");
                return Task.CompletedTask;
            });
        }

        private static Task TestVenvInterpreter(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("prefix.py", "import sys\ndef process(req):\n    return {\"isolated\": sys.prefix != sys.base_prefix}\n");
                PythonEnvironment env = context.BuildEnvironment(virtualEnvironmentPath: context.PathIn("my venv"));

                PythonResult result = context.BuildRunner(env).RunScript(script, "{}");

                AssertSuccess(result, "venv interpreter");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                AssertTrue(doc.RootElement.GetProperty("isolated").GetBoolean(), "the script should run inside the virtual environment");
                return Task.CompletedTask;
            });
        }

        private static Task TestVenvFailure(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("raise.py", RaiseScript);
                PythonEnvironment env = context.BuildEnvironment(virtualEnvironmentPath: context.PathIn("venv"));

                PythonResult result = context.BuildRunner(env).RunScript(script, "{}");

                AssertFalse(result.Success, "a raised exception inside a virtual environment should produce a failed result");
                AssertFalse(result.Result == 0, "a raised exception inside a virtual environment should produce a non-zero result");
                return Task.CompletedTask;
            });
        }

        private static Task TestRequirementsInstall(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string venvPath = context.PathIn("venv");
                context.WriteScript("requirements.txt", "six\n");
                string requirements = context.PathIn("requirements.txt");

                PythonEnvironment env = context.BuildEnvironment(
                    virtualEnvironmentPath: venvPath,
                    requirementsFile: requirements,
                    setPipCommand: true);

                PythonRunner runner = context.BuildRunner(env);
                string script = context.WriteScript("usesix.py", "import six\ndef process(req):\n    return {\"version\": six.__version__}\n");

                PythonResult result = runner.RunScript(script, "{}");

                AssertSuccess(result, "script that imports an installed requirement");
                return Task.CompletedTask;
            });
        }
    }
}
