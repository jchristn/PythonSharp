namespace Test.Shared
{
    using System;
    using System.IO;
    using System.Threading.Tasks;
    using PythonSharp;
    using Touchstone.Core;

    public static partial class PythonSharpTestSuites
    {
        private static TestSuiteDescriptor BuildRunnerGuardSuite()
        {
            string suiteId = "PythonRunnerGuards";

            return new TestSuiteDescriptor(
                suiteId,
                "PythonRunner construction, property guards, and RunScript argument validation",
                new[]
                {
                    SyncCase(suiteId, "ConstructorNullThrows", "PythonRunner rejects a null environment", TestRunnerConstructorNull),
                    SyncCase(suiteId, "ConstructorDefaults", "PythonRunner exposes the supplied environment and a default logger", TestRunnerConstructorDefaults),
                    SyncCase(suiteId, "LoggingGuard", "PythonRunner.Logging rejects null and round-trips valid values", TestRunnerLoggingGuard),
                    SyncCase(suiteId, "EnvironmentGuard", "PythonRunner.PythonEnvironment rejects null and round-trips valid values", TestRunnerEnvironmentGuard),
                    SyncCase(suiteId, "RunScriptNullScriptFileThrows", "RunScript rejects a null or empty script file", TestRunScriptNullScriptFile),
                    SyncCase(suiteId, "RunScriptNullContentTypeThrows", "RunScript rejects a null or empty content type", TestRunScriptNullContentType),
                    SyncCase(suiteId, "InitializeVirtualEnvironmentNoPathIsNoop", "InitializeVirtualEnvironment is a no-op without a configured path", TestInitializeVirtualEnvironmentNoop),
                    Case(suiteId, "RunScriptMissingFileThrows", "RunScript throws when the script file does not exist", ct => TestRunScriptMissingFile()),
                    Case(suiteId, "RunScriptEmptyFileThrows", "RunScript throws when the script file is empty", ct => TestRunScriptEmptyFile())
                });
        }

        private static void TestRunnerConstructorNull()
        {
            AssertThrows<ArgumentNullException>(() => new PythonRunner(null!));
        }

        private static void TestRunnerConstructorDefaults()
        {
            PythonEnvironment env = new PythonEnvironment();
            PythonRunner runner = new PythonRunner(env);

            AssertTrue(Object.ReferenceEquals(env, runner.PythonEnvironment), "runner should retain the supplied environment");
            AssertNotNull(runner.Logging, "runner.Logging should be non-null by default");
        }

        private static void TestRunnerLoggingGuard()
        {
            PythonRunner runner = new PythonRunner(new PythonEnvironment());

            AssertThrows<ArgumentNullException>(() => runner.Logging = null!);

            LoggingSettings logging = new LoggingSettings();
            runner.Logging = logging;
            AssertTrue(Object.ReferenceEquals(logging, runner.Logging), "Logging round-trip");
        }

        private static void TestRunnerEnvironmentGuard()
        {
            PythonRunner runner = new PythonRunner(new PythonEnvironment());

            AssertThrows<ArgumentNullException>(() => runner.PythonEnvironment = null!);

            PythonEnvironment env = new PythonEnvironment();
            runner.PythonEnvironment = env;
            AssertTrue(Object.ReferenceEquals(env, runner.PythonEnvironment), "PythonEnvironment round-trip");
        }

        private static void TestRunScriptNullScriptFile()
        {
            PythonRunner runner = new PythonRunner(new PythonEnvironment());

            AssertThrows<ArgumentNullException>(() => runner.RunScript(null!, "{}"));
            AssertThrows<ArgumentNullException>(() => runner.RunScript(String.Empty, "{}"));
        }

        private static void TestRunScriptNullContentType()
        {
            PythonRunner runner = new PythonRunner(new PythonEnvironment());

            AssertThrows<ArgumentNullException>(() => runner.RunScript("script.py", "{}", null!));
            AssertThrows<ArgumentNullException>(() => runner.RunScript("script.py", "{}", String.Empty));
        }

        private static void TestInitializeVirtualEnvironmentNoop()
        {
            PythonEnvironment env = new PythonEnvironment();
            env.VirtualEnvironmentPath = null;

            PythonRunner runner = new PythonRunner(env);
            runner.Logging.ConsoleLogging = false;

            // Should return without throwing and without attempting to create anything.
            runner.InitializeVirtualEnvironment();
        }

        private static Task TestRunScriptMissingFile()
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                PythonEnvironment env = context.BuildEnvironment(setPythonExecutable: false);
                PythonRunner runner = context.BuildRunner(env);

                AssertThrows<FileNotFoundException>(() => runner.RunScript("does-not-exist.py", "{}"));
                return Task.CompletedTask;
            });
        }

        private static Task TestRunScriptEmptyFile()
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("empty.py", String.Empty);
                PythonEnvironment env = context.BuildEnvironment(setPythonExecutable: false);
                PythonRunner runner = context.BuildRunner(env);

                AssertThrows<InvalidOperationException>(() => runner.RunScript(script, "{}"));
                return Task.CompletedTask;
            });
        }
    }
}
