using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;

namespace WinFolderCleanerApp
{
    public class SpeedResult
    {
        public double PingMs = -1, JitterMs, DownMbps = -1, UpMbps = -1;
        public int Loss = 0, PingSent = 0;
        public string ServerDown = "", ServerUp = "", Note = "";
        public bool Cancelled;
    }

    // Teste de velocidade: latência (ping), download e upload com várias conexões ao mesmo tempo.
    // Só baixa/envia dados aleatórios de servidores públicos de teste. Nada é gravado no disco e nada é alterado no PC.
    public static class NetTest
    {
        class Srv { public string Name, Down, Up; }
        static readonly Srv[] Servers = new Srv[] {
            new Srv { Name = "Cloudflare", Down = "https://speed.cloudflare.com/__down?bytes=25000000", Up = "https://speed.cloudflare.com/__up" },
            new Srv { Name = "OVH", Down = "https://proof.ovh.net/files/100Mb.dat", Up = "https://speed.cloudflare.com/__up" },
            new Srv { Name = "CacheFly", Down = "https://cachefly.cachefly.net/100mb.test", Up = "https://speed.cloudflare.com/__up" },
        };

        class Counter { public long Bytes; public int Errors; public volatile bool Stop; }

        static void Prepare()
        {
            try
            {
                // TLS 1.2 + TLS 1.3 (12288) quando suportado pelo sistema
                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)(12288 | 3072); }
                catch { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
                ServicePointManager.Expect100Continue = false;
                ServicePointManager.DefaultConnectionLimit = 64;
            }
            catch { }
        }

