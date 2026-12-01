using System.Runtime.InteropServices;

namespace GravadorTela;

/// <summary>
/// Atajo de teclado global (funciona aunque la app esté en segundo plano o en la bandeja).
/// Por defecto Ctrl+Alt+R para iniciar/parar la grabación.
/// Usa RegisterHotKey + intercepción de WM_HOTKEY en el WndProc de la ventana.
/// </summary>
public sealed class GlobalHotkey : IDisposable
{
    public event Action? Pressed;

    private readonly IntPtr _hwnd;
    private readonly int _id = 0xB001;
    private WndProcDelegate? _newProc;
    private IntPtr _oldProc;
    private bool _registered;

    private const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002;
    private const uint WM_HOTKEY = 0x0312;
    private const int GWLP_WNDPROC = -4;

    /// <summary>vk = codigo de tecla virtual (0x52 = 'R').</summary>
    public GlobalHotkey(IntPtr hwnd, uint vk = 0x52)
    {
        _hwnd = hwnd;
        _newProc = WndProc;
        _oldProc = SetWindowLongPtr(_hwnd, GWLP_WNDPROC,
            Marshal.GetFunctionPointerForDelegate(_newProc));
        _registered = RegisterHotKey(_hwnd, _id, MOD_CONTROL | MOD_ALT, vk);
    }

    public bool Registered => _registered;

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == _id)
            Pressed?.Invoke();
        return CallWindowProc(_oldProc, hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_registered) { UnregisterHotKey(_hwnd, _id); _registered = false; }
        if (_oldProc != IntPtr.Zero) SetWindowLongPtr(_hwnd, GWLP_WNDPROC, _oldProc);
    }

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mod, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] private static extern IntPtr CallWindowProc(IntPtr proc, IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr newLong);
}
