using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace StoneForge.Patcher;

/// <summary>msl-runtime.json's sandbox settings for the MSL helper - the process that runs MSL packages' code while
/// patching. Enabled (Sandbox, on unless set false): the helper runs in a limited job (one process, a memory cap) at
/// low integrity, so it can write only its own work folder. DefenderScan (off unless set): each staged package is
/// scanned by Microsoft Defender before it runs. MemoryLimit: SandboxMemoryLimitMB, the job's cap on committed memory.</summary>
internal sealed record MslSandboxOptions(bool Enabled = true, bool DefenderScan = false, ulong MemoryLimit = MslSandboxOptions.DefaultMemoryLimit)
{
    // (Well above what patching uses - several GB for the largest packages - and below what would drag a machine
    // into paging for good: it's there to stop runaway mod code, not to size the work.)
    internal const ulong DefaultMemoryLimit = 16UL << 30;
    internal static readonly MslSandboxOptions Default = new();

    internal static string Size(ulong bytes) => bytes >= 1UL << 30 ? $"{bytes / (double)(1UL << 30):0.0} GB" : $"{bytes >> 20} MB";
}

/// <summary>Low integrity: a process at that level can't write to files, folders or registry keys of the user's
/// normal (medium) level - only to ones labeled low, which its work folder is. It can still read what the user can.</summary>
internal static class LowIntegrity
{
    private const string LowSid = "S-1-16-4096";
    private const uint LabelSecurityInformation = 0x10;
    private const int SeFileObject = 1;

