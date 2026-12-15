namespace PythonSharp
{
    using System;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.IO;
    using System.Reflection;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// What the library needs of newer versions of .NET that .NET Standard does not have.
    /// </summary>
    internal static class Compatibility
    {
        #region Public-Members

        #endregion

        #region Private-Members

#if NETSTANDARD
        private static readonly MethodInfo _KillTree = typeof(Process).GetMethod("Kill", new Type[] { typeof(bool) });
#endif

        #endregion

        #region Internal-Methods

        internal static void SetArguments(ProcessStartInfo info, params string[] arguments)
        {
#if NETSTANDARD2_0
            StringBuilder line = new StringBuilder();
            foreach (string argument in arguments) AppendArgument(line, argument);
            info.Arguments = line.ToString();
#else
            foreach (string argument in arguments) info.ArgumentList.Add(argument);
#endif
        }

        /// <summary>
        /// Check that an executable starts, so that a wrong one is reported as that and not as an error in a script.
        /// </summary>
        /// <param name="executable">Path to the executable.</param>
        internal static void VerifyExecutable(string executable)
        {
            const int limitMs = 30000;

            ProcessStartInfo info = new ProcessStartInfo(executable, "--version");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;

            try
            {
                using (Process process = Process.Start(info))
                {
                    Task<string> output = process.StandardOutput.ReadToEndAsync();
                    Task<string> error = process.StandardError.ReadToEndAsync();

                    if (!process.WaitForExit(limitMs))
                    {
                        KillTree(process);
                        throw new InvalidOperationException("'" + executable + " --version' did not finish within " + limitMs + " ms.");
                    }

                    if (process.ExitCode != 0)
                    {
                        string reason = (output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult()).Trim();
                        throw new InvalidOperationException("'" + executable + " --version' ended with exit code " + process.ExitCode + ".  " + reason);
                    }
                }
            }
            catch (Win32Exception e)
            {
                throw new InvalidOperationException("Unable to start '" + executable + "': " + e.Message, e);
            }
        }

        internal static void KillTree(Process process)
        {
#if NETSTANDARD
            if (_KillTree != null)
            {
                _KillTree.Invoke(process, new object[] { true });
                return;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                // .NET Framework stops only the process itself.
                ProcessStartInfo info = new ProcessStartInfo("taskkill", "/PID " + process.Id + " /T /F");
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                using (Process taskkill = Process.Start(info)) taskkill.WaitForExit(5000);
            }

            if (!process.HasExited) process.Kill();
#else
            process.Kill(true);
#endif
        }

        internal static async Task ReadFullyAsync(Stream stream, byte[] buffer)
        {
            int offset = 0;

            while (offset < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer, offset, buffer.Length - offset).ConfigureAwait(false);
                if (read < 1) throw new EndOfStreamException();
                offset += read;
            }
        }

#if NETSTANDARD
        internal static async Task<T> WaitAsync<T>(this Task<T> task, CancellationToken token)
        {
            if (!task.IsCompleted && token.CanBeCanceled)
            {
                TaskCompletionSource<bool> canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (token.Register(() => canceled.TrySetResult(true)))
                {
                    if (await Task.WhenAny(task, canceled.Task).ConfigureAwait(false) != task)
                    {
                        // Nobody waits for the task any more, so an error it ends with is observed here.
                        _ = task.ContinueWith(t => t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                        throw new OperationCanceledException(token);
                    }
                }
            }

            return await task.ConfigureAwait(false);
        }

        internal static async Task WaitForExitAsync(this Process process, CancellationToken token)
        {
            // Polling needs no event, which could be raised before anything listens to it.
            while (!process.HasExited) await Task.Delay(20, token).ConfigureAwait(false);

            // The overload without a limit also waits for the remaining output.
            await Task.Run(() => { process.WaitForExit(); return true; }, token).WaitAsync(token).ConfigureAwait(false);
        }
#endif

        #endregion

        #region Private-Methods

#if NETSTANDARD2_0
        // The rules by which programs split a command line: quotes around the argument, a backslash before each quote in it,
        // and backslashes doubled where they come before a quote.
        private static void AppendArgument(StringBuilder line, string argument)
        {
            if (line.Length > 0) line.Append(' ');
            line.Append('"');
            int backslashes = 0;

            foreach (char c in argument)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                line.Append('\\', c == '"' ? (2 * backslashes) + 1 : backslashes).Append(c);
                backslashes = 0;
            }

            line.Append('\\', 2 * backslashes).Append('"');
        }
#endif

        #endregion
    }
}
