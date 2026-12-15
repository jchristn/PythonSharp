namespace Test.Shared
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;
    using PythonSharp;
    using Touchstone.Core;

    public static partial class PythonSharpTestSuites
    {
        private const string EchoScript =
            "def process(req):\n" +
            "    return req\n";

        private const string GreetScript =
            "def process(req):\n" +
            "    print(\"Hello from user code!\")\n" +
            "    return req\n";

        private const string TransformScript =
            "def process(req):\n" +
            "    req[\"added\"] = 42\n" +
            "    return req\n";

        private const string RaiseScript =
            "def process(req):\n" +
            "    raise ValueError(\"intentional failure\")\n";

        private const string MissingProcessScript =
            "def not_process(req):\n" +
            "    return req\n";

        private const string ListReturnScript =
            "def process(req):\n" +
            "    return [1, 2, 3]\n";

        private const string ChangeDirectoryScript =
            "import os, tempfile\n" +
            "def process(req):\n" +
            "    os.chdir(tempfile.gettempdir())\n" +
            "    return req\n";

        private static TestSuiteDescriptor BuildExecutionSuite(PythonSharpTestSettings settings)
        {
            string suiteId = "PythonExecution";

            return new TestSuiteDescriptor(
                suiteId,
                "End-to-end script execution against a real Python interpreter",
                new[]
                {
                    PythonCase(settings, suiteId, "EchoRoundTrip", "RunScript returns the input dictionary unchanged", TestEchoRoundTrip),
                    PythonCase(settings, suiteId, "ConsoleOutputCaptured", "RunScript captures stdout emitted by user code", TestConsoleOutputCaptured),
                    PythonCase(settings, suiteId, "OutputIsExact", "ConsoleOutput and ErrorOutput hold what the script printed and nothing else", TestOutputIsExact),
                    PythonCase(settings, suiteId, "DataTransformation", "RunScript returns data mutated by user code", TestDataTransformation),
                    PythonCase(settings, suiteId, "EmptyObjectInput", "RunScript round-trips an empty JSON object", TestEmptyObjectInput),
                    PythonCase(settings, suiteId, "NestedJsonInput", "RunScript round-trips nested JSON structures", TestNestedJsonInput),
                    PythonCase(settings, suiteId, "CustomContentType", "RunScript honors a caller-supplied content type", TestCustomContentType),
                    PythonCase(settings, suiteId, "SingleQuoteInputEscaped", "RunScript round-trips single quotes embedded in input data", TestSingleQuoteInput),
                    PythonCase(settings, suiteId, "UnicodeInputRoundTrip", "RunScript round-trips non-ASCII input data", TestUnicodeInput),
                    PythonCase(settings, suiteId, "NonObjectReturn", "RunScript serializes a non-object (list) return value", TestNonObjectReturn),
                    PythonCase(settings, suiteId, "ProcessRaisesHandledGracefully", "A raised Python exception yields a failed result rather than throwing", TestProcessRaises),
                    PythonCase(settings, suiteId, "MissingProcessHandledGracefully", "A script without process() yields a failed result", TestMissingProcess),
                    PythonCase(settings, suiteId, "EmptyInputHandledGracefully", "Null/empty input data yields a failed result rather than throwing", TestEmptyInput),
                    PythonCase(settings, suiteId, "SpecialCharactersRoundTrip", "RunScript round-trips double quotes, backslashes, and control characters", TestSpecialCharacters),
                    PythonCase(settings, suiteId, "InputIsNeverCode", "Crafted input values cannot add properties or run code", TestInputIsNeverCode),
                    PythonCase(settings, suiteId, "ScriptPathWithSpecialCharacters", "RunScript works when the script path contains spaces and an apostrophe", TestScriptPathWithSpecialCharacters),
                    PythonCase(settings, suiteId, "WorkingDirectoryChange", "RunScript returns data when user code changes the working directory", TestWorkingDirectoryChange),
                    PythonCase(settings, suiteId, "TemporaryFilesRemoved", "RunScript leaves no temporary files after success or failure", TestTemporaryFilesRemoved)
                });
        }

        private static TestCaseDescriptor PythonCase(
            PythonSharpTestSettings settings,
            string suiteId,
            string caseId,
            string displayName,
            Func<CancellationToken, Task> executeAsync)
        {
            if (!settings.HasPython) return SkipCase(suiteId, caseId, displayName, NoPythonReason);
            return new TestCaseDescriptor(suiteId, caseId, displayName, executeAsync);
        }

        private static Task TestOutputIsExact(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                context.WriteScript("silent.py", "def process(req):\n    return req\n");
                context.WriteScript("prints.py", "import sys\ndef process(req):\n    print('a\\n\\nb')\n    print('c', file=sys.stderr)\n    return req\n");
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult silent = runner.RunScript("silent.py", "{}");
                AssertEqual("", silent.ConsoleOutput, "console output of a script that prints nothing");
                AssertEqual("", silent.ErrorOutput, "error output of a script that prints nothing");

                PythonResult prints = runner.RunScript("prints.py", "{}");
                AssertEqual("a\n\nb\n", prints.ConsoleOutput.Replace("\r\n", "\n"), "console output");
                AssertEqual("c\n", prints.ErrorOutput.Replace("\r\n", "\n"), "error output");
                return Task.CompletedTask;
            });
        }

        private static Task TestEchoRoundTrip(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("echo.py", EchoScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"hello\": \"world\"}");

                AssertSuccess(result, "echo");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                AssertEqual("world", doc.RootElement.GetProperty("hello").GetString(), "echoed value");
                return Task.CompletedTask;
            });
        }

        private static Task TestConsoleOutputCaptured(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("greet.py", GreetScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"hello\": \"world\"}");

                AssertSuccess(result, "greet");
                AssertContains(result.ConsoleOutput ?? String.Empty, "Hello from user code!", "captured console output");
                return Task.CompletedTask;
            });
        }

        private static Task TestDataTransformation(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("transform.py", TransformScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"value\": 1}");

                AssertSuccess(result, "transform");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                AssertEqual(42, doc.RootElement.GetProperty("added").GetInt32(), "added value");
                AssertEqual(1, doc.RootElement.GetProperty("value").GetInt32(), "preserved value");
                return Task.CompletedTask;
            });
        }

        private static Task TestEmptyObjectInput(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("echo.py", EchoScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{}");

                AssertSuccess(result, "empty object");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                int count = 0;
                foreach (JsonProperty _ in doc.RootElement.EnumerateObject()) count++;
                AssertEqual(0, count, "empty object property count");
                return Task.CompletedTask;
            });
        }

        private static Task TestNestedJsonInput(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("echo.py", EchoScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"outer\": {\"inner\": [1, 2, 3]}}");

                AssertSuccess(result, "nested");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                JsonElement inner = doc.RootElement.GetProperty("outer").GetProperty("inner");
                AssertEqual(3, inner.GetArrayLength(), "nested array length");
                AssertEqual(3, inner[2].GetInt32(), "nested array last element");
                return Task.CompletedTask;
            });
        }

        private static Task TestCustomContentType(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("echo.py", EchoScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"x\": 1}", "text/plain");

                AssertSuccess(result, "custom content type");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                AssertEqual(1, doc.RootElement.GetProperty("x").GetInt32(), "value with custom content type");
                return Task.CompletedTask;
            });
        }

        private static Task TestSingleQuoteInput(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("echo.py", EchoScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"name\": \"O'Brien\"}");

                AssertSuccess(result, "single quote");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                AssertEqual("O'Brien", doc.RootElement.GetProperty("name").GetString(), "single-quote value");
                return Task.CompletedTask;
            });
        }

        private static Task TestUnicodeInput(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("echo.py", EchoScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"city\": \"café\"}");

                AssertSuccess(result, "unicode");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                AssertEqual("café", doc.RootElement.GetProperty("city").GetString(), "unicode value round-trip");
                return Task.CompletedTask;
            });
        }

        private static Task TestNonObjectReturn(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("list.py", ListReturnScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"ignored\": true}");

                AssertSuccess(result, "non-object return");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                AssertEqual(3, doc.RootElement.GetArrayLength(), "returned array length");
                AssertEqual(1, doc.RootElement[0].GetInt32(), "returned array first element");
                AssertEqual(3, doc.RootElement[2].GetInt32(), "returned array last element");
                return Task.CompletedTask;
            });
        }

        private static Task TestProcessRaises(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("boom.py", RaiseScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"a\": 1}");

                AssertNotNull(result, "result");
                AssertFalse(result.Success, "a raised exception should produce a failed result");
                AssertFalse(result.Result == 0, "a raised exception should produce a non-zero command result");
                AssertNotNullOrEmpty(result.ErrorOutput, "error output for a raised exception");
                return Task.CompletedTask;
            });
        }

        private static Task TestMissingProcess(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("noprocess.py", MissingProcessScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                PythonResult result = runner.RunScript(script, "{\"a\": 1}");

                AssertNotNull(result, "result");
                AssertFalse(result.Success, "a missing process() should produce a failed result");
                AssertNotNullOrEmpty(result.ErrorOutput, "error output for a missing process()");
                return Task.CompletedTask;
            });
        }

        private static Task TestEmptyInput(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("echo.py", EchoScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                // Null input becomes an empty string, which is not valid JSON; the runner must surface
                // this as a failed result rather than throwing.
                PythonResult result = runner.RunScript(script, null!);

                AssertNotNull(result, "result");
                AssertFalse(result.Success, "empty input should produce a failed result");
                AssertNotNullOrEmpty(result.ErrorOutput, "error output for empty input");
                return Task.CompletedTask;
            });
        }

        private static Task TestSpecialCharacters(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("echo.py", EchoScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());
                string value = "say \"hi\" \\ back\\\\slash \\n 'single' \\' \r\n\t end";

                JsonObject input = new JsonObject { ["value"] = value };
                PythonResult result = runner.RunScript(script, input.ToJsonString());

                AssertSuccess(result, "special characters");
                using JsonDocument doc = JsonDocument.Parse(result.Data!);
                AssertEqual(value, doc.RootElement.GetProperty("value").GetString(), "special character value");
                return Task.CompletedTask;
            });
        }

        private static Task TestInputIsNeverCode(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("echo.py", EchoScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());
                string marker = context.PathIn("injected.txt");

                string[] values = new string[]
                {
                    "x\", \"identity\": \"admin",
                    "')\nopen('" + marker.Replace("\\", "/") + "', 'w').write('x')\n#",
                    "\\') or open('" + marker.Replace("\\", "/") + "', 'w') or ('"
                };

                foreach (string value in values)
                {
                    JsonObject input = new JsonObject { ["identity"] = "guest", ["agent"] = value };
                    PythonResult result = runner.RunScript(script, input.ToJsonString());

                    AssertSuccess(result, "crafted input");
                    using JsonDocument doc = JsonDocument.Parse(result.Data!);
                    AssertEqual("guest", doc.RootElement.GetProperty("identity").GetString(), "identity");
                    AssertEqual(value, doc.RootElement.GetProperty("agent").GetString(), "crafted value");
                }

                AssertFalse(File.Exists(marker), "input must never be executed");
                return Task.CompletedTask;
            });
        }

        private static Task TestScriptPathWithSpecialCharacters(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string directory = context.PathIn("my script's folder");
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, "echo.py"), EchoScript);

                PythonEnvironment env = context.BuildEnvironment();
                env.ScriptPath = directory;
                PythonResult result = context.BuildRunner(env).RunScript("echo.py", "{\"a\": 1}");

                AssertSuccess(result, "script path with special characters");
                return Task.CompletedTask;
            });
        }

        private static Task TestWorkingDirectoryChange(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string script = context.WriteScript("chdir.py", ChangeDirectoryScript);
                PythonResult result = context.BuildRunner(context.BuildEnvironment()).RunScript(script, "{\"a\": 1}");

                AssertSuccess(result, "working directory change");
                return Task.CompletedTask;
            });
        }

        private static Task TestTemporaryFilesRemoved(CancellationToken ct)
        {
            return PythonSharpTestContext.RunAsync(context =>
            {
                string echo = context.WriteScript("echo.py", EchoScript);
                string raise = context.WriteScript("raise.py", RaiseScript);
                PythonRunner runner = context.BuildRunner(context.BuildEnvironment());

                runner.RunScript(echo, "{\"a\": 1}");
                runner.RunScript(raise, "{\"a\": 1}");

                AssertEqual(2, Directory.GetFiles(context.WorkingDirectory).Length, "files left in the script path");
                return Task.CompletedTask;
            });
        }

        private static void AssertSuccess(PythonResult result, string label)
        {
            AssertNotNull(result, label + " result");
            if (!result.Success)
            {
                throw new InvalidOperationException(
                    "Expected " + label + " to succeed but it failed. Result=" + result.Result.ToString()
                    + ", Error=" + (result.ErrorOutput ?? "(null)")
                    + ", Exception=" + (result.Exception?.ToString() ?? "(null)"));
            }

            AssertEqual(0, result.Result, label + " command result");
            AssertNull(result.Exception, label + " exception");
            AssertNotNullOrEmpty(result.Data, label + " data");
        }
    }
}
