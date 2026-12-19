using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;

namespace WinFolderCleanerApp
{
    public class ConnInfo
    {
        public string Proto = "TCP", Local = "", Remote = "", State = "";
        public int LocalPort, RemotePort, StateCode, Pid;
        public string Process = "", Path = "";
        public bool Essential;
        public bool IsListening { get { return StateCode == 2 || (Proto.StartsWith("UDP") && RemotePort == 0); } }
        public bool IsTcp { get { return Proto.StartsWith("TCP"); } }
        public bool IsV4 { get { return !Proto.EndsWith("6"); } }
        // escuta em todas as interfaces (0.0.0.0 / ::) = alcançável por outros PCs da rede, se o firewall deixar
        public bool OpenToNetwork { get { return IsListening && (Local == "0.0.0.0" || Local == "::" || Local == "[::]"); } }
        public bool LocalOnly { get { return IsListening && (Local == "127.0.0.1" || Local == "::1"); } }
    }

    // v3.5: lista as conexões e portas abertas e quem é o dono de cada uma (o que o Monitor de Recursos faz,
    // mas com busca por porta e ação direta). Lê as tabelas do Windows (iphlpapi); o formato é público e fixo,
    // por isso o "parse" é testado com buffers montados à mão.
    public static class Connections
    {
        public static string StatePt(int s)
        {
            switch (s)
            {
                case 1: return "Fechada"; case 2: return "Escutando"; case 3: return "Conectando"; case 4: return "Recebendo";
                case 5: return "Conectada"; case 6: return "Fechando (1)"; case 7: return "Fechando (2)"; case 8: return "Aguardando app";
                case 9: return "Encerrando"; case 10: return "Último ACK"; case 11: return "Aguardando (TIME_WAIT)"; case 12: return "Removida";
                default: return "—";
            }
        }

