namespace Test.Shared
{
    using System;
    using System.IO;
    using System.Runtime.InteropServices;

    /// <summary>
    /// Shared configuration for the PythonSharp Touchstone test suites.
    /// Values may be supplied through environment variables and then overridden by the console runner.
    /// Integration suites that require a real Python installation are skipped automatically when no
    /// interpreter can be located.
    /// </summary>
    public sealed class PythonSharpTestSettings
    {
        #region Environment-Variable-Names

        private const string _PythonExecutableEnvironmentVariable = "PYTHONSHARP_TEST_PYTHON";
        private const string _PipCommandEnvironmentVariable = "PYTHONSHARP_TEST_PIP";
        private const string _SkipPythonTestsEnvironmentVariable = "PYTHONSHARP_TEST_SKIP_PYTHON";
        private const string _SkipVenvTestsEnvironmentVariable = "PYTHONSHARP_TEST_SKIP_VENV";
        private const string _RunVenvExecutionTestsEnvironmentVariable = "PYTHONSHARP_TEST_RUN_VENV_EXECUTION";
        private const string _RunRequirementsTestsEnvironmentVariable = "PYTHONSHARP_TEST_RUN_REQUIREMENTS";
        private const string _VerboseEnvironmentVariable = "PYTHONSHARP_TEST_VERBOSE";

        #endregion

        #region Private-Members

        private static PythonSharpTestSettings _Current = FromEnvironment();

        private string? _PythonExecutable = null;
        private string? _PipCommand = null;
        private bool _SkipPythonTests = false;
        private bool _SkipVenvTests = false;
        private bool _RunVenvExecutionTests = false;
        private bool _RunRequirementsTests = false;
        private bool _Verbose = false;
        private Action<string>? _Logger = null;

        #endregion

        #region Public-Members

        /// <summary>
        /// Active settings instance used by shared test descriptors.
        /// </summary>
        public static PythonSharpTestSettings Current
        {
            get
            {
                return _Current;
            }
        }

        /// <summary>
        /// Full path to the Python executable used by integration suites.
        /// When null or not found on disk, Python-dependent suites are skipped.
        /// </summary>
        public string? PythonExecutable
        {
            get
            {
                return _PythonExecutable;
            }
            set
            {
                _PythonExecutable = String.IsNullOrWhiteSpace(value) ? null : value;
            }
        }

        /// <summary>
        /// Full path to the pip executable used by requirements-installation suites.
        /// When null or not found on disk, requirements suites are skipped.
        /// </summary>
        public string? PipCommand
        {
            get
            {
                return _PipCommand;
            }
            set
            {
                _PipCommand = String.IsNullOrWhiteSpace(value) ? null : value;
            }
        }

        /// <summary>
        /// Forces every Python-dependent suite to be skipped even when an interpreter is available.
        /// Default value is <c>false</c>.
        /// </summary>
        public bool SkipPythonTests
        {
            get
            {
                return _SkipPythonTests;
            }
            set
            {
                _SkipPythonTests = value;
            }
        }

        /// <summary>
        /// Skips the virtual-environment creation suite when true.
        /// Default value is <c>false</c>.
        /// </summary>
        public bool SkipVenvTests
        {
            get
            {
                return _SkipVenvTests;
            }
            set
            {
                _SkipVenvTests = value;
            }
        }

        /// <summary>
        /// Enables the (slower) suite that executes a script from within a freshly created virtual environment.
        /// Default value is <c>false</c>.
        /// </summary>
        public bool RunVenvExecutionTests
        {
            get
            {
                return _RunVenvExecutionTests;
            }
            set
            {
                _RunVenvExecutionTests = value;
            }
        }

        /// <summary>
        /// Enables the requirements-installation suite, which invokes pip and may require network access.
        /// Default value is <c>false</c>.
        /// </summary>
        public bool RunRequirementsTests
        {
            get
            {
                return _RunRequirementsTests;
            }
            set
            {
                _RunRequirementsTests = value;
            }
        }

        /// <summary>
        /// Enables verbose logging from the PythonSharp runner when paired with <see cref="Logger"/>.
        /// Default value is <c>false</c>.
        /// </summary>
        public bool Verbose
        {
            get
            {
                return _Verbose;
            }
            set
            {
                _Verbose = value;
            }
        }

        /// <summary>
        /// Optional logger delegate used for diagnostic tracing.
        /// When null, diagnostic logging is disabled.
        /// </summary>
        public Action<string>? Logger
        {
            get
            {
                return _Logger;
            }
            set
            {
                _Logger = value;
            }
        }

