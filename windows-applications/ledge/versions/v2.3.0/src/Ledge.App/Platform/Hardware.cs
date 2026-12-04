using System.Runtime.InteropServices;
using Ledge.Core;

namespace Ledge.App.Platform;

public sealed record GpuInfo(string Name, long DedicatedBytes, long SharedBytes);

public sealed record HardwareInfo(string Cpu, int Threads, long RamBytes, IReadOnlyList<GpuInfo> Gpus, IReadOnlyList<string> Npus, string Os)
{
    public static string Gb(long b) => b <= 0 ? "?" : b >= 1L << 30 ? $"{b / (double)(1L << 30):0.#} GB" : b >= 1L << 20 ? $"{b / (double)(1L << 20):0} MB" : $"{Math.Max(1, b / 1024)} KB";
}

/// <summary>Finds the CPU, memory, graphics cards (with their own memory) and NPUs. Reports only what Windows (or Linux) lists.</summary>
public static unsafe class HardwareDetector
{
    static HardwareInfo? s_cached;
    public static HardwareInfo Detect(bool refresh = false)
    {
        if (s_cached != null && !refresh) return s_cached;
        string cpu = ""; long ram = 0; var gpus = new List<GpuInfo>(); var npus = new List<string>();
        try { cpu = OperatingSystem.IsWindows() ? WinCpu() : LinuxCpu(); } catch (Exception ex) { Log.Error("cpu detect", ex); }
        try { ram = OperatingSystem.IsWindows() ? WinRam() : LinuxRam(); } catch (Exception ex) { Log.Error("ram detect", ex); }
        try { gpus = OperatingSystem.IsWindows() ? WinGpus() : LinuxGpus(); } catch (Exception ex) { Log.Error("gpu detect", ex); }
        try { npus = OperatingSystem.IsWindows() ? WinNpus() : LinuxNpus(); } catch (Exception ex) { Log.Error("npu detect", ex); }
        return s_cached = new HardwareInfo(cpu.Length > 0 ? cpu : "Unknown processor", Environment.ProcessorCount, ram, gpus, npus, RuntimeInformation.OSDescription);
    }

    // ------------------------------------------------------------------ Windows

    static string WinCpu()
    {
        if (!OperatingSystem.IsWindows()) return "";
        using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (k?.GetValue("ProcessorNameString") as string ?? "").Trim();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    static long WinRam()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)sizeof(MEMORYSTATUSEX) };
        return GlobalMemoryStatusEx(ref m) ? (long)m.ullTotalPhys : 0;
    }

    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow; public int LuidHigh; public uint Flags;
    }

    /// <summary>Graphics adapters through DXGI (the same list DirectX and DirectML use), with their dedicated memory.</summary>
    static List<GpuInfo> WinGpus()
    {
        var list = new List<GpuInfo>();
        var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
        if (CreateDXGIFactory1(ref iid, out var factory) < 0 || factory == IntPtr.Zero) return list;
        try
        {
            var fvt = *(IntPtr**)factory;
            var enumAdapters1 = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)fvt[12];
            for (uint i = 0; i < 16; i++)
            {
                IntPtr adapter;
                if (enumAdapters1(factory, i, &adapter) < 0 || adapter == IntPtr.Zero) break;
                try
                {
                    var avt = *(IntPtr**)adapter;
                    var getDesc1 = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)avt[10];
                    var buf = Marshal.AllocHGlobal(Marshal.SizeOf<DXGI_ADAPTER_DESC1>());
                    try
                    {
                        if (getDesc1(adapter, buf) >= 0)
                        {
                            var d = Marshal.PtrToStructure<DXGI_ADAPTER_DESC1>(buf);
                            const uint Software = 2;
                            if ((d.Flags & Software) == 0 && d.VendorId != 0x1414) // skip Microsoft Basic Render Driver
                                list.Add(new GpuInfo(d.Description.Trim(), (long)d.DedicatedVideoMemory, (long)d.SharedSystemMemory));
                        }
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
                finally { Marshal.Release(adapter); }
            }
        }
        finally { Marshal.Release(factory); }
        return list;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr set, ref SP_DEVINFO_DATA data, uint property, out uint regType, byte[] buffer, uint size, out uint required);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    /// <summary>NPUs are listed by Windows under "Neural processors" (device class ComputeAccelerator).</summary>
    static List<string> WinNpus()
    {
        var list = new List<string>();
        var cls = new Guid("f01a9d53-3ff6-48d2-9f97-c8a7004be10c");
        var set = SetupDiGetClassDevsW(ref cls, IntPtr.Zero, IntPtr.Zero, 0x2 /* DIGCF_PRESENT */);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return list;
        try
        {
            for (uint i = 0; ; i++)
            {
                var d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                if (!SetupDiEnumDeviceInfo(set, i, ref d)) break;
                var buf = new byte[1024];
                string name = "";
                foreach (var prop in new uint[] { 0x0C /* friendly name */, 0x00 /* description */ })
                    if (SetupDiGetDeviceRegistryPropertyW(set, ref d, prop, out _, buf, (uint)buf.Length, out _)) { name = System.Text.Encoding.Unicode.GetString(buf).TrimEnd('\0').Split('\0')[0]; if (name.Length > 0) break; }
                if (name.Length > 0 && !list.Contains(name)) list.Add(name);
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return list;
    }

    // ------------------------------------------------------------------ Linux (used for testing)

    static string LinuxCpu() => File.Exists("/proc/cpuinfo")
        ? File.ReadLines("/proc/cpuinfo").FirstOrDefault(l => l.StartsWith("model name"))?.Split(':', 2)[1].Trim() ?? "" : "";

    static long LinuxRam()
    {
        var l = File.Exists("/proc/meminfo") ? File.ReadLines("/proc/meminfo").FirstOrDefault(x => x.StartsWith("MemTotal:")) : null;
        return l != null && long.TryParse(new string(l.Where(char.IsDigit).ToArray()), out var kb) ? kb * 1024 : 0;
    }

    static List<GpuInfo> LinuxGpus()
    {
        var list = new List<GpuInfo>();
        if (Directory.Exists("/proc/driver/nvidia/gpus"))
            foreach (var d in Directory.EnumerateDirectories("/proc/driver/nvidia/gpus"))
            {
                var info = Path.Combine(d, "information");
                var model = File.Exists(info) ? File.ReadLines(info).FirstOrDefault(x => x.StartsWith("Model:"))?.Split(':', 2)[1].Trim() : null;
                if (model != null) list.Add(new GpuInfo(model, 0, 0));
            }
        if (Directory.Exists("/sys/class/drm"))
            foreach (var card in Directory.EnumerateDirectories("/sys/class/drm", "card?"))
            {
                var vram = Path.Combine(card, "device", "mem_info_vram_total");
                if (File.Exists(vram) && long.TryParse(File.ReadAllText(vram).Trim(), out var b)) list.Add(new GpuInfo("AMD graphics (" + Path.GetFileName(card) + ")", b, 0));
            }
        return list;
    }

    static List<string> LinuxNpus() => Directory.Exists("/sys/class/accel") ? Directory.EnumerateDirectories("/sys/class/accel").Select(Path.GetFileName).OfType<string>().ToList() : new();
}
