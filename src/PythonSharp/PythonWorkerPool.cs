namespace PythonSharp
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Pool of Python processes.  Instances are thread safe.
    /// </summary>
    internal sealed class PythonWorkerPool : IDisposable
    {
        #region Public-Members

        internal string InterpreterVersion { get; private set; } = null;

        #endregion

        #region Private-Members

        private readonly PythonEnvironment _Environment;
        private readonly string _Executable;
        private readonly LoggingSettings _Logging;
        private readonly int _WorkerCount;
        private readonly int _TimeoutMs;
        private readonly SemaphoreSlim _Slots;
        private readonly ConcurrentStack<PythonWorker> _Idle = new ConcurrentStack<PythonWorker>();
        private readonly ConcurrentDictionary<Guid, PythonWorker> _Workers = new ConcurrentDictionary<Guid, PythonWorker>();
        private volatile bool _Disposed = false;

        #endregion

        #region Constructors-and-Factories

        internal PythonWorkerPool(PythonEnvironment environment, string executable, LoggingSettings logging)
        {
            _Environment = environment;
            _Executable = executable;
            _Logging = logging;
            _WorkerCount = environment.WorkerCount;
            _TimeoutMs = environment.TimeoutMs;
            _Slots = new SemaphoreSlim(_WorkerCount, _WorkerCount);
        }

        #endregion

        #region Internal-Methods

        internal async Task StartAsync(CancellationToken token)
        {
            List<Task<string>> starts = new List<Task<string>>();
            for (int i = _Workers.Count; i < _WorkerCount; i++) starts.Add(StartIdleWorkerAsync());

            string[] errors = await Task.WhenAll(starts).WaitAsync(token).ConfigureAwait(false);
            foreach (string error in errors)
                if (error != null) throw new InvalidOperationException("Unable to start Python using '" + _Executable + "': " + error);
        }

        internal async Task<PythonResult> ExecuteAsync(string script, string inputData, bool execute, CancellationToken token)
        {
            if (_Disposed) throw new ObjectDisposedException(typeof(PythonRunner).FullName);

            Stopwatch stopwatch = Stopwatch.StartNew();

            if (!await _Slots.WaitAsync(_TimeoutMs > 0 ? _TimeoutMs : Timeout.Infinite, token).ConfigureAwait(false))
            {
                return Failure(
                    new TimeoutException("No Python worker became available within " + _TimeoutMs + " ms.  All " + _WorkerCount + " are busy."),
                    null);
            }

            // Canceling abandons the result, not the script: stopping the worker each time a caller goes away would
            // make every canceled call cost a process start.  The slot is returned when the script is done.
            return await ExecuteInSlotAsync(script, inputData, execute, stopwatch).WaitAsync(token).ConfigureAwait(false);
        }

        /// <summary>
        /// Dispose.
        /// </summary>
        public void Dispose()
        {
            _Disposed = true;
            foreach (PythonWorker worker in _Workers.Values) Remove(worker);
        }

        #endregion

        #region Private-Methods

        private async Task<string> StartIdleWorkerAsync()
        {
            await _Slots.WaitAsync().ConfigureAwait(false);

            try
            {
                PythonWorker worker = await CreateWorkerAsync(RemainingMs(Stopwatch.StartNew())).ConfigureAwait(false);
                Return(worker);
                return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
            finally
            {
                _Slots.Release();
            }
        }

        private async Task<PythonResult> ExecuteInSlotAsync(string script, string inputData, bool execute, Stopwatch stopwatch)
        {
            PythonWorker worker = null;

            try
            {
                while (_Idle.TryPop(out worker) && worker.HasExited) Remove(worker);
                if (worker == null || worker.HasExited) worker = await CreateWorkerAsync(RemainingMs(stopwatch)).ConfigureAwait(false);

                PythonResult result = await worker.ExecuteAsync(script, inputData, execute, _Environment.ReloadOnChange, RemainingMs(stopwatch)).ConfigureAwait(false);
                Return(worker);
                return result;
            }
            catch (Exception e)
            {
                Exception reported = e is TimeoutException
                    ? new TimeoutException("Script '" + script + "' did not finish within " + _TimeoutMs + " ms.")
                    : e;

                _Logging.Log(Severity.Warn, "exception encountered in script execution: " + reported.Message);
                string errorOutput = worker?.ErrorOutput;
                if (worker != null) Remove(worker);
                return Failure(reported, errorOutput);
            }
            finally
            {
                _Slots.Release();
            }
        }

        private async Task<PythonWorker> CreateWorkerAsync(int timeoutMs)
        {
            PythonWorker worker = new PythonWorker(_Environment, _Executable, _Logging);
            _Workers[worker.GUID] = worker;

            try
            {
                InterpreterVersion = await worker.StartAsync(timeoutMs).ConfigureAwait(false);
                if (_Disposed) throw new ObjectDisposedException(typeof(PythonRunner).FullName);
                return worker;
            }
            catch
            {
                Remove(worker);
                throw;
            }
        }

        private void Return(PythonWorker worker)
        {
            _Idle.Push(worker);
            if (_Disposed) Remove(worker);
        }

        private void Remove(PythonWorker worker)
        {
            _Workers.TryRemove(worker.GUID, out _);
            worker.Dispose();
        }

        private int RemainingMs(Stopwatch stopwatch)
        {
            if (_TimeoutMs < 1) return Timeout.Infinite;
            return (int)Math.Max(1, _TimeoutMs - stopwatch.ElapsedMilliseconds);
        }

        private static PythonResult Failure(Exception e, string errorOutput)
        {
            PythonResult result = new PythonResult();
            result.Success = false;
            result.Result = -1;
            result.Exception = e;
            result.ConsoleOutput = "";
            result.ErrorOutput = String.IsNullOrEmpty(errorOutput) ? e.Message : errorOutput;
            return result;
        }

        #endregion
    }
}
