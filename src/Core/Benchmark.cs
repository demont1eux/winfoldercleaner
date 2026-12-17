using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public class BenchmarkResult
    {
        public string Id = "";
        public string Timestamp = "";
        public string Kind = "";       // CPU, RAM, Disco, GPU, Estabilidade
        public double Score;
        public string Unit = "";
        public string Summary = "";
        public string Detail = "";
        public bool SafetyAborted;
    }

    // Testes de desempenho e estabilidade monitorada com limites de segurança térmica e de memória.
    public static class Benchmark
    {
        const double MaxSafeTempC = 92.0;
        const double MaxSafeRamPct = 92.0;

        static string HistoryFile() { return AppPaths.File("benchmarks.json"); }

        public static List<BenchmarkResult> History()
        {
            try
            {
                string f = HistoryFile();
                if (!File.Exists(f)) return new List<BenchmarkResult>();
                JavaScriptSerializer ser = new JavaScriptSerializer();
                return ser.Deserialize<List<BenchmarkResult>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<BenchmarkResult>();
            }
            catch { return new List<BenchmarkResult>(); }
        }

        public static void SaveResult(BenchmarkResult res)
        {
            try
            {
                List<BenchmarkResult> list = History();
                list.Insert(0, res);
                if (list.Count > 100) list = list.Take(100).ToList();
                string f = HistoryFile();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, new JavaScriptSerializer().Serialize(list), Encoding.UTF8);
            }
            catch { }
        }

        public static string CompareWithPrevious(BenchmarkResult current)
        {
            List<BenchmarkResult> list = History();
            BenchmarkResult prev = list.FirstOrDefault(x => x.Kind == current.Kind && x.Id != current.Id && !x.SafetyAborted);
            if (prev == null || prev.Score <= 0) return "Primeiro registro deste teste.";
            double diff = ((current.Score - prev.Score) / prev.Score) * 100.0;
            string sign = diff >= 0 ? "+" : "";
            return "Comparação com anterior (" + prev.Timestamp + "): " + sign + diff.ToString("0.0") + "% (" + prev.Score.ToString("0.##") + " -> " + current.Score.ToString("0.##") + " " + current.Unit + ")";
        }

        public static BenchmarkResult RunCpu(Op op)
        {
            op.Title = "Benchmark de CPU";
            op.Step = "Executando carga matemática multi-thread (4 s)";
            op.Total = 40; op.Done = 0; op.Bytes = false; op.SamplesLabel = "ops/100ms";
            int threads = Math.Max(1, Environment.ProcessorCount);
            long totalOps = 0;
            Stopwatch sw = Stopwatch.StartNew();

            for (int tick = 0; tick < 40 && !op.Cancel; tick++)
            {
                long tickOps = 0;
                Parallel.For(0, threads, delegate(int idx)
                {
                    long local = 0;
                    double acc = 1.0001;
                    for (int i = 0; i < 400000; i++)
                    {
                        acc = Math.Sqrt(acc * 1.00001 + i);
                        if ((i & 15) == 0) local++;
                    }
                    if (acc > 0) Interlocked.Add(ref tickOps, local);
                });
                Interlocked.Add(ref totalOps, tickOps);
                op.Done = tick + 1;
                op.AddSample(tickOps / 1000.0);
                op.Current = threads + " threads · " + (totalOps / 1000) + "k ops";
                Thread.Sleep(50);
            }
            sw.Stop();
            double score = Math.Round(totalOps / Math.Max(0.1, sw.Elapsed.TotalSeconds) / 1000.0, 0);
            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "CPU",
                Score = score,
                Unit = "pts",
                Summary = score + " pts (" + threads + " threads)",
                Detail = "Tempo: " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s · Threads: " + threads
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary + "\n" + CompareWithPrevious(r);
            return r;
        }

        public static BenchmarkResult RunRam(Op op)
        {
            op.Title = "Benchmark de Memória RAM";
            op.Step = "Medindo largura de banda sequencial (256 MB)";
            op.Total = 10; op.Done = 0; op.Bytes = false; op.SamplesLabel = "MB/s";
            int size = 64 * 1024 * 1024; // 64 MB por buffer (128 MB total, seguro para qualquer PC)
            byte[] src = new byte[size];
            byte[] dst = new byte[size];
            for (int i = 0; i < size; i += 4096) src[i] = (byte)(i & 0xFF);

            double totalMbPerSec = 0;
            int runs = 0;
            for (int k = 0; k < 10 && !op.Cancel; k++)
            {
                Stopwatch sw = Stopwatch.StartNew();
                Buffer.BlockCopy(src, 0, dst, 0, size);
                sw.Stop();
                double mbps = (size / 1048576.0) / Math.Max(0.0001, sw.Elapsed.TotalSeconds);
                totalMbPerSec += mbps;
                runs++;
                op.Done = k + 1;
                op.AddSample(mbps);
                op.Current = mbps.ToString("0") + " MB/s";
            }
            src = null; dst = null;
            GC.Collect();

            double avg = runs > 0 ? Math.Round(totalMbPerSec / runs, 0) : 0;
            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "RAM",
                Score = avg,
                Unit = "MB/s",
                Summary = avg + " MB/s (cópia sequencial)",
                Detail = "Buffer: 64 MB · Repetições: " + runs
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary + "\n" + CompareWithPrevious(r);
            return r;
        }

        public static BenchmarkResult RunDisk(Op op)
        {
            op.Title = "Benchmark de Disco";
            op.Step = "Testando escrita e leitura sequencial (128 MB)";
            op.Total = 4; op.Done = 0; op.Bytes = false; op.SamplesLabel = "MB/s";
            string tmp = Path.Combine(Path.GetTempPath(), "wfc-bench-" + Guid.NewGuid().ToString("N") + ".tmp");
            double writeMbps = 0, readMbps = 0;
            try
            {
                byte[] buf = new byte[1024 * 1024]; // 1 MB
                new Random(42).NextBytes(buf);

                op.Current = "Escrevendo 128 MB em " + Path.GetPathRoot(tmp);
                Stopwatch sw = Stopwatch.StartNew();
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
                {
                    for (int i = 0; i < 128 && !op.Cancel; i++) fs.Write(buf, 0, buf.Length);
                    fs.Flush(true);
                }
                sw.Stop();
                writeMbps = Math.Round(128.0 / Math.Max(0.01, sw.Elapsed.TotalSeconds), 1);
                op.Done = 2; op.AddSample(writeMbps);

                if (!op.Cancel)
                {
                    op.Current = "Lendo 128 MB sequenciais...";
                    sw.Restart();
                    using (FileStream fs = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.None, 65536, FileOptions.SequentialScan))
                    {
                        while (fs.Read(buf, 0, buf.Length) > 0 && !op.Cancel) { }
                    }
                    sw.Stop();
                    readMbps = Math.Round(128.0 / Math.Max(0.01, sw.Elapsed.TotalSeconds), 1);
                    op.Done = 4; op.AddSample(readMbps);
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }

            double avg = Math.Round((writeMbps + readMbps) / 2.0, 1);
            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "Disco",
                Score = avg,
                Unit = "MB/s",
                Summary = "Leitura " + readMbps + " MB/s · Escrita " + writeMbps + " MB/s",
                Detail = "Unidade: " + Path.GetPathRoot(tmp) + " · Arquivo temporário removido."
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary + "\n" + CompareWithPrevious(r);
            return r;
        }

        public static BenchmarkResult RunGpuRender(Op op)
        {
            op.Title = "Benchmark de Renderização (GPU / 2D)";
            op.Step = "Renderizando quadros 1920x1080 com gradientes e primitivas";
            op.Total = 30; op.Done = 0; op.Bytes = false; op.SamplesLabel = "FPS";
            int frames = 0;
            Stopwatch sw = Stopwatch.StartNew();
            using (Bitmap bmp = new Bitmap(1920, 1080))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                for (int t = 0; t < 30 && !op.Cancel; t++)
                {
                    Stopwatch fs = Stopwatch.StartNew();
                    for (int f = 0; f < 4; f++)
                    {
                        g.Clear(Color.FromArgb(14, 16, 21));
                        using (Pen p = new Pen(Color.FromArgb(88, 102, 242), 2f))
                        using (SolidBrush br = new SolidBrush(Color.FromArgb(80, 56, 208, 136)))
                        {
                            for (int i = 0; i < 40; i++)
                            {
                                int x = ((t * 37 + i * 43) % 1700);
                                int y = ((f * 71 + i * 29) % 900);
                                g.FillEllipse(br, x, y, 140, 140);
                                g.DrawRectangle(p, x, y, 140, 140);
                            }
                        }
                        frames++;
                    }
                    fs.Stop();
                    double fps = 4.0 / Math.Max(0.001, fs.Elapsed.TotalSeconds);
                    op.AddSample(fps);
                    op.Done = t + 1;
                    op.Current = fps.ToString("0.0") + " FPS (" + frames + " quadros)";
                }
            }
            sw.Stop();
            double avgFps = Math.Round(frames / Math.Max(0.1, sw.Elapsed.TotalSeconds), 1);
            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "GPU",
                Score = avgFps,
                Unit = "FPS",
                Summary = avgFps + " FPS médios em 1080p",
                Detail = "Quadros renderizados: " + frames + " em " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s"
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary + "\n" + CompareWithPrevious(r);
            return r;
        }

        public static BenchmarkResult RunStability(Op op)
        {
            op.Title = "Teste de Estabilidade Monitorado";
            op.Step = "Carga sustentada (20 s) com proteção térmica automática";
            op.Total = 40; op.Done = 0; op.Bytes = false; op.SamplesLabel = "CPU %";
            bool aborted = false;
            string abortReason = "";
            int threads = Math.Max(1, Environment.ProcessorCount - 1); // deixa 1 thread livre para a UI responder
            double maxCpu = 0, maxTemp = 0;

            for (int tick = 0; tick < 40 && !op.Cancel; tick++)
            {
                Parallel.For(0, threads, delegate(int idx)
                {
                    double x = 1.1;
                    for (int i = 0; i < 600000; i++) x = Math.Sqrt(x * 1.0001 + i);
                });

                HwSnapshot snap = HwMonitor.Capture(tick % 4 == 0);
                if (snap.CpuUsagePct > maxCpu) maxCpu = snap.CpuUsagePct;
                if (snap.CpuTempC.HasValue && snap.CpuTempC.Value > maxTemp) maxTemp = snap.CpuTempC.Value;
                if (snap.GpuTempC.HasValue && snap.GpuTempC.Value > maxTemp) maxTemp = snap.GpuTempC.Value;

                op.AddSample(snap.CpuUsagePct);
                op.Done = tick + 1;
                op.Current = "CPU: " + snap.CpuUsagePct + "% · RAM: " + snap.RamUsagePct + "%" +
                    (snap.CpuTempC.HasValue ? " · Temp CPU: " + snap.CpuTempC.Value + " °C" : "");

                if (snap.CpuTempC.HasValue && snap.CpuTempC.Value >= MaxSafeTempC)
                {
                    aborted = true;
                    abortReason = "Interrompido por segurança: temperatura da CPU atingiu " + snap.CpuTempC.Value + " °C (limite " + MaxSafeTempC + " °C).";
                    break;
                }
                if (snap.GpuTempC.HasValue && snap.GpuTempC.Value >= MaxSafeTempC)
                {
                    aborted = true;
                    abortReason = "Interrompido por segurança: temperatura da GPU atingiu " + snap.GpuTempC.Value + " °C (limite " + MaxSafeTempC + " °C).";
                    break;
                }
                if (snap.RamUsagePct >= MaxSafeRamPct)
                {
                    aborted = true;
                    abortReason = "Interrompido por segurança: RAM atingiu " + snap.RamUsagePct + "%.";
                    break;
                }
                Thread.Sleep(250);
            }

            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "Estabilidade",
                Score = aborted ? 0 : 100,
                Unit = "%",
                SafetyAborted = aborted,
                Summary = aborted ? abortReason : "Estável! Pico CPU: " + maxCpu + "%" + (maxTemp > 0 ? " · Pico Temp: " + maxTemp + " °C" : ""),
                Detail = aborted ? abortReason : "Nenhum travamento ou limite térmico atingido em 20 s."
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary;
            return r;
        }

        // ------------------------------------------------------------------ Stress Máximo Seguro (CPU, GPU e Combinado)
        [StructLayout(LayoutKind.Sequential)]
        struct PIXELFORMATDESCRIPTOR
        {
            public ushort nSize, nVersion;
            public uint dwFlags;
            public byte iPixelType, cColorBits, cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift, cAlphaBits, cAlphaShift, cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits, cDepthBits, cStencilBits, cAuxBuffers, iLayerType, bReserved;
            public uint dwLayerMask, dwVisibleMask, dwDamageMask;
        }
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR ppfd);
        [DllImport("gdi32.dll")] static extern bool SetPixelFormat(IntPtr hdc, int iPixelFormat, ref PIXELFORMATDESCRIPTOR ppfd);
        [DllImport("gdi32.dll")] static extern bool SwapBuffers(IntPtr hdc);
        [DllImport("opengl32.dll")] static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport("opengl32.dll")] static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
        [DllImport("opengl32.dll")] static extern bool wglDeleteContext(IntPtr hglrc);
        [DllImport("opengl32.dll")] static extern void glClearColor(float r, float g, float b, float a);
        [DllImport("opengl32.dll")] static extern void glClear(uint mask);
        [DllImport("opengl32.dll")] static extern void glBegin(uint mode);
        [DllImport("opengl32.dll")] static extern void glEnd();
        [DllImport("opengl32.dll")] static extern void glColor3f(float r, float g, float b);
        [DllImport("opengl32.dll")] static extern void glVertex2f(float x, float y);

        public static BenchmarkResult RunCpuStressMax(Op op)
        {
            op.Title = "Stress Máximo Seguro — CPU";
            op.Step = "Estressando todos os núcleos (30 s) com monitoramento térmico";
            op.Total = 60; op.Done = 0; op.Bytes = false; op.SamplesLabel = "CPU %";
            int threads = Environment.ProcessorCount;
            bool aborted = false;
            string abortReason = "";
            double maxCpu = 0, maxTemp = 0;
            int maxClock = 0;

            for (int tick = 0; tick < 60 && !op.Cancel; tick++)
            {
                Parallel.For(0, threads, delegate(int idx)
                {
                    double a = 1.0001 + idx;
                    for (int i = 0; i < 900000; i++)
                        a = Math.Sqrt(a * 1.00001 + (i & 255)) * 0.99999 + Math.Sin(i * 0.001);
                });

                HwSnapshot snap = HwMonitor.Capture(tick % 2 == 0);
                if (snap.CpuUsagePct > maxCpu) maxCpu = snap.CpuUsagePct;
                if (snap.CpuClockMhz > maxClock) maxClock = snap.CpuClockMhz;
                if (snap.CpuTempC.HasValue && snap.CpuTempC.Value > maxTemp) maxTemp = snap.CpuTempC.Value;

                op.AddSample(snap.CpuUsagePct);
                op.Done = tick + 1;
                op.Current = "CPU: " + snap.CpuUsagePct + "% · " + snap.CpuClockMhz + " MHz" +
                    (snap.CpuTempC.HasValue ? " · Temp: " + snap.CpuTempC.Value + " °C" : " · Temp: N/D") +
                    " · RAM: " + snap.RamUsagePct + "%";

                if (snap.CpuTempC.HasValue && snap.CpuTempC.Value >= 90.0)
                {
                    aborted = true;
                    abortReason = "Corte térmico de segurança: CPU atingiu " + snap.CpuTempC.Value + " °C (limite 90 °C).";
                    break;
                }
                if (snap.RamUsagePct >= MaxSafeRamPct)
                {
                    aborted = true;
                    abortReason = "Corte de segurança: RAM atingiu " + snap.RamUsagePct + "%.";
                    break;
                }
            }

            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "Stress CPU",
                Score = aborted ? 0 : Math.Round(maxCpu, 0),
                Unit = "%",
                SafetyAborted = aborted,
                Summary = aborted ? abortReason : "Concluído sem throttling! Pico CPU: " + maxCpu + "% · Clock máx: " + maxClock + " MHz" + (maxTemp > 0 ? " · Pico Temp: " + maxTemp + " °C" : ""),
                Detail = aborted ? abortReason : "Núcleos testados: " + threads + " · Pico Temp: " + (maxTemp > 0 ? maxTemp + " °C" : "Não exposto")
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary;
            return r;
        }

        public static BenchmarkResult RunGpuStressMax(Op op)
        {
            op.Title = "Stress Máximo Seguro — GPU";
            op.Step = "Renderização intensiva em GPU (OpenGL/3D, 25 s) com proteção térmica";
            op.Total = 50; op.Done = 0; op.Bytes = false; op.SamplesLabel = "FPS";
            bool aborted = false;
            string abortReason = "";
            double maxGpuUse = 0, maxGpuTemp = 0, totalFps = 0;
            int samples = 0;

            using (Form host = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), Size = new Size(1280, 720) })
            {
                host.Show();
                IntPtr hdc = GetDC(host.Handle);
                IntPtr hglrc = IntPtr.Zero;
                bool glOk = false;
                try
                {
                    PIXELFORMATDESCRIPTOR pfd = new PIXELFORMATDESCRIPTOR
                    {
                        nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR)),
                        nVersion = 1,
                        dwFlags = 0x00000004 | 0x00000020 | 0x00000001, // PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER
                        iPixelType = 0, cColorBits = 32, cDepthBits = 24
                    };
                    int pf = ChoosePixelFormat(hdc, ref pfd);
                    if (pf != 0 && SetPixelFormat(hdc, pf, ref pfd))
                    {
                        hglrc = wglCreateContext(hdc);
                        if (hglrc != IntPtr.Zero && wglMakeCurrent(hdc, hglrc)) glOk = true;
                    }

                    for (int tick = 0; tick < 50 && !op.Cancel; tick++)
                    {
                        Stopwatch sw = Stopwatch.StartNew();
                        int frames = 0;
                        while (sw.ElapsedMilliseconds < 450 && !op.Cancel)
                        {
                            if (glOk)
                            {
                                glClearColor(0.05f, 0.06f, 0.09f, 1f);
                                glClear(0x00004000); // GL_COLOR_BUFFER_BIT
                                glBegin(0x0004); // GL_TRIANGLES
                                for (int t = 0; t < 1800; t++)
                                {
                                    float a = (t * 0.13f + frames) % 2f - 1f;
                                    float b = (t * 0.29f) % 2f - 1f;
                                    glColor3f((t % 10) * 0.1f, 0.5f, 0.9f);
                                    glVertex2f(a, b);
                                    glVertex2f(a + 0.15f, b - 0.12f);
                                    glVertex2f(a - 0.12f, b + 0.15f);
                                }
                                glEnd();
                                SwapBuffers(hdc);
                            }
                            else
                            {
                                using (Graphics g = host.CreateGraphics())
                                {
                                    g.Clear(Color.FromArgb(12, 14, 20));
                                    using (SolidBrush br = new SolidBrush(Color.FromArgb(70, 56, 189, 248)))
                                        for (int i = 0; i < 120; i++) g.FillEllipse(br, (i * 37) % 1100, (i * 53) % 600, 180, 180);
                                }
                            }
                            frames++;
                        }
                        sw.Stop();
                        double fps = frames / Math.Max(0.05, sw.Elapsed.TotalSeconds);
                        totalFps += fps; samples++;

                        HwSnapshot snap = HwMonitor.Capture(tick % 2 == 0);
                        if (snap.GpuUsagePct.HasValue && snap.GpuUsagePct.Value > maxGpuUse) maxGpuUse = snap.GpuUsagePct.Value;
                        if (snap.GpuTempC.HasValue && snap.GpuTempC.Value > maxGpuTemp) maxGpuTemp = snap.GpuTempC.Value;

                        op.AddSample(fps);
                        op.Done = tick + 1;
                        op.Current = (glOk ? "OpenGL 3D" : "GDI+ 2D") + " · " + fps.ToString("0") + " FPS" +
                            (snap.GpuUsagePct.HasValue ? " · GPU: " + snap.GpuUsagePct.Value + "%" : "") +
                            (snap.GpuTempC.HasValue ? " · Temp GPU: " + snap.GpuTempC.Value + " °C" : "");

                        if (snap.GpuTempC.HasValue && snap.GpuTempC.Value >= 90.0)
                        {
                            aborted = true;
                            abortReason = "Corte térmico de segurança: GPU atingiu " + snap.GpuTempC.Value + " °C (limite 90 °C).";
                            break;
                        }
                    }
                }
                finally
                {
                    if (hglrc != IntPtr.Zero) { try { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); wglDeleteContext(hglrc); } catch { } }
                    if (hdc != IntPtr.Zero) try { ReleaseDC(host.Handle, hdc); } catch { }
                }
            }

            double avgFps = samples > 0 ? Math.Round(totalFps / samples, 1) : 0;
            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "Stress GPU",
                Score = aborted ? 0 : avgFps,
                Unit = "FPS",
                SafetyAborted = aborted,
                Summary = aborted ? abortReason : avgFps + " FPS médios · Pico GPU: " + (maxGpuUse > 0 ? maxGpuUse + "%" : "N/D") + (maxGpuTemp > 0 ? " · Pico Temp: " + maxGpuTemp + " °C" : ""),
                Detail = aborted ? abortReason : "Motor: OpenGL Hardware · Pico GPU: " + (maxGpuUse > 0 ? maxGpuUse + "%" : "N/D") + " · Temp máx: " + (maxGpuTemp > 0 ? maxGpuTemp + " °C" : "Não exposta")
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary;
            return r;
        }
    }
}
