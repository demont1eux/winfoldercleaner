using System;

namespace WinFolderCleanerApp
{
    // Suavização exponencial leve dos percentuais de uso (CPU, GPU, threads). Os contadores do Windows medem "o que aconteceu desde a leitura
    // anterior"; num ciclo curto isso dá degraus (8% -> 30% -> 12%) sem que a carga tenha mudado de verdade. A média exponencial tira o degrau
    // e continua reagindo na hora a subidas reais (a primeira leitura passa direto). Nível 0 = valores crus, sem suavizar.
    public class Smoother
    {
        double? val;
        public static double AlphaFor(int level, int refreshMs)
        {
            double a250 = level <= 0 ? 1.0 : (level == 1 ? 0.65 : 0.40);   // peso da leitura nova num ciclo de 250 ms
            if (a250 >= 1.0) return 1.0;
            return 1.0 - Math.Pow(1.0 - a250, Math.Max(50, refreshMs) / 250.0);   // mesma "memória" em qualquer intervalo
        }
        public double Next(double x, double alpha)
        {
            if (!val.HasValue || alpha >= 1.0) { val = x; return x; }
            val = val.Value + alpha * (x - val.Value);
            return val.Value;
        }
        public void Reset() { val = null; }
    }
}
