using System;
using System.IO;
using System.IO.MemoryMappedFiles;

namespace WinFolderCleanerApp
{
    // FPS pelo RivaTuner Statistics Server, a mesma fonte do MSI Afterburner. O RTSS injeta no jogo e funciona também em Vulkan/OpenGL e em tela
    // cheia exclusiva, sem precisar de administrador aqui. Só lê a memória compartilhada dele (somente leitura); sem RTSS aberto não há leitura.
    // Layout (RTSS_SHARED_MEMORY, versão >= 2.0): cabeçalho com assinatura, versão, tamanho/offset/quantidade das entradas de aplicativo;
    // cada entrada: pid (0), nome (4..263), flags (264), time0 (268), time1 (272), frames (276) e tempo de quadro em µs (280).
    public static class RtssFps
    {
        const uint SigA = 0x52545353, SigB = 0x53535452;

        public static FpsReading Parse(byte[] mem, uint foregroundPid, uint nowTick)
        {
            FpsReading none = new FpsReading();
            if (mem == null || mem.Length < 36) return none;
            uint sig = BitConverter.ToUInt32(mem, 0), ver = BitConverter.ToUInt32(mem, 4);
            if ((sig != SigA && sig != SigB) || ver < 0x00020000) return none;
            uint entrySize = BitConverter.ToUInt32(mem, 8), off = BitConverter.ToUInt32(mem, 12), count = BitConverter.ToUInt32(mem, 16);
            if (entrySize < 284 || count == 0 || count > 512) return none;

            FpsReading best = null; FpsReading fg = null;
            for (uint i = 0; i < count; i++)
            {
                long b = (long)off + (long)i * entrySize;
                if (b + 284 > mem.Length) break;
                int o = (int)b;
                uint pid = BitConverter.ToUInt32(mem, o);
                if (pid == 0) continue;
                uint t0 = BitConverter.ToUInt32(mem, o + 268), t1 = BitConverter.ToUInt32(mem, o + 272), frames = BitConverter.ToUInt32(mem, o + 276);
                if (t1 <= t0 || frames == 0) continue;
                if (unchecked(nowTick - t1) > 2500) continue;          // entrada parada: o jogo fechou ou perdeu o foco de renderização
                double fps = 1000.0 * frames / (t1 - t0);
                if (fps < 1 || fps > 5000) continue;
                int end = 4; while (end < 264 && mem[o + end] != 0) end++;
                string path = System.Text.Encoding.Default.GetString(mem, o + 4, end - 4), name = "";
                int cut = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
                name = cut >= 0 ? path.Substring(cut + 1) : path;
                int dot = name.LastIndexOf('.'); if (dot > 0) name = name.Substring(0, dot);
                FpsReading r = new FpsReading { Valid = true, Fps = fps, AvgFrameMs = 1000.0 / fps, Frames = (int)frames, Process = name };
                if (pid == foregroundPid) fg = r;
                if (best == null || r.Fps > best.Fps) best = r;
            }
            return fg ?? best ?? none;
        }

        public static FpsReading Read()
        {
            if (!Ctx.IsWindows) return new FpsReading();
            try
            {
                using (MemoryMappedFile f = MemoryMappedFile.OpenExisting("RTSSSharedMemoryV2", MemoryMappedFileRights.Read))
                using (MemoryMappedViewAccessor v = f.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    int n = (int)Math.Min(v.Capacity, 1 << 20);
                    byte[] buf = new byte[n];
                    v.ReadArray(0, buf, 0, n);
                    return Parse(buf, FpsMonitor.ForegroundPid(), (uint)Environment.TickCount);
                }
            }
            catch { return new FpsReading(); }   // RTSS fechado: sem memória compartilhada
        }
    }
}