    /// <summary>Labels the directory low integrity, inherited by everything created in it afterwards (so make it
    /// first, empty). False, with the reason, if Windows refused.</summary>
    internal static bool Label(string directory, out string? error)
    {
        error = null;
        // (Mandatory label: no write up, inherited by files and folders, low.)
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor("S:(ML;OICI;NW;;;LW)", 1, out IntPtr descriptor, IntPtr.Zero))
        {
            error = "label: " + Marshal.GetLastPInvokeErrorMessage();
            return false;
        }
        try
        {
            if (!GetSecurityDescriptorSacl(descriptor, out _, out IntPtr sacl, out _))
            {
                error = "label: " + Marshal.GetLastPInvokeErrorMessage();
                return false;
            }
            int result = SetNamedSecurityInfo(directory, SeFileObject, LabelSecurityInformation, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, sacl);
            if (result != 0)
            {
                error = "label: " + Marshal.GetPInvokeErrorMessage(result);
                return false;
            }
            return true;
        }
        finally { LocalFree(descriptor); }
    }

    /// <summary>A copy of this process's token at low integrity, to start a process with. Null, with the reason,
    /// if it couldn't be made.</summary>
    internal static SafeAccessTokenHandle? Token(out string? error)
    {
        error = null;
        const uint TokenDuplicate = 0x2, TokenQuery = 0x8, TokenAssignPrimary = 0x1, TokenAdjustDefault = 0x80;
        if (!OpenProcessToken(GetCurrentProcess(), TokenDuplicate | TokenQuery | TokenAssignPrimary | TokenAdjustDefault, out var own))
        {
            error = "token: " + Marshal.GetLastPInvokeErrorMessage();
            return null;
        }
        using (own)
        {
            // (SecurityImpersonation, TokenPrimary.)
            if (!DuplicateTokenEx(own, 0x02000000 /* MAXIMUM_ALLOWED */, IntPtr.Zero, 2, 1, out var token))
            {
                error = "token: " + Marshal.GetLastPInvokeErrorMessage();
                return null;
            }
            if (!ConvertStringSidToSid(LowSid, out IntPtr sid))
            {
                error = "token: " + Marshal.GetLastPInvokeErrorMessage();
                token.Dispose();
                return null;
            }
            try
            {
                var label = new TokenMandatoryLabel { Sid = sid, Attributes = 0x20 /* SE_GROUP_INTEGRITY */ };
                int size = Marshal.SizeOf<TokenMandatoryLabel>();
                IntPtr buffer = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(label, buffer, false);
                    // (TokenIntegrityLevel.)
                    if (!SetTokenInformation(token, 25, buffer, (uint)(size + GetLengthSid(sid))))
                    {
                        error = "token: " + Marshal.GetLastPInvokeErrorMessage();
                        token.Dispose();
                        return null;
                    }
                }
                finally { Marshal.FreeHGlobal(buffer); }
                return token;
            }
            finally { LocalFree(sid); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenMandatoryLabel
    {
        public IntPtr Sid;
        public uint Attributes;
    }

    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, uint revision, out IntPtr descriptor, IntPtr size);
    [DllImport("advapi32", SetLastError = true)]
    private static extern bool GetSecurityDescriptorSacl(IntPtr descriptor, out bool present, out IntPtr sacl, out bool defaulted);
    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    private static extern int SetNamedSecurityInfo(string name, int type, uint info, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ConvertStringSidToSid(string sid, out IntPtr result);
    [DllImport("advapi32")]
    private static extern int GetLengthSid(IntPtr sid);
    [DllImport("advapi32", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);
    [DllImport("advapi32", SetLastError = true)]
    private static extern bool DuplicateTokenEx(SafeAccessTokenHandle token, uint access, IntPtr attributes, int level, int type, out SafeAccessTokenHandle result);
    [DllImport("advapi32", SetLastError = true)]
    private static extern bool SetTokenInformation(SafeAccessTokenHandle token, int infoClass, IntPtr info, uint length);
    [DllImport("kernel32")]
    private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32")]
    private static extern IntPtr LocalFree(IntPtr memory);
}

/// <summary>The MSL helper, started by hand rather than by Process.Start: suspended, so it's in its job before any of
/// its code runs, and optionally with another token (low integrity). Its output and error streams are piped back.</summary>
internal sealed class HelperProcess : IDisposable
{
    private const uint CreateSuspended = 0x4, CreateUnicodeEnvironment = 0x400, CreateNoWindow = 0x08000000;
    private IntPtr _process;

    public StreamReader StandardOutput { get; }
    public StreamReader StandardError { get; }

    private HelperProcess(IntPtr process, StreamReader output, StreamReader error)
    {
        _process = process;
        StandardOutput = output;
        StandardError = error;
    }

    /// <summary>Starts it and puts it in the job before it runs. inJob: whether that worked (it runs either way).</summary>
    internal static HelperProcess Start(string exe, string arguments, string workingDirectory, IReadOnlyDictionary<string, string>? environment,
        SafeAccessTokenHandle? token, KillOnExitJob job, out bool inJob)
    {
        var inherit = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), InheritHandle = true };
        if (!CreatePipe(out var outRead, out var outWrite, ref inherit, 0)) throw new IOException("Could not start MSL helper: " + Marshal.GetLastPInvokeErrorMessage());
        if (!CreatePipe(out var errRead, out var errWrite, ref inherit, 0)) throw new IOException("Could not start MSL helper: " + Marshal.GetLastPInvokeErrorMessage());
        // (Only the write ends go to the helper.)
        SetHandleInformation(outRead, 1, 0);
        SetHandleInformation(errRead, 1, 0);
        IntPtr block = environment == null ? IntPtr.Zero : EnvironmentBlock(environment);
        bool done = false;
        try
        {
            var startup = new StartupInfo
            {
                Size = Marshal.SizeOf<StartupInfo>(), Flags = 0x100 /* STARTF_USESTDHANDLES */,
                StdOutput = outWrite.DangerousGetHandle(), StdError = errWrite.DangerousGetHandle(),
            };
            var command = new StringBuilder(Quote(exe) + " " + arguments);
            uint flags = CreateSuspended | CreateNoWindow | (block != IntPtr.Zero ? CreateUnicodeEnvironment : 0);
            bool started = token != null
                ? CreateProcessAsUser(token, exe, command, IntPtr.Zero, IntPtr.Zero, true, flags, block, workingDirectory, ref startup, out var info)
                : CreateProcess(exe, command, IntPtr.Zero, IntPtr.Zero, true, flags, block, workingDirectory, ref startup, out info);
            if (!started) throw new IOException("Could not start MSL helper: " + Marshal.GetLastPInvokeErrorMessage());
            inJob = job.Add(info.Process);
            ResumeThread(info.Thread);
            CloseHandle(info.Thread);
            Encoding encoding;
            try { encoding = Encoding.GetEncoding((int)GetConsoleOutputCP()); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException) { encoding = new UTF8Encoding(false); }
            done = true;
            return new(info.Process,
                new StreamReader(new FileStream(outRead, FileAccess.Read, 4096, false), encoding),
                new StreamReader(new FileStream(errRead, FileAccess.Read, 4096, false), encoding));
        }
        finally
        {
            if (!done)
            {
                outRead.Dispose();
                errRead.Dispose();
            }
            outWrite.Dispose();
            errWrite.Dispose();
            if (block != IntPtr.Zero) Marshal.FreeHGlobal(block);
        }
    }

    /// <summary>This process's environment with the overrides, as CreateProcess takes it: sorted, each "name=value"
    /// ending in a null, and a null after the last.</summary>
    private static IntPtr EnvironmentBlock(IReadOnlyDictionary<string, string> overrides)
    {
        var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry pair in Environment.GetEnvironmentVariables())
            variables[(string)pair.Key] = (string?)pair.Value ?? "";
        foreach (var pair in overrides)
            variables[pair.Key] = pair.Value;
        var text = new StringBuilder();
        foreach (var pair in variables)
            text.Append(pair.Key).Append('=').Append(pair.Value).Append('\0');
        text.Append('\0');
        return Marshal.StringToHGlobalUni(text.ToString());
    }

    /// <summary>One argument for a command line, as the C runtime reads it back.</summary>
    internal static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
            return argument;
        var text = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in argument)
        {
            if (c == '\\') { slashes++; continue; }
            text.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }
        return text.Append('\\', slashes * 2).Append('"').ToString();
    }

    public bool WaitForExit(int milliseconds) => WaitForSingleObject(_process, (uint)milliseconds) == 0;

    public void WaitForExit() => WaitForSingleObject(_process, 0xFFFFFFFF);

    public int ExitCode => GetExitCodeProcess(_process, out uint code) ? unchecked((int)code) : -1;

    /// <summary>Its CPU time so far, all its threads.</summary>
    public TimeSpan TotalProcessorTime => GetProcessTimes(_process, out _, out _, out long kernel, out long user)
        ? TimeSpan.FromTicks(kernel + user) : TimeSpan.Zero;

    public void Kill() => TerminateProcess(_process, 1);

    public void Dispose()
    {
        if (_process != IntPtr.Zero) CloseHandle(_process);
        _process = IntPtr.Zero;
        StandardOutput.Dispose();
        StandardError.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr Descriptor;
        public bool InheritHandle;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XCountChars, YCountChars, FillAttribute, Flags;
        public short ShowWindow, Reserved2Size;
        public IntPtr Reserved2, StdInput, StdOutput, StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, ref SecurityAttributes attributes, uint size);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetHandleInformation(SafeFileHandle handle, uint mask, uint flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string? application, StringBuilder command, IntPtr processAttributes, IntPtr threadAttributes,
        bool inherit, uint flags, IntPtr environment, string? directory, ref StartupInfo startup, out ProcessInformation info);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessAsUser(SafeAccessTokenHandle token, string? application, StringBuilder command, IntPtr processAttributes,
        IntPtr threadAttributes, bool inherit, uint flags, IntPtr environment, string? directory, ref StartupInfo startup, out ProcessInformation info);
    [DllImport("kernel32")]
    private static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32")]
    private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32")]
    private static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("kernel32")]
    private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32")]
    private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32")]
    private static extern uint GetConsoleOutputCP();
}

