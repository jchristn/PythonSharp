namespace PythonSharp
{
    /// <summary>
    /// Execution mode.
    /// </summary>
    public enum ExecutionModeEnum
    {
        /// <summary>
        /// Execute using the filesystem.  Every call starts a shell and a Python process.
        /// </summary>
        Filesystem,
        /// <summary>
        /// Execute in Python processes that stay running and serve many calls.
        /// </summary>
        Worker
    }
}
