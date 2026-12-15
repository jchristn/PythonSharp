# Change Log

## Current Version

v1.0.4

- Security: input data is passed to the script in a file instead of inside the generated Python source.  Before, a value containing a double quote could change other values in the request, and double quotes, backslashes, and line breaks made the call fail
- Scripts run with the virtual environment's own interpreter, and requirements are installed into it.  Before, both used the Python and pip named in `PythonExecutable` and `PipCommand`, so scripts could not import the installed packages
- A script that fails inside a virtual environment on Linux or macOS is reported as a failure.  Before, `Success` was `true`
- Script, virtual environment, and requirements paths may contain spaces and other special characters
- An existing virtual environment is no longer rebuilt on every call, which saves about a second each time
- Temporary files are removed when a call fails
- Tests run on Linux, Windows, and macOS for every commit

## Previous Versions

v1.0.3

- Updated Shelli and removed the unused RestWrapper dependency

v1.0.2

- A virtual environment no longer needs a requirements file

v1.0.0

- Initial release
