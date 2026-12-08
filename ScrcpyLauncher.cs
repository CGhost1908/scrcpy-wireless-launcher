using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ScrcpyWirelessLauncher
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [STAThread]
        static void Main(string[] args)
        {
            if (Environment.OSVersion.Version.Major >= 6)
                SetProcessDPIAware();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool forceUi = false;
            bool trayMode = false;
            int sidebarPid = 0;
            string sidebarSerial = "";
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "--ui", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "/ui", StringComparison.OrdinalIgnoreCase))
                {
                    forceUi = true;
                }
                else if (string.Equals(arg, "--tray", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(arg, "/tray", StringComparison.OrdinalIgnoreCase))
                {
                    trayMode = true;
                }
                else if (string.Equals(arg, "--sidebar", StringComparison.OrdinalIgnoreCase) && i + 2 < args.Length)
                {
                    int.TryParse(args[i + 1], out sidebarPid);
                    sidebarSerial = args[i + 2];
                    break;
                }
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string configPath = Path.Combine(baseDir, "phone-config.ini");
            var config = PhoneConfig.Load(configPath);

            if (sidebarPid > 0)
            {
                Application.Run(new SidebarForm(baseDir, sidebarPid, sidebarSerial));
                return;
            }

            if (trayMode)
            {
                bool createdNew;
                using (var trayMutex = new System.Threading.Mutex(true, "ScrcpyWirelessTrayMutex", out createdNew))
                {
                    if (!createdNew) return;
                    Application.Run(new TrayContext(baseDir, configPath));
                }
                return;
            }

            if (config.TrayEnabled)
                EnsureTrayRunning();

            bool uiCreatedNew;
            using (var uiMutex = new System.Threading.Mutex(true, "ScrcpyWirelessUiMutex", out uiCreatedNew))
            {
                if (!uiCreatedNew)
                {
                    FocusExistingWindow("ScrcpyLauncher");
                    return;
                }

                if (!forceUi)
                {
                    string failReason;
                    if (AdbHelper.TryAutoConnectAndLaunch(baseDir, config, configPath, out failReason))
                    {
                        return;
                    }
                    Application.Run(new MainForm(baseDir, config, failReason, true, false));
                }
                else
                {
                    Application.Run(new MainForm(baseDir, config, "Settings mode. Plug in USB or edit connection details manually.", false, true));
                }
            }
        }

        public static void FocusExistingWindow(string processName)
        {
            try
            {
                int selfId = Process.GetCurrentProcess().Id;
                foreach (var p in Process.GetProcessesByName(processName))
                {
                    if (p.Id == selfId) continue;
                    p.Refresh();
                    if (p.MainWindowHandle != IntPtr.Zero)
                    {
                        ShowWindow(p.MainWindowHandle, 9);
                        SetForegroundWindow(p.MainWindowHandle);
                        return;
                    }
                }
            }
            catch { }
        }

        public static void EnsureTrayRunning()
        {
            try
            {
                System.Threading.Mutex existing;
                if (System.Threading.Mutex.TryOpenExisting("ScrcpyWirelessTrayMutex", out existing))
                {
                    existing.Dispose();
                    return;
                }
                string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = "--tray",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(exePath)
                });
            }
            catch { }
        }

        public static void StopTrayRunning()
        {
            try
            {
                System.Threading.EventWaitHandle evt;
                if (System.Threading.EventWaitHandle.TryOpenExisting("ScrcpyWirelessTrayExit", out evt))
                {
                    evt.Set();
                    evt.Dispose();
                }
            }
            catch { }
        }
    }

    class PhoneConfig
    {
        public string Ip = "192.168.1.100";
        public string Port = "5555";
        public string DeviceName = "";
        public bool TrayEnabled = true;
        public string ScrcpyOpts = "-m 1280 -b 3M --max-fps=60 --video-codec=h264 --video-buffer=150 --audio-buffer=150";

        public string Endpoint
        {
            get { return string.IsNullOrWhiteSpace(Port) ? Ip.Trim() : Ip.Trim() + ":" + Port.Trim(); }
        }

        public static PhoneConfig Load(string path)
        {
            var cfg = new PhoneConfig();
            if (!File.Exists(path))
                return cfg;

            foreach (var rawLine in File.ReadAllLines(path, Encoding.UTF8))
            {
                var line = rawLine.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#") || line.StartsWith(";"))
                    continue;
                int idx = line.IndexOf('=');
                if (idx <= 0) continue;
                var key = line.Substring(0, idx).Trim().ToUpperInvariant();
                var val = line.Substring(idx + 1).Trim();
                if (key == "IP" && !string.IsNullOrEmpty(val)) cfg.Ip = val;
                else if (key == "PORT" && !string.IsNullOrEmpty(val)) cfg.Port = val;
                else if (key == "DEVICE_NAME") cfg.DeviceName = val;
                else if (key == "TRAY_ENABLED") cfg.TrayEnabled = !string.Equals(val, "false", StringComparison.OrdinalIgnoreCase);
                else if (key == "SCRCPY_OPTS") cfg.ScrcpyOpts = val;
            }
            return cfg;
        }

        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("IP=" + Ip.Trim());
            sb.AppendLine("PORT=" + Port.Trim());
            if (!string.IsNullOrWhiteSpace(DeviceName))
                sb.AppendLine("DEVICE_NAME=" + DeviceName.Trim());
            sb.AppendLine("TRAY_ENABLED=" + (TrayEnabled ? "true" : "false"));
            sb.AppendLine("SCRCPY_OPTS=" + ScrcpyOpts.Trim());
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
    }

    static class AdbHelper
    {
        public static string RunProcess(string exePath, string arguments, int timeoutMs, out int exitCode)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(exePath)
            };

            using (var proc = Process.Start(psi))
            {
                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();
                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(); } catch { }
                    exitCode = -1;
                    return "Timeout (" + (timeoutMs / 1000) + "s)";
                }
                Task.WaitAll(new Task[] { outTask, errTask }, 1000);
                exitCode = proc.ExitCode;
                return (outTask.Result + "\n" + errTask.Result).Trim();
            }
        }

        public static string DiscoverMdnsEndpoint(string adbPath)
        {
            int code;
            string output = RunProcess(adbPath, "mdns services", 3000, out code);
            if (string.IsNullOrEmpty(output)) return null;

            string tlsEndpoint = null;
            foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = Regex.Split(rawLine.Trim(), @"\s+");
                if (parts.Length >= 3)
                {
                    if (parts[1] == "_adb._tcp")
                        return parts[2];
                    if (tlsEndpoint == null && parts[1] == "_adb-tls-connect._tcp")
                        tlsEndpoint = parts[2];
                }
            }
            return tlsEndpoint;
        }

        public static bool IsDeviceOnline(string adbPath, string serial)
        {
            int code;
            string output = RunProcess(adbPath, "-s \"" + serial + "\" get-state", 2500, out code);
            return code == 0 && output.IndexOf("device", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string FindAnyConnectedWireless(string adbPath, string preferredEndpoint)
        {
            int code;
            string output = RunProcess(adbPath, "devices", 2000, out code);
            if (code == 0 && !string.IsNullOrEmpty(output))
            {
                foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = rawLine.Trim();
                    if (line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase)) continue;
                    var parts = Regex.Split(line, @"\s+");
                    if (parts.Length >= 2 && parts[1] == "device")
                    {
                        string serial = parts[0];
                        if (!serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) && serial.Contains(":"))
                            return serial;
                    }
                }
            }

            string mdns = DiscoverMdnsEndpoint(adbPath);
            if (!string.IsNullOrEmpty(mdns))
            {
                RunProcess(adbPath, "connect " + mdns, 2000, out code);
                if (IsDeviceOnline(adbPath, mdns))
                    return mdns;
            }

            if (!string.IsNullOrWhiteSpace(preferredEndpoint))
            {
                RunProcess(adbPath, "connect " + preferredEndpoint, 2000, out code);
                if (IsDeviceOnline(adbPath, preferredEndpoint))
                    return preferredEndpoint;
            }

            return null;
        }

        public static string FindUsbDeviceByState(string adbPath, string targetState)
        {
            int code;
            string output = RunProcess(adbPath, "devices", 2500, out code);
            if (code != 0 || string.IsNullOrEmpty(output)) return null;

            foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                if (line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = Regex.Split(line, @"\s+");
                if (parts.Length >= 2 && parts[1] == targetState)
                {
                    string serial = parts[0];
                    if (!serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) && !serial.Contains(":"))
                        return serial;
                }
            }
            return null;
        }

        public static string FindUsbDevice(string adbPath)
        {
            return FindUsbDeviceByState(adbPath, "device");
        }

        public static string GetPhoneWifiIp(string adbPath, string usbSerial)
        {
            int code;
            string wlanOut = RunProcess(adbPath, "-s \"" + usbSerial + "\" shell ip -f inet addr show wlan0", 3000, out code);
            if (code == 0 && !string.IsNullOrEmpty(wlanOut))
            {
                var m = Regex.Match(wlanOut, @"inet\s+(\d+\.\d+\.\d+\.\d+)");
                if (m.Success)
                    return m.Groups[1].Value;
            }

            string routeOut = RunProcess(adbPath, "-s \"" + usbSerial + "\" shell ip route", 3000, out code);
            if (code == 0 && !string.IsNullOrEmpty(routeOut))
            {
                var m = Regex.Match(routeOut, @"dev\s+wlan\d+.*?src\s+(\d+\.\d+\.\d+\.\d+)");
                if (m.Success)
                    return m.Groups[1].Value;
            }

            string propOut = RunProcess(adbPath, "-s \"" + usbSerial + "\" shell getprop dhcp.wlan0.ipaddress", 3000, out code);
            if (code == 0 && !string.IsNullOrEmpty(propOut))
            {
                var m = Regex.Match(propOut.Trim(), @"^(\d+\.\d+\.\d+\.\d+)$");
                if (m.Success)
                    return m.Groups[1].Value;
            }
            return null;
        }

        public static string EnableWirelessFromUsb(string adbPath, string usbSerial, PhoneConfig config, string configPath)
        {
            string wifiIp = GetPhoneWifiIp(adbPath, usbSerial);
            if (!string.IsNullOrEmpty(wifiIp))
                config.Ip = wifiIp;

            int code;
            RunProcess(adbPath, "-s \"" + usbSerial + "\" tcpip 5555", 5000, out code);
            if (code != 0)
                return null;

            config.Port = "5555";
            config.Save(configPath);

            string endpoint = config.Endpoint;
            System.Threading.Thread.Sleep(1500);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                RunProcess(adbPath, "connect " + endpoint, 4000, out code);
                if (IsDeviceOnline(adbPath, endpoint))
                    return endpoint;
                System.Threading.Thread.Sleep(1000);
            }

            return null;
        }

        public static string GetDeviceDisplayName(string adbPath, string serial)
        {
            string[] props = new[]
            {
                "ro.product.marketname",
                "ro.product.vendor.marketname",
                "ro.product.odm.marketname",
                "ro.product.model"
            };
            foreach (var prop in props)
            {
                int code;
                string val = RunProcess(adbPath, "-s \"" + serial + "\" shell getprop " + prop, 2500, out code);
                if (code == 0 && !string.IsNullOrWhiteSpace(val))
                {
                    string clean = SanitizeFileName(val.Trim());
                    if (!string.IsNullOrEmpty(clean))
                        return clean;
                }
            }
            return "Android Phone";
        }

        public static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, ' ');
            return Regex.Replace(name, @"\s+", " ").Trim();
        }

        public static void EnsureDeviceNameConfirmed(string baseDir, string adbPath, string serial, PhoneConfig config, string configPath, Form owner)
        {
            if (!string.IsNullOrWhiteSpace(config.DeviceName))
                return;

            string detected = GetDeviceDisplayName(adbPath, serial);
            using (var dlg = new DeviceNameForm(baseDir, detected))
            {
                DialogResult dr = owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
                if (dr == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedName))
                {
                    string newName = SanitizeFileName(dlg.SelectedName);
                    if (!string.IsNullOrEmpty(newName))
                    {
                        ShortcutHelper.UpdateStartMenuShortcuts(baseDir, config.DeviceName, newName);
                        config.DeviceName = newName;
                        config.Save(configPath);
                    }
                }
            }
        }

        public static void LaunchScrcpy(string baseDir, string targetArg, PhoneConfig config)
        {
            foreach (var existing in Process.GetProcessesByName("scrcpy"))
            {
                try
                {
                    existing.Refresh();
                    if (existing.MainWindowHandle != IntPtr.Zero)
                    {
                        Program.FocusExistingWindow("scrcpy");
                        return;
                    }
                }
                catch { }
            }

            string customPng = Path.Combine(baseDir, "icon.png");
            string scrcpyPng = Path.Combine(baseDir, "scrcpy.png");
            if (File.Exists(customPng))
            {
                try
                {
                    if (!File.Exists(scrcpyPng) || new FileInfo(customPng).Length != new FileInfo(scrcpyPng).Length)
                        File.Copy(customPng, scrcpyPng, true);
                }
                catch { }
            }

            string scrcpyExe = Path.Combine(baseDir, "scrcpy.exe");
            string titleArg = !string.IsNullOrWhiteSpace(config.DeviceName)
                ? " --window-title \"" + config.DeviceName.Replace("\"", "") + "\""
                : "";
            string args = targetArg + titleArg + " " + config.ScrcpyOpts;
            var psi = new ProcessStartInfo
            {
                FileName = scrcpyExe,
                Arguments = args.Trim(),
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = baseDir
            };
            psi.EnvironmentVariables["SCRCPY_ICON_DIR"] = baseDir.TrimEnd('\\');
            Process proc = Process.Start(psi);
            if (proc != null)
            {
                string serial = "";
                var m = Regex.Match(targetArg ?? "", @"-s\s+""?([^""\s]+)""?");
                if (m.Success) serial = m.Groups[1].Value;
                try
                {
                    string selfExe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = selfExe,
                        Arguments = "--sidebar " + proc.Id + " \"" + serial + "\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WorkingDirectory = baseDir
                    });
                }
                catch { }
            }
        }

        public static string FindAnyAlreadyOnlineDevice(string adbPath)
        {
            int code;
            string output = RunProcess(adbPath, "devices", 1500, out code);
            if (code != 0 || string.IsNullOrEmpty(output)) return null;

            string usbFallback = null;
            foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                if (line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = Regex.Split(line, @"\s+");
                if (parts.Length >= 2 && parts[1] == "device")
                {
                    string serial = parts[0];
                    if (serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase)) continue;
                    if (serial.Contains(":")) return serial;
                    if (usbFallback == null) usbFallback = serial;
                }
            }
            return usbFallback;
        }

        public static bool TryAutoConnectAndLaunch(string baseDir, PhoneConfig config, string configPath, out string failReason)
        {
            string adbPath = Path.Combine(baseDir, "adb.exe");
            int code;
            RunProcess(adbPath, "start-server", 4000, out code);

            // 0. Fast path: already connected in adb devices
            string alreadyOnline = FindAnyAlreadyOnlineDevice(adbPath);
            if (!string.IsNullOrEmpty(alreadyOnline))
            {
                EnsureDeviceNameConfirmed(baseDir, adbPath, alreadyOnline, config, configPath, null);
                LaunchScrcpy(baseDir, "-s \"" + alreadyOnline + "\"", config);
                failReason = null;
                return true;
            }

            // 1. mDNS discovery
            string mdns = DiscoverMdnsEndpoint(adbPath);
            if (!string.IsNullOrEmpty(mdns))
            {
                RunProcess(adbPath, "connect " + mdns, 4000, out code);
                if (IsDeviceOnline(adbPath, mdns))
                {
                    EnsureDeviceNameConfirmed(baseDir, adbPath, mdns, config, configPath, null);
                    LaunchScrcpy(baseDir, "-s \"" + mdns + "\"", config);
                    failReason = null;
                    return true;
                }
            }

            // 2. Saved IP:Port
            string saved = config.Endpoint;
            RunProcess(adbPath, "connect " + saved, 4000, out code);
            if (IsDeviceOnline(adbPath, saved))
            {
                EnsureDeviceNameConfirmed(baseDir, adbPath, saved, config, configPath, null);
                LaunchScrcpy(baseDir, "-s \"" + saved + "\"", config);
                failReason = null;
                return true;
            }

            // 3. Physical USB fallback -> enable wireless 5555 automatically & launch
            string usbSerial = FindUsbDevice(adbPath);
            if (!string.IsNullOrEmpty(usbSerial))
            {
                string wirelessEndpoint = EnableWirelessFromUsb(adbPath, usbSerial, config, configPath);
                string target = !string.IsNullOrEmpty(wirelessEndpoint) ? wirelessEndpoint : usbSerial;
                EnsureDeviceNameConfirmed(baseDir, adbPath, target, config, configPath, null);
                LaunchScrcpy(baseDir, "-s \"" + target + "\"", config);
                failReason = null;
                return true;
            }

            failReason = "Waiting for USB cable...";
            return false;
        }
    }

    static class ShortcutHelper
    {
        public static void UpdateStartMenuShortcuts(string baseDir, string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(newName)) return;

            string smDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Start Menu\Programs");
            if (!Directory.Exists(smDir)) return;

            string[] oldPrefixes = new[]
            {
                "scrcpy Wireless",
                "Nothing Phone (1)",
                oldName
            };
            foreach (var prefix in oldPrefixes)
            {
                if (string.IsNullOrWhiteSpace(prefix) || string.Equals(prefix, newName, StringComparison.OrdinalIgnoreCase))
                    continue;
                TryDelete(Path.Combine(smDir, prefix + ".lnk"));
                TryDelete(Path.Combine(smDir, prefix + " Settings.lnk"));
            }

            string exePath = Path.Combine(baseDir, "ScrcpyLauncher.exe");
            string icoPath = Path.Combine(baseDir, "nothing-phone-1.ico");

            CreateShortcut(Path.Combine(smDir, newName + ".lnk"), exePath, "", baseDir, icoPath, newName + " - scrcpy");
            CreateShortcut(Path.Combine(smDir, newName + " Settings.lnk"), exePath, "--ui", baseDir, icoPath, newName + " Connection Settings");
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void CreateShortcut(string lnkPath, string targetPath, string args, string workDir, string iconPath, string desc)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object sc = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = sc.GetType();
                scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { targetPath });
                scType.InvokeMember("Arguments", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { args });
                scType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { workDir });
                if (File.Exists(iconPath))
                    scType.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { iconPath + ",0" });
                scType.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { desc });
                scType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                Marshal.ReleaseComObject(sc);
                Marshal.ReleaseComObject(shell);
            }
            catch { }
        }
    }

    class DeviceNameForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly TextBox _txtName;
        public string SelectedName { get { return _txtName.Text.Trim(); } }

        public DeviceNameForm(string baseDir, string detectedName)
        {
            this.Text = "Device Name";
            this.ClientSize = new Size(370, 158);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.TopMost = true;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(16, 16, 18);
            this.ForeColor = Color.FromArgb(244, 244, 245);
            this.Font = new Font("Segoe UI", 9.5f);

            string iconPath = Path.Combine(baseDir, "nothing-phone-1.ico");
            if (File.Exists(iconPath))
            {
                try { this.Icon = new Icon(iconPath); } catch { }
            }

            var lblTitle = new Label
            {
                Text = "Confirm Device Name",
                Font = new Font("Segoe UI Semibold", 11f),
                ForeColor = Color.FromArgb(244, 244, 245),
                Location = new Point(20, 16),
                AutoSize = true
            };
            var lblHint = new Label
            {
                Text = "Used for Start Menu shortcuts & scrcpy window title:",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(161, 161, 170),
                Location = new Point(20, 42),
                AutoSize = true
            };

            _txtName = new TextBox
            {
                Text = detectedName ?? "Android Phone",
                Location = new Point(20, 66),
                Size = new Size(330, 26),
                BackColor = Color.FromArgb(32, 32, 38),
                ForeColor = Color.FromArgb(244, 244, 245),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5f)
            };

            var btnSave = new Button
            {
                Text = "Save & Apply",
                Location = new Point(20, 106),
                Size = new Size(216, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(215, 25, 33),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9f),
                DialogResult = DialogResult.OK,
                Cursor = Cursors.Hand
            };
            btnSave.FlatAppearance.BorderSize = 0;

            var btnSkip = new Button
            {
                Text = "Skip",
                Location = new Point(244, 106),
                Size = new Size(106, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(42, 42, 48),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9f),
                DialogResult = DialogResult.Cancel,
                Cursor = Cursors.Hand
            };
            btnSkip.FlatAppearance.BorderSize = 1;
            btnSkip.FlatAppearance.BorderColor = Color.FromArgb(52, 52, 60);

            this.Controls.AddRange(new Control[] { lblTitle, lblHint, _txtName, btnSave, btnSkip });
            this.AcceptButton = btnSave;
            this.CancelButton = btnSkip;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(this.Handle, 20, ref dark, sizeof(int));
            }
            catch { }
        }
    }

    class TrayContext : ApplicationContext
    {
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        private readonly string _baseDir;
        private readonly string _adbPath;
        private readonly string _configPath;
        private readonly NotifyIcon _notifyIcon;
        private readonly MenuItem _statusItem;
        private readonly MenuItem _autoUsbItem;
        private readonly Timer _pollTimer;
        private readonly Timer _exitWatchTimer;
        private readonly System.Threading.EventWaitHandle _exitEvent;
        private IntPtr _currentIconHandle = IntPtr.Zero;
        private bool _polling;
        private string _lastState = "";
        private string _handledUsbSerial = null;

        private static readonly Color GreenColor = Color.FromArgb(34, 197, 94);
        private static readonly Color BlueColor = Color.FromArgb(59, 130, 246);
        private static readonly Color GrayColor = Color.FromArgb(113, 113, 122);

        public TrayContext(string baseDir, string configPath)
        {
            _baseDir = baseDir;
            _adbPath = Path.Combine(baseDir, "adb.exe");
            _configPath = configPath;

            _statusItem = new MenuItem("Status: Checking...") { Enabled = false };
            _autoUsbItem = new MenuItem("Auto-connect on USB plug") { Checked = true };
            _autoUsbItem.Click += (s, e) => _autoUsbItem.Checked = !_autoUsbItem.Checked;
            var launchItem = new MenuItem("Mirror Screen", (s, e) => LaunchOrOpenPrompt());
            var settingsItem = new MenuItem("Open Settings", (s, e) => OpenForm(true));
            var exitItem = new MenuItem("Exit", (s, e) => ExitTray());

            var menu = new ContextMenu();
            menu.MenuItems.Add(_statusItem);
            menu.MenuItems.Add(_autoUsbItem);
            menu.MenuItems.Add("-");
            menu.MenuItems.Add(launchItem);
            menu.MenuItems.Add(settingsItem);
            menu.MenuItems.Add("-");
            menu.MenuItems.Add(exitItem);

            _notifyIcon = new NotifyIcon
            {
                Visible = true,
                ContextMenu = menu,
                Text = "scrcpy Wireless — Checking..."
            };
            SetTrayVisual(GrayColor, "Checking...", "init");
            _notifyIcon.DoubleClick += (s, e) => LaunchOrOpenPrompt();

            _pollTimer = new Timer { Interval = 4000 };
            _pollTimer.Tick += async (s, e) => await PollStatusAsync();
            _pollTimer.Start();

            _exitEvent = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "ScrcpyWirelessTrayExit");
            _exitWatchTimer = new Timer { Interval = 400 };
            _exitWatchTimer.Tick += (s, e) =>
            {
                if (_exitEvent.WaitOne(0))
                    ExitTray();
            };
            _exitWatchTimer.Start();

            // Initial check immediately
            var initTimer = new Timer { Interval = 150 };
            initTimer.Tick += async (s, e) =>
            {
                initTimer.Stop();
                initTimer.Dispose();
                await PollStatusAsync();
            };
            initTimer.Start();
        }

        private void SetTrayVisual(Color dotColor, string statusText, string stateKey)
        {
            if (_lastState == stateKey) return;
            _lastState = stateKey;

            var cfg = PhoneConfig.Load(_configPath);
            string label = string.IsNullOrWhiteSpace(cfg.DeviceName) ? "scrcpy Wireless" : cfg.DeviceName;
            string fullTip = label + " — " + statusText;
            if (fullTip.Length > 63) fullTip = fullTip.Substring(0, 63);
            _notifyIcon.Text = fullTip;
            _statusItem.Text = "Status: " + statusText;

            using (var bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);

                string pngPath = Path.Combine(_baseDir, "icon.png");
                if (File.Exists(pngPath))
                {
                    using (var pngBmp = new Bitmap(pngPath))
                    {
                        g.DrawImage(pngBmp, new Rectangle(0, 0, 32, 32));
                    }
                }
                else
                {
                    using (var frameBrush = new SolidBrush(Color.FromArgb(244, 244, 245)))
                    using (var screenBrush = new SolidBrush(Color.FromArgb(24, 24, 28)))
                    {
                        g.FillRectangle(frameBrush, 6, 2, 18, 28);
                        g.FillRectangle(screenBrush, 8, 5, 14, 22);
                    }
                }

                // Bright status indicator in top-right corner
                using (var ringBrush = new SolidBrush(Color.FromArgb(16, 16, 18)))
                using (var dotBrush = new SolidBrush(dotColor))
                {
                    g.FillEllipse(ringBrush, 17, 0, 15, 15);
                    g.FillEllipse(dotBrush, 19, 2, 11, 11);
                }

                IntPtr newHandle = bmp.GetHicon();
                Icon newIcon = Icon.FromHandle(newHandle);
                _notifyIcon.Icon = newIcon;
                if (_currentIconHandle != IntPtr.Zero)
                {
                    try { DestroyIcon(_currentIconHandle); } catch { }
                }
                _currentIconHandle = newHandle;
            }
        }

        private async Task PollStatusAsync()
        {
            if (_polling) return;
            _polling = true;
            try
            {
                var cfg = PhoneConfig.Load(_configPath);
                var result = await Task.Run(() =>
                {
                    int code;
                    AdbHelper.RunProcess(_adbPath, "start-server", 2500, out code);
                    string wireless = AdbHelper.FindAnyConnectedWireless(_adbPath, cfg.Endpoint);
                    if (!string.IsNullOrEmpty(wireless))
                        return Tuple.Create("wireless", wireless);
                    string usb = AdbHelper.FindUsbDevice(_adbPath);
                    if (!string.IsNullOrEmpty(usb))
                        return Tuple.Create("usb", usb);
                    return Tuple.Create("offline", "");
                });

                if (result.Item1 == "wireless")
                {
                    SetTrayVisual(GreenColor, "Wireless (" + result.Item2 + ")", "w:" + result.Item2);
                }
                else if (result.Item1 == "usb")
                {
                    string usb = result.Item2;
                    SetTrayVisual(BlueColor, "USB (" + usb + ")", "u:" + usb);

                    if (_autoUsbItem.Checked && _handledUsbSerial != usb && Process.GetProcessesByName("ScrcpyLauncher").Length <= 1)
                    {
                        _handledUsbSerial = usb;
                        string wirelessEp = await Task.Run(() => AdbHelper.EnableWirelessFromUsb(_adbPath, usb, cfg, _configPath));
                        if (!string.IsNullOrEmpty(wirelessEp))
                        {
                            SetTrayVisual(GreenColor, "Wireless (" + wirelessEp + ")", "w:" + wirelessEp);
                            AdbHelper.EnsureDeviceNameConfirmed(_baseDir, _adbPath, wirelessEp, cfg, _configPath, null);
                            AdbHelper.LaunchScrcpy(_baseDir, "-s \"" + wirelessEp + "\"", cfg);
                        }
                        else
                        {
                            AdbHelper.EnsureDeviceNameConfirmed(_baseDir, _adbPath, usb, cfg, _configPath, null);
                            AdbHelper.LaunchScrcpy(_baseDir, "-s \"" + usb + "\"", cfg);
                        }
                    }
                }
                else
                {
                    _handledUsbSerial = null;
                    SetTrayVisual(GrayColor, "Disconnected", "off");
                }
            }
            catch { }
            finally
            {
                _polling = false;
            }
        }

        private async void LaunchOrOpenPrompt()
        {
            var cfg = PhoneConfig.Load(_configPath);
            if (_lastState.StartsWith("w:") || _lastState.StartsWith("u:"))
            {
                string serial = _lastState.Substring(2);
                AdbHelper.EnsureDeviceNameConfirmed(_baseDir, _adbPath, serial, cfg, _configPath, null);
                AdbHelper.LaunchScrcpy(_baseDir, "-s \"" + serial + "\"", cfg);
                return;
            }
            if (_lastState == "off")
            {
                OpenForm(false);
                return;
            }

            string failReason = null;
            bool ok = await Task.Run(() => AdbHelper.TryAutoConnectAndLaunch(_baseDir, cfg, _configPath, out failReason));
            if (!ok)
                OpenForm(false);
            else
                await PollStatusAsync();
        }

        private void OpenForm(bool expanded)
        {
            try
            {
                string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = expanded ? "--ui" : "",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = _baseDir
                });
            }
            catch { }
        }

        private void ExitTray()
        {
            _pollTimer.Stop();
            _exitWatchTimer.Stop();
            _exitEvent.Dispose();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            if (_currentIconHandle != IntPtr.Zero)
            {
                try { DestroyIcon(_currentIconHandle); } catch { }
                _currentIconHandle = IntPtr.Zero;
            }
            Application.Exit();
        }
    }

    class SidebarForm : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private const uint GW_HWNDPREV = 3;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const byte VK_LMENU = 0xA4;
        private const byte VK_LSHIFT = 0xA0;

        private readonly string _adbPath;
        private readonly string _serial;
        private readonly Process _scrcpyProc;
        private readonly Timer _trackTimer;
        private readonly Panel _contentPanel;
        private readonly Button _btnExpandTab;
        private bool _expanded = true;

        private const int ExpandedWidth = 188;
        private const int ExpandedHeight = 394;
        private const int CollapsedWidth = 34;
        private const int CollapsedHeight = 34;

        public SidebarForm(string baseDir, int scrcpyPid, string serial)
        {
            _adbPath = Path.Combine(baseDir, "adb.exe");
            _serial = serial;
            try { _scrcpyProc = Process.GetProcessById(scrcpyPid); } catch { }

            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.Manual;
            this.ClientSize = new Size(ExpandedWidth, ExpandedHeight);
            this.BackColor = Color.FromArgb(18, 18, 22);
            this.ForeColor = Color.FromArgb(244, 244, 245);
            this.Font = new Font("Segoe UI", 8.5f);

            _contentPanel = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(ExpandedWidth, ExpandedHeight),
                BackColor = Color.FromArgb(18, 18, 22)
            };
            _contentPanel.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(48, 48, 56), 1f))
                    e.Graphics.DrawRectangle(pen, 0, 0, _contentPanel.Width - 1, _contentPanel.Height - 1);
            };

            var lblHead = new Label
            {
                Text = "CONTROLS",
                Font = new Font("Segoe UI Semibold", 8.2f),
                ForeColor = Color.FromArgb(161, 161, 170),
                Location = new Point(10, 9),
                AutoSize = true
            };
            var btnCollapse = new Button
            {
                Text = "",
                Location = new Point(ExpandedWidth - 30, 4),
                Size = new Size(24, 22),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 30, 36),
                Cursor = Cursors.Hand
            };
            btnCollapse.FlatAppearance.BorderSize = 0;
            btnCollapse.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Color.FromArgb(212, 212, 216), 1.6f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    e.Graphics.DrawLine(pen, 14, 6, 9, 11);
                    e.Graphics.DrawLine(pen, 9, 11, 14, 16);
                }
            };
            btnCollapse.Click += (s, e) => SetExpanded(false);
            _contentPanel.Controls.Add(lblHead);
            _contentPanel.Controls.Add(btnCollapse);

            var actions = new[]
            {
                Tuple.Create("Home", "Alt+H", "input keyevent 3"),
                Tuple.Create("Back", "Alt+B", "input keyevent 4"),
                Tuple.Create("Recents", "Alt+S", "input keyevent 187"),
                Tuple.Create("Power", "Alt+P", "input keyevent 26"),
                Tuple.Create("Vol +", "Alt+↑", "input keyevent 24"),
                Tuple.Create("Vol -", "Alt+↓", "input keyevent 25"),
                Tuple.Create("Screen Off", "Alt+O", "__KEY__:%o"),
                Tuple.Create("Screen On", "Shift+O", "__KEY__:%+o"),
                Tuple.Create("Rotate", "Alt+R", "__ROTATE__"),
                Tuple.Create("Fullscreen", "Alt+F", "__KEY__:%f"),
                Tuple.Create("Settings", "", "__SETTINGS__")
            };

            for (int idx = 0; idx < actions.Length; idx++)
            {
                int iconIndex = idx;
                string labelText = actions[idx].Item1;
                string hintText = actions[idx].Item2;
                string cmd = actions[idx].Item3;
                var btn = new Button
                {
                    Text = string.IsNullOrEmpty(hintText) ? labelText : (labelText + "  [" + hintText + "]"),
                    UseMnemonic = false,
                    Location = new Point(8, 34 + idx * 32),
                    Size = new Size(ExpandedWidth - 16, 28),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(28, 28, 34),
                    ForeColor = Color.FromArgb(244, 244, 245),
                    Font = new Font("Segoe UI", 8.2f),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(26, 0, 0, 0),
                    Cursor = Cursors.Hand
                };
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.BorderColor = Color.FromArgb(44, 44, 52);
                btn.Paint += (s, e) => DrawActionIcon(e.Graphics, iconIndex);
                btn.Click += async (s, e) => await ExecuteActionAsync(cmd);
                _contentPanel.Controls.Add(btn);
            }

            _btnExpandTab = new Button
            {
                Text = "",
                Location = new Point(0, 0),
                Size = new Size(CollapsedWidth, CollapsedHeight),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(24, 24, 28),
                Cursor = Cursors.Hand,
                Visible = false
            };
            _btnExpandTab.FlatAppearance.BorderSize = 1;
            _btnExpandTab.FlatAppearance.BorderColor = Color.FromArgb(52, 52, 60);
            _btnExpandTab.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Color.FromArgb(228, 228, 231), 1.6f))
                using (var dotBrush = new SolidBrush(Color.FromArgb(215, 25, 33)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    // Sliders / controls icon
                    g.DrawLine(pen, 8, 11, 25, 11);
                    g.DrawLine(pen, 8, 17, 25, 17);
                    g.DrawLine(pen, 8, 23, 25, 23);
                    g.FillEllipse(Brushes.White, 12, 9, 4, 4);
                    g.FillEllipse(dotBrush, 19, 15, 5, 5);
                    g.FillEllipse(Brushes.White, 11, 21, 4, 4);
                }
            };
            _btnExpandTab.Click += (s, e) => SetExpanded(true);

            this.Controls.Add(_contentPanel);
            this.Controls.Add(_btnExpandTab);

            _trackTimer = new Timer { Interval = 80 };
            _trackTimer.Tick += (s, e) => SyncWithScrcpy();
            _trackTimer.Start();
            this.FormClosed += (s, e) => { if (_trackTimer != null) _trackTimer.Stop(); };
        }

        private static void DrawActionIcon(Graphics g, int idx)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.FromArgb(161, 161, 170), 1.4f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                int x = 9, y = 8;
                switch (idx)
                {
                    case 0: // Home
                        g.DrawLines(pen, new[] { new Point(x, y + 6), new Point(x + 6, y), new Point(x + 12, y + 6) });
                        g.DrawRectangle(pen, x + 2, y + 6, 8, 6);
                        break;
                    case 1: // Back
                        g.DrawLine(pen, x + 11, y + 6, x + 1, y + 6);
                        g.DrawLines(pen, new[] { new Point(x + 5, y + 2), new Point(x + 1, y + 6), new Point(x + 5, y + 10) });
                        break;
                    case 2: // Recents
                        g.DrawRectangle(pen, x + 2, y + 2, 8, 8);
                        break;
                    case 3: // Power
                        g.DrawArc(pen, x + 1, y + 1, 10, 10, -55, 290);
                        g.DrawLine(pen, x + 6, y, x + 6, y + 5);
                        break;
                    case 4: // Vol +
                        g.DrawLines(pen, new[] { new Point(x + 1, y + 4), new Point(x + 4, y + 4), new Point(x + 7, y + 1), new Point(x + 7, y + 11), new Point(x + 4, y + 8), new Point(x + 1, y + 8), new Point(x + 1, y + 4) });
                        g.DrawLine(pen, x + 9, y + 6, x + 13, y + 6);
                        g.DrawLine(pen, x + 11, y + 4, x + 11, y + 8);
                        break;
                    case 5: // Vol -
                        g.DrawLines(pen, new[] { new Point(x + 1, y + 4), new Point(x + 4, y + 4), new Point(x + 7, y + 1), new Point(x + 7, y + 11), new Point(x + 4, y + 8), new Point(x + 1, y + 8), new Point(x + 1, y + 4) });
                        g.DrawLine(pen, x + 9, y + 6, x + 13, y + 6);
                        break;
                    case 6: // Screen Off
                        g.DrawArc(pen, x + 2, y + 1, 9, 10, 40, 220);
                        break;
                    case 7: // Screen On
                        g.DrawEllipse(pen, x + 3, y + 3, 6, 6);
                        g.DrawLine(pen, x + 6, y, x + 6, y + 1);
                        g.DrawLine(pen, x + 6, y + 11, x + 6, y + 12);
                        g.DrawLine(pen, x, y + 6, x + 1, y + 6);
                        g.DrawLine(pen, x + 11, y + 6, x + 12, y + 6);
                        break;
                    case 8: // Rotate
                        g.DrawArc(pen, x + 1, y + 1, 10, 10, 20, 270);
                        g.DrawLines(pen, new[] { new Point(x + 7, y + 1), new Point(x + 10, y + 2), new Point(x + 8, y + 5) });
                        break;
                    case 9: // Fullscreen
                        g.DrawLines(pen, new[] { new Point(x + 1, y + 4), new Point(x + 1, y + 1), new Point(x + 4, y + 1) });
                        g.DrawLines(pen, new[] { new Point(x + 8, y + 1), new Point(x + 11, y + 1), new Point(x + 11, y + 4) });
                        g.DrawLines(pen, new[] { new Point(x + 1, y + 8), new Point(x + 1, y + 11), new Point(x + 4, y + 11) });
                        g.DrawLines(pen, new[] { new Point(x + 8, y + 11), new Point(x + 11, y + 11), new Point(x + 11, y + 8) });
                        break;
                    case 10: // Settings
                        g.DrawEllipse(pen, x + 3, y + 3, 6, 6);
                        g.DrawLine(pen, x + 6, y, x + 6, y + 2);
                        g.DrawLine(pen, x + 6, y + 10, x + 6, y + 12);
                        g.DrawLine(pen, x, y + 6, x + 2, y + 6);
                        g.DrawLine(pen, x + 10, y + 6, x + 12, y + 6);
                        g.DrawLine(pen, x + 2, y + 2, x + 3, y + 3);
                        g.DrawLine(pen, x + 9, y + 9, x + 10, y + 10);
                        g.DrawLine(pen, x + 10, y + 2, x + 9, y + 3);
                        g.DrawLine(pen, x + 3, y + 9, x + 2, y + 10);
                        break;
                }
            }
        }

        private void SetExpanded(bool expanded)
        {
            _expanded = expanded;
            _contentPanel.Visible = expanded;
            _btnExpandTab.Visible = !expanded;
            this.ClientSize = expanded ? new Size(ExpandedWidth, ExpandedHeight) : new Size(CollapsedWidth, CollapsedHeight);
            SyncWithScrcpy();
        }

        private IntPtr GetScrcpyHandle()
        {
            if (_scrcpyProc == null) return IntPtr.Zero;
            try
            {
                if (_scrcpyProc.HasExited) return IntPtr.Zero;
                _scrcpyProc.Refresh();
                return _scrcpyProc.MainWindowHandle;
            }
            catch { return IntPtr.Zero; }
        }

        private void SyncWithScrcpy()
        {
            if (_scrcpyProc == null || _scrcpyProc.HasExited)
            {
                this.Close();
                return;
            }

            IntPtr hwnd = GetScrcpyHandle();
            if (hwnd == IntPtr.Zero) return;

            if (IsIconic(hwnd))
            {
                if (this.Visible) this.Visible = false;
                return;
            }
            if (!this.Visible) this.Visible = true;

            RECT r;
            if (!GetWindowRect(hwnd, out r)) return;

            var workArea = Screen.FromHandle(hwnd).WorkingArea;
            int targetX = r.Right + 2;
            if (targetX + this.Width > workArea.Right)
                targetX = Math.Max(workArea.Left, r.Left - this.Width - 2);
            int targetY = Math.Max(workArea.Top, Math.Min(r.Top + 32, workArea.Bottom - this.Height));

            if (this.Left != targetX || this.Top != targetY)
                this.Location = new Point(targetX, targetY);

            IntPtr prev = GetWindow(hwnd, GW_HWNDPREV);
            if (prev != this.Handle)
            {
                SetWindowPos(
                    this.Handle,
                    prev == IntPtr.Zero ? IntPtr.Zero : prev,
                    0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
        }

        private async Task ExecuteActionAsync(string cmd)
        {
            IntPtr hwnd = GetScrcpyHandle();
            if (cmd == "__SETTINGS__")
            {
                try
                {
                    string selfExe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = selfExe,
                        Arguments = "--ui",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WorkingDirectory = Path.GetDirectoryName(selfExe)
                    });
                }
                catch { }
                return;
            }

            if (cmd == "__ROTATE__")
            {
                if (!string.IsNullOrEmpty(_serial))
                {
                    await Task.Run(() =>
                    {
                        int code;
                        string cur = AdbHelper.RunProcess(_adbPath, "-s \"" + _serial + "\" shell settings get system user_rotation", 2000, out code).Trim();
                        string next = (cur == "1") ? "0" : "1";
                        AdbHelper.RunProcess(_adbPath, "-s \"" + _serial + "\" shell settings put system accelerometer_rotation 0", 2000, out code);
                        AdbHelper.RunProcess(_adbPath, "-s \"" + _serial + "\" shell settings put system user_rotation " + next, 2000, out code);
                    });
                }
                if (hwnd != IntPtr.Zero)
                    SetForegroundWindow(hwnd);
                return;
            }

            if (cmd.StartsWith("__KEY__:"))
            {
                string keys = cmd.Substring("__KEY__:".Length);
                if (hwnd != IntPtr.Zero)
                {
                    await SendScrcpyHotkeyAsync(hwnd, keys);
                }
                return;
            }

            if (!string.IsNullOrEmpty(_serial))
            {
                await Task.Run(() =>
                {
                    int code;
                    AdbHelper.RunProcess(_adbPath, "-s \"" + _serial + "\" shell " + cmd, 2500, out code);
                });
            }
            if (hwnd != IntPtr.Zero)
                SetForegroundWindow(hwnd);
        }

        private async Task SendScrcpyHotkeyAsync(IntPtr hwnd, string keys)
        {
            bool shift = keys.Contains("+");
            string mainPart = keys.Replace("%", "").Replace("+", "").Trim().ToUpperInvariant();

            byte vk = 0;
            bool extended = false;
            if (mainPart == "{LEFT}") { vk = 0x25; extended = true; }
            else if (mainPart == "{RIGHT}") { vk = 0x27; extended = true; }
            else if (mainPart.Length == 1 && mainPart[0] >= 'A' && mainPart[0] <= 'Z')
            {
                vk = (byte)mainPart[0];
            }
            if (vk == 0) return;

            SetForegroundWindow(hwnd);
            await Task.Delay(90);

            byte altScan = (byte)MapVirtualKey(VK_LMENU, 0);
            byte shiftScan = (byte)MapVirtualKey(VK_LSHIFT, 0);
            byte vkScan = (byte)MapVirtualKey(vk, 0);
            uint extFlag = extended ? KEYEVENTF_EXTENDEDKEY : 0;

            keybd_event(VK_LMENU, altScan, 0, UIntPtr.Zero);
            if (shift) keybd_event(VK_LSHIFT, shiftScan, 0, UIntPtr.Zero);
            await Task.Delay(25);
            keybd_event(vk, vkScan, extFlag, UIntPtr.Zero);
            await Task.Delay(40);
            keybd_event(vk, vkScan, extFlag | KEYEVENTF_KEYUP, UIntPtr.Zero);
            if (shift) keybd_event(VK_LSHIFT, shiftScan, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LMENU, altScan, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
    }

    class ShortcutsForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public ShortcutsForm(string baseDir)
        {
            this.Text = "scrcpy Shortcuts";
            this.ClientSize = new Size(390, 396);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = Color.FromArgb(16, 16, 18);
            this.ForeColor = Color.FromArgb(244, 244, 245);
            this.Font = new Font("Segoe UI", 9f);

            string iconPath = Path.Combine(baseDir, "nothing-phone-1.ico");
            if (File.Exists(iconPath))
            {
                try { this.Icon = new Icon(iconPath); } catch { }
            }

            var lblTitle = new Label
            {
                Text = "scrcpy Keyboard & Mouse Shortcuts",
                Font = new Font("Segoe UI Semibold", 11f),
                ForeColor = Color.FromArgb(244, 244, 245),
                Location = new Point(20, 16),
                AutoSize = true
            };
            this.Controls.Add(lblTitle);

            string[,] items = new string[,]
            {
                { "Alt + F", "Toggle fullscreen" },
                { "Alt + O", "Turn phone screen OFF (keep mirroring)" },
                { "Alt + Shift + O", "Turn phone screen ON" },
                { "Alt + P", "Power button" },
                { "Alt + H / Mid-Click", "Home" },
                { "Alt + B / Right-Click", "Back" },
                { "Alt + S", "App switcher (Recents)" },
                { "Alt + N", "Expand notifications" },
                { "Alt + Up / Down", "Volume Up / Down" },
                { "Alt + W", "Resize window to 1:1" },
                { "Alt + G", "Remove black borders" },
                { "Ctrl + C / V", "Copy / Paste with PC" }
            };

            int y = 50;
            for (int i = 0; i < items.GetLength(0); i++)
            {
                var row = new Panel
                {
                    Location = new Point(20, y),
                    Size = new Size(350, 24),
                    BackColor = (i % 2 == 0) ? Color.FromArgb(24, 24, 28) : Color.FromArgb(19, 19, 23)
                };
                var lblKey = new Label
                {
                    Text = items[i, 0],
                    Font = new Font("Consolas", 8.5f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(134, 239, 172),
                    Location = new Point(8, 4),
                    Size = new Size(145, 16)
                };
                var lblDesc = new Label
                {
                    Text = items[i, 1],
                    Font = new Font("Segoe UI", 8.5f),
                    ForeColor = Color.FromArgb(212, 212, 216),
                    Location = new Point(156, 3),
                    Size = new Size(190, 18)
                };
                row.Controls.Add(lblKey);
                row.Controls.Add(lblDesc);
                this.Controls.Add(row);
                y += 25;
            }

            var btnClose = new Button
            {
                Text = "Close",
                Location = new Point(270, 356),
                Size = new Size(100, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(42, 42, 48),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 8.8f),
                DialogResult = DialogResult.OK,
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderSize = 1;
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(52, 52, 60);
            this.Controls.Add(btnClose);
            this.AcceptButton = btnClose;
            this.CancelButton = btnClose;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(this.Handle, 20, ref dark, sizeof(int));
            }
            catch { }
        }
    }

    class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
        }
    }

    class MainForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly string _baseDir;
        private readonly string _adbPath;
        private readonly string _configPath;
        private readonly PhoneConfig _config;

        private DoubleBufferedPanel _heroPanel;
        private Label _lblSub;
        private Label _lblHeroTitle;
        private Label _lblHeroDesc;
        private Label _lblStatus;
        private Panel _statusDot;
        private Button _btnToggleAdvanced;
        private Panel _advancedPanel;

        private TextBox _txtIp;
        private TextBox _txtPort;
        private ComboBox _cmbMaxRes;
        private ComboBox _cmbBitrate;
        private ComboBox _cmbMaxFps;
        private ComboBox _cmbCodec;
        private TextBox _txtVideoBuf;
        private TextBox _txtAudioBuf;
        private TextBox _txtPairPort;
        private TextBox _txtPairCode;
        private TextBox _txtLog;

        private Button _btnConnect;
        private Button _btnPin5555;
        private Button _btnScan;
        private Button _btnUsb;
        private Button _btnDefaults;
        private Button _btnSave;
        private Button _btnPair;
        private Button _btnWirelessToggle;
        private Button _btnRenameDevice;
        private Button _btnUninstall;
        private CheckBox _chkAutoUsb;
        private CheckBox _chkTrayEnabled;

        private Timer _usbPollTimer;
        private Timer _animTimer;
        private float _animPhase = 0f;
        private bool _isBusy;
        private bool _usbPolling;
        private bool _advancedExpanded;
        private bool _wirelessConnected;
        private Color _currentAccent = Color.FromArgb(245, 158, 11);
        private int _visualMode = 0; // 0 = WaitingUsb, 1 = ConnectedWireless, 2 = ConnectedUsb

        private readonly Color _bgColor = Color.FromArgb(16, 16, 18);
        private readonly Color _cardColor = Color.FromArgb(24, 24, 28);
        private readonly Color _surfaceColor = Color.FromArgb(32, 32, 38);
        private readonly Color _borderColor = Color.FromArgb(52, 52, 60);
        private readonly Color _textColor = Color.FromArgb(244, 244, 245);
        private readonly Color _mutedColor = Color.FromArgb(161, 161, 170);
        private readonly Color _nothingRed = Color.FromArgb(215, 25, 33);

        private const int CompactHeight = 450;
        private const int ExpandedHeight = 847;

        public MainForm(string baseDir, PhoneConfig config, string initialStatus, bool autoWatchUsb, bool startExpanded)
        {
            _baseDir = baseDir;
            _adbPath = Path.Combine(baseDir, "adb.exe");
            _configPath = Path.Combine(baseDir, "phone-config.ini");
            _config = config;
            _advancedExpanded = startExpanded;

            InitializeUi(initialStatus, autoWatchUsb, startExpanded);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(this.Handle, 20, ref dark, sizeof(int));
            }
            catch { }
        }

        private void InitializeUi(string initialStatus, bool autoWatchUsb, bool startExpanded)
        {
            this.Text = "scrcpy Wireless";
            this.ClientSize = new Size(420, startExpanded ? ExpandedHeight : CompactHeight);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = _bgColor;
            this.ForeColor = _textColor;
            this.Font = new Font("Segoe UI", 9.5f);

            string iconPath = Path.Combine(_baseDir, "nothing-phone-1.ico");
            if (File.Exists(iconPath))
            {
                try { this.Icon = new Icon(iconPath); } catch { }
            }

            // Header
            var lblTitle = new Label
            {
                Text = "SCRCPY WIRELESS",
                Font = new Font("Segoe UI Semibold", 11.5f),
                ForeColor = _textColor,
                Location = new Point(24, 18),
                AutoSize = true
            };
            var redBadge = new Panel
            {
                Location = new Point(168, 24),
                Size = new Size(8, 8),
                BackColor = _nothingRed
            };
            _lblSub = new Label
            {
                Text = "Checking connection...",
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = _mutedColor,
                Location = new Point(24, 42),
                AutoSize = true
            };

            // Hero Illustration Panel (Nothing Phone (1) + USB-C Cable)
            _heroPanel = new DoubleBufferedPanel
            {
                Location = new Point(24, 72),
                Size = new Size(372, 195),
                BackColor = _cardColor
            };
            _heroPanel.Paint += HeroPanel_Paint;

            // Main Callout
            _lblHeroTitle = new Label
            {
                Text = "Connect your phone via USB cable",
                Font = new Font("Segoe UI Semibold", 12.5f),
                ForeColor = _textColor,
                Location = new Point(24, 280),
                Size = new Size(372, 26),
                TextAlign = ContentAlignment.MiddleCenter
            };
            _lblHeroDesc = new Label
            {
                Text = "Wireless ADB (5555) will be enabled automatically.\r\nOnce mirroring starts, you can unplug the cable.",
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = _mutedColor,
                Location = new Point(24, 308),
                Size = new Size(372, 36),
                TextAlign = ContentAlignment.TopCenter
            };

            // Status Bar
            var statusPanel = new Panel
            {
                Location = new Point(24, 356),
                Size = new Size(372, 38),
                BackColor = _surfaceColor
            };
            _statusDot = new Panel
            {
                Location = new Point(14, 14),
                Size = new Size(10, 10),
                BackColor = _currentAccent
            };
            _lblStatus = new Label
            {
                Text = initialStatus ?? "Waiting for USB cable...",
                Location = new Point(32, 9),
                Size = new Size(328, 20),
                ForeColor = _textColor,
                Font = new Font("Segoe UI", 8.8f),
                AutoEllipsis = true
            };
            statusPanel.Controls.Add(_statusDot);
            statusPanel.Controls.Add(_lblStatus);

            // Toggle Advanced Button
            _btnToggleAdvanced = new Button
            {
                Text = startExpanded ? "Hide Manual Settings ▲" : "Manual IP / Port Settings ▾",
                UseMnemonic = false,
                Location = new Point(24, 404),
                Size = new Size(372, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = _bgColor,
                ForeColor = _mutedColor,
                Font = new Font("Segoe UI", 8.8f),
                Cursor = Cursors.Hand
            };
            _btnToggleAdvanced.FlatAppearance.BorderSize = 0;
            _btnToggleAdvanced.FlatAppearance.MouseOverBackColor = _cardColor;
            _btnToggleAdvanced.Click += (s, e) => ToggleAdvanced();

            // Advanced Panel (collapsed by default)
            _advancedPanel = new Panel
            {
                Location = new Point(24, 442),
                Size = new Size(372, 392),
                BackColor = _bgColor,
                Visible = startExpanded
            };

            var lblIp = MakeLabel("Phone IP", 0, 4);
            _txtIp = MakeTextBox(_config.Ip, 0, 24, 165);

            var lblPort = MakeLabel("Port", 175, 4);
            _txtPort = MakeTextBox(_config.Port, 175, 24, 88);

            _btnScan = MakeButton("Scan mDNS", 273, 23, 99, 28, false);
            _btnScan.Click += async (s, e) => await ScanMdnsAsync();

            var lblMaxRes = MakeLabel("Max Res (-m)", 0, 60);
            _cmbMaxRes = MakeComboBox(new[] { "1280", "1600", "1920", "1024", "720", "Native" }, 0, 80, 118);

            var lblBitrate = MakeLabel("Bitrate (-b)", 127, 60);
            _cmbBitrate = MakeComboBox(new[] { "3M", "4M", "6M", "8M", "12M", "2M", "1M" }, 127, 80, 118);

            var lblMaxFps = MakeLabel("Max FPS", 254, 60);
            _cmbMaxFps = MakeComboBox(new[] { "60", "90", "120", "30" }, 254, 80, 118);

            var lblCodec = MakeLabel("Video Codec", 0, 110);
            _cmbCodec = MakeComboBox(new[] { "h264", "h265", "av1" }, 0, 130, 118);

            var lblVBuf = MakeLabel("Video Buf (ms)", 127, 110);
            _txtVideoBuf = MakeTextBox("150", 127, 130, 118);

            var lblABuf = MakeLabel("Audio Buf (ms)", 254, 110);
            _txtAudioBuf = MakeTextBox("150", 254, 130, 118);

            ParseScrcpyOpts(_config.ScrcpyOpts);

            var pairBox = new Panel
            {
                Location = new Point(0, 168),
                Size = new Size(372, 66),
                BackColor = _cardColor
            };
            var lblPairPort = MakeLabel("Pairing Port", 10, 8);
            lblPairPort.Font = new Font("Segoe UI", 8f);
            _txtPairPort = MakeTextBox("", 10, 26, 115);

            var lblPairCode = MakeLabel("6-Digit Code", 135, 8);
            lblPairCode.Font = new Font("Segoe UI", 8f);
            _txtPairCode = MakeTextBox("", 135, 26, 115);

            _btnPair = MakeButton("Pair", 260, 25, 102, 27, false);
            _btnPair.Click += async (s, e) => await PairDeviceAsync();
            pairBox.Controls.AddRange(new Control[] { lblPairPort, _txtPairPort, lblPairCode, _txtPairCode, _btnPair });

            _btnConnect = MakeButton("Connect", 0, 244, 92, 32, true);
            _btnConnect.Click += async (s, e) => await SaveAndConnectAsync();

            _btnPin5555 = MakeButton("Pin 5555", 97, 244, 74, 32, false);
            _btnPin5555.Click += async (s, e) => await Pin5555Async();

            _btnUsb = MakeButton("Open USB", 176, 244, 70, 32, false);
            _btnUsb.Click += async (s, e) => await LaunchUsbAsync();

            _btnDefaults = MakeButton("Defaults", 251, 244, 63, 32, false);
            _btnDefaults.Click += (s, e) =>
            {
                _txtPort.Text = "5555";
                ParseScrcpyOpts("-m 1280 -b 3M --max-fps=60 --video-codec=h264 --video-buffer=150 --audio-buffer=150");
                SaveFieldsToConfig();
                SetStatus("Default settings restored.", Color.FromArgb(34, 197, 94));
                AppendLog("Restored defaults: " + _config.ScrcpyOpts);
            };

            _btnSave = MakeButton("Save", 319, 244, 53, 32, false);
            _btnSave.Click += (s, e) =>
            {
                SaveFieldsToConfig();
                SetStatus("Settings saved.", Color.FromArgb(34, 197, 94));
                AppendLog("Saved: " + _config.Endpoint);
            };

            _btnWirelessToggle = MakeButton("Connect Wireless", 0, 282, 196, 30, false);
            _btnWirelessToggle.ForeColor = Color.FromArgb(134, 239, 172);
            _btnWirelessToggle.Click += async (s, e) =>
            {
                if (_wirelessConnected)
                    await DisableWirelessAsync();
                else
                    await ConnectWirelessAsync();
            };

            _btnRenameDevice = MakeButton("Rename", 202, 282, 94, 30, false);
            _btnRenameDevice.Click += (s, e) => RenameDeviceManual();

            _btnUninstall = MakeButton("Uninstall", 302, 282, 70, 30, false);
            _btnUninstall.ForeColor = Color.FromArgb(252, 165, 165);
            _btnUninstall.Click += (s, e) => UninstallApp();

            _chkAutoUsb = new CheckBox
            {
                Text = "Auto-enable wireless (5555) & launch when USB is plugged in",
                UseMnemonic = false,
                Checked = autoWatchUsb,
                Location = new Point(0, 318),
                AutoSize = true,
                ForeColor = _textColor,
                Font = new Font("Segoe UI", 8.3f)
            };

            _chkTrayEnabled = new CheckBox
            {
                Text = "Show system tray status icon",
                Checked = _config.TrayEnabled,
                Location = new Point(0, 340),
                AutoSize = true,
                ForeColor = _textColor,
                Font = new Font("Segoe UI", 8.3f)
            };
            _chkTrayEnabled.CheckedChanged += (s, e) =>
            {
                _config.TrayEnabled = _chkTrayEnabled.Checked;
                _config.Save(_configPath);
                if (_config.TrayEnabled)
                {
                    Program.EnsureTrayRunning();
                    SetStatus("System tray icon enabled.", Color.FromArgb(34, 197, 94));
                }
                else
                {
                    Program.StopTrayRunning();
                    SetStatus("System tray icon disabled.", Color.FromArgb(245, 158, 11));
                }
            };

            _txtLog = new TextBox
            {
                Location = new Point(0, 364),
                Size = new Size(372, 24),
                ReadOnly = true,
                BackColor = Color.FromArgb(14, 14, 16),
                ForeColor = _mutedColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8f)
            };
            if (!string.IsNullOrEmpty(initialStatus))
                _txtLog.Text = initialStatus;

            _advancedPanel.Controls.AddRange(new Control[]
            {
                lblIp, _txtIp, lblPort, _txtPort, _btnScan,
                lblMaxRes, _cmbMaxRes, lblBitrate, _cmbBitrate, lblMaxFps, _cmbMaxFps,
                lblCodec, _cmbCodec, lblVBuf, _txtVideoBuf, lblABuf, _txtAudioBuf,
                pairBox,
                _btnConnect, _btnPin5555, _btnUsb, _btnDefaults, _btnSave,
                _btnWirelessToggle, _btnRenameDevice, _btnUninstall,
                _chkAutoUsb, _chkTrayEnabled, _txtLog
            });

            this.Controls.AddRange(new Control[]
            {
                lblTitle, redBadge, _lblSub,
                _heroPanel,
                _lblHeroTitle, _lblHeroDesc,
                statusPanel,
                _btnToggleAdvanced,
                _advancedPanel
            });

            this.AcceptButton = _btnConnect;

            _animTimer = new Timer { Interval = 45 };
            _animTimer.Tick += (s, e) =>
            {
                _animPhase = (_animPhase + 0.05f) % 1.0f;
                _heroPanel.Invalidate();
            };
            _animTimer.Start();

            _usbPollTimer = new Timer { Interval = 1500 };
            _usbPollTimer.Tick += async (s, e) => await PollUsbAsync();
            _usbPollTimer.Start();

            this.Shown += async (s, e) => await CheckLiveConnectionAsync();

            this.FormClosed += (s, e) =>
            {
                if (_usbPollTimer != null) _usbPollTimer.Stop();
                if (_animTimer != null) _animTimer.Stop();
            };
        }

        private void HeroPanel_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int cx = _heroPanel.Width / 2;

            using (var borderPen = new Pen(Color.FromArgb(42, 42, 48), 1f))
            {
                g.DrawRectangle(borderPen, 0, 0, _heroPanel.Width - 1, _heroPanel.Height - 1);
            }

            // Phone body (Nothing Phone 1 silhouette)
            int pw = 66, ph = 114;
            int px = cx - pw / 2;
            int py = (_visualMode == 1) ? 38 : 18;
            using (var bodyBrush = new SolidBrush(Color.FromArgb(18, 18, 22)))
            using (var bodyPen = new Pen(_visualMode == 0 ? Color.FromArgb(90, 90, 102) : Color.FromArgb(34, 197, 94), 1.8f))
            using (var path = RoundedRect(new Rectangle(px, py, pw, ph), 12))
            {
                g.FillPath(bodyBrush, path);
                g.DrawPath(bodyPen, path);
            }

            // Camera pill
            using (var camPen = new Pen(Color.FromArgb(115, 115, 128), 1.4f))
            using (var camPath = RoundedRect(new Rectangle(px + 8, py + 9, 13, 27), 6))
            {
                g.DrawPath(camPen, camPath);
                g.DrawEllipse(camPen, px + 11, py + 12, 7, 7);
                g.DrawEllipse(camPen, px + 11, py + 24, 7, 7);
            }

            // Red Nothing dot
            using (var redBrush = new SolidBrush(_nothingRed))
            {
                g.FillEllipse(redBrush, px + pw - 16, py + 13, 5, 5);
            }

            // Signature Glyph Center C-Ring
            int glyphAlpha = 140 + (int)(110 * Math.Sin(_animPhase * Math.PI * 2));
            Color glyphColor = _visualMode == 0
                ? Color.FromArgb(glyphAlpha, 235, 235, 245)
                : Color.FromArgb(glyphAlpha, 134, 239, 172);
            using (var glyphPen = new Pen(glyphColor, 2.4f))
            {
                glyphPen.StartCap = LineCap.Round;
                glyphPen.EndCap = LineCap.Round;
                g.DrawArc(glyphPen, cx - 15, py + 38, 30, 30, 35, 290);
                g.DrawLine(glyphPen, cx, py + 84, cx, py + 98);
                using (var dotBrush = new SolidBrush(glyphColor))
                {
                    g.FillEllipse(dotBrush, cx - 1.5f, py + 102, 3, 3);
                }
            }

            if (_visualMode == 1)
            {
                // Connected Wirelessly: radiating signal arcs on left & right, NO cable
                int waveCy = py + ph / 2;
                for (int i = 0; i < 3; i++)
                {
                    float phase = (_animPhase + i * 0.33f) % 1.0f;
                    int alpha = (int)(220 * (1.0f - phase));
                    int r = 44 + (int)(phase * 38);
                    using (var wavePen = new Pen(Color.FromArgb(alpha, 34, 197, 94), 2.2f))
                    {
                        wavePen.StartCap = LineCap.Round;
                        wavePen.EndCap = LineCap.Round;
                        g.DrawArc(wavePen, cx - r, waveCy - r, r * 2, r * 2, 145, 70);
                        g.DrawArc(wavePen, cx - r, waveCy - r, r * 2, r * 2, -35, 70);
                    }
                }
            }
            else
            {
                // USB-C port at bottom of phone
                int portY = py + ph;
                using (var portBrush = new SolidBrush(Color.FromArgb(75, 75, 86)))
                {
                    g.FillRectangle(portBrush, cx - 7, portY - 2, 14, 3);
                }

                // ConnectedUsb: plugged flush into port; WaitingUsb: animated gap
                int plugTop = (_visualMode == 2)
                    ? portY - 2
                    : portY + 14 - (int)(8 * Math.Sin(_animPhase * Math.PI));

                using (var cordPen = new Pen(Color.FromArgb(120, 120, 132), 3.2f))
                {
                    g.DrawLine(cordPen, cx, plugTop + 22, cx, _heroPanel.Height - 4);
                }

                if (_visualMode == 2)
                {
                    // Animated green data pulse traveling up the cable
                    int pulseY = (_heroPanel.Height - 8) - (int)(_animPhase * ((_heroPanel.Height - 8) - (plugTop + 22)));
                    using (var pulseBrush = new SolidBrush(Color.FromArgb(34, 197, 94)))
                    {
                        g.FillEllipse(pulseBrush, cx - 4, pulseY - 4, 8, 8);
                    }
                }
                else
                {
                    using (var tipBrush = new SolidBrush(Color.FromArgb(200, 200, 210)))
                    {
                        g.FillRectangle(tipBrush, cx - 5, plugTop, 10, 7);
                    }
                }

                using (var plugBrush = new SolidBrush(Color.FromArgb(52, 52, 60)))
                using (var plugPen = new Pen(_currentAccent, 1.5f))
                using (var plugPath = RoundedRect(new Rectangle(cx - 10, plugTop + 6, 20, 18), 4))
                {
                    g.FillPath(plugBrush, plugPath);
                    g.DrawPath(plugPen, plugPath);
                }
            }
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void ToggleAdvanced()
        {
            _advancedExpanded = !_advancedExpanded;
            _advancedPanel.Visible = _advancedExpanded;
            _btnToggleAdvanced.Text = _advancedExpanded ? "Hide Manual Settings ▲" : "Manual IP / Port Settings ▾";
            this.ClientSize = new Size(420, _advancedExpanded ? ExpandedHeight : CompactHeight);
        }

        private Label MakeLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                ForeColor = _mutedColor,
                Font = new Font("Segoe UI", 8.5f)
            };
        }

        private TextBox MakeTextBox(string text, int x, int y, int width)
        {
            return new TextBox
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, 26),
                BackColor = _surfaceColor,
                ForeColor = _textColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.2f)
            };
        }

        private ComboBox MakeComboBox(string[] items, int x, int y, int width)
        {
            var cb = new ComboBox
            {
                Location = new Point(x, y),
                Size = new Size(width, 26),
                BackColor = _surfaceColor,
                ForeColor = _textColor,
                FlatStyle = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDown,
                Font = new Font("Segoe UI", 9.0f)
            };
            cb.Items.AddRange(items);
            return cb;
        }

        private void ParseScrcpyOpts(string opts)
        {
            string res = "1280", br = "3M", fps = "60", codec = "h264", vbuf = "150", abuf = "150";
            if (!string.IsNullOrWhiteSpace(opts))
            {
                var mRes = Regex.Match(opts, @"(?:^|\s)-m\s+(\S+)");
                if (mRes.Success) res = mRes.Groups[1].Value;

                var mBr = Regex.Match(opts, @"(?:^|\s)-b\s+(\S+)");
                if (mBr.Success) br = mBr.Groups[1].Value;

                var mFps = Regex.Match(opts, @"--max-fps=(\S+)");
                if (mFps.Success) fps = mFps.Groups[1].Value;

                var mCodec = Regex.Match(opts, @"--video-codec=(\S+)");
                if (mCodec.Success) codec = mCodec.Groups[1].Value;

                var mVBuf = Regex.Match(opts, @"--video-buffer=(\S+)");
                if (mVBuf.Success) vbuf = mVBuf.Groups[1].Value;

                var mABuf = Regex.Match(opts, @"--audio-buffer=(\S+)");
                if (mABuf.Success) abuf = mABuf.Groups[1].Value;
            }
            _cmbMaxRes.Text = res;
            _cmbBitrate.Text = br;
            _cmbMaxFps.Text = fps;
            _cmbCodec.Text = codec;
            _txtVideoBuf.Text = vbuf;
            _txtAudioBuf.Text = abuf;
        }

        private string BuildScrcpyOpts()
        {
            var parts = new System.Collections.Generic.List<string>();
            string res = _cmbMaxRes.Text.Trim();
            if (!string.IsNullOrEmpty(res) && !string.Equals(res, "Native", StringComparison.OrdinalIgnoreCase) && res != "0")
                parts.Add("-m " + res);
            string br = _cmbBitrate.Text.Trim();
            if (!string.IsNullOrEmpty(br))
                parts.Add("-b " + br);
            string fps = _cmbMaxFps.Text.Trim();
            if (!string.IsNullOrEmpty(fps))
                parts.Add("--max-fps=" + fps);
            string codec = _cmbCodec.Text.Trim();
            if (!string.IsNullOrEmpty(codec))
                parts.Add("--video-codec=" + codec);
            string vbuf = _txtVideoBuf.Text.Trim();
            if (!string.IsNullOrEmpty(vbuf))
                parts.Add("--video-buffer=" + vbuf);
            string abuf = _txtAudioBuf.Text.Trim();
            if (!string.IsNullOrEmpty(abuf))
                parts.Add("--audio-buffer=" + abuf);
            return string.Join(" ", parts);
        }

        private Button MakeButton(string text, int x, int y, int w, int h, bool primary)
        {
            var btn = new Button
            {
                Text = text,
                UseMnemonic = false,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = primary ? _nothingRed : Color.FromArgb(42, 42, 48),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 8.8f),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = primary ? 0 : 1;
            btn.FlatAppearance.BorderColor = _borderColor;
            return btn;
        }

        private void SetStatus(string text, Color dotColor)
        {
            _lblStatus.Text = text;
            _currentAccent = dotColor;
            _statusDot.BackColor = dotColor;
            _heroPanel.Invalidate();
        }

        private void AppendLog(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            _txtLog.Text = text.Trim();
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            _btnConnect.Enabled = !busy;
            _btnPin5555.Enabled = !busy;
            _btnScan.Enabled = !busy;
            _btnUsb.Enabled = !busy;
            _btnDefaults.Enabled = !busy;
            _btnSave.Enabled = !busy;
            _btnPair.Enabled = !busy;
            _btnWirelessToggle.Enabled = !busy;
            _btnRenameDevice.Enabled = !busy;
            _btnUninstall.Enabled = !busy;
        }

        private void UninstallApp()
        {
            var dr = MessageBox.Show(
                this,
                "Remove scrcpy Wireless Launcher, scrcpy, and all Start Menu shortcuts?",
                "Uninstall",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (dr != DialogResult.Yes) return;

            Program.StopTrayRunning();
            foreach (var name in new[] { "scrcpy", "adb" })
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try { p.Kill(); } catch { }
                }
            }

            try
            {
                string smDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Start Menu\Programs");
                if (Directory.Exists(smDir))
                {
                    foreach (var f in Directory.GetFiles(smDir, "*.lnk", SearchOption.AllDirectories))
                    {
                        string fn = Path.GetFileName(f);
                        if (fn.IndexOf("scrcpy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("Nothing Phone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            (!string.IsNullOrWhiteSpace(_config.DeviceName) && fn.IndexOf(_config.DeviceName, StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            try { File.Delete(f); } catch { }
                        }
                    }
                }
            }
            catch { }

            try
            {
                string dir = _baseDir.TrimEnd('\\');
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + dir + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetTempPath()
                });
            }
            catch { }

            Application.Exit();
        }

        private void SetWirelessToggleState(bool connected)
        {
            _wirelessConnected = connected;
            if (connected)
            {
                _btnWirelessToggle.Text = "Disconnect & Disable Wireless";
                _btnWirelessToggle.ForeColor = Color.FromArgb(252, 165, 165);
            }
            else
            {
                _btnWirelessToggle.Text = "Connect Wireless";
                _btnWirelessToggle.ForeColor = Color.FromArgb(134, 239, 172);
            }
        }

        private void RenameDeviceManual()
        {
            string current = string.IsNullOrWhiteSpace(_config.DeviceName) ? "Android Phone" : _config.DeviceName;
            using (var dlg = new DeviceNameForm(_baseDir, current))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedName))
                {
                    string newName = AdbHelper.SanitizeFileName(dlg.SelectedName);
                    if (!string.IsNullOrEmpty(newName))
                    {
                        ShortcutHelper.UpdateStartMenuShortcuts(_baseDir, _config.DeviceName, newName);
                        _config.DeviceName = newName;
                        _config.Save(_configPath);
                        SetStatus("Renamed shortcuts to: " + newName, Color.FromArgb(34, 197, 94));
                        AppendLog("Device renamed: " + newName);
                    }
                }
            }
        }

        private void SaveFieldsToConfig()
        {
            _config.Ip = _txtIp.Text.Trim();
            _config.Port = _txtPort.Text.Trim();
            _config.ScrcpyOpts = BuildScrcpyOpts();
            _config.Save(_configPath);
        }

        private async Task CheckLiveConnectionAsync()
        {
            if (_isBusy) return;
            try
            {
                var state = await Task.Run(() =>
                {
                    int code;
                    AdbHelper.RunProcess(_adbPath, "start-server", 2500, out code);
                    string wireless = AdbHelper.FindAnyConnectedWireless(_adbPath, _config.Endpoint);
                    if (!string.IsNullOrEmpty(wireless))
                        return Tuple.Create("wireless", wireless);
                    string usb = AdbHelper.FindUsbDevice(_adbPath);
                    if (!string.IsNullOrEmpty(usb))
                        return Tuple.Create("usb", usb);
                    return Tuple.Create("none", "");
                });

                if (_isBusy) return;

                if (state.Item1 == "wireless")
                {
                    _visualMode = 1;
                    SetWirelessToggleState(true);
                    _lblSub.Text = "Connected wirelessly (" + state.Item2 + ")";
                    _lblHeroTitle.Text = "Phone is Connected (Wireless)";
                    _lblHeroDesc.Text = "Wireless ADB is active at " + state.Item2 + ".\r\nClick Connect below to launch scrcpy.";
                    SetStatus("Connected wirelessly (" + state.Item2 + ")", Color.FromArgb(34, 197, 94));
                }
                else if (state.Item1 == "usb")
                {
                    _visualMode = 2;
                    SetWirelessToggleState(false);
                    _lblSub.Text = "Connected via USB (" + state.Item2 + ")";
                    _lblHeroTitle.Text = "Phone is Connected (USB)";
                    _lblHeroDesc.Text = "USB device detected.\r\nClick Connect Wireless, Open USB, or Pin 5555 below.";
                    SetStatus("Connected via USB (" + state.Item2 + ")", Color.FromArgb(34, 197, 94));
                }
                else
                {
                    _visualMode = 0;
                    SetWirelessToggleState(false);
                    _lblSub.Text = "Wireless connection unavailable";
                    _lblHeroTitle.Text = "Connect your phone via USB cable";
                    _lblHeroDesc.Text = "Wireless ADB (5555) will be enabled automatically.\r\nOnce mirroring starts, you can unplug the cable.";
                    SetStatus("Waiting for USB cable...", Color.FromArgb(245, 158, 11));
                }
            }
            catch { }
        }

        private async Task PollUsbAsync()
        {
            if (!_chkAutoUsb.Checked || _isBusy || _usbPolling) return;
            _usbPolling = true;
            try
            {
                var usbResult = await Task.Run(() =>
                {
                    string dev = AdbHelper.FindUsbDevice(_adbPath);
                    string unauth = string.IsNullOrEmpty(dev) ? AdbHelper.FindUsbDeviceByState(_adbPath, "unauthorized") : null;
                    return Tuple.Create(dev, unauth);
                });

                if (!string.IsNullOrEmpty(usbResult.Item2))
                {
                    SetStatus("Please tap 'Allow USB debugging' on your phone!", Color.FromArgb(245, 158, 11));
                    return;
                }

                string usb = usbResult.Item1;
                if (!string.IsNullOrEmpty(usb) && _chkAutoUsb.Checked && !_isBusy)
                {
                    _usbPollTimer.Stop();
                    SetBusy(true);
                    _lblHeroTitle.Text = "USB Detected, Configuring...";
                    SetStatus("Enabling wireless ADB (port 5555)...", Color.FromArgb(59, 130, 246));
                    AppendLog("USB detected: " + usb + " -> enabling wireless mode...");

                    string wirelessEp = await Task.Run(() => AdbHelper.EnableWirelessFromUsb(_adbPath, usb, _config, _configPath));
                    if (!string.IsNullOrEmpty(wirelessEp))
                    {
                        _txtIp.Text = _config.Ip;
                        _txtPort.Text = _config.Port;
                        _lblHeroTitle.Text = "Wireless Connected!";
                        SetStatus("Ready (" + wirelessEp + ")! You can unplug the cable.", Color.FromArgb(34, 197, 94));
                        AppendLog("Wireless connected: " + wirelessEp);
                        AdbHelper.EnsureDeviceNameConfirmed(_baseDir, _adbPath, wirelessEp, _config, _configPath, this);
                        AdbHelper.LaunchScrcpy(_baseDir, "-s \"" + wirelessEp + "\"", _config);
                    }
                    else
                    {
                        _lblHeroTitle.Text = "Launching via USB...";
                        SetStatus("Wi-Fi unreachable, launching over USB...", Color.FromArgb(34, 197, 94));
                        AppendLog("Wi-Fi unreachable, launching over USB.");
                        AdbHelper.EnsureDeviceNameConfirmed(_baseDir, _adbPath, usb, _config, _configPath, this);
                        AdbHelper.LaunchScrcpy(_baseDir, "-s \"" + usb + "\"", _config);
                    }

                    await Task.Delay(900);
                    this.Close();
                }
            }
            catch { }
            finally
            {
                _usbPolling = false;
            }
        }

        private async Task ScanMdnsAsync()
        {
            SetBusy(true);
            SetStatus("Scanning mDNS for phone...", Color.FromArgb(59, 130, 246));
            try
            {
                string found = await Task.Run(() =>
                {
                    int code;
                    AdbHelper.RunProcess(_adbPath, "start-server", 3000, out code);
                    return AdbHelper.DiscoverMdnsEndpoint(_adbPath);
                });

                if (!string.IsNullOrEmpty(found))
                {
                    int colon = found.LastIndexOf(':');
                    if (colon > 0)
                    {
                        _txtIp.Text = found.Substring(0, colon);
                        _txtPort.Text = found.Substring(colon + 1);
                    }
                    else
                    {
                        _txtIp.Text = found;
                    }
                    SetStatus("Found device: " + found, Color.FromArgb(34, 197, 94));
                    AppendLog("mDNS found: " + found);
                }
                else
                {
                    SetStatus("No device found via mDNS.", Color.FromArgb(245, 158, 11));
                    AppendLog("mDNS returned no devices.");
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task PairDeviceAsync()
        {
            string ip = _txtIp.Text.Trim();
            string pairPort = _txtPairPort.Text.Trim();
            string pairCode = _txtPairCode.Text.Trim();
            if (string.IsNullOrEmpty(ip) || string.IsNullOrEmpty(pairPort) || string.IsNullOrEmpty(pairCode))
            {
                SetStatus("IP, Pairing Port, and Code are required.", Color.FromArgb(239, 68, 68));
                return;
            }

            SetBusy(true);
            SetStatus("Pairing " + ip + ":" + pairPort + "...", Color.FromArgb(59, 130, 246));
            try
            {
                var result = await Task.Run(() =>
                {
                    int code;
                    string outText = AdbHelper.RunProcess(_adbPath, "pair " + ip + ":" + pairPort + " " + pairCode, 6000, out code);
                    return Tuple.Create(code, outText);
                });

                AppendLog("adb pair: " + result.Item2);
                if (result.Item1 == 0 && result.Item2.IndexOf("Successfully paired", StringComparison.OrdinalIgnoreCase) >= 0)
                    SetStatus("Paired successfully!", Color.FromArgb(34, 197, 94));
                else
                    SetStatus("Pairing failed.", Color.FromArgb(239, 68, 68));
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task SaveAndConnectAsync()
        {
            if (string.IsNullOrWhiteSpace(_txtIp.Text) || string.IsNullOrWhiteSpace(_txtPort.Text))
            {
                SetStatus("Please enter a valid IP and Port.", Color.FromArgb(239, 68, 68));
                return;
            }

            SaveFieldsToConfig();
            string endpoint = _config.Endpoint;

            SetBusy(true);
            SetStatus("Connecting to " + endpoint + "...", Color.FromArgb(59, 130, 246));

            try
            {
                var res = await Task.Run(() =>
                {
                    int code;
                    AdbHelper.RunProcess(_adbPath, "start-server", 3000, out code);
                    string outText = AdbHelper.RunProcess(_adbPath, "connect " + endpoint, 5000, out code);
                    bool online = AdbHelper.IsDeviceOnline(_adbPath, endpoint);
                    return Tuple.Create(online, outText);
                });

                AppendLog("adb connect " + endpoint + " -> " + res.Item2);
                if (res.Item1)
                {
                    SetStatus("Connected! Launching scrcpy...", Color.FromArgb(34, 197, 94));
                    AdbHelper.EnsureDeviceNameConfirmed(_baseDir, _adbPath, endpoint, _config, _configPath, this);
                    AdbHelper.LaunchScrcpy(_baseDir, "-s \"" + endpoint + "\"", _config);
                    await Task.Delay(500);
                    this.Close();
                }
                else
                {
                    SetStatus("Failed to connect: " + endpoint, Color.FromArgb(239, 68, 68));
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task Pin5555Async()
        {
            string ip = _txtIp.Text.Trim();
            string port = _txtPort.Text.Trim();
            SetBusy(true);
            SetStatus("Pinning port 5555...", Color.FromArgb(59, 130, 246));

            try
            {
                var res = await Task.Run(() =>
                {
                    int code;
                    AdbHelper.RunProcess(_adbPath, "start-server", 3000, out code);

                    string target = AdbHelper.FindUsbDevice(_adbPath);
                    if (string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(ip) && !string.IsNullOrEmpty(port))
                    {
                        string ep = ip + ":" + port;
                        AdbHelper.RunProcess(_adbPath, "connect " + ep, 4000, out code);
                        if (AdbHelper.IsDeviceOnline(_adbPath, ep))
                            target = ep;
                    }

                    if (string.IsNullOrEmpty(target))
                        return Tuple.Create(false, "Connect via USB or a valid IP:Port first.");

                    string tcpipOut = AdbHelper.RunProcess(_adbPath, "-s \"" + target + "\" tcpip 5555", 5000, out code);
                    if (code != 0)
                        return Tuple.Create(false, "tcpip 5555 error: " + tcpipOut);

                    System.Threading.Thread.Sleep(1500);
                    if (!string.IsNullOrEmpty(ip))
                        AdbHelper.RunProcess(_adbPath, "connect " + ip + ":5555", 4000, out code);

                    return Tuple.Create(true, tcpipOut);
                });

                AppendLog("Pin 5555 -> " + res.Item2);
                if (res.Item1)
                {
                    _txtPort.Text = "5555";
                    SaveFieldsToConfig();
                    SetStatus("Port pinned to 5555!", Color.FromArgb(34, 197, 94));
                }
                else
                {
                    SetStatus(res.Item2, Color.FromArgb(239, 68, 68));
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task DisableWirelessAsync()
        {
            SetBusy(true);
            SetStatus("Disabling wireless ADB...", Color.FromArgb(59, 130, 246));

            try
            {
                string ep = _txtIp.Text.Trim() + ":" + _txtPort.Text.Trim();
                string msg = await Task.Run(() =>
                {
                    foreach (var p in Process.GetProcessesByName("scrcpy"))
                    {
                        try { p.Kill(); } catch { }
                    }

                    int code;
                    AdbHelper.RunProcess(_adbPath, "start-server", 3000, out code);

                    string target = null;
                    if (!string.IsNullOrWhiteSpace(_txtIp.Text) && AdbHelper.IsDeviceOnline(_adbPath, ep))
                        target = ep;
                    if (string.IsNullOrEmpty(target))
                        target = AdbHelper.FindUsbDevice(_adbPath);

                    string usbOut = "";
                    if (!string.IsNullOrEmpty(target))
                        usbOut = AdbHelper.RunProcess(_adbPath, "-s \"" + target + "\" usb", 4000, out code);

                    string discOut = AdbHelper.RunProcess(_adbPath, "disconnect", 3000, out code);
                    return string.IsNullOrEmpty(target)
                        ? "No active device; ran adb disconnect. (" + discOut + ")"
                        : "Switched to USB mode (" + target + "): " + usbOut;
                });

                _visualMode = 0;
                SetWirelessToggleState(false);
                _lblSub.Text = "Wireless connection unavailable";
                _lblHeroTitle.Text = "Wireless Disabled";
                _lblHeroDesc.Text = "Click Connect Wireless, Open USB, or check auto-connect below.";
                _chkAutoUsb.Checked = false;
                SetStatus("Wireless disabled (USB mode).", Color.FromArgb(245, 158, 11));
                AppendLog(msg);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task ConnectWirelessAsync()
        {
            SaveFieldsToConfig();
            SetBusy(true);
            SetStatus("Connecting wirelessly...", Color.FromArgb(59, 130, 246));

            try
            {
                var res = await Task.Run(() =>
                {
                    int code;
                    AdbHelper.RunProcess(_adbPath, "start-server", 3000, out code);

                    string ep = _config.Endpoint;
                    if (!string.IsNullOrWhiteSpace(_config.Ip))
                    {
                        AdbHelper.RunProcess(_adbPath, "connect " + ep, 4000, out code);
                        if (AdbHelper.IsDeviceOnline(_adbPath, ep))
                            return Tuple.Create(true, ep);
                    }

                    string mdns = AdbHelper.DiscoverMdnsEndpoint(_adbPath);
                    if (!string.IsNullOrEmpty(mdns))
                    {
                        AdbHelper.RunProcess(_adbPath, "connect " + mdns, 4000, out code);
                        if (AdbHelper.IsDeviceOnline(_adbPath, mdns))
                            return Tuple.Create(true, mdns);
                    }

                    string usb = AdbHelper.FindUsbDevice(_adbPath);
                    if (!string.IsNullOrEmpty(usb))
                    {
                        string wirelessEp = AdbHelper.EnableWirelessFromUsb(_adbPath, usb, _config, _configPath);
                        if (!string.IsNullOrEmpty(wirelessEp))
                            return Tuple.Create(true, wirelessEp);
                    }

                    return Tuple.Create(false, "");
                });

                if (res.Item1)
                {
                    _txtIp.Text = _config.Ip;
                    _txtPort.Text = _config.Port;
                    _visualMode = 1;
                    SetWirelessToggleState(true);
                    _lblSub.Text = "Connected wirelessly (" + res.Item2 + ")";
                    _lblHeroTitle.Text = "Phone is Connected (Wireless)";
                    _lblHeroDesc.Text = "Wireless ADB is active at " + res.Item2 + ".\r\nYou can unplug the cable.";
                    SetStatus("Connected wirelessly (" + res.Item2 + ")", Color.FromArgb(34, 197, 94));
                    AppendLog("Wireless connected: " + res.Item2);
                    AdbHelper.EnsureDeviceNameConfirmed(_baseDir, _adbPath, res.Item2, _config, _configPath, this);
                    AdbHelper.LaunchScrcpy(_baseDir, "-s \"" + res.Item2 + "\"", _config);
                }
                else
                {
                    _visualMode = 0;
                    SetWirelessToggleState(false);
                    _chkAutoUsb.Checked = true;
                    _usbPollTimer.Start();
                    SetStatus("No wireless or USB device found. Plug in USB cable.", Color.FromArgb(245, 158, 11));
                    AppendLog("Could not connect wirelessly; waiting for USB.");
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task LaunchUsbAsync()
        {
            SaveFieldsToConfig();
            SetBusy(true);
            SetStatus("Checking USB device...", Color.FromArgb(59, 130, 246));

            try
            {
                string usb = await Task.Run(() =>
                {
                    int code;
                    AdbHelper.RunProcess(_adbPath, "start-server", 3000, out code);
                    return AdbHelper.FindUsbDevice(_adbPath);
                });

                if (!string.IsNullOrEmpty(usb))
                {
                    SetStatus("USB device found. Launching...", Color.FromArgb(34, 197, 94));
                    AdbHelper.EnsureDeviceNameConfirmed(_baseDir, _adbPath, usb, _config, _configPath, this);
                    AdbHelper.LaunchScrcpy(_baseDir, "-s \"" + usb + "\"", _config);
                    await Task.Delay(500);
                    this.Close();
                }
                else
                {
                    SetStatus("No USB device found.", Color.FromArgb(239, 68, 68));
                }
            }
            finally
            {
                SetBusy(false);
            }
        }
    }
}
