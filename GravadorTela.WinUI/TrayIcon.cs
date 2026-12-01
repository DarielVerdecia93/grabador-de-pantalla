using System.IO;
using System.Runtime.InteropServices;

namespace GravadorTela;

/// <summary>
/// Icono en la bandeja del sistema (junto al reloj) con menu de clic derecho.
/// Permite Grabar/Parar y mostrar la ventana sin tenerla abierta.
/// Usa las APIs Win32 Shell_NotifyIcon + menu de contexto.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    public event Action? ToggleRecord;   // clic en "Grabar/Parar"
    public event Action? ShowWindow;     // clic en "Mostrar" o doble clic
    public event Action? ExitApp;        // clic en "Salir"

    private readonly IntPtr _hwnd;
    private readonly uint _callbackMsg = 0x8001; // WM_APP+1
    private readonly uint _id = 1;
    private bool _added;
    private WndProcDelegate? _newProc;
    private IntPtr _oldProc;
    private bool _recording;

    public TrayIcon(IntPtr hwnd, string tooltip, string? iconPath)
    {
        _hwnd = hwnd;
        HookWndProc();
        AddIcon(tooltip, iconPath);
    }

    public void SetRecording(bool recording)
    {
        _recording = recording;
        UpdateTooltip(recording ? "Grabador — grabando…" : "Grabador de Pantalla");
    }

    // ---------- bandeja ----------
    private void AddIcon(string tooltip, string? iconPath)
    {
        var data = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = _id,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = _callbackMsg,
            hIcon = LoadIcon(iconPath),
            szTip = tooltip
        };
        _added = Shell_NotifyIcon(NIM_ADD, ref data);
    }

    private void UpdateTooltip(string tip)
    {
        if (!_added) return;
        var data = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = _id,
            uFlags = NIF_TIP,
            szTip = tip
        };
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    private IntPtr LoadIcon(string? path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                var h = LoadImage(IntPtr.Zero, path, IMAGE_ICON, 16, 16, LR_LOADFROMFILE);
                if (h != IntPtr.Zero) return h;
            }
        }
        catch { }
        return LoadIconW(IntPtr.Zero, (IntPtr)32512); // IDI_APPLICATION
    }

    // ---------- menu de contexto ----------
    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        AppendMenu(menu, 0, 1, _recording ? "Parar grabación" : "Grabar");
        AppendMenu(menu, 0, 2, "Mostrar ventana");
        AppendMenu(menu, MF_SEPARATOR, 0, "");
        AppendMenu(menu, 0, 3, "Salir");

        GetCursorPos(out POINT pt);
        SetForegroundWindow(_hwnd); // para que el menu se cierre al perder foco
        uint cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.x, pt.y, _hwnd, IntPtr.Zero);
        DestroyMenu(menu);

        switch (cmd)
        {
            case 1: ToggleRecord?.Invoke(); break;
            case 2: ShowWindow?.Invoke(); break;
            case 3: ExitApp?.Invoke(); break;
        }
    }

    // ---------- subclassing para recibir los clics ----------
    private void HookWndProc()
    {
        _newProc = WndProc;
        _oldProc = SetWindowLongPtr(_hwnd, GWLP_WNDPROC,
            Marshal.GetFunctionPointerForDelegate(_newProc));
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == _callbackMsg)
        {
            uint ev = (uint)(lParam.ToInt64() & 0xFFFF);
            if (ev == WM_RBUTTONUP || ev == WM_CONTEXTMENU) ShowMenu();
            else if (ev == WM_LBUTTONDBLCLK) ShowWindow?.Invoke();
        }
        return CallWindowProc(_oldProc, hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = new NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = _hwnd, uID = _id
            };
            Shell_NotifyIcon(NIM_DELETE, ref data);
            _added = false;
        }
        if (_oldProc != IntPtr.Zero)
            SetWindowLongPtr(_hwnd, GWLP_WNDPROC, _oldProc);
    }

    // ---------- P/Invoke ----------
    private const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    private const int NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4;
    private const uint WM_RBUTTONUP = 0x0205, WM_LBUTTONDBLCLK = 0x0203, WM_CONTEXTMENU = 0x007B;
    private const int GWLP_WNDPROC = -4;
    private const uint MF_SEPARATOR = 0x800;
    private const uint TPM_RETURNCMD = 0x0100, TPM_RIGHTBUTTON = 0x0002;
    private const uint IMAGE_ICON = 1, LR_LOADFROMFILE = 0x0010;

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x, y; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA data);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(IntPtr menu, uint flags, uint id, string item);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr lptpm);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImage(IntPtr h, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr LoadIconW(IntPtr h, IntPtr name);
    [DllImport("user32.dll")] private static extern IntPtr CallWindowProc(IntPtr proc, IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr newLong);
}