/// <summary>A Microsoft Defender scan of one file (MpCmdRun.exe, its command-line scanner), reporting without
/// removing anything.</summary>
internal static class DefenderScan
{
    internal enum Result { Clean, Threat, Failed }

    /// <summary>MpCmdRun.exe: the newest platform's (Defender updates itself there), else the one in Program Files.
    /// Null if there's none - Defender not installed.</summary>
    internal static string? Find()
    {
        string platforms = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows Defender", "Platform");
        if (Directory.Exists(platforms))
        {
            string? newest = Directory.EnumerateDirectories(platforms)
                .Select(d => (Path: Path.Combine(d, "MpCmdRun.exe"), Version: Version.TryParse(Path.GetFileName(d).Split('-')[0], out var v) ? v : new Version()))
                .Where(p => File.Exists(p.Path)).OrderByDescending(p => p.Version).Select(p => p.Path).FirstOrDefault();
            if (newest != null) return newest;
        }
        string programFiles = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string installed = Path.Combine(programFiles, "Windows Defender", "MpCmdRun.exe");
        return File.Exists(installed) ? installed : null;
    }

    /// <summary>Scans the file; output: what the scanner printed.</summary>
    internal static Result Scan(string scanner, string file, out string output)
    {
        var start = new ProcessStartInfo(scanner) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "-Scan", "-ScanType", "3", "-File", file, "-DisableRemediation" })
            start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start) ?? throw new IOException("MpCmdRun didn't start.");
            var error = process.StandardError.ReadToEndAsync();
            output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit((int)TimeSpan.FromMinutes(10).TotalMilliseconds))
            {
                process.Kill();
                output += "\n(scan timed out)";
                return Result.Failed;
            }
            output = (output + error.Result).Trim();
            return Interpret(process.ExitCode);
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            output = e.Message;
            return Result.Failed;
        }
    }

    /// <summary>MpCmdRun's exit code: 0 no threat found, 2 one found (with -DisableRemediation, left in place);
    /// anything else, the scan didn't complete (Defender off - another antivirus in charge - or an error).</summary>
    internal static Result Interpret(int exitCode) => exitCode switch { 0 => Result.Clean, 2 => Result.Threat, _ => Result.Failed };
}
