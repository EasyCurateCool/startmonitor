using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace IpMonitor;

public partial class AlertWindow : Window
{
    // ── Flash ─────────────────────────────────────────────────────────────
    private static readonly IBrush BrushHot  = Brush.Parse("#FF3333");
    private static readonly IBrush BrushDim  = Brush.Parse("#771111");
    private readonly DispatcherTimer _flashTimer;
    private bool _flashOn = true;

    // ── Auto-close countdown ──────────────────────────────────────────────
    private int _remaining = 15;
    private readonly DispatcherTimer _countdownTimer;

    // ── Constructors ──────────────────────────────────────────────────────
    public AlertWindow() : this("—", "未知") { }   // required by Avalonia XAML loader

    public AlertWindow(string ip, string country)
    {
        InitializeComponent();
        TxtAlertIp.Text      = ip;
        TxtAlertCountry.Text = country;

        // Center on primary screen after layout
        Loaded += (_, _) => CenterOnScreen();

        // Flash border + opacity every 500 ms
        _flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _flashTimer.Tick += OnFlash;
        _flashTimer.Start();

        // Countdown: auto-close in 15 s
        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += OnCountdown;
        _countdownTimer.Start();
        UpdateCountdownText();
    }

    // ── Centering ─────────────────────────────────────────────────────────
    private void CenterOnScreen()
    {
        var screen = Screens.Primary;
        if (screen is null) return;
        var area   = screen.WorkingArea;
        double dpi = screen.Scaling;
        int winW   = (int)(Bounds.Width  * dpi);
        int winH   = (int)(Bounds.Height * dpi);
        Position   = new PixelPoint(
            area.X + (area.Width  - winW) / 2,
            area.Y + (area.Height - winH) / 2);
    }

    // ── Flash effect ──────────────────────────────────────────────────────
    private void OnFlash(object? sender, EventArgs e)
    {
        _flashOn = !_flashOn;
        AlertCard.BorderBrush = _flashOn ? BrushHot : BrushDim;
        Opacity               = _flashOn ? 1.0 : 0.78;
    }

    // ── Auto-close countdown ──────────────────────────────────────────────
    private void OnCountdown(object? sender, EventArgs e)
    {
        _remaining--;
        if (_remaining <= 0) { Dismiss(); return; }
        UpdateCountdownText();
    }

    private void UpdateCountdownText() =>
        TxtAutoClose.Text = $"{_remaining} 秒后自动关闭";

    // ── Dismiss ───────────────────────────────────────────────────────────
    private void OnDismiss(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        Dismiss();

    private void Dismiss()
    {
        _flashTimer.Stop();
        _countdownTimer.Stop();
        Close();
    }
}
