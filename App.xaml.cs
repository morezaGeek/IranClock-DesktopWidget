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
        private Mutex? _singleInstanceMutex;

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            if (e.Args.Length >= 1 && string.Equals(e.Args[0], "--version", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine(UpdateService.GetCurrentVersionDisplay());
                Shutdown(0);
                return;
            }

            if (e.Args.Length >= 3 && string.Equals(e.Args[0], "--render-preview", StringComparison.OrdinalIgnoreCase))
            {
                await RunPreviewRenderAsync(e.Args[1], e.Args[2]);
                return;
            }

            if (e.Args.Length >= 1 && string.Equals(e.Args[0], "--bench-cpu", StringComparison.OrdinalIgnoreCase))
            {
                string? outFile = e.Args.Length >= 2 ? e.Args[1] : null;
                await RunCpuBenchmarkAsync(outFile);
                return;
            }

            _singleInstanceMutex = new Mutex(initiallyOwned: true, "IranClockDesktopWidget_SingleInstance_Mutex", out bool createdNew);
            if (!createdNew)
            {
                Shutdown(0);
                return;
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

        private async Task RunPreviewRenderAsync(string widgetUpdatePngPath, string settingsPngPath)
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
                    ShowSeconds = false,
                    ShowTrayClockBar = true,
                    TrayPlacementMode = "OverClock",
                    Theme = "Obsidian",
                    GlassOpacity = 0.88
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
                window.SimulateUpdateBannerForPreview("v1.1.0");
                await FlushLayoutAsync();
                RenderElementToPng(window.OuterCaptureGrid, widgetUpdatePngPath, 168.0);

                var simUpdate = new UpdateInfo
                {
                    LatestVersion = new Version(1, 1, 0),
                    TagName = "v1.1.0"
                };
                var settingsWin = new SettingsWindow(settings, geocodingService, updateService, simUpdate)
                {
                    ShowActivated = false,
                    Left = 520,
                    Top = 40
                };
                settingsWin.Show();
                await FlushLayoutAsync();
                settingsWin.SettingsScrollViewer.ScrollToBottom();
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

                var trayBar = new TrayClockBarWindow(clockService, IntPtr.Zero, previewMode: false)
                {
                    ShowActivated = false
                };
                trayBar.Show();
                trayBar.UpdateDisplay(clockService.GetTehranNow(), settings.Use24Hour, settings.TrayDateFormat, "LeftOfTray", 0);

                await FlushLayoutAsync();
                await Task.Delay(750);

                Process proc = Process.GetCurrentProcess();
                TimeSpan cpuStart = proc.TotalProcessorTime;
                Stopwatch sw = Stopwatch.StartNew();
                await Task.Delay(4000);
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
            _singleInstanceMutex?.ReleaseMutex();
            _singleInstanceMutex?.Dispose();
            base.OnExit(e);
        }
    }
}
