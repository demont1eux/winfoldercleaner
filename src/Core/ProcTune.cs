using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinFolderCleanerApp
{
    // v3.5: prioridade de CPU e Modo de Eficiência por processo (o mesmo do Gerenciador de Tarefas do Windows 11).
    // Nada é gravado: vale até o programa fechar. Processos essenciais do Windows nunca são alterados.
    public static class ProcTune
    {
        public static readonly string[] PriorityNames = { "Baixa", "Abaixo do normal", "Normal", "Acima do normal", "Alta" };
        public static readonly ProcessPriorityClass[] PriorityClasses = {
            ProcessPriorityClass.Idle, ProcessPriorityClass.BelowNormal, ProcessPriorityClass.Normal, ProcessPriorityClass.AboveNormal, ProcessPriorityClass.High };

        public static string PriorityNote(int idx)
        {
            switch (idx)
            {
                case 0: return "Só usa a CPU quando nada mais precisa. Bom para atualizadores e programas pesados em segundo plano.";
                case 1: return "Cede a vez aos demais programas.";
                case 3: return "Ganha a vez sobre apps normais. Use em jogos ou renderizações.";
                case 4: return "Prioridade máxima para apps comuns. Se o PC ficar lento, volte para Normal.";
                default: return "Prioridade padrão do Windows.";
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessInformation(IntPtr h, int cls, ref PROCESS_POWER_THROTTLING_STATE state, int size);

        [StructLayout(LayoutKind.Sequential)]
        struct PROCESS_POWER_THROTTLING_STATE { public uint Version, ControlMask, StateMask; }

        // Aplica a prioridade em todas as instâncias de um programa. Devolve quantas mudaram; "falhas" conta as negadas.
        public static int SetPriority(string name, int idx, out int failed)
        {
            int ok = 0; failed = 0;
            if (idx < 0 || idx >= PriorityClasses.Length) return 0;
            foreach (Process p in Process.GetProcessesByName(name))
            {
                try { p.PriorityClass = PriorityClasses[idx]; ok++; }
                catch { failed++; }
                finally { p.Dispose(); }
            }
            return ok;
        }

        // Modo de Eficiência: prioridade baixa + EcoQoS (a CPU roda o processo nos núcleos/clock mais econômicos).
        public static int SetEfficiency(string name, bool on, out int failed)
        {
            int ok = 0; failed = 0;
            foreach (Process p in Process.GetProcessesByName(name))
            {
                try
                {
                    string err = ApplyEco(p.Id, on);
                    if (err != null) { failed++; continue; }
                    p.PriorityClass = on ? ProcessPriorityClass.Idle : ProcessPriorityClass.Normal;
                    ok++;
                }
                catch { failed++; }
                finally { p.Dispose(); }
            }
            return ok;
        }

        static string ApplyEco(int pid, bool on)
        {
            if (!Ctx.IsWindows) return "só funciona no Windows";
            IntPtr h = OpenProcess(0x0200 /*PROCESS_SET_INFORMATION*/, false, pid);
            if (h == IntPtr.Zero) return "acesso negado";
            try
            {
                // ControlMask = 1 (execução) assume o controle; StateMask = 1 liga o EcoQoS. Mask 0/0 devolve o controle ao Windows.
                PROCESS_POWER_THROTTLING_STATE s = new PROCESS_POWER_THROTTLING_STATE { Version = 1, ControlMask = on ? 1u : 0u, StateMask = on ? 1u : 0u };
                if (!SetProcessInformation(h, 4 /*ProcessPowerThrottling*/, ref s, Marshal.SizeOf(typeof(PROCESS_POWER_THROTTLING_STATE)))) return "o Windows recusou (precisa do Windows 10 1709 ou mais novo)";
                return null;
            }
            finally { CloseHandle(h); }
        }
    }
}
