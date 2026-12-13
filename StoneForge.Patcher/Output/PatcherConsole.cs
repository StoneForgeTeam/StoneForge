namespace StoneForge.Patcher;

/// <summary>The patcher's output: a console window, opened only when there's something to show (prepare runs
/// silently at start-up, unless it has to rebuild the game data).</summary>
internal static class PatcherConsole
{
    private static bool _shown;

    public static void Show()
    {
        if (_shown)
            return;
        _shown = true;
        // (Started from a terminal - Install StoneForge.cmd -: in it. Otherwise - from Steam, or Explorer - a window of
        // its own.)
        if (Win32.GetConsoleWindow() == IntPtr.Zero && !Win32.AttachConsole(Win32.AttachParentProcess))
            Win32.AllocConsole();
        Console.Title = "StoneForge";
    }

    public static void Log(string line)
    {
        // (STONEFORGE_PATCH_TIMES=<file>: each line also written there, with the seconds since the patcher started - to see
        // where a rebuild's time goes.)
        if (Environment.GetEnvironmentVariable("STONEFORGE_PATCH_TIMES") is { Length: > 0 } times)
            File.AppendAllText(times, $"{(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalSeconds,7:0.0}s  {line}{Environment.NewLine}");
        if (_shown)
            Console.WriteLine(line);
    }

    /// <summary>Waits for a key - if there's anyone to press one (not when the input is redirected).</summary>
    public static void WaitForKey()
    {
        if (Console.IsInputRedirected)
            return;
        try { Console.ReadKey(true); }
        catch (InvalidOperationException) { }
    }
}
