using System;
using System.Collections.Generic;

namespace WinFolderCleanerApp
{
    // Estatística pura dos benchmarks (testada). Só usa tempos de quadro realmente medidos.
    public class FrameSummary
    {
        public int Frames;
        public double RenderSeconds;   // soma dos tempos de quadro (exclui telemetria e pausas)
        public double AvgFps, Low1PctFps, MinFps, MaxFrameMs, AvgFrameMs;
    }

    public static class BenchMath
    {
        public static FrameSummary Summarize(IList<double> frameMs)
        {
            FrameSummary s = new FrameSummary();
            if (frameMs == null || frameMs.Count == 0) return s;
            double sum = 0, mx = 0;
            foreach (double d in frameMs) { sum += d; if (d > mx) mx = d; }
            s.Frames = frameMs.Count;
            s.RenderSeconds = sum / 1000.0;
            s.AvgFrameMs = sum / frameMs.Count;
            s.AvgFps = sum > 0 ? frameMs.Count / s.RenderSeconds : 0;
            s.MaxFrameMs = mx;
            s.MinFps = mx > 0 ? 1000.0 / mx : 0;
            s.Low1PctFps = FrameStats.Low1Pct(new List<double>(frameMs));
            return s;
        }

        // Se a taxa medida ficou colada na taxa do monitor, o resultado é limitado pelo V-Sync e não mede a GPU.
        public static bool LooksVsyncLimited(double avgFps, int monitorHz)
        {
            if (monitorHz < 24 || avgFps <= 0) return false;
            return Math.Abs(avgFps - monitorHz) / monitorHz <= 0.03;
        }

        public static bool IsSoftwareRenderer(string renderer)
        {
            if (string.IsNullOrEmpty(renderer)) return true;
            string r = renderer.ToLowerInvariant();
            return r.Contains("gdi generic") || r.Contains("llvmpipe") || r.Contains("software") || r.Contains("microsoft basic");
        }

        // Triângulos determinísticos (mesma carga em toda execução => resultados comparáveis). Retorna (x,y) por vértice e RGBA por vértice.
        public static void BuildTriangles(int count, out float[] verts, out float[] colors)
        {
            verts = new float[count * 3 * 2];
            colors = new float[count * 3 * 4];
            uint seed = 12345u;
            Func<float> rnd = delegate { seed = seed * 1664525u + 1013904223u; return (seed >> 8) / (float)(1 << 24); };
            for (int i = 0; i < count; i++)
            {
                float cx = rnd() * 2f - 1f, cy = rnd() * 2f - 1f, rad = 0.06f + rnd() * 0.30f;
                float a0 = rnd() * 6.2832f;
                float r = 0.2f + rnd() * 0.8f, g = 0.2f + rnd() * 0.8f, b = 0.2f + rnd() * 0.8f;
                for (int k = 0; k < 3; k++)
                {
                    double a = a0 + k * 2.0943951;
                    verts[(i * 3 + k) * 2] = cx + (float)Math.Cos(a) * rad;
                    verts[(i * 3 + k) * 2 + 1] = cy + (float)Math.Sin(a) * rad;
                    int c = (i * 3 + k) * 4;
                    colors[c] = r; colors[c + 1] = g; colors[c + 2] = b; colors[c + 3] = 0.18f;   // alfa baixo => overdraw/blending pesado (carga de fill-rate)
                }
            }
        }
    }
}
