<img src="https://github.com/jchristn/PythonSharp/blob/main/Assets/logo.png?raw=true" data-canonical-src="https://github.com/jchristn/PythonSharp/blob/main/Assets/logo.png?raw=true" width="128" height="128" />

# PythonSharp

PythonSharp is a simple library for invoking Python scripts from C# and retrieving their return value.

Why not just use [pythonnet](https://github.com/pythonnet/pythonnet)?  Pythonnet is a fantastic, useful, and well-written library, managed and maintained by an excellent community.  However, it is challenged in being able to support multiple concurrent virtual environments.  Further, pythonnet provides near seamless integration with the .NET CLR, whereas PythonSharp is a wrapper library that invokes Python scripts using the shell.  To summarize, **you should use pythonnet in most cases, but consider PythonSharp when you need to support multiple virtual environments concurrently**.

[![NuGet Version](https://img.shields.io/nuget/v/PythonSharp.svg?style=flat)](https://www.nuget.org/packages/PythonSharp/) [![NuGet](https://img.shields.io/nuget/dt/PythonSharp.svg)](https://www.nuget.org/packages/PythonSharp) 

## Help, Feedback, Contribute

If you have any issues or feedback, please file an issue here in Github. We'd love to have you help by contributing code for new features, optimization to the existing codebase, ideas for future releases, or fixes!

## Example Project

Refer to the ```Test``` project for exercising the library.  Create one instance of the `PythonRunner` class for each separate invocation.

```csharp
using PythonSharp;

// Create the environment object.
PythonEnvironment env = new PythonEnvironment();

// Set the base executable and pip command.
env.PythonExecutable = "C:\\Program Files\\Python312\\python.exe";
env.PipCommand = "C:\\Program Files\\Python312\\Scripts\\pip.exe";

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

## How Does it Work?

PythonSharp uses the [Shelli](https://github.com/jchristn/Shelli) library to invoke shell commands.  Under the hood, shell commands create the virtual environment when you name one, install its requirements, and run your script.

User scripts should be implemented with a `def process(req):` method.  The input `req` is a dictionary, and the output of this method must also be a dictionary.

Each call is assigned a `Guid` that names three temporary files in the script path:
- `[Guid].py`, a wrapper that contains your script
- `[Guid].req`, the input data exactly as you passed it to `RunScript`
- `[Guid].resp`, the JSON your function returned

All three are deleted when the call finishes, whether or not the script succeeded.  The process needs permission to write to the script path.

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

## Testing

PythonSharp uses [Touchstone](https://www.nuget.org/packages/Touchstone.Core) to define its test cases once and execute them through multiple runners.  The test projects live under `src`:

- **Test.Shared**: the single source of truth.  All test suites (`PythonSharpTestSuites`) are defined here as runner-agnostic Touchstone descriptors covering `PythonEnvironment`, `PythonResult`, `LoggingSettings`, and `PythonRunner`, in both positive and negative cases.
- **Test.Automated**: a console host that executes the shared suites through the Touchstone CLI runner.
- **Test.Xunit**: executes the shared suites via `dotnet test` using the Touchstone xUnit adapter.
- **Test.Nunit**: executes the shared suites via `dotnet test` using the Touchstone NUnit adapter.

The `Test` project remains an interactive console for manually exercising the library against your own scripts.

Integration suites that require a real Python interpreter are automatically skipped when one cannot be located.  Python and pip are auto-detected from `PATH`; override them with the `PYTHONSHARP_TEST_PYTHON` and `PYTHONSHARP_TEST_PIP` environment variables (or `--python` / `--pip` on the console runner).

```
# Run the console (CLI) runner
dotnet run --project src/Test.Automated

# Run through xUnit or NUnit
dotnet test src/Test.Xunit
dotnet test src/Test.Nunit
```

Slower or environment-sensitive suites are opt-in: pass `--run-venv-execution` to execute a script from within a freshly-created virtual environment, or `--run-requirements` to exercise pip-based requirements installation (the corresponding `PYTHONSHARP_TEST_RUN_VENV_EXECUTION` and `PYTHONSHARP_TEST_RUN_REQUIREMENTS` environment variables enable them for the `dotnet test` runners).

## Version History

Refer to CHANGELOG.md for version history.
