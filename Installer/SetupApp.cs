using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TehranWidgetSetup
{
    internal static class Program
    {
        private const string AppDisplayName = "IranClock&DesktopWidget";
        private const string LegacyDisplayName = "Tehran Clock & Weather Widget";
        private const string AppFolderName = "IranClockDesktopWidget";
        private const string ExeFileName = "IranClockDesktopWidget.exe";
        private const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\IranClockDesktopWidget";
        private const string LegacyUninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TehranDesktopWidget";
        private const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "IranClockDesktopWidget";
        private const string LegacyRunValueName = "TehranDesktopWidget";
        private const string RepoUrl = "https://github.com/morezaGeek/IranClock-DesktopWidget";
        private const string PayloadResourceName = "IranClockDesktopWidget.payload.zip";

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string installDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                AppFolderName);

            bool silentUpdate = false;
            bool relaunch = false;
            bool uninstall = false;
            bool noRegistry = false;
            int waitPid = 0;
            string previewPath = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--silent-update", StringComparison.OrdinalIgnoreCase))
                {
                    silentUpdate = true;
                }
                else if (string.Equals(a, "--relaunch", StringComparison.OrdinalIgnoreCase))
                {
                    relaunch = true;
                }
                else if (string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    uninstall = true;
                }
                else if (string.Equals(a, "--no-registry", StringComparison.OrdinalIgnoreCase))
                {
                    noRegistry = true;
                }
                else if (string.Equals(a, "--wait-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    int parsedPid;
                    if (int.TryParse(args[++i], out parsedPid))
                    {
                        waitPid = parsedPid;
                    }
                }
                else if (string.Equals(a, "--install-dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    installDir = args[++i].Trim('"');
                }
                else if (string.Equals(a, "--render-preview", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    previewPath = args[++i];
                }
            }

            if (!string.IsNullOrEmpty(previewPath))
            {
                RenderPreview(previewPath);
                return 0;
            }

            if (uninstall)
            {
                return RunUninstall(installDir);
            }

            if (silentUpdate)
            {
                return RunSilentUpdate(installDir, waitPid, relaunch, noRegistry);
            }

            using (var form = new SetupForm(installDir))
            {
                Application.Run(form);
            }
            return 0;
        }

        internal static string GetSetupVersion()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            object[] attrs = asm.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
            if (attrs.Length > 0)
            {
                var info = (AssemblyInformationalVersionAttribute)attrs[0];
                if (!string.IsNullOrEmpty(info.InformationalVersion))
                {
                    return info.InformationalVersion.Trim();
                }
            }
            Version v = asm.GetName().Version;
            return v != null ? string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build) : "1.4.0";
        }

        private static void RenderPreview(string pngPath)
        {
            using (var form = new SetupForm(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                AppFolderName)))
            {
                form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-3000, -3000);
                form.Show();
                Application.DoEvents();
                form.Refresh();
                Application.DoEvents();

                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    string dir = Path.GetDirectoryName(pngPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    bmp.Save(pngPath, System.Drawing.Imaging.ImageFormat.Png);
                }
                form.Close();
            }
        }

        private static int RunSilentUpdate(string installDir, int waitPid, bool relaunch, bool noRegistry)
        {
            try
            {
                if (waitPid > 0)
                {
                    WaitForPidExit(waitPid, 8000);
                }
                CloseRunningInstancesInDir(installDir, 6000);
                ExtractEmbeddedPayload(installDir);
                CleanupLegacyBinaries(installDir);
                CopySelfAsUninstaller(installDir);

                if (!noRegistry)
                {
                    MigrateLegacyRegistrationDuringUpdate(installDir);
                }

                if (relaunch)
                {
                    string exePath = Path.Combine(installDir, ExeFileName);
                    if (File.Exists(exePath))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = exePath,
                            WorkingDirectory = installDir,
                            UseShellExecute = true
                        });
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Auto-update could not complete:\n" + ex.Message,
                    AppDisplayName + " Setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int RunUninstall(string defaultInstallDir)
        {
            string installDir = defaultInstallDir;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallRegKey, false)
                    ?? Registry.CurrentUser.OpenSubKey(LegacyUninstallRegKey, false))
                {
                    if (key != null)
                    {
                        string loc = key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(loc))
                        {
                            installDir = loc;
                        }
                    }
                }
            }
            catch { }

            DialogResult confirm = MessageBox.Show(
                "Remove " + AppDisplayName + " from your PC?",
                "Uninstall " + AppDisplayName,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes)
            {
                return 0;
            }

            CloseRunningInstancesInDir(installDir, 5000);
            DeleteKnownShortcuts();

            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                {
                    if (runKey != null)
                    {
                        runKey.DeleteValue(RunValueName, false);
                        runKey.DeleteValue(LegacyRunValueName, false);
                    }
                }
                Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false);
                Registry.CurrentUser.DeleteSubKeyTree(LegacyUninstallRegKey, false);
            }
            catch { }

            // Also remove any zero-UAC elevated logon task created by the widget.
            try
            {
                using (Process p = Process.Start(new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = "/Delete /TN \"IranClockDesktopWidget\" /F",
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = false
                }))
                {
                    if (p != null) p.WaitForExit(3000);
                }
            }
            catch { }

            try
            {
                if (Directory.Exists(installDir))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = string.Format("/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{0}\"", installDir),
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
            }
            catch { }

            MessageBox.Show(
                AppDisplayName + " has been uninstalled.",
                "Uninstall Complete",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return 0;
        }

        internal static void WaitForPidExit(int pid, int timeoutMs)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    p.WaitForExit(timeoutMs);
                }
            }
            catch { }
        }

        internal static void CloseRunningInstancesInDir(string installDir, int timeoutMs)
        {
            string normDir = Path.GetFullPath(installDir).TrimEnd('\\') + "\\";
            string[] procNames = { "IranClockDesktopWidget", "TehranWidget" };
            foreach (string procName in procNames)
            {
                try
                {
                    Process[] procs = Process.GetProcessesByName(procName);
                    foreach (Process p in procs)
                    {
                        try
                        {
                            string procPath = p.MainModule != null ? p.MainModule.FileName : null;
                            if (string.IsNullOrEmpty(procPath) ||
                                procPath.StartsWith(normDir, StringComparison.OrdinalIgnoreCase) ||
                                procPath.IndexOf("TehranDesktopWidget", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                procPath.IndexOf("IranClockDesktopWidget", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                if (!p.CloseMainWindow())
                                {
                                    p.Kill();
                                }
                                else if (!p.WaitForExit(timeoutMs))
                                {
                                    p.Kill();
                                }
                            }
                        }
                        catch
                        {
                            try { p.Kill(); } catch { }
                        }
                        finally
                        {
                            p.Dispose();
                        }
                    }
                }
                catch { }
            }
            Thread.Sleep(250);
        }

        internal static void ExtractEmbeddedPayload(string installDir)
        {
            Directory.CreateDirectory(installDir);
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(PayloadResourceName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("Embedded payload archive was not found.");
                }

                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    string fullDestRoot = Path.GetFullPath(installDir).TrimEnd('\\') + "\\";
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            string subDir = Path.Combine(installDir, entry.FullName);
                            Directory.CreateDirectory(subDir);
                            continue;
                        }

                        string destPath = Path.GetFullPath(Path.Combine(installDir, entry.FullName));
                        if (!destPath.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidOperationException("Invalid zip entry path.");
                        }

                        string parent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(parent))
                        {
                            Directory.CreateDirectory(parent);
                        }

                        for (int attempt = 0; attempt < 8; attempt++)
                        {
                            try
                            {
                                using (Stream entryStream = entry.Open())
                                using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                                {
                                    entryStream.CopyTo(fs);
                                }
                                break;
                            }
                            catch (IOException)
                            {
                                if (attempt == 7) throw;
                                Thread.Sleep(350);
                            }
                        }
                    }
                }
            }
        }

        internal static void CleanupLegacyBinaries(string installDir)
        {
            string[] legacyFiles =
            {
                "TehranWidget.exe",
                "TehranWidget.dll",
                "TehranWidget.deps.json",
                "TehranWidget.runtimeconfig.json"
            };
            foreach (string f in legacyFiles)
            {
                try
                {
                    string p = Path.Combine(installDir, f);
                    if (File.Exists(p)) File.Delete(p);
                }
                catch { }
            }
        }

        internal static void CopySelfAsUninstaller(string installDir)
        {
            try
            {
                string selfPath = Assembly.GetExecutingAssembly().Location;
                string uninstPath = Path.Combine(installDir, "Uninstall.exe");
                if (!string.IsNullOrEmpty(selfPath) &&
                    !string.Equals(Path.GetFullPath(selfPath), Path.GetFullPath(uninstPath), StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(selfPath, uninstPath, true);
                }
            }
            catch { }
        }

        internal static void RegisterInstallMetadata(string installDir, bool startWithWindows)
        {
            string exePath = Path.Combine(installDir, ExeFileName);
            string uninstPath = Path.Combine(installDir, "Uninstall.exe");
            string ver = GetSetupVersion();

            try { Registry.CurrentUser.DeleteSubKeyTree(LegacyUninstallRegKey, false); } catch { }

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallRegKey))
            {
                if (key != null)
                {
                    key.SetValue("DisplayName", AppDisplayName);
                    key.SetValue("DisplayVersion", ver);
                    key.SetValue("Publisher", "morezaGeek");
                    key.SetValue("DisplayIcon", exePath);
                    key.SetValue("InstallLocation", installDir);
                    key.SetValue("UninstallString", "\"" + uninstPath + "\" --uninstall");
                    key.SetValue("URLInfoAbout", RepoUrl);
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }

            using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(RunRegKey))
            {
                if (runKey != null)
                {
                    runKey.DeleteValue(LegacyRunValueName, false);
                    if (startWithWindows)
                    {
                        runKey.SetValue(RunValueName, "\"" + exePath + "\"");
                    }
                }
            }
        }

        private static void MigrateLegacyRegistrationDuringUpdate(string installDir)
        {
            string exePath = Path.Combine(installDir, ExeFileName);
            try
            {
                bool hadLegacyUninstall = false;
                using (RegistryKey legacy = Registry.CurrentUser.OpenSubKey(LegacyUninstallRegKey, false))
                {
                    if (legacy != null) hadLegacyUninstall = true;
                }

                bool hasNewUninstall = false;
                using (RegistryKey cur = Registry.CurrentUser.OpenSubKey(UninstallRegKey, false))
                {
                    if (cur != null) hasNewUninstall = true;
                }

                bool startupEnabled = false;
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                {
                    if (runKey != null)
                    {
                        if (runKey.GetValue(LegacyRunValueName) != null)
                        {
                            startupEnabled = true;
                            runKey.DeleteValue(LegacyRunValueName, false);
                        }
                        if (runKey.GetValue(RunValueName) != null)
                        {
                            startupEnabled = true;
                        }
                        if (startupEnabled)
                        {
                            runKey.SetValue(RunValueName, "\"" + exePath + "\"");
                        }
                    }
                }

                if (hadLegacyUninstall || hasNewUninstall)
                {
                    RegisterInstallMetadata(installDir, startupEnabled);
                }

                string startMenuDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

                string oldStartLink = Path.Combine(startMenuDir, LegacyDisplayName + ".lnk");
                if (File.Exists(oldStartLink))
                {
                    File.Delete(oldStartLink);
                    CreateShortcut(Path.Combine(startMenuDir, AppDisplayName + ".lnk"), exePath, installDir, AppDisplayName);
                }

                string oldDeskLink = Path.Combine(desktopDir, LegacyDisplayName + ".lnk");
                if (File.Exists(oldDeskLink))
                {
                    File.Delete(oldDeskLink);
                    CreateShortcut(Path.Combine(desktopDir, AppDisplayName + ".lnk"), exePath, installDir, AppDisplayName);
                }
            }
            catch { }
        }

        internal static void DeleteKnownShortcuts()
        {
            try
            {
                string[] dirs =
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                };
                string[] names = { AppDisplayName + ".lnk", LegacyDisplayName + ".lnk" };
                foreach (string d in dirs)
                {
                    foreach (string n in names)
                    {
                        string p = Path.Combine(d, n);
                        if (File.Exists(p)) File.Delete(p);
                    }
                }
            }
            catch { }
        }

        internal static void CreateShortcut(string shortcutPath, string targetExe, string workDir, string description)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });

                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
            catch { }
        }

        internal static bool IsDotNet10DesktopRuntimeInstalled()
        {
            try
            {
                string[] roots =
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"dotnet\shared\Microsoft.WindowsDesktop.App"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"dotnet\shared\Microsoft.WindowsDesktop.App")
                };
                foreach (string root in roots)
                {
                    if (!Directory.Exists(root)) continue;
                    string[] dirs = Directory.GetDirectories(root, "10.*");
                    if (dirs.Length > 0) return true;
                }
            }
            catch { }
            return false;
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly TextBox _pathBox;
        private readonly CheckBox _chkStartMenu;
        private readonly CheckBox _chkDesktop;
        private readonly CheckBox _chkStartup;
        private readonly CheckBox _chkLaunch;
        private readonly ProgressBar _progressBar;
        private readonly Label _statusLabel;
        private readonly Button _installBtn;
        private readonly Button _browseBtn;

        private Point _dragStart;
        private bool _dragging;

        public SetupForm(string defaultInstallDir)
        {
            Text = "IranClock&DesktopWidget Setup";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(470, 405);
            BackColor = Color.FromArgb(11, 19, 36);
            DoubleBuffered = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            }
            catch { }

            Region = CreateRoundedRegion(Width, Height, 22);

            MouseDown += Form_MouseDown;
            MouseMove += Form_MouseMove;
            MouseUp += Form_MouseUp;

            var closeBtn = new Button
            {
                Text = "✕",
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.FromArgb(148, 163, 184),
                BackColor = Color.FromArgb(24, 34, 56),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Size = new Size(28, 28),
                Location = new Point(426, 16),
                Cursor = Cursors.Hand,
                TabStop = false
            };
            closeBtn.FlatAppearance.BorderSize = 0;
            closeBtn.Click += delegate { Close(); };
            Controls.Add(closeBtn);

            var titleLbl = new Label
            {
                Text = "IranClock&DesktopWidget",
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(24, 22)
            };
            Controls.Add(titleLbl);

            var verLbl = new Label
            {
                Text = "Installer · v" + Program.GetSetupVersion() + "  ·  Windows 11 Desktop Widget",
                Font = new Font("Segoe UI", 9f),
                ForeColor = Color.FromArgb(125, 211, 252),
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(25, 52)
            };
            Controls.Add(verLbl);

            var pathTitle = new Label
            {
                Text = "Install Location",
                Font = new Font("Segoe UI Semibold", 9.5f),
                ForeColor = Color.FromArgb(203, 213, 225),
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(25, 92)
            };
            Controls.Add(pathTitle);

            _pathBox = new TextBox
            {
                Text = defaultInstallDir,
                Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.FromArgb(20, 30, 52),
                ForeColor = Color.FromArgb(241, 245, 249),
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(25, 114),
                Size = new Size(340, 26)
            };
            Controls.Add(_pathBox);

            _browseBtn = new Button
            {
                Text = "Browse",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(28, 42, 72),
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Segoe UI Semibold", 9f),
                Location = new Point(372, 113),
                Size = new Size(74, 27),
                Cursor = Cursors.Hand
            };
            _browseBtn.FlatAppearance.BorderColor = Color.FromArgb(56, 78, 120);
            _browseBtn.Click += BrowseBtn_Click;
            Controls.Add(_browseBtn);

            _chkStartMenu = CreateOptionCheck("Create Start Menu shortcut", 156, true);
            _chkDesktop = CreateOptionCheck("Create Desktop shortcut", 184, false);
            _chkStartup = CreateOptionCheck("Start automatically with Windows (Auto-Boot)", 212, true);
            _chkLaunch = CreateOptionCheck("Launch IranClock&DesktopWidget after install", 240, true);
            Controls.Add(_chkStartMenu);
            Controls.Add(_chkDesktop);
            Controls.Add(_chkStartup);
            Controls.Add(_chkLaunch);

            bool hasNet10 = Program.IsDotNet10DesktopRuntimeInstalled();
            _statusLabel = new Label
            {
                Text = hasNet10
                    ? "Ready to install. Existing widget instances will be updated cleanly."
                    : "Note: .NET 10 Desktop Runtime was not detected (install may prompt).",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = hasNet10 ? Color.FromArgb(148, 163, 184) : Color.FromArgb(251, 191, 36),
                BackColor = Color.Transparent,
                Location = new Point(25, 286),
                Size = new Size(420, 20)
            };
            Controls.Add(_statusLabel);

            _progressBar = new ProgressBar
            {
                Location = new Point(25, 312),
                Size = new Size(421, 10),
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };
            Controls.Add(_progressBar);

            _installBtn = new Button
            {
                Text = "Install Now",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(14, 165, 233),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 10.5f),
                Location = new Point(296, 342),
                Size = new Size(150, 38),
                Cursor = Cursors.Hand
            };
            _installBtn.FlatAppearance.BorderSize = 0;
            _installBtn.Click += InstallBtn_Click;
            Controls.Add(_installBtn);

            var cancelBtn = new Button
            {
                Text = "Cancel",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(24, 34, 56),
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Segoe UI Semibold", 9.5f),
                Location = new Point(202, 342),
                Size = new Size(84, 38),
                Cursor = Cursors.Hand
            };
            cancelBtn.FlatAppearance.BorderColor = Color.FromArgb(48, 66, 100);
            cancelBtn.Click += delegate { Close(); };
            Controls.Add(cancelBtn);

            ActiveControl = _installBtn;
        }

        private CheckBox CreateOptionCheck(string text, int top, bool isChecked)
        {
            return new CheckBox
            {
                Text = text,
                UseMnemonic = false,
                Checked = isChecked,
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = Color.FromArgb(226, 232, 240),
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(26, top),
                Cursor = Cursors.Hand
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new LinearGradientBrush(
                new Point(0, 0),
                new Point(0, Height),
                Color.FromArgb(14, 23, 44),
                Color.FromArgb(6, 11, 22)))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }

            using (var pen = new Pen(Color.FromArgb(65, 255, 255, 255), 1.5f))
            {
                e.Graphics.DrawPath(pen, CreateRoundedPath(Width - 1, Height - 1, 22));
            }
        }

        private static Region CreateRoundedRegion(int w, int h, int radius)
        {
            return new Region(CreateRoundedPath(w, h, radius));
        }

        private static GraphicsPath CreateRoundedPath(int w, int h, int radius)
        {
            int d = radius * 2;
            var gp = new GraphicsPath();
            gp.AddArc(0, 0, d, d, 180, 90);
            gp.AddArc(w - d, 0, d, d, 270, 90);
            gp.AddArc(w - d, h - d, d, d, 0, 90);
            gp.AddArc(0, h - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        private void Form_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragStart = e.Location;
            }
        }

        private void Form_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                Location = new Point(Location.X + (e.X - _dragStart.X), Location.Y + (e.Y - _dragStart.Y));
            }
        }

        private void Form_MouseUp(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }

        private void BrowseBtn_Click(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.SelectedPath = _pathBox.Text;
                dlg.Description = "Select folder to install IranClock&DesktopWidget";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _pathBox.Text = Path.Combine(dlg.SelectedPath, "IranClockDesktopWidget");
                }
            }
        }

        private void InstallBtn_Click(object sender, EventArgs e)
        {
            string targetDir = _pathBox.Text.Trim();
            if (string.IsNullOrEmpty(targetDir)) return;

            _installBtn.Enabled = false;
            _browseBtn.Enabled = false;

            try
            {
                _statusLabel.Text = "Closing any running widget instances...";
                _progressBar.Value = 20;
                Application.DoEvents();
                Program.CloseRunningInstancesInDir(targetDir, 5000);

                _statusLabel.Text = "Extracting application files...";
                _progressBar.Value = 55;
                Application.DoEvents();
                Program.ExtractEmbeddedPayload(targetDir);
                Program.CleanupLegacyBinaries(targetDir);
                Program.CopySelfAsUninstaller(targetDir);

                _statusLabel.Text = "Registering shortcuts and Windows uninstall entry...";
                _progressBar.Value = 82;
                Application.DoEvents();
                Program.DeleteKnownShortcuts();
                Program.RegisterInstallMetadata(targetDir, _chkStartup.Checked);

                string exePath = Path.Combine(targetDir, "IranClockDesktopWidget.exe");
                if (_chkStartMenu.Checked)
                {
                    string startLink = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                        "IranClock&DesktopWidget.lnk");
                    Program.CreateShortcut(startLink, exePath, targetDir, "IranClock&DesktopWidget");
                }

                if (_chkDesktop.Checked)
                {
                    string deskLink = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        "IranClock&DesktopWidget.lnk");
                    Program.CreateShortcut(deskLink, exePath, targetDir, "IranClock&DesktopWidget");
                }

                _progressBar.Value = 100;
                _statusLabel.Text = "Installation complete!";
                Application.DoEvents();

                if (_chkLaunch.Checked && File.Exists(exePath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exePath,
                        WorkingDirectory = targetDir,
                        UseShellExecute = true
                    });
                }

                Close();
            }
            catch (Exception ex)
            {
                _statusLabel.Text = "Error: " + ex.Message;
                _statusLabel.ForeColor = Color.FromArgb(252, 165, 165);
                _installBtn.Enabled = true;
                _browseBtn.Enabled = true;
            }
        }
    }
}
