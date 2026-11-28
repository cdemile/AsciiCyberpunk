using System;
using System.Runtime.InteropServices;

namespace AsciiCyberpunk;

// ───────────────────────── Terminal ─────────────────────────
// Turns on "ANSI escape code" support in the Windows console, so colors and cursor moves
// can be written as plain text inside one big string (see Map.Draw).
// Windows Terminal, Linux and macOS terminals already understand these codes.
static class Terminal
{
    const int StdOutputHandle = -11;
    const uint EnableVirtualTerminalProcessing = 0x0004;

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr GetStdHandle(int handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetConsoleMode(IntPtr handle, out uint mode);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetConsoleMode(IntPtr handle, uint mode);

    // Call once at startup, before drawing anything. Returns false if the console refused.
    public static bool EnableAnsi()
    {
        if (!OperatingSystem.IsWindows()) return true;

        IntPtr handle = GetStdHandle(StdOutputHandle);
        return GetConsoleMode(handle, out uint mode)
            && SetConsoleMode(handle, mode | EnableVirtualTerminalProcessing);
    }
}