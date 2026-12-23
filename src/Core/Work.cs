using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Nenhum erro fecha o programa calado: vai para %APPDATA%\WinFolderCleaner\erro.log e aparece na tela.
    public static class Crash
    {
        static int showing;

        public static void Install()
        {
            try { Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); } catch { }
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Report(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Report(e.ExceptionObject as Exception); };
        }

        public static string LogPath()
        {
            try { return AppPaths.File("erro.log"); } catch { return Path.Combine(Path.GetTempPath(), "WinFolderCleaner-erro.log"); }
        }

        public static string AppLogPath()
        {
            try { return AppPaths.File("app.log"); } catch { return Path.Combine(Path.GetTempPath(), "WinFolderCleaner-app.log"); }
        }

        static void RotateIfLarge(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 1048576)
                {
                    string bak = path + ".old";
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Move(path, bak);
                }
            }
            catch { }
        }

        static readonly object logLock = new object();

        public static void Info(string module, string operation, string message)
        {
            lock (logLock)
            {
                try
                {
                    string path = AppLogPath();
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    RotateIfLarge(path);
                    File.AppendAllText(path, string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [INFO] [{1}] {2} — {3}\r\n", DateTime.Now, module, operation, message));
                }
                catch { }
            }
        }

        // só grava no log (usado quando a própria tela já mostra o erro ou em módulos em segundo plano)
        public static void Log(Exception ex) { Log("Geral", "Operação", ex); }

        public static void Log(string module, string operation, Exception ex)
        {
            lock (logLock)
            {
                try
                {
                    string path = LogPath();
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    RotateIfLarge(path);
                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [ERROR] [{1}] {2}\r\n{3}\r\n\r\n",
                        DateTime.Now, module, operation, ex == null ? "erro desconhecido" : ex.ToString());
                    File.AppendAllText(path, line);
                }
                catch { }
            }
        }

        public static int ClearLogs()
        {
            int removed = 0;
            lock (logLock)
            {
                string[] files = { LogPath(), LogPath() + ".old", AppLogPath(), AppLogPath() + ".old" };
                foreach (string f in files)
                {
                    try { if (!string.IsNullOrEmpty(f) && File.Exists(f)) { File.Delete(f); removed++; } }
                    catch { }
                }
            }
            return removed;
        }

        public static void Report(Exception ex)
        {
            string path = LogPath();
            Log(ex);
            if (Interlocked.Exchange(ref showing, 1) == 1) return; // uma janela de erro por vez
            try
            {
                AppDialog.Info(null, "Ocorreu um erro, mas o programa continua aberto.\n\n" + (ex == null ? "Erro desconhecido." : ex.Message) +
                    "\n\nOs detalhes foram salvos em:\n" + path, "Erro inesperado", Ico.Close, Theme.Red);
            }
            catch { }
            finally { Interlocked.Exchange(ref showing, 0); }
        }
    }

    public static class Work
    {
        // Roda em segundo plano. Qualquer erro vai para o log em vez de derrubar o programa.
        public static void Run(Action a)
        {
            ThreadPool.QueueUserWorkItem(delegate(object o) { try { a(); } catch (Exception ex) { Crash.Report(ex); } });
        }

        // Volta para a tela principal sem estourar se a janela já fechou.
        public static void Post(Control c, Action a)
        {
            try
            {
                if (c == null || c.IsDisposed || !c.IsHandleCreated) return;
                c.BeginInvoke((MethodInvoker)delegate { try { a(); } catch (Exception ex) { Crash.Report(ex); } });
            }
            catch { }
        }
    }

    // Uma operação demorada acompanhada pela tela de progresso (ProgressPanel).
    // O trabalho roda em outra thread e só escreve aqui; a tela lê e desenha.
    public class Op
    {
        public string Title = "", Step = "", Current = "", Big = "", BigLabel = "", Result = "", Error = "", Unit = "etapas", Detail = "";
        public long Total, Done, Freed; public int Items, Skipped;
        public bool Indeterminate, Bytes = true, AutoClose, ShowStats = true, Cancellable = true;
        public volatile bool Cancel, Finished;
        public readonly DateTime Started = DateTime.Now; public DateTime EndedAt;
        public readonly List<double> Samples = new List<double>();   // ex.: velocidade medida (Mbps) ao longo do tempo
        public string SamplesLabel = "";

        public double Fraction
        {
            get { long t = Total; if (t <= 0) return 0; long d = Interlocked.Read(ref Done); return Math.Max(0, Math.Min(1.0, (double)d / t)); }
        }
        public void AddSample(double v) { lock (Samples) { Samples.Add(v); if (Samples.Count > 240) Samples.RemoveAt(0); } }
        public double[] SampleCopy() { lock (Samples) return Samples.ToArray(); }
        public bool Failed { get { return Error != ""; } }
    }
}
