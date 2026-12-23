using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // ===================================================================== CONEXÕES (v3.5)
    // Quais programas estão com portas abertas ou falando com a internet agora, com busca por porta ou PID.
    public class ConnPage : ListPage
    {
        List<ConnInfo> conns = new List<ConnInfo>();
        int filter; FlatBtn btnKillProc, btnClose, btnOpen;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        bool refreshing;
        string chipSig = "";

        public ConnPage() : base("Conexões", "Quem está com portas abertas e falando com a rede agora. Busque por porta, PID ou nome")
        {
            List.ColTitle = "PROGRAMA"; List.ColM1 = ""; List.ColM2 = "DESTINO"; List.ColSize = "PID"; List.ColPill = "ESTADO";
            btnKillProc = new FlatBtn("Encerrar o programa dono", 2, Ico.Close); btnKillProc.Click += delegate { KillOwner(); };
            btnClose = new FlatBtn("Derrubar conexão", 1, Ico.Power); btnClose.Click += delegate { CloseConn(); };
            btnOpen = new FlatBtn("Abrir local", 0, Ico.External); btnOpen.Click += delegate { ConnInfo c = Sel(); if (c != null && c.Path != "" && File.Exists(c.Path)) OpenInExplorer(c.Path); };
            AddBtn(btnKillProc, true); AddBtn(btnClose, false); AddBtn(btnOpen, false);
            FlatBtn re = new FlatBtn("", 0, Ico.Refresh); re.Tip = "Atualizar"; re.Click += delegate { RefreshAsync(); };
            AddHead(re);
            timer.Interval = 3000; timer.Tick += delegate { if (Visible && Activity.Active) RefreshAsync(); };
            List.EmptyText = Ctx.IsWindows ? "Nenhuma conexão encontrada." : "A lista de conexões só existe no Windows.";
        }
        protected override void OnSearch() { Rebuild(); }

        public void Begin() { RefreshAsync(); if (!timer.Enabled) timer.Start(); }

        public void RefreshAsync()
        {
            if (refreshing) return;
            refreshing = true;
            Work.Run(delegate
            {
                List<ConnInfo> snap = new List<ConnInfo>();
                try { snap = Connections.Snapshot(); } catch (Exception ex) { Crash.Log(ex); }
                try { BeginInvoke((MethodInvoker)delegate { conns = snap; refreshing = false; Rebuild(); }); }
                catch { refreshing = false; }
            });
        }

        ConnInfo Sel() { string k = List.Selected != null ? List.Selected.Tag as string : null; return k == null ? null : conns.FirstOrDefault(x => Key(x) == k); }
        static string Key(ConnInfo c) { return c.Proto + "|" + c.Local + ":" + c.LocalPort + "|" + c.Remote + ":" + c.RemotePort + "|" + c.Pid; }

        public void Rebuild()
        {
            int listening = conns.Count(c => c.IsListening && c.IsTcp), est = conns.Count(c => c.IsTcp && c.StateCode == 5);
            int udp = conns.Count(c => !c.IsTcp), exposed = conns.Count(c => c.OpenToNetwork);
            Sub.Text = conns.Count + " entradas  ·  " + listening + " portas escutando  ·  " + est + " conexões ativas  ·  " + exposed + " abertas para a rede";

            string sig = filter + "|" + conns.Count + "," + listening + "," + est + "," + exposed + "," + udp;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Todas (" + conns.Count + ")", filter == 0, delegate { filter = 0; Rebuild(); });
                Chip("Escutando (" + listening + ")", filter == 1, delegate { filter = 1; Rebuild(); });
                Chip("Conectadas (" + est + ")", filter == 2, delegate { filter = 2; Rebuild(); });
                Chip("Abertas para a rede (" + exposed + ")", filter == 3, delegate { filter = 3; Rebuild(); });
                Chip("UDP (" + udp + ")", filter == 4, delegate { filter = 4; Rebuild(); });
                DoLayout();
            }

            IEnumerable<ConnInfo> v = conns;
            if (filter == 1) v = v.Where(c => c.IsListening && c.IsTcp);
            else if (filter == 2) v = v.Where(c => c.IsTcp && c.StateCode == 5);
            else if (filter == 3) v = v.Where(c => c.OpenToNetwork);
            else if (filter == 4) v = v.Where(c => !c.IsTcp);
            v = Connections.Filter(v, Search.Text);
            v = v.OrderBy(c => c.IsListening ? 0 : (c.IsTcp ? 1 : 2)).ThenBy(c => c.LocalPort).ThenBy(c => c.Process, StringComparer.OrdinalIgnoreCase);

            List<Row> rows = new List<Row>();
            foreach (ConnInfo c0 in v.Take(400))
            {
                ConnInfo c = c0;
                Row r = new Row(); r.Title = c.Process; r.Icon = 3; r.IconPath = c.Path; r.Tag = Key(c);
                r.Sub = c.Proto + "  " + c.Local + ":" + c.LocalPort + (c.IsTcp && c.Remote != "" && c.StateCode != 2 ? "  →  " + c.Remote + ":" + c.RemotePort : "");
                r.M2 = c.IsTcp && c.StateCode != 2 ? c.Remote + ":" + c.RemotePort : (c.OpenToNetwork ? "Toda a rede" : (c.LocalOnly ? "Só este PC" : "—"));
                r.M2Color = c.OpenToNetwork ? Theme.Amber : Theme.Text;
                r.SizeText = c.Pid.ToString();
                if (c.OpenToNetwork) { r.Pill = "Aberta p/ rede"; r.PillColor = Theme.Amber; }
                else if (c.IsListening) { r.Pill = c.LocalOnly ? "Só neste PC" : "Escutando"; r.PillColor = Theme.Blue; }
                else if (c.StateCode == 5) { r.Pill = "Conectada"; r.PillColor = Theme.Green; }
                else { r.Pill = c.State; r.PillColor = Theme.Muted; }
                r.StripeColor = r.PillColor;
                r.DetailFn = delegate { return Build(c); };
                rows.Add(r);
            }
            List.SetItems(rows, true);
            ShowDetail(); UpdateBtns();
        }

        Detail Build(ConnInfo c)
        {
            Detail d = new Detail(); d.Title = c.Process + "  ·  " + c.Proto + " " + c.LocalPort;
            d.Pill = c.State; d.PillColor = c.OpenToNetwork ? Theme.Amber : (c.StateCode == 5 ? Theme.Green : Theme.Blue);
            d.AdviceHead = "O QUE É"; d.Advice = Connections.Explain(c);
            string kd = SysInfo.DescribeExe(c.Process);
            d.Add("SOBRE O PROGRAMA", kd);
            d.Add("ENDEREÇO LOCAL", c.Local + ":" + c.LocalPort);
            if (c.IsTcp && c.StateCode != 2 && c.Remote != "") d.Add("ENDEREÇO REMOTO", c.Remote + ":" + c.RemotePort);
            d.Add("PID", c.Pid.ToString());
            d.Path = c.Path;
            return d;
        }

        void UpdateBtns()
        {
            ConnInfo c = Sel();
            btnKillProc.Enabled = c != null && !c.Essential && c.Pid > 4;
            btnClose.Enabled = c != null && c.IsTcp && c.IsV4 && c.StateCode != 2 && c.StateCode != 0;
            btnOpen.Enabled = c != null && c.Path != "";
        }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        public override void RefreshTheme() { Rebuild(); base.RefreshTheme(); }

        void KillOwner()
        {
            ConnInfo c = Sel(); if (c == null || c.Essential) return;
            if (!Confirm(this, "Encerrar \"" + c.Process + "\" (PID " + c.Pid + ")?\n\nO que não foi salvo nele será perdido.", "Encerrar programa", true, "Encerrar", "Cancelar")) return;
            try { using (Process p = Process.GetProcessById(c.Pid)) p.Kill(); }
            catch (Exception ex) { AppDialog.Info(this, "Não consegui encerrar: " + ex.Message + "\n\nTente abrindo o WinFolderCleaner como administrador.", "Acesso negado", Ico.Close, Theme.Red); }
            System.Threading.Thread.Sleep(200); RefreshAsync();
        }

        void CloseConn()
        {
            ConnInfo c = Sel(); if (c == null) return;
            if (!Confirm(this, "Derrubar a conexão com " + c.Remote + ":" + c.RemotePort + " usada por \"" + c.Process + "\"?\n\nO programa continua aberto e pode reconectar sozinho.", "Derrubar conexão", false, "Derrubar", "Cancelar")) return;
            string err = Connections.Close(c);
            if (err != null) AppDialog.Info(this, "Não foi possível derrubar a conexão: " + err + ".", "Conexões", Ico.Close, Theme.Amber);
            else { HistoryLog.Add("Rede", "Derrubar conexão TCP", c.Process + " → " + c.Remote + ":" + c.RemotePort, "Sucesso", "Conectada", "Removida", false, ""); Toast("Conexão TCP encerrada"); }
            RefreshAsync();
        }
    }
}