        static int Port(byte[] b, int o) { return (b[o] << 8) | b[o + 1]; }   // vem em ordem de rede (big-endian)
        static uint U32(byte[] b, int o) { return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)); }
        static string Ip4(byte[] b, int o) { return new IPAddress(new byte[] { b[o], b[o + 1], b[o + 2], b[o + 3] }).ToString(); }
        static string Ip6(byte[] b, int o) { byte[] a = new byte[16]; Array.Copy(b, o, a, 0, 16); return new IPAddress(a).ToString(); }
        static int Count(byte[] b) { return b == null || b.Length < 4 ? 0 : (int)Math.Min(U32(b, 0), (uint)((b.Length - 4) / 4)); }

        public static List<ConnInfo> ParseTcp4(byte[] b)
        {
            List<ConnInfo> r = new List<ConnInfo>(); int n = Count(b);
            for (int i = 0; i < n && 4 + (i + 1) * 24 <= b.Length; i++)
            {
                int o = 4 + i * 24;
                int st = (int)U32(b, o);
                r.Add(new ConnInfo { Proto = "TCP", StateCode = st, State = StatePt(st), Local = Ip4(b, o + 4), LocalPort = Port(b, o + 8), Remote = Ip4(b, o + 12), RemotePort = Port(b, o + 16), Pid = (int)U32(b, o + 20) });
            }
            return r;
        }
        public static List<ConnInfo> ParseUdp4(byte[] b)
        {
            List<ConnInfo> r = new List<ConnInfo>(); int n = Count(b);
            for (int i = 0; i < n && 4 + (i + 1) * 12 <= b.Length; i++)
            {
                int o = 4 + i * 12;
                r.Add(new ConnInfo { Proto = "UDP", StateCode = 0, State = "Aberta", Local = Ip4(b, o), LocalPort = Port(b, o + 4), Remote = "", Pid = (int)U32(b, o + 8) });
            }
            return r;
        }
        public static List<ConnInfo> ParseTcp6(byte[] b)
        {
            List<ConnInfo> r = new List<ConnInfo>(); int n = Count(b);
            for (int i = 0; i < n && 4 + (i + 1) * 56 <= b.Length; i++)
            {
                int o = 4 + i * 56;
                int st = (int)U32(b, o + 48);
                r.Add(new ConnInfo { Proto = "TCP6", StateCode = st, State = StatePt(st), Local = Ip6(b, o), LocalPort = Port(b, o + 20), Remote = Ip6(b, o + 24), RemotePort = Port(b, o + 44), Pid = (int)U32(b, o + 52) });
            }
            return r;
        }
        public static List<ConnInfo> ParseUdp6(byte[] b)
        {
            List<ConnInfo> r = new List<ConnInfo>(); int n = Count(b);
            for (int i = 0; i < n && 4 + (i + 1) * 28 <= b.Length; i++)
            {
                int o = 4 + i * 28;
                r.Add(new ConnInfo { Proto = "UDP6", StateCode = 0, State = "Aberta", Local = Ip6(b, o), LocalPort = Port(b, o + 20), Remote = "", Pid = (int)U32(b, o + 24) });
            }
            return r;
        }

        [DllImport("iphlpapi.dll", SetLastError = true)] static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int af, int cls, int reserved);
        [DllImport("iphlpapi.dll", SetLastError = true)] static extern int GetExtendedUdpTable(IntPtr table, ref int size, bool sort, int af, int cls, int reserved);
        [DllImport("iphlpapi.dll")] static extern int SetTcpEntry(IntPtr row);

        static byte[] Table(bool tcp, int af)
        {
            int size = 0;
            for (int tries = 0; tries < 5; tries++)
            {
                IntPtr p = Marshal.AllocHGlobal(Math.Max(size, 16));
                try
                {
                    int rc = tcp ? GetExtendedTcpTable(p, ref size, false, af, 5, 0) : GetExtendedUdpTable(p, ref size, false, af, 1, 0);
                    if (rc == 0) { byte[] b = new byte[size]; Marshal.Copy(p, b, 0, size); return b; }
                    if (rc != 122) return null;   // 122 = buffer pequeno: tenta de novo com o tamanho certo
                }
                finally { Marshal.FreeHGlobal(p); }
            }
            return null;
        }

        // Foto das conexões agora, já com o nome e o caminho do programa dono.
        public static List<ConnInfo> Snapshot()
        {
            List<ConnInfo> all = new List<ConnInfo>();
            if (!Ctx.IsWindows) return all;
            try
            {
                byte[] t4 = Table(true, 2), u4 = Table(false, 2), t6 = Table(true, 23), u6 = Table(false, 23);
                if (t4 != null) all.AddRange(ParseTcp4(t4));
                if (t6 != null) all.AddRange(ParseTcp6(t6));
                if (u4 != null) all.AddRange(ParseUdp4(u4));
                if (u6 != null) all.AddRange(ParseUdp6(u6));
            }
            catch (Exception ex) { Crash.Log(ex); }
            Dictionary<int, ProcInfo> byPid = new Dictionary<int, ProcInfo>();
            try { foreach (ProcInfo p in SysInfo.Processes(false)) byPid[p.Pid] = p; } catch (Exception ex) { Crash.Log(ex); }
            foreach (ConnInfo c in all)
            {
                ProcInfo p;
                if (byPid.TryGetValue(c.Pid, out p)) { c.Process = p.Name; c.Path = p.Path; c.Essential = p.Essential; }
                else if (c.Pid == 0) { c.Process = "Sistema"; c.Essential = true; }
                else { c.Process = "PID " + c.Pid; c.Essential = c.Pid <= 4; }
            }
            return all;
        }

        // Linha MIB_TCPROW (20 bytes) usada para derrubar uma conexão IPv4: estado 12 = DELETE_TCB.
        public static byte[] BuildCloseRow(ConnInfo c)
        {
            byte[] row = new byte[20];
            row[0] = 12;
            IPAddress la = IPAddress.Parse(c.Local), ra = IPAddress.Parse(c.Remote);
            Array.Copy(la.GetAddressBytes(), 0, row, 4, 4);
            row[8] = (byte)(c.LocalPort >> 8); row[9] = (byte)(c.LocalPort & 0xFF);
            Array.Copy(ra.GetAddressBytes(), 0, row, 12, 4);
            row[16] = (byte)(c.RemotePort >> 8); row[17] = (byte)(c.RemotePort & 0xFF);
            return row;
        }

        // Derruba uma conexão TCP IPv4 (precisa de administrador). Devolve null se deu certo, ou o motivo.
        public static string Close(ConnInfo c)
        {
            if (!Ctx.IsWindows) return "só funciona no Windows";
            if (!c.IsTcp || !c.IsV4 || c.StateCode == 2) return "só é possível derrubar conexões TCP (IPv4) já estabelecidas";
            IntPtr p = Marshal.AllocHGlobal(20);
            try
            {
                byte[] row = BuildCloseRow(c);
                Marshal.Copy(row, 0, p, row.Length);
                int rc = SetTcpEntry(p);
                if (rc == 0) return null;
                if (rc == 5) return "o Windows negou: abra o WinFolderCleaner como administrador";
                return "o Windows recusou (código " + rc + ")";
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        // Frase curta que explica o que a linha significa, para quem não é técnico.
        public static string Explain(ConnInfo c)
        {
            if (!c.IsTcp)
            {
                string who = c.OpenToNetwork ? " Está aberta para toda a rede do PC." : (c.LocalOnly ? " Só aceita pacotes do próprio PC." : "");
                return "Porta UDP aberta. O UDP não mantém conexão: o programa só envia e recebe pacotes soltos (DNS, jogos, vídeo)." + who;
            }
            if (c.IsListening)
            {
                if (c.OpenToNetwork) return "Este programa está esperando conexões na porta " + c.LocalPort + " em todas as redes do PC. Outros aparelhos da sua rede podem tentar falar com ele (o firewall do Windows ainda decide). Se você não reconhece o programa, vale investigar.";
                if (c.LocalOnly) return "Este programa só aceita conexões vindas do próprio PC (porta " + c.LocalPort + "). É comum em ferramentas de desenvolvimento e apps com servidor interno; não fica exposto à rede.";
                return "Este programa está esperando conexões na porta " + c.LocalPort + ", no endereço " + c.Local + ".";
            }
            return "Conexão em andamento com " + c.Remote + ":" + c.RemotePort + ". Derrubar a conexão não fecha o programa; ele pode tentar conectar de novo.";
        }

        public static IEnumerable<ConnInfo> Filter(IEnumerable<ConnInfo> src, string query)
        {
            string q = (query ?? "").Trim().ToLowerInvariant();
            if (q == "") return src;
            int n; bool isNum = int.TryParse(q, out n);
            return src.Where(c => (isNum && (c.LocalPort == n || c.RemotePort == n || c.Pid == n))
                || (!isNum && (c.Process + " " + c.Path + " " + c.Local + " " + c.Remote + " " + c.Proto).ToLowerInvariant().Contains(q)));
        }
    }
}
