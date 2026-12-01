using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Composition.SystemBackdrops;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace GravadorTela;

public sealed partial class MainWindow : Window
{
    private ScreenRecorder? _recorder;
    private bool _isRecording;
    private string _currentFile = "";
    private string _outputFolder;
    private List<DisplayInfo> _displays = new();
    private Settings _settings = new();

    public MainWindow()
    {
        InitializeComponent();

        _settings = Settings.Load();

        SetupModernTitleBar();
        SetWindowIcon();

        _outputFolder = _settings.OutputFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        FolderBox.Text = _outputFolder;

        LoadMonitors();
        ApplySavedOptions();

        // Restaurar posicion cuando la ventana ya existe (en el constructor no toma efecto).
        Activated += OnFirstActivated;
        AppWindow.Closing += OnClosing;

        SetupTray();
    }

    private TrayIcon? _tray;
    private GlobalHotkey? _hotkey;
    private bool _reallyExit;
    private Rect? _crop;

    private void SetupTray()
    {
        var hwnd = WindowNative.GetWindowHandle(this);
        var ico = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
        _tray = new TrayIcon(hwnd, "Grabador de Pantalla", ico);
        _tray.ToggleRecord += () => DispatcherQueue.TryEnqueue(() => OnRecordClick(this, new RoutedEventArgs()));
        _tray.ShowWindow += () => DispatcherQueue.TryEnqueue(ShowFromTray);
        _tray.ExitApp += () => DispatcherQueue.TryEnqueue(() => { _reallyExit = true; Close(); });

        // Atajo global Ctrl+Alt+R: iniciar/parar aunque la app este oculta.
        _hotkey = new GlobalHotkey(hwnd);
        _hotkey.Pressed += () => DispatcherQueue.TryEnqueue(() => OnRecordClick(this, new RoutedEventArgs()));
    }

    private async void OnPickCrop(object sender, RoutedEventArgs e)
    {
        int monitor = MonitorBox.SelectedIndex >= 0 ? MonitorBox.SelectedIndex : 0;
        if (monitor >= _displays.Count) return;

        var overlay = new CropOverlayWindow(monitor, _displays[monitor]);
        var tcs = new TaskCompletionSource();
        overlay.Finished += () => tcs.TrySetResult();
        await tcs.Task;

        _crop = overlay.Result;
        CropLabel.Text = _crop is { } c
            ? $"Área: {c.Width}×{c.Height} en ({c.X},{c.Y})"
            : "Área: pantalla completa";
    }

