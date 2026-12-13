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

        // só grava no log (usado quando a própria tela já mostra o erro)
        public static void Log(Exception ex)
        {
            try
            {
                string path = LogPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.AppendAllText(path, DateTime.Now + "\r\n" + (ex == null ? "erro desconhecido" : ex.ToString()) + "\r\n\r\n");
            }
            catch { }
        }

        public static void Report(Exception ex)
        {
            string path = LogPath();
            Log(ex);
            if (Interlocked.Exchange(ref showing, 1) == 1) return; // uma janela de erro por vez
            try
            {
                MessageBox.Show("Ocorreu um erro, mas o programa continua aberto.\n\n" + (ex == null ? "Erro desconhecido." : ex.Message) +
                    "\n\nOs detalhes foram salvos em:\n" + path, "WinFolderCleaner", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
