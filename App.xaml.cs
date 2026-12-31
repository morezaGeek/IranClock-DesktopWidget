using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using DrawingImaging = System.Drawing.Imaging;
using TehranWidget.Models;
using TehranWidget.Services;

namespace TehranWidget
{
    public partial class App : Application
    {
        private const string SingleInstanceMutexName = "IranClockDesktopWidget_SingleInstance_Mutex";
        private Mutex? _singleInstanceMutex;
        private bool _ownsMutex;

        public void ReleaseSingleInstanceMutex()
        {
            if (_singleInstanceMutex != null)
            {
                if (_ownsMutex)
                {
                    try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                    _ownsMutex = false;
                }
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
            }
        }

        public void ReacquireSingleInstanceMutex()
        {
            if (_singleInstanceMutex != null) return;
            _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
            _ownsMutex = createdNew;
        }

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            if (e.Args.Length >= 1 && string.Equals(e.Args[0], "--version", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine(UpdateService.GetCurrentVersionDisplay());
                Shutdown(0);
                return;
            }

            if (e.Args.Length >= 1 && string.Equals(e.Args[0], "--remove-elevated-startup", StringComparison.OrdinalIgnoreCase))
            {
                StartupManager.RemoveElevatedStartupInCurrentProcess();
                Shutdown(0);
                return;
            }

            if (e.Args.Length >= 1 && string.Equals(e.Args[0], "--test-task-xml", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    string exePath = Environment.ProcessPath ?? @"C:\Program Files\IranClockDesktopWidget\IranClockDesktopWidget.exe";
                    string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? "S-1-5-21-0-0-0-1001";
                    string xml = StartupManager.BuildElevatedTaskXml(exePath, sid);
                    var doc = new System.Xml.XmlDocument();
                    doc.LoadXml(xml);
                    Console.WriteLine("TASK_XML_OK");
                    Shutdown(0);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.ToString());
                    Shutdown(1);
                }
                return;
            }

            if (e.Args.Length >= 1 && string.Equals(e.Args[0], "--test-hardware", StringComparison.OrdinalIgnoreCase))
            {
                string? outFile = e.Args.Length >= 2 ? e.Args[1] : null;
                await RunHardwareSelfTestAsync(outFile);
                return;
            }

            if (e.Args.Length >= 5 && string.Equals(e.Args[0], "--render-preview", StringComparison.OrdinalIgnoreCase))
            {
                await RunPreviewRenderAsync(e.Args[1], e.Args[2], e.Args[3], e.Args[4]);
                return;
            }

            if (e.Args.Length >= 2 && string.Equals(e.Args[0], "--render-themes", StringComparison.OrdinalIgnoreCase))
            {
                await RunThemeShowcaseRenderAsync(e.Args[1]);
                return;
            }

            if (e.Args.Length >= 2 && string.Equals(e.Args[0], "--render-power-preview", StringComparison.OrdinalIgnoreCase))
            {
                await RunPowerPreviewAsync(e.Args[1]);
                return;
            }

            if (e.Args.Length >= 1 && string.Equals(e.Args[0], "--bench-cpu", StringComparison.OrdinalIgnoreCase))
            {
                string? outFile = e.Args.Length >= 2 ? e.Args[1] : null;
                await RunCpuBenchmarkAsync(outFile);
                return;
            }

            bool waitForPrevious = Array.Exists(e.Args, a => string.Equals(a, "--elevated-relaunch", StringComparison.OrdinalIgnoreCase));
            bool enableElevatedStartup = Array.Exists(e.Args, a => string.Equals(a, "--enable-elevated-startup", StringComparison.OrdinalIgnoreCase));
            bool syncElevatedStartup = Array.Exists(e.Args, a => string.Equals(a, "--sync-elevated-startup", StringComparison.OrdinalIgnoreCase));