    private void ShowFromTray()
    {
        AppWin.Show();
        Microsoft.UI.Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this));
        this.Activate();
    }

    /// <summary>Al cerrar con la X, ocultar a la bandeja en vez de salir.</summary>
    private void OnClosing(Microsoft.UI.Windowing.AppWindow sender,
                           Microsoft.UI.Windowing.AppWindowClosingEventArgs e)
    {
        SaveSettings();
        if (!_reallyExit)
        {
            e.Cancel = true;
            AppWin.Hide();
        }
        else
        {
            _hotkey?.Dispose();
            _tray?.Dispose();
        }
    }

    private bool _restored;
    private void OnFirstActivated(object sender, WindowActivatedEventArgs e)
    {
        if (_restored) return;
        _restored = true;
        RestoreWindowPosition();
    }

    private Microsoft.UI.Windowing.AppWindow AppWin =>
        Microsoft.UI.Windowing.AppWindow.GetFromWindowId(
            Microsoft.UI.Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this)));

    private void RestoreWindowPosition()
    {
        var w = _settings.WinWidth ?? 460;
        var h = _settings.WinHeight ?? 560;
        AppWin.Resize(new Windows.Graphics.SizeInt32(w, h));

        if (_settings.WinX is int x && _settings.WinY is int y)
        {
            // Si la posicion guardada quedo fuera de las pantallas actuales, centra.
            var area = Microsoft.UI.Windowing.DisplayArea.GetFromPoint(
                new Windows.Graphics.PointInt32(x, y),
                Microsoft.UI.Windowing.DisplayAreaFallback.Nearest);
            var wa = area.WorkArea;
            bool visible = x + 80 < wa.X + wa.Width && x + w - 80 > wa.X
                        && y + 20 < wa.Y + wa.Height && y >= wa.Y - 4;
            if (visible)
                AppWin.Move(new Windows.Graphics.PointInt32(x, y));
            else
                AppWin.Move(new Windows.Graphics.PointInt32(
                    wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2));
        }
    }

    private void SetWindowIcon()
    {
        try
        {
            var ico = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(ico)) AppWin.SetIcon(ico);
        }
        catch { }
    }

    private void ApplySavedOptions()
    {
        if (_settings.MonitorIndex >= 0 && _settings.MonitorIndex < MonitorBox.Items.Count)
            MonitorBox.SelectedIndex = _settings.MonitorIndex;

        FpsBox.SelectedIndex = _settings.Fps switch { 24 => 0, 60 => 2, _ => 1 };
        AudioCheck.IsChecked = _settings.CaptureAudio;
        MicCheck.IsChecked = _settings.CaptureMic;
        EncoderBox.SelectedIndex = (int)_settings.EncoderMode is >= 0 and <= 2 ? (int)_settings.EncoderMode : 0;
        CountdownCheck.IsChecked = _settings.Countdown;
        CountdownBox.SelectedIndex = _settings.CountdownIndex is >= 0 and <= 2 ? _settings.CountdownIndex : 1;
    }

    private void SaveSettings()
    {
        try
        {
            var pos = AppWin.Position;
            var size = AppWin.Size;
            _settings.WinX = pos.X;
            _settings.WinY = pos.Y;
            _settings.WinWidth = size.Width;
            _settings.WinHeight = size.Height;
            _settings.MonitorIndex = MonitorBox.SelectedIndex;
            _settings.Fps = int.Parse((string)((ComboBoxItem)FpsBox.SelectedItem).Content);
            _settings.CaptureAudio = AudioCheck.IsChecked == true;
            _settings.CaptureMic = MicCheck.IsChecked == true;
            _settings.OutputFolder = _outputFolder;
            _settings.EncoderMode = (EncoderMode)EncoderBox.SelectedIndex;
            _settings.Countdown = CountdownCheck.IsChecked == true;
            _settings.CountdownIndex = CountdownBox.SelectedIndex;
            _settings.Save();
        }
        catch { }
    }

    /// <summary>Fondo Mica + barra de titulo extendida, estilo Windows 11.</summary>
    private void SetupModernTitleBar()
    {
        if (MicaController.IsSupported())
            SystemBackdrop = new MicaBackdrop();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
    }

    private void LoadMonitors()
    {
        _displays = DisplayEnumerator.List();
        MonitorBox.Items.Clear();
        foreach (var d in _displays)
            MonitorBox.Items.Add(d.Display);
        if (MonitorBox.Items.Count > 0 && MonitorBox.SelectedIndex < 0)
            MonitorBox.SelectedIndex = 0;
    }

    private async void OnPickFolder(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.VideosLibrary };
        picker.FileTypeFilter.Add("*");

        var hwnd = WindowNative.GetWindowHandle(this);
        InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            _outputFolder = folder.Path;
            FolderBox.Text = _outputFolder;
        }
    }

    private void OnRecordClick(object sender, RoutedEventArgs e)
    {
        if (!_isRecording) StartRecording();
        else StopRecording();
    }

    private async void StartRecording()
    {
        // Cuenta atras opcional antes de empezar.
        if (CountdownCheck.IsChecked == true)
        {
            int secs = CountdownBox.SelectedIndex switch { 0 => 3, 2 => 10, _ => 5 };
            SetOptionsEnabled(false);
            RecordButton.IsEnabled = false;
            for (int s = secs; s > 0; s--)
            {
                RecText.Text = s.ToString();
                StatusLabel.Text = $"Empieza en {s}…";
                await Task.Delay(1000);
            }
            RecordButton.IsEnabled = true;
        }

        try
        {
            int fps = int.Parse((string)((ComboBoxItem)FpsBox.SelectedItem).Content);
            int monitor = MonitorBox.SelectedIndex >= 0 ? _displays[MonitorBox.SelectedIndex].Index : 0;
            bool sysAudio = AudioCheck.IsChecked == true;
            bool mic = MicCheck.IsChecked == true;
            var mode = (EncoderMode)EncoderBox.SelectedIndex;

            Directory.CreateDirectory(_outputFolder);
            _currentFile = Path.Combine(_outputFolder, $"Grabacion_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");

            _recorder = new ScreenRecorder();
            _recorder.Start(_currentFile, fps, monitor, sysAudio, mic, mode, _crop);

            _isRecording = true;
            SetRecordingVisual(true);
            EncoderLabel.Text = $"Codificando con: {_recorder.EncoderName}";
            StatusLabel.Text = "Grabando…";
            SetOptionsEnabled(false);
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"Error: {ex.Message}";
            CleanupAfterError();
        }
    }

    private void StopRecording()
    {
        try
        {
            _recorder?.Stop();
            var err = _recorder?.LastError;
            var frames = _recorder?.FramesWritten ?? 0;
            _recorder = null;
            StatusLabel.Text = err != null
                ? $"Guardado con avisos ({frames} fotogramas): {err}"
                : $"Guardado: {Path.GetFileName(_currentFile)} ({frames} fotogramas)";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"Error al guardar: {ex.Message}";
        }
        finally
        {
            _isRecording = false;
            SetRecordingVisual(false);
            SetOptionsEnabled(true);
        }
    }

    /// <summary>Cambia el boton entre "Grabar" (punto) y "Parar" (cuadrado).</summary>
    private void SetRecordingVisual(bool recording)
    {
        RecText.Text = recording ? "Parar" : "Grabar";
        RecDot.CornerRadius = new CornerRadius(recording ? 2 : 7);
        _tray?.SetRecording(recording);
        RecordButton.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
            recording
                ? Windows.UI.Color.FromArgb(255, 90, 90, 96)
                : Windows.UI.Color.FromArgb(255, 226, 59, 59));
    }

    private void SetOptionsEnabled(bool on)
    {
        FpsBox.IsEnabled = on;
        MonitorBox.IsEnabled = on;
        FolderButton.IsEnabled = on;
        AudioCheck.IsEnabled = on;
        MicCheck.IsEnabled = on;
        EncoderBox.IsEnabled = on;
        CountdownCheck.IsEnabled = on;
        CountdownBox.IsEnabled = on;
        CropButton.IsEnabled = on;
    }

    private void CleanupAfterError()
    {
        _recorder?.Dispose();
        _recorder = null;
        _isRecording = false;
        SetRecordingVisual(false);
        SetOptionsEnabled(true);
    }
}
