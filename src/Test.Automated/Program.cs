namespace Test.Automated
{
    using System;
    using System.Linq;
    using System.Reflection;
    using System.Runtime.Versioning;
    using System.Threading.Tasks;
    using PythonSharp;
    using Test.Shared;
    using Touchstone.Cli;

    /// <summary>
    /// Console host for the shared Touchstone PythonSharp test suites.
    /// </summary>
    internal static class Program
    {
        /// <summary>
        /// Run the shared PythonSharp Touchstone suites.
        /// </summary>
        /// <param name="args">Command-line arguments.</param>
        /// <returns>Exit code returned by the Touchstone console runner.</returns>
        private static async Task<int> Main(string[] args)
        {
            if (ContainsHelpArgument(args))
            {
                PrintUsage();
                return 0;
            }

            PythonSharpTestSettings settings = PythonSharpTestSettings.FromEnvironment();
            string? resultsPath = null;

            if (!ParseArguments(args, settings, out resultsPath))
            {
                PrintUsage();
                return 1;
            }

            if (settings.Verbose)
            {
                settings.Logger = LogMessage;
            }

            PythonSharpTestSettings.Configure(settings);

            PrintConfiguration(settings, resultsPath);

            if (!IsRequestedLibrary())
            {
                Console.WriteLine("This is not the build of the library that LibraryFramework asked for.");
                return 1;
            }

            ConsoleRunnerOptions options = new ConsoleRunnerOptions();
            options.JsonResultsPath = resultsPath;

            return await ConsoleRunner.RunAsync(PythonSharpTestSuites.All, options).ConfigureAwait(false);
        }

        private static string LibraryFramework()
        {
            return typeof(PythonRunner).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName ?? "(unknown)";
        }

        private static bool IsRequestedLibrary()
        {
            string? requested = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "LibraryFramework")?.Value;
            if (requested == null) return true;
            return LibraryFramework() == ".NETStandard,Version=v" + requested.Replace("netstandard", "");
        }

        private static bool ParseArguments(string[] args, PythonSharpTestSettings settings, out string? resultsPath)
        {
            if (args == null) throw new ArgumentNullException(nameof(args));
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            resultsPath = null;

            for (int i = 0; i < args.Length; i++)
            {
                string argument = args[i];
                string normalized = argument.ToLowerInvariant();

                if (normalized == "--python")
                {
                    if (!TryReadValue(args, ref i, out string python)) return false;
                    settings.PythonExecutable = python;
                }
                else if (normalized == "--pip")
                {
                    if (!TryReadValue(args, ref i, out string pip)) return false;
                    settings.PipCommand = pip;
                }
                else if (normalized == "--skip-python")
                {
                    settings.SkipPythonTests = true;
                }
                else if (normalized == "--skip-venv")
                {
                    settings.SkipVenvTests = true;
                }
                else if (normalized == "--run-venv-execution")
                {
                    settings.RunVenvExecutionTests = true;
                }
                else if (normalized == "--run-requirements")
                {
                    settings.RunRequirementsTests = true;
                }
                else if (normalized == "-v" || normalized == "--verbose")
                {
                    settings.Verbose = true;
                }
                else if (normalized == "--results")
                {
                    if (!TryReadValue(args, ref i, out string parsedResultsPath)) return false;
                    resultsPath = parsedResultsPath;
                }
                else
                {
                    Console.WriteLine("Unknown argument: " + argument);
                    return false;
                }
            }

            return true;
        }

        private static bool ContainsHelpArgument(string[] args)
        {
            if (args == null) throw new ArgumentNullException(nameof(args));

            foreach (string argument in args)
            {
                string normalized = argument.ToLowerInvariant();
                if (normalized == "-h" || normalized == "--help" || normalized == "/?")
                    return true;
            }

            return false;
        }

        private static bool TryReadValue(string[] args, ref int index, out string value)
        {
            if (index + 1 >= args.Length)
            {
                value = String.Empty;
                return false;
            }

            index++;
            value = args[index];
            return true;
        }

        private static void PrintUsage()
        {
            Console.WriteLine("Usage: dotnet run --project src/Test.Automated -f net10.0 -- [options]");
            Console.WriteLine("");
            Console.WriteLine("Options:");
            Console.WriteLine("  --python <path>          Full path to the Python interpreter (auto-detected by default)");
            Console.WriteLine("  --pip <path>             Full path to the pip executable (auto-detected by default)");
            Console.WriteLine("  --skip-python            Skip all Python-dependent integration suites");
            Console.WriteLine("  --skip-venv              Skip virtual environment creation suites");
            Console.WriteLine("  --run-venv-execution     Run the (slower) in-virtual-environment execution suite");
            Console.WriteLine("  --run-requirements       Run the requirements-installation suite (invokes pip)");
            Console.WriteLine("  -v, --verbose            Enable verbose runner logging");
            Console.WriteLine("  --results <path>         Export Touchstone JSON results");
            Console.WriteLine("  -h, --help               Show this help message");
            Console.WriteLine("");
            Console.WriteLine("Environment variables:");
            Console.WriteLine("  PYTHONSHARP_TEST_PYTHON, PYTHONSHARP_TEST_PIP");
            Console.WriteLine("  PYTHONSHARP_TEST_SKIP_PYTHON, PYTHONSHARP_TEST_SKIP_VENV");
            Console.WriteLine("  PYTHONSHARP_TEST_RUN_VENV_EXECUTION, PYTHONSHARP_TEST_RUN_REQUIREMENTS");
            Console.WriteLine("  PYTHONSHARP_TEST_VERBOSE");
            Console.WriteLine("");
            Console.WriteLine("Examples:");
            Console.WriteLine("  dotnet run --project src/Test.Automated -f net10.0");
            Console.WriteLine("  dotnet run --project src/Test.Automated -f net10.0 -- --run-venv-execution");
            Console.WriteLine("  dotnet run --project src/Test.Automated -f net10.0 -- --python /usr/bin/python3 --results results.json");
        }

        private static void PrintConfiguration(PythonSharpTestSettings settings, string? resultsPath)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            Console.WriteLine("Configuration:");
            Console.WriteLine("  Library:           " + LibraryFramework());
            Console.WriteLine("  Python:            " + (String.IsNullOrWhiteSpace(settings.PythonExecutable) ? "(not found)" : settings.PythonExecutable));
            Console.WriteLine("  Pip:               " + (String.IsNullOrWhiteSpace(settings.PipCommand) ? "(not found)" : settings.PipCommand));
            Console.WriteLine("  Has Python:        " + settings.HasPython.ToString());
            Console.WriteLine("  Has Pip:           " + settings.HasPip.ToString());
            Console.WriteLine("  Skip Python:       " + settings.SkipPythonTests.ToString());
            Console.WriteLine("  Skip Venv:         " + settings.SkipVenvTests.ToString());
            Console.WriteLine("  Run Venv Exec:     " + settings.RunVenvExecutionTests.ToString());
            Console.WriteLine("  Run Requirements:  " + settings.RunRequirementsTests.ToString());
            Console.WriteLine("  Verbose:           " + settings.Verbose.ToString());
            Console.WriteLine("  Results Path:      " + (String.IsNullOrWhiteSpace(resultsPath) ? "(none)" : resultsPath));
            Console.WriteLine("");
        }

        private static void LogMessage(string message)
        {
            Console.WriteLine("[LOG] " + message);
        }
    }
}
