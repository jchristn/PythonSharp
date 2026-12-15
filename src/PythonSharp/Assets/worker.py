# PythonSharp worker.  Runs scripts for PythonSharp in a process that stays running.
#
# Protocol, over the process's original standard input and output: every message is two frames, and every frame is a
# 4-byte big-endian length followed by that many bytes.  The first frame is a JSON header, the second is the data,
# passed through untouched so that its content can never change the header.

import importlib
import io
import json
import os
import struct
import sys
import traceback
import types

_CAPTURE_LIMIT = 1048576


class _Capture(io.TextIOBase):
    """Text stream that records what a script prints while it runs.  The same object is used for every call, because
    logging handlers and libraries keep the stream they find when they load."""

    def __init__(self, fallback):
        self._fallback = fallback
        self._parts = None
        self._size = 0

    def begin(self):
        self._parts = []
        self._size = 0

    def end(self):
        text = "".join(self._parts or [])
        self._parts = None
        return text.encode("utf-8", "replace").decode("utf-8")

    def writable(self):
        return True

    def write(self, text):
        parts = self._parts
        if parts is None:
            self._fallback.write(text)
        elif self._size < _CAPTURE_LIMIT:
            kept = text[:_CAPTURE_LIMIT - self._size]
            self._size += len(kept)
            parts.append(kept)
        return len(text)

    def flush(self):
        if self._parts is None:
            self._fallback.flush()


class _Scripts:
    """Loaded scripts by path."""

    def __init__(self):
        self._loaded = {}
        self._count = 0

    def get(self, path, reload_on_change):
        entry = self._loaded.get(path)
        if entry is not None and not reload_on_change:
            return entry[1]

        info = os.stat(path)
        signature = (info.st_mtime_ns, info.st_size)
        if entry is not None and entry[0] == signature:
            return entry[1]

        directory = os.path.dirname(path)
        if directory not in sys.path:
            sys.path.insert(0, directory)
        if entry is not None:
            importlib.invalidate_caches()

        with open(path, "rb") as source_file:
            source = source_file.read()

        self._count += 1
        name = "_pythonsharp_script_" + str(self._count)
        module = types.ModuleType(name)
        module.__file__ = path
        sys.modules[name] = module
        try:
            exec(compile(source, path, "exec"), module.__dict__)
            function = getattr(module, "process", None)
            if not callable(function):
                raise NameError("the script does not define a function named 'process'")
        except BaseException:
            sys.modules.pop(name, None)
            raise

        if entry is not None:
            sys.modules.pop(entry[2], None)
        self._loaded[path] = (signature, function, name)
        return function


def _read_exact(stream, count):
    data = stream.read(count)
    if data is None or len(data) < count:
        # The parent process closed the connection.
        os._exit(0)
    return data


def _read_frame(stream):
    return _read_exact(stream, struct.unpack(">I", _read_exact(stream, 4))[0])


def _write_message(stream, header, data):
    header_bytes = json.dumps(header).encode("utf-8")
    stream.write(struct.pack(">I", len(header_bytes)))
    stream.write(header_bytes)
    stream.write(struct.pack(">I", len(data)))
    stream.write(data)
    stream.flush()


def _main():
    # Keep the original input and output for the protocol and point the standard descriptors elsewhere, so that
    # nothing a script reads or prints, at any level, can disturb it.
    requests = os.fdopen(os.dup(0), "rb")
    responses = os.fdopen(os.dup(1), "wb")
    null_input = os.open(os.devnull, os.O_RDONLY)
    os.dup2(null_input, 0)
    os.close(null_input)
    os.dup2(2, 1)

    sys.stdin = open(os.devnull, "r")
    errors = sys.stderr
    output = _Capture(errors)
    error_output = _Capture(errors)
    sys.stdout = output
    sys.stderr = error_output
    sys.argv = [""]

    scripts = _Scripts()
    _write_message(responses, {"ready": True, "version": sys.version.split()[0]}, b"")

    # .NET Framework starts the input of a process with a byte order mark when the console uses UTF-8.  No length starts
    # with these bytes, because it would be larger than a message can be.
    if requests.peek(1)[:1] == b"\xef":
        _read_exact(requests, 3)

    while True:
        header = json.loads(_read_frame(requests))
        data = _read_frame(requests)
        success = False
        response = b""

        output.begin()
        error_output.begin()
        try:
            function = scripts.get(header["script"], header["reload"])
            if header["execute"]:
                response = json.dumps(function(json.loads(data))).encode("utf-8")
            success = True
        except BaseException:
            traceback.print_exc()
            response = b""

        _write_message(
            responses,
            {"success": success, "output": output.end(), "error": error_output.end()},
            response)


_main()
