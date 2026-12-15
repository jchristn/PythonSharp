namespace PythonSharp
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.InteropServices;

    /// <summary>
    /// Python environment.
    /// </summary>
    public class PythonEnvironment
    {
        #region Public-Members

        /// <summary>
        /// Provide the full path to the Python executable.  Provide a full path and filename.
        /// When a virtual environment is specified, this executable creates it, and scripts run with the interpreter inside of the virtual environment.
        /// When null (the default), the first python3 or python found in the PATH environment variable is used.
        /// </summary>
        public string PythonExecutable
        {
            get
            {
                return _PythonExecutable;
            }
            set
            {
                if (String.IsNullOrEmpty(value)) throw new ArgumentNullException(nameof(PythonExecutable));
                value = Path.GetFullPath(value);
                if (!File.Exists(value)) throw new FileNotFoundException("The specified Python executable '" + value + "' was not found.");

                _PythonExecutable = value;
            }
        }

        /// <summary>
        /// Provide the full path to the pip executable.  Provide a full path and filename.
        /// This value is retained for compatibility and is not used: pip runs as a module of the interpreter that runs the script.
        /// </summary>
        public string PipCommand
        {
            get
            {
                return _PipCommand;
            }
            set
            {
                if (String.IsNullOrEmpty(value)) throw new ArgumentNullException(nameof(PipCommand));
                value = Path.GetFullPath(value);
                if (!File.Exists(value)) throw new FileNotFoundException("The specified pip executable '" + value + "' was not found.");

                _PipCommand = value;
            }
        }

        /// <summary>
        /// Script path.
        /// </summary>
        public string ScriptPath
        {
            get
            {
                return _ScriptPath;
            }
            set
            {
                if (!String.IsNullOrEmpty(value)) value = Path.GetFullPath(value);
                else value = "";

                _ScriptPath = value;
            }
        }

        /// <summary>
        /// Virtual environment path.
        /// </summary>
        public string VirtualEnvironmentPath
        {
            get
            {
                return _VirtualEnvironmentPath;
            }
            set
            {
                if (!String.IsNullOrEmpty(value)) value = Path.GetFullPath(value);
                else value = "";

                _VirtualEnvironmentPath = value;
            }
        }

        /// <summary>
        /// Requirements file, installed when the virtual environment is created.  It has no effect without a virtual environment.
        /// </summary>
        public string RequirementsFile
        {
            get
            {
                return _RequirementsFile;
            }
            set
            {
                if (!String.IsNullOrEmpty(value)) value = Path.GetFullPath(value);
                else value = "";

                _RequirementsFile = value;
            }
        }

        /// <summary>
        /// Separator character for path environment variables.
        /// </summary>
        public string PathSeparator
        {
            get
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return ";";
                else return ":";
            }
        }

        /// <summary>
        /// Separator character for directory paths. 
        /// </summary>
        public string DirectorySeparator
        {
            get
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return "\\";
                else return "/";
            }
        }

        /// <summary>
        /// Shell command for Windows environments.  Default is cmd.exe.
        /// </summary>
        public string ShellCommandWindows
        {
            get
            {
                return _ShellCommandWindows;
            }
            set
            {
                if (String.IsNullOrEmpty(value)) throw new ArgumentNullException(nameof(ShellCommandWindows));
                _ShellCommandWindows = value;
            }
        }

        /// <summary>
        /// Shell command for Linux environments.  Default is bash.
        /// </summary>
        public string ShellCommandLinux
        {
            get
            {
                return _ShellCommandLinux;
            }
            set
            {
                if (String.IsNullOrEmpty(value)) throw new ArgumentNullException(nameof(ShellCommandLinux));
                _ShellCommandLinux = value;
            }
        }

        /// <summary>
        /// Shell command for Mac environments.  Default is bash.
        /// </summary>
        public string ShellCommandMac
        {
            get
            {
                return _ShellCommandMac;
            }
            set
            {
                if (String.IsNullOrEmpty(value)) throw new ArgumentNullException(nameof(ShellCommandMac));
                _ShellCommandMac = value;
            }
        }

        /// <summary>
        /// Boolean indicating whether or not requirements installation via pip should be configured as quiet.
        /// </summary>
        public bool QuietRequirementsInstallation { get; set; } = true;

        /// <summary>
        /// Execution mode.  Default is Filesystem.
        /// </summary>
        public ExecutionModeEnum ExecutionMode { get; set; } = ExecutionModeEnum.Filesystem;

        /// <summary>
        /// Number of Python processes to keep running, which is also the number of scripts that can run at the same time.  Further calls wait.
        /// Applies to the Worker execution mode.  Default is 4, minimum is 1, maximum is 256.
        /// </summary>
        public int WorkerCount
        {
            get
            {
                return _WorkerCount;
            }
            set
            {
                if (value < 1 || value > 256) throw new ArgumentOutOfRangeException(nameof(WorkerCount));
                _WorkerCount = value;
            }
        }

        /// <summary>
        /// Maximum time in milliseconds for a call, including the time spent waiting for a free worker.  A script that is still running is stopped, along with its worker.
        /// Applies to the Worker execution mode.  Default is 30000.  Use 0 for no limit.
        /// </summary>
        public int TimeoutMs
        {
            get
            {
                return _TimeoutMs;
            }
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(TimeoutMs));
                _TimeoutMs = value;
            }
        }

        /// <summary>
        /// Boolean indicating whether or not a script is loaded again when its file changes.  Modules imported by the script are not checked.
        /// Applies to the Worker execution mode.  Default is true.
        /// </summary>
        public bool ReloadOnChange { get; set; } = true;

        /// <summary>
        /// Environment variables to set for Python, in addition to those of the current process.  A null value removes a variable.
        /// Applies to the Worker execution mode.
        /// </summary>
        public Dictionary<string, string> EnvironmentVariables
        {
            get
            {
                return _EnvironmentVariables;
            }
            set
            {
                if (value == null) value = new Dictionary<string, string>();
                _EnvironmentVariables = value;
            }
        }

        /// <summary>
        /// Boolean indicating whether or not pip packages should be output to the console before running.
        /// </summary>
        public bool DisplayPipPackages { get; set; } = false;

        /// <summary>
        /// Boolean indicating whether or not the generated full script should be output to the console before running.
        /// </summary>
        public bool DisplayFullScript { get; set; } = false;

        #endregion

        #region Private-Members

        private string _PythonExecutable = null;
        private string _PipCommand = "pip";
        private string _ScriptPath = null;
        private string _VirtualEnvironmentPath = null;
        private string _RequirementsFile = null;
        private string _ShellCommandWindows = "cmd.exe";
        private string _ShellCommandLinux = "bash";
        private string _ShellCommandMac = "bash";
        private int _WorkerCount = 4;
        private int _TimeoutMs = 30000;
        private Dictionary<string, string> _EnvironmentVariables = new Dictionary<string, string>();

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        public PythonEnvironment()
        {

        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Find the Python executable in the PATH environment variable.
        /// </summary>
        /// <returns>Full path and filename of the first python3 or python found, or null if there is none.</returns>
        public static string FindPythonExecutable()
        {
            string path = Environment.GetEnvironmentVariable("PATH");
            if (String.IsNullOrEmpty(path)) return null;

            string[] names = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? new string[] { "python.exe", "python3.exe" }
                : new string[] { "python3", "python" };

            foreach (string directory in path.Split(new char[] { Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (string name in names)
                {
                    string candidate = Path.Combine(directory.Trim().Trim('"'), name);
                    if (File.Exists(candidate)) return Path.GetFullPath(candidate);
                }
            }

            return null;
        }

        #endregion

        #region Internal-Methods

        internal string ResolveExecutable()
        {
            string executable = _PythonExecutable ?? FindPythonExecutable();
            if (String.IsNullOrEmpty(executable))
                throw new InvalidOperationException("No Python executable is configured, and neither python3 nor python was found in the PATH environment variable.");

            return executable;
        }

        internal string ResolveVirtualEnvironmentExecutable()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return Path.Combine(_VirtualEnvironmentPath, "Scripts", "python.exe");

            return Path.Combine(_VirtualEnvironmentPath, "bin", "python");
        }

        #endregion

        #region Private-Methods

        #endregion
    }
}
