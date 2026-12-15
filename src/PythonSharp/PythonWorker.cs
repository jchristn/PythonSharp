namespace PythonSharp
{
    using System;
    using System.Buffers;
    using System.Buffers.Binary;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.IO;
    using System.Reflection;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// One Python process that runs one script at a time.  The pool makes sure that calls do not overlap.
    /// </summary>
    internal sealed class PythonWorker : IDisposable
    {
        #region Public-Members

        internal Guid GUID { get; } = Guid.NewGuid();

        internal bool HasExited
        {
            get
            {
                try
                {
                    return _Stopped || _Process.HasExited;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            }
        }

        internal string ErrorOutput
        {
            get
            {
                lock (_ErrorOutput) return _ErrorOutput.ToString();
            }
        }

        #endregion

        #region Private-Members

        private const int _MaxErrorOutput = 65536;
        private static readonly string _Bootstrap = LoadBootstrap();

        private readonly LoggingSettings _Logging;
        private readonly Process _Process = new Process();
        private readonly StringBuilder _ErrorOutput = new StringBuilder();
        private Stream _Input = null;
        private Stream _Output = null;
        private volatile bool _Stopped = false;
        private int _Disposed = 0;

        #endregion

        #region Constructors-and-Factories

        internal PythonWorker(PythonEnvironment environment, string executable, LoggingSettings logging)
        {
            _Logging = logging;

            ProcessStartInfo info = new ProcessStartInfo(executable);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardInput = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardErrorEncoding = new UTF8Encoding(false);
            info.WorkingDirectory = String.IsNullOrEmpty(environment.ScriptPath) ? Directory.GetCurrentDirectory() : environment.ScriptPath;
            Compatibility.SetArguments(info, "-c", _Bootstrap);

            if (!String.IsNullOrEmpty(environment.VirtualEnvironmentPath))
            {
                // What the activate script does, so that commands a script runs also use the virtual environment.
                info.Environment["VIRTUAL_ENV"] = environment.VirtualEnvironmentPath;
                info.Environment["PATH"] = Path.GetDirectoryName(executable) + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
                info.Environment.Remove("PYTHONHOME");
            }

            foreach (KeyValuePair<string, string> variable in environment.EnvironmentVariables)
            {
                if (variable.Value == null) info.Environment.Remove(variable.Key);
                else info.Environment[variable.Key] = variable.Value;
            }

            _Process.StartInfo = info;
        }

        #endregion

        #region Internal-Methods

        internal async Task<string> StartAsync(int timeoutMs)
        {
            try
            {
                _Process.Start();
            }
            catch (Win32Exception e)
            {
                throw new InvalidOperationException("Unable to start '" + _Process.StartInfo.FileName + "': " + e.Message, e);
            }

            _Input = _Process.StandardInput.BaseStream;
            _Output = _Process.StandardOutput.BaseStream;
            _Process.ErrorDataReceived += ErrorDataReceived;
            _Process.BeginErrorReadLine();

            string version = null;

            await RunLimitedAsync(async () =>
            {
                byte[] header = await ReadFrameAsync().ConfigureAwait(false);
                await ReadFrameAsync().ConfigureAwait(false);
                using (JsonDocument document = JsonDocument.Parse(header)) version = document.RootElement.GetProperty("version").GetString();
            }, timeoutMs).ConfigureAwait(false);

            _Logging.Log(Severity.Debug, "started worker process " + _Process.Id + " using Python " + version);
            return version;
        }

        internal async Task<PythonResult> ExecuteAsync(string script, string inputData, bool execute, bool reload, int timeoutMs)
        {
            lock (_ErrorOutput) _ErrorOutput.Clear();

            PythonResult result = new PythonResult();

            await RunLimitedAsync(async () =>
            {
                await WriteRequestAsync(script, inputData, execute, reload).ConfigureAwait(false);

                byte[] header = await ReadFrameAsync().ConfigureAwait(false);
                byte[] data = await ReadFrameAsync().ConfigureAwait(false);

                using (JsonDocument document = JsonDocument.Parse(header))
                {
                    result.Success = document.RootElement.GetProperty("success").GetBoolean();
                    result.ConsoleOutput = document.RootElement.GetProperty("output").GetString();
                    result.ErrorOutput = document.RootElement.GetProperty("error").GetString();
                }

                result.Result = result.Success ? 0 : 1;
                if (result.Success && execute) result.Data = Encoding.UTF8.GetString(data);
            }, timeoutMs).ConfigureAwait(false);

            if (_Logging.LogConsoleOutput && !String.IsNullOrEmpty(result.ConsoleOutput)) _Logging.Log(Severity.Debug, "console output: " + result.ConsoleOutput);
            if (_Logging.LogErrorOutput && !String.IsNullOrEmpty(result.ErrorOutput)) _Logging.Log(Severity.Debug, "error output: " + result.ErrorOutput);
            return result;
        }

        /// <summary>
        /// Dispose.
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _Disposed, 1) == 1) return;
            Kill();
            _Process.Dispose();
        }

        #endregion

        #region Private-Methods

        private static string LoadBootstrap()
        {
            using (Stream stream = typeof(PythonWorker).Assembly.GetManifestResourceStream("PythonSharp.worker.py"))
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd().Replace("\r\n", "\n");
            }
        }

        private async Task RunLimitedAsync(Func<Task> exchange, int timeoutMs)
        {
            // Reading a pipe cannot be canceled on every platform.  Stopping the process ends the read on all of them.
            using (CancellationTokenSource limit = new CancellationTokenSource(timeoutMs))
            using (limit.Token.Register(Kill))
            {
                try
                {
                    await exchange().ConfigureAwait(false);
                }
                catch (Exception e) when (limit.IsCancellationRequested)
                {
                    throw new TimeoutException("The time limit was reached.", e);
                }
                catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is JsonException)
                {
                    throw new InvalidOperationException("The Python process ended unexpectedly" + await DescribeExitAsync().ConfigureAwait(false) + ".", e);
                }
            }
        }

        private async Task<string> DescribeExitAsync()
        {
            try
            {
                // Also waits for the remaining error output, which a process the script left behind can hold open.
                using (CancellationTokenSource limit = new CancellationTokenSource(1000))
                    await _Process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }

            try
            {
                return " with exit code " + _Process.ExitCode;
            }
            catch (InvalidOperationException)
            {
                return "";
            }
        }

        private async Task WriteRequestAsync(string script, string inputData, bool execute, bool reload)
        {
            byte[] header = null;

            using (MemoryStream stream = new MemoryStream())
            {
                using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
                {
                    writer.WriteStartObject();
                    writer.WriteString("script", script);
                    writer.WriteBoolean("execute", execute);
                    writer.WriteBoolean("reload", reload);
                    writer.WriteEndObject();
                }

                header = stream.ToArray();
            }

            int dataLength = Encoding.UTF8.GetByteCount(inputData);
            byte[] message = ArrayPool<byte>.Shared.Rent(checked(8 + header.Length + dataLength));

            try
            {
                BinaryPrimitives.WriteInt32BigEndian(message, header.Length);
                header.CopyTo(message, 4);
                int offset = 4 + header.Length;
                BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(offset), dataLength);
                Encoding.UTF8.GetBytes(inputData, 0, inputData.Length, message, offset + 4);

                await _Input.WriteAsync(message, 0, offset + 4 + dataLength).ConfigureAwait(false);
                await _Input.FlushAsync().ConfigureAwait(false);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(message, true);
            }
        }

        private async Task<byte[]> ReadFrameAsync()
        {
            byte[] length = new byte[4];
            await Compatibility.ReadFullyAsync(_Output, length).ConfigureAwait(false);
            int count = BinaryPrimitives.ReadInt32BigEndian(length);
            if (count < 0) throw new IOException("The Python process sent a message that is too large.");

            byte[] data = new byte[count];
            await Compatibility.ReadFullyAsync(_Output, data).ConfigureAwait(false);
            return data;
        }

        private void ErrorDataReceived(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;

            lock (_ErrorOutput)
            {
                if (_ErrorOutput.Length < _MaxErrorOutput) _ErrorOutput.Append(e.Data).Append(Environment.NewLine);
            }

            if (_Logging.LogErrorOutput) _Logging.Log(Severity.Debug, "process output: " + e.Data);
        }

        private void Kill()
        {
            // The time limit can be reached just as a call finishes.  The call keeps its result, and the process is not used again.
            _Stopped = true;

            try
            {
                if (!_Process.HasExited) Compatibility.KillTree(_Process);
            }
            catch (Exception e) when (e is InvalidOperationException || e is Win32Exception || e is NotSupportedException || e is AggregateException || e is TargetInvocationException)
            {
                // Already gone, or never started.
            }
        }

        #endregion
    }
}
