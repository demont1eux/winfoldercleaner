using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    // ===================================================================== OTIMIZAÇÃO
    public class OptPage : ListPage
    {
        class Info2 { public string Title = "", Sub = "", Value = "", Pill = "", Advice = "", Link = ""; public bool Warn; }

        int mode; bool busy;
        List<Tweak> tweaks = new List<Tweak>();
        readonly Dictionary<string, bool> applied = new Dictionary<string, bool>();
        readonly HashSet<string> marked = new HashSet<string>();
        List<RunningApp> apps = new List<RunningApp>();
        List<Info2> netSpeed = new List<Info2>(), netStab = new List<Info2>(), diag = new List<Info2>();
        readonly List<MaintTask> maint = Maintenance.All();
        readonly FlatBtn btnMain, btnSecond, btnOpen, btnThird;

        public OptPage() : base("Otimização", "")
        {
            List.ColTitle = "ITEM"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "VALOR"; List.ColPill = "SITUAÇÃO";
            btnMain = new FlatBtn("", 4, Ico.Sparkle); btnSecond = new FlatBtn("", 0, Ico.Refresh); btnThird = new FlatBtn("Configurações de rede", 0, Ico.External); btnOpen = new FlatBtn("Abrir configuração", 0, Ico.External);
            btnMain.Click += delegate { Main(); }; btnSecond.Click += delegate { Second(); };
            btnThird.Click += delegate { Open("ms-settings:network"); };
            btnOpen.Click += delegate { Info2 i = List.Selected != null ? List.Selected.Tag as Info2 : null; if (i != null && i.Link != "") Open(i.Link); };
            AddBtn(btnMain, true); AddBtn(btnSecond, true); AddBtn(btnThird, true); AddBtn(btnOpen, true);
            List.CheckedChanged += delegate(object s, EventArgs ev)
            {
                Row r = (Row)s;
                Tweak t = r.Tag as Tweak; if (t != null) { if (r.Checked) marked.Add(t.Id); else marked.Remove(t.Id); }
                RunningApp a = r.Tag as RunningApp; if (a != null) a.Checked = r.Checked;
                UpdateBtns();
            };
        }

        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        void RefreshApplied() { applied.Clear(); foreach (Tweak t in tweaks) applied[t.Id] = Optimizer.IsApplied(t); }
        bool On(Tweak t) { bool v; return applied.TryGetValue(t.Id, out v) && v; }

        public void Load()
        {
            tweaks = Optimizer.All();
            RefreshApplied();
            marked.Clear();
            foreach (Tweak t in tweaks) if (t.Recommended && !On(t)) marked.Add(t.Id);
            Rebuild();
        }

        // roda o trabalho com a tela grande de andamento (barra, o que está fazendo agora, cancelar)
        void RunOp(Op op, Action<Op> work, Action<Op> after)
        {
            if (busy) return;
            busy = true; UpdateBtns();
            bool ok = ProgressPanel.Go(op, work, delegate(Op o) { busy = false; if (after != null) after(o); Rebuild(); });
            if (!ok) { busy = false; UpdateBtns(); }
        }

        void SetMode(int m)
        {
            if (busy) return;
            mode = m;
            if (m == 1) apps = GameMode.Running();
            if (m == 4 && diag.Count == 0) { RunDiag(); return; }
            Rebuild();
        }

        void Rebuild()
        {
            ClearChips();
            string[] names = { "Ajustes", "Modo jogo", "Internet", "Manutenção", "Meu computador" };
            for (int i = 0; i < names.Length; i++) { int k = i; Chip(names[i], mode == k, delegate { SetMode(k); }); }
            DoLayout();
            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();
            if (mode == 0)
            {
                Sub.Text = "Ajustes reversíveis. Nenhum serviço do Windows é desativado.";
                List.EmptyText = "Nenhum ajuste.";
                foreach (Tweak x in tweaks)
                {
                    Tweak t = x; bool on = On(t);
                    Row r = new Row { Title = t.Title, Sub = t.Sub, Tag = t, Icon = 3, Checkable = !on, Checked = !on && marked.Contains(t.Id) };
                    r.Pill = on ? "Já aplicado" : (t.Recommended ? "Recomendado" : "Opcional");
                    r.PillColor = on ? Theme.Green : (t.Recommended ? Theme.Blue : Theme.Muted);
                    r.DetailFn = delegate { return D(t.Title, t.Changes + "\n\nDá para voltar atrás no botão \"Desfazer ajustes\"."); };
                    rows.Add(r);
                }
            }
            else if (mode == 1)
            {
                Sub.Text = "Marque o que fechar antes de jogar. Só apps opcionais aparecem aqui.";
                List.EmptyText = "Nenhum app opcional aberto.";
                foreach (RunningApp x in apps)
                {
                    RunningApp a = x;
                    Row r = new Row { Title = a.Info.Title, Sub = a.Info.Note, Tag = a, Icon = 3, IconPath = a.Path, Checkable = true, Checked = a.Checked, SizeText = Fmt.Size(a.Mem), Pill = "Aberto", PillColor = Theme.Blue };
                    r.DetailFn = delegate { return D(a.Info.Title, a.Info.Note + (a.Info.Force ? "\n\nÉ encerrado se não fechar sozinho." : "\n\nSó recebe o pedido para fechar. Se continuar aberto, feche você mesmo.")); };
                    rows.Add(r);
                }
            }
            else if (mode == 3)
            {
                Sub.Text = "Ferramentas oficiais do Windows com andamento na tela. Nenhuma apaga arquivos pessoais.";
                List.EmptyText = "Nada aqui.";
                List.ColSize = "DURAÇÃO"; List.ColPill = "PERMISSÃO";
                foreach (MaintTask x in maint)
                {
                    MaintTask t = x;
                    Row r = new Row { Title = t.Title, Sub = t.Sub, Tag = t, Icon = 3, SizeText = t.Time, Pill = t.Admin ? "Pede admin" : "Sem admin", PillColor = t.Admin ? Theme.Amber : Theme.Green };
                    r.DetailFn = delegate { return D(t.Title, t.Advice + (t.Admin ? "\n\nO Windows vai mostrar o aviso de permissão de administrador. Se você negar, nada é feito." : "")); };
                    rows.Add(r);
                }
            }
            else
            {
                Sub.Text = mode == 2 ? "Mede a velocidade e a estabilidade da sua conexão. Nada é alterado no PC." : "Só leitura. Você decide o que mudar nas configurações do Windows.";
                List.EmptyText = mode == 2 ? "Clique em \"Teste de velocidade\" para medir download, upload e latência." : "Sem informações.";
                IEnumerable<Info2> src = mode == 2 ? netSpeed.Concat(netStab) : (IEnumerable<Info2>)diag;
                foreach (Info2 x in src)
                {
                    Info2 i = x;
                    Row r = new Row { Title = i.Title, Sub = i.Sub, Tag = i, Icon = 3, SizeText = i.Value, Pill = i.Pill, PillColor = i.Warn ? Theme.Amber : Theme.Green };
                    r.DetailFn = delegate { return D(i.Title, i.Advice); };
                    rows.Add(r);
                }
            }
            if (mode != 3) { List.ColSize = "VALOR"; List.ColPill = "SITUAÇÃO"; }
            if (q != "") rows = rows.Where(r => (r.Title + " " + r.Sub).ToLowerInvariant().Contains(q)).ToList();
            List.SetItems(rows, true);
            ShowDetail(); UpdateBtns();
        }

        static Detail D(string title, string advice) { Detail d = new Detail(); d.Title = title; d.AdviceHead = "O QUE FAZ"; d.Advice = advice; return d; }

        void UpdateBtns()
        {
            btnSecond.Visible = true; btnThird.Visible = false;
            if (mode == 0) { btnMain.Text = "Aplicar marcados (" + marked.Count + ")"; btnMain.Enabled = !busy && marked.Count > 0; btnSecond.Text = "Desfazer ajustes"; btnSecond.Enabled = !busy && Optimizer.CanUndo; }
            else if (mode == 1) { btnMain.Text = "Fechar marcados"; btnMain.Enabled = !busy && apps.Any(a => a.Checked); btnSecond.Text = "Reabrir fechados (" + GameMode.ClosedCount + ")"; btnSecond.Enabled = !busy && GameMode.ClosedCount > 0; }
            else if (mode == 2) { btnMain.Text = "Teste de velocidade"; btnMain.Enabled = !busy; btnSecond.Text = "Testar estabilidade (ping e DNS)"; btnSecond.Enabled = !busy; btnThird.Visible = true; }
            else if (mode == 3) { btnMain.Text = "Executar"; btnMain.Enabled = !busy && List.Selected != null && List.Selected.Tag is MaintTask; btnSecond.Visible = false; }
            else { btnMain.Text = "Analisar de novo"; btnMain.Enabled = !busy; btnSecond.Text = "Programas na inicialização"; btnSecond.Enabled = true; }
            Info2 sel = List.Selected != null ? List.Selected.Tag as Info2 : null;
            btnOpen.Visible = sel != null && sel.Link != "";
            DoLayout();
        }

        void Main()
        {
            if (mode == 0)
            {
                List<Tweak> todo = tweaks.Where(t => marked.Contains(t.Id)).ToList();
                if (MessageBox.Show(this, "Aplicar estes ajustes?\n\n•  " + string.Join("\n•  ", todo.Select(t => t.Title).ToArray()), "Otimização", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                List<string> fail = new List<string>();
                foreach (Tweak t in todo) { string err = Optimizer.Apply(t); if (err != null) fail.Add(t.Title + ": " + err); }
                marked.Clear(); RefreshApplied(); Rebuild();
                Info(this, fail.Count == 0 ? "Ajustes aplicados. Alguns só valem depois de reiniciar o PC." : "Não aplicados:\n\n" + string.Join("\n", fail.ToArray()));
            }
            else if (mode == 1)
            {
                List<RunningApp> todo = apps.Where(a => a.Checked).ToList();
                if (MessageBox.Show(this, "Fechar estes apps?\n\n•  " + string.Join("\n•  ", todo.Select(a => a.Info.Title).ToArray()) + "\n\nSalve seu trabalho antes.", "Modo jogo", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                RunOp(new Op { Title = "Fechando apps para jogar", Step = "Pedindo para " + todo.Count + " app(s) fecharem...", Indeterminate = true, ShowStats = false },
                    delegate(Op o)
                    {
                        List<string> still = GameMode.Close(todo); apps = GameMode.Running();
                        o.Result = "Apps fechados. Use \"Reabrir fechados\" quando terminar de jogar.";
                        if (still.Count > 0) o.Error = "Continuaram abertos (feche você mesmo): " + string.Join(", ", still.ToArray());
                    }, null);
            }
            else if (mode == 2) RunSpeed();
            else if (mode == 3) RunMaint();
            else RunDiag();
        }

        void Second()
        {
            if (mode == 0) { string err = Optimizer.Undo(); Load(); Info(this, err ?? "Configurações anteriores restauradas."); }
            else if (mode == 1) { List<string> f = GameMode.Reopen(); apps = GameMode.Running(); Rebuild(); if (f.Count > 0) Info(this, "Abra manualmente:\n" + string.Join("\n", f.ToArray())); }
            else if (mode == 2) RunStability();
            else Open("ms-settings:startupapps");
        }

        void Open(string link)
        {
            try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); }
            catch (Exception ex) { Info(this, ex.Message); }
        }

        // ------------------------------------------------------------ manutenção
        void RunMaint()
        {
            MaintTask t = List.Selected != null ? List.Selected.Tag as MaintTask : null; if (t == null) return;
            if (MessageBox.Show(this, (t.Confirm != "" ? t.Confirm + "\n\n" : "") + "Executar \"" + t.Title + "\" agora?", "Manutenção", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            RunOp(new Op { Title = t.Title, Step = "Preparando...", Indeterminate = true, ShowStats = false },
                delegate(Op o)
                {
                    try { string err = t.Run(o); if (err != null) o.Error = err; }
                    catch (Exception ex) { Crash.Log(ex); o.Error = Maintenance.Explain(ex); }
                }, null);
        }

        // ------------------------------------------------------------ teste de velocidade
        static string Grade(double v, double warnBelow, double okBelow) { return v < warnBelow ? "Baixa" : (v < okBelow ? "Razoável" : "Boa"); }

        void RunSpeed()
        {
            SpeedResult res = null;
            RunOp(new Op { Title = "Teste de velocidade", Step = "Preparando...", Total = 100, Bytes = false, ShowStats = false, Cancellable = true },
                delegate(Op o)
                {
                    res = NetTest.Run(o);
                    if (res.DownMbps >= 0)
                    {
                        o.Big = Fmt.Mbps(res.DownMbps);
                        o.BigLabel = "download" + (res.UpMbps >= 0 ? "  ·  upload " + Fmt.Mbps(res.UpMbps) : "") + (res.PingMs >= 0 ? "  ·  latência " + res.PingMs.ToString("0") + " ms" : "");
                        o.Result = "Medido com o servidor " + res.ServerDown + ". Resultados na lista.";
                    }
                    else if (!res.Cancelled) o.Error = res.Note != "" ? res.Note : "Não foi possível medir.";
                },
                delegate(Op o) { if (res != null && !res.Cancelled) netSpeed = SpeedRows(res); });
        }

        List<Info2> SpeedRows(SpeedResult r)
        {
            List<Info2> l = new List<Info2>();
            if (r.DownMbps >= 0)
            {
                bool w = r.DownMbps < 25;
                l.Add(new Info2 { Title = "Velocidade de download", Sub = "servidor " + r.ServerDown + "  ·  medido agora (" + DateTime.Now.ToString("HH:mm") + ")", Value = Fmt.Mbps(r.DownMbps), Warn = w, Pill = Grade(r.DownMbps, 10, 25),
                    Advice = "Quanto o PC consegue baixar por segundo. Referência: 25 Mbps já serve para vídeo em 4K; jogos grandes baixam mais rápido com 100 Mbps ou mais.\n\nSe veio abaixo do contratado: use cabo de rede em vez de Wi-Fi, pause downloads e outros aparelhos, reinicie o roteador e teste de novo.\n\nO resultado também depende da distância do servidor de teste." });
            }
            if (r.UpMbps >= 0)
            {
                l.Add(new Info2 { Title = "Velocidade de upload", Sub = "servidor " + r.ServerUp, Value = Fmt.Mbps(r.UpMbps), Warn = r.UpMbps < 5, Pill = Grade(r.UpMbps, 3, 8),
                    Advice = "Quanto o PC consegue enviar por segundo. Importa para chamadas de vídeo, transmitir jogo (live) e enviar arquivos. Para live em Full HD, o ideal é ter 8 Mbps ou mais livres." });
            }
            if (r.PingMs >= 0)
            {
                bool w = r.PingMs > 60 || r.JitterMs > 15 || r.Loss > 0;
                l.Add(new Info2 { Title = "Latência (ping)", Sub = "1.1.1.1  ·  variação " + r.JitterMs.ToString("0") + " ms  ·  perda " + r.Loss + "%", Value = r.PingMs.ToString("0") + " ms", Warn = w, Pill = w ? "Pode atrapalhar jogos" : "Boa",
                    Advice = "Tempo de ida e volta até a internet. Em jogos online, abaixo de 40 ms é ótimo e acima de 100 ms atrapalha. Variação alta ou perda de pacotes causam lag mesmo com internet rápida: prefira cabo e feche downloads." });
            }
            else if (r.PingSent > 0)
                l.Add(new Info2 { Title = "Latência (ping)", Sub = "1.1.1.1", Value = "sem resposta", Warn = true, Pill = "Verificar", Advice = "Nenhuma resposta ao ping. Pode ser falta de conexão ou uma rede que bloqueia ping." });
            if (r.Note != "") l.Add(new Info2 { Title = "Observação", Sub = r.Note.Trim(), Value = "", Warn = true, Pill = "Aviso", Advice = r.Note.Trim() });
            return l;
        }

        void RunStability()
        {
            List<Info2> res = null;
            RunOp(new Op { Title = "Testando a estabilidade da conexão", Step = "Preparando...", Total = 4, Bytes = false, ShowStats = false },
                delegate(Op o) { res = TestNet(o); o.Result = "Veja os resultados na lista."; },
                delegate(Op o) { if (res != null) netStab = res; });
        }

        void RunDiag()
        {
            List<Info2> res = null;
            RunOp(new Op { Title = "Analisando o PC", Step = "Lendo vídeo, memória, disco e agendamento de GPU...", Indeterminate = true, ShowStats = false },
                delegate(Op o) { res = Diagnose(); o.Result = res.Count + " itens analisados."; },
                delegate(Op o) { if (res != null) diag = res; });
        }

        // ------------------------------------------------------------ internet (somente leitura)
        static Info2 PingTest(string name, string host)
        {
            List<long> ms = new List<long>(); const int N = 10;
            using (Ping p = new Ping())
                for (int i = 0; i < N; i++)
                {
                    try { PingReply r = p.Send(host, 1500); if (r.Status == IPStatus.Success) ms.Add(r.RoundtripTime); } catch { }
                    Thread.Sleep(150);
                }
            Info2 x = new Info2 { Title = name, Sub = host };
            if (ms.Count == 0) { x.Value = "sem resposta"; x.Pill = "Verificar"; x.Warn = true; x.Advice = "Nenhuma resposta. Pode ser falta de conexão ou um equipamento que bloqueia ping."; return x; }
            double avg = ms.Average(), jitter = ms.Count < 2 ? 0 : Enumerable.Range(1, ms.Count - 1).Average(i => Math.Abs((double)(ms[i] - ms[i - 1])));
            int loss = (N - ms.Count) * 100 / N;
            x.Value = avg.ToString("0") + " ms";
            x.Sub = host + "  ·  variação " + jitter.ToString("0") + " ms  ·  perda " + loss + "%";
            x.Warn = loss > 0 || jitter > 15 || avg > 100;
            x.Pill = x.Warn ? "Instável ou alto" : "Bom";
            x.Advice = x.Warn ? "Teste com cabo de rede em vez de Wi-Fi, pause downloads e reinicie o roteador. Se continuar, fale com a operadora." : "Conexão estável neste destino.";
            return x;
        }

        static List<Info2> TestNet(Op op)
        {
            List<Info2> r = new List<Info2>();
            string gw = null;
            try
            {
                gw = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address)
                    .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && a.ToString() != "0.0.0.0").Select(a => a.ToString()).FirstOrDefault();
            }
            catch { }
            op.Total = (gw != null ? 1 : 0) + 3; op.Done = 0;
            if (gw != null && !op.Cancel) { op.Step = "Pingando o seu roteador"; op.Current = gw; r.Add(PingTest("Seu roteador", gw)); op.Done++; }
            if (!op.Cancel) { op.Step = "Pingando a internet (Cloudflare)"; op.Current = "1.1.1.1"; r.Add(PingTest("Internet (Cloudflare)", "1.1.1.1")); op.Done++; }
            if (!op.Cancel) { op.Step = "Pingando a internet (Google)"; op.Current = "8.8.8.8"; r.Add(PingTest("Internet (Google)", "8.8.8.8")); op.Done++; }
            if (!op.Cancel)
            {
                op.Step = "Testando o DNS (achar sites pelo nome)"; op.Current = "microsoft.com, steampowered.com, youtube.com";
                Stopwatch sw = Stopwatch.StartNew(); int ok = 0;
                foreach (string h in new[] { "www.microsoft.com", "store.steampowered.com", "www.youtube.com" }) { try { Dns.GetHostAddresses(h); ok++; } catch { } }
                r.Add(new Info2 { Title = "DNS (resolver nomes de sites)", Sub = ok + " de 3 sites encontrados", Value = (sw.ElapsedMilliseconds / 3) + " ms", Warn = ok < 3, Pill = ok < 3 ? "Verificar" : "OK", Advice = "Mede quanto o PC demora para achar o endereço de um site. Pode vir do cache e parecer muito rápido.", Link = "ms-settings:network" });
                op.Done++;
            }
            return r;
        }

        // ------------------------------------------------------------ análise do PC (somente leitura)
        static List<Info2> Diagnose()
        {
            List<Info2> r = new List<Info2>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, CurrentRefreshRate, MaxRefreshRate, DriverDate FROM Win32_VideoController"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = Convert.ToString(o["Name"]);
                        int cur = Convert.ToInt32(o["CurrentRefreshRate"] ?? 0), max = Convert.ToInt32(o["MaxRefreshRate"] ?? 0);
                        DateTime date = DateTime.MinValue; try { date = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["DriverDate"])); } catch { }
                        bool old = date != DateTime.MinValue && (DateTime.Now - date).TotalDays > 270;
                        r.Add(new Info2 { Title = name, Sub = "Driver de vídeo" + (date != DateTime.MinValue ? " de " + date.ToString("MM/yyyy") : ""), Value = cur > 0 ? cur + " Hz" : "", Warn = old, Pill = old ? "Driver antigo" : "OK",
                            Advice = (old ? "Atualize o driver pelo app ou site da NVIDIA, AMD ou Intel (ou do fabricante do notebook)." : "Driver recente.") + (max > cur && cur > 0 ? "\n\nO driver informa até " + max + " Hz. Confira a taxa de atualização em Tela avançada." : ""), Link = "ms-settings:display-advanced" });
                    }
            }
            catch { }
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem"))
                    foreach (ManagementObject o in s.Get())
                    {
                        long total = Convert.ToInt64(o["TotalVisibleMemorySize"]) * 1024, free = Convert.ToInt64(o["FreePhysicalMemory"]) * 1024;
                        bool low = free < total / 7;
                        r.Add(new Info2 { Title = "Memória RAM", Sub = Fmt.Size(free) + " livres", Value = Fmt.Size(total), Warn = low, Pill = low ? "Quase cheia" : "OK", Advice = "Se vive quase cheia, feche apps no Modo jogo ou desative programas na inicialização. \"Limpadores de RAM\" não resolvem.", Link = "ms-settings:startupapps" });
                    }
            }
            catch { }
            try
            {
                DriveInfo d = new DriveInfo(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
                bool low = d.AvailableFreeSpace < d.TotalSize * 15 / 100;
                r.Add(new Info2 { Title = "Disco do Windows (" + d.Name + ")", Sub = Fmt.Size(d.AvailableFreeSpace) + " livres", Value = Fmt.Size(d.TotalSize), Warn = low, Pill = low ? "Pouco espaço" : "OK", Advice = "Deixe pelo menos 15% livre para o Windows trabalhar bem.", Link = "ms-settings:storagesense" });
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                {
                    object v = k == null ? null : k.GetValue("HwSchMode");
                    bool on = v is int && (int)v == 2;
                    r.Add(new Info2 { Title = "Agendamento de GPU por hardware", Sub = "Depende da placa e do driver", Value = on ? "ligado" : "não confirmado", Warn = !on, Pill = on ? "OK" : "Conferir", Advice = "Em placas recentes pode melhorar jogos. Confira em Tela > Gráficos. Exige reiniciar.", Link = "ms-settings:display-advancedgraphics" });
                }
            }
            catch { }
            return r;
        }
    }
}
