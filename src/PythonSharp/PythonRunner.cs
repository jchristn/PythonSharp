namespace PythonSharp
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using HeyShelli;

    /// <summary>
    /// Python runner.
    /// In the Filesystem execution mode, use one instance per call.  In the Worker execution mode, keep one instance, share it between threads, and dispose it to stop its Python processes.
    /// </summary>
    public class PythonRunner : IDisposable
    {
        #region Public-Members

        /// <summary>
        /// Logging settings.
        /// </summary>
        public LoggingSettings Logging
        {
            get
            {
                return _Logging;
            }
            set
            {
                if (value == null) throw new ArgumentNullException(nameof(Logging));
                _Logging = value;
            }
        }

        /// <summary>
        /// Python environment.
        /// </summary>
        public PythonEnvironment PythonEnvironment
        {
            get
            {
                return _PythonEnvironment;
            }
            set
            {
                if (value == null) throw new ArgumentNullException(nameof(PythonEnvironment));
                _PythonEnvironment = value;
            }
        }

        /// <summary>
        /// Version of the Python interpreter, for example 3.14.8.  Null until a worker has started.
        /// </summary>
        public string InterpreterVersion
        {
            get
            {
                return _Pool?.InterpreterVersion;
            }
        }

        #endregion

        #region Private-Members

        private LoggingSettings _Logging = new LoggingSettings();
        private PythonEnvironment _PythonEnvironment = new PythonEnvironment();
        private static readonly object _VirtualEnvironmentLock = new object();
        private readonly object _PoolLock = new object();
        private PythonWorkerPool _Pool = null;
        private string _VerifiedExecutable = null;
        private bool _Disposed = false;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        public PythonRunner(PythonEnvironment env)
        {
            if (env == null) throw new ArgumentNullException(nameof(env));

            _PythonEnvironment = env;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Initialize the virtual environment specified in the PythonEnvironment object.
        /// </summary>
        /// <exception cref="FileNotFoundException">The requirements file does not exist.</exception>
        /// <exception cref="InvalidOperationException">The virtual environment could not be created, a package could not be installed, or no Python executable was found.</exception>
        public void InitializeVirtualEnvironment()
        {
            if (String.IsNullOrEmpty(_PythonEnvironment.VirtualEnvironmentPath))
            {
                Log(Severity.Debug, "no virtual environment path specified in python environment");
                return;
            }

            lock (_VirtualEnvironmentLock) CreateVirtualEnvironment();
        }

        /// <summary>
        /// Run a Python script.
        /// </summary>
        /// <param name="scriptFile">Script file.</param>
        /// <param name="inputData">Input data.</param>
        /// <param name="contentType">Content type.</param>
        /// <returns>PythonResult.</returns>
        /// <exception cref="ArgumentNullException">The script file or content type is null or empty.</exception>
        /// <exception cref="FileNotFoundException">The script file does not exist.</exception>
        /// <exception cref="InvalidOperationException">The script file is empty, no Python executable was found, it could not be started, or the virtual environment could not be set up.</exception>
        public PythonResult RunScript(string scriptFile, string inputData, string contentType = "application/json")
        {
            if (String.IsNullOrEmpty(scriptFile)) throw new ArgumentNullException(nameof(scriptFile));
            if (String.IsNullOrEmpty(contentType)) throw new ArgumentNullException(nameof(contentType));
            scriptFile = scriptFile.Replace("\\", "/");
            
            if (inputData == null) inputData = "";

            if (_PythonEnvironment.ExecutionMode == ExecutionModeEnum.Worker)
                return RunScriptAsync(scriptFile, inputData, contentType).GetAwaiter().GetResult();

            if (_Disposed) throw new ObjectDisposedException(nameof(PythonRunner));

            #region Process

            switch (_PythonEnvironment.ExecutionMode)
            {
                case ExecutionModeEnum.Filesystem:
                    return RunScriptFile(scriptFile, inputData, contentType);
                default:
                    throw new ArgumentException("Unknown execution mode '" + _PythonEnvironment.ExecutionMode.ToString() + "'.");
            }

            #endregion
        }

        /// <summary>
        /// Run a Python script.
        /// Canceling stops waiting for the result.  A script that has already started runs to its end, or until the time limit in the Worker execution mode.
        /// </summary>
        /// <param name="scriptFile">Script file.</param>
        /// <param name="inputData">Input data.</param>
        /// <param name="contentType">Content type.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>PythonResult.  A script that fails or exceeds the time limit gives a result with Success set to false.</returns>
        /// <exception cref="ArgumentNullException">The script file or content type is null or empty.</exception>
        /// <exception cref="FileNotFoundException">The script file does not exist.</exception>
        /// <exception cref="InvalidOperationException">The script file is empty, no Python executable was found, it could not be started, or the virtual environment could not be set up.</exception>
        /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
        public async Task<PythonResult> RunScriptAsync(string scriptFile, string inputData, string contentType = "application/json", CancellationToken token = default)
        {
            if (String.IsNullOrEmpty(scriptFile)) throw new ArgumentNullException(nameof(scriptFile));
            if (String.IsNullOrEmpty(contentType)) throw new ArgumentNullException(nameof(contentType));
            token.ThrowIfCancellationRequested();

            if (_PythonEnvironment.ExecutionMode != ExecutionModeEnum.Worker)
                return await Task.Run(() => RunScript(scriptFile, inputData, contentType), token).WaitAsync(token).ConfigureAwait(false);

            string script = ResolveScript(scriptFile);
            PythonWorkerPool pool = await GetPoolAsync(token).ConfigureAwait(false);
            return await pool.ExecuteAsync(script, inputData ?? "", true, token).ConfigureAwait(false);
        }

        /// <summary>
        /// Start every worker, so that the first calls do not wait for Python to start.  Calling this method is optional.
        /// Applies to the Worker execution mode, and does nothing in others.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>Task.</returns>
        /// <exception cref="InvalidOperationException">No Python executable was found, it could not be started, or the virtual environment could not be set up.</exception>
        /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
        public async Task StartAsync(CancellationToken token = default)
        {
            if (_PythonEnvironment.ExecutionMode != ExecutionModeEnum.Worker) return;

            PythonWorkerPool pool = await GetPoolAsync(token).ConfigureAwait(false);
            await pool.StartAsync(token).ConfigureAwait(false);
        }

        /// <summary>
        /// Load a script without calling its process function, to find out whether it can run.  Statements at the top level of the script are executed.
        /// Applies to the Worker execution mode.
        /// </summary>
        /// <param name="scriptFile">Script file.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>PythonResult.  Success is true if the script loaded and defines a process function, and ErrorOutput has the reason if not.</returns>
        /// <exception cref="ArgumentNullException">The script file is null or empty.</exception>
        /// <exception cref="FileNotFoundException">The script file does not exist.</exception>
        /// <exception cref="InvalidOperationException">The execution mode is not Worker, the script file is empty, no Python executable was found, it could not be started, or the virtual environment could not be set up.</exception>
        /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
        public async Task<PythonResult> LoadScriptAsync(string scriptFile, CancellationToken token = default)
        {
            if (String.IsNullOrEmpty(scriptFile)) throw new ArgumentNullException(nameof(scriptFile));
            if (_PythonEnvironment.ExecutionMode != ExecutionModeEnum.Worker)
                throw new InvalidOperationException("Scripts can only be loaded in the Worker execution mode.");

            string script = ResolveScript(scriptFile);
            PythonWorkerPool pool = await GetPoolAsync(token).ConfigureAwait(false);
            return await pool.ExecuteAsync(script, "", false, token).ConfigureAwait(false);
        }

        /// <summary>
        /// Stop the Python processes started in the Worker execution mode.  Scripts that are running are stopped.
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Dispose.
        /// </summary>
        /// <param name="disposing">Disposing.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (_Disposed) return;

            lock (_PoolLock)
            {
                _Disposed = true;
                if (disposing) _Pool?.Dispose();
            }
        }

        #endregion

        #region Private-Methods

        private string ResolveScript(string scriptFile)
        {
            string filename = Path.GetFullPath(Path.Combine(_PythonEnvironment.ScriptPath ?? "", scriptFile.Replace("\\", "/")));
            FileInfo info = new FileInfo(filename);
            if (!info.Exists) throw new FileNotFoundException("Could not find script file '" + filename + "'.", filename);
            if (info.Length < 1) throw new InvalidOperationException("No contents found in script file '" + filename + "'.");
            return filename;
        }

        private void VerifyExecutable(string executable)
        {
            if (_VerifiedExecutable == executable) return;
            Compatibility.VerifyExecutable(executable);
            _VerifiedExecutable = executable;
        }

        private async Task<PythonWorkerPool> GetPoolAsync(CancellationToken token)
        {
            PythonWorkerPool pool = _Pool;
            if (pool != null && !_Disposed) return pool;

            // Creating a virtual environment takes seconds and blocks, so it does not run on the caller's thread.
            return await Task.Run(() => CreatePool(), token).WaitAsync(token).ConfigureAwait(false);
        }

        private PythonWorkerPool CreatePool()
        {
            lock (_PoolLock)
            {
                if (_Disposed) throw new ObjectDisposedException(nameof(PythonRunner));
                if (_Pool != null) return _Pool;

                string executable = null;

                if (String.IsNullOrEmpty(_PythonEnvironment.VirtualEnvironmentPath))
                {
                    executable = _PythonEnvironment.ResolveExecutable();
                }
                else
                {
                    InitializeVirtualEnvironment();
                    executable = _PythonEnvironment.ResolveVirtualEnvironmentExecutable();
                }

                VerifyExecutable(executable);
                _Pool = new PythonWorkerPool(_PythonEnvironment, executable, _Logging);
                return _Pool;
            }
        }

        private void CreateVirtualEnvironment()
        {
            string path = _PythonEnvironment.VirtualEnvironmentPath;
            string venvPython = _PythonEnvironment.ResolveVirtualEnvironmentExecutable();

            // This file exists until everything is installed, so an installation that failed or was interrupted is done again.
            string marker = Path.Combine(path, ".pythonsharp-incomplete");

            if (IsVirtualEnvironmentComplete(venvPython, marker))
            {
                Log(Severity.Debug, "virtual environment exists at " + path);
                return;
            }

            string requirements = _PythonEnvironment.RequirementsFile;
            if (!String.IsNullOrEmpty(requirements) && !File.Exists(requirements))
                throw new FileNotFoundException("Could not find requirements file '" + requirements + "'.", requirements);

            string executable = _PythonEnvironment.ResolveExecutable();
            VerifyExecutable(executable);
            Log(Severity.Info, "creating virtual environment at " + path);

            using (FileStream installing = OpenInstallationMarker(path, venvPython, marker))
            {
                if (installing == null)
                {
                    Log(Severity.Debug, "another process created the virtual environment at " + path);
                    return;
                }

                RunInstallation(
                    ShellQuote(executable) + " -m venv " + ShellQuote(path),
                    "The virtual environment at '" + path + "' could not be created");

                if (!File.Exists(venvPython))
                    throw new InvalidOperationException("The virtual environment at '" + path + "' could not be created: it has no interpreter.");

                if (!String.IsNullOrEmpty(requirements))
                {
                    // The virtual environment's own interpreter runs pip, so packages are installed inside of it.
                    RunInstallation(
                        ShellQuote(venvPython) + " -m pip install "
                            + (_PythonEnvironment.QuietRequirementsInstallation ? "-q " : "")
                            + "-r " + ShellQuote(requirements),
                        "The packages listed in '" + requirements + "' could not be installed");
                }
            }

            DeleteTemporaryFile(marker);
            Log(Severity.Info, "created virtual environment at " + path);
        }

        private static bool IsVirtualEnvironmentComplete(string venvPython, string marker)
        {
            return File.Exists(venvPython) && !File.Exists(marker);
        }

        private static FileStream OpenInstallationMarker(string path, string venvPython, string marker)
        {
            try
            {
                Directory.CreateDirectory(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw new InvalidOperationException("The virtual environment at '" + path + "' could not be created: " + e.Message, e);
            }

            while (true)
            {
                try
                {
                    return new FileStream(marker, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                }
                catch (UnauthorizedAccessException e)
                {
                    throw new InvalidOperationException("The virtual environment at '" + path + "' could not be created: " + e.Message, e);
                }
                catch (IOException e)
                {
                    if (IsVirtualEnvironmentComplete(venvPython, marker)) return null;
                    if (!File.Exists(marker)) throw new InvalidOperationException("The virtual environment at '" + path + "' could not be created: " + e.Message, e);

                    // Another process has the file open while it installs.
                    Thread.Sleep(200);
                }
            }
        }

        private void RunInstallation(string cmd, string failure)
        {
            StringBuilder output = new StringBuilder();
            Shelli shelli = BuildShell();
            shelli.OutputDataReceived += (string msg) => { if (msg != null) lock (output) output.Append(msg + Environment.NewLine); };
            shelli.ErrorDataReceived += (string msg) => { if (msg != null) lock (output) output.Append(msg + Environment.NewLine); };

            int result = shelli.Go(cmd);
            _Logging.LogShellCommand(cmd, result);
            if (result == 0) return;

            string reason = "";
            lock (output) reason = output.ToString().Trim();
            Log(Severity.Warn, failure);
            throw new InvalidOperationException(failure + ", exit code " + result + "." + (String.IsNullOrEmpty(reason) ? "" : "  " + reason));
        }

        private void Log(Severity sev, string msg)
        {
            if (String.IsNullOrEmpty(msg)) return;
            _Logging.Log(sev, msg);
        }

        private Shelli BuildShell()
        {
            Shelli shelli = new Shelli();

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                shelli.WindowsShell = _PythonEnvironment.ShellCommandWindows;
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                shelli.LinuxShell = _PythonEnvironment.ShellCommandLinux;
            }
            else if (
                RuntimeInformation.IsOSPlatform(OSPlatform.Create("FREEBSD"))
                || RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                shelli.LinuxShell = _PythonEnvironment.ShellCommandMac;
            }
            else
            {
                throw new PlatformNotSupportedException("Unable to determine operating system.");
            }

            return shelli;
        }

        private string ShellQuote(string path)
        {
            if (String.IsNullOrEmpty(path)) return path;

            path = Path.GetFullPath(path);

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return "\"" + path + "\"";
            return "'" + path.Replace("'", "'\\''") + "'";
        }

        private string BuildActivateCommand()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return ShellQuote(Path.Combine(_PythonEnvironment.VirtualEnvironmentPath, "Scripts", "activate"));

            return "source " + ShellQuote(Path.Combine(_PythonEnvironment.VirtualEnvironmentPath, "bin", "activate"));
        }

        private PythonResult RunScriptFile(string scriptFile, string inputData, string contentType)
        { 
            #region Initialize-Shell

            Shelli shelli = BuildShell();

            StringBuilder sbOutput = new StringBuilder();
            StringBuilder sbError = new StringBuilder();

            // A null message marks the end of the output, and is not a line of it.
            shelli.OutputDataReceived += (string msg) => { if (msg != null) sbOutput.Append(msg + Environment.NewLine); };
            shelli.ErrorDataReceived += (string msg) => { if (msg != null) sbError.Append(msg + Environment.NewLine); };

            #endregion

            #region Build-Full-Script

            string guid = Guid.NewGuid().ToString();
            _Logging.Log(Severity.Debug, "executing script using GUID " + guid);

            string userScriptFilename = ResolveScript(scriptFile);
            if (!String.IsNullOrEmpty(_PythonEnvironment.VirtualEnvironmentPath)) InitializeVirtualEnvironment();
            string[] userScriptLines = File.ReadAllLines(userScriptFilename);
            if (userScriptLines == null || userScriptLines.Length < 1)
            {
                _Logging.Log(Severity.Warn, "no contents found in script file " + userScriptFilename);
                throw new InvalidOperationException("No contents found in script file '" + userScriptFilename + "'.");
            }

            string workingDirectory = Path.GetFullPath(String.IsNullOrEmpty(_PythonEnvironment.ScriptPath) ? "." : _PythonEnvironment.ScriptPath);
            string masterScriptFilename = Path.Combine(workingDirectory, guid + ".py");
            string masterScriptInputFilename = Path.Combine(workingDirectory, guid + ".req");
            string masterScriptResultFilename = Path.Combine(workingDirectory, guid + ".resp");

            string masterScript =
                "import json" + Environment.NewLine
                + "import os" + Environment.NewLine
                + "_base_path = os.path.splitext(os.path.abspath(__file__))[0]" + Environment.NewLine
                + Environment.NewLine
                + "# Begin user code" + Environment.NewLine
                + Environment.NewLine;

            foreach (string line in userScriptLines)
                masterScript += line + Environment.NewLine;

            masterScript +=
                Environment.NewLine
                + "# End user code" + Environment.NewLine
                + Environment.NewLine
                + "with open(_base_path + '.req', 'r', encoding='utf-8') as _in_file:" + Environment.NewLine
                + "    _req_obj = json.loads(_in_file.read())" + Environment.NewLine
                + "_resp_obj  = process(_req_obj)" + Environment.NewLine
                + "with open(_base_path + '.resp', 'w', encoding='utf-8') as _out_file:" + Environment.NewLine
                + "    _out_file.write(json.dumps(_resp_obj))" + Environment.NewLine;

            if (_PythonEnvironment.DisplayFullScript)
                _Logging.Log(Severity.Debug, "executing master script:" + Environment.NewLine + masterScript);

            #endregion

            #region Execute

            List<string> cmdEntriesList = new List<string>();
            
            string executable = null;

            if (!String.IsNullOrEmpty(_PythonEnvironment.VirtualEnvironmentPath))
            {
                executable = _PythonEnvironment.ResolveVirtualEnvironmentExecutable();
                cmdEntriesList.Add(BuildActivateCommand());
            }
            else
            {
                executable = _PythonEnvironment.ResolveExecutable();
            }

            VerifyExecutable(executable);

            if (_PythonEnvironment.DisplayPipPackages)
                cmdEntriesList.Add(ShellQuote(executable) + " -m pip list");

            // On Windows, cd changes the drive only with /d.
            cmdEntriesList.Add((RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "cd /d " : "cd ") + ShellQuote(workingDirectory));
            cmdEntriesList.Add(ShellQuote(executable) + " " + ShellQuote(masterScriptFilename));

            // Every command must succeed for the next to run, so the exit code is the script's.
            string cmd = String.Join(" && ", cmdEntriesList);

            PythonResult result = new PythonResult();

            try
            {
                // Input is handed over as a file, never as part of the generated source, so its content
                // cannot change what the script does.
                File.WriteAllBytes(masterScriptInputFilename, Encoding.UTF8.GetBytes(inputData));
                File.WriteAllBytes(masterScriptFilename, Encoding.UTF8.GetBytes(masterScript));
                _Logging.Log(Severity.Debug, "wrote master script to " + masterScriptFilename);

                _Logging.LogShellCommand(cmd);

                result.Result = shelli.Go(cmd);
                
                if (result.Result == 0) result.Success = true;
                else result.Success = false;

                result.ConsoleOutput = sbOutput.ToString();
                result.ErrorOutput = sbError.ToString();

                if (result.Success && !File.Exists(masterScriptResultFilename))
                {
                    result.Success = false;
                    result.Result = -1;
                    result.Exception = new InvalidOperationException("The process ended before the script returned a value.");
                    if (String.IsNullOrEmpty(result.ErrorOutput)) result.ErrorOutput = result.Exception.Message;
                }
                else if (!result.Success && String.IsNullOrEmpty(result.ErrorOutput))
                {
                    result.ErrorOutput = "The process ended with exit code " + result.Result + ".";
                }

                if (File.Exists(masterScriptResultFilename))
                {
                    _Logging.Log(Severity.Debug, "reading result from " + masterScriptResultFilename);
                    result.Data = File.ReadAllText(masterScriptResultFilename);
                }

                return result;
            }
            catch (Exception e)
            {
                _Logging.Log(Severity.Warn, "exception encountered in script execution: " + Environment.NewLine + e.ToString());

                result.Success = false;
                result.Exception = e;
                result.ConsoleOutput = sbOutput.ToString();
                result.ErrorOutput = sbError.ToString();

                return result;
            }
            finally
            {
                DeleteTemporaryFile(masterScriptFilename);
                DeleteTemporaryFile(masterScriptInputFilename);
                DeleteTemporaryFile(masterScriptResultFilename);
            }

            #endregion
        }

        private void DeleteTemporaryFile(string filename)
        {
            try
            {
                if (File.Exists(filename)) File.Delete(filename);
            }
            catch (IOException e)
            {
                _Logging.Log(Severity.Warn, "unable to delete temporary file " + filename + ": " + e.Message);
            }
        }

        #endregion
    }
}
