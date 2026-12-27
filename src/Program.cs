using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Jus")]
[assembly: AssemblyProduct("Jus")]
[assembly: AssemblyDescription("Le niveau de batterie de tous tes appareils dans la barre des tâches")]
[assembly: AssemblyCompany("Ghermin")]
[assembly: AssemblyCopyright("© 2026 Ghermin, licence MIT, github.com/Ghermin/jus")]
[assembly: AssemblyVersion("1.5.5.0")]
[assembly: AssemblyFileVersion("1.5.5.0")]

namespace Jus
{
    static class Program
    {
        const string MutexName = @"Local\Jus.Running", QuitName = @"Local\Jus.Quit";

        [STAThread]
        static int Main(string[] args)
        {
            int scan = Array.IndexOf(args, "--scan");
            if (scan >= 0) return Scan(scan + 1 < args.Length ? args[scan + 1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "jus-scan.txt"));
            int preview = Array.IndexOf(args, "--preview");
            if (preview >= 0) return Preview(preview + 1 < args.Length ? args[preview + 1] : "jus-preview.png");
            int previewMenu = Array.IndexOf(args, "--preview-menu");
            if (previewMenu >= 0) return PreviewMenu(previewMenu + 1 < args.Length ? args[previewMenu + 1] : "jus-menu.png");
            int previewWizard = Array.IndexOf(args, "--preview-8bitdo");
            if (previewWizard >= 0) return PreviewWizard(previewWizard + 1 < args.Length ? args[previewWizard + 1] : "jus-8bitdo.png");
            if (args.Contains("--quit")) { Signal(); return 0; }
            if (args.Contains("--uninstall")) { Installer.Uninstall(Signal); return 0; }
            // --updated : lancé par la mise à jour automatique, même chemin qu'une installation manuelle.
            if (args.Contains("--updated") || (!args.Contains("--portable") && !Installer.IsInstalled)) { Installer.Install(Signal); return 0; }

            using (var mutex = new Mutex(true, MutexName, out bool first))
            {
                if (!first) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName))
                    Application.Run(new TrayApp(quit));
            }
            return 0;
        }

        /// <summary>Demande à la copie en cours de se fermer et attend qu'elle soit partie.</summary>
        static void Signal()
        {
            if (EventWaitHandle.TryOpenExisting(QuitName, out EventWaitHandle quit))
                using (quit) quit.Set();
            for (int i = 0; i < 30 && Mutex.TryOpenExisting(MutexName, out Mutex m); i++)
            {
                m.Dispose();
                Thread.Sleep(100);
            }
        }

        /// <summary>Diagnostic : écrit dans un fichier ce que chaque source a trouvé.</summary>
        static int Scan(string file)
        {
            using (var log = new StreamWriter(file, false, new UTF8Encoding(false)))
            {
                var monitor = new BatteryMonitor();
                List<BatteryReading> found = monitor.Poll(log);
                log.WriteLine();
                log.WriteLine("=== Résultat ===");
                foreach (BatteryReading r in found)
                    log.WriteLine($"{r.Kind,-9} {r.Text,-5} {(r.Charging ? "charge" : "      ")} {r.Name} [{r.Source}]");
                log.WriteLine();
                log.WriteLine("=== Collections HID ===");
                foreach (HidInfo h in Hid.Enumerate().OrderBy(h => h.Vid).ThenBy(h => h.Pid))
                    log.WriteLine($"{h.Vid:X4}:{h.Pid:X4} page {h.UsagePage:X4}/{h.Usage:X4} in {h.InputLen} out {h.OutputLen} feat {h.FeatureLen} bt={h.IsBluetooth}{(h.IsVirtual ? " virtuelle" : "")} {h.Product}");
            }
            return 0;
        }

        /// <summary>Diagnostic : dessine le panneau avec des appareils d'exemple, en sombre et en clair.</summary>
        static int PreviewMenu(string file)
        {
            Application.EnableVisualStyles();
            using (Bitmap dark = RenderMenu(Palette.Dark))
            using (Bitmap light = RenderMenu(Palette.Light))
            using (var sheet = new Bitmap(dark.Width + light.Width + 60, Math.Max(dark.Height, light.Height) + 40))
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(128, 128, 128));
                g.DrawImage(dark, 20, 20);
                g.DrawImage(light, dark.Width + 40, 20);
                sheet.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
            return 0;
        }

        /// <summary>Diagnostic : la fenêtre du patch 8BitDo, avant puis pendant l'installation.</summary>
        static int PreviewWizard(string file)
        {
            Application.EnableVisualStyles();
            using (var before = new EightBitDoWizard())
            using (var during = new EightBitDoWizard())
            {
                during.Demo();
                foreach (var form in new[] { before, during })
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-10000, -10000); // hors de l'écran : les contrôles doivent exister pour être dessinés
                    form.ShowInTaskbar = false;
                    form.Show();
                }
                Application.DoEvents();
                Size size = before.Size;
                using (var sheet = new Bitmap(size.Width * 2 + 60, size.Height + 40))
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(128, 128, 128));
                    foreach (var (form, x) in new[] { (before, 20), (during, size.Width + 40) })
                        using (var bmp = new Bitmap(size.Width, size.Height))
                        {
                            form.DrawToBitmap(bmp, new Rectangle(Point.Empty, size));
                            g.DrawImage(bmp, x, 20);
                        }
                    sheet.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            return 0;
        }

        static Bitmap RenderMenu(Palette palette)
        {
            var samples = new List<BatteryReading>
            {
                new BatteryReading { Id = "a", Name = "Souris sans fil", Kind = DeviceKind.Mouse, Percent = 93 },
                new BatteryReading { Id = "b", Name = "Un casque avec un nom vraiment très long pour tester", Kind = DeviceKind.Headset, Percent = 30, Charging = true },
                new BatteryReading { Id = "c", Name = "Écouteurs", Kind = DeviceKind.Earbuds, Percent = 12 },
                new BatteryReading { Id = "d", Name = "Manette", Kind = DeviceKind.Gamepad, Percent = 65, Approximate = true },
                new BatteryReading { Id = "f", Name = "8BitDo Ultimate 2C", Kind = DeviceKind.Gamepad, NoLevel = true, PluggedIn = true },
                new BatteryReading { Id = "g", Name = "8BitDo Ultimate 2C ", Kind = DeviceKind.Gamepad, NoLevel = true },
                new BatteryReading { Id = "e", Name = "Clavier masqué", Kind = DeviceKind.Keyboard, Percent = 64 },
            };
            var theme = new MenuTheme(palette);
            var menu = new PanelMenu();
            theme.Attach(menu);
            TrayApp.Fill(menu, theme, samples, new[] { "e" }, true, true, new PanelActions());
            _ = menu.Handle;
            menu.PerformLayout();
            Size size = menu.GetPreferredSize(Size.Empty);
            menu.Size = size;
            menu.PerformLayout();
            var bmp = new Bitmap(size.Width, size.Height);
            menu.DrawToBitmap(bmp, new Rectangle(Point.Empty, size));
            return bmp;
        }

        /// <summary>Diagnostic : dessine la barre avec des appareils d'exemple, en sombre et en clair.</summary>
        static int Preview(string file)
        {
            var samples = new List<BatteryReading>
            {
                new BatteryReading { Kind = DeviceKind.Mouse, Percent = 93 },
                new BatteryReading { Kind = DeviceKind.Keyboard, Percent = 64 },
                new BatteryReading { Kind = DeviceKind.Headset, Percent = 30, Charging = true },
                new BatteryReading { Kind = DeviceKind.Earbuds, Percent = 12 },
                new BatteryReading { Kind = DeviceKind.Gamepad, Percent = 65, Approximate = true },
                new BatteryReading { Kind = DeviceKind.Gamepad, NoLevel = true, PluggedIn = true },
                new BatteryReading { Kind = DeviceKind.Gamepad, NoLevel = true },
            };
            const int height = 60;
            const float scale = 1.25f;
            using (Bitmap dark = TaskbarWidget.Paint(samples, height, scale, false))
            using (Bitmap light = TaskbarWidget.Paint(samples, height, scale, true))
            using (var sheet = new Bitmap(dark.Width + 40, height * 2))
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(28, 28, 28));
                g.FillRectangle(new SolidBrush(Color.FromArgb(243, 243, 243)), 0, height, sheet.Width, height);
                g.DrawImage(dark, 20, 0);
                g.DrawImage(light, 20, height);
                sheet.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
            return 0;
        }
    }

    /// <summary>Installation pour l'utilisateur courant : aucune fenêtre administrateur.</summary>
    static class Installer
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Jus";
        const string TaskName = "Jus";
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Jus");
        static readonly string Exe = Path.Combine(Dir, "Jus.exe");
        static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Jus.lnk");
        static bool? autoStart;

        public static bool IsInstalled => string.Equals(Path.GetFullPath(Application.ExecutablePath), Exe, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Lancement à l'ouverture de session par une tâche planifiée de l'utilisateur (sans droits administrateur) : certains
        /// Windows ne lancent jamais la clé Run. La clé ne sert que si la tâche ne peut pas être créée, jamais les deux.
        /// </summary>
        public static bool AutoStart
        {
            get
            {
                if (autoStart == null) autoStart = RunKeyPresent() || TaskExists();
                return autoStart.Value;
            }
            set
            {
                SetAutoStart(value, Application.ExecutablePath);
                autoStart = value;
            }
        }

        static bool RunKeyPresent()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("Jus") != null;
        }

        static void SetAutoStart(bool on, string exe)
        {
            bool task = on && CreateTask(exe);
            if (!on) DeleteTask();
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on && !task) k.SetValue("Jus", "\"" + exe + "\"");
                else k.DeleteValue("Jus", false);
            }
        }

        /// <summary>Copies installées avant la 1.5.5 : clé Run remplacée par la tâche planifiée.</summary>
        public static void RepairAutoStart()
        {
            if (IsInstalled && RunKeyPresent()) SetAutoStart(true, Exe);
        }

        static bool CreateTask(string exe)
        {
            string user = System.Security.SecurityElement.Escape(System.Security.Principal.WindowsIdentity.GetCurrent().Name);
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n"
                + "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n"
                + "  <RegistrationInfo><Description>Lance Jus à l'ouverture de session.</Description></RegistrationInfo>\n"
                + $"  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId></LogonTrigger></Triggers>\n"
                + $"  <Principals><Principal id=\"Author\"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\n"
                + "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"
                + "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority><AllowStartOnDemand>true</AllowStartOnDemand></Settings>\n"
                + $"  <Actions Context=\"Author\"><Exec><Command>{System.Security.SecurityElement.Escape(exe)}</Command></Exec></Actions>\n"
                + "</Task>\n";
            const int createOrUpdate = 6, interactiveToken = 3;
            try
            {
                Call(TaskFolder(), "RegisterTask", TaskName, xml, createOrUpdate, null, null, interactiveToken, null);
                return true;
            }
            catch (Exception) { return false; } // planificateur désactivé ou refusé : la clé Run prend le relais
        }

        static bool TaskExists()
        {
            try { return Call(TaskFolder(), "GetTask", TaskName) != null; }
            catch (Exception) { return false; }
        }

        static void DeleteTask()
        {
            try { Call(TaskFolder(), "DeleteTask", TaskName, 0); }
            catch (Exception) { /* pas de tâche */ }
        }

        /// <summary>Dossier racine du planificateur de tâches, par son interface COM : ni schtasks.exe caché, ni fichier temporaire.</summary>
        static object TaskFolder()
        {
            object service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            Call(service, "Connect");
            return Call(service, "GetFolder", "\\");
        }

        static object Call(object target, string method, params object[] args)
            => target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, target, args);

        /// <summary>Installe (ou met à jour) cette copie, sans fenêtre. Garde le choix de lancement automatique.</summary>
        public static void Install(Action stopRunning)
        {
            bool keepAutoStart = !File.Exists(Exe) || RunKeyPresent() || TaskExists();
            stopRunning();
            Directory.CreateDirectory(Dir);
            for (int attempt = 0; ; attempt++)
            {
                try { File.Copy(Application.ExecutablePath, Exe, true); break; }
                catch (Exception e) when ((e is IOException || e is UnauthorizedAccessException) && attempt < 20)
                {
                    if (attempt == 8) StopInstalledCopy(); // l'ancienne version ne s'est pas fermée d'elle-même
                    Thread.Sleep(300);
                }
            }
            SetAutoStart(keepAutoStart, Exe);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "Jus");
                k.SetValue("DisplayIcon", Exe);
                k.SetValue("DisplayVersion", Updater.Current.ToString());
                k.SetValue("Publisher", "Ghermin");
                k.SetValue("InstallLocation", Dir);
                k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
                k.SetValue("NoModify", 1);
                k.SetValue("NoRepair", 1);
            }
            CreateShortcut();
            Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = true });
        }

        static void StopInstalledCopy()
        {
            int self = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcessesByName("Jus"))
            {
                try
                {
                    if (p.Id != self && string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase)) p.Kill();
                }
                catch (Exception) { /* déjà fermée ou inaccessible */ }
                finally { p.Dispose(); }
            }
        }

        static void CreateShortcut()
        {
            try
            {
                Type shell = Type.GetTypeFromProgID("WScript.Shell");
                object instance = Activator.CreateInstance(shell);
                object link = shell.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, instance, new object[] { Shortcut });
                link.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Exe });
                link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            catch (Exception) { /* le raccourci est un confort, pas une condition */ }
        }

        public static void Uninstall(Action stopRunning)
        {
            stopRunning();
            SetAutoStart(false, Exe);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            try { File.Delete(Shortcut); } catch (IOException) { }
            // Un exe en cours ne peut pas s'effacer, mais il peut être déplacé : il part dans le dossier temporaire, que
            // Windows nettoie, et le dossier d'installation est supprimé ici même, sans passer par un cmd caché.
            try
            {
                Directory.SetCurrentDirectory(Path.GetTempPath());
                if (IsInstalled) File.Move(Exe, Path.Combine(Path.GetTempPath(), "Jus-" + Guid.NewGuid().ToString("N") + ".exe"));
                Directory.Delete(Dir, true);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { /* un fichier resté là ne gêne pas */ }
        }
    }
}
