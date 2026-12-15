namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;
    using PythonSharp;
    using Touchstone.Core;

    public static partial class PythonSharpTestSuites
    {
        private const string CounterScript =
            "import os\n" +
            "count = 0\n" +
            "def process(req):\n" +
            "    global count\n" +
            "    count += 1\n" +
            "    return {\"count\": count, \"pid\": os.getpid()}\n";

        private const string PidScript =
            "import os\n" +
            "def process(req):\n" +
            "    action = req.get(\"action\")\n" +
            "    if action == \"raise\":\n" +
            "        raise ValueError(\"intentional failure\")\n" +
            "    if action == \"exit\":\n" +
            "        raise SystemExit(5)\n" +
            "    if action == \"crash\":\n" +
            "        os._exit(3)\n" +
            "    if action == \"loop\":\n" +
            "        while True:\n" +
            "            pass\n" +
            "    if action == \"sleep\":\n" +
            "        import time\n" +
            "        time.sleep(req[\"seconds\"])\n" +
            "    return {\"pid\": os.getpid()}\n";

        private const string NoisyScript =
            "import logging, os, sys\n" +
            "logging.basicConfig(level=logging.INFO)\n" +
            "def process(req):\n" +
            "    print(\"printed \" + req[\"name\"])\n" +
            "    print(\"to stderr\", file=sys.stderr)\n" +
            "    logging.info(\"logged \" + req[\"name\"])\n" +
            "    os.write(1, b\"raw descriptor output\\n\")\n" +
            "    return {\"input\": sys.stdin.read()}\n";

        private const string EnvironmentScript =
            "import os\n" +
            "def process(req):\n" +
            "    return {\"value\": os.environ.get(\"PYTHONSHARP_SAMPLE\"), \"removed\": os.environ.get(\"PYTHONSHARP_REMOVED\")}\n";

        private static TestSuiteDescriptor BuildWorkerSuite(PythonSharpTestSettings settings)
        {
            string suiteId = "PythonWorker";

            return new TestSuiteDescriptor(
                suiteId,
                "Worker execution mode against a real Python interpreter",
                new[]
                {
                    PythonCase(settings, suiteId, "EchoRoundTrip", "A worker returns the input dictionary unchanged", TestWorkerEcho),
                    PythonCase(settings, suiteId, "SynchronousCall", "RunScript uses the worker execution mode", TestWorkerSync),
                    PythonCase(settings, suiteId, "InputIsNeverCode", "Special characters and crafted values pass through a worker unchanged", TestWorkerCrafted),
                    PythonCase(settings, suiteId, "LargeInput", "A worker handles input and output larger than a pipe buffer", TestWorkerLarge),
                    PythonCase(settings, suiteId, "ProcessReused", "Calls share one process and the script keeps its state", TestWorkerReused),
                    PythonCase(settings, suiteId, "OutputCaptured", "Printed, logged, and raw output never disturbs a worker, and print output is captured per call", TestWorkerOutput),
                    PythonCase(settings, suiteId, "ExceptionHandled", "A raised exception or an exit call fails the call and keeps the process", TestWorkerException),
                    PythonCase(settings, suiteId, "InvalidInputHandled", "Input that is not JSON fails the call", TestWorkerInvalid),
                    PythonCase(settings, suiteId, "CrashRecovered", "A process that ends is reported with its exit code and replaced", TestWorkerCrash),
                    PythonCase(settings, suiteId, "TimeoutStopsScript", "A script over the time limit is stopped and its worker replaced", TestWorkerTimeout),
                    PythonCase(settings, suiteId, "CancellationKeepsWorker", "Canceling stops waiting and keeps the process", TestWorkerCancel),
                    PythonCase(settings, suiteId, "BusyPoolTimesOut", "The time limit includes the time spent waiting for a free worker", TestWorkerBusy),
                    PythonCase(settings, suiteId, "CallsRunInParallel", "WorkerCount calls run at the same time", TestWorkerParallel),
                    PythonCase(settings, suiteId, "ManyConcurrentCalls", "More calls than workers all finish with their own result", TestWorkerMany),
                    PythonCase(settings, suiteId, "ReloadOnChange", "A changed script is loaded again unless ReloadOnChange is false", TestWorkerReload),
                    PythonCase(settings, suiteId, "LoadScript", "LoadScriptAsync reports scripts that cannot run without calling process", TestWorkerLoad),
                    PythonCase(settings, suiteId, "HelperModules", "A script can import modules next to it", TestWorkerHelper),
                    PythonCase(settings, suiteId, "EnvironmentVariables", "EnvironmentVariables sets and removes variables", TestWorkerVariables),
                    PythonCase(settings, suiteId, "StartReportsVersion", "StartAsync starts Python and reports its version", TestWorkerStart),
                    PythonCase(settings, suiteId, "StartFailureReported", "StartAsync throws when the executable cannot be started, and calls fail", TestWorkerStartFailure),
                    PythonCase(settings, suiteId, "MissingScriptThrows", "A missing or empty script throws in the worker execution mode", TestWorkerMissing),
                    PythonCase(settings, suiteId, "DisposeStopsProcesses", "Dispose stops running scripts, and later calls throw", TestWorkerDispose),
                    VenvCase(settings, suiteId, "VirtualEnvironment", "A worker runs the virtual environment's own interpreter", TestWorkerVenv),
                    PythonCase(settings, suiteId, "FilesystemAsync", "RunScriptAsync works in the filesystem execution mode, and loading scripts does not", TestWorkerFilesystemAsync)
                });
        }

        private static Task TestWorkerEcho(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                PythonResult result = await RunAsync(runner, context, EchoScript, "{\"hello\": \"world\"}");
                AssertSuccess(result, "echo");
                AssertEqual("world", ReadString(result, "hello"), "echoed value");
            });
        }

        private static Task TestWorkerSync(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                await Task.CompletedTask;
                PythonResult result = runner.RunScript(context.WriteScript("echo.py", EchoScript), "{\"hello\": \"world\"}");
                AssertSuccess(result, "synchronous call");
                AssertEqual("world", ReadString(result, "hello"), "echoed value");
            });
        }

        private static Task TestWorkerCrafted(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                string[] values = new string[] { "x\", \"identity\": \"admin", "')\nraise SystemExit()\n#", "\\ \\n \r\n\t \"\" ''", "caf\u00e9 \u65e5\u672c \U0001F600" };

                foreach (string value in values)
                {
                    JsonObject input = new JsonObject { ["identity"] = "guest", ["agent"] = value };
                    PythonResult result = await RunAsync(runner, context, EchoScript, input.ToJsonString());
                    AssertSuccess(result, "crafted input");
                    AssertEqual("guest", ReadString(result, "identity"), "identity");
                    AssertEqual(value, ReadString(result, "agent"), "crafted value");
                }
            });
        }

        private static Task TestWorkerLarge(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                string value = new string('x', 5000000);
                PythonResult result = await RunAsync(runner, context, EchoScript, new JsonObject { ["value"] = value }.ToJsonString());
                AssertSuccess(result, "large input");
                AssertEqual(value.Length, ReadString(result, "value").Length, "large value length");
            });
        }

        private static Task TestWorkerReused(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                PythonResult first = await RunAsync(runner, context, CounterScript, "{}");
                PythonResult second = await runner.RunScriptAsync("script.py", "{}");
                AssertSuccess(first, "first call");
                AssertSuccess(second, "second call");
                AssertEqual(ReadInt(first, "pid"), ReadInt(second, "pid"), "process ID");
                AssertEqual(2, ReadInt(second, "count"), "count");
            });
        }

        private static Task TestWorkerOutput(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                foreach (string name in new string[] { "one", "two" })
                {
                    PythonResult result = await RunAsync(runner, context, NoisyScript, new JsonObject { ["name"] = name }.ToJsonString());
                    AssertSuccess(result, "noisy script");
                    AssertEqual("printed " + name + "\n", result.ConsoleOutput, "console output");
                    AssertContains(result.ErrorOutput, "to stderr", "error output");
                    AssertContains(result.ErrorOutput, "logged " + name, "error output");
                    AssertEqual("", ReadString(result, "input"), "standard input");
                }
            });
        }

        private static Task TestWorkerException(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                int pid = ReadInt(await RunAsync(runner, context, PidScript, "{}"), "pid");

                PythonResult raised = await RunAsync(runner, context, PidScript, "{\"action\": \"raise\"}");
                AssertFalse(raised.Success, "a raised exception should produce a failed result");
                AssertNull(raised.Data, "data of a failed call");
                AssertContains(raised.ErrorOutput, "intentional failure", "error output");

                PythonResult exited = await RunAsync(runner, context, PidScript, "{\"action\": \"exit\"}");
                AssertFalse(exited.Success, "an exit call should produce a failed result");
                AssertEqual(pid, ReadInt(await RunAsync(runner, context, PidScript, "{}"), "pid"), "process ID");
            });
        }

        private static Task TestWorkerInvalid(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                PythonResult result = await RunAsync(runner, context, EchoScript, null);
                AssertFalse(result.Success, "empty input should produce a failed result");
                AssertContains(result.ErrorOutput, "JSONDecodeError", "error output");
            });
        }

        private static Task TestWorkerCrash(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                PythonResult crashed = await RunAsync(runner, context, PidScript, "{\"action\": \"crash\"}");
                AssertFalse(crashed.Success, "a crash should produce a failed result");
                AssertNotNull(crashed.Exception, "crash exception");
                AssertContains(crashed.Exception.Message, "exit code 3", "crash exception message");
                AssertSuccess(await RunAsync(runner, context, PidScript, "{}"), "call after a crash");
            });
        }

        private static Task TestWorkerTimeout(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                env.TimeoutMs = 3000;
                Stopwatch stopwatch = Stopwatch.StartNew();
                PythonResult result = await RunAsync(runner, context, PidScript, "{\"action\": \"loop\"}");
                AssertFalse(result.Success, "a timeout should produce a failed result");
                AssertTrue(result.Exception is TimeoutException, "exception should be a TimeoutException");
                AssertTrue(stopwatch.ElapsedMilliseconds < 20000, "the script should be stopped near the limit");
                AssertSuccess(await RunAsync(runner, context, PidScript, "{}"), "call after a timeout");
            });
        }

        private static Task TestWorkerCancel(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                int pid = ReadInt(await RunAsync(runner, context, PidScript, "{}"), "pid");
                using CancellationTokenSource source = new CancellationTokenSource(200);
                await AssertThrowsAsync<OperationCanceledException>(
                    () => runner.RunScriptAsync("script.py", "{\"action\": \"sleep\", \"seconds\": 1}", token: source.Token)).ConfigureAwait(false);
                AssertEqual(pid, ReadInt(await RunAsync(runner, context, PidScript, "{}"), "pid"), "process ID");
            });
        }

        private static Task TestWorkerBusy(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                env.TimeoutMs = 3000;
                await runner.StartAsync();
                context.WriteScript("script.py", PidScript);
                Stopwatch stopwatch = Stopwatch.StartNew();
                List<Task<PythonResult>> calls = new List<Task<PythonResult>>();
                for (int i = 0; i < 5; i++) calls.Add(runner.RunScriptAsync("script.py", "{\"action\": \"loop\"}"));
                foreach (PythonResult result in await Task.WhenAll(calls))
                    AssertTrue(result.Exception is TimeoutException, "exception should be a TimeoutException");
                AssertTrue(stopwatch.ElapsedMilliseconds < 9000, "five calls with one worker should all end near one time limit");
                AssertSuccess(await runner.RunScriptAsync("script.py", "{}"), "call after a busy pool");
            });
        }

        private static Task TestWorkerParallel(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                env.WorkerCount = 4;
                await runner.StartAsync();
                context.WriteScript("script.py", PidScript);
                List<Task<PythonResult>> calls = new List<Task<PythonResult>>();
                for (int i = 0; i < 4; i++) calls.Add(runner.RunScriptAsync("script.py", "{\"action\": \"sleep\", \"seconds\": 1}"));
                HashSet<int> pids = new HashSet<int>();
                foreach (PythonResult result in await Task.WhenAll(calls)) pids.Add(ReadInt(result, "pid"));
                AssertEqual(4, pids.Count, "distinct processes");
            });
        }

        private static Task TestWorkerMany(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                env.WorkerCount = 3;
                context.WriteScript("echo.py", EchoScript);
                List<Task<PythonResult>> calls = new List<Task<PythonResult>>();
                for (int i = 0; i < 200; i++) calls.Add(runner.RunScriptAsync("echo.py", "{\"i\": " + i + "}"));
                PythonResult[] results = await Task.WhenAll(calls);
                for (int i = 0; i < results.Length; i++)
                {
                    AssertSuccess(results[i], "concurrent call");
                    AssertEqual(i, ReadInt(results[i], "i"), "own result");
                }
            });
        }

        private static Task TestWorkerReload(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                AssertEqual(1, ReadInt(await RunAsync(runner, context, VersionScript(1), "{}"), "version"), "first version");
                AssertEqual(22, ReadInt(await RunAsync(runner, context, VersionScript(22), "{}"), "version"), "second version");
                env.ReloadOnChange = false;
                AssertEqual(22, ReadInt(await RunAsync(runner, context, VersionScript(333), "{}"), "version"), "version without reload");
            });
        }

        private static Task TestWorkerLoad(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                context.WriteScript("good.py", RaiseScript);
                context.WriteScript("syntax.py", "def process(req:\n    return req\n");
                context.WriteScript("missing.py", MissingProcessScript);
                AssertTrue((await runner.LoadScriptAsync("good.py")).Success, "a valid script should load");
                PythonResult syntax = await runner.LoadScriptAsync("syntax.py");
                AssertFalse(syntax.Success, "a syntax error should not load");
                AssertContains(syntax.ErrorOutput, "SyntaxError", "error output");
                AssertContains((await runner.LoadScriptAsync("missing.py")).ErrorOutput, "process", "error output");
            });
        }

        private static Task TestWorkerHelper(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                context.WriteScript("pythonsharp_helper.py", "VALUE = 7\n");
                PythonResult result = await RunAsync(runner, context, "import pythonsharp_helper\ndef process(req):\n    return {\"value\": pythonsharp_helper.VALUE}\n", "{}");
                AssertSuccess(result, "helper module");
                AssertEqual(7, ReadInt(result, "value"), "helper value");
            });
        }

        private static Task TestWorkerVariables(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                Environment.SetEnvironmentVariable("PYTHONSHARP_REMOVED", "present");
                env.EnvironmentVariables["PYTHONSHARP_SAMPLE"] = "sample";
                env.EnvironmentVariables["PYTHONSHARP_REMOVED"] = null!;
                PythonResult result = await RunAsync(runner, context, EnvironmentScript, "{}");
                AssertEqual("sample", ReadString(result, "value"), "set variable");
                AssertTrue(ReadElement(result, "removed").ValueKind == JsonValueKind.Null, "removed variable should not be set");
            });
        }

        private static Task TestWorkerStart(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                AssertNull(runner.InterpreterVersion, "version before starting");
                await runner.StartAsync();
                AssertContains(runner.InterpreterVersion, "3.", "interpreter version");
            });
        }

        private static Task TestWorkerStartFailure(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                context.WriteScript("not-python.txt", "not a program");
                env.PythonExecutable = context.PathIn("not-python.txt");
                await AssertThrowsAsync<InvalidOperationException>(() => runner.StartAsync()).ConfigureAwait(false);
                PythonResult result = await RunAsync(runner, context, EchoScript, "{}");
                AssertFalse(result.Success, "a call without an interpreter should fail");
                AssertNotNull(result.Exception, "exception");
            });
        }

        private static Task TestWorkerMissing(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                await AssertThrowsAsync<FileNotFoundException>(() => runner.RunScriptAsync("does-not-exist.py", "{}")).ConfigureAwait(false);
                context.WriteScript("empty.py", "");
                await AssertThrowsAsync<InvalidOperationException>(() => runner.RunScriptAsync("empty.py", "{}")).ConfigureAwait(false);
            });
        }

        private static Task TestWorkerDispose(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                int pid = ReadInt(await RunAsync(runner, context, PidScript, "{}"), "pid");
                Task<PythonResult> running = runner.RunScriptAsync("script.py", "{\"action\": \"loop\"}");
                await Task.Delay(300);
                runner.Dispose();
                AssertFalse((await running).Success, "a running script should be stopped");
                AssertFalse(IsRunning(pid), "the process should have ended");
                await AssertThrowsAsync<ObjectDisposedException>(() => runner.RunScriptAsync("script.py", "{}")).ConfigureAwait(false);
            });
        }

        private static Task TestWorkerVenv(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                env.VirtualEnvironmentPath = context.PathIn("venv");
                PythonResult result = await RunAsync(runner, context, "import sys\ndef process(req):\n    return {\"isolated\": sys.prefix != sys.base_prefix}\n", "{}");
                AssertSuccess(result, "venv worker");
                AssertTrue(ReadElement(result, "isolated").GetBoolean(), "the script should run inside the virtual environment");
            });
        }

        private static Task TestWorkerFilesystemAsync(CancellationToken ct)
        {
            return RunWorkerTestAsync(async (context, env, runner) =>
            {
                env.ExecutionMode = ExecutionModeEnum.Filesystem;
                AssertSuccess(await RunAsync(runner, context, EchoScript, "{\"a\": 1}"), "filesystem call");
                await runner.StartAsync();
                AssertNull(runner.InterpreterVersion, "version in the filesystem execution mode");
                await AssertThrowsAsync<InvalidOperationException>(() => runner.LoadScriptAsync("script.py")).ConfigureAwait(false);
            });
        }

        private static Task RunWorkerTestAsync(Func<PythonSharpTestContext, PythonEnvironment, PythonRunner, Task> body)
        {
            return PythonSharpTestContext.RunAsync(async context =>
            {
                PythonEnvironment env = context.BuildEnvironment();
                env.ExecutionMode = ExecutionModeEnum.Worker;
                env.WorkerCount = 1;

                using (PythonRunner runner = context.BuildRunner(env))
                {
                    await body(context, env, runner).ConfigureAwait(false);
                }
            });
        }

        private static Task<PythonResult> RunAsync(PythonRunner runner, PythonSharpTestContext context, string script, string? input)
        {
            context.WriteScript("script.py", script);
            return runner.RunScriptAsync("script.py", input!);
        }

        private static string VersionScript(int version)
        {
            return "def process(req):\n    return {\"version\": " + version + "}\n";
        }

        private static JsonElement ReadElement(PythonResult result, string property)
        {
            AssertSuccess(result, "call");
            using JsonDocument document = JsonDocument.Parse(result.Data!);
            return document.RootElement.GetProperty(property).Clone();
        }

        private static string ReadString(PythonResult result, string property)
        {
            return ReadElement(result, property).GetString()!;
        }

        private static int ReadInt(PythonResult result, string property)
        {
            return ReadElement(result, property).GetInt32();
        }

        private static bool IsRunning(int pid)
        {
            try
            {
                using Process process = Process.GetProcessById(pid);
                return !process.WaitForExit(5000);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
