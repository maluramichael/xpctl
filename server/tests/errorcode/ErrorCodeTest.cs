using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using XpServer;

/// <summary>Which code an exception of an op becomes (ErrorCode.Of), and the shape of J.Err. Exit 0 = all good.</summary>
static class ErrorCodeTest
{
    static int _bad;

    static void Is(string want, string got, string what)
    {
        if (want == got) return;
        _bad++;
        Console.WriteLine("FAIL " + what + ": " + (got ?? "null") + ", expected " + want);
    }

    static int Main()
    {
        Is("busy", ErrorCode.Of(new OpError("x") { Code = ErrorCode.Busy }), "own code");
        Is("busy", ErrorCode.Of(new OpError("PermissionError", "x") { Code = ErrorCode.Busy }), "own code wins over the type");
        Is("failed", ErrorCode.Of(new OpError("x")), "OpError without a code");
        Is("not_found", ErrorCode.Of(new OpError("FileNotFoundError", "x")), "FileNotFoundError");
        Is("refused", ErrorCode.Of(new OpError("PermissionError", "x")), "PermissionError");
        Is("timeout", ErrorCode.Of(new OpError("TimeoutExpired", "x")), "TimeoutExpired");
        Is("bad_request", ErrorCode.Of(new OpError("KeyError", "'path'")), "missing field");
        Is("failed", ErrorCode.Of(new OpError("OSError", "x")), "OSError");
        Is("not_found", ErrorCode.Of(new DirectoryNotFoundException()), "DirectoryNotFoundException");
        Is("refused", ErrorCode.Of(new UnauthorizedAccessException()), "UnauthorizedAccessException");
        Is("bad_request", ErrorCode.Of(new FormatException()), "FormatException");
        Is("failed", ErrorCode.Of(new IOException()), "IOException");
        Is("failed", ErrorCode.Of(new InvalidOperationException()), "anything else");
        Is("not_found", ErrorCode.Of(new TargetInvocationException(new FileNotFoundException())), "wrapped");
        Is("{\"ok\": false, \"error\": \"x\", \"code\": \"busy\"}", Json.Dump(J.Err("x", ErrorCode.Busy)), "J.Err with a code");
        Is("{\"ok\": false, \"error\": \"x\"}", Json.Dump(J.Err("x")), "J.Err without one");
        Console.WriteLine(_bad == 0 ? "ok" : _bad + " failed");
        return _bad == 0 ? 0 : 1;
    }
}
