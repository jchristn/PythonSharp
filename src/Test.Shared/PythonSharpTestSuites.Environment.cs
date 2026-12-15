namespace Test.Shared
{
    using System;
    using System.IO;
    using System.Runtime.InteropServices;
    using PythonSharp;
    using Touchstone.Core;

    public static partial class PythonSharpTestSuites
    {
        private static TestSuiteDescriptor BuildEnvironmentSuite()
        {
            string suiteId = "PythonEnvironment";
            PythonSharpTestSettings settings = PythonSharpTestSettings.Current;

            return new TestSuiteDescriptor(
                suiteId,
                "PythonEnvironment defaults, guard clauses, and path normalization",
                new[]
                {
                    SyncCase(suiteId, "Defaults", "PythonEnvironment exposes the expected defaults", TestEnvironmentDefaults),
                    SyncCase(suiteId, "PlatformSeparators", "PathSeparator and DirectorySeparator match the OS", TestEnvironmentSeparators),
                    SyncCase(suiteId, "PythonExecutableNullOrEmptyThrows", "PythonExecutable rejects null and empty values", TestPythonExecutableNullOrEmpty),
                    SyncCase(suiteId, "PythonExecutableMissingThrows", "PythonExecutable rejects a path that does not exist", TestPythonExecutableMissing),
                    settings.HasPython
                        ? SyncCase(suiteId, "PythonExecutableValid", "PythonExecutable accepts and normalizes a real interpreter", TestPythonExecutableValid)
                        : SkipCase(suiteId, "PythonExecutableValid", "PythonExecutable accepts and normalizes a real interpreter", NoPythonReason),
                    SyncCase(suiteId, "PipCommandNullOrEmptyThrows", "PipCommand rejects null and empty values", TestPipCommandNullOrEmpty),
                    SyncCase(suiteId, "PipCommandMissingThrows", "PipCommand rejects a path that does not exist", TestPipCommandMissing),
                    settings.HasPip
                        ? SyncCase(suiteId, "PipCommandValid", "PipCommand accepts and normalizes a real pip executable", TestPipCommandValid)
                        : SkipCase(suiteId, "PipCommandValid", "PipCommand accepts and normalizes a real pip executable", NoPipReason),
                    SyncCase(suiteId, "ScriptPathNormalization", "ScriptPath normalizes null, empty, and relative values", TestScriptPathNormalization),
                    SyncCase(suiteId, "VirtualEnvironmentPathNormalization", "VirtualEnvironmentPath normalizes null, empty, and relative values", TestVirtualEnvironmentPathNormalization),
                    SyncCase(suiteId, "RequirementsFileNormalization", "RequirementsFile normalizes null, empty, and relative values", TestRequirementsFileNormalization),
                    SyncCase(suiteId, "ShellCommandGuards", "Shell command properties reject null/empty and round-trip valid values", TestShellCommandGuards),
                    SyncCase(suiteId, "FlagAndEnumSetters", "Boolean and enum properties round-trip", TestFlagAndEnumSetters),
                    SyncCase(suiteId, "WorkerSettings", "Worker settings reject values out of range", TestWorkerSettings),
                    SyncCase(suiteId, "FindPythonExecutable", "FindPythonExecutable returns an existing file or null", TestFindPythonExecutable)
                });
        }

        private static void TestEnvironmentDefaults()
        {
            PythonEnvironment env = new PythonEnvironment();

            AssertNull(env.PythonExecutable, "default PythonExecutable");
            AssertEqual("pip", env.PipCommand, "default PipCommand");
            AssertNull(env.ScriptPath, "default ScriptPath");
            AssertNull(env.VirtualEnvironmentPath, "default VirtualEnvironmentPath");
            AssertNull(env.RequirementsFile, "default RequirementsFile");
            AssertEqual("cmd.exe", env.ShellCommandWindows, "default ShellCommandWindows");
            AssertEqual("bash", env.ShellCommandLinux, "default ShellCommandLinux");
            AssertEqual("bash", env.ShellCommandMac, "default ShellCommandMac");
            AssertTrue(env.QuietRequirementsInstallation, "default QuietRequirementsInstallation should be true");
            AssertEqual(ExecutionModeEnum.Filesystem.ToString(), env.ExecutionMode.ToString(), "default ExecutionMode");
            AssertFalse(env.DisplayPipPackages, "default DisplayPipPackages should be false");
            AssertFalse(env.DisplayFullScript, "default DisplayFullScript should be false");
            AssertEqual(4, env.WorkerCount, "default WorkerCount");
            AssertEqual(30000, env.TimeoutMs, "default TimeoutMs");
            AssertTrue(env.ReloadOnChange, "default ReloadOnChange should be true");
            AssertEqual(0, env.EnvironmentVariables.Count, "default EnvironmentVariables count");
        }

        private static void TestWorkerSettings()
        {
            PythonEnvironment env = new PythonEnvironment();

            AssertThrows<ArgumentOutOfRangeException>(() => env.WorkerCount = 0);
            AssertThrows<ArgumentOutOfRangeException>(() => env.WorkerCount = 257);
            AssertThrows<ArgumentOutOfRangeException>(() => env.TimeoutMs = -1);
            env.WorkerCount = 256;
            env.TimeoutMs = 0;
            env.EnvironmentVariables = null!;
            AssertEqual(256, env.WorkerCount, "WorkerCount");
            AssertEqual(0, env.TimeoutMs, "TimeoutMs");
            AssertNotNull(env.EnvironmentVariables, "EnvironmentVariables");
        }

        private static void TestFindPythonExecutable()
        {
            string? found = PythonEnvironment.FindPythonExecutable();
            AssertTrue(found == null || File.Exists(found), "a found executable should exist");
        }

        private static void TestEnvironmentSeparators()
        {
            PythonEnvironment env = new PythonEnvironment();

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                AssertEqual(";", env.PathSeparator, "Windows PathSeparator");
                AssertEqual("\\", env.DirectorySeparator, "Windows DirectorySeparator");
            }
            else
            {
                AssertEqual(":", env.PathSeparator, "Unix PathSeparator");
                AssertEqual("/", env.DirectorySeparator, "Unix DirectorySeparator");
            }
        }

        private static void TestPythonExecutableNullOrEmpty()
        {
            PythonEnvironment env = new PythonEnvironment();
            AssertThrows<ArgumentNullException>(() => env.PythonExecutable = null);
            AssertThrows<ArgumentNullException>(() => env.PythonExecutable = String.Empty);
        }

        private static void TestPythonExecutableMissing()
        {
            PythonEnvironment env = new PythonEnvironment();
            string missing = Path.Combine(Path.GetTempPath(), "pythonsharp-missing-" + Guid.NewGuid().ToString("N") + ".exe");
            AssertThrows<FileNotFoundException>(() => env.PythonExecutable = missing);
        }

        private static void TestPythonExecutableValid()
        {
            PythonEnvironment env = new PythonEnvironment();
            string python = PythonSharpTestSettings.Current.PythonExecutable!;
            env.PythonExecutable = python;
            AssertEqual(Path.GetFullPath(python), env.PythonExecutable, "normalized PythonExecutable");
        }

        private static void TestPipCommandNullOrEmpty()
        {
            PythonEnvironment env = new PythonEnvironment();
            AssertThrows<ArgumentNullException>(() => env.PipCommand = null);
            AssertThrows<ArgumentNullException>(() => env.PipCommand = String.Empty);
        }

        private static void TestPipCommandMissing()
        {
            PythonEnvironment env = new PythonEnvironment();
            string missing = Path.Combine(Path.GetTempPath(), "pythonsharp-missing-pip-" + Guid.NewGuid().ToString("N") + ".exe");
            AssertThrows<FileNotFoundException>(() => env.PipCommand = missing);
        }

        private static void TestPipCommandValid()
        {
            PythonEnvironment env = new PythonEnvironment();
            string pip = PythonSharpTestSettings.Current.PipCommand!;
            env.PipCommand = pip;
            AssertEqual(Path.GetFullPath(pip), env.PipCommand, "normalized PipCommand");
        }

        private static void TestScriptPathNormalization()
        {
            PythonEnvironment env = new PythonEnvironment();

            env.ScriptPath = null;
            AssertEqual(String.Empty, env.ScriptPath, "ScriptPath after null");

            env.ScriptPath = String.Empty;
            AssertEqual(String.Empty, env.ScriptPath, "ScriptPath after empty");

            env.ScriptPath = "relative-scripts";
            AssertEqual(Path.GetFullPath("relative-scripts"), env.ScriptPath, "ScriptPath after relative value");
        }

        private static void TestVirtualEnvironmentPathNormalization()
        {
            PythonEnvironment env = new PythonEnvironment();

            env.VirtualEnvironmentPath = null;
            AssertEqual(String.Empty, env.VirtualEnvironmentPath, "VirtualEnvironmentPath after null");

            env.VirtualEnvironmentPath = String.Empty;
            AssertEqual(String.Empty, env.VirtualEnvironmentPath, "VirtualEnvironmentPath after empty");

            env.VirtualEnvironmentPath = "relative-venv";
            AssertEqual(Path.GetFullPath("relative-venv"), env.VirtualEnvironmentPath, "VirtualEnvironmentPath after relative value");
        }

        private static void TestRequirementsFileNormalization()
        {
            PythonEnvironment env = new PythonEnvironment();

            env.RequirementsFile = null;
            AssertEqual(String.Empty, env.RequirementsFile, "RequirementsFile after null");

            env.RequirementsFile = String.Empty;
            AssertEqual(String.Empty, env.RequirementsFile, "RequirementsFile after empty");

            env.RequirementsFile = "requirements.txt";
            AssertEqual(Path.GetFullPath("requirements.txt"), env.RequirementsFile, "RequirementsFile after relative value");
        }

        private static void TestShellCommandGuards()
        {
            PythonEnvironment env = new PythonEnvironment();

            AssertThrows<ArgumentNullException>(() => env.ShellCommandWindows = null);
            AssertThrows<ArgumentNullException>(() => env.ShellCommandWindows = String.Empty);
            AssertThrows<ArgumentNullException>(() => env.ShellCommandLinux = null);
            AssertThrows<ArgumentNullException>(() => env.ShellCommandLinux = String.Empty);
            AssertThrows<ArgumentNullException>(() => env.ShellCommandMac = null);
            AssertThrows<ArgumentNullException>(() => env.ShellCommandMac = String.Empty);

            env.ShellCommandWindows = "powershell.exe";
            env.ShellCommandLinux = "sh";
            env.ShellCommandMac = "zsh";

            AssertEqual("powershell.exe", env.ShellCommandWindows, "ShellCommandWindows round-trip");
            AssertEqual("sh", env.ShellCommandLinux, "ShellCommandLinux round-trip");
            AssertEqual("zsh", env.ShellCommandMac, "ShellCommandMac round-trip");
        }

        private static void TestFlagAndEnumSetters()
        {
            PythonEnvironment env = new PythonEnvironment();

            env.QuietRequirementsInstallation = false;
            env.DisplayPipPackages = true;
            env.DisplayFullScript = true;
            env.ExecutionMode = ExecutionModeEnum.Filesystem;

            AssertFalse(env.QuietRequirementsInstallation, "QuietRequirementsInstallation round-trip");
            AssertTrue(env.DisplayPipPackages, "DisplayPipPackages round-trip");
            AssertTrue(env.DisplayFullScript, "DisplayFullScript round-trip");
            AssertEqual(ExecutionModeEnum.Filesystem.ToString(), env.ExecutionMode.ToString(), "ExecutionMode round-trip");
        }
    }
}
