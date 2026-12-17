using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    // Situação que o processo da HUD publica para a janela principal (que só mostra; não mede nada por conta própria).
    public class HudStatus
    {
        public int Pid;
        public long Ts;                 // unix seconds da última atualização
        public bool FpsActive, FpsValid;
        public string FpsError = "", Target = "";
        public double Fps, Low1Pct, AvgMs, MaxMs;
        public double[] Graph = new double[0];
    }

    // HUD independente: roda como um processo próprio ("WinFolderCleaner.exe --hud"), com ícone na bandeja,
    // atalho global e sem depender da janela principal estar aberta. A janela principal só liga/desliga e edita
    // o overlay.json; o processo da HUD observa o arquivo e se atualiza sozinho.
    public static class HudHost
    {
        public const string MutexName = "Local\\WinFolderCleaner_HUD";
        public const string ExitEventName = "Local\\WinFolderCleaner_HUD_Exit";
        const string TaskName = "WinFolderCleaner HUD";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "WinFolderCleanerHUD";

        static string StatusPath() { return AppPaths.File("hud-status.json"); }

        // O processo elevado cria os objetos nomeados; sem esta ACL o processo comum não conseguiria abri-los (acesso negado).
        static SecurityIdentifier Everyone() { return new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null); }

        // ---------------------------------------------------------------- lado da janela principal
        public static bool IsRunning()
        {
            try { using (Mutex m = Mutex.OpenExisting(MutexName, MutexRights.Synchronize)) return true; }
            catch (WaitHandleCannotBeOpenedException) { return false; }
            catch (UnauthorizedAccessException) { return true; }
            catch { return false; }
        }

        public static string Launch(bool elevated)
        {
            if (IsRunning()) return null;
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(Application.ExecutablePath, "--hud");
                si.UseShellExecute = true;
                si.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath);
                if (elevated && !HwMonitor.IsElevated()) si.Verb = "runas";
                Process.Start(si);
                return null;
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return "A elevação foi cancelada. Sem administrador a HUD funciona, mas o FPS real fica indisponível.";
                return "Não foi possível iniciar a HUD: " + ex.Message;
            }
            catch (Exception ex) { return "Não foi possível iniciar a HUD: " + ex.Message; }
        }

        public static string Stop()
        {
            try
            {
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ExitEventName, EventWaitHandleRights.Modify)) ev.Set();
                return null;
            }
            catch (WaitHandleCannotBeOpenedException) { return null; }   // já não está rodando
            catch (Exception ex) { return "Não foi possível pedir para a HUD fechar: " + ex.Message + ". Use o ícone da HUD na bandeja > Sair."; }
        }

        public static HudStatus ReadStatus()
        {
            try
            {
                string f = StatusPath();
                if (!File.Exists(f)) return null;
                HudStatus s = new JavaScriptSerializer().Deserialize<HudStatus>(File.ReadAllText(f, Encoding.UTF8));
                if (s == null) return null;
                long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                return now - s.Ts <= 6 ? s : null;     // dados velhos = a HUD não está mais atualizando
            }
            catch { return null; }
        }

        // ---------------------------------------------------------------- início automático
        public static bool IsAutostart()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) if (k != null && k.GetValue(RunValue) != null) return true; } catch { }
            return RunSchtasks("/Query /TN \"" + TaskName + "\"", false) == 0;
        }

        // elevated=true usa uma Tarefa Agendada com privilégio máximo (a HUD sobe como admin no logon sem pedir UAC toda vez);
        // criar/remover essa tarefa pede UAC uma vez.
        public static string SetAutostart(bool on, bool elevated)
        {
            try
            {
                string exe = Application.ExecutablePath;
                if (!on)
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue(RunValue, false);
                    if (RunSchtasks("/Query /TN \"" + TaskName + "\"", false) == 0)
                        if (RunSchtasks("/Delete /TN \"" + TaskName + "\" /F", true) != 0) return "Não foi possível remover a tarefa agendada da HUD (UAC cancelado?).";
                    return null;
                }
                if (elevated)
                {
                    int rc = RunSchtasks("/Create /TN \"" + TaskName + "\" /TR \"\\\"" + exe + "\\\" --hud\" /SC ONLOGON /RL HIGHEST /F", true);
                    if (rc != 0) return "Não foi possível criar a tarefa agendada (UAC cancelado ou sem permissão).";
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue(RunValue, false);
                    return null;
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) k.SetValue(RunValue, "\"" + exe + "\" --hud");
                return null;
            }
            catch (Exception ex) { return "Falha ao configurar o início automático: " + ex.Message; }
        }

        static int RunSchtasks(string args, bool elevate)
        {
            try
            {
                ProcessStartInfo si = new ProcessStartInfo("schtasks.exe", args);
                si.CreateNoWindow = true;
                if (elevate && !HwMonitor.IsElevated()) { si.UseShellExecute = true; si.Verb = "runas"; si.WindowStyle = ProcessWindowStyle.Hidden; }
                else { si.UseShellExecute = false; si.RedirectStandardOutput = true; si.RedirectStandardError = true; }
                using (Process p = Process.Start(si)) { if (!p.WaitForExit(20000)) { try { p.Kill(); } catch { } return -1; } return p.ExitCode; }
            }
            catch { return -1; }
        }

        // ---------------------------------------------------------------- lado do processo da HUD
        public static int Run()
        {
            bool created;
            MutexSecurity ms = new MutexSecurity();
            ms.AddAccessRule(new MutexAccessRule(Everyone(), MutexRights.Synchronize | MutexRights.Modify, AccessControlType.Allow));
            using (Mutex mutex = new Mutex(true, MutexName, out created, ms))
            {
                if (!created) return 0;     // já existe uma HUD rodando
                EventWaitHandleSecurity es = new EventWaitHandleSecurity();
                es.AddAccessRule(new EventWaitHandleAccessRule(Everyone(), EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
                bool evCreated;
                using (EventWaitHandle exitEv = new EventWaitHandle(false, EventResetMode.ManualReset, ExitEventName, out evCreated, es))
                {
                    HudContext ctx = new HudContext(exitEv);
                    Application.Run(ctx);
                    try { File.Delete(StatusPath()); } catch { }
                }
            }
            return 0;
        }

        public static void WriteStatus(HudStatus s)
        {
            try
            {
                s.Pid = Process.GetCurrentProcess().Id;
                s.Ts = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                string f = StatusPath();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                OverlayConfig.WriteAtomic(f, new JavaScriptSerializer().Serialize(s));
            }
            catch { }
        }
    }

    // Janela invisível que recebe o WM_HOTKEY do atalho global.
    class HotkeyWindow : NativeWindow, IDisposable
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        const int WM_HOTKEY = 0x0312, ID = 0x5746;
        public event Action Pressed;
        bool registered;

        public HotkeyWindow() { CreateHandle(new CreateParams()); }

        public bool Register(string spec)
        {
            Unregister();
            uint mods, vk;
            if (!HotkeySpec.TryParse(spec, out mods, out vk)) return false;
            registered = RegisterHotKey(Handle, ID, mods | 0x4000 /* MOD_NOREPEAT */, vk);
            return registered;
        }

        public void Unregister() { if (registered) { UnregisterHotKey(Handle, ID); registered = false; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == ID && Pressed != null) Pressed();
            base.WndProc(ref m);
        }

        public void Dispose() { Unregister(); if (Handle != IntPtr.Zero) DestroyHandle(); }
    }

    class HudContext : ApplicationContext
    {
        readonly OverlayForm form;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly HotkeyWindow hotkey = new HotkeyWindow();
        readonly FileSystemWatcher watcher;
        readonly System.Windows.Forms.Timer debounce = new System.Windows.Forms.Timer();
        readonly SynchronizationContext ui;
        readonly ToolStripMenuItem miShow, miDrag;
        OverlayConfig cfg;
        DateTime lastStatus = DateTime.MinValue;
        bool shown = true;

        public HudContext(EventWaitHandle exitEvent)
        {
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            cfg = OverlayConfig.Load();
            form = new OverlayForm(cfg);
            form.StatusChanged += OnStatus;

            ContextMenuStrip menu = Theme.Menu();
            miShow = new ToolStripMenuItem("Ocultar HUD", null, delegate { ToggleShown(); });
            miDrag = new ToolStripMenuItem("Destravar para arrastar", null, delegate { ToggleDrag(); });
            menu.Items.Add(miShow);
            menu.Items.Add(miDrag);
            menu.Items.Add(new ToolStripMenuItem("Configurar HUD...", null, delegate { OpenSettings(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Sair da HUD", null, delegate { ExitHud(); }));
            tray.ContextMenuStrip = menu;
            try { tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { tray.Icon = SystemIcons.Application; }
            tray.Text = "WinFolderCleaner HUD";
            tray.Visible = true;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ToggleShown(); };
            tray.MouseDoubleClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OpenSettings(); };

            form.Show();
            form.ApplyConfig(cfg);
            RegisterHotkey();

            // reaplica a configuração quando a janela principal grava o overlay.json
            debounce.Interval = 250;
            debounce.Tick += delegate { debounce.Stop(); ReloadConfig(); };
            string f = Path.Combine(AppPaths.Dir(), "overlay.json");
            watcher = new FileSystemWatcher(Path.GetDirectoryName(f), "overlay.json");
            watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime;
            FileSystemEventHandler kick = delegate { ui.Post(delegate { debounce.Stop(); debounce.Start(); }, null); };
            watcher.Changed += kick; watcher.Created += kick;
            watcher.Renamed += delegate { ui.Post(delegate { debounce.Stop(); debounce.Start(); }, null); };
            watcher.EnableRaisingEvents = true;

            hotkey.Pressed += ToggleShown;

            Thread t = new Thread(delegate ()
            {
                try { exitEvent.WaitOne(); ui.Post(delegate { ExitHud(); }, null); } catch { }
            }) { IsBackground = true, Name = "WFC-HUD-Exit" };
            t.Start();
        }

        void RegisterHotkey()
        {
            if (!cfg.HotkeyEnabled) { hotkey.Unregister(); return; }
            if (!hotkey.Register(cfg.Hotkey))
                tray.ShowBalloonTip(4000, "WinFolderCleaner HUD", "Não foi possível registrar o atalho \"" + cfg.Hotkey + "\" (já em uso ou inválido). Use o ícone da bandeja.", ToolTipIcon.Warning);
        }

        void ReloadConfig()
        {
            try
            {
                OverlayConfig n = OverlayConfig.Load();
                bool hkChanged = n.Hotkey != cfg.Hotkey || n.HotkeyEnabled != cfg.HotkeyEnabled;
                cfg = n;
                if (hkChanged) RegisterHotkey();
                if (shown) form.ApplyConfig(cfg);
                miDrag.Text = cfg.UnlockedDrag ? "Travar posição (click-through)" : "Destravar para arrastar";
            }
            catch (Exception ex) { Crash.Log("HUD", "ReloadConfig", ex); }
        }

        void ToggleShown()
        {
            shown = !shown;
            form.SetShown(shown);
            miShow.Text = shown ? "Ocultar HUD" : "Mostrar HUD";
        }

        void ToggleDrag()
        {
            cfg.UnlockedDrag = !cfg.UnlockedDrag;
            cfg.Save();
            if (shown) form.ApplyConfig(cfg);
            miDrag.Text = cfg.UnlockedDrag ? "Travar posição (click-through)" : "Destravar para arrastar";
        }

        void OpenSettings()
        {
            try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--tab 9") { UseShellExecute = true }); } catch { }
        }

        void OnStatus(HudStatus s)
        {
            if ((DateTime.Now - lastStatus).TotalMilliseconds < 900) return;
            lastStatus = DateTime.Now;
            HudHost.WriteStatus(s);
        }

        void ExitHud()
        {
            try { watcher.EnableRaisingEvents = false; watcher.Dispose(); } catch { }
            try { hotkey.Dispose(); } catch { }
            try { tray.Visible = false; tray.Dispose(); } catch { }
            try { form.Close(); form.Dispose(); } catch { }
            ExitThread();
        }
    }
}
