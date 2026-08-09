using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Astra.Core.Models;

namespace Astra.Agent.SystemMonitor;

public sealed class SystemMonitorService
{
    private readonly object _lock = new();
    private ulong _previousIdleTime;
    private ulong _previousKernelTime;
    private ulong _previousUserTime;
    private bool _hasCpuSample;

    public SystemStatus GetStatus()
    {
        lock (_lock)
        {
            var cpuUsage = ReadCpuUsage();
            var memory = ReadMemoryStatus();
            var totalMb = BytesToMegabytes(memory.TotalPhysical);
            var availableMb = BytesToMegabytes(memory.AvailablePhysical);
            var usedMb = Math.Max(0, totalMb - availableMb);
            var memoryUsage = totalMb > 0 ? usedMb / totalMb * 100 : 0;

            return new SystemStatus
            {
                CpuUsage = Math.Round(cpuUsage, 1),
                MemoryUsage = Math.Round(memoryUsage, 1),
                MemoryTotalMb = Math.Round(totalMb, 0),
                MemoryUsedMb = Math.Round(usedMb, 0),
                IsOnline = System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable(),
                ProcessCount = GetProcessCount(),
                BatteryPercent = ReadBatteryPercent(),
                GpuUsage = null,
                Timestamp = DateTime.Now,
            };
        }
    }

    private double ReadCpuUsage()
    {
        if (!GetSystemTimes(out var idleTime, out var kernelTime, out var userTime))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GetSystemTimes failed");

        var idle = ToUInt64(idleTime);
        var kernel = ToUInt64(kernelTime);
        var user = ToUInt64(userTime);

        if (!_hasCpuSample)
        {
            _previousIdleTime = idle;
            _previousKernelTime = kernel;
            _previousUserTime = user;
            _hasCpuSample = true;
            return 0;
        }

        var idleDelta = idle - _previousIdleTime;
        var kernelDelta = kernel - _previousKernelTime;
        var userDelta = user - _previousUserTime;
        var totalDelta = kernelDelta + userDelta;

        _previousIdleTime = idle;
        _previousKernelTime = kernel;
        _previousUserTime = user;

        if (totalDelta == 0) return 0;
        return Math.Clamp((totalDelta - idleDelta) * 100.0 / totalDelta, 0, 100);
    }

    private static MemoryStatus ReadMemoryStatus()
    {
        var status = new MemoryStatus
        {
            Length = (uint)Marshal.SizeOf<MemoryStatus>(),
        };

        if (!GlobalMemoryStatusEx(ref status))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GlobalMemoryStatusEx failed");

        return status;
    }

    private static double? ReadBatteryPercent()
    {
        if (!GetSystemPowerStatus(out var status) || status.BatteryLifePercent == byte.MaxValue)
            return null;

        return status.BatteryLifePercent;
    }

    private static int GetProcessCount()
    {
        var processes = Process.GetProcesses();
        try
        {
            return processes.Length;
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    private static ulong ToUInt64(FileTime time) =>
        ((ulong)time.HighDateTime << 32) | time.LowDateTime;

    private static double BytesToMegabytes(ulong bytes) => bytes / (1024.0 * 1024.0);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(
        out FileTime idleTime,
        out FileTime kernelTime,
        out FileTime userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus buffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }
}
