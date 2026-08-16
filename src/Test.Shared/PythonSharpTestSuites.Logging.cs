namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using PythonSharp;
    using Touchstone.Core;

    public static partial class PythonSharpTestSuites
    {
        private static TestSuiteDescriptor BuildLoggingSuite()
        {
            string suiteId = "LoggingSettings";

            return new TestSuiteDescriptor(
                suiteId,
                "LoggingSettings defaults, mutability, and logger dispatch",
                new[]
                {
                    SyncCase(suiteId, "Defaults", "LoggingSettings exposes the expected defaults", TestLoggingDefaults),
                    SyncCase(suiteId, "PropertyRoundTrip", "LoggingSettings properties round-trip assigned values", TestLoggingRoundTrip),
                    SyncCase(suiteId, "LoggerInvokedWithFormatting", "Runner logging dispatches formatted messages to the Logger delegate", TestLoggerInvoked),
                    SyncCase(suiteId, "CustomLogHeaderApplied", "A custom LogHeader is applied to emitted messages", TestCustomLogHeader),
                    SyncCase(suiteId, "EmptyLogHeaderOmitsPrefix", "An empty LogHeader emits messages without a header prefix", TestEmptyLogHeader)
                });
        }

        private static void TestLoggingDefaults()
        {
            LoggingSettings logging = new LoggingSettings();

            AssertNull(logging.Logger, "default Logger");
            AssertEqual("[PythonSharp]", logging.LogHeader, "default LogHeader");
            AssertTrue(logging.ConsoleLogging, "default ConsoleLogging should be true");
            AssertTrue(logging.LogShellCommands, "default LogShellCommands should be true");
            AssertTrue(logging.LogConsoleOutput, "default LogConsoleOutput should be true");
            AssertTrue(logging.LogErrorOutput, "default LogErrorOutput should be true");
        }

        private static void TestLoggingRoundTrip()
        {
            LoggingSettings logging = new LoggingSettings();

            Action<Severity, string> logger = (sev, msg) => { };
            logging.Logger = logger;
            logging.LogHeader = "[Custom]";
            logging.ConsoleLogging = false;
            logging.LogShellCommands = false;
            logging.LogConsoleOutput = false;
            logging.LogErrorOutput = false;

            AssertTrue(Object.ReferenceEquals(logger, logging.Logger), "Logger round-trip");
            AssertEqual("[Custom]", logging.LogHeader, "LogHeader round-trip");
            AssertFalse(logging.ConsoleLogging, "ConsoleLogging round-trip");
            AssertFalse(logging.LogShellCommands, "LogShellCommands round-trip");
            AssertFalse(logging.LogConsoleOutput, "LogConsoleOutput round-trip");
            AssertFalse(logging.LogErrorOutput, "LogErrorOutput round-trip");
        }

        private static void TestLoggerInvoked()
        {
            List<string> captured = new List<string>();

            PythonEnvironment env = new PythonEnvironment();
            env.VirtualEnvironmentPath = null;

            PythonRunner runner = new PythonRunner(env);
            runner.Logging.ConsoleLogging = false;
            runner.Logging.Logger = (sev, msg) => captured.Add(msg);

            // With no virtual environment path configured this logs a debug message and returns.
            runner.InitializeVirtualEnvironment();

            AssertTrue(captured.Count > 0, "Logger should have received at least one message");
            AssertContains(captured[captured.Count - 1], "[PythonSharp]", "default log header");
            AssertContains(captured[captured.Count - 1], "[DEBUG]", "debug severity label");
        }

        private static void TestCustomLogHeader()
        {
            List<string> captured = new List<string>();

            PythonEnvironment env = new PythonEnvironment();
            env.VirtualEnvironmentPath = null;

            PythonRunner runner = new PythonRunner(env);
            runner.Logging.ConsoleLogging = false;
            runner.Logging.LogHeader = "[PySharpTest]";
            runner.Logging.Logger = (sev, msg) => captured.Add(msg);

            runner.InitializeVirtualEnvironment();

            AssertTrue(captured.Count > 0, "Logger should have received at least one message");
            AssertContains(captured[captured.Count - 1], "[PySharpTest]", "custom log header");
        }

        private static void TestEmptyLogHeader()
        {
            List<string> captured = new List<string>();

            PythonEnvironment env = new PythonEnvironment();
            env.VirtualEnvironmentPath = null;

            PythonRunner runner = new PythonRunner(env);
            runner.Logging.ConsoleLogging = false;
            runner.Logging.LogHeader = String.Empty;
            runner.Logging.Logger = (sev, msg) => captured.Add(msg);

            runner.InitializeVirtualEnvironment();

            AssertTrue(captured.Count > 0, "Logger should have received at least one message");

            string last = captured[captured.Count - 1];
            AssertFalse(last.Contains("[PythonSharp]"), "empty LogHeader should omit the default header prefix");
            // With no header the formatted message begins directly with the severity label.
            AssertTrue(last.StartsWith("[DEBUG]"), "message with an empty header should start with the severity label");
        }
    }
}
