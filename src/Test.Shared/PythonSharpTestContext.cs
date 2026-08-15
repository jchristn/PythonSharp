namespace Test.Shared
{
    using System;
    using System.IO;
    using System.Text;
    using System.Threading.Tasks;
    using PythonSharp;

    /// <summary>
    /// Provides an isolated, self-cleaning working directory plus helpers for constructing
    /// <see cref="PythonEnvironment"/> and <see cref="PythonRunner"/> instances against the active
    /// test settings.  Every context owns a unique temporary directory that is removed on disposal.
    /// </summary>
    public sealed class PythonSharpTestContext : IDisposable
    {
        #region Public-Members

        /// <summary>
        /// Active test settings.
        /// </summary>
        public PythonSharpTestSettings Settings { get; }

        /// <summary>
        /// Unique temporary working directory owned by this context.
        /// </summary>
        public string WorkingDirectory { get; }

        #endregion

        #region Private-Members

        private bool _Disposed = false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate a context with a fresh temporary working directory.
        /// </summary>
        /// <param name="settings">Test settings; when null the active settings are used.</param>
        public PythonSharpTestContext(PythonSharpTestSettings? settings = null)
        {
            Settings = settings ?? PythonSharpTestSettings.Current;

            WorkingDirectory = Path.Combine(
                Path.GetTempPath(),
                "pythonsharp-tests",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(WorkingDirectory);
        }

        /// <summary>
        /// Create a context, run the supplied body against it, and dispose it afterward.
        /// </summary>
        /// <param name="body">Work to perform with the context.</param>
        /// <param name="settings">Optional settings override.</param>
        /// <returns>Task.</returns>
        public static async Task RunAsync(Func<PythonSharpTestContext, Task> body, PythonSharpTestSettings? settings = null)
        {
            if (body == null) throw new ArgumentNullException(nameof(body));

            PythonSharpTestContext context = new PythonSharpTestContext(settings);

            try
            {
                await body(context).ConfigureAwait(false);
            }
            finally
            {
                context.Dispose();
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Write a script file into the working directory.
        /// </summary>
        /// <param name="fileName">Script file name (relative to the working directory).</param>
        /// <param name="contents">Script contents.</param>
        /// <returns>The script file name.</returns>
        public string WriteScript(string fileName, string contents)
        {
            if (String.IsNullOrEmpty(fileName)) throw new ArgumentNullException(nameof(fileName));
            if (contents == null) throw new ArgumentNullException(nameof(contents));

            string fullPath = Path.Combine(WorkingDirectory, fileName);
            File.WriteAllBytes(fullPath, Encoding.UTF8.GetBytes(contents));
            return fileName;
        }

        /// <summary>
        /// Return a path within the working directory without creating it.
        /// </summary>
        /// <param name="relative">Relative path segment.</param>
        /// <returns>Full path.</returns>
        public string PathIn(string relative)
        {
            if (String.IsNullOrEmpty(relative)) throw new ArgumentNullException(nameof(relative));
            return Path.Combine(WorkingDirectory, relative);
        }

        /// <summary>
        /// Build a <see cref="PythonEnvironment"/> that points at the working directory and the
        /// detected Python interpreter.
        /// </summary>
        /// <param name="scriptSubdirectory">Optional script subdirectory; defaults to the working directory.</param>
        /// <param name="virtualEnvironmentPath">Optional virtual environment path.</param>
        /// <param name="requirementsFile">Optional requirements file path.</param>
        /// <param name="setPythonExecutable">When true, assigns the detected Python interpreter (requires it to exist).</param>
        /// <param name="setPipCommand">When true, assigns the detected pip executable (requires it to exist).</param>
        /// <returns>Configured environment.</returns>
        public PythonEnvironment BuildEnvironment(
            string? scriptSubdirectory = null,
            string? virtualEnvironmentPath = null,
            string? requirementsFile = null,
            bool setPythonExecutable = true,
            bool setPipCommand = false)
        {
            PythonEnvironment env = new PythonEnvironment();

            string scriptPath = String.IsNullOrEmpty(scriptSubdirectory)
                ? WorkingDirectory
                : Path.Combine(WorkingDirectory, scriptSubdirectory);

            Directory.CreateDirectory(scriptPath);
            env.ScriptPath = scriptPath;

            if (setPythonExecutable && !String.IsNullOrWhiteSpace(Settings.PythonExecutable))
                env.PythonExecutable = Settings.PythonExecutable;

            if (setPipCommand && !String.IsNullOrWhiteSpace(Settings.PipCommand))
                env.PipCommand = Settings.PipCommand;

            if (!String.IsNullOrEmpty(virtualEnvironmentPath))
                env.VirtualEnvironmentPath = virtualEnvironmentPath;

            if (!String.IsNullOrEmpty(requirementsFile))
                env.RequirementsFile = requirementsFile;

            env.ExecutionMode = ExecutionModeEnum.Filesystem;
            env.QuietRequirementsInstallation = true;

            return env;
        }

        /// <summary>
        /// Build a <see cref="PythonRunner"/> for the supplied environment with logging tuned for test output.
        /// </summary>
        /// <param name="env">Environment to run against.</param>
        /// <returns>Configured runner.</returns>
        public PythonRunner BuildRunner(PythonEnvironment env)
        {
            if (env == null) throw new ArgumentNullException(nameof(env));

            PythonRunner runner = new PythonRunner(env);

            runner.Logging.ConsoleLogging = Settings.Verbose;
            runner.Logging.LogShellCommands = Settings.Verbose;
            runner.Logging.LogConsoleOutput = Settings.Verbose;
            runner.Logging.LogErrorOutput = Settings.Verbose;

            if (Settings.Verbose && Settings.Logger != null)
            {
                Action<string> logger = Settings.Logger;
                runner.Logging.Logger = (sev, msg) => logger(msg);
            }

            return runner;
        }

        #endregion

        #region IDisposable

        /// <summary>
        /// Remove the working directory and all of its contents.
        /// </summary>
        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;

            try
            {
                if (Directory.Exists(WorkingDirectory))
                    Directory.Delete(WorkingDirectory, true);
            }
            catch (Exception)
            {
                // Best-effort cleanup; ignore residual files locked by the OS.
            }
        }

        #endregion
    }
}
