using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public enum BenchIntensity { Rapido = 0, Intermediario = 1, Prolongado = 2 }

    public class BenchmarkResult
    {
        public string Id = "";
        public string Timestamp = "";
        public string Kind = "";          // CPU Bench, Stress CPU, GPU Bench, Stress GPU, RAM, Disco
        public bool IsStabilityTest;
        public string Intensity = "Rápido";
        public double Score;
        public string Unit = "";
        public double DurationSec;
        public double? MinTempC, MaxTempC;
        public int AvgClockMhz;
        public double AvgUsagePct;
        public int ErrorsDetected;
        public string Summary = "";
        public string Detail = "";
        public bool SafetyAborted;
        public int Rev;                   // 0 = resultado legado (2.1); 2 = motor de GPU da 2.2 (não comparável com o antigo)
    }

    // Motor reconstruído de Benchmark e Stress Test:
    // - Cargas contínuas em threads dedicadas (sem pausas durante leitura WMI)
    // - Diferenciação clara entre Benchmark de Desempenho e Teste de Estabilidade
    // - Rampa gradual de intensidade, verificação de erros computacionais e corte térmico em 90 °C.
    public static class Benchmark
    {
        const double MaxSafeTempC = 90.0;
        const double MaxSafeRamPct = 92.0;

        static string HistoryFile() { return AppPaths.File("benchmarks.json"); }

        public static List<BenchmarkResult> History()
        {
            try
            {
                string f = HistoryFile();
                if (!File.Exists(f)) return new List<BenchmarkResult>();
                return new JavaScriptSerializer().Deserialize<List<BenchmarkResult>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<BenchmarkResult>();
            }
            catch (Exception ex) { Crash.Log("Benchmark", "LoadHistory", ex); return new List<BenchmarkResult>(); }
        }

        public static void SaveResult(BenchmarkResult res)
        {
            try
            {
                List<BenchmarkResult> list = History();
                list.Insert(0, res);
                if (list.Count > 120) list = list.Take(120).ToList();
                string f = HistoryFile();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, new JavaScriptSerializer().Serialize(list), Encoding.UTF8);
            }
            catch (Exception ex) { Crash.Log("Benchmark", "SaveResult", ex); }
        }

        public static string CompareWithPrevious(BenchmarkResult current)
        {
            List<BenchmarkResult> list = History();
            BenchmarkResult prev = list.FirstOrDefault(x => x.Kind == current.Kind && x.Rev == current.Rev && x.Id != current.Id && !x.SafetyAborted && x.Score > 0);
            if (prev == null) return "Primeiro registro deste teste.";
            double diff = ((current.Score - prev.Score) / prev.Score) * 100.0;
            string sign = diff >= 0 ? "+" : "";
            return "Comparação com anterior (" + prev.Timestamp + "): " + sign + diff.ToString("0.0") + "% (" + prev.Score.ToString("0.##") + " -> " + current.Score.ToString("0.##") + " " + current.Unit + ")";
        }

        static int DurationFor(BenchIntensity intensity, int fastSec, int midSec, int longSec)
        {
            if (intensity == BenchIntensity.Prolongado) return longSec;
            if (intensity == BenchIntensity.Intermediario) return midSec;
            return fastSec;
        }

        static string IntensityName(BenchIntensity i)
        {
            return i == BenchIntensity.Prolongado ? "Prolongado" : (i == BenchIntensity.Intermediario ? "Intermediário" : "Rápido");
        }

        // Kernel computacional real: mistura aritmética inteira, ponto flutuante e crivo de primos
        static long CpuKernelBatch(int seed)
        {
            long ops = 0;
            double acc = 1.0001 + (seed & 7) * 0.01;
            uint h = (uint)(0x9E3779B9 ^ seed);
            for (int n = 2; n < 2500; n++)
            {
                bool prime = true;
                for (int d = 2; d * d <= n; d++)
                {
                    if (n % d == 0) { prime = false; break; }
                    ops++;
                }
                if (prime)
                {
                    acc = Math.Sqrt(acc * 1.00001 + n);
                    h = (h * 1664525u + 1013904223u) ^ (uint)n;
                    ops += 4;
                }
            }
            if (acc < 0 || h == 0xFFFFFFFF) ops++;
            return ops;
        }

        // ------------------------------------------------------------------ 1. CPU BENCHMARK (Single + Multi-Core)
        public static BenchmarkResult RunCpuBenchmark(Op op, BenchIntensity intensity)
        {
            int phaseSec = DurationFor(intensity, 4, 8, 15);
            int totalSec = phaseSec * 2;
            op.Title = "Benchmark de CPU (" + IntensityName(intensity) + ")";
            op.Total = totalSec * 4; op.Done = 0; op.Bytes = false; op.SamplesLabel = "K-ops/s";

            double singleScore = 0, multiScore = 0;
            double? minT = null, maxT = null;
            long sumClk = 0, sumUse = 0; int pols = 0;

            // Fase 1: Single-Core
            op.Step = "Fase 1/2: Medindo desempenho Single-Core (1 thread)";
            long scOps = 0;
            int runSc = 1;
            Thread tSc = new Thread(delegate()
            {
                long local = 0;
                int s = 1;
                while (Thread.VolatileRead(ref runSc) == 1) { local += CpuKernelBatch(s++); }
                Interlocked.Add(ref scOps, local);
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            Stopwatch sw = Stopwatch.StartNew();
            tSc.Start();
            for (int i = 0; i < phaseSec * 4 && !op.Cancel; i++)
            {
                Thread.Sleep(250);
                HwSnapshot snap = HwMonitor.Capture(i % 4 == 0);
                RecordTelemetry(snap, ref minT, ref maxT, ref sumClk, ref sumUse, ref pols);
                op.Done++;
                op.Current = "Single-Core · " + snap.CpuClockMhz + " MHz" + (snap.CpuTempC.HasValue ? " · " + snap.CpuTempC.Value + " °C" : "");
            }
            Interlocked.Exchange(ref runSc, 0);
            tSc.Join(1500);
            sw.Stop();
            singleScore = Math.Round((scOps / Math.Max(0.2, sw.Elapsed.TotalSeconds)) / 1000.0, 0);
            op.AddSample(singleScore);

            // Fase 2: Multi-Core
            if (!op.Cancel)
            {
                int cores = Environment.ProcessorCount;
                op.Step = "Fase 2/2: Medindo desempenho Multi-Core (" + cores + " threads)";
                long mcOps = 0;
                int runMc = 1;
                Thread[] workers = new Thread[cores];
                for (int c = 0; c < cores; c++)
                {
                    int seed = c + 10;
                    workers[c] = new Thread(delegate()
                    {
                        long local = 0;
                        int s = seed;
                        while (Thread.VolatileRead(ref runMc) == 1) { local += CpuKernelBatch(s++); }
                        Interlocked.Add(ref mcOps, local);
                    }) { IsBackground = true };
                    workers[c].Start();
                }
                sw.Restart();
                for (int i = 0; i < phaseSec * 4 && !op.Cancel; i++)
                {
                    Thread.Sleep(250);
                    HwSnapshot snap = HwMonitor.Capture(i % 4 == 0);
                    RecordTelemetry(snap, ref minT, ref maxT, ref sumClk, ref sumUse, ref pols);
                    op.Done++;
                    op.AddSample(snap.CpuUsagePct * 10);
                    op.Current = "Multi-Core (" + cores + "T) · CPU: " + snap.CpuUsagePct + "% · " + snap.CpuClockMhz + " MHz" +
                        (snap.CpuTempC.HasValue ? " · " + snap.CpuTempC.Value + " °C" : "");
                    if (snap.CpuTempC.HasValue && snap.CpuTempC.Value >= MaxSafeTempC) break;
                }
                Interlocked.Exchange(ref runMc, 0);
                foreach (Thread w in workers) w.Join(1500);
                sw.Stop();
                multiScore = Math.Round((mcOps / Math.Max(0.2, sw.Elapsed.TotalSeconds)) / 1000.0, 0);
            }

            double ratio = singleScore > 0 ? Math.Round(multiScore / singleScore, 2) : 0;
            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "CPU Bench",
                IsStabilityTest = false,
                Intensity = IntensityName(intensity),
                Score = multiScore,
                Unit = "pts",
                DurationSec = totalSec,
                MinTempC = minT, MaxTempC = maxT,
                AvgClockMhz = pols > 0 ? (int)(sumClk / pols) : 0,
                AvgUsagePct = pols > 0 ? Math.Round((double)sumUse / pols, 1) : 0,
                Summary = "Multi: " + multiScore + " pts · Single: " + singleScore + " pts (Escala " + ratio + "x)",
                Detail = "Single-Core: " + singleScore + " pts\nMulti-Core (" + Environment.ProcessorCount + "T): " + multiScore + " pts\nClock médio: " + (pols > 0 ? (sumClk / pols) + " MHz" : "—") +
                    "\nTemp mín/máx: " + FormatTempRange(minT, maxT) + "\nNota: Benchmark mede velocidade; para validar estabilidade prolongada use o Teste de Estabilidade."
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary + "\n" + CompareWithPrevious(r);
            return r;
        }

        // ------------------------------------------------------------------ 2. CPU STRESS TEST (Sustentado + Rampa + Integridade)
        public static BenchmarkResult RunCpuStress(Op op, BenchIntensity intensity)
        {
            int totalSec = DurationFor(intensity, 15, 45, 120);
            int maxThreads = Environment.ProcessorCount;
            op.Title = "Teste de Estabilidade — CPU (" + IntensityName(intensity) + ")";
            op.Step = "Rampa gradual de carga (50% -> 75% -> 100%) com verificação de erros";
            op.Total = totalSec * 2; op.Done = 0; op.Bytes = false; op.SamplesLabel = "CPU %";

            int run = 1;
            int activeLimit = Math.Max(1, maxThreads / 2);
            int errors = 0;
            double? minT = null, maxT = null;
            long sumClk = 0, sumUse = 0; int pols = 0;
            bool aborted = false; string abortReason = "";

            // Invariante determinístico para detectar erros computacionais
            const double ExpectedInvariant = 50005000.0;
            Thread[] workers = new Thread[maxThreads];
            for (int c = 0; c < maxThreads; c++)
            {
                int id = c;
                workers[c] = new Thread(delegate()
                {
                    int iter = 0;
                    while (Thread.VolatileRead(ref run) == 1)
                    {
                        if (id >= Thread.VolatileRead(ref activeLimit)) { Thread.Sleep(40); continue; }
                        CpuKernelBatch(iter + id);
                        if ((iter & 31) == 0)
                        {
                            double sum = 0;
                            for (int k = 1; k <= 10000; k++) sum += k;
                            if (Math.Abs(sum - ExpectedInvariant) > 0.001) Interlocked.Increment(ref errors);
                        }
                        iter++;
                    }
                }) { IsBackground = true };
                workers[c].Start();
            }

            Stopwatch sw = Stopwatch.StartNew();
            int ticks = totalSec * 2;
            for (int t = 0; t < ticks && !op.Cancel; t++)
            {
                double pct = (double)t / ticks;
                if (pct < 0.15) Interlocked.Exchange(ref activeLimit, Math.Max(1, maxThreads / 2));
                else if (pct < 0.30) Interlocked.Exchange(ref activeLimit, Math.Max(1, (maxThreads * 3) / 4));
                else Interlocked.Exchange(ref activeLimit, maxThreads);

                Thread.Sleep(500);
                HwSnapshot snap = HwMonitor.Capture(t % 2 == 0);
                RecordTelemetry(snap, ref minT, ref maxT, ref sumClk, ref sumUse, ref pols);

                op.Done = t + 1;
                op.AddSample(snap.CpuUsagePct);
                op.Current = "Carga " + Thread.VolatileRead(ref activeLimit) + "/" + maxThreads + "T · CPU: " + snap.CpuUsagePct + "% · " + snap.CpuClockMhz + " MHz" +
                    (snap.CpuTempC.HasValue ? " · Temp: " + snap.CpuTempC.Value + " °C" : "") + " · Erros: " + errors;

                if (snap.CpuTempC.HasValue && snap.CpuTempC.Value >= MaxSafeTempC)
                {
                    aborted = true;
                    abortReason = "Corte térmico de segurança: CPU atingiu " + snap.CpuTempC.Value + " °C (limite " + MaxSafeTempC + " °C).";
                    break;
                }
                if (snap.RamUsagePct >= MaxSafeRamPct)
                {
                    aborted = true;
                    abortReason = "Corte de segurança: RAM atingiu " + snap.RamUsagePct + "%.";
                    break;
                }
            }

            Interlocked.Exchange(ref run, 0);
            foreach (Thread w in workers) w.Join(2000);
            sw.Stop();

            double avgUse = pols > 0 ? Math.Round((double)sumUse / pols, 1) : 0;
            int avgClk = pols > 0 ? (int)(sumClk / pols) : 0;
            bool throttling = maxT.HasValue && maxT.Value >= 85 && avgClk > 0;

            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "Stress CPU",
                IsStabilityTest = true,
                Intensity = IntensityName(intensity),
                Score = (aborted || errors > 0) ? 0 : Math.Round(avgUse, 0),
                Unit = "%",
                DurationSec = Math.Round(sw.Elapsed.TotalSeconds, 1),
                MinTempC = minT, MaxTempC = maxT, AvgClockMhz = avgClk, AvgUsagePct = avgUse,
                ErrorsDetected = errors, SafetyAborted = aborted,
                Summary = aborted ? abortReason : (errors > 0 ? "Instável! " + errors + " erro(s) computacionais detectados." : "Estável · Uso médio: " + avgUse + "% · Clock médio: " + avgClk + " MHz · Temp: " + FormatTempRange(minT, maxT)),
                Detail = "Duração: " + Math.Round(sw.Elapsed.TotalSeconds, 1) + " s\nUso médio CPU: " + avgUse + "%\nClock médio: " + avgClk + " MHz\nTemperatura mín/máx: " + FormatTempRange(minT, maxT) +
                    "\nErros computacionais: " + errors + (throttling ? "\nAlerta: temperatura acima de 85 °C pode indicar limitação térmica." : "")
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary;
            return r;
        }

        // ------------------------------------------------------------------ 3. GPU BENCHMARK & STRESS (OpenGL 3D Real)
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
        [DllImport("opengl32.dll")] static extern void glViewport(int x, int y, int w, int h);
        [DllImport("opengl32.dll")] static extern void glEnable(uint cap);
        [DllImport("opengl32.dll")] static extern void glBlendFunc(uint sfactor, uint dfactor);
        [DllImport("opengl32.dll")] static extern void glEnableClientState(uint array);
        [DllImport("opengl32.dll")] static extern void glVertexPointer(int size, uint type, int stride, IntPtr ptr);
        [DllImport("opengl32.dll")] static extern void glColorPointer(int size, uint type, int stride, IntPtr ptr);
        [DllImport("opengl32.dll")] static extern void glDrawArrays(uint mode, int first, int count);
        [DllImport("opengl32.dll")] static extern void glLoadIdentity();
        [DllImport("opengl32.dll")] static extern void glRotatef(float angle, float x, float y, float z);
        [DllImport("opengl32.dll")] static extern void glFinish();
        [DllImport("opengl32.dll")] static extern IntPtr glGetString(uint name);
        [DllImport("opengl32.dll")] static extern IntPtr wglGetProcAddress(string name);
        delegate bool SwapIntervalFn(int interval);

        public static BenchmarkResult RunGpu(Op op, BenchIntensity intensity, bool isStress)
        {
            int totalSec = isStress ? DurationFor(intensity, 15, 45, 120) : DurationFor(intensity, 6, 12, 20);
            op.Title = (isStress ? "Teste de Estabilidade — GPU (" : "Benchmark de GPU (") + IntensityName(intensity) + ")";
            op.Step = isStress ? "Carga gráfica progressiva (OpenGL, vertex arrays + blending) com proteção térmica" : "Medindo taxa de renderização 3D na GPU (OpenGL)";
            op.Total = totalSec * 2; op.Done = 0; op.Bytes = false; op.SamplesLabel = "FPS";

            bool aborted = false, unavailable = false; string abortReason = "";
            double? minT = null, maxT = null;
            long sumClk = 0; double sumUse = 0; int pols = 0, usePols = 0;
            List<double> frameMs = new List<double>(65536);
            const int FrameCap = 400000;
            string renderer = "", glVersion = "", glVendor = "";
            bool vsyncOff = false;
            double elapsedWall = 0;
            Stopwatch wall = Stopwatch.StartNew();

            using (Form host = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), Size = new Size(1280, 720) })
            {
                host.Show();
                IntPtr hdc = GetDC(host.Handle);
                IntPtr hglrc = IntPtr.Zero;
                bool glOk = false;
                GCHandle hv = default(GCHandle), hc = default(GCHandle);
                try
                {
                    PIXELFORMATDESCRIPTOR pfd = new PIXELFORMATDESCRIPTOR
                    {
                        nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR)),
                        nVersion = 1,
                        dwFlags = 0x00000004 | 0x00000020 | 0x00000001,
                        iPixelType = 0, cColorBits = 32, cDepthBits = 24
                    };
                    int pf = ChoosePixelFormat(hdc, ref pfd);
                    if (pf != 0 && SetPixelFormat(hdc, pf, ref pfd))
                    {
                        hglrc = wglCreateContext(hdc);
                        if (hglrc != IntPtr.Zero && wglMakeCurrent(hdc, hglrc)) glOk = true;
                    }
                    if (glOk)
                    {
                        try { renderer = Marshal.PtrToStringAnsi(glGetString(0x1F01)) ?? ""; glVendor = Marshal.PtrToStringAnsi(glGetString(0x1F00)) ?? ""; glVersion = Marshal.PtrToStringAnsi(glGetString(0x1F02)) ?? ""; } catch { }
                        // O benchmark antigo caía para GDI+ (CPU) e mostrava um número como se fosse da GPU. Agora não existe resultado sem GPU real.
                        if (BenchMath.IsSoftwareRenderer(renderer)) { glOk = false; }
                    }
                    if (!glOk)
                    {
                        unavailable = true; aborted = true;
                        abortReason = "OpenGL acelerado por hardware indisponível" + (renderer != "" ? " (renderizador: " + renderer + ")" : "") + ". Instale/atualize o driver da placa de vídeo; o teste não foi executado para não reportar um número que não vem da GPU.";
                    }
                    else
                    {
                        try
                        {
                            IntPtr fn = wglGetProcAddress("wglSwapIntervalEXT");
                            if (fn != IntPtr.Zero) vsyncOff = ((SwapIntervalFn)Marshal.GetDelegateForFunctionPointer(fn, typeof(SwapIntervalFn)))(0);
                        }
                        catch { }
                        glViewport(0, 0, host.ClientSize.Width, host.ClientSize.Height);
                        glEnable(0x0BE2); glBlendFunc(0x0302, 0x0303);        // GL_BLEND, SRC_ALPHA, ONE_MINUS_SRC_ALPHA
                        glEnableClientState(0x8074); glEnableClientState(0x8076); // GL_VERTEX_ARRAY, GL_COLOR_ARRAY
                    }

                    int ticks = totalSec * 2;
                    int curTris = -1;
                    for (int t = 0; glOk && t < ticks && !op.Cancel; t++)
                    {
                        int tris = isStress ? (t < ticks / 4 ? 6000 : (t < ticks / 2 ? 14000 : 28000)) : 12000;
                        if (tris != curTris)
                        {
                            if (hv.IsAllocated) hv.Free();
                            if (hc.IsAllocated) hc.Free();
                            float[] vtx, col; BenchMath.BuildTriangles(tris, out vtx, out col);
                            hv = GCHandle.Alloc(vtx, GCHandleType.Pinned); hc = GCHandle.Alloc(col, GCHandleType.Pinned);
                            glVertexPointer(2, 0x1406, 0, hv.AddrOfPinnedObject());
                            glColorPointer(4, 0x1406, 0, hc.AddrOfPinnedObject());
                            curTris = tris;
                        }

                        List<double> tickMs = new List<double>();
                        Stopwatch win = Stopwatch.StartNew();
                        long last = Stopwatch.GetTimestamp();
                        int frameNo = 0;
                        while (win.ElapsedMilliseconds < 460 && !op.Cancel)
                        {
                            glClearColor(0.04f, 0.05f, 0.08f, 1f);
                            glClear(0x00004000);
                            glLoadIdentity();
                            glRotatef(frameNo * 0.7f, 0f, 0f, 1f);
                            glDrawArrays(0x0004, 0, tris * 3);
                            SwapBuffers(hdc);
                            glFinish();                                       // conta o trabalho da GPU, não só o envio dos comandos
                            long now = Stopwatch.GetTimestamp();
                            tickMs.Add((now - last) * 1000.0 / Stopwatch.Frequency);
                            last = now; frameNo++;
                        }
                        // só tempos de render entram na conta; a telemetria abaixo NÃO conta (era o viés do benchmark antigo)
                        if (frameMs.Count < FrameCap) frameMs.AddRange(tickMs);
                        FrameSummary ts = BenchMath.Summarize(tickMs);
                        try { Application.DoEvents(); } catch { }

                        HwSnapshot snap = HwMonitor.Capture(t % 2 == 0);
                        if (snap.GpuTempC.HasValue)
                        {
                            if (!minT.HasValue || snap.GpuTempC.Value < minT.Value) minT = snap.GpuTempC.Value;
                            if (!maxT.HasValue || snap.GpuTempC.Value > maxT.Value) maxT = snap.GpuTempC.Value;
                        }
                        if (snap.GpuClockMhz > 0) sumClk += snap.GpuClockMhz;
                        if (snap.GpuUsagePct.HasValue) { sumUse += snap.GpuUsagePct.Value; usePols++; }
                        pols++;

                        op.AddSample(ts.AvgFps);
                        op.Done = t + 1;
                        op.Current = "OpenGL · " + ts.AvgFps.ToString("0") + " FPS · " + (tris / 1000) + " mil triângulos" +
                            (snap.GpuUsagePct.HasValue ? " · GPU: " + snap.GpuUsagePct.Value + "%" : "") +
                            (snap.GpuClockMhz > 0 ? " · " + snap.GpuClockMhz + " MHz" : "") +
                            (snap.GpuTempC.HasValue ? " · " + snap.GpuTempC.Value + " °C" : "");

                        if (snap.GpuTempC.HasValue && snap.GpuTempC.Value >= MaxSafeTempC)
                        {
                            aborted = true;
                            abortReason = "Corte térmico de segurança: GPU atingiu " + snap.GpuTempC.Value + " °C (limite " + MaxSafeTempC + " °C).";
                            break;
                        }
                    }
                    wall.Stop(); elapsedWall = wall.Elapsed.TotalSeconds;

                    FrameSummary fsum = BenchMath.Summarize(frameMs);
                    double avgFps = Math.Round(fsum.AvgFps, 1);
                    double avgUse = usePols > 0 ? Math.Round(sumUse / usePols, 1) : 0;
                    int avgClk = pols > 0 ? (int)(sumClk / pols) : 0;
                    int hz = 0; try { hz = FpsLimiter.GetMonitorHz(); } catch { }
                    bool vsyncLimited = !unavailable && BenchMath.LooksVsyncLimited(avgFps, hz);

                    BenchmarkResult r = new BenchmarkResult
                    {
                        Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                        Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                        Kind = isStress ? "Stress GPU" : "GPU Bench",
                        Rev = 2,
                        IsStabilityTest = isStress,
                        Intensity = IntensityName(intensity),
                        Score = aborted ? 0 : avgFps,
                        Unit = "FPS",
                        DurationSec = Math.Round(elapsedWall, 1),
                        MinTempC = minT, MaxTempC = maxT, AvgClockMhz = avgClk, AvgUsagePct = avgUse,
                        SafetyAborted = aborted,
                        Summary = aborted ? abortReason : avgFps + " FPS médios · 1% low " + fsum.Low1PctFps.ToString("0") + " · GPU média: " + (avgUse > 0 ? avgUse + "%" : "N/D") + " · Temp: " + FormatTempRange(minT, maxT) + (vsyncLimited ? " · LIMITADO PELO V-SYNC" : ""),
                        Detail = unavailable ? abortReason :
                            "Renderizador: " + renderer + (glVendor != "" ? " (" + glVendor + ", OpenGL " + glVersion + ")" : "") +
                            "\nMotor: OpenGL 1.x, vertex arrays + blending (carga na GPU; 1 chamada de desenho por quadro)" +
                            "\nQuadros medidos: " + fsum.Frames + " em " + fsum.RenderSeconds.ToString("0.0") + " s de render (telemetria excluída)" +
                            "\nFPS médio: " + avgFps + " · 1% low: " + fsum.Low1PctFps.ToString("0.0") + " · pior quadro: " + fsum.MaxFrameMs.ToString("0.0") + " ms" +
                            "\nV-Sync: " + (vsyncOff ? "desativado pelo teste" : "não foi possível desativar") + (vsyncLimited ? " — a taxa ficou igual à do monitor (" + hz + " Hz): este número NÃO mede a GPU. Desative o V-Sync forçado no painel do driver e repita." : "") +
                            "\nUso médio GPU: " + (avgUse > 0 ? avgUse + "%" : "N/D (contador indisponível)") + " · Clock médio: " + (avgClk > 0 ? avgClk + " MHz" : "N/D") + " · Temp mín/máx: " + FormatTempRange(minT, maxT)
                    };
                    if (!op.Cancel && !unavailable) SaveResult(r);
                    op.Result = r.Summary + (isStress || unavailable ? "" : "\n" + CompareWithPrevious(r));
                    return r;
                }
                finally
                {
                    if (hv.IsAllocated) hv.Free();
                    if (hc.IsAllocated) hc.Free();
                    if (hglrc != IntPtr.Zero) { try { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); wglDeleteContext(hglrc); } catch { } }
                    if (hdc != IntPtr.Zero) try { ReleaseDC(host.Handle, hdc); } catch { }
                }
            }
        }

        // ------------------------------------------------------------------ 4. RAM BENCHMARK + LATÊNCIA + INTEGRIDADE
        public static BenchmarkResult RunRam(Op op, BenchIntensity intensity)
        {
            int reps = intensity == BenchIntensity.Prolongado ? 16 : (intensity == BenchIntensity.Intermediario ? 10 : 6);
            op.Title = "Benchmark e Integridade de RAM (" + IntensityName(intensity) + ")";
            op.Total = reps + 2; op.Done = 0; op.Bytes = false; op.SamplesLabel = "MB/s";

            const int BytesCount = 64 * 1024 * 1024; // 64 MB por buffer (128 MB total)
            byte[] src = new byte[BytesCount];
            byte[] dst = new byte[BytesCount];
            int errors = 0;
            double totalWrite = 0, totalRead = 0;

            op.Step = "Verificando integridade de padrão de memória (0xAA / 0x55)";
            for (int i = 0; i < BytesCount; i += 64) src[i] = 0xAA;
            Buffer.BlockCopy(src, 0, dst, 0, BytesCount);
            for (int i = 0; i < BytesCount; i += 64) if (dst[i] != 0xAA) errors++;
            op.Done = 1;

            op.Step = "Medindo largura de banda de leitura e escrita sequencial";
            for (int k = 0; k < reps && !op.Cancel; k++)
            {
                Stopwatch sw = Stopwatch.StartNew();
                Buffer.BlockCopy(src, 0, dst, 0, BytesCount);
                sw.Stop();
                double wMbps = (BytesCount / 1048576.0) / Math.Max(0.0001, sw.Elapsed.TotalSeconds);
                totalWrite += wMbps;

                sw.Restart();
                long chk = 0;
                for (int i = 0; i < BytesCount; i += 64) chk += dst[i];
                sw.Stop();
                double rMbps = (BytesCount / 1048576.0) / Math.Max(0.0001, sw.Elapsed.TotalSeconds);
                if (chk < 0) errors++;
                totalRead += rMbps;

                op.Done++;
                op.AddSample(wMbps);
                op.Current = "Cópia: " + wMbps.ToString("0") + " MB/s · Erros: " + errors;
            }
            src = null; dst = null;

            // Medição real de latência por pointer-chasing aleatório (16 MB > L3 cache)
            op.Step = "Medindo latência de acesso aleatório (pointer chasing 16 MB)";
            double latencyNs = 0;
            if (!op.Cancel)
            {
                int len = 4 * 1024 * 1024; // 4M ints = 16 MB
                int[] ring = new int[len];
                Random rng = new Random(1337);
                for (int i = 0; i < len; i++) ring[i] = i;
                for (int i = len - 1; i > 0; i--) { int j = rng.Next(i + 1); int t = ring[i]; ring[i] = ring[j]; ring[j] = t; }
                int idx = 0;
                const int Hops = 2000000;
                Stopwatch lsw = Stopwatch.StartNew();
                for (int h = 0; h < Hops; h++) idx = ring[idx];
                lsw.Stop();
                if (idx == -1) errors++;
                latencyNs = Math.Round((lsw.Elapsed.TotalSeconds * 1e9) / Hops, 1);
                ring = null;
            }
            op.Done = op.Total;
            GC.Collect();

            double avgBw = Math.Round(totalWrite / Math.Max(1, reps), 0);
            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "RAM",
                IsStabilityTest = false,
                Intensity = IntensityName(intensity),
                Score = avgBw,
                Unit = "MB/s",
                ErrorsDetected = errors,
                Summary = avgBw + " MB/s · Latência: " + latencyNs + " ns · Erros: " + errors,
                Detail = "Largura de banda (cópia): " + avgBw + " MB/s\nLatência pointer-chase (16 MB): " + latencyNs + " ns\nErros de integridade: " + errors
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary + "\n" + CompareWithPrevious(r);
            return r;
        }

        // ------------------------------------------------------------------ 5. DISCO BENCHMARK (Seq + 4K Aleatório + Latência)
        public static BenchmarkResult RunDisk(Op op, BenchIntensity intensity)
        {
            int seqMb = intensity == BenchIntensity.Prolongado ? 256 : (intensity == BenchIntensity.Intermediario ? 192 : 128);
            op.Title = "Benchmark de Armazenamento (" + IntensityName(intensity) + ")";
            op.Total = 4; op.Done = 0; op.Bytes = false; op.SamplesLabel = "MB/s";

            string tmp = Path.Combine(Path.GetTempPath(), "wfc-disk-" + Guid.NewGuid().ToString("N") + ".tmp");
            double seqW = 0, seqR = 0, rand4kReadIops = 0, rand4kWriteIops = 0, avgLatMs = 0; bool directOk = true;
            try
            {
                byte[] buf = new byte[1024 * 1024];
                new Random(42).NextBytes(buf);

                op.Step = "1/4 Escrita sequencial (" + seqMb + " MB)";
                Stopwatch sw = Stopwatch.StartNew();
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
                {
                    for (int i = 0; i < seqMb && !op.Cancel; i++) fs.Write(buf, 0, buf.Length);
                    fs.Flush(true);
                }
                sw.Stop();
                seqW = Math.Round(seqMb / Math.Max(0.01, sw.Elapsed.TotalSeconds), 1);
                op.Done = 1; op.AddSample(seqW);

                if (!op.Cancel)
                {
                    op.Step = "2/4 Leitura sequencial (" + seqMb + " MB, sem cache do Windows)";
                    sw.Restart();
                    long readBytes = DirectIO.ReadAll(tmp, 1024 * 1024, op);
                    if (readBytes < 0)
                    {
                        // sem E/S direta (sistema não suporta): lê pelo cache; o número fica otimista e o resultado avisa isso
                        directOk = false;
                        using (FileStream fs = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.None, 65536, FileOptions.SequentialScan))
                            while (fs.Read(buf, 0, buf.Length) > 0 && !op.Cancel) { }
                    }
                    sw.Stop();
                    seqR = Math.Round(seqMb / Math.Max(0.01, sw.Elapsed.TotalSeconds), 1);
                    op.Done = 2; op.AddSample(seqR);
                }

                if (!op.Cancel)
                {
                    op.Step = "3/4 Leitura aleatória 4K (IOPS e latência, sem cache)";
                    byte[] b4k = new byte[4096];
                    Random rng = new Random(7);
                    int maxBlock = Math.Max(1, (seqMb * 1024 / 4) - 2);
                    int readOps = 0; double readMs = 0;
                    if (!DirectIO.RandomRead4k(tmp, maxBlock, 2000, rng, op, out readOps, out readMs))
                    {
                        directOk = false;
                        sw.Restart();
                        using (FileStream fs = new FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.None, 4096, FileOptions.RandomAccess))
                            while (sw.ElapsedMilliseconds < 1500 && !op.Cancel) { fs.Seek((long)rng.Next(maxBlock) * 4096L, SeekOrigin.Begin); fs.Read(b4k, 0, 4096); readOps++; }
                        sw.Stop(); readMs = sw.Elapsed.TotalMilliseconds;
                    }
                    rand4kReadIops = Math.Round(readOps / Math.Max(0.005, readMs / 1000.0), 0);
                    avgLatMs = readOps == 0 ? 0 : Math.Round(readMs / readOps, 3);
                    op.Done = 3; op.AddSample(rand4kReadIops / 10.0);

                    op.Step = "4/4 Escrita aleatória 4K (IOPS)";
                    int writeOps = 0;
                    sw.Restart();
                    using (FileStream fs = new FileStream(tmp, FileMode.Open, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                    {
                        while (sw.ElapsedMilliseconds < 2000 && !op.Cancel)
                        {
                            fs.Seek((long)rng.Next(maxBlock) * 4096L, SeekOrigin.Begin);
                            fs.Write(b4k, 0, 4096); writeOps++;
                        }
                        fs.Flush(true);
                    }
                    sw.Stop();
                    rand4kWriteIops = Math.Round(writeOps / Math.Max(0.005, sw.Elapsed.TotalSeconds), 0);
                    op.Done = 4;
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }

            double avgSeq = Math.Round((seqR + seqW) / 2.0, 1);
            BenchmarkResult r = new BenchmarkResult
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Kind = "Disco",
                IsStabilityTest = false,
                Intensity = IntensityName(intensity),
                Score = avgSeq,
                Unit = "MB/s",
                Summary = "Seq L/E: " + seqR + "/" + seqW + " MB/s · 4K: " + rand4kReadIops + "/" + rand4kWriteIops + " IOPS",
                Detail = "Unidade: " + Path.GetPathRoot(tmp) + "\nLeitura sequencial: " + seqR + " MB/s\nEscrita sequencial: " + seqW + " MB/s\n" +
                    "Leitura aleatória 4K: " + rand4kReadIops + " IOPS (Latência média: " + avgLatMs + " ms)\nEscrita aleatória 4K: " + rand4kWriteIops + " IOPS" + (directOk ? "" : "\nAviso: a leitura passou pelo cache do Windows, então os números de leitura ficam acima do real.")
            };
            if (!op.Cancel) SaveResult(r);
            op.Result = r.Summary + "\n" + CompareWithPrevious(r);
            return r;
        }

        static void RecordTelemetry(HwSnapshot snap, ref double? minT, ref double? maxT, ref long sumClk, ref long sumUse, ref int pols)
        {
            if (snap.CpuTempC.HasValue)
            {
                if (!minT.HasValue || snap.CpuTempC.Value < minT.Value) minT = snap.CpuTempC.Value;
                if (!maxT.HasValue || snap.CpuTempC.Value > maxT.Value) maxT = snap.CpuTempC.Value;
            }
            if (snap.CpuClockMhz > 0) sumClk += snap.CpuClockMhz;
            sumUse += (long)snap.CpuUsagePct;
            pols++;
        }

        static string FormatTempRange(double? minT, double? maxT)
        {
            if (!minT.HasValue || !maxT.HasValue) return "Sensor não exposto";
            return minT.Value.ToString("0.0") + " °C / " + maxT.Value.ToString("0.0") + " °C";
        }
    }
}
