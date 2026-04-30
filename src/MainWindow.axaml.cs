using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace IpMonitor;

public partial class MainWindow : Window
{
    // ═══════════════════════════════════════════════════════════════════════
    //  Win32 helper
    // ═══════════════════════════════════════════════════════════════════════
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint pt);

    // ═══════════════════════════════════════════════════════════════════════
    //  Constants
    // ═══════════════════════════════════════════════════════════════════════
    private const int IpCheckIntervalSec = 30;

    private static readonly TimeZoneInfo BeijingTz =
        TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");

    // Dock behaviour
    private const int PeekPx       = 6;   // physical px visible when collapsed
    private const int TriggerPx    = 12;  // mouse Y from screen top to expand
    private const int SlideStepPx  = 18;  // physical px moved per slide tick
    private const int SlideMs      = 14;  // slide timer interval (≈70 fps)
    private const int HideDelayMs  = 1600;// ms idle before auto-collapse

    private static readonly string[] AlertRegions =
    {
        "中国", "中国香港", "香港", "中国澳门", "澳门", "中国台湾", "台湾",
        "China",
        "Hong Kong", "Macau", "Macao",
        "Hong Kong SAR", "Macao SAR",
        "Taiwan", "Taiwan, Province of China"
    };

    // ═══════════════════════════════════════════════════════════════════════
    //  Fields
    // ═══════════════════════════════════════════════════════════════════════

    // HTTP
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private CancellationTokenSource _cts = new();
    private bool _fetching;

    // Timers
    private readonly DispatcherTimer _ipTimer;
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _slideTimer;   // animates Y during dock slide
    private readonly DispatcherTimer _hoverTimer;   // polls mouse position when docked
    private readonly DispatcherTimer _hideTimer;    // delay before collapsing

    // Dock state
    private bool _docked       = false;
    private bool _dockExpanded = false; // true = fully visible, false = collapsed (peek strip)
    private int  _slideTargetY = 0;
    private int  _screenTopY   = 0;     // physical px, top of primary screen
    private int  _screenLeftX  = 0;     // physical px, left of primary screen
    private int  _screenWidth  = 0;     // physical px, width of primary screen
    private int  _winPixelH    = 0;     // physical px, cached window height

    // Right-edge anchor (when free-floating)
    private int  _rightEdgePx;
    private bool _rightEdgeReady;

    // Drag
    private bool  _dragging;
    private Point _dragClickOffset;

    // Alert dedup
    private string _lastKnownCountry = "";
    private bool _claudeKillAttempted;

    // ═══════════════════════════════════════════════════════════════════════
    //  Constructor
    // ═══════════════════════════════════════════════════════════════════════
    public MainWindow()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            CacheScreenMetrics();
            PlaceTopRight();
            TickClock();
            _ = FetchIpAsync();
        };

        // When window auto-resizes (SizeToContent), keep right edge pinned
        // while free-floating; re-cache height while docked.
        SizeChanged += (_, _) =>
        {
            CacheWindowHeight();
            if (!_docked && _rightEdgeReady && !_dragging)
                PinRightEdge();
        };

        // ── IP refresh ────────────────────────────────────────────────────
        _ipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(IpCheckIntervalSec) };
        _ipTimer.Tick += (_, _) => _ = FetchIpAsync();
        _ipTimer.Start();

        // ── Clock: 30 s tick ──────────────────────────────────────────────
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _clockTimer.Tick += (_, _) => TickClock();
        _clockTimer.Start();

        // ── Slide animation timer ─────────────────────────────────────────
        _slideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SlideMs) };
        _slideTimer.Tick += OnSlideTick;

        // ── Hover poll timer (active only when docked) ────────────────────
        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _hoverTimer.Tick += OnHoverPoll;

        // ── Hide delay timer (one-shot) ───────────────────────────────────
        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HideDelayMs) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (_docked && _dockExpanded) CollapseDock();
        };
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Screen / window metrics
    // ═══════════════════════════════════════════════════════════════════════
    private void CacheScreenMetrics()
    {
        var screen = Screens.Primary;
        if (screen is null) return;
        _screenTopY  = screen.Bounds.Y;       // physical px (usually 0)
        _screenLeftX = screen.Bounds.X;
        _screenWidth = screen.Bounds.Width;
        CacheWindowHeight();
    }

    private void CacheWindowHeight()
    {
        double dpi = Screens.Primary?.Scaling ?? 1.0;
        int h = (int)(Bounds.Height * dpi);
        if (h > 0) _winPixelH = h;
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Free-floating position helpers
    // ═══════════════════════════════════════════════════════════════════════
    private void PlaceTopRight()
    {
        var screen = Screens.Primary;
        if (screen is null) return;
        var area   = screen.WorkingArea;
        double dpi = screen.Scaling;
        int margin = (int)(16 * dpi);

        _rightEdgePx    = area.X + area.Width - margin;
        _rightEdgeReady = true;

        int winW = (int)(Bounds.Width * dpi);
        Position = new PixelPoint(_rightEdgePx - winW, area.Y + margin);
    }

    private void PinRightEdge()
    {
        double dpi = Screens.Primary?.Scaling ?? 1.0;
        int winW = (int)(Bounds.Width * dpi);
        Position = new PixelPoint(_rightEdgePx - winW, Position.Y);
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Clock
    // ═══════════════════════════════════════════════════════════════════════
    private void TickClock() =>
        TxtClock.Text = TimeZoneInfo
            .ConvertTimeFromUtc(DateTime.UtcNow, BeijingTz)
            .ToString("HH:mm");

    // ═══════════════════════════════════════════════════════════════════════
    //  IP fetch — multi-source concurrent race
    // ═══════════════════════════════════════════════════════════════════════

    /// <summary>Each source knows how to parse its own JSON into (ip, country).</summary>
    private static readonly (string url, Func<JsonElement, (string? ip, string? country)> parse)[] ApiSources =
    [
        // 1. ip-api.com  — HTTP, returns zh-CN names with &lang=zh-CN
        ("http://ip-api.com/json/?fields=status,query,country&lang=zh-CN",
         static root => root.GetProperty("status").GetString() == "success"
             ? (root.GetProperty("query").GetString(), root.GetProperty("country").GetString())
             : (null, null)),

        // 2. ipwho.is  — HTTPS, English names
        ("https://ipwho.is/",
         static root => root.TryGetProperty("success", out var s) && s.GetBoolean()
             ? (root.GetProperty("ip").GetString(),
                root.GetProperty("country").GetString())
             : (null, null)),

        // 3. ipapi.co  — HTTPS, English names
        ("https://ipapi.co/json/",
         static root => root.TryGetProperty("ip", out _)
             ? (root.GetProperty("ip").GetString(),
                root.GetProperty("country_name").GetString())
             : (null, null)),

        // 4. ipinfo.io  — HTTPS, English names
        ("https://ipinfo.io/json",
         static root => root.TryGetProperty("ip", out _)
             ? (root.GetProperty("ip").GetString(),
                root.GetProperty("country").GetString())
             : (null, null)),
    ];

    private async Task FetchIpAsync()
    {
        if (_fetching) return;
        _fetching = true;
        _cts.Cancel(); _cts.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        try
        {
            var tasks = ApiSources.Select(src => QueryOneAsync(src.url, src.parse, token)).ToArray();
            var first = await Task.WhenAny(tasks).ConfigureAwait(false);

            _cts.Cancel();

            var (ip, country) = await first.ConfigureAwait(false);
            if (ip is not null && country is not null)
            {
                PostUi(() =>
                {
                    ShowSuccess(ip, country);
                    CheckAlert(ip, country);
                });
            }
            else
            {
                PostUi(() =>
                {
                    ShowError("查询失败");
                    KillClaudeIfNotAttempted("—", "查询失败");
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (HttpRequestException)
        {
            PostUi(() =>
            {
                ShowError("网络不可用");
                KillClaudeIfNotAttempted("—", "网络不可用");
            });
        }
        catch
        {
            PostUi(() =>
            {
                ShowError("出错");
                KillClaudeIfNotAttempted("—", "出错");
            });
        }
        finally { _fetching = false; }
    }

    private static async Task<(string? ip, string? country)> QueryOneAsync(
        string url,
        Func<JsonElement, (string? ip, string? country)> parse,
        CancellationToken token)
    {
        using var resp = await Http.GetAsync(url, token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: token).ConfigureAwait(false);
        return parse(doc.RootElement);
    }

    private static void PostUi(Action a) =>
        Dispatcher.UIThread.Post(a, DispatcherPriority.Render);

    // ── UI setters ────────────────────────────────────────────────────────
    private void ShowSuccess(string ip, string country)
    {
        TxtIp.Text            = ip;
        TxtCountry.Text       = country;
        TxtCountry.Foreground = Brush.Parse("#00D4FF");
        WriteLog(ip, country);
    }

    private void ShowError(string msg)
    {
        TxtIp.Text            = "—";
        TxtCountry.Text       = msg;
        TxtCountry.Foreground = Brush.Parse("#FF8866");
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Logging
    // ═══════════════════════════════════════════════════════════════════════
    private static readonly string LogDir = Path.Combine(
        AppContext.BaseDirectory, "log");

    private static void WriteLog(string ip, string country)
    {
        try
        {
            Directory.CreateDirectory(LogDir);
            var now   = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BeijingTz);
            string ts = now.ToString("yyyy-MM-dd HH:mm:ss");
            string line = $"{ts}/{country}/{ip}/";
            string file = Path.Combine(LogDir, $"log_{now:yyyy-MM-dd}.txt");
            File.AppendAllText(file, line + Environment.NewLine);
        }
        catch
        {
            // Logging failure should not affect normal operation
        }
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Alert logic
    // ═══════════════════════════════════════════════════════════════════════
    private static bool IsRestrictedRegion(string country)
    {
        foreach (string region in AlertRegions)
        {
            if (country.Contains(region, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private void CheckAlert(string ip, string country)
    {
        bool isRestricted  = IsRestrictedRegion(country);

        if (isRestricted && country != _lastKnownCountry)
        {
            KillClaudeIfNotAttempted(ip, country);

            var alert = new AlertWindow(ip, country);
            alert.Show();
        }

        _lastKnownCountry = country;
    }

    private void KillClaudeIfNotAttempted(string ip, string reason)
    {
        if (_claudeKillAttempted) return;
        KillClaudeProcesses(ip, reason);
        _claudeKillAttempted = true;
    }

    private void KillClaudeProcesses(string ip, string country)
    {
        try
        {
            var killed = new List<string>();
            var failed = new List<string>();

            foreach (var proc in Process.GetProcesses())
            {
                string info;
                try
                {
                    if (!proc.ProcessName.Contains("claude", StringComparison.OrdinalIgnoreCase))
                        continue;
                    info = $"{proc.ProcessName} (PID: {proc.Id})";
                }
                catch (InvalidOperationException) { continue; }

                try
                {
                    proc.Kill();
                    killed.Add(info);
                }
                catch
                {
                    failed.Add(info);
                }
            }

            if (killed.Count > 0)
                WriteKillLog(ip, country, killed);

            if (killed.Count > 0 || failed.Count > 0)
                ShowKillResultPopup(killed, failed);
        }
        catch { }
    }

    private void ShowKillResultPopup(List<string> killed, List<string> failed)
    {
        var stack = new StackPanel { Spacing = 10, Margin = new Thickness(24, 18, 24, 20) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        header.Children.Add(new TextBlock
        {
            Text = "⚠",
            FontSize = 22,
            Foreground = Brush.Parse("#FFAA00"),
            VerticalAlignment = VerticalAlignment.Center
        });
        header.Children.Add(new TextBlock
        {
            Text = "Claude 进程管理",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#FFCC66"),
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(header);

        stack.Children.Add(new Border { Height = 1, Background = Brush.Parse("#44FFAA00") });

        if (killed.Count > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = $"已成功终止 {killed.Count} 个进程：",
                Foreground = Brush.Parse("#66FF66"),
                FontSize = 13
            });
            foreach (var k in killed)
                stack.Children.Add(new TextBlock
                {
                    Text = $"  ✓ {k}",
                    Foreground = Brush.Parse("#88FF88"),
                    FontSize = 12,
                    FontFamily = new FontFamily("Consolas,Courier New,Monospace")
                });
        }

        if (failed.Count > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = $"终止失败 {failed.Count} 个进程（可能需要管理员权限）：",
                Foreground = Brush.Parse("#FF8866"),
                FontSize = 13
            });
            foreach (var f in failed)
                stack.Children.Add(new TextBlock
                {
                    Text = $"  ✕ {f}",
                    Foreground = Brush.Parse("#FF6655"),
                    FontSize = 12,
                    FontFamily = new FontFamily("Consolas,Courier New,Monospace")
                });
        }

        var btn = new Button
        {
            Content = "  确定  ",
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#33FFAA00"),
            Foreground = Brush.Parse("#FFCC66"),
            BorderBrush = Brush.Parse("#44FFAA00"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 8),
            FontSize = 14,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        var popup = new Window
        {
            Title = "Claude 进程管理",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true,
            ShowInTaskbar = true,
            Background = Brushes.Transparent,
            SystemDecorations = SystemDecorations.None,
            Content = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderBrush = failed.Count > 0 ? Brush.Parse("#FF8800") : Brush.Parse("#00CC66"),
                BorderThickness = new Thickness(2),
                Background = new SolidColorBrush(Color.Parse("#F21A1A2E")),
                Child = stack
            }
        };

        btn.Click += (_, _) => popup.Close();
        stack.Children.Add(btn);
        popup.Show();
    }

    private static void WriteKillLog(string ip, string country, List<string> killed)
    {
        try
        {
            Directory.CreateDirectory(LogDir);
            var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, BeijingTz);
            string ts = now.ToString("yyyy-MM-dd HH:mm:ss");
            string procs = string.Join("; ", killed);
            string line = $"{ts}/KillClaude/{procs}/{country}/{ip}/";
            string file = Path.Combine(LogDir, $"log_{now:yyyy-MM-dd}.txt");
            File.AppendAllText(file, line + Environment.NewLine);
        }
        catch { }
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Dock logic
    // ═══════════════════════════════════════════════════════════════════════
    private void OnDockToggle(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_docked) UndockWindow();
        else         DockWindow();
    }

    private void DockWindow()
    {
        _docked       = true;
        _dockExpanded = true;  // start fully visible, then auto-collapse

        CacheWindowHeight();

        // Update UI indicators
        BtnDock.Content = "⊞";
        ToolTip.SetTip(BtnDock, "解除停靠");
        MenuDock.Header = "📌 解除停靠";

        // Slide to expanded-dock position (top of screen, same X)
        _slideTargetY = _screenTopY;
        StartSlide();

        // Start hover polling
        _hoverTimer.Start();

        // After 1.6 s auto-collapse if user does not interact
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void UndockWindow()
    {
        _docked       = false;
        _dockExpanded = false;

        _hoverTimer.Stop();
        _hideTimer.Stop();
        _slideTimer.Stop();

        // Update UI indicators
        BtnDock.Content = "⊟";
        ToolTip.SetTip(BtnDock, "停靠到顶部");
        MenuDock.Header = "📌 停靠到顶部";

        // Restore to top-right corner
        PlaceTopRight();
    }

    // Slide to fully visible (called when mouse hovers near top)
    private void ExpandDock()
    {
        if (!_docked || _dockExpanded) return;
        _dockExpanded = true;
        _slideTargetY = _screenTopY;
        StartSlide();

        // Reset the auto-collapse countdown
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    // Slide to peek-strip (called when mouse leaves dock area)
    private void CollapseDock()
    {
        if (!_docked || !_dockExpanded) return;
        _dockExpanded = false;

        // Target Y: only PeekPx physical pixels remain visible at screen top
        _slideTargetY = _screenTopY - _winPixelH + PeekPx;
        StartSlide();
    }

    // ── Slide animation ───────────────────────────────────────────────────
    private void StartSlide()
    {
        _slideTimer.Stop();
        _slideTimer.Start();
    }

    private void OnSlideTick(object? sender, EventArgs e)
    {
        int curY = Position.Y;
        int diff = _slideTargetY - curY;

        if (Math.Abs(diff) <= SlideStepPx)
        {
            Position = new PixelPoint(Position.X, _slideTargetY);
            _slideTimer.Stop();
        }
        else
        {
            int step = diff > 0 ? SlideStepPx : -SlideStepPx;
            Position = new PixelPoint(Position.X, curY + step);
        }
    }

    // ── Hover poll ────────────────────────────────────────────────────────
    private void OnHoverPoll(object? sender, EventArgs e)
    {
        if (!_docked) return;
        if (!GetCursorPos(out var pt)) return;

        // Only trigger in the left quarter of the screen's top edge
        int triggerRightX = _screenLeftX + _screenWidth / 4;
        bool nearTop = pt.Y <= _screenTopY + TriggerPx && pt.X <= triggerRightX;
        bool overWin = IsMouseOverWindow(pt);

        if (!_dockExpanded && nearTop)
        {
            // Mouse touched top-left strip → expand
            _hideTimer.Stop();
            ExpandDock();
        }
        else if (_dockExpanded)
        {
            if (overWin)
            {
                // Mouse still over window → reset the hide countdown
                _hideTimer.Stop();
                _hideTimer.Start();
            }
            // else: hide timer is already running from ExpandDock / DockWindow
        }
    }

    private bool IsMouseOverWindow(NativePoint pt)
    {
        double dpi = Screens.Primary?.Scaling ?? 1.0;
        int l = Position.X;
        int t = Position.Y;
        int r = l + (int)(Bounds.Width  * dpi);
        int b = t + (int)(Bounds.Height * dpi);
        return pt.X >= l && pt.X <= r && pt.Y >= t && pt.Y <= b;
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  IP toggle
    // ═══════════════════════════════════════════════════════════════════════
    private void OnToggleIp(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        PanelIp.IsVisible      = !PanelIp.IsVisible;
        BtnToggleIp.Foreground = PanelIp.IsVisible
            ? Brush.Parse("#8899DD")
            : Brush.Parse("#4455AA");
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Drag (stable absolute-coordinate algorithm)
    // ═══════════════════════════════════════════════════════════════════════
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging        = true;
        _dragClickOffset = e.GetPosition(this);
        e.Pointer.Capture(Card);
        e.Handled = true;

        // Undock on drag
        if (_docked) UndockWindow();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging) return;
        double dpi  = Screens.Primary?.Scaling ?? 1.0;
        var local   = e.GetPosition(this);
        // absolute screen pixel of pointer = window top-left + local * dpi
        var absX    = Position.X + (int)(local.X * dpi);
        var absY    = Position.Y + (int)(local.Y * dpi);
        Position = new PixelPoint(
            (int)(absX - _dragClickOffset.X * dpi),
            (int)(absY - _dragClickOffset.Y * dpi));
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = false;
        e.Pointer.Capture(null);
        // Update right-edge anchor after drag
        double dpi   = Screens.Primary?.Scaling ?? 1.0;
        _rightEdgePx = Position.X + (int)(Bounds.Width * dpi);
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Button handlers
    // ═══════════════════════════════════════════════════════════════════════
    private void OnRefreshClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        TxtCountry.Text       = "刷新中...";
        TxtCountry.Foreground = Brush.Parse("#888888");
        _ = FetchIpAsync();
    }

    private void OnCloseClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _ipTimer.Stop(); _clockTimer.Stop();
        _slideTimer.Stop(); _hoverTimer.Stop(); _hideTimer.Stop();
        _cts.Cancel(); _cts.Dispose();
        Close();
    }
}