        /// <summary>
        /// Indicates whether Python-dependent integration suites should run.
        /// True when Python tests are not disabled and the configured interpreter exists on disk.
        /// </summary>
        public bool HasPython
        {
            get
            {
                return !_SkipPythonTests
                    && !String.IsNullOrWhiteSpace(_PythonExecutable)
                    && File.Exists(_PythonExecutable);
            }
        }

        /// <summary>
        /// Indicates whether a pip executable was located on disk.
        /// </summary>
        public bool HasPip
        {
            get
            {
                return !String.IsNullOrWhiteSpace(_PipCommand) && File.Exists(_PipCommand);
            }
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate with default values.
        /// </summary>
        public PythonSharpTestSettings()
        {
        }

        /// <summary>
        /// Replace the active settings instance used by shared test descriptors.
        /// </summary>
        /// <param name="settings">Settings to use for subsequent suite creation.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="settings"/> is null.</exception>
        public static void Configure(PythonSharpTestSettings settings)
        {
            _Current = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// <summary>
        /// Build a settings instance from environment variables, auto-detecting Python and pip when not
        /// explicitly supplied.  Missing values fall back to built-in defaults.
        /// </summary>
        /// <returns>Configured test settings.</returns>
        public static PythonSharpTestSettings FromEnvironment()
        {
            PythonSharpTestSettings settings = new PythonSharpTestSettings();

            string? python = Environment.GetEnvironmentVariable(_PythonExecutableEnvironmentVariable);
            settings.PythonExecutable = !String.IsNullOrWhiteSpace(python) ? python : LocatePython();

            string? pip = Environment.GetEnvironmentVariable(_PipCommandEnvironmentVariable);
            settings.PipCommand = !String.IsNullOrWhiteSpace(pip) ? pip : LocatePip();

            string? skipPython = Environment.GetEnvironmentVariable(_SkipPythonTestsEnvironmentVariable);
            if (!String.IsNullOrWhiteSpace(skipPython)) settings.SkipPythonTests = ParseBoolean(skipPython);

            string? skipVenv = Environment.GetEnvironmentVariable(_SkipVenvTestsEnvironmentVariable);
            if (!String.IsNullOrWhiteSpace(skipVenv)) settings.SkipVenvTests = ParseBoolean(skipVenv);

            string? runVenvExecution = Environment.GetEnvironmentVariable(_RunVenvExecutionTestsEnvironmentVariable);
            if (!String.IsNullOrWhiteSpace(runVenvExecution)) settings.RunVenvExecutionTests = ParseBoolean(runVenvExecution);

            string? runRequirements = Environment.GetEnvironmentVariable(_RunRequirementsTestsEnvironmentVariable);
            if (!String.IsNullOrWhiteSpace(runRequirements)) settings.RunRequirementsTests = ParseBoolean(runRequirements);

            string? verbose = Environment.GetEnvironmentVariable(_VerboseEnvironmentVariable);
            if (!String.IsNullOrWhiteSpace(verbose)) settings.Verbose = ParseBoolean(verbose);

            return settings;
        }

        #endregion

        #region Private-Methods

        private static bool ParseBoolean(string value)
        {
            if (String.Equals(value, "1", StringComparison.OrdinalIgnoreCase)) return true;
            if (String.Equals(value, "0", StringComparison.OrdinalIgnoreCase)) return false;
            if (Boolean.TryParse(value, out bool parsed)) return parsed;

            throw new ArgumentException("Unable to parse boolean value '" + value + "'.", nameof(value));
        }

        private static string? LocatePython()
        {
            string[] candidates = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? new[] { "python.exe", "python3.exe" }
                : new[] { "python3", "python" };

            return LocateOnPath(candidates);
        }

        private static string? LocatePip()
        {
            string[] candidates = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? new[] { "pip.exe", "pip3.exe" }
                : new[] { "pip3", "pip" };

            return LocateOnPath(candidates);
        }

        private static string? LocateOnPath(string[] candidateFileNames)
        {
            string? pathVariable = Environment.GetEnvironmentVariable("PATH");
            if (String.IsNullOrWhiteSpace(pathVariable)) return null;

            char separator = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ';' : ':';
            string[] directories = pathVariable.Split(separator, StringSplitOptions.RemoveEmptyEntries);

            foreach (string directory in directories)
            {
                string trimmed = directory.Trim().Trim('"');
                if (String.IsNullOrWhiteSpace(trimmed)) continue;

                foreach (string candidate in candidateFileNames)
                {
                    string fullPath;

                    try
                    {
                        fullPath = Path.Combine(trimmed, candidate);
                    }
                    catch (ArgumentException)
                    {
                        continue;
                    }

                    if (File.Exists(fullPath)) return fullPath;
                }
            }

            return null;
        }

        #endregion
    }
}
