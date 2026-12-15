namespace Test
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Threading.Tasks;
    using GetSomeInput;
    using PythonSharp;

    /// <summary>
    /// Program.
    /// </summary>
    public class Program
    {
        #region Public-Members

        #endregion

        #region Private-Members

        private static bool _RunForever = true;
        private static string? _PythonExecutable = PythonEnvironment.FindPythonExecutable();
        private static bool _QuietRequirementsInstallation = false;
        private static ExecutionModeEnum _Mode = ExecutionModeEnum.Filesystem;
        private static string? _ScriptFile = null;
        private static bool _LogShellCommands = true;
        private static bool _LogConsoleOutput = true;
        private static bool _LogErrorOutput = true;

        #endregion

        #region Entrypoint

        /// <summary>
        /// Main.
        /// </summary>
        /// <param name="args"></param>
        public static async Task Main(string[] args)
        {
            Welcome();
            Menu();

            while (_RunForever)
            {
                string userInput = Inputty.GetString("Command [?/help]:", null, false);

                try
                {
                    switch (userInput)
                    {
                        case "?":
                        case "help":
                            Menu();
                            break;
                        case "q":
                            _RunForever = false;
                            break;
                        case "c":
                        case "cls":
                            Console.Clear();
                            break;
                        case "sample1":
                            RunSample1();
                            break;
                        case "sample2":
                            RunSample2();
                            break;
                        case "run":
                            await RunYourScript();
                            break;
                        case "mode":
                            _Mode = _Mode == ExecutionModeEnum.Worker ? ExecutionModeEnum.Filesystem : ExecutionModeEnum.Worker;
                            Console.WriteLine("Execution mode for 'run' and 'bench' : " + _Mode);
                            break;
                        case "bench":
                            await Benchmark();
                            break;
                        default:
                            Console.WriteLine("Unknown command.  Enter ? for the list.");
                            break;
                    }
                }
                catch (Exception e)
                {
                    Console.WriteLine(Environment.NewLine + e.GetType().Name + ": " + e.Message + Environment.NewLine);
                }
            }
        }

        #endregion

        #region Public-Methods

        #endregion

        #region Private-Methods

        private static void Welcome()
        {
            Console.WriteLine("");
            Console.WriteLine("PythonSharp Test Console");
            Console.WriteLine("");
            Console.WriteLine("Set the variable '_PythonExecutable' to use another Python");
            Console.WriteLine("");
            Console.WriteLine("Currently using:");
            Console.WriteLine("| Python : " + _PythonExecutable);
            Console.WriteLine("");
        }

        private static void Menu()
        {
            Console.WriteLine("");
            Console.WriteLine("Available commands:");
            Console.WriteLine("  ?              Help, this menu");
            Console.WriteLine("  q              Exit the application");
            Console.WriteLine("  cls            Clear the console");
            Console.WriteLine("  sample1        Run Sample1/script.py, which returns its input");
            Console.WriteLine("  sample2        Run Sample2/script.py, which uses a virtual environment and a package (installed on the first run)");
            Console.WriteLine("  run            Run a script of your own");
            Console.WriteLine("  mode           Switch between Filesystem and Worker mode, currently " + _Mode);
            Console.WriteLine("  bench          Time 100 calls of Sample1/script.py in the current mode");
            Console.WriteLine("");
        }

        private static void EnumerateResult(PythonResult result)
        {
            Console.WriteLine("");
            Console.WriteLine("Result");
            if (result == null)
            {
                Console.WriteLine("(null)");
            }
            else
            {
                Console.WriteLine("| GUID            : " + result.GUID.ToString());
                Console.WriteLine("| Success         : " + result.Success);
                Console.WriteLine("| Command result  : " + result.Result);
                Console.WriteLine("| Console output  : " + Describe(result.ConsoleOutput));
                Console.WriteLine("| Error output    : " + Describe(result.ErrorOutput));
                Console.WriteLine("| Data            : " + result.Data);
                Console.WriteLine("| Exception       : " + (result.Exception != null ? Environment.NewLine + result.Exception.ToString() : "(null)"));
            }

            Console.WriteLine("");
            return;
        }

        private static string Describe(string output)
        {
            output = output?.Trim() ?? "";
            if (output.Length < 1) return "(none)";

            // Further lines are indented, so they cannot be mistaken for the next field.
            return output.Replace("\n", "\n|                   ");
        }

        private static void Log(Severity sev, string msg)
        {
            Console.WriteLine(msg);
        }

        // The samples are copied next to the application, so they are found from any directory.
        private static string SamplePath(string sample)
        {
            return Path.Combine(AppContext.BaseDirectory, sample);
        }

        private static PythonRunner BuildRunner(string scriptPath)
        {
            PythonEnvironment env = new PythonEnvironment();
            if (_PythonExecutable != null) env.PythonExecutable = _PythonExecutable;
            env.ScriptPath = scriptPath;
            env.ExecutionMode = _Mode;

            PythonRunner runner = new PythonRunner(env);
            runner.Logging.ConsoleLogging = false;
            return runner;
        }

        private static async Task RunYourScript()
        {
            string entered = Inputty.GetString("Script file:", _ScriptFile ?? Path.Combine(SamplePath("Sample1"), "script.py"), false);
            string data = Inputty.GetString("Data (JSON):", "{ \"hello\": \"world\" }", false);

            _ScriptFile = Path.GetFullPath(entered);
            using (PythonRunner runner = BuildRunner(Path.GetDirectoryName(_ScriptFile)!))
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                PythonResult result = await runner.RunScriptAsync(Path.GetFileName(_ScriptFile), data);
                EnumerateResult(result);
                Console.WriteLine(_Mode + " mode, " + stopwatch.ElapsedMilliseconds + " ms" + Environment.NewLine);
            }
        }

        private static async Task Benchmark()
        {
            using (PythonRunner runner = BuildRunner(SamplePath("Sample1")))
            {
                await runner.RunScriptAsync("script.py", "{ }");
                Stopwatch stopwatch = Stopwatch.StartNew();
                for (int i = 0; i < 100; i++) await runner.RunScriptAsync("script.py", "{ }");
                Console.WriteLine(_Mode + " mode: " + (stopwatch.Elapsed.TotalMilliseconds / 100).ToString("F2") + " ms per call" + Environment.NewLine);
            }
        }

        private static void RunSample1()
        {
            // no virtual environment

            string data = Inputty.GetString("Data:", "{ \"hello\": \"world\" }", false);

            PythonEnvironment env = new PythonEnvironment();
            if (_PythonExecutable != null) env.PythonExecutable = _PythonExecutable;
            env.ScriptPath = SamplePath("Sample1");
            env.ExecutionMode = ExecutionModeEnum.Filesystem;
            env.QuietRequirementsInstallation = _QuietRequirementsInstallation;

            PythonRunner runner = new PythonRunner(env);
            runner.Logging.LogShellCommands = _LogShellCommands;
            runner.Logging.LogConsoleOutput = _LogConsoleOutput;
            runner.Logging.LogErrorOutput = _LogErrorOutput;
            // runner.Logging.Logger = Log;

            PythonResult result = runner.RunScript("script.py", data);
            EnumerateResult(result);
        }

        private static void RunSample2()
        {
            // virtual environment

            string data = Inputty.GetString("Data:", "{ \"hello\": \"world\" }", false);

            PythonEnvironment env = new PythonEnvironment();
            if (_PythonExecutable != null) env.PythonExecutable = _PythonExecutable;
            env.RequirementsFile = Path.Combine(SamplePath("Sample2"), "requirements.txt");
            env.VirtualEnvironmentPath = Path.Combine(SamplePath("Sample2"), "venv2");
            env.ScriptPath = SamplePath("Sample2");
            env.ExecutionMode = ExecutionModeEnum.Filesystem;
            env.QuietRequirementsInstallation = _QuietRequirementsInstallation;

            PythonRunner runner = new PythonRunner(env);
            runner.Logging.LogShellCommands = _LogShellCommands;
            runner.Logging.LogConsoleOutput = _LogConsoleOutput;
            runner.Logging.LogErrorOutput = _LogErrorOutput;
            // runner.Logging.Logger = Log;

            PythonResult result = runner.RunScript("script.py", data);
            EnumerateResult(result);
        }

        #endregion
    }
}
