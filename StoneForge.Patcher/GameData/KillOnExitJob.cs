using System.Diagnostics;
using System.Runtime.InteropServices;

namespace StoneForge.Patcher;

/// <summary>A Windows job object that kills the processes in it when it's closed - including when the patcher
/// itself ends any other way (its console window closed, killed, crashed): Windows closes the handle then. So a
/// helper started for a long job (MSL patching can take an hour) never runs on orphaned.
/// With <paramref name="memoryLimit"/> (the MSL sandbox) it also confines what's in it: one process only (mod code
/// can't start others - and a process in it can't break away: the job doesn't allow it), committed memory capped,
/// no reading or writing the clipboard, no other processes' windows, no changing system settings or logging off.</summary>
internal sealed class KillOnExitJob : IDisposable
{
    private const int JobObjectBasicUIRestrictions = 4;
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JobObjectLimitActiveProcess = 0x8;
    private const uint JobObjectLimitKillOnJobClose = 0x2000;
    private const uint JobObjectLimitDieOnUnhandledException = 0x400;
    private const uint JobObjectLimitJobMemory = 0x200;
    // (HANDLES, READCLIPBOARD, WRITECLIPBOARD, SYSTEMPARAMETERS, DISPLAYSETTINGS, GLOBALATOMS, DESKTOP, EXITWINDOWS.)
    private const uint UiLimitAll = 0x1 | 0x2 | 0x4 | 0x8 | 0x10 | 0x20 | 0x40 | 0x80;

    private IntPtr _handle;

    /// <summary>Whether the sandbox's limits were set (false without them, or when Windows refused them - the job
    /// then still kills on close, if it could be made).</summary>
    public bool Limited { get; }

    public KillOnExitJob(ulong? memoryLimit = null)
    {
        _handle = CreateJobObject(IntPtr.Zero, null);
        if (_handle == IntPtr.Zero)
            return;
        if (memoryLimit is { } limit)
        {
            var limited = new ExtendedLimitInformation
            {
                BasicLimitInformation = new BasicLimitInformation
                {
                    LimitFlags = JobObjectLimitKillOnJobClose | JobObjectLimitActiveProcess | JobObjectLimitJobMemory | JobObjectLimitDieOnUnhandledException,
                    ActiveProcessLimit = 1,
                },
                JobMemoryLimit = (UIntPtr)limit,
            };
            Limited = Set(JobObjectExtendedLimitInformation, limited) && Set(JobObjectBasicUIRestrictions, new UiRestrictions { Class = UiLimitAll });
            if (Limited)
                return;
        }
        var info = new ExtendedLimitInformation { BasicLimitInformation = new BasicLimitInformation { LimitFlags = JobObjectLimitKillOnJobClose } };
        if (!Set(JobObjectExtendedLimitInformation, info))
            Dispose();
    }

    private bool Set<T>(int infoClass, T info) where T : struct
    {
        int size = Marshal.SizeOf<T>();
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(info, buffer, false);
            return SetInformationJobObject(_handle, infoClass, buffer, (uint)size);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>Puts the process in the job. False if the job couldn't be made or the process added (it then
    /// still runs, just without the guarantee).</summary>
    public bool Add(Process process) => Add(process.Handle);

    public bool Add(IntPtr process) => _handle != IntPtr.Zero && AssignProcessToJobObject(_handle, process);

    /// <summary>Ends every process in the job.</summary>
    public void Terminate()
    {
        if (_handle != IntPtr.Zero)
            TerminateJobObject(_handle, 1);
    }

    /// <summary>The most memory the job's processes had committed at once, in bytes (0 if unknown).</summary>
    public ulong PeakMemory()
    {
        if (_handle == IntPtr.Zero)
            return 0;
        int size = Marshal.SizeOf<ExtendedLimitInformation>();
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!QueryInformationJobObject(_handle, JobObjectExtendedLimitInformation, buffer, (uint)size, IntPtr.Zero))
                return 0;
            return (ulong)Marshal.PtrToStructure<ExtendedLimitInformation>(buffer).PeakJobMemoryUsed;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
            CloseHandle(_handle);
        _handle = IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UiRestrictions
    {
        public uint Class;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimitInformation
    {
        public BasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool QueryInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length, IntPtr returned);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool TerminateJobObject(IntPtr job, uint exitCode);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
