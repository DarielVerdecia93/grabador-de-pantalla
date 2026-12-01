using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using WinRT.Interop;

namespace GravadorTela;

/// <summary>
/// Overlay a pantalla completa para elegir un área con el ratón.
/// Devuelve el rectángulo en píxeles del monitor, o null si se cancela.
/// </summary>
public sealed partial class CropOverlayWindow : Window
{
    private Point _start;
    private bool _dragging;
    private readonly int _monitorIndex;
    private readonly double _scale;

    public Rect? Result { get; private set; }
    public event Action? Finished;

    public CropOverlayWindow(int monitorIndex, DisplayInfo display)
    {
        InitializeComponent();
        _monitorIndex = monitorIndex;

        var appWin = GetAppWindow();
        appWin.SetPresenter(AppWindowPresenterKind.FullScreen);

        // Factor de escala (DPI) para convertir coordenadas de puntero a píxeles reales.
        uint dpi = GetDpiForWindow(WindowNative.GetWindowHandle(this));
        _scale = dpi / 96.0;

        Root.KeyDown += OnKeyDown;
        this.Activate();
    }

    private AppWindow GetAppWindow()
    {
        var hwnd = WindowNative.GetWindowHandle(this);
        return AppWindow.GetFromWindowId(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd));
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape)
        {
            Result = null;
            Finish();
        }
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _start = e.GetCurrentPoint(Root).Position;
        _dragging = true;
        SelectionBox.Visibility = Visibility.Visible;
        SizeChip.Visibility = Visibility.Visible;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        var p = e.GetCurrentPoint(Root).Position;
        double x = Math.Min(_start.X, p.X);
        double y = Math.Min(_start.Y, p.Y);
        double w = Math.Abs(p.X - _start.X);
        double h = Math.Abs(p.Y - _start.Y);

        SelectionBox.Margin = new Thickness(x, y, 0, 0);
        SelectionBox.Width = w;
        SelectionBox.Height = h;

        SizeChip.Margin = new Thickness(x, Math.Max(0, y - 30), 0, 0);
        SizeText.Text = $"{(int)(w * _scale)} × {(int)(h * _scale)}";
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;

        var p = e.GetCurrentPoint(Root).Position;
        int x = (int)(Math.Min(_start.X, p.X) * _scale);
        int y = (int)(Math.Min(_start.Y, p.Y) * _scale);
        int w = (int)(Math.Abs(p.X - _start.X) * _scale);
        int h = (int)(Math.Abs(p.Y - _start.Y) * _scale);

        // H.264 exige dimensiones pares.
        w -= w % 2; h -= h % 2;

        Result = (w >= 16 && h >= 16) ? new Rect(x, y, w, h) : null;
        Finish();
    }

    private void Finish()
    {
        Finished?.Invoke();
        this.Close();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
