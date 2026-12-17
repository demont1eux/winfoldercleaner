using System;
using System.Collections.Generic;

namespace WinFolderCleanerApp
{
    public class FpsReading
    {
        public bool Valid;            // false = nenhum quadro recente (app parado, minimizado ou sem fonte de dados)
        public double Fps;            // quadros por segundo na janela
        public double AvgFrameMs;     // tempo médio entre quadros
        public double MaxFrameMs;     // pior quadro da janela
        public double Low1PctFps;     // "1% low": FPS equivalente ao percentil 99 do tempo de quadro
        public int Frames;            // quadros na janela
        public string Process = "";   // processo medido
        public double[] RecentFrameMs = new double[0]; // para o gráfico de frame time
    }

    // Estatística de quadros a partir de instantes de Present (em segundos, relógio monotônico).
    // Lógica pura: não depende de Windows, então é coberta por testes automatizados.
    public class FrameStats
    {
        readonly double windowSec, staleSec;
        readonly int maxKeep;
        readonly List<double> times = new List<double>();
        readonly object lk = new object();

        public FrameStats(double windowSec, double staleSec, int maxKeep)
        {
            this.windowSec = windowSec; this.staleSec = staleSec; this.maxKeep = Math.Max(64, maxKeep);
        }

        public void Add(double t)
        {
            lock (lk)
            {
                // eventos chegam em ordem por processo; descarta retrocesso (relógio/lote duplicado)
                if (times.Count > 0 && t <= times[times.Count - 1]) return;
                times.Add(t);
                if (times.Count > maxKeep) times.RemoveRange(0, times.Count - maxKeep);
            }
        }

        public double LastTime { get { lock (lk) return times.Count > 0 ? times[times.Count - 1] : double.NegativeInfinity; } }

        public FpsReading Read(double now, int graphPoints)
        {
            FpsReading r = new FpsReading();
            lock (lk)
            {
                if (times.Count == 0 || now - times[times.Count - 1] > staleSec) return r;
                double from = now - windowSec;
                int first = 0;
                while (first < times.Count && times[first] < from) first++;
                int n = times.Count - first;
                r.Frames = n;
                if (n >= 2)
                {
                    double span = times[times.Count - 1] - times[first];
                    if (span > 0) r.Fps = (n - 1) / span;
                }
                else if (n == 1) { r.Fps = 0; }

                // percentis sobre os últimos quadros (janela maior que a do FPS, para o 1% low ser significativo)
                int lowFrom = Math.Max(1, times.Count - 600);
                List<double> ft = new List<double>();
                for (int i = lowFrom; i < times.Count; i++) ft.Add((times[i] - times[i - 1]) * 1000.0);
                if (ft.Count > 0)
                {
                    List<double> win = new List<double>();
                    for (int i = Math.Max(first, 1); i < times.Count; i++) win.Add((times[i] - times[i - 1]) * 1000.0);
                    if (win.Count > 0)
                    {
                        double sum = 0, mx = 0; foreach (double d in win) { sum += d; if (d > mx) mx = d; }
                        r.AvgFrameMs = sum / win.Count; r.MaxFrameMs = mx;
                    }
                    r.Low1PctFps = Low1Pct(ft);
                    int take = Math.Min(graphPoints, ft.Count);
                    r.RecentFrameMs = ft.GetRange(ft.Count - take, take).ToArray();
                }
                r.Valid = r.Fps > 0;
            }
            return r;
        }

        // FPS equivalente ao 1% mais lento: média do tempo de quadro dos 1% piores quadros (método usado por PresentMon/CapFrameX).
        public static double Low1Pct(List<double> frameMs)
        {
            if (frameMs == null || frameMs.Count == 0) return 0;
            List<double> s = new List<double>(frameMs);
            s.Sort();
            int cnt = Math.Max(1, (int)Math.Ceiling(s.Count * 0.01));
            double sum = 0;
            for (int i = s.Count - cnt; i < s.Count; i++) sum += s[i];
            double avgWorst = sum / cnt;
            return avgWorst > 0 ? 1000.0 / avgWorst : 0;
        }
    }
}
