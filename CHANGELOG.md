# Change Log

## Current Version

v1.2.0

Errors are reported where they happen.  See Error Handling in README.md.

- A virtual environment that cannot be created, packages that cannot be installed, and a missing `RequirementsFile` throw, with the output of Python or pip.  They were only logged, and scripts ran without the packages
- An installation that failed is tried again by the next call.  It was not, as long as the virtual environment existed
- An executable that cannot be started throws `InvalidOperationException` from calls in both execution modes.  Calls gave a failed result
- A call that finished just as its time limit was reached could make the next call fail in `Worker` mode, because its process had been stopped.  Such a process is now replaced
- A script that ends its process with exit code 0 in `Filesystem` mode gives a failed result.  It gave `Success` `true` without a value
- `ErrorOutput` has the exit code when a process ended without writing anything in `Filesystem` mode
- A script in a directory that does not exist throws `FileNotFoundException` with the path in `Filesystem` mode, as in `Worker` mode
- A disposed runner throws `ObjectDisposedException` in `Filesystem` mode, too
- The package no longer adds `logo.ico` to projects that use it

## Previous Versions

v1.1.1

- The package has builds for .NET Standard 2.0, .NET Standard 2.1, and .NET 10, next to .NET 8, so it also works on .NET Framework 4.8
- `ConsoleOutput` and `ErrorOutput` no longer end with an extra blank line in `Filesystem` mode.  `ErrorOutput` is empty when nothing was written to it
- The `Test` console runs on .NET 10, finds Python and its samples by itself, and can run your own script, switch execution modes, and time calls

v1.1.0

- `Worker` execution mode: Python processes stay running between calls, so a call takes a fraction of a millisecond instead of the time to start a shell and Python.  `Filesystem` remains the default
- `WorkerCount`, `TimeoutMs`, `ReloadOnChange`, and `EnvironmentVariables` settings for the new mode
- `PythonRunner.RunScriptAsync` with cancellation, for every execution mode
- `PythonRunner.StartAsync`, `LoadScriptAsync`, and `InterpreterVersion` for the new mode
- `PythonRunner` implements `IDisposable`.  Existing code that never uses the new mode does not need to dispose it
- `PythonExecutable` is optional: when it is not set, the first `python3` or `python` found in PATH is used.  `PythonEnvironment.FindPythonExecutable` returns it
- Virtual environments are created once when several calls start at the same time
- Native AOT is supported and tested

v1.0.4

- Security: input data is passed to the script in a file instead of inside the generated Python source.  Before, a value containing a double quote could change other values in the request, and double quotes, backslashes, and line breaks made the call fail
- Scripts run with the virtual environment's own interpreter, and requirements are installed into it.  Before, both used the Python and pip named in `PythonExecutable` and `PipCommand`, so scripts could not import the installed packages
- A script that fails inside a virtual environment on Linux or macOS is reported as a failure.  Before, `Success` was `true`
- Script, virtual environment, and requirements paths may contain spaces and other special characters
- An existing virtual environment is no longer rebuilt on every call, which saves about a second each time
- Temporary files are removed when a call fails
- Tests run on Linux, Windows, and macOS for every commit

v1.0.3

- Updated Shelli and removed the unused RestWrapper dependency

v1.0.2

- A virtual environment no longer needs a requirements file

v1.0.0

- Initial release
