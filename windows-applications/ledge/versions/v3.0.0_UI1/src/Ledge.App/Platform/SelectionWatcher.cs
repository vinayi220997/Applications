using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace Ledge.App.Platform;

/// <summary>
/// Reads the text currently selected in the focused app through Windows UI Automation (the accessibility API),
/// without touching the clipboard. Runs on its own MTA thread and raises <see cref="Changed"/> on the UI thread.
/// Uses raw COM vtable calls so no interop assemblies are needed.
/// </summary>
public sealed unsafe class SelectionWatcher : IDisposable
{
    public sealed record Selection(string Text, string? ProcessExe, IntPtr Window);

    public event Action<Selection?>? Changed;
    public Selection? Current { get; private set; }
    public bool Available { get; private set; }

    readonly Thread _thread;
    volatile bool _stop;
    readonly uint _ownPid = (uint)Environment.ProcessId;

    static readonly Guid CLSID_CUIAutomation = new("ff48dba4-60ef-4201-aa87-54103eef594e");
    static readonly Guid IID_IUIAutomation = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");
    const int UIA_TextPatternId = 10014;
    const int UIA_IsPasswordPropertyId = 30019;
    const int MaxChars = 20000;

    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint coInit);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    [DllImport("ole32.dll")] static extern int CoCreateInstance(in Guid clsid, IntPtr outer, uint ctx, in Guid iid, out IntPtr ppv);
    [DllImport("oleaut32.dll")] static extern void SysFreeString(IntPtr bstr);
    [DllImport("oleaut32.dll")] static extern int VariantClear(void* v);

    public SelectionWatcher()
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = "Ledge selection watcher" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    static IntPtr Slot(IntPtr obj, int index) => (*(IntPtr**)obj)[index];
    static void Release(IntPtr obj) { if (obj != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(obj, 2))(obj); }

    void Loop()
    {
        CoInitializeEx(IntPtr.Zero, 0 /*COINIT_MULTITHREADED*/);
        IntPtr uia = IntPtr.Zero;
        try
        {
            if (CoCreateInstance(CLSID_CUIAutomation, IntPtr.Zero, 1 /*INPROC*/, IID_IUIAutomation, out uia) != 0 || uia == IntPtr.Zero)
            {
                Log.Info("UI Automation not available; selected-text actions are off");
                return;
            }
            Available = true;
            string? last = null;
            var failures = 0;
            while (!_stop)
            {
                Thread.Sleep(450);
                Selection? sel = null;
                try
                {
                    var fg = Native.GetForegroundWindow();
                    Native.GetWindowThreadProcessId(fg, out var pid);
                    if (pid == _ownPid) continue; // keep the last selection while the user works in Ledge
                    var text = ReadSelection(uia);
                    if (!string.IsNullOrWhiteSpace(text)) sel = new Selection(text, ProcessName(pid), fg);
                    failures = 0;
                }
                catch (Exception ex)
                {
                    if (++failures == 5) Log.Error("selection watcher", ex);
                }
                var key = sel?.Text;
                if (key == last) continue;
                last = key;
                Current = sel;
                Dispatcher.UIThread.Post(() => Changed?.Invoke(sel));
            }
        }
        finally
        {
            Release(uia);
            CoUninitialize();
        }
    }

    static string? ProcessName(uint pid)
    {
        try { return System.Diagnostics.Process.GetProcessById((int)pid).ProcessName + ".exe"; } catch { return null; }
    }

    static string? ReadSelection(IntPtr uia)
    {
        IntPtr element = IntPtr.Zero, pattern = IntPtr.Zero, ranges = IntPtr.Zero, range = IntPtr.Zero;
        try
        {
            // IUIAutomation::GetFocusedElement (slot 8)
            if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(uia, 8))(uia, &element) != 0 || element == IntPtr.Zero) return null;

            // Never read password boxes: IUIAutomationElement::GetCurrentPropertyValue (slot 10)
            var variant = stackalloc byte[24];
            new Span<byte>(variant, 24).Clear();
            if (((delegate* unmanaged[Stdcall]<IntPtr, int, void*, int>)Slot(element, 10))(element, UIA_IsPasswordPropertyId, variant) == 0)
            {
                var vt = *(ushort*)variant;
                var isPassword = vt == 11 /*VT_BOOL*/ && *(short*)(variant + 8) != 0;
                VariantClear(variant);
                if (isPassword) return null;
            }

            // IUIAutomationElement::GetCurrentPattern (slot 16)
            if (((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int>)Slot(element, 16))(element, UIA_TextPatternId, &pattern) != 0 || pattern == IntPtr.Zero) return null;
            // IUIAutomationTextPattern::GetSelection (slot 5)
            if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(pattern, 5))(pattern, &ranges) != 0 || ranges == IntPtr.Zero) return null;
            int length;
            // IUIAutomationTextRangeArray::get_Length (3), GetElement (4)
            if (((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(ranges, 3))(ranges, &length) != 0 || length < 1) return null;
            if (((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int>)Slot(ranges, 4))(ranges, 0, &range) != 0 || range == IntPtr.Zero) return null;
            IntPtr bstr;
            // IUIAutomationTextRange::GetText (slot 12)
            if (((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int>)Slot(range, 12))(range, MaxChars, &bstr) != 0 || bstr == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringBSTR(bstr); }
            finally { SysFreeString(bstr); }
        }
        finally
        {
            Release(range); Release(ranges); Release(pattern); Release(element);
        }
    }

    public void Dispose() => _stop = true;
}
