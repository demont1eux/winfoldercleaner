using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace WinFolderCleanerApp
{
    // Escolha do processo medido (lógica pura, testada): prefere a janela em primeiro plano; se ela não estiver
    // apresentando quadros, usa o processo que mais apresenta, ignorando o compositor (dwm), o shell e o próprio programa.
    public static class FpsSelector
    {
        static readonly HashSet<string> Ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "dwm", "explorer", "winlogon", "csrss", "searchhost", "startmenuexperiencehost", "shellexperiencehost", "textinputhost", "applicationframehost", "wfc-hud", "winfoldercleaner" };

        public static bool IsIgnored(string processName) { return processName != null && Ignored.Contains(processName); }

        public class Candidate { public uint Pid; public string Name = ""; public double Fps; }

        public static Candidate Pick(uint foregroundPid, IList<Candidate> cands)
        {
            Candidate fg = null, best = null;
            foreach (Candidate c in cands)
            {
                if (IsIgnored(c.Name)) continue;
                if (c.Pid == foregroundPid && c.Fps >= 1.0) fg = c;
                if (c.Fps >= 5.0 && (best == null || c.Fps > best.Fps)) best = c;
            }
            return fg ?? best;
        }
    }

    // FPS REAL, medido por ETW (Event Tracing for Windows): conta as chamadas Present() do DXGI (D3D10/11/12) e D3D9 por processo,
    // o mesmo princípio do PresentMon. Não injeta DLL nem toca no processo do jogo (seguro com anti-cheat).
    // Requisitos: Windows 10+, e privilégio de administrador (ou grupo "Usuários do Log de Desempenho").
    // Limitação conhecida: jogos Vulkan/OpenGL em tela cheia exclusiva que não passam pelo DXGI não geram esses eventos.
    // Quando não há fonte de dados, a leitura é inválida e o HUD mostra "N/D" — nunca um número estimado.
    public static class FpsMonitor
    {
        static readonly Guid DxgiProvider = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        static readonly Guid D3D9Provider = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        const ushort DxgiPresentStart = 42, D3D9PresentStart = 1;
        const string SessionName = "WinFolderCleaner-FPS";

        [StructLayout(LayoutKind.Sequential)]
        struct WNODE_HEADER
        {
            public uint BufferSize, ProviderId; public ulong HistoricalContext; public long TimeStamp; public Guid Guid; public uint ClientContext, Flags;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize, MinimumBuffers, MaximumBuffers, MaximumFileSize, LogFileMode, FlushTimer, EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers, FreeBuffers, EventsLost, BuffersWritten, LogBuffersLost, RealTimeBuffersLost;
            public IntPtr LoggerThreadId; public uint LogFileNameOffset, LoggerNameOffset;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE_LOGFILE
        {
            public IntPtr LogFileName, LoggerName; public long CurrentTime; public uint BuffersRead, ProcessTraceMode;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 88)] public byte[] CurrentEvent;      // EVENT_TRACE
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 280)] public byte[] LogfileHeader;     // TRACE_LOGFILE_HEADER (x64)
            public IntPtr BufferCallback; public uint BufferSize, Filled, EventsLost;
            public IntPtr EventRecordCallback; public uint IsKernelTrace; public IntPtr Context;
        }
        delegate void EventRecordCallback(IntPtr eventRecord);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint StartTraceW(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint ControlTraceW(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint controlCode, byte level, ulong matchAny, ulong matchAll, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILE logfile);
        [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        const uint STOP = 1, ENABLE = 1;
        const ulong INVALID_HANDLE = 0xFFFFFFFFFFFFFFFFUL;

        static readonly object lk = new object();
        // por processo e por swapchain: overlays (Discord, Steam, NVIDIA) apresentam a própria swapchain dentro do jogo e somavam quadros falsos
        static readonly Dictionary<uint, Dictionary<ulong, FrameStats>> perPid = new Dictionary<uint, Dictionary<ulong, FrameStats>>();
        static readonly Dictionary<uint, string> names = new Dictionary<uint, string>();
        static EventRecordCallback callback;           // referência estática: o GC não pode coletar o delegate
        static ulong session, trace;
        static IntPtr nameBuf;
        static readonly uint selfPid = (uint)Process.GetCurrentProcess().Id;
        static Thread worker;
        static volatile bool running;
        static string error = "";
        static double lastCleanup;

        public static bool Running { get { return running; } }
        public static string Error { get { return error; } }

        // Confere o tamanho das estruturas nativas (x64) — usado pelos testes automatizados.
        public static string SelfCheck()
        {
            int a = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES)), b = Marshal.SizeOf(typeof(EVENT_TRACE_LOGFILE)), c = Marshal.SizeOf(typeof(WNODE_HEADER));
            if (IntPtr.Size != 8) return "ok (plataforma de 32 bits: não verificado)";
            if (c != 48) return "WNODE_HEADER=" + c + " (esperado 48)";
            if (a != 120) return "EVENT_TRACE_PROPERTIES=" + a + " (esperado 120)";
            if (b != 448) return "EVENT_TRACE_LOGFILE=" + b + " (esperado 448)";
            return "ok";
        }

        static IntPtr NewProps(out int total)
        {
            int baseSz = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
            total = baseSz + 1024;
            IntPtr p = Marshal.AllocHGlobal(total);
            for (int i = 0; i < total; i += 8) Marshal.WriteInt64(p, i, 0);
            EVENT_TRACE_PROPERTIES pr = new EVENT_TRACE_PROPERTIES();
            pr.Wnode.BufferSize = (uint)total;
            pr.Wnode.Flags = 0x00020000;      // WNODE_FLAG_TRACED_GUID
            pr.Wnode.ClientContext = 1;       // timestamps em QPC (mesma base do Stopwatch)
            pr.Wnode.Guid = Guid.NewGuid();
            pr.LogFileMode = 0x00000100;      // EVENT_TRACE_REAL_TIME_MODE
            pr.BufferSize = 64; pr.MinimumBuffers = 4; pr.MaximumBuffers = 64; pr.FlushTimer = 1;
            pr.LoggerNameOffset = (uint)baseSz;
            Marshal.StructureToPtr(pr, p, false);
            return p;
        }

        public static string Start()
        {
            lock (lk)
            {
                if (running) return null;
                if (!Ctx.IsWindows) { error = "FPS real só está disponível no Windows."; return error; }
                IntPtr props = IntPtr.Zero;
                try
                {
                    int total;
                    props = NewProps(out total);
                    uint rc = StartTraceW(out session, SessionName, props);
                    if (rc == 183) // sessão de uma execução anterior que não foi encerrada
                    {
                        int t2; IntPtr p2 = NewProps(out t2);
                        ControlTraceW(0, SessionName, p2, STOP);
                        Marshal.FreeHGlobal(p2);
                        Marshal.FreeHGlobal(props); props = NewProps(out total);
                        rc = StartTraceW(out session, SessionName, props);
                    }
                    if (rc == 5) { error = "Sem permissão para medir FPS: abra o HUD como administrador."; return error; }
                    if (rc != 0) { error = "Não foi possível iniciar a sessão ETW (erro " + rc + ")."; return error; }

                    Guid g1 = DxgiProvider, g2 = D3D9Provider;
                    uint e1 = EnableTraceEx2(session, ref g1, ENABLE, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
                    uint e2 = EnableTraceEx2(session, ref g2, ENABLE, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
                    if (e1 != 0 && e2 != 0) { StopSession(); error = "Não foi possível habilitar os eventos de Present (DXGI erro " + e1 + ", D3D9 erro " + e2 + ")."; return error; }

                    callback = OnEvent;
                    nameBuf = Marshal.StringToHGlobalUni(SessionName);
                    EVENT_TRACE_LOGFILE lf = new EVENT_TRACE_LOGFILE();
                    lf.CurrentEvent = new byte[88]; lf.LogfileHeader = new byte[280];
                    lf.LoggerName = nameBuf;
                    lf.ProcessTraceMode = 0x00000100 | 0x00001000 | 0x10000000; // REAL_TIME | RAW_TIMESTAMP | EVENT_RECORD
                    lf.EventRecordCallback = Marshal.GetFunctionPointerForDelegate(callback);
                    trace = OpenTraceW(ref lf);
                    if (trace == INVALID_HANDLE) { StopSession(); error = "Não foi possível abrir a sessão ETW para leitura."; return error; }

                    running = true; error = "";
                    ulong h = trace;
                    worker = new Thread(delegate ()
                    {
                        try { ProcessTrace(new ulong[] { h }, 1, IntPtr.Zero, IntPtr.Zero); }
                        catch (Exception ex) { Crash.Log("FPS", "ProcessTrace", ex); }
                        running = false;
                    }) { IsBackground = true, Name = "WFC-ETW-FPS" };
                    worker.Start();
                    return null;
                }
                catch (Exception ex) { Crash.Log("FPS", "Start", ex); error = "Falha ao iniciar a medição de FPS: " + ex.Message; try { StopSession(); } catch { } return error; }
                finally { if (props != IntPtr.Zero) Marshal.FreeHGlobal(props); }
            }
        }

        static void StopSession()
        {
            try
            {
                int total; IntPtr p = NewProps(out total);
                ControlTraceW(session, null, p, STOP);
                Marshal.FreeHGlobal(p);
            }
            catch { }
            session = 0;
        }

        public static void Stop()
        {
            lock (lk)
            {
                if (!running && session == 0) return;
                running = false;
                StopSession();
                try { if (trace != 0 && trace != INVALID_HANDLE) CloseTrace(trace); } catch { }
                trace = 0;
                if (nameBuf != IntPtr.Zero) { Marshal.FreeHGlobal(nameBuf); nameBuf = IntPtr.Zero; }
                lock (perPid) { perPid.Clear(); }
            }
        }

        static void OnEvent(IntPtr rec)
        {
            try
            {
                ushort id = (ushort)Marshal.ReadInt16(rec, 40);
                if (id != DxgiPresentStart && id != D3D9PresentStart) return;
                byte[] gb = new byte[16];
                Marshal.Copy(IntPtr.Add(rec, 24), gb, 0, 16);
                Guid g = new Guid(gb);
                bool hit = (id == DxgiPresentStart && g == DxgiProvider) || (id == D3D9PresentStart && g == D3D9Provider);
                if (!hit) return;
                uint pid = (uint)Marshal.ReadInt32(rec, 12);
                long ts = Marshal.ReadInt64(rec, 16);
                double t = ts / (double)Stopwatch.Frequency;
                ulong chain = 0;   // 1º campo do evento Present = ponteiro da swapchain (EVENT_RECORD: UserDataLength em 86, UserData em 96)
                ushort udLen = (ushort)Marshal.ReadInt16(rec, 86);
                if (udLen >= 8) { IntPtr ud = Marshal.ReadIntPtr(rec, 96); if (ud != IntPtr.Zero) chain = (ulong)Marshal.ReadInt64(ud); }
                FrameStats fs; Dictionary<ulong, FrameStats> chains;
                lock (perPid)
                {
                    if (!perPid.TryGetValue(pid, out chains)) { chains = new Dictionary<ulong, FrameStats>(); perPid[pid] = chains; }
                    if (!chains.TryGetValue(chain, out fs)) { fs = new FrameStats(1.0, 2.0, 2400); chains[chain] = fs; }
                }
                fs.Add(t);
            }
            catch { }
        }

        static string NameOf(uint pid)
        {
            string n;
            lock (names) { if (names.TryGetValue(pid, out n)) return n; }
            try { using (Process p = Process.GetProcessById((int)pid)) n = p.ProcessName; } catch { n = ""; }
            lock (names) { names[pid] = n; }
            return n;
        }

        public static uint ForegroundPid()
        {
            try { uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); return pid; } catch { return 0; }
        }

        // Leitura atual do processo medido. Valid=false quando não há quadros recentes ou a coleta não está ativa.
        public static FpsReading Read(int graphPoints)
        {
            if (!running) return new FpsReading();
            double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            List<FpsSelector.Candidate> cands = new List<FpsSelector.Candidate>();
            Dictionary<uint, FrameStats> copy = new Dictionary<uint, FrameStats>();
            lock (perPid)
            {
                // de cada processo vale a swapchain que mais apresenta quadros (a do jogo); as de overlays ficam de fora
                foreach (KeyValuePair<uint, Dictionary<ulong, FrameStats>> kv in perPid)
                {
                    FrameStats top = null; double topFps = -1;
                    foreach (FrameStats fs in kv.Value.Values) { FpsReading rr = fs.Read(now, 0); double f = rr.Valid ? rr.Fps : 0; if (f > topFps) { topFps = f; top = fs; } }
                    if (top != null) copy[kv.Key] = top;
                }
            }
            foreach (KeyValuePair<uint, FrameStats> kv in copy)
            {
                if (kv.Key == selfPid) continue;
                FpsReading r = kv.Value.Read(now, 0);
                cands.Add(new FpsSelector.Candidate { Pid = kv.Key, Name = NameOf(kv.Key), Fps = r.Valid ? r.Fps : 0 });
            }
            FpsSelector.Candidate pick = FpsSelector.Pick(ForegroundPid(), cands);

            if (now - lastCleanup > 30)
            {
                lastCleanup = now;
                lock (perPid)
                {
                    foreach (uint k in new List<uint>(perPid.Keys))
                    {
                        Dictionary<ulong, FrameStats> ch = perPid[k];
                        foreach (ulong c in new List<ulong>(ch.Keys)) if (now - ch[c].LastTime > 30) ch.Remove(c);
                        if (ch.Count == 0) perPid.Remove(k);
                    }
                }
            }
            if (pick == null) return new FpsReading();
            FpsReading res = copy[pick.Pid].Read(now, graphPoints);
            res.Process = pick.Name;
            return res;
        }
    }
}
