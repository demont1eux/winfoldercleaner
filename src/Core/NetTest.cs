using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace WinFolderCleanerApp
{
    public class SpeedResult
    {
        public double PingMs = -1, PingMinMs = -1, JitterMs, DownMbps = -1, UpMbps = -1;
        public double DownPeakMbps, UpPeakMbps;            // v3.1: melhor janela de 1 s
        public double LoadedPingDownMs = -1, LoadedPingUpMs = -1; // v3.1: latência com a linha ocupada (bufferbloat)
        public int Loss = 0, PingSent = 0, DownConnections, UpConnections;
        public string ServerDown = "", ServerUp = "", Note = "", PingHost = "", PingMethod = "";
        public bool Cancelled;

        // Diferença entre a latência com a linha cheia e a latência parada. Quanto maior, mais o jogo/chamada trava durante um download.
        public double BloatMs
        {
            get
            {
                double worst = Math.Max(LoadedPingDownMs, LoadedPingUpMs);
                if (worst < 0 || PingMs < 0) return -1;
                return Math.Max(0, worst - PingMs);
            }
        }
        public string BloatGrade
        {
            get
            {
                double b = BloatMs; if (b < 0) return "";
                if (b < 15) return "A"; if (b < 40) return "B"; if (b < 90) return "C"; if (b < 200) return "D"; return "F";
            }
        }
    }

    public class SpeedRecord
    {
        public string When = "", Server = "";
        public double Down, Up, Ping, Jitter, Bloat;
        public int Loss;
    }

    // Histórico dos últimos testes (arquivo pequeno), para comparar com o teste anterior.
    public static class SpeedHistory
    {
        const int Max = 40;
        static readonly object sync = new object();
        static string FilePath() { return AppPaths.File("speed-history.json"); }

        public static List<SpeedRecord> All()
        {
            lock (sync)
            {
                try
                {
                    string f = FilePath();
                    if (!File.Exists(f)) return new List<SpeedRecord>();
                    return new JavaScriptSerializer().Deserialize<List<SpeedRecord>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<SpeedRecord>();
                }
                catch { return new List<SpeedRecord>(); }
            }
        }

        public static SpeedRecord Last() { List<SpeedRecord> l = All(); return l.Count > 0 ? l[0] : null; }

        public static void Add(SpeedResult r)
        {
            if (r == null || r.Cancelled || r.DownMbps < 0) return;
            lock (sync)
            {
                try
                {
                    List<SpeedRecord> l = All();
                    l.Insert(0, new SpeedRecord { When = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Server = r.ServerDown, Down = Math.Round(r.DownMbps, 1), Up = Math.Round(Math.Max(0, r.UpMbps), 1),
                        Ping = Math.Round(Math.Max(0, r.PingMs), 1), Jitter = Math.Round(r.JitterMs, 1), Loss = r.Loss, Bloat = Math.Round(Math.Max(0, r.BloatMs), 0) });
                    if (l.Count > Max) l = l.Take(Max).ToList();
                    string f = FilePath(); Directory.CreateDirectory(Path.GetDirectoryName(f));
                    File.WriteAllText(f, new JavaScriptSerializer().Serialize(l), Encoding.UTF8);
                }
                catch (Exception ex) { Crash.Log("Rede", "SpeedHistory", ex); }
            }
        }
    }

    // Teste de velocidade v3.1: latência (ICMP com plano B por TCP), download e upload com conexões em paralelo que crescem sozinhas,
    // latência sob carga (bufferbloat) e resultado estável (descarta o início lento e os picos). Só baixa/envia dados aleatórios de
    // servidores públicos de teste. Nada é gravado no disco (além do histórico dos resultados) e nada é alterado no PC.
    public static class NetTest
    {
        class Srv { public string Name, Down, Up; }
        static readonly Srv[] Servers = new Srv[] {
            new Srv { Name = "Cloudflare", Down = "https://speed.cloudflare.com/__down?bytes=25000000", Up = "https://speed.cloudflare.com/__up" },
            new Srv { Name = "OVH", Down = "https://proof.ovh.net/files/100Mb.dat", Up = "https://speed.cloudflare.com/__up" },
            new Srv { Name = "CacheFly", Down = "https://cachefly.cachefly.net/100mb.test", Up = "https://speed.cloudflare.com/__up" },
        };
        static readonly string[] PingHosts = { "1.1.1.1", "8.8.8.8", "9.9.9.9" };

        const int DownSeconds = 10, UpSeconds = 8;
        const int DownStart = 4, DownMax = 16, UpStart = 3, UpMax = 8;

        class Counter { public long Bytes; public int Errors; public volatile bool Stop; public int Workers; }

        static void Prepare()
        {
            try
            {
                // TLS 1.2 + TLS 1.3 (12288) quando suportado pelo sistema
                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)(12288 | 3072); }
                catch { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
                ServicePointManager.Expect100Continue = false;
                ServicePointManager.UseNagleAlgorithm = false;
                ServicePointManager.DefaultConnectionLimit = 64;
            }
            catch { }
        }

        static HttpWebRequest Req(string url)
        {
            string u = url + (url.IndexOf('?') >= 0 ? "&" : "?") + "r=" + Guid.NewGuid().ToString("N");
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(u);
            rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) WinFolderCleaner/3.1";
            rq.Timeout = 8000; rq.ReadWriteTimeout = 8000; rq.KeepAlive = true; rq.Proxy = WebRequest.DefaultWebProxy;
            rq.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.BypassCache);
            return rq;
        }

        static void DownWorker(string url, Counter c, DateTime endUtc, Op op)
        {
            byte[] buf = new byte[131072];
            Interlocked.Increment(ref c.Workers);
            try
            {
                while (DateTime.UtcNow < endUtc && !op.Cancel && !c.Stop)
                {
                    try
                    {
                        using (WebResponse rs = Req(url).GetResponse())
                        using (Stream st = rs.GetResponseStream())
                        {
                            int n;
                            while (DateTime.UtcNow < endUtc && !op.Cancel && !c.Stop && (n = st.Read(buf, 0, buf.Length)) > 0) Interlocked.Add(ref c.Bytes, n);
                        }
                    }
                    catch { if (Interlocked.Increment(ref c.Errors) > 6) return; Thread.Sleep(200); }
                }
            }
            finally { Interlocked.Decrement(ref c.Workers); }
        }

        // O upload só conta o que o servidor confirmou (resposta da requisição). Contar o que foi escrito no soquete inflava o resultado,
        // porque o Windows guarda centenas de KB no buffer de envio antes de realmente transmitir.
        static void UpWorker(string url, Counter c, DateTime endUtc, Op op)
        {
            int chunk = 512 * 1024;
            byte[] data = new byte[8 << 20];
            new Random(Environment.TickCount ^ Thread.CurrentThread.ManagedThreadId).NextBytes(data);
            Interlocked.Increment(ref c.Workers);
            try
            {
                while (DateTime.UtcNow < endUtc && !op.Cancel && !c.Stop)
                {
                    HttpWebRequest rq = null;
                    try
                    {
                        DateTime t0 = DateTime.UtcNow;
                        rq = Req(url); rq.Method = "POST"; rq.ContentType = "application/octet-stream";
                        rq.AllowWriteStreamBuffering = false; rq.ContentLength = chunk;
                        using (Stream s = rq.GetRequestStream()) s.Write(data, 0, chunk);
                        using (rq.GetResponse()) { }
                        Interlocked.Add(ref c.Bytes, chunk);
                        double took = (DateTime.UtcNow - t0).TotalSeconds;
                        if (took < 0.6 && chunk < data.Length) chunk = Math.Min(data.Length, chunk * 2);      // linha rápida: pacotes maiores
                        else if (took > 2.5 && chunk > 256 * 1024) chunk = chunk / 2;                          // linha lenta: pacotes menores
                    }
                    catch
                    {
                        if (rq != null) { try { rq.Abort(); } catch { } }
                        if (DateTime.UtcNow >= endUtc || op.Cancel) return;
                        if (Interlocked.Increment(ref c.Errors) > 6) return;
                        Thread.Sleep(200);
                    }
                }
            }
            finally { Interlocked.Decrement(ref c.Workers); }
        }

        // Mede a latência enquanto a linha está cheia (bufferbloat). Roda numa thread própria até c.Stop.
        class LoadedProbe
        {
            readonly List<long> ms = new List<long>();
            readonly string host, method; Thread th; volatile bool stop;
            public LoadedProbe(string h, string m) { host = h; method = m; }
            public void Start()
            {
                th = new Thread(delegate()
                {
                    Thread.Sleep(1500);   // deixa a linha encher antes de medir
                    using (Ping p = new Ping())
                        while (!stop)
                        {
                            long v = Sample(p, host, method, 1200);
                            if (v >= 0) lock (ms) ms.Add(v);
                            Thread.Sleep(250);
                        }
                });
                th.IsBackground = true; th.Start();
            }
            public double Stop()
            {
                stop = true;
                try { if (th != null) th.Join(1500); } catch { }
                lock (ms) { if (ms.Count < 3) return -1; List<long> s = ms.OrderBy(x => x).ToList(); return s[(int)(s.Count * 0.75)]; } // percentil 75: pega o que o usuário sente, ignora um pico solto
            }
        }

        static long Sample(Ping p, string host, string method, int timeoutMs)
        {
            try
            {
                if (method == "TCP")
                {
                    DateTime t0 = DateTime.UtcNow;
                    using (TcpClient tc = new TcpClient())
                    {
                        IAsyncResult ar = tc.BeginConnect(host, 443, null, null);
                        if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return -1;
                        tc.EndConnect(ar);
                    }
                    return (long)Math.Round((DateTime.UtcNow - t0).TotalMilliseconds);
                }
                PingReply pr = p.Send(host, timeoutMs);
                return pr.Status == IPStatus.Success ? pr.RoundtripTime : -1;
            }
            catch { return -1; }
        }

        // Estatística: descarta o começo lento (TCP slow start) e usa as fatias do meio, no estilo dos testes comerciais:
        // joga fora as 30% mais lentas e as 10% mais rápidas e faz a média do resto.
        public static double Robust(List<double> slices)
        {
            if (slices == null || slices.Count == 0) return 0;
            if (slices.Count < 5) return slices.Average();
            List<double> s = slices.OrderBy(x => x).ToList();
            int lo = (int)Math.Floor(s.Count * 0.30), hi = s.Count - (int)Math.Floor(s.Count * 0.10);
            if (hi - lo < 1) { lo = 0; hi = s.Count; }
            double sum = 0; for (int i = lo; i < hi; i++) sum += s[i];
            return sum / (hi - lo);
        }

        // Roda os trabalhadores, aumenta as conexões enquanto a velocidade ainda sobe e mede em fatias de 250 ms.
        static double Phase(Op op, Counter c, Action<DateTime> startOne, int startN, int maxN, int seconds, double basePct, double spanPct, string label, out double peakMbps, out int conns)
        {
            DateTime start = DateTime.UtcNow, end = start.AddSeconds(seconds);
            for (int i = 0; i < startN; i++) startOne(end);
            int launched = startN;
            const double Warm = 2.0;
            List<KeyValuePair<double, long>> hist = new List<KeyValuePair<double, long>>();
            List<double> slices = new List<double>(); long lastB = 0; double lastT = 0;
            double instant = 0, prevSecRate = 0, nextRamp = 1.2; peakMbps = 0;
            op.SamplesLabel = label;
            lock (op.Samples) op.Samples.Clear();
            while (DateTime.UtcNow < end && !op.Cancel)
            {
                Thread.Sleep(125);
                double t = (DateTime.UtcNow - start).TotalSeconds; long b = Interlocked.Read(ref c.Bytes);
                hist.Add(new KeyValuePair<double, long>(t, b));
                if (t - lastT >= 0.25)
                {
                    if (t >= Warm) slices.Add((b - lastB) * 8.0 / 1e6 / (t - lastT));
                    lastB = b; lastT = t;
                }
                KeyValuePair<double, long> past = hist.LastOrDefault(h => h.Key <= t - 1.0);
                double dt = t - past.Key;
                if (dt > 0.2) instant = (b - past.Value) * 8.0 / 1e6 / dt;
                if (t >= Warm && instant > peakMbps) peakMbps = instant;
                op.Big = instant.ToString(instant >= 100 ? "0" : "0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
                op.AddSample(instant);
                op.Done = (long)(basePct + spanPct * Math.Min(1.0, t / seconds));
                // linha ainda subindo? coloca mais conexões (ajuda em fibra/gigabit, onde 4 conexões não enchem o link)
                if (t >= nextRamp && t < seconds * 0.55 && launched < maxN)
                {
                    if (prevSecRate <= 0 || instant > prevSecRate * 1.12) { int add = Math.Min(maxN - launched, instant > 300 ? 4 : 2); for (int i = 0; i < add; i++) startOne(end); launched += add; }
                    prevSecRate = instant; nextRamp += 1.0;
                }
                if (t > 5.0 && b == 0) break; // nada chegou: este servidor não responde, tenta o próximo
            }
            c.Stop = true;
            conns = launched;
            double tEnd = Math.Max(0.1, (DateTime.UtcNow - start).TotalSeconds); long bEnd = Interlocked.Read(ref c.Bytes);
            if (slices.Count >= 5) return Robust(slices);
            return bEnd * 8.0 / 1e6 / tEnd;
        }

        static void Ping(Op op, SpeedResult r)
        {
            const int N = 14;
            foreach (string host in PingHosts)
            {
                if (op.Cancel) return;
                List<long> ms = new List<long>(); int sent = 0;
                op.Current = "ping em " + host;
                using (Ping p = new Ping())
                    for (int i = 0; i < N && !op.Cancel; i++)
                    {
                        sent++;
                        long v = Sample(p, host, "ICMP", 1500);
                        if (v >= 0) ms.Add(v);
                        if (ms.Count > 0) op.Big = ms.Average().ToString("0");
                        op.Done = (long)(8.0 * (i + 1) / N);
                        if (i == 3 && ms.Count == 0) break;   // este alvo não responde a ping: troca
                        Thread.Sleep(90);
                    }
                if (ms.Count > 0) { Fill(r, ms, sent, host, "ICMP"); return; }
            }
            // plano B: a rede bloqueia ping (comum em Wi-Fi público e empresas). Mede o tempo de abrir uma conexão TCP, que é a latência real de ida e volta.
            List<long> tcp = new List<long>(); int ts = 0;
            op.Current = "latência TCP em speed.cloudflare.com";
            for (int i = 0; i < 10 && !op.Cancel; i++)
            {
                ts++; long v = Sample(null, "speed.cloudflare.com", "TCP", 2000);
                if (v >= 0) tcp.Add(v);
                if (tcp.Count > 0) op.Big = tcp.Average().ToString("0");
                op.Done = (long)(8.0 * (i + 1) / 10);
                Thread.Sleep(90);
            }
            r.PingSent = ts; r.Loss = ts == 0 ? 0 : (ts - tcp.Count) * 100 / ts;
            if (tcp.Count > 0) Fill(r, tcp, ts, "speed.cloudflare.com", "TCP");
        }

        static void Fill(SpeedResult r, List<long> ms, int sent, string host, string method)
        {
            List<long> use = ms.Count > 4 ? ms.Skip(1).ToList() : ms;   // a primeira resposta costuma ser mais lenta (resolução de rota)
            List<long> sorted = use.OrderBy(x => x).ToList();
            r.PingSent = sent; r.Loss = sent == 0 ? 0 : (sent - ms.Count) * 100 / sent;
            r.PingHost = host; r.PingMethod = method;
            r.PingMs = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2.0;   // mediana: não deixa um pico estragar o número
            r.PingMinMs = sorted[0];
            r.JitterMs = use.Count < 2 ? 0 : Enumerable.Range(1, use.Count - 1).Average(i => Math.Abs((double)(use[i] - use[i - 1])));
        }

        public static SpeedResult Run(Op op)
        {
            Prepare();
            SpeedResult r = new SpeedResult();
            op.Total = 100; op.Done = 0; op.Bytes = false; op.ShowStats = false; op.Detail = "";

            op.Detail = "Etapa 1 de 3"; op.Step = "Medindo a latência (tempo de resposta)"; op.BigLabel = "ms de latência"; op.Big = "—"; op.Current = "ping";
            Ping(op, r);
            if (op.Cancel) { r.Cancelled = true; return r; }
            string probeHost = r.PingHost != "" ? r.PingHost : "1.1.1.1", probeMethod = r.PingMethod != "" ? r.PingMethod : "ICMP";

            // download
            op.Detail = "Etapa 2 de 3"; op.Step = "Testando o download"; op.BigLabel = "Mbps  ·  baixando"; op.Big = "0";
            foreach (Srv sv in Servers)
            {
                op.Current = "servidor " + sv.Name;
                Counter c = new Counter(); LoadedProbe probe = new LoadedProbe(probeHost, probeMethod); probe.Start();
                double peak; int conns;
                double mbps = Phase(op, c, delegate(DateTime end) { Thread t = new Thread(delegate() { DownWorker(sv.Down, c, end, op); }); t.IsBackground = true; t.Start(); },
                    DownStart, DownMax, DownSeconds, 8, 47, "download (Mbps)", out peak, out conns);
                double loaded = probe.Stop();
                if (op.Cancel) { r.Cancelled = true; return r; }
                if (Interlocked.Read(ref c.Bytes) > 100000) { r.DownMbps = mbps; r.DownPeakMbps = Math.Max(peak, mbps); r.ServerDown = sv.Name; r.LoadedPingDownMs = loaded; r.DownConnections = conns; break; }
            }
            if (r.DownMbps < 0) { r.Note = "Não consegui falar com os servidores de teste (firewall, VPN ou sem internet). "; op.Done = 100; return r; }

            // upload
            op.Detail = "Etapa 3 de 3"; op.Step = "Testando o upload"; op.BigLabel = "Mbps  ·  enviando"; op.Big = "0";
            op.Done = 55;
            foreach (Srv sv in Servers)
            {
                op.Current = "servidor " + sv.Name;
                Counter c = new Counter(); LoadedProbe probe = new LoadedProbe(probeHost, probeMethod); probe.Start();
                double peak; int conns;
                double mbps = Phase(op, c, delegate(DateTime end) { Thread t = new Thread(delegate() { UpWorker(sv.Up, c, end, op); }); t.IsBackground = true; t.Start(); },
                    UpStart, UpMax, UpSeconds, 55, 45, "upload (Mbps)", out peak, out conns);
                double loaded = probe.Stop();
                if (op.Cancel) { r.Cancelled = true; return r; }
                if (Interlocked.Read(ref c.Bytes) > 100000) { r.UpMbps = mbps; r.UpPeakMbps = Math.Max(peak, mbps); r.ServerUp = sv.Name; r.LoadedPingUpMs = loaded; r.UpConnections = conns; break; }
            }
            if (r.UpMbps < 0 && r.DownMbps >= 0) r.Note += "O upload não respondeu (alguns servidores bloqueiam envio). ";
            if (r.PingMs >= 0 && r.PingMethod == "TCP") r.Note += "A rede bloqueia ping; a latência foi medida abrindo uma conexão TCP. ";
            op.Done = 100; op.Current = "";
            return r;
        }

        // Nota por uso (jogos, chamadas, streaming), a partir de números medidos. Texto curto para a lista.
        public static string Verdict(SpeedResult r)
        {
            if (r == null || r.DownMbps < 0) return "";
            List<string> bad = new List<string>();
            if (r.PingMs > 60 || r.JitterMs > 20 || r.Loss > 1) bad.Add("jogos online");
            if (r.UpMbps >= 0 && r.UpMbps < 3 || r.JitterMs > 30 || r.Loss > 2) bad.Add("chamadas de vídeo");
            if (r.DownMbps < 25) bad.Add("vídeo em 4K");
            if (r.BloatMs > 90) bad.Add("uso com a linha cheia (download aberto)");
            return bad.Count == 0 ? "Ótima para jogos, chamadas e streaming." : "Atenção para: " + string.Join(", ", bad.ToArray()) + ".";
        }
    }
}