            bool createdNew = false;
            int attempts = waitForPrevious ? 20 : 1;
            for (int i = 0; i < attempts; i++)
            {
                _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out createdNew);
                if (createdNew)
                {
                    _ownsMutex = true;
                    break;
                }
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
                if (i + 1 < attempts) await Task.Delay(200);
            }

            if (!createdNew)
            {
                Shutdown(0);
                return;
            }

            if (HardwareMonitorService.CheckIsElevated())
            {
                if (enableElevatedStartup || (syncElevatedStartup && StartupManager.IsStartupEnabled()))
                {
                    StartupManager.RegisterElevatedStartupInCurrentProcess();
                }
            }

            var clockService = new TehranClockService();
            var weatherService = new WeatherService(clockService);
            var geocodingService = new GeocodingService();
            var settingsService = new SettingsService();
            WidgetSettings settings = settingsService.Load();

            var mainWindow = new MainWindow(
                clockService,
                weatherService,
                geocodingService,
                settingsService,
                settings,
                previewMode: false);
            MainWindow = mainWindow;
            mainWindow.Show();
        }

        private async Task RunHardwareSelfTestAsync(string? outFile)
        {
            try
            {
                using var hw = new HardwareMonitorService();
                await Task.Delay(500);
                HardwareSnapshot idle = hw.Sample();

                // Brief 1.4s multi-core compute burst to verify live clock & RAPL power response
                using var cts = new CancellationTokenSource(1400);
                var tasks = new Task[Math.Min(8, Environment.ProcessorCount)];
                for (int i = 0; i < tasks.Length; i++)
                {
                    tasks[i] = Task.Run(() =>
                    {
                        double x = 1.0;
                        while (!cts.IsCancellationRequested) x = Math.Sqrt(x + 9876.54321);
                    });
                }
                await Task.Delay(900);
                HardwareSnapshot load = hw.Sample();
                await Task.WhenAll(tasks);

                string FormatSnap(string label, HardwareSnapshot s) => string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0}] Elevated={1} | CPU={2} Clock={3} ({4}) Load={5} Temp={6} ({7}) Power={8} ({9}) | GPU={10} Temp={11} Power={12} Clock={13} Load={14} ({15}) | Total={16}",
                    label,
                    s.IsElevated,
                    s.CpuName,
                    s.CpuClockMhz.HasValue ? $"{s.CpuClockMhz.Value / 1000.0:0.00} GHz" : "N/A",
                    s.CpuClockSource,
                    s.CpuLoadPercent.HasValue ? $"{s.CpuLoadPercent.Value:0.0}%" : "N/A",
                    s.CpuTempC.HasValue ? $"{s.CpuTempC.Value:0.0}C" : (s.NeedsAdminForCpuTemp ? "RequiresAdmin" : "N/A"),
                    s.CpuTempSource,
                    s.CpuPowerWatts.HasValue ? $"{s.CpuPowerWatts.Value:0.0}W" : "N/A",
                    s.CpuPowerSource,
                    s.GpuName,
                    s.GpuTempC.HasValue ? $"{s.GpuTempC.Value:0}C" : "N/A",
                    s.GpuPowerWatts.HasValue ? $"{s.GpuPowerWatts.Value:0.0}W" : "N/A",
                    s.GpuClockMhz.HasValue ? $"{s.GpuClockMhz.Value:0}MHz" : "N/A",
                    s.GpuLoadPercent.HasValue ? $"{s.GpuLoadPercent.Value:0}%" : "N/A",
                    s.GpuSource,
                    s.TotalPowerWatts.HasValue ? $"{s.TotalPowerWatts.Value:0.0}W" : "N/A");

                string report = FormatSnap("IDLE", idle) + Environment.NewLine + FormatSnap("LOAD", load);
                Console.WriteLine(report);
                if (!string.IsNullOrWhiteSpace(outFile))
                {
                    File.WriteAllText(outFile, report);
                }
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                Shutdown(1);
            }
        }

        private async Task RunPreviewRenderAsync(string defaultPngPath, string strongPngPath, string lightPngPath, string settingsPngPath)
        {
            try
            {
                var clockService = new TehranClockService();
                var weatherService = new WeatherService(clockService);
                var geocodingService = new GeocodingService();
                var settingsService = new SettingsService();
                var updateService = new UpdateService();
                var settings = new WidgetSettings
                {
                    ShowWeather = true,
                    ShowHardware = true,
                    ShowSeconds = false,
                    ShowTrayClockBar = true,
                    TrayPlacementMode = "OverClock",
                    Theme = "Obsidian",
                    AccentColor = "Auto",
                    GlassOpacity = 0.88,
                    TextContrast = "Default",
                    FontId = "Roboto",
                    ForecastCollapsed = false
                };

                var window = new MainWindow(clockService, weatherService, geocodingService, settingsService, settings, previewMode: true)
                {
                    ShowActivated = false,
                    Left = 40,
                    Top = 40
                };
                MainWindow = window;
                window.Show();

                await window.LoadWeatherForPreviewAsync(TimeSpan.FromSeconds(12));
                HardwareSnapshot liveSnap = await window.SampleHardwareForPreviewAsync();

                // 1. Default Roboto, Obsidian, expanded forecast + live CPU/GPU System Monitor
                await FlushLayoutAsync();
                RenderElementToPng(window.OuterCaptureGrid, defaultPngPath, 168.0);

                // 2. Render realistic taskbar composite with 3-Line Shamsi + Gregorian Tray Clock (OverClock slot)
                var trayBar = new TrayClockBarWindow(clockService, IntPtr.Zero, previewMode: true)
                {
                    ShowActivated = false,
                    Left = 40,
                    Top = 800,
                    FontFamily = new FontFamily(FontCatalog.Resolve("Roboto").FamilyChain)
                };
                trayBar.Show();
                trayBar.UpdateDisplay(clockService.GetTehranNow(), true, "ThreeLineNumeric", "OverClock", 0);
                await FlushLayoutAsync();
                byte[] tray3LineBytes = RenderElementToPngBytes(trayBar.TrayPillBorder, 168.0);
                CompositeOntoDesktopWithTaskbar(defaultPngPath, tray3LineBytes, strongPngPath);
                trayBar.Close();

                // 3. Frosted Light + Strong contrast + Roboto + collapsed forecast
                window.SetThemeForPreview("FrostedLight", accent: "Auto");
                window.SetAppearanceForPreview("Strong", "Roboto", forecastCollapsed: true);
                await FlushLayoutAsync();
                RenderElementToPng(window.OuterCaptureGrid, lightPngPath, 168.0);

                // 4. Settings: Theme Studio with Roboto + 3-Line Tray Date Format selected
                settings.Theme = "Obsidian";
                settings.TextContrast = "Strong";
                settings.FontId = "Roboto";
                settings.TrayDateFormat = "ThreeLineNumeric";
                var settingsWin = new SettingsWindow(settings, geocodingService, updateService, null, liveSnap)
                {
                    ShowActivated = false,
                    Left = 520,
                    Top = 40
                };
                settingsWin.Show();
                await FlushLayoutAsync();
                settingsWin.SettingsScrollViewer.ScrollToTop();
                await FlushLayoutAsync();
                RenderElementToPng(settingsWin.SettingsRootGrid, settingsPngPath, 168.0);
                settingsWin.Close();

                window.Close();
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                Shutdown(1);
            }
        }

        private async Task RunThemeShowcaseRenderAsync(string outDir)
        {
            try
            {
                Directory.CreateDirectory(outDir);
                var clockService = new TehranClockService();
                var weatherService = new WeatherService(clockService);
                var geocodingService = new GeocodingService();
                var settingsService = new SettingsService();
                var updateService = new UpdateService();
                var settings = new WidgetSettings
                {
                    ShowWeather = true,
                    ShowHardware = true,
                    ShowSeconds = false,
                    ShowTrayClockBar = true,
                    TrayPlacementMode = "OverClock",
                    Theme = "FrostedLight",
                    AccentColor = "#059669",
                    GlassOpacity = 0.94,
                    TextContrast = "Strong",
                    FontId = "Roboto",
                    ForecastCollapsed = true
                };

                var window = new MainWindow(clockService, weatherService, geocodingService, settingsService, settings, previewMode: true)
                {
                    ShowActivated = false,
                    Left = 40,
                    Top = 40
                };
                MainWindow = window;
                window.Show();

                await window.LoadWeatherForPreviewAsync(TimeSpan.FromSeconds(12));
                HardwareSnapshot liveSnap = await window.SampleHardwareForPreviewAsync();

                // 1. Arctic Ice + new deep Forest Emerald green accent (direct comparison to user's screenshot!)
                await FlushLayoutAsync();
                RenderElementToPng(window.OuterCaptureGrid, Path.Combine(outDir, "theme_arctic_forest_green.png"), 144.0);

                // 2. Render 8 distinct themes for a side-by-side contact sheet (4 rich colored + 4 light/pastel)
                string[] showcaseIds =
                {
                    "DeepOcean", "Emerald", "Amethyst", "Amber",
                    "Rose", "WarmCream", "SageMist", "LavenderCloud"
                };
                var cardPngs = new byte[showcaseIds.Length][];
                for (int i = 0; i < showcaseIds.Length; i++)
                {
                    window.SetThemeForPreview(showcaseIds[i], opacity: 0.94, accent: "Auto");
                    window.SetAppearanceForPreview("Strong", "Roboto", forecastCollapsed: true);
                    await FlushLayoutAsync();
                    cardPngs[i] = RenderElementToPngBytes(window.OuterCaptureGrid, 120.0);
                }
                BuildThemeContactSheet(cardPngs, Path.Combine(outDir, "theme_gallery_8.png"));

                // 3. New 12-theme Settings Studio
                settings.Theme = "Emerald";
                settings.AccentColor = "#059669";
                settings.TextContrast = "Strong";
                settings.FontId = "Roboto";
                var settingsWin = new SettingsWindow(settings, geocodingService, updateService, null, liveSnap)
                {
                    ShowActivated = false,
                    Left = 520,
                    Top = 40
                };
                settingsWin.Show();
                await FlushLayoutAsync();
                settingsWin.SettingsScrollViewer.ScrollToTop();
                await FlushLayoutAsync();
                RenderElementToPng(settingsWin.SettingsRootGrid, Path.Combine(outDir, "theme_settings_12.png"), 168.0);
                settingsWin.Close();

                window.Close();
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                Shutdown(1);
            }
        }

        private static void BuildThemeContactSheet(byte[][] pngs, string outPath)
        {
            var imgs = new Drawing.Image[pngs.Length];
            for (int i = 0; i < pngs.Length; i++)
            {
                imgs[i] = Drawing.Image.FromStream(new MemoryStream(pngs[i]));
            }
            try
            {
                int cols = 4;
                int rows = 2;
                int pad = 24;
                int cellW = imgs[0].Width;
                int cellH = imgs[0].Height;
                int totalW = cols * cellW + (cols + 1) * pad;
                int totalH = rows * cellH + (rows + 1) * pad;

                using var canvas = new Drawing.Bitmap(totalW, totalH, DrawingImaging.PixelFormat.Format32bppArgb);
                using var g = Drawing.Graphics.FromImage(canvas);
                g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = Drawing2D.SmoothingMode.HighQuality;
                using (var bg = new Drawing2D.LinearGradientBrush(
                    new Drawing.Point(0, 0),
                    new Drawing.Point(totalW, totalH),
                    Drawing.Color.FromArgb(255, 22, 34, 58),
                    Drawing.Color.FromArgb(255, 11, 17, 32)))
                {
                    g.FillRectangle(bg, 0, 0, totalW, totalH);
                }

                for (int i = 0; i < imgs.Length; i++)
                {
                    int r = i / cols;
                    int c = i % cols;
                    int x = pad + c * (cellW + pad);
                    int y = pad + r * (cellH + pad);
                    g.DrawImage(imgs[i], x, y, cellW, cellH);
                }
                canvas.Save(outPath, DrawingImaging.ImageFormat.Png);
            }
            finally
            {
                foreach (var im in imgs) im.Dispose();
            }
        }

        private async Task RunCpuBenchmarkAsync(string? outFile)
        {
            try
            {
                var clockService = new TehranClockService();
                var weatherService = new WeatherService(clockService);
                var geocodingService = new GeocodingService();
                var settingsService = new SettingsService();
                var settings = new WidgetSettings
                {
                    ShowWeather = false,
                    ShowHardware = true,
                    HardwareRefreshSeconds = 2,
                    ShowSeconds = false,
                    ShowTrayClockBar = true,
                    TrayPlacementMode = "LeftOfTray"
                };

                var window = new MainWindow(clockService, weatherService, geocodingService, settingsService, settings, previewMode: true)
                {
                    ShowActivated = false,
                    Left = 40,
                    Top = 40
                };
                MainWindow = window;
                window.Show();
                await window.SampleHardwareForPreviewAsync();

                var trayBar = new TrayClockBarWindow(clockService, IntPtr.Zero, previewMode: false)
                {
                    ShowActivated = false
                };
                trayBar.Show();
                trayBar.UpdateDisplay(clockService.GetTehranNow(), settings.Use24Hour, settings.TrayDateFormat, "LeftOfTray", 0);

                await FlushLayoutAsync();
                // Wait for .NET 10 startup / Tiered JIT background compilation to settle
                await Task.Delay(2500);

                Process proc = Process.GetCurrentProcess();
                proc.Refresh();
                TimeSpan cpuStart = proc.TotalProcessorTime;
                Stopwatch sw = Stopwatch.StartNew();
                // Simulate 2 live 2-second hardware polls during 4s steady-state benchmark
                await Task.Delay(1950);
                await window.SampleHardwareForPreviewAsync();
                await Task.Delay(1600);
                sw.Stop();
                proc.Refresh();
                TimeSpan cpuEnd = proc.TotalProcessorTime;

                double cpuMs = (cpuEnd - cpuStart).TotalMilliseconds;
                double wallMs = sw.Elapsed.TotalMilliseconds;
                double cpuPctAllCores = (cpuMs / (wallMs * Environment.ProcessorCount)) * 100.0;
                double cpuPctSingleCore = (cpuMs / wallMs) * 100.0;

                string result = string.Format(
                    CultureInfo.InvariantCulture,
                    "CPU_MS={0:F2} WALL_MS={1:F1} SINGLE_CORE_PCT={2:F3}% SYSTEM_CPU_PCT={3:F3}% CORES={4}",
                    cpuMs, wallMs, cpuPctSingleCore, cpuPctAllCores, Environment.ProcessorCount);

                Console.WriteLine(result);
                if (!string.IsNullOrWhiteSpace(outFile))
                {
                    File.WriteAllText(outFile, result);
                }

                trayBar.Close();
                window.Close();
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                Shutdown(1);
            }
        }

        private async Task RunPowerPreviewAsync(string outDir)
        {
            try
            {
                Directory.CreateDirectory(outDir);
                // Also verify live LaptopPowerService.Sample() executes cleanly on this machine
                LaptopPowerSnapshot livePower = LaptopPowerService.Sample();
                Console.WriteLine($"LIVE_POWER: HasBattery={livePower.HasBattery} AC={livePower.IsAcOnline} Source={livePower.Source}");

                var clockService = new TehranClockService();
                var weatherService = new WeatherService(clockService);
                var geocodingService = new GeocodingService();
                var settingsService = new SettingsService();
                var updateService = new UpdateService();
                var settings = new WidgetSettings
                {
                    ShowWeather = true,
                    ShowHardware = true,
                    ShowPowerInput = true,
                    ShowSeconds = false,
                    Theme = "SageMist",
                    AccentColor = "Auto",
                    GlassOpacity = 0.94,
                    TextContrast = "Strong",
                    FontId = "Roboto",
                    ForecastCollapsed = true
                };

                var window = new MainWindow(clockService, weatherService, geocodingService, settingsService, settings, previewMode: true)
                {
                    ShowActivated = false,
                    Left = 40,
                    Top = 40
                };
                MainWindow = window;
                window.Show();

                await window.LoadWeatherForPreviewAsync(TimeSpan.FromSeconds(12));
                HardwareSnapshot liveSnap = await window.SampleHardwareForPreviewAsync();

                var sampleLaptop = new LaptopPowerSnapshot
                {
                    HasBattery = true,
                    IsAcOnline = true,
                    IsCharging = true,
                    BatteryPercent = 74,
                    RateWatts = 48.6,
                    VoltageVolts = 12.48,
                    RemainingWh = 51.8,
                    FullChargedWh = 70.0,
                    Source = "Battery-IOCTL"
                };

                window.SetLaptopPowerForPreview(sampleLaptop);
                await FlushLayoutAsync();
                RenderElementToPng(window.OuterCaptureGrid, Path.Combine(outDir, "v140_laptop_power_sage.png"), 150.0);

                window.SetThemeForPreview("Obsidian", opacity: 0.92, accent: "Auto");
                window.SetLaptopPowerForPreview(sampleLaptop);
                await FlushLayoutAsync();
                RenderElementToPng(window.OuterCaptureGrid, Path.Combine(outDir, "v140_laptop_power_obsidian.png"), 150.0);

                // Settings scrolled to System Monitor showing the new toggle
                var settingsWin = new SettingsWindow(settings, geocodingService, updateService, null, liveSnap)
                {
                    ShowActivated = false,
                    Left = 520,
                    Top = 40
                };
                settingsWin.Show();
                await FlushLayoutAsync();
                settingsWin.SettingsScrollViewer.ScrollToVerticalOffset(560);
                await FlushLayoutAsync();
                RenderElementToPng(settingsWin.SettingsRootGrid, Path.Combine(outDir, "v140_settings_power.png"), 150.0);
                settingsWin.Close();

                window.Close();
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                Shutdown(1);
            }
        }

        private static async Task FlushLayoutAsync()
        {
            await Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(120);
        }

        private static void RenderElementToPng(FrameworkElement element, string outputPath, double dpi)
        {
            byte[] bytes = RenderElementToPngBytes(element, dpi);
            string? dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(outputPath, bytes);
        }

        private static byte[] RenderElementToPngBytes(FrameworkElement element, double dpi)
        {
            double scale = dpi / 96.0;
            int pxW = Math.Max(1, (int)Math.Ceiling(element.ActualWidth * scale));
            int pxH = Math.Max(1, (int)Math.Ceiling(element.ActualHeight * scale));

            var rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
            rtb.Render(element);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            return ms.ToArray();
        }

        private static void CompositeOntoDesktopWithTaskbar(string widgetCardPngPath, byte[] trayBarPngBytes, string outputPngPath)
        {
            const int targetW = 1920;
            const int targetH = 1080;
            const int taskbarH = 48;
            string wallpaperPath = @"C:\WINDOWS\web\wallpaper\Windows\img19.jpg";

            string? outDir = Path.GetDirectoryName(outputPngPath);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);

            using var canvas = new Drawing.Bitmap(targetW, targetH, DrawingImaging.PixelFormat.Format32bppArgb);
            using var g = Drawing.Graphics.FromImage(canvas);
            g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = Drawing2D.SmoothingMode.HighQuality;
            g.PixelOffsetMode = Drawing2D.PixelOffsetMode.HighQuality;

            if (File.Exists(wallpaperPath))
            {
                using var wp = Drawing.Image.FromFile(wallpaperPath);
                double scale = Math.Max((double)targetW / wp.Width, (double)targetH / wp.Height);
                int drawW = (int)Math.Ceiling(wp.Width * scale);
                int drawH = (int)Math.Ceiling(wp.Height * scale);
                int drawX = (targetW - drawW) / 2;
                int drawY = (targetH - drawH) / 2;
                g.DrawImage(wp, drawX, drawY, drawW, drawH);
            }
            else
            {
                g.Clear(Drawing.Color.FromArgb(255, 8, 12, 24));
            }

            // Draw widget card top-right
            using (var card = Drawing.Image.FromFile(widgetCardPngPath))
            {
                int cardW = (int)Math.Round(card.Width * 0.5);
                int cardH = (int)Math.Round(card.Height * 0.5);
                g.DrawImage(card, targetW - cardW - 4, 4, cardW, cardH);
            }

            // Realistic Windows 11 dark taskbar strip
            int tbTop = targetH - taskbarH;
            using (var tbBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(255, 22, 29, 42)))
            {
                g.FillRectangle(tbBrush, 0, tbTop, targetW, taskbarH);
            }
            using (var tbLine = new Drawing.Pen(Drawing.Color.FromArgb(40, 255, 255, 255), 1))
            {
                g.DrawLine(tbLine, 0, tbTop, targetW, tbTop);
            }

            // Centered Start icon mock
            using (var startBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(255, 56, 189, 248)))
            {
                int cx = targetW / 2 - 12;
                int cy = tbTop + 14;
                g.FillRectangle(startBrush, cx, cy, 9, 9);
                g.FillRectangle(startBrush, cx + 11, cy, 9, 9);
                g.FillRectangle(startBrush, cx, cy + 11, 9, 9);
                g.FillRectangle(startBrush, cx + 11, cy + 11, 9, 9);
            }

            // Sound & Network mock icons just to the left of our far-right 2-line TrayClockBar (OverClock mode)
            using (var iconPen = new Drawing.Pen(Drawing.Color.FromArgb(230, 226, 232, 240), 1.6f))
            {
                // Monitor/Network icon at x ~ 1755
                g.DrawRectangle(iconPen, 1750, tbTop + 17, 13, 10);
                g.DrawLine(iconPen, 1756, tbTop + 27, 1756, tbTop + 31);
                g.DrawLine(iconPen, 1753, tbTop + 31, 1760, tbTop + 31);

                // Speaker/Sound icon at x ~ 1780
                g.DrawPolygon(iconPen, new[]
                {
                    new Drawing.Point(1778, tbTop + 21),
                    new Drawing.Point(1782, tbTop + 21),
                    new Drawing.Point(1787, tbTop + 17),
                    new Drawing.Point(1787, tbTop + 31),
                    new Drawing.Point(1782, tbTop + 27),
                    new Drawing.Point(1778, tbTop + 27)
                });
                g.DrawArc(iconPen, 1787, tbTop + 19, 6, 10, -55, 110);
            }

            // Draw our real rendered 2-line TrayClockBarWindow in the far-right OverClock slot (next to Sound & Network!)
            using (var ms = new MemoryStream(trayBarPngBytes))
            using (var trayImg = Drawing.Image.FromStream(ms))
            {
                int trayW = (int)Math.Round(trayImg.Width * 0.54);
                int trayH = (int)Math.Round(trayImg.Height * 0.54);
                int trayX = targetW - trayW - 10;
                int trayY = tbTop + (taskbarH - trayH) / 2;
                g.DrawImage(trayImg, trayX, trayY, trayW, trayH);
            }

            canvas.Save(outputPngPath, DrawingImaging.ImageFormat.Png);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            ReleaseSingleInstanceMutex();
            base.OnExit(e);
        }
    }
}
