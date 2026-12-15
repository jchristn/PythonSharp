<img src="https://github.com/jchristn/PythonSharp/blob/main/Assets/logo.png?raw=true" data-canonical-src="https://github.com/jchristn/PythonSharp/blob/main/Assets/logo.png?raw=true" width="128" height="128" />

# PythonSharp

PythonSharp is a simple library for invoking Python scripts from C# and retrieving their return value.

Why not just use [pythonnet](https://github.com/pythonnet/pythonnet)?  Pythonnet is a fantastic, useful, and well-written library, managed and maintained by an excellent community.  However, it is challenged in being able to support multiple concurrent virtual environments.  Further, pythonnet provides near seamless integration with the .NET CLR, whereas PythonSharp is a wrapper library that invokes Python scripts using the shell.  To summarize, **you should use pythonnet in most cases, but consider PythonSharp when you need to support multiple virtual environments concurrently**.

[![NuGet Version](https://img.shields.io/nuget/v/PythonSharp.svg?style=flat)](https://www.nuget.org/packages/PythonSharp/) [![NuGet](https://img.shields.io/nuget/dt/PythonSharp.svg)](https://www.nuget.org/packages/PythonSharp) 

## Help, Feedback, Contribute

If you have any issues or feedback, please file an issue here in Github. We'd love to have you help by contributing code for new features, optimization to the existing codebase, ideas for future releases, or fixes!

## Requirements

- .NET 8 or later, .NET Framework 4.8, or another platform that supports .NET Standard 2.0 or 2.1
- Python 3.  `Worker` mode is tested with Python 3.12

## Example Project

Refer to the ```Test``` project for exercising the library.  This example uses the default execution mode; see [Execution Modes](#execution-modes) for running many calls quickly.

```csharp
using PythonSharp;

// Create the environment object.
PythonEnvironment env = new PythonEnvironment();

// Set the base executable, or skip to use the first python3 or python found in PATH.
env.PythonExecutable = "C:\\Program Files\\Python312\\python.exe";

// Set up the virtual environment, or skip.  If it does not exist, PythonSharp will create it.
env.VirtualEnvironmentPath = "./myscripts/venv/";

// Define path to the directory containing your script.
env.ScriptPath = "./myscripts/";

// Specify the requirements.txt file, or skip.
env.RequirementsFile = "./myscripts/requirements.txt";

// Create the script runner.
PythonRunner runner = new PythonRunner(env);
PythonResult result = runner.RunScript("script.py", "{ \"hello\": \"world\" }");
// {
//   "GUID": "[GUID]",                            // Unique identifier for the execution
//   "Success": true,                             // Success or failure
//   "CommandResult": 0,                          // Result of the shell command to run the script
//   "ConsoleOutput": "[Console messages here]",  // Console output encountered during execution
//   "ErrorOutput": "[Error messages here]",      // Error output encountered during execution
//   "Data": "{ \"hello\": \"world\" }";          // Data returned from the script
//   "Exception": null                            // Exception, if any
// }
```

## Execution Modes

| `ExecutionMode` | What happens on each call | Use it for |
|---|---|---|
| `Filesystem` (default) | A shell and a Python process start, run the script, and end | Occasional calls, and scripts that should start fresh each time |
| `Worker` | A Python process that is already running runs the script | Many calls, concurrent calls, and calls that need a time limit |

On an Apple silicon Mac, a script that returns its input took 26 ms per call in `Filesystem` mode and 0.03 ms in `Worker` mode.  With 32 callers at once, the totals were about 100 and 70,000 calls per second.

### Worker mode

Keep one `PythonRunner`, use it from any number of threads, and dispose it when you are done.

```csharp
using PythonSharp;

PythonEnvironment env = new PythonEnvironment();
env.ScriptPath = "./myscripts/";
env.ExecutionMode = ExecutionModeEnum.Worker;
env.WorkerCount = 4;       // Python processes to keep running, and so the number of scripts that can run at once
env.TimeoutMs = 5000;      // limit for each call, including the wait for a free worker

using (PythonRunner runner = new PythonRunner(env))
{
    await runner.StartAsync();                                             // optional: start Python now, not on the first call

    PythonResult check = await runner.LoadScriptAsync("script.py");        // optional: find errors before the first call
    if (!check.Success) Console.WriteLine(check.ErrorOutput);

    PythonResult result = await runner.RunScriptAsync("script.py", "{ \"hello\": \"world\" }");
    Console.WriteLine(result.Data);
}
```

The script contract is the same, `def process(req):`, with these differences:

- A script is loaded once per worker and stays loaded.  Global variables keep their values between calls, but each worker has its own
- Code under `if __name__ == "__main__":` does not run
- A script is loaded again when its file changes, unless `ReloadOnChange` is `false`.  Modules it imports are not checked
- A raised exception fails the call and keeps the process.  A script that ends the process, or runs past `TimeoutMs`, fails the call and gets a new process for the next one.  `Exception` is a `TimeoutException` when the limit was reached
- `ConsoleOutput` and `ErrorOutput` hold up to 1 MB each of what the script printed during the call
- Canceling the token passed to `RunScriptAsync` stops the wait, not the script
- `EnvironmentVariables` sets variables for Python, or removes them with a null value

The other settings are read when the workers start.  To change them, dispose the runner and create another.

Scripts run with the permissions of your application.  A worker is a separate process, not a sandbox: run only scripts you trust.

## How Does it Work?

The rest of this section describes the `Filesystem` execution mode.  In `Worker` mode there is no shell and there are no temporary files: input and output travel over the standard input and output of the Python process.


PythonSharp uses the [Shelli](https://github.com/jchristn/Shelli) library to invoke shell commands.  Under the hood, shell commands create the virtual environment when you name one, install its requirements, and run your script.

User scripts should be implemented with a `def process(req):` method.  The input `req` is a dictionary, and the output of this method must also be a dictionary.

Each call is assigned a `Guid` that names three temporary files in the script path:
- `[Guid].py`, a wrapper that contains your script
- `[Guid].req`, the input data exactly as you passed it to `RunScript`
- `[Guid].resp`, the JSON your function returned

All three are deleted when the call finishes, whether or not the script succeeded.  Your application needs permission to write to the script path.

The wrapper deserializes the input into a dictionary, calls your function, and serializes the result.  With a simple `def process(req):`, it looks as follows when calling `runner.RunScript("script.py", "{ \"hello\": \"world\" }");`:
```python
import json
import os
_base_path = os.path.splitext(os.path.abspath(__file__))[0]

# Begin user code

def process(req):
    print("Hello from user code!")
    return req

# End user code

with open(_base_path + '.req', 'r', encoding='utf-8') as _in_file:
    _req_obj = json.loads(_in_file.read())
_resp_obj  = process(_req_obj)
with open(_base_path + '.resp', 'w', encoding='utf-8') as _out_file:
    _out_file.write(json.dumps(_resp_obj))
```

Input data is read from a file and never becomes part of the generated source, so it is safe to pass values you do not control.  Versions 1.0.0 through 1.0.3 placed the input inside the source, where a crafted value could change other values in `req`; upgrade if your input comes from outside your application.

## Virtual Environments

Set `VirtualEnvironmentPath` to run scripts in a virtual environment.  If it does not exist, the first call creates it with `PythonExecutable` and installs `RequirementsFile` (if set) into it.  Later calls use it as it is: delete the directory to install changed requirements.  Scripts run with the virtual environment's own interpreter.

`RequirementsFile` applies only to a virtual environment.  Without one, install packages into your Python installation yourself.

## User Script Requirements

- User scripts must implement a method `def process(req):` as the entrypoint for their code
- The input variable `req` to this method is a dictionary (deserialized from the JSON string supplied when invoking `runner.RunScript`)
- The `def process(req):` method should return a dictionary
- If the script raises an exception, `Success` is `false`, `Result` is not zero, and `ErrorOutput` holds the traceback

## Error Handling

An error in a script never throws in your application.  It is reported in the `PythonResult`, so check `Success` after each call.  A problem with the setup, such as a missing interpreter or script file, throws.

```csharp
try
{
    PythonResult result = await runner.RunScriptAsync("script.py", json, token: token);

    if (result.Success) Console.WriteLine(result.Data);
    else if (result.Exception is TimeoutException) Console.WriteLine("Too slow: " + result.Exception.Message);
    else Console.WriteLine("Failed: " + result.ErrorOutput);
}
catch (OperationCanceledException)
{
    // The token was canceled.
}
catch (Exception e) when (e is FileNotFoundException || e is InvalidOperationException)
{
    // The setup is wrong: the script file, Python, or the packages.
    Console.WriteLine("Setup: " + e.Message);
}
```

### Errors in a script

These give a result with `Success` `false`, `Data` `null` or empty, and `Exception` `null`, in both execution modes.

| The script | `Result` | `ErrorOutput` |
|---|---|---|
| Raises an exception, also while it is loaded | 1 | Traceback |
| Has a syntax error | 1 | `SyntaxError`, with file and line |
| Has no function named `process` | 1 | `NameError` |
| Imports a module that cannot be found | 1 | `ModuleNotFoundError: No module named 'x'` |
| Returns a value that cannot be converted to JSON | 1 | `TypeError: Object of type x is not JSON serializable` |
| Gets input that is not valid JSON, or no input | 1 | `json.decoder.JSONDecodeError`.  Your script does not run |

- `sys.exit()` ends the process in `Filesystem` mode, and is an exception like any other in `Worker` mode
- An exception in a thread that the script started does not fail the call.  Its traceback is in `ErrorOutput`
- Text in `ErrorOutput` alone is not a failure: what a successful script writes to standard error is there, too
- A script that returns nothing succeeds, with `null` as text in `Data`

### A process that ends, and time limits

| What happens | `Filesystem` mode | `Worker` mode |
|---|---|---|
| The script ends the process, for example with `os._exit()`, or it crashes | `Success` is `false`, and `Result` is the exit code.  With exit code 0, `Result` is -1 and `Exception` is an `InvalidOperationException`, because the script returned no value | `Success` is `false`, `Result` is -1, and `Exception` is an `InvalidOperationException` with the exit code |
| The script runs longer than `TimeoutMs`, 30 seconds by default | No limit: `TimeoutMs` has no effect | The process is stopped.  `Success` is `false`, `Result` is -1, and `Exception` is a `TimeoutException` |
| No worker is free within `TimeoutMs` | Does not apply | The same, with the message `No Python worker became available within ...` |

In `Worker` mode, a process that ended or was stopped is replaced, and later calls work again.  A call that finishes just as its time limit is reached keeps its result.  Nothing is retried: call again if it is safe to run the script twice.

### Errors in the setup

These throw from the call, or from the property you set.

| Problem | What happens |
|---|---|
| No `python3` or `python` in PATH, and `PythonExecutable` not set | `InvalidOperationException` |
| `PythonExecutable` is set to a file that does not exist | `FileNotFoundException`, when you set it |
| `PythonExecutable` exists but cannot be started | `InvalidOperationException` |
| `VirtualEnvironmentPath` cannot be created | `InvalidOperationException`, with the output of Python |
| `RequirementsFile` does not exist when the virtual environment is created | `FileNotFoundException` |
| `pip install` fails | `InvalidOperationException`, with the output of pip |
| The script file does not exist | `FileNotFoundException` |
| The script file is empty | `InvalidOperationException` |
| The name of the script is null or empty | `ArgumentNullException` |
| The `CancellationToken` is canceled | `OperationCanceledException`.  The script is not stopped |
| The runner was disposed | `ObjectDisposedException` |

Each call tries the installation again until it succeeds, also after a restart: a file named `.pythonsharp-incomplete` in the virtual environment marks one that is not finished.  After that the packages are not installed again, so delete the virtual environment directory when you change `RequirementsFile`.  Call `InitializeVirtualEnvironment()` at startup to find out before the first call.

In `Worker` mode, call `StartAsync` and then `LoadScriptAsync` for each script when your application starts, to find most of these problems before the first real call.  `LoadScriptAsync` reports errors in a script the same way as a call, without running `process`.

## Testing

PythonSharp uses [Touchstone](https://www.nuget.org/packages/Touchstone.Core) to define its test cases once and execute them through multiple runners.  The test projects live under `src`:

- **Test.Shared**: the single source of truth.  All test suites (`PythonSharpTestSuites`) are defined here as runner-agnostic Touchstone descriptors covering `PythonEnvironment`, `PythonResult`, `LoggingSettings`, and `PythonRunner`, in both positive and negative cases.
- **Test.Automated**: a console host that executes the shared suites through the Touchstone CLI runner.
- **Test.Aot**: the same console host, published as a native AOT binary.
- **Test.Xunit**: executes the shared suites via `dotnet test` using the Touchstone xUnit adapter.
- **Test.Nunit**: executes the shared suites via `dotnet test` using the Touchstone NUnit adapter.
- **Test.NetFramework**: a short list of checks on .NET Framework 4.8, for Windows.

To try the library by hand, start the `Test` project, an interactive console.  It runs the samples, runs a script of your own in either execution mode, and measures the time of a call:

```
dotnet run --project src/Test -f net10.0
```

Integration suites that require a real Python interpreter are automatically skipped when one cannot be located.  Python and pip are auto-detected from `PATH`; override them with the `PYTHONSHARP_TEST_PYTHON` and `PYTHONSHARP_TEST_PIP` environment variables (or `--python` / `--pip` on the console runner).

```
# Run the console (CLI) runner
dotnet run --project src/Test.Automated -f net10.0

# Run it against the .NET Standard 2.0 build
dotnet run --project src/Test.Automated -f net10.0 -p:LibraryFramework=netstandard2.0

# Run through xUnit or NUnit
dotnet test src/Test.Xunit
dotnet test src/Test.Nunit
```

Slower or environment-sensitive suites are opt-in: pass `--run-venv-execution` to execute a script from within a freshly-created virtual environment, or `--run-requirements` to exercise pip-based requirements installation (the corresponding `PYTHONSHARP_TEST_RUN_VENV_EXECUTION` and `PYTHONSHARP_TEST_RUN_REQUIREMENTS` environment variables enable them for the `dotnet test` runners).

GitHub Actions runs the full suite, including the slower suites, on Linux, Windows, and macOS for every commit.

## AOT support

Supported.  The library is marked `IsAotCompatible`, and `Test.Aot` runs every test suite as a native binary on Linux, Windows, and macOS.  Python itself still has to be installed where your application runs.

## Version History

Refer to CHANGELOG.md for version history.
