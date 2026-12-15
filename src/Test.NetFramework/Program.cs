namespace Test.NetFramework
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.Json.Nodes;
    using System.Threading.Tasks;
    using PythonSharp;

    /// <summary>
    /// Checks on .NET Framework, which uses the .NET Standard 2.0 build of the library.  The shared suites need .NET 8, so this
    /// covers what differs on .NET Framework: starting processes, standard input, time limits, and stopping what a script started.
    /// </summary>
    public static class Program
    {
        private static int _Failed = 0;

        /// <summary>
        /// Main.
        /// </summary>
        /// <returns>The number of failed checks.</returns>
        public static async Task<int> Main()
        {
            string directory = Path.Combine(Path.GetTempPath(), "pythonsharp " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);

            try
            {
                File.WriteAllText(Path.Combine(directory, "echo.py"), "def process(req):\n    print('printed')\n    return req\n");
                File.WriteAllText(Path.Combine(directory, "throw.py"), "def process(req):\n    raise ValueError('on purpose')\n");
                File.WriteAllText(Path.Combine(directory, "hang.py"),
                    "import subprocess, sys\n"
                    + "def process(req):\n"
                    + "    child = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(600)'])\n"
                    + "    with open(req['file'], 'w') as f:\n"
                    + "        f.write(str(child.pid))\n"
                    + "    while True:\n"
                    + "        pass\n");

                const string input = "{\"text\":\"café \\\" \\\\ 日\"}";

                foreach (ExecutionModeEnum mode in new[] { ExecutionModeEnum.Filesystem, ExecutionModeEnum.Worker })
                {
                    using (PythonRunner runner = new PythonRunner(new PythonEnvironment { ScriptPath = directory, ExecutionMode = mode, TimeoutMs = 20000, WorkerCount = 2 }))
                    {
                        PythonResult echo = await runner.RunScriptAsync("echo.py", input);
                        Check(mode + ": returns its input", echo.Success && Same(echo.Data, input), echo.Data + echo.ErrorOutput);
                        Check(mode + ": console output", echo.ConsoleOutput.Contains("printed"), echo.ConsoleOutput);

                        PythonResult error = await runner.RunScriptAsync("throw.py", "{}");
                        Check(mode + ": reports an error", !error.Success && error.ErrorOutput.Contains("on purpose"), error.ErrorOutput);
                    }
                }

                using (PythonRunner runner = new PythonRunner(new PythonEnvironment { ScriptPath = directory, ExecutionMode = ExecutionModeEnum.Worker, WorkerCount = 4 }))
                {
                    PythonResult[] results = await Task.WhenAll(Enumerable.Range(0, 200).Select(i => runner.RunScriptAsync("echo.py", "{\"n\":" + i + "}")));
                    Check("Worker: 200 concurrent calls", results.Select((r, i) => Same(r.Data, "{\"n\":" + i + "}")).All(x => x), "mixed results");
                }

                Encoding before = Console.InputEncoding;
                Console.InputEncoding = Encoding.UTF8;
                using (PythonRunner runner = new PythonRunner(new PythonEnvironment { ScriptPath = directory, ExecutionMode = ExecutionModeEnum.Worker, WorkerCount = 1 }))
                {
                    PythonResult utf8 = await runner.RunScriptAsync("echo.py", input);
                    Check("Worker: console in UTF-8", utf8.Success && Same(utf8.Data, input), utf8.Data + utf8.ErrorOutput);
                }
                Console.InputEncoding = before;

                string pidFile = Path.Combine(directory, "pid");
                using (PythonRunner runner = new PythonRunner(new PythonEnvironment { ScriptPath = directory, ExecutionMode = ExecutionModeEnum.Worker, WorkerCount = 1, TimeoutMs = 3000 }))
                {
                    PythonResult hang = await runner.RunScriptAsync("hang.py", "{\"file\":\"" + pidFile.Replace("\\", "\\\\") + "\"}");
                    Check("Worker: time limit", hang.Exception is TimeoutException, hang.ErrorOutput);
                    Check("Worker: stops what the script started", await EndedAsync(Int32.Parse(File.ReadAllText(pidFile))), "still running");
                    Check("Worker: works after a time limit", (await runner.RunScriptAsync("echo.py", "1")).Data == "1", "no result");
                }
            }
            finally
            {
                try { Directory.Delete(directory, true); } catch (IOException) { }
            }

            Console.WriteLine(_Failed == 0 ? "All checks passed." : _Failed + " failed.");
            return _Failed;
        }

        private static async Task<bool> EndedAsync(int processId)
        {
            for (int i = 0; i < 50; i++)
            {
                try
                {
                    using (Process process = Process.GetProcessById(processId))
                        if (process.HasExited) return true;
                }
                catch (ArgumentException)
                {
                    return true;
                }

                await Task.Delay(100);
            }

            return false;
        }

        private static bool Same(string actual, string expected)
        {
            if (actual == null) return false;
            return JsonNode.DeepEquals(JsonNode.Parse(actual), JsonNode.Parse(expected));
        }

        private static void Check(string name, bool passed, string details)
        {
            Console.WriteLine((passed ? "PASS  " : "FAIL  ") + name + (passed ? "" : ": " + details));
            if (!passed) _Failed++;
        }
    }
}