        static HttpWebRequest Req(string url)
        {
            string u = url + (url.IndexOf('?') >= 0 ? "&" : "?") + "r=" + Guid.NewGuid().ToString("N");
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(u);
            rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) WinFolderCleaner/3.0";
            rq.Timeout = 8000; rq.ReadWriteTimeout = 8000; rq.KeepAlive = true;
            rq.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.BypassCache);
            return rq;
        }

        static void DownWorker(string url, Counter c, DateTime endUtc, Op op)
        {
            byte[] buf = new byte[65536];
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
                catch { if (Interlocked.Increment(ref c.Errors) > 4) return; Thread.Sleep(250); }
            }
        }

        static void UpWorker(string url, Counter c, DateTime endUtc, Op op)
        {
            byte[] data = new byte[1 << 20];
            new Random().NextBytes(data);
            const int Chunks = 6;
            while (DateTime.UtcNow < endUtc && !op.Cancel && !c.Stop)
            {
                HttpWebRequest rq = null;
                try
                {
                    rq = Req(url); rq.Method = "POST"; rq.ContentType = "application/octet-stream";
                    rq.AllowWriteStreamBuffering = false; rq.ContentLength = (long)data.Length * Chunks;
                    using (Stream s = rq.GetRequestStream())
                    {
                        for (int i = 0; i < Chunks; i++)
                        {
                            if (DateTime.UtcNow >= endUtc || op.Cancel || c.Stop) { rq.Abort(); break; }
                            s.Write(data, 0, data.Length);
                            Interlocked.Add(ref c.Bytes, data.Length);
                        }
                    }
                    using (rq.GetResponse()) { }
                }
                catch { if (rq != null) { try { rq.Abort(); } catch { } } if (DateTime.UtcNow >= endUtc || op.Cancel) return; if (Interlocked.Increment(ref c.Errors) > 4) return; Thread.Sleep(250); }
            }
        }

        // roda os trabalhadores e mede a velocidade viva (janela de 1 s). Devolve Mbps estável (ignora o começo lento).
        static double Phase(Op op, Counter c, Action<DateTime> startWorkers, int seconds, double basePct, double spanPct, string label)
        {
            DateTime start = DateTime.UtcNow, end = start.AddSeconds(seconds);
            startWorkers(end);
            List<KeyValuePair<double, long>> hist = new List<KeyValuePair<double, long>>();
            long warmBytes = -1; double warmT = 0; const double Warm = 1.5;
            double instant = 0;
            op.SamplesLabel = label;
            lock (op.Samples) op.Samples.Clear();
            while (DateTime.UtcNow < end && !op.Cancel)
            {
                Thread.Sleep(200);
                double t = (DateTime.UtcNow - start).TotalSeconds; long b = Interlocked.Read(ref c.Bytes);
                hist.Add(new KeyValuePair<double, long>(t, b));
                if (warmBytes < 0 && t >= Warm) { warmBytes = b; warmT = t; }
                KeyValuePair<double, long> past = hist.LastOrDefault(h => h.Key <= t - 1.0);
                double dt = t - past.Key;
                if (dt > 0.2) instant = (b - past.Value) * 8.0 / 1e6 / dt;
                op.Big = instant.ToString(instant >= 100 ? "0" : "0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
                op.AddSample(instant);
                op.Done = (long)(basePct + spanPct * Math.Min(1.0, t / seconds));
                if (t > 5.0 && b == 0) break; // nada chegou: este servidor não responde, tenta o próximo
            }
            c.Stop = true;
            double tEnd = Math.Max(0.1, (DateTime.UtcNow - start).TotalSeconds); long bEnd = Interlocked.Read(ref c.Bytes);
            if (warmBytes >= 0 && tEnd - warmT >= 1.0) return (bEnd - warmBytes) * 8.0 / 1e6 / (tEnd - warmT);
            return bEnd * 8.0 / 1e6 / tEnd;
        }

        static void Ping(Op op, SpeedResult r)
        {
            List<long> ms = new List<long>(); const int N = 10;
            using (Ping p = new Ping())
                for (int i = 0; i < N && !op.Cancel; i++)
                {
                    r.PingSent++;
                    try { PingReply pr = p.Send("1.1.1.1", 1500); if (pr.Status == IPStatus.Success) ms.Add(pr.RoundtripTime); } catch { }
                    if (ms.Count > 0) { op.Big = ms.Average().ToString("0"); }
                    op.Done = (long)(10.0 * (i + 1) / N);
                    Thread.Sleep(120);
                }
            r.Loss = r.PingSent == 0 ? 0 : (r.PingSent - ms.Count) * 100 / r.PingSent;
            if (ms.Count == 0) return;
            r.PingMs = ms.Average();
            r.JitterMs = ms.Count < 2 ? 0 : Enumerable.Range(1, ms.Count - 1).Average(i => Math.Abs((double)(ms[i] - ms[i - 1])));
        }

        public static SpeedResult Run(Op op)
        {
            Prepare();
            SpeedResult r = new SpeedResult();
            op.Total = 100; op.Done = 0; op.Bytes = false; op.ShowStats = false; op.Detail = "";

            op.Detail = "Etapa 1 de 3"; op.Step = "Medindo a latência (tempo de resposta)"; op.Big = ""; op.BigLabel = "ms de latência"; op.Big = "—"; op.Current = "ping em 1.1.1.1";
            Ping(op, r);
            if (op.Cancel) { r.Cancelled = true; return r; }

            // download
            op.Detail = "Etapa 2 de 3"; op.Step = "Testando o download"; op.BigLabel = "Mbps  ·  baixando"; op.Big = "0";
            foreach (Srv sv in Servers)
            {
                op.Current = "servidor " + sv.Name;
                Counter c = new Counter();
                double mbps = Phase(op, c, delegate(DateTime end) { for (int i = 0; i < 4; i++) { Thread t = new Thread(delegate() { DownWorker(sv.Down, c, end, op); }); t.IsBackground = true; t.Start(); } }, 8, 10, 45, "download (Mbps)");
                if (op.Cancel) { r.Cancelled = true; return r; }
                if (Interlocked.Read(ref c.Bytes) > 100000) { r.DownMbps = mbps; r.ServerDown = sv.Name; break; }
            }
            if (r.DownMbps < 0) { r.Note = "Não consegui falar com os servidores de teste (firewall, VPN ou sem internet). "; op.Done = 100; return r; }

            // upload
            op.Detail = "Etapa 3 de 3"; op.Step = "Testando o upload"; op.BigLabel = "Mbps  ·  enviando"; op.Big = "0";
            op.Done = 55;
            foreach (Srv sv in Servers)
            {
                op.Current = "servidor " + sv.Name;
                Counter c = new Counter();
                double mbps = Phase(op, c, delegate(DateTime end) { for (int i = 0; i < 3; i++) { Thread t = new Thread(delegate() { UpWorker(sv.Up, c, end, op); }); t.IsBackground = true; t.Start(); } }, 6, 55, 45, "upload (Mbps)");
                if (op.Cancel) { r.Cancelled = true; return r; }
                if (Interlocked.Read(ref c.Bytes) > 100000) { r.UpMbps = mbps; r.ServerUp = sv.Name; break; }
            }
            if (r.UpMbps < 0 && r.DownMbps >= 0) r.Note += "O upload não respondeu (alguns servidores bloqueiam envio). ";
            op.Done = 100; op.Current = "";
            return r;
        }
    }
}
