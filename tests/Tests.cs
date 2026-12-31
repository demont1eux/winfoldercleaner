using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Drawing;
using System.Web.Script.Serialization;

// Testes automatizados do WinFolderCleaner. São compilados junto com o código-fonte real (src/**) e rodam em
// Mono/.NET Framework: scripts/test.sh (Linux/CI) e scripts/test.ps1 (Windows). Cobrem a lógica pura e a de
// arquivos; o que depende de hardware/APIs do Windows (ETW, PDH, WMI) só tem testes de formato/contrato aqui —
// a validação em hardware real continua sendo manual (ver docs/VALIDACAO-WINDOWS.md).
namespace WinFolderCleanerApp.Tests
{
    public static class Runner
    {
        static int pass, fail;
        static string section = "";
        public static string RepoRoot;

        public static void Check(string name, bool ok, string detail)
        {
            if (ok) { pass++; return; }
            fail++;
            Console.WriteLine("  FALHOU [" + section + "] " + name + (detail != "" ? "  -> " + detail : ""));
        }
        public static void Check(string name, bool ok) { Check(name, ok, ""); }
        public static void Near(string name, double actual, double expected, double tol)
        {
            Check(name, Math.Abs(actual - expected) <= tol, "obtido " + actual.ToString("0.####") + ", esperado " + expected.ToString("0.####") + " ±" + tol);
        }
        public static void Eq<T>(string name, T actual, T expected)
        {
            Check(name, EqualityComparer<T>.Default.Equals(actual, expected), "obtido '" + actual + "', esperado '" + expected + "'");
        }

        static void Run(string name, Action a)
        {
            section = name;
            int f0 = fail;
            try { a(); }
            catch (Exception ex) { fail++; Console.WriteLine("  EXCEÇÃO [" + name + "] " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace); }
            Console.WriteLine((fail == f0 ? "  ok      " : "  FALHA   ") + name);
        }

        public static int Main(string[] args)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "wfc-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            // isola a pasta de configuração (protegidos.txt, overlay.json...) do usuário
            AppPaths.OverrideDir = Path.Combine(tmp, "cfg");
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(tmp, "cfg"));
            Environment.SetEnvironmentVariable("APPDATA", Path.Combine(tmp, "cfg"));
            RepoRoot = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();

            Console.WriteLine("WinFolderCleaner - testes automatizados");
            Run("GpuCounters", GpuTests.All);
            Run("FrameStats", FpsTests.FrameStatsTests);
            Run("FpsSelector", FpsTests.SelectorTests);
            Run("FpsMonitor/estruturas ETW", FpsTests.EtwLayout);
            Run("RtssProfile", FpsTests.Rtss);
            Run("OverlayConfig", HudTests.Config);
            Run("Atalho global", HudTests.Hotkey);
            Run("HUD sem métricas inventadas", HudTests.Lines);
            Run("Scanner/Classify (pasta vazia)", FolderTests.Classify);
            Run("EmptyScan", delegate { FolderTests.EmptyScanTests(tmp); });
            Run("Guard", FolderTests.GuardTests);
            Run("v2.3: versão do Windows e opções", V23Tests.WinAndTweaks);
            Run("v2.3: drivers", V23Tests.Drivers);
            Run("v2.3: HUD por núcleo", V23Tests.HudCores);
            Run("v2.3: disco inteiro", V23Tests.WholeDisk);
            Run("Versão e metadados", MetaTests.All);
            Run("Benchmark (matemática)", BenchTests.All);
            Run("v2.6: temas, treemap, diagnóstico, modo gamer e HUD", V26Tests.All);
            Run("v3.1: teste de velocidade, logs, HUD e temas", V31Tests.All);
            Run("v4.1: armazenamento refeito e visual", delegate { V41Tests.All(); });
            Run("v4.2: UI, cache LRU da lista e temas", delegate { V42Tests.All(); });
            Run("v4.0: armazenamento, discos, duplicados e legibilidade", delegate { V40Tests.All(tmp); });
            Run("v3.5: conexões, arquivos em uso, prioridade, limpeza e ajustes", delegate { V35Tests.All(tmp); });
            Run("Fase 1: Desinstalador, UninstallGuard e RegBackup", delegate { Phase1Tests.All(tmp); });
            Run("Fases 2-7: Sobras, Steam, Appx/Edge, Modo Caca, Navegadores e Visualizadores", delegate { Phase2To7Tests.All(tmp); });
            Run("Integracao AutoTeskClicker (ponte, config, import/export, .ini)", delegate { AutoTeskTests.All(tmp); });

            try { Directory.Delete(tmp, true); } catch { }
            Console.WriteLine();
            Console.WriteLine("Resultado: " + pass + " verificações ok, " + fail + " falhas.");
            return fail == 0 ? 0 : 1;
        }
    }

    static class GpuTests
    {
        public static void All()
        {
            string eng3d = "pid_4312_luid_0x00000000_0x0000F4B2_phys_0_eng_0_engtype_3D";
            Runner.Eq("luid de GPU Engine", GpuCounters.Luid(eng3d), "0x00000000_0x0000f4b2");
            Runner.Eq("luid de GPU Adapter Memory", GpuCounters.Luid("luid_0x00000000_0x0000F4B2_phys_0"), "0x00000000_0x0000f4b2");
            Runner.Eq("engtype 3D", GpuCounters.EngineType(eng3d), "3D");
            Runner.Eq("engtype VideoDecode", GpuCounters.EngineType("pid_1_luid_0x0_0x1_phys_0_eng_3_engtype_VideoDecode"), "VideoDecode");
            Runner.Eq("instância inválida", GpuCounters.Luid("lixo"), "");
            Runner.Check("3D conta como carga", GpuCounters.IsLoadEngine("3D"));
            Runner.Check("Compute conta como carga", GpuCounters.IsLoadEngine("Compute"));
            Runner.Check("Copy não conta", !GpuCounters.IsLoadEngine("Copy"));
            Runner.Check("VideoDecode não conta", !GpuCounters.IsLoadEngine("VideoDecode"));

            // dois processos somam no mesmo engine; o uso é o MAIOR tipo de engine, como no Gerenciador de Tarefas
            var s = new List<KeyValuePair<string, double>>();
            s.Add(new KeyValuePair<string, double>("pid_10_luid_0x0_0xAA_phys_0_eng_0_engtype_3D", 40.0));
            s.Add(new KeyValuePair<string, double>("pid_20_luid_0x0_0xAA_phys_0_eng_0_engtype_3D", 25.5));
            s.Add(new KeyValuePair<string, double>("pid_10_luid_0x0_0xAA_phys_0_eng_1_engtype_Compute", 10.0));
            s.Add(new KeyValuePair<string, double>("pid_10_luid_0x0_0xAA_phys_0_eng_2_engtype_Copy", 99.0));
            s.Add(new KeyValuePair<string, double>("pid_30_luid_0x0_0xBB_phys_0_eng_0_engtype_3D", 3.0));
            var u = GpuCounters.UsageByAdapter(s);
            Runner.Near("soma 3D por adaptador", u["0x0_0xaa"], 65.5, 0.001);
            Runner.Near("outro adaptador separado", u["0x0_0xbb"], 3.0, 0.001);
            s.Add(new KeyValuePair<string, double>("pid_40_luid_0x0_0xBB_phys_0_eng_0_engtype_3D", 250.0));
            Runner.Near("limita a 100%", GpuCounters.UsageByAdapter(s)["0x0_0xbb"], 100.0, 0.001);
            Runner.Check("sem amostras = vazio", GpuCounters.UsageByAdapter(new List<KeyValuePair<string, double>>()).Count == 0);

            // iGPU + dGPU: escolhe o adaptador com mais VRAM dedicada em uso
            var mem = new Dictionary<string, long> { { "0x0_0x1", 120L * 1024 * 1024 }, { "0x0_0x2", 4000L * 1024 * 1024 } };
            var use = new Dictionary<string, double> { { "0x0_0x1", 90 }, { "0x0_0x2", 10 } };
            Runner.Eq("escolhe dGPU", GpuCounters.PickAdapter(mem, use), "0x0_0x2");

            var r = GpuCounters.ParseSmi("67, 1905, 98, 5120, 12288\r\n");
            Runner.Near("smi temp", r.TempC.Value, 67, 0.001);
            Runner.Eq("smi clock", r.ClockMhz, 1905);
            Runner.Near("smi uso", r.UsePct.Value, 98, 0.001);
            Runner.Eq("smi vram usada", r.MemUsedBytes, 5120L * 1048576);
            Runner.Eq("smi vram total (> 4 GB)", r.MemTotalBytes, 12288L * 1048576);
            var na = GpuCounters.ParseSmi("[N/A], [N/A], [N/A], [N/A], [N/A]");
            Runner.Check("smi N/A não vira número", !na.TempC.HasValue && !na.UsePct.HasValue && na.ClockMhz == 0 && na.MemTotalBytes == 0);
            Runner.Check("smi vazio", !GpuCounters.ParseSmi("").TempC.HasValue);
            Runner.Check("smi temperatura absurda ignorada", !GpuCounters.ParseSmi("500, 1, 1, 1, 1").TempC.HasValue);

            var temps = new List<KeyValuePair<string, double>>();
            temps.Add(new KeyValuePair<string, double>("Core #1", 61));
            temps.Add(new KeyValuePair<string, double>("CPU Package", 58));
            temps.Add(new KeyValuePair<string, double>("Core #2", 70));
            Runner.Near("prefere sensor de pacote", GpuCounters.PickCpuTemp(temps).Value, 58, 0.001);
            temps.RemoveAt(1);
            Runner.Near("sem pacote usa o maior", GpuCounters.PickCpuTemp(temps).Value, 70, 0.001);
            Runner.Check("sem sensores = null", !GpuCounters.PickCpuTemp(new List<KeyValuePair<string, double>>()).HasValue);
        }
    }

    static class FpsTests
    {
        public static void FrameStatsTests()
        {
            // 60 FPS constantes durante 3 s
            FrameStats fs = new FrameStats(1.0, 2.0, 2400);
            for (int i = 0; i < 180; i++) fs.Add(100.0 + i / 60.0);
            FpsReading r = fs.Read(100.0 + 179 / 60.0 + 0.001, 50);
            Runner.Check("leitura válida", r.Valid);
            Runner.Near("60 FPS", r.Fps, 60.0, 0.5);
            Runner.Near("frame médio 16,67 ms", r.AvgFrameMs, 16.667, 0.1);
            Runner.Near("1% low = 60 em quadros constantes", r.Low1PctFps, 60.0, 0.5);
            Runner.Eq("pontos do gráfico", r.RecentFrameMs.Length, 50);

            // 99 quadros de 10 ms + 1 quadro de 100 ms: o 1% low reflete o engasgo
            FrameStats sp = new FrameStats(5.0, 2.0, 2400);
            double t = 10.0;
            for (int i = 0; i < 99; i++) { sp.Add(t); t += 0.010; }
            sp.Add(t); t += 0.100; sp.Add(t);
            FpsReading rs = sp.Read(t + 0.001, 0);
            Runner.Near("1% low com engasgo (100 ms => 10 FPS)", rs.Low1PctFps, 10.0, 0.6);
            Runner.Near("pior quadro", rs.MaxFrameMs, 100.0, 0.5);

            // sem quadros recentes: inválido, nunca "0 FPS" presumido nem último valor congelado
            FpsReading old = fs.Read(200.0, 0);
            Runner.Check("app parado = leitura inválida", !old.Valid && old.Fps == 0);
            Runner.Check("sem eventos = inválida", !new FrameStats(1, 2, 100).Read(5, 0).Valid);

            // janela: só conta quadros dos últimos 1 s
            FrameStats w = new FrameStats(1.0, 5.0, 2400);
            for (int i = 0; i < 30; i++) w.Add(i * (1.0 / 30));         // 30 FPS entre t=0 e 1
            for (int i = 0; i < 120; i++) w.Add(10 + i / 120.0);          // 120 FPS entre 10 e 11
            Runner.Near("janela usa só o último segundo", w.Read(10.999, 0).Fps, 120.0, 1.0);

            // timestamps fora de ordem/duplicados são descartados
            FrameStats d = new FrameStats(1, 2, 100);
            d.Add(1.0); d.Add(1.0); d.Add(0.5); d.Add(1.1);
            Runner.Eq("descarta duplicado/retrocesso", d.Read(1.1, 0).Frames, 2);

            Runner.Near("Low1Pct de lista vazia", FrameStats.Low1Pct(new List<double>()), 0, 0.0001);
            Runner.Near("Low1Pct com 1 quadro", FrameStats.Low1Pct(new List<double> { 20.0 }), 50.0, 0.001);
        }

        public static void SelectorTests()
        {
            var c = new List<FpsSelector.Candidate>();
            c.Add(new FpsSelector.Candidate { Pid = 1, Name = "dwm", Fps = 144 });
            c.Add(new FpsSelector.Candidate { Pid = 2, Name = "game", Fps = 90 });
            c.Add(new FpsSelector.Candidate { Pid = 3, Name = "chrome", Fps = 60 });
            Runner.Eq("primeiro plano vence", FpsSelector.Pick(3, c).Name, "chrome");
            Runner.Eq("ignora dwm; maior FPS", FpsSelector.Pick(99, c).Name, "game");
            Runner.Check("só dwm = nenhum", FpsSelector.Pick(99, new List<FpsSelector.Candidate> { new FpsSelector.Candidate { Pid = 1, Name = "dwm", Fps = 144 } }) == null);
            Runner.Check("primeiro plano parado cai para o melhor", FpsSelector.Pick(3, new List<FpsSelector.Candidate> { new FpsSelector.Candidate { Pid = 3, Name = "chrome", Fps = 0.2 }, new FpsSelector.Candidate { Pid = 2, Name = "game", Fps = 80 } }).Name == "game");
            Runner.Check("ruído abaixo de 5 FPS não é jogo", FpsSelector.Pick(99, new List<FpsSelector.Candidate> { new FpsSelector.Candidate { Pid = 2, Name = "x", Fps = 3 } }) == null);
        }

        public static void EtwLayout()
        {
            Runner.Eq("tamanhos das estruturas ETW (x64)", FpsMonitor.SelfCheck(), "ok");
        }

        public static void Rtss()
        {
            string[] ini = { "[Hotkeys]", "Limit=999", "[Framerate]", "Limit=60", "[Other]", "Limit=5" };
            Runner.Eq("lê só [Framerate]", RtssProfile.ParseLimit(ini), 60);
            Runner.Eq("sem seção = 0", RtssProfile.ParseLimit(new[] { "[Hotkeys]", "Limit=30" }), 0);
            var w = RtssProfile.WithLimit(ini, 144);
            Runner.Eq("escreve na seção certa", RtssProfile.ParseLimit(w), 144);
            Runner.Eq("não toca em outras seções", w[1], "Limit=999");
            Runner.Eq("não toca em outras seções (2)", w[5], "Limit=5");
            var n = RtssProfile.WithLimit(new[] { "[Framerate]", "Other=1" }, 75);
            Runner.Eq("insere Limit na seção existente", RtssProfile.ParseLimit(n), 75);
            var e = RtssProfile.WithLimit(new string[0], 30);
            Runner.Eq("cria seção quando falta", RtssProfile.ParseLimit(e), 30);
            Runner.Eq("limite negativo vira 0", RtssProfile.ParseLimit(RtssProfile.WithLimit(ini, -5)), 0);
        }
    }

    static class HudTests
    {
        public static void Config()
        {
            // configuração salva pela 2.1 (sem ConfigVersion): o item "FPS / Taxa Tela" ligado passa a mostrar o FPS real
            string old = "{\"ShowRefreshFps\":true,\"ShowFrameTime\":true,\"ShowCpu\":true,\"Corner\":\"TopRight\",\"OpacityPct\":70}";
            OverlayConfig c = OverlayConfig.FromJson(old);
            Runner.Eq("versão migrada", c.ConfigVersion, 2);
            Runner.Check("FPS real herda a escolha antiga", c.ShowFps && c.ShowFpsLow);
            Runner.Eq("preserva posição", c.Corner, "TopRight");
            Runner.Eq("preserva opacidade", c.OpacityPct, 70);
            Runner.Eq("atualização padrão", c.RefreshMs, 250);

            string old2 = "{\"ShowRefreshFps\":false,\"ShowFrameTime\":false}";
            OverlayConfig c2 = OverlayConfig.FromJson(old2);
            var pf = OverlayConfig.ProfilesFromJson("{\"Antigo\":" + old2 + ",\"Novo\":{\"ConfigVersion\":2,\"ShowFps\":true}}");
            Runner.Check("perfil antigo migrado", !pf["Antigo"].ShowFps && pf["Antigo"].ConfigVersion == 2);
            Runner.Check("perfil novo preservado", pf["Novo"].ShowFps);
            Runner.Check("quem tinha desligado continua desligado", !c2.ShowFps && !c2.ShowFpsLow);

            OverlayConfig n = new OverlayConfig(); n.Migrate();
            Runner.Check("config nova não é remigrada", n.ShowFps);

            OverlayConfig bad = new OverlayConfig { RefreshMs = 5, OpacityPct = 5, FontSize = 99f, MonitorIndex = -3, Hotkey = "" };
            bad.Sanitize();
            Runner.Eq("limita atualização", bad.RefreshMs, 100);
            Runner.Eq("limita opacidade", bad.OpacityPct, 40);
            Runner.Near("limita fonte", bad.FontSize, 16, 0.001);
            Runner.Eq("monitor negativo", bad.MonitorIndex, 0);
            Runner.Eq("atalho vazio volta ao padrão", bad.Hotkey, "Ctrl+Alt+F10");

            // ida e volta + gravação atômica
            string dir = Path.Combine(Path.GetTempPath(), "wfc-cfg-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(dir);
            string f = Path.Combine(dir, "o.json");
            OverlayConfig a = new OverlayConfig { Corner = "BottomLeft", RefreshMs = 1000, Hotkey = "Ctrl+Shift+F9" };
            OverlayConfig.WriteAtomic(f, new JavaScriptSerializer().Serialize(a));
            OverlayConfig.WriteAtomic(f, new JavaScriptSerializer().Serialize(a));   // segunda vez usa File.Replace
            OverlayConfig b = new JavaScriptSerializer().Deserialize<OverlayConfig>(File.ReadAllText(f));
            Runner.Eq("ida e volta (corner)", b.Corner, "BottomLeft");
            Runner.Eq("ida e volta (refresh)", b.RefreshMs, 1000);
            Runner.Check("sem arquivo .tmp sobrando", !File.Exists(f + ".tmp"));
            Directory.Delete(dir, true);

            OverlayConfig p = new OverlayConfig(); p.ApplyPreset("Minimalista");
            Runner.Check("minimalista: FPS sem extras", p.ShowFps && !p.ShowFpsLow && !p.ShowFrameGraph && !p.ShowRefreshFps && !p.Horizontal);
            p.ApplyPreset("Completa");
            Runner.Check("completa: tudo de FPS", p.ShowFps && p.ShowFpsLow && p.ShowFrameGraph && p.ShowFrameTime && p.ShowRefreshFps);
            p.ApplyPreset("Compacta");
            Runner.Check("compacta: horizontal só com FPS", p.Horizontal && p.ShowFps && !p.ShowFrameGraph);
        }

        public static void Hotkey()
        {
            uint m, v;
            Runner.Check("Ctrl+Alt+F10", HotkeySpec.TryParse("Ctrl+Alt+F10", out m, out v) && m == (HotkeySpec.MOD_CONTROL | HotkeySpec.MOD_ALT) && v == 0x79);
            Runner.Check("ctrl+shift+h", HotkeySpec.TryParse(" ctrl + shift + h ", out m, out v) && m == (HotkeySpec.MOD_CONTROL | HotkeySpec.MOD_SHIFT) && v == 'H');
            Runner.Check("Win+F1", HotkeySpec.TryParse("Win+F1", out m, out v) && m == HotkeySpec.MOD_WIN && v == 0x70);
            Runner.Check("tecla solta é recusada", !HotkeySpec.TryParse("F10", out m, out v));
            Runner.Check("duas teclas é recusado", !HotkeySpec.TryParse("Ctrl+A+B", out m, out v));
            Runner.Check("só modificador é recusado", !HotkeySpec.TryParse("Ctrl+Alt", out m, out v));
            Runner.Check("F25 é recusada", !HotkeySpec.TryParse("Ctrl+F25", out m, out v));
            Runner.Check("vazio", !HotkeySpec.TryParse("", out m, out v));
            Runner.Check("lixo", !HotkeySpec.TryParse("Ctrl+?", out m, out v));
        }

        public static void Lines()
        {
            OverlayConfig cfg = new OverlayConfig(); cfg.ApplyPreset("Completa");
            FpsLimiterStatus st = new FpsLimiterStatus { MonitorHz = 144, RtssInstalled = true, CurrentRtssLimit = 141 };
            HwSnapshot snap = new HwSnapshot();
            List<HudLine> lines = new List<HudLine>();

            // Sem medição real: NUNCA pode aparecer "144", "141" ou "6.9 ms" nas linhas de FPS/FRAME
            OverlayForm.BuildLines(cfg, snap, st, new FpsReading(), "", TimeSpan.Zero, lines);
            HudLine fps = lines.First(l => l.Key == "FPS");
            Runner.Check("sem jogo: FPS é N/D", fps.Value.StartsWith("N/D"), fps.Value);
            Runner.Check("sem jogo: nenhum número de FPS inventado", !fps.Value.Any(char.IsDigit), fps.Value);
            Runner.Check("sem jogo: 1% low N/D", lines.First(l => l.Key == "1% LOW").Value == "N/D");
            Runner.Check("sem jogo: FRAME N/D", lines.First(l => l.Key == "FRAME").Value == "N/D");
            Runner.Check("taxa da tela vem rotulada como TELA", lines.First(l => l.Key == "TELA").Value.StartsWith("144 Hz"));
            Runner.Check("limite do RTSS aparece como limite, não como FPS", lines.First(l => l.Key == "TELA").Value.Contains("limite 141"));

            OverlayForm.BuildLines(cfg, snap, st, new FpsReading(), "Sem permissão para medir FPS: abra o HUD como administrador.", TimeSpan.Zero, lines);
            Runner.Eq("sem admin explica o motivo", lines.First(l => l.Key == "FPS").Value, "N/D (requer admin)");

            FpsReading ok = new FpsReading { Valid = true, Fps = 143.6, AvgFrameMs = 6.96, MaxFrameMs = 14.2, Low1PctFps = 98.2, Process = "jogo", RecentFrameMs = new double[] { 7, 7, 8 } };
            OverlayForm.BuildLines(cfg, snap, st, ok, "", TimeSpan.Zero, lines);
            Runner.Eq("FPS medido", lines.First(l => l.Key == "FPS").Value, "144");
            Runner.Eq("1% low medido", lines.First(l => l.Key == "1% LOW").Value, "98");
            Runner.Check("frame time medido", lines.First(l => l.Key == "FRAME").Value.StartsWith("7.0 ms") || lines.First(l => l.Key == "FRAME").Value.StartsWith("7,0 ms"), lines.First(l => l.Key == "FRAME").Value);
            Runner.Check("gráfico presente", lines.Any(l => l.Graph != null && l.Graph.Length == 3));

            cfg.Horizontal = true;
            OverlayForm.BuildLines(cfg, snap, st, ok, "", TimeSpan.Zero, lines);
            Runner.Check("horizontal não tem gráfico", !lines.Any(l => l.Graph != null));

            Runner.Check("cor verde >= 55 FPS", OverlayForm.FpsColor(60) == Theme.Green);
            Runner.Check("cor vermelha < 30 FPS", OverlayForm.FpsColor(20) == Theme.Red);

            // GPU sem contador = N/D, nunca 0%
            cfg = new OverlayConfig(); cfg.ShowGpu = true; cfg.ShowFps = false; cfg.ShowFpsLow = false; cfg.ShowFrameTime = false; cfg.ShowRefreshFps = false;
            OverlayForm.BuildLines(cfg, new HwSnapshot { GpuUsagePct = null }, st, new FpsReading(), "", TimeSpan.Zero, lines);
            Runner.Eq("GPU sem sensor", lines.First(l => l.Key == "GPU").Value, "N/D");
        }
    }

    static class FolderTests
    {
        static Entry E(Action<Entry> f) { Entry e = new Entry { Name = "x", Path = "/tmp/x", IsDir = true }; f(e); return e; }

        public static void Classify()
        {
            Entry empty = E(delegate(Entry e) { e.Measured = true; e.Files = 0; });
            Scanner.Classify(empty);
            Runner.Check("pasta lida por inteiro e vazia = pode apagar", empty.Bucket == Bucket.Useless && empty.VerifiedEmpty, empty.Bucket.ToString());

            Entry denied = E(delegate(Entry e) { e.Measured = true; e.Files = 0; e.AccessError = true; });
            Scanner.Classify(denied);
            Runner.Check("acesso negado NÃO é vazia", denied.Bucket != Bucket.Useless && !denied.VerifiedEmpty, denied.Bucket.ToString());
            Runner.Check("acesso negado explica o motivo", denied.Reasons.Any(r => r.Contains("negou acesso")));

            Entry links = E(delegate(Entry e) { e.Measured = true; e.Files = 0; e.SkippedLinks = 3; });
            Scanner.Classify(links);
            Runner.Check("só atalhos/junções NÃO é vazia", links.Bucket != Bucket.Useless && !links.VerifiedEmpty, links.Bucket.ToString());

            Entry unmeasured = E(delegate(Entry e) { e.Measured = false; e.Files = 0; });
            Scanner.Classify(unmeasured);
            Runner.Check("pasta ainda não medida NÃO é vazia", unmeasured.Bucket != Bucket.Useless && !unmeasured.VerifiedEmpty, unmeasured.Bucket.ToString());

            Entry junction = E(delegate(Entry e) { e.Measured = true; e.Files = 0; e.IsJunction = true; });
            Scanner.Classify(junction);
            Runner.Check("junção nunca é apagável", junction.Bucket == Bucket.Keep);

            Entry withFiles = E(delegate(Entry e) { e.Measured = true; e.Files = 4; e.Size = 100; });
            Scanner.Classify(withFiles);
            Runner.Check("pasta com arquivos não é vazia", !withFiles.VerifiedEmpty);
        }

        public static void EmptyScanTests(string tmp)
        {
            string root = Path.Combine(tmp, "scan");
            Directory.CreateDirectory(Path.Combine(root, "a", "b", "c"));           // árvore toda vazia
            Directory.CreateDirectory(Path.Combine(root, "keep", "sub"));
            File.WriteAllText(Path.Combine(root, "keep", "file.txt"), "x");          // tem arquivo
            Directory.CreateDirectory(Path.Combine(root, "keep", "emptychild"));     // vazia dentro de pasta com arquivo
            Directory.CreateDirectory(Path.Combine(root, "linkonly"));
            Directory.CreateDirectory(Path.Combine(root, "target"));
            File.WriteAllText(Path.Combine(root, "target", "t.txt"), "t");
            bool symlinkOk = false;
            try { symlinkOk = MakeSymlink(Path.Combine(root, "target"), Path.Combine(root, "linkonly", "lnk")); } catch { }

            EmptyScan.Result res = EmptyScan.Find(new[] { root });
            var set = new HashSet<string>(res.Dirs, StringComparer.Ordinal);
            Runner.Check("acha a árvore vazia mais alta (a)", set.Contains(Path.Combine(root, "a")), string.Join(";", res.Dirs.ToArray()));
            Runner.Check("não lista filhas de uma vazia (a/b)", !set.Contains(Path.Combine(root, "a", "b")));
            Runner.Check("acha vazia dentro de pasta com arquivo", set.Contains(Path.Combine(root, "keep", "emptychild")));
            Runner.Check("acha subpasta vazia sem arquivos (keep/sub)", set.Contains(Path.Combine(root, "keep", "sub")));
            Runner.Check("pasta com arquivo não entra", !set.Contains(Path.Combine(root, "keep")));
            Runner.Check("a raiz escolhida nunca entra", !set.Contains(root));
            if (symlinkOk) Runner.Check("pasta que só tem um atalho NÃO é vazia", !set.Contains(Path.Combine(root, "linkonly")));
            else Console.WriteLine("  (aviso: symlink não pôde ser criado neste ambiente; verificação pulada)");

            // pasta protegida pelo usuário nunca é apagada, nem como "vazia"
            string prot = Path.Combine(root, "p1"); Directory.CreateDirectory(prot);
            Protect.Add(prot);
            Runner.Check("pasta protegida fica de fora", !EmptyScan.Find(new[] { root }).Dirs.Contains(prot));
            Runner.Eq("DeleteTree não apaga protegida", EmptyScan.DeleteTree(prot), 0);
            Runner.Check("protegida continua existindo", Directory.Exists(prot));
            Protect.Remove(prot);

            // DeleteTree: apaga de baixo para cima; se alguém criou um arquivo entre a busca e a exclusão, a pasta fica
            string a = Path.Combine(root, "a");
            File.WriteAllText(Path.Combine(a, "b", "c", "late.txt"), "criado depois da busca");
            EmptyScan.DeleteTree(a);
            Runner.Check("arquivo novo impede a exclusão", File.Exists(Path.Combine(a, "b", "c", "late.txt")));
            File.Delete(Path.Combine(a, "b", "c", "late.txt"));
            Runner.Check("agora apaga a árvore vazia", EmptyScan.DeleteTree(a) == 3 && !Directory.Exists(a));

            // Recycle.Trash respeita proteção do usuário (defesa em profundidade, além do filtro da tela)
            string prot2 = Path.Combine(root, "p2"); Directory.CreateDirectory(prot2); File.WriteAllText(Path.Combine(prot2, "f"), "1");
            Protect.Add(prot2);
            Runner.Check("Trash recusa pasta protegida", Recycle.Trash(prot2) != null && Directory.Exists(prot2));
            Runner.Check("Trash recusa pasta com item protegido dentro", Recycle.Trash(root) != null && Directory.Exists(prot2));
            Protect.Remove(prot2);

            // Scanner.Remeasure em pasta real
            ScanJob job = new ScanJob();
            Entry er = new Entry { Name = "emptychild", Path = Path.Combine(root, "keep", "emptychild"), IsDir = true };
            Scanner.Remeasure(er, job);
            Runner.Check("medição real: vazia verificada", er.VerifiedEmpty && er.Bucket == Bucket.Useless, er.Bucket.ToString());
            Entry ek = new Entry { Name = "keep", Path = Path.Combine(root, "keep"), IsDir = true };
            Scanner.Remeasure(ek, job);
            Runner.Check("medição real: pasta com arquivo", ek.Files == 1 && !ek.VerifiedEmpty);
            if (symlinkOk)
            {
                Entry el = new Entry { Name = "linkonly", Path = Path.Combine(root, "linkonly"), IsDir = true };
                Scanner.Remeasure(el, job);
                Runner.Check("medição real: só atalho => não apagável como vazia", el.Files == 0 && el.SkippedLinks == 1 && !el.VerifiedEmpty && el.Bucket != Bucket.Useless, el.Bucket + " links=" + el.SkippedLinks);
            }
        }

        static bool MakeSymlink(string target, string link)
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) return false;
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ln", "-s \"" + target + "\" \"" + link + "\"") { UseShellExecute = false });
            p.WaitForExit();
            return p.ExitCode == 0 && Directory.Exists(link);
        }

        public static void GuardTests()
        {
            Environment.SetEnvironmentVariable("SystemRoot", @"C:\Windows");
            Environment.SetEnvironmentVariable("ProgramFiles", @"C:\Program Files");
            Environment.SetEnvironmentVariable("ProgramFiles(x86)", @"C:\Program Files (x86)");
            Environment.SetEnvironmentVariable("ProgramData", @"C:\ProgramData");
            Runner.Check("System32 é sistema", Guard.IsSystem(@"C:\Windows\System32\drivers"));
            Runner.Check("Program Files é sistema", Guard.IsSystem(@"C:\Program Files\App\x"));
            Runner.Check("Program Files (x86) é sistema", Guard.IsSystem(@"C:\Program Files (x86)\App"));
            Runner.Check("ProgramData\\Microsoft é sistema", Guard.IsSystem(@"C:\ProgramData\Microsoft\Windows"));
            Runner.Check("Windows\\Temp pode ser limpo", !Guard.IsSystem(@"C:\Windows\Temp\abc"));
            Runner.Check("pasta comum não é sistema", !Guard.IsSystem(@"C:\Users\ana\Documents\projeto"));
            Runner.Check("raiz de disco é raiz", Guard.IsRoot(@"C:\"));
        }
    }

    static class V23Tests
    {
        public static void WinAndTweaks()
        {
            Runner.Check("build 22000 = Windows 11", WinInfo.FromBuild(22000).IsWin11);
            Runner.Check("build 22631 = Windows 11", WinInfo.FromBuild(22631).IsWin11 && !WinInfo.FromBuild(22631).IsWin10);
            Runner.Check("build 19045 = Windows 10", WinInfo.FromBuild(19045).IsWin10 && !WinInfo.FromBuild(19045).IsWin11);
            Runner.Check("build 0 não é nenhum", !WinInfo.FromBuild(0).IsWin10 && !WinInfo.FromBuild(0).IsWin11);

            // política que deixa o botão de Widgets cinza ("gerenciado pela organização")
            Runner.Check("AllowNewsAndInterests=0 bloqueia", WinInfo.IsBlocking("AllowNewsAndInterests", 0));
            Runner.Check("AllowNewsAndInterests=1 não bloqueia", !WinInfo.IsBlocking("AllowNewsAndInterests", 1));
            Runner.Check("EnableFeeds=0 bloqueia", WinInfo.IsBlocking("EnableFeeds", 0));
            Runner.Check("PolicyManager value=0 bloqueia", WinInfo.IsBlocking("value", 0));
            Runner.Check("valor desconhecido não bloqueia", !WinInfo.IsBlocking("Outro", 0));

            List<Tweak> w11 = Optimizer.All(WinInfo.FromBuild(22631)), w10 = Optimizer.All(WinInfo.FromBuild(19045));
            Runner.Check("Win 11 mostra Widgets", w11.Any(t => t.Id == "restore_widgets"));
            Runner.Check("Win 11 NÃO mostra Clima do Win 10", !w11.Any(t => t.Id == "restore_feeds"));
            Runner.Check("Win 10 mostra Clima e Notícias", w10.Any(t => t.Id == "restore_feeds"));
            Runner.Check("Win 10 NÃO mostra Widgets/Snap/barra à esquerda do Win 11", !w10.Any(t => t.Id == "restore_widgets" || t.Id == "restore_snap" || t.Id == "taskbar_left"));
            Runner.Check("opções comuns aparecem nos dois", w10.Any(t => t.Id == "gamemode") && w11.Any(t => t.Id == "gamemode"));
            Runner.Check("nenhuma opção só-Win11 vaza para Win 10", w10.All(t => t.Os != 11) && w11.All(t => t.Os != 10));
            Runner.Check("ids únicos", w11.Select(t => t.Id).Distinct().Count() == w11.Count);
        }

        public static void Drivers()
        {
            DateTime now = new DateTime(2026, 12, 18);
            Runner.Eq("erro do dispositivo vence", DriverAudit.Classify(43, true, "DISPLAY", now, now, "NVIDIA"), "Com problema");
            Runner.Eq("sem assinatura", DriverAudit.Classify(0, false, "NET", now, now, "X"), "Sem assinatura");
            Runner.Eq("driver de vídeo de 4 anos é antigo", DriverAudit.Classify(0, true, "DISPLAY", now.AddDays(-4 * 365), now, "NVIDIA"), "Antigo");
            Runner.Eq("driver de vídeo recente OK", DriverAudit.Classify(0, true, "DISPLAY", now.AddDays(-200), now, "NVIDIA"), "OK");
            Runner.Eq("driver Microsoft antigo não alarma", DriverAudit.Classify(0, true, "NET", now.AddDays(-5 * 365), now, "Microsoft"), "OK");
            Runner.Eq("classe não crítica antiga OK", DriverAudit.Classify(0, true, "MOUSE", now.AddDays(-6 * 365), now, "Logitech"), "OK");
            Runner.Eq("data desconhecida não vira antigo", DriverAudit.Classify(0, true, "DISPLAY", DateTime.MinValue, now, "AMD"), "OK");
            Runner.Check("texto do código 43", DriverAudit.ProblemText(43).Contains("43"));
            Runner.Eq("sem erro = sem texto", DriverAudit.ProblemText(0), "");
        }

        public static void HudCores()
        {
            List<string> inst = GpuCounters.CpuInstances(new[] { "_Total", "0,_Total", "0,10", "0,2", "0,0", "1,0", "0,1" });
            Runner.Eq("instâncias ordenadas sem agregados", string.Join("|", inst.ToArray()), "0,0|0,1|0,2|0,10|1,0");
            Runner.Eq("CPU Core #3", GpuCounters.CoreTempIndex("CPU Core #3"), 3);
            Runner.Eq("Core #12 (SMU)", GpuCounters.CoreTempIndex("Core #12 (SMU)"), 12);
            Runner.Eq("Core Max não é núcleo", GpuCounters.CoreTempIndex("Core Max"), -1);
            Runner.Eq("CPU Package não é núcleo", GpuCounters.CoreTempIndex("CPU Package"), -1);
            Runner.Eq("Distance to TjMax não é núcleo", GpuCounters.CoreTempIndex("CPU Core #1 Distance to TjMax"), -1);

            GpuCounters.SmiReading r = GpuCounters.ParseSmi("63, 1850, 41, 2048, 8192, 187.45, 55");
            Runner.Check("smi potência", r.PowerW.HasValue && Math.Abs(r.PowerW.Value - 187.45) < 0.01);
            Runner.Check("smi ventoinha", r.FanPct.HasValue && Math.Abs(r.FanPct.Value - 55) < 0.01);
            GpuCounters.SmiReading na = GpuCounters.ParseSmi("63, 1850, 41, 2048, 8192, [N/A], [N/A]");
            Runner.Check("[N/A] vira null, nunca 0", !na.PowerW.HasValue && !na.FanPct.HasValue);
            Runner.Check("smi antigo (5 campos) continua válido", GpuCounters.ParseSmi("63, 1850, 41, 2048, 8192").TempC == 63);

            OverlayConfig cfg = new OverlayConfig(); cfg.ApplyPreset("Minimalista");
            Runner.Check("Minimalista não liga detalhes", !cfg.NeedsDetail());
            cfg.ShowCoreBars = true; cfg.ShowCoreList = true; cfg.ShowCoreTemp = true; cfg.ShowGpuPower = true; cfg.ShowNet = true; cfg.ShowDiskActivity = true;
            Runner.Check("NeedsDetail liga a coleta", cfg.NeedsDetail());

            HwSnapshot snap = new HwSnapshot();
            List<HudLine> lines = new List<HudLine>();
            OverlayForm.BuildLines(cfg, snap, null, new FpsReading(), "", TimeSpan.Zero, lines);
            Runner.Check("sem contador por thread: barras = N/D, sem zeros inventados", lines.Any(l => l.Key == "THREADS" && l.Value == "N/D") && !lines.Any(l => l.Bars != null));
            Runner.Check("sem sensor de núcleo: N/D", lines.Any(l => l.Key == "NÚCLEOS" && l.Value.StartsWith("N/D")));
            Runner.Check("sem potência da GPU não aparece W", !lines.Where(l => l.Key == "GPU").Any(l => l.Value.Contains(" W")));

            snap.CoreUsage = new double[] { 10, 95, 40 }; snap.CoreClockMhz = new int[] { 4200, 5100, 0 };
            snap.CoreTempC = new double?[] { 61, null, 64 };
            snap.GpuPowerW = 187; snap.NetDownBps = 2 * 1048576; snap.NetUpBps = 1024; snap.DiskActivityPct = 12;
            snap.CpuTempC = 55; snap.CpuTempSource = "ACPI (zona térmica da placa-mãe)"; snap.CpuTempApprox = true;
            OverlayForm.BuildLines(cfg, snap, null, new FpsReading(), "", TimeSpan.Zero, lines);
            Runner.Check("barras com 3 threads", lines.Any(l => l.Bars != null && l.Bars.Length == 3));
            Runner.Eq("lista por thread: T1", lines.First(l => l.Key == "T1").Value.Substring(0, 3), "95%");
            Runner.Check("T2 sem clock não inventa GHz", !lines.First(l => l.Key == "T2").Value.Contains("GHz"));
            Runner.Check("temp por núcleo só dos que têm sensor", lines.First(l => l.Key == "NÚCLEOS").Value == "61 64 °C");
            Runner.Check("temperatura ACPI marcada como aproximada (~)", lines.First(l => l.Key == "CPU").Value.Contains("~55"));
            Runner.Check("rede formatada", lines.First(l => l.Key == "REDE").Value.Contains("↓"));
            Runner.Check("potência da GPU", lines.Where(l => l.Key == "GPU").Any(l => l.Value.Contains("187 W")));

            cfg.Horizontal = true;
            OverlayForm.BuildLines(cfg, snap, null, new FpsReading(), "", TimeSpan.Zero, lines);
            Runner.Check("horizontal não tem barras nem lista por thread", !lines.Any(l => l.Bars != null) && !lines.Any(l => l.Key == "T0"));
        }

        public static void WholeDisk()
        {
            Runner.Check("C:\\ é raiz de disco", Scanner.IsDriveRoot("C:\\"));
            Runner.Check("D: é raiz de disco", Scanner.IsDriveRoot("D:"));
            Runner.Check("C:\\Users não é raiz", !Scanner.IsDriveRoot("C:\\Users"));
            Runner.Check("vazio não é raiz", !Scanner.IsDriveRoot(""));
            Runner.Eq("um disco", Scanner.DescribeRoots(new[] { "C:\\" }), "Disco C:\\ inteiro");
            Runner.Check("vários discos = computador inteiro", Scanner.DescribeRoots(new[] { "C:\\", "D:\\" }).StartsWith("Computador inteiro"));
            Runner.Eq("pasta comum mostra o caminho", Scanner.DescribeRoots(new[] { "/tmp/x" }), "/tmp/x");
        }
    }

    static class MetaTests
    {
        public static void All()
        {
            Runner.Check("SemVer 2.2.0 > 2.1.0", SemVer.Parse("2.2.0").CompareTo(SemVer.Parse("2.1.0")) > 0);
            Runner.Check("SemVer v2.10.0 > v2.9.9", SemVer.Parse("v2.10.0").CompareTo(SemVer.Parse("v2.9.9")) > 0);
            Runner.Check("estável > pré-release", SemVer.Parse("2.2.0").CompareTo(SemVer.Parse("2.2.0-rc.1")) > 0);
            Runner.Check("rc.2 > rc.1", SemVer.Parse("2.2.0-rc.2").CompareTo(SemVer.Parse("2.2.0-rc.1")) > 0);
            Runner.Check("tag inválida = null", SemVer.Parse("lixo") == null);

            string ver = Assembly.GetExecutingAssembly().GetName().Version.ToString();
            Runner.Eq("AssemblyVersion", ver, "4.5.0.0");
            Runner.Eq("Updater.CurrentVersion", Updater.CurrentVersion(), "4.5.0");

            string ch = Path.Combine(Runner.RepoRoot, "CHANGELOG.md");
            if (File.Exists(ch))
            {
                string[] lines = File.ReadAllLines(ch, Encoding.UTF8);
                string first = lines.FirstOrDefault(l => l.StartsWith("## "));
                Runner.Eq("primeira seção do CHANGELOG", (first ?? "").Trim(), "## 4.5.0");
            }
            else Runner.Check("CHANGELOG.md existe", false, ch);

            string readme = Path.Combine(Runner.RepoRoot, "README.md");
            if (File.Exists(readme)) Runner.Check("README cita 4.5", File.ReadAllText(readme, Encoding.UTF8).Contains("4.5"));
            Runner.Eq("WhatsNew.Version = versão do programa", WhatsNew.Version, Updater.CurrentVersion());
        }
    }

    static class BenchTests
    {
        public static void All()
        {
            // 100 quadros de 10 ms => 100 FPS exatos; telemetria não entra (só tempos de quadro)
            var ms = new List<double>(); for (int i = 0; i < 100; i++) ms.Add(10.0);
            FrameSummary f = BenchMath.Summarize(ms);
            Runner.Near("FPS médio", f.AvgFps, 100.0, 0.001);
            Runner.Near("tempo de render", f.RenderSeconds, 1.0, 0.0001);
            Runner.Near("1% low constante", f.Low1PctFps, 100.0, 0.001);
            ms.Add(50.0);
            f = BenchMath.Summarize(ms);
            Runner.Near("pior quadro", f.MaxFrameMs, 50.0, 0.001);
            Runner.Check("1% low cai com engasgo", f.Low1PctFps < 40.0, f.Low1PctFps.ToString());
            Runner.Check("lista vazia", BenchMath.Summarize(new List<double>()).Frames == 0);

            Runner.Check("V-Sync 144 Hz detectado", BenchMath.LooksVsyncLimited(143.2, 144));
            Runner.Check("750 FPS não é V-Sync", !BenchMath.LooksVsyncLimited(750, 144));
            Runner.Check("60 Hz detectado", BenchMath.LooksVsyncLimited(59.9, 60));
            Runner.Check("GDI Generic é software", BenchMath.IsSoftwareRenderer("GDI Generic"));
            Runner.Check("vazio é software", BenchMath.IsSoftwareRenderer(""));
            Runner.Check("GeForce é hardware", !BenchMath.IsSoftwareRenderer("NVIDIA GeForce RTX 4070/PCIe/SSE2"));

            float[] v, c; BenchMath.BuildTriangles(500, out v, out c);
            float[] v2, c2; BenchMath.BuildTriangles(500, out v2, out c2);
            Runner.Eq("vértices", v.Length, 500 * 3 * 2);
            Runner.Eq("cores", c.Length, 500 * 3 * 4);
            Runner.Check("carga determinística (resultados comparáveis)", v.SequenceEqual(v2) && c.SequenceEqual(c2));
        }
    }

    static class V26Tests
    {
        public static void All()
        {
            // 1. Temas (Padrão, Branco, Preto, AMOLED #000000)
            ThemeMode before = Theme.CurrentMode;
            Theme.Apply(ThemeMode.Amoled, false);
            Runner.Check("AMOLED fundo #000000", Theme.Bg.R == 0 && Theme.Bg.G == 0 && Theme.Bg.B == 0);
            Theme.Apply(ThemeMode.Branco, false);
            Runner.Check("Branco é tema claro", Theme.IsLight && Theme.Bg.R > 200);
            Theme.Apply(ThemeMode.Preto, false);
            Runner.Check("Preto é tema escuro", !Theme.IsLight && Theme.Bg.R < 20);
            Theme.Apply(ThemeMode.Padrao, AccentMode.Roxo, false);
            Runner.Check("Cor de destaque Roxo aplicada", Theme.CurrentAccent == AccentMode.Roxo && Theme.Accent.R == 168);
            Theme.Apply(before, AccentMode.Ciano, false);

            // 2. Treemap layout
            var nodes = new List<TreemapNode>
            {
                new TreemapNode { Name = "A", Size = 500 },
                new TreemapNode { Name = "B", Size = 300 },
                new TreemapNode { Name = "C", Size = 200 }
            };
            TreemapView.LayoutSquarified(nodes, new System.Drawing.RectangleF(0, 0, 1000, 500));
            Runner.Check("Treemap calcula retângulos válidos", nodes.All(n => n.Rect.Width > 10 && n.Rect.Height > 10));

            // 3. Diagnóstico inteligente
            HwSnapshot snap = new HwSnapshot
            {
                CpuName = "Test CPU", CpuUsagePct = 95, CpuClockMhz = 2000, CpuMaxClockMhz = 4000,
                CpuTempC = 89, RamUsagePct = 92, RamUsedBytes = 15L << 30, RamTotalBytes = 16L << 30,
                VramUsedBytes = 7L << 30, VramTotalBytes = 8L << 30
            };
            List<DiagFinding> diag = Diagnostics.Analyze(snap, new List<DriverItem>(), new List<GpuRow>());
            Runner.Check("Diagnóstico detecta CPU crítica", diag.Any(d => d.Category == "CPU" && d.Severity == "Crítico"));
            Runner.Check("Diagnóstico detecta Temperatura crítica", diag.Any(d => d.Category == "Temperatura" && d.Severity == "Crítico"));
            Runner.Check("Diagnóstico detecta RAM crítica", diag.Any(d => d.Category == "RAM" && d.Severity == "Crítico"));
            Runner.Check("Diagnóstico detecta VRAM crítica", diag.Any(d => d.Category == "VRAM" && d.Severity == "Crítico"));

            // 4. Modo Gamer (perfis e sessões)
            GameMode.SaveProfile(new GameMode.GameProfile { Name = "TestGame", Exe = "testgame_v26", TargetFps = 144 });
            Runner.Check("Modo Gamer salva perfil", GameMode.LoadProfiles().Any(p => p.Exe == "testgame_v26" && p.TargetFps == 144));
            GameMode.RecordSession(new GameMode.GameSession { GameName = "TestGame", Exe = "testgame_v26", DurationSec = 120, AvgCpuPct = 45.5 });
            Runner.Check("Modo Gamer registra sessão", GameMode.LoadSessions().Any(s => s.Exe == "testgame_v26" && s.DurationSec == 120));

            // 5. HUD MetricOrder
            OverlayConfig cfg = new OverlayConfig { ShowFps = false, ShowFpsLow = false, ShowFrameTime = false, ShowRefreshFps = false, ShowCpu = true, ShowRam = true, MetricOrder = "RAM,CPU" };
            var lines = new List<HudLine>();
            OverlayForm.BuildLines(cfg, snap, null, new FpsReading(), "", TimeSpan.Zero, lines);
            Runner.Check("HUD respeita MetricOrder personalizado", lines.Count >= 2 && lines[0].Key == "RAM" && lines[1].Key == "CPU");
        }
    }

    static class V31Tests
    {
        public static void All()
        {
            // estatística do teste de velocidade: descarta fatias lentas (30%) e as mais rápidas (10%)
            List<double> sl = new List<double> { 10, 100, 100, 100, 100, 100, 100, 100, 100, 900 };
            Runner.Near("Robust ignora pico e começo lento", NetTest.Robust(sl), 100, 0.01);
            Runner.Near("Robust com poucas fatias = média", NetTest.Robust(new List<double> { 50, 150 }), 100, 0.01);
            Runner.Near("Robust vazio = 0", NetTest.Robust(new List<double>()), 0, 0.001);

            SpeedResult r = new SpeedResult { PingMs = 20, LoadedPingDownMs = 30, LoadedPingUpMs = 25, DownMbps = 200, UpMbps = 50 };
            Runner.Eq("Bufferbloat nota A (+10 ms)", r.BloatGrade, "A");
            r.LoadedPingDownMs = 150; Runner.Eq("Bufferbloat nota D (+130 ms)", r.BloatGrade, "D");
            r.LoadedPingDownMs = -1; r.LoadedPingUpMs = -1; Runner.Eq("Sem medição sob carga = sem nota", r.BloatGrade, "");
            Runner.Check("Veredito positivo", NetTest.Verdict(new SpeedResult { PingMs = 15, JitterMs = 2, DownMbps = 300, UpMbps = 40 }).StartsWith("Ótima"));
            Runner.Check("Veredito alerta jogos com ping alto", NetTest.Verdict(new SpeedResult { PingMs = 120, JitterMs = 2, DownMbps = 300, UpMbps = 40 }).Contains("jogos"));

            // leitor de logs
            string txt = "[2026-12-01 10:00:00] [INFO] [Rede] Teste de velocidade — ↓ 100 Mbps\r\n[2026-12-01 10:05:00] [ERROR] [HUD] Tick\r\nSystem.Exception: x\r\n  at A.B()\r\n\r\n";
            List<LogEntry> le = LogReader.Parse(txt, "teste");
            Runner.Eq("LogReader: 2 entradas", le.Count, 2);
            Runner.Check("LogReader: separa operação e mensagem", le[0].Operation == "Teste de velocidade" && le[0].Message.StartsWith("↓"));
            Runner.Check("LogReader: guarda a pilha do erro", le[1].Level == "ERROR" && le[1].Detail.Contains("System.Exception") && le[1].Detail.Contains("A.B()"));

            // histórico
            HistoryLog.Clear();
            Runner.Eq("Histórico limpo", HistoryLog.All().Count, 0);
            HistoryLog.Add("Limpeza", "Teste", "alvo", "Sucesso", "a", "b", true, "", "recycle_bin");
            Runner.Check("Resumo do histórico cita 1 operação", HistoryLog.Summary(HistoryLog.All()).StartsWith("1 operações"));
            HistoryLog.Clear();

            // HUD v3.1
            OverlayConfig c = new OverlayConfig { CornerRadius = 99, ScalePct = 5, BgStyle = "xyz" };
            c.Sanitize();
            Runner.Check("HUD sanitiza cantos, escala e fundo", c.CornerRadius == 20 && c.ScalePct == 70 && c.BgStyle == "Vidro");
            Color cc;
            Runner.Check("Cor hex válida", OverlayConfig.TryParseHex("#22D3EE", out cc) && cc.R == 0x22 && cc.G == 0xD3 && cc.B == 0xEE);
            Runner.Check("Cor hex inválida", !OverlayConfig.TryParseHex("#12", out cc) && !OverlayConfig.TryParseHex("zzzzzz", out cc));
            c.AccentName = "Personalizada"; c.AccentHex = "#102030";
            Runner.Check("Cor própria vira destaque", c.AccentColor().R == 0x10 && c.AccentColor().B == 0x30);
            c.ApplyPreset("Competitivo"); Runner.Check("Preset Competitivo: horizontal sem cabeçalho", c.Horizontal && !c.ShowHeader);
            c.ApplyPreset("Completa"); Runner.Check("Preset Completa religa o cabeçalho", c.ShowHeader && !c.Horizontal);
            c.ApplyPreset("Streamer"); Runner.Check("Preset Streamer: vertical com gráfico", !c.Horizontal && c.ShowFrameGraph);
            c.FontSize = 10; c.ScalePct = 200; Runner.Near("Escala dobra a fonte", c.Fs(), 20, 0.01);
            OverlayConfig back = OverlayConfig.FromJson(new JavaScriptSerializer().Serialize(c));
            Runner.Check("Campos novos sobrevivem ao JSON", back != null && back.ScalePct == 200 && back.AccentHex == "#102030");
            OverlayConfig old = OverlayConfig.FromJson("{\"ConfigVersion\":2,\"FontSize\":10}");
            Runner.Check("JSON antigo (3.0) mantém visual padrão", old != null && old.BgStyle == "Vidro" && old.ShowHeader && old.ColorByLoad && old.CornerRadius == 8);

            // cores por carga desligadas
            HwSnapshot snap = new HwSnapshot { CpuUsagePct = 95, RamUsagePct = 95 };
            OverlayConfig nc = new OverlayConfig { ShowFps = false, ShowFpsLow = false, ShowFrameTime = false, ShowRefreshFps = false, ShowClock = false, ColorByLoad = false, ShowCpu = true, ShowRam = true };
            var lines = new List<HudLine>();
            OverlayForm.BuildLines(nc, snap, null, new FpsReading(), "", TimeSpan.Zero, lines);
            Runner.Check("Sem cores por carga: RAM alta não fica vermelha", lines.Count > 0 && lines.All(l => l.Color.ToArgb() != Theme.Red.ToArgb()));

            // temas
            ThemeMode before = Theme.CurrentMode; AccentMode beforeA = Theme.CurrentAccent;
            Theme.Apply(ThemeMode.Nord, AccentMode.Ciano, false);
            Runner.Check("Tema Nord aplicado", Theme.Bg.R == 36 && Theme.Accent.R == 136);
            Theme.Apply(ThemeMode.Grafite, AccentMode.Lima, false);
            Runner.Check("Tema Grafite + cor Lima", Theme.Bg.R == 24 && Theme.Accent.G == 204);
            Theme.Apply(ThemeMode.Oceano, AccentMode.Laranja, false);
            Runner.Check("Tema Oceano + cor Laranja", Theme.Bg.B == 28 && Theme.Accent.R == 249);
            Theme.Apply(ThemeMode.Auto, AccentMode.Ciano, false);
            Runner.Check("Tema Automático resolve para claro ou escuro", Theme.Effective == ThemeMode.Branco || Theme.Effective == ThemeMode.Preto);
            Theme.Apply(before, beforeA, false);


            // v3.1.1: suavização e FPS via RTSS
            Smoother sm = new Smoother();
            Runner.Near("Smoother: primeira leitura passa direto", sm.Next(8, 0.5), 8, 0.001);
            Runner.Near("Smoother: sobe pela metade com alpha 0,5", sm.Next(30, 0.5), 19, 0.001);
            Runner.Near("Smoother alpha 1 = valor cru", new Smoother().Next(42, 1.0), 42, 0.001);
            Runner.Near("Nível 0 = cru", Smoother.AlphaFor(0, 250), 1.0, 0.001);
            Runner.Check("Mesma memória em 100 ms e 250 ms", Math.Abs((1 - Smoother.AlphaFor(1, 100)) * (1 - Smoother.AlphaFor(1, 100)) * (1 - Smoother.AlphaFor(1, 50)) - (1 - Smoother.AlphaFor(1, 250))) < 0.1);

            byte[] mem = new byte[36 + 2 * 1000];
            BitConverter.GetBytes(0x52545353u).CopyTo(mem, 0); BitConverter.GetBytes(0x00020005u).CopyTo(mem, 4);
            BitConverter.GetBytes(1000u).CopyTo(mem, 8); BitConverter.GetBytes(36u).CopyTo(mem, 12); BitConverter.GetBytes(2u).CopyTo(mem, 16);
            Action<int, uint, string, uint, uint, uint> ent = delegate(int i, uint pid, string path, uint t0, uint t1, uint fr)
            {
                int o = 36 + i * 1000;
                BitConverter.GetBytes(pid).CopyTo(mem, o); Encoding.ASCII.GetBytes(path).CopyTo(mem, o + 4);
                BitConverter.GetBytes(t0).CopyTo(mem, o + 268); BitConverter.GetBytes(t1).CopyTo(mem, o + 272); BitConverter.GetBytes(fr).CopyTo(mem, o + 276);
            };
            ent(0, 100, "C:\\Games\\jogo.exe", 10000, 11000, 144);
            ent(1, 200, "C:\\Games\\outro.exe", 10000, 11000, 60);
            FpsReading rt = RtssFps.Parse(mem, 200, 11500);
            Runner.Check("RTSS: escolhe o processo em foco", rt.Valid && rt.Process == "outro" && Math.Abs(rt.Fps - 60) < 0.01);
            rt = RtssFps.Parse(mem, 999, 11500);
            Runner.Check("RTSS: sem foco usa o maior FPS", rt.Valid && rt.Process == "jogo" && Math.Abs(rt.Fps - 144) < 0.01);
            Runner.Check("RTSS: entrada antiga é ignorada", !RtssFps.Parse(mem, 100, 20000).Valid);
            BitConverter.GetBytes(0xDEADu).CopyTo(mem, 0);
            Runner.Check("RTSS: assinatura inválida", !RtssFps.Parse(mem, 100, 11500).Valid);

            // changelog tem a seção 3.1.0 e as notas embutidas citam o teste de velocidade
            Runner.Check("WhatsNew tem conteúdo", WhatsNew.Notes.Contains("Armazenamento") && WhatsNew.Notes.Contains("Discos") && WhatsNew.Notes.Contains("atualização"));
        }
    }

    static class V41Tests
    {
        public static void All()
        {
            // maiores arquivos: mantém só os TopKeep maiores, em ordem
            SizeResult r = new SizeResult();
            List<BigFile> c = new List<BigFile>();
            for (int i = 1; i <= 100; i++) c.Add(new BigFile { Path = "f" + i, Size = i * 1048576L });
            r.OfferTop(c);
            Runner.Eq("top: mantém 60", r.Top.Count, SizeResult.TopKeep);
            Runner.Eq("top: maior primeiro", r.Top[0].Size, 100 * 1048576L);
            Runner.Eq("top: menor mantido", r.Top[r.Top.Count - 1].Size, 41 * 1048576L);
            Runner.Eq("top: TopMin", r.TopMin, 41 * 1048576L);
            r.OfferTop(new List<BigFile> { new BigFile { Path = "x", Size = 500 * 1048576L } });
            Runner.Eq("top: novo gigante entra no topo", r.Top[0].Path, "x");
            Runner.Eq("top: continua 60", r.Top.Count, SizeResult.TopKeep);
            Runner.Check("top: lista vazia é ignorada", Do(delegate { r.OfferTop(new List<BigFile>()); }));

            // texto
            Runner.Eq("Sentence: CAIXA ALTA", Theme.Sentence("LIMPEZA & DISCO"), "Limpeza & disco");
            Runner.Eq("Sentence: já misto não muda", Theme.Sentence("Limpeza"), "Limpeza");
            Runner.Eq("Sentence: vazio", Theme.Sentence(""), "");
            Runner.Eq("Pct: pequeno", Fmt.Pct(3.46), "3,5%");
            Runner.Eq("Pct: grande", Fmt.Pct(36.4), "36%");

            // cores
            Color b0 = Theme.Blend(Color.White, 0, Color.Black), b1 = Theme.Blend(Color.White, 255, Color.Black);
            Runner.Eq("Blend: alfa 0 = fundo", b0.R, (byte)0);
            Runner.Eq("Blend: alfa 255 = topo", b1.R, (byte)255);
            Runner.Check("OnColor: texto escuro sobre claro", Theme.OnColor(Color.White).R < 80);
            Runner.Check("OnColor: texto claro sobre escuro", Theme.OnColor(Color.Black).R > 200);
            Runner.Eq("Pigment: cicla em 8", FileKinds.Pigment(9), FileKinds.Pigment(1));
            Runner.Eq("Pigment: negativo não quebra", FileKinds.Pigment(-1), FileKinds.Pigment(7));

            // trilha e locais
            List<KeyValuePair<string, string>> cr = CrumbBar.Crumbs(@"D:\Jogos\Steam");
            Runner.Eq("trilha: 3 partes", cr.Count, 3);
            Runner.Eq("trilha: raiz acumulada", cr[0].Value, "D:\\");
            Runner.Eq("trilha: última", cr[2].Value, @"D:\Jogos\Steam");
            List<DriveCard> q = DiskSmart.QuickDrives();
            Runner.Check("QuickDrives não lança e tem total > 0", q.All(d => d.Total > 0));
        }

        static bool Do(Action a) { try { a(); return true; } catch { return false; } }
    }

    static class V42Tests
    {
        public static void All()
        {
            // Tokens visuais em escuro e claro
            Theme.Apply(ThemeMode.Padrao, AccentMode.Ciano, false);
            Runner.Check("v4.2: tokens de raio válidos", Theme.RadiusCard >= Theme.RadiusControl && Theme.RadiusControl > 0);
            Runner.Check("v4.2: SuccessBg escuro mantém fundo escuro", Theme.SuccessBg.R < 80 && Theme.SuccessBg.G > Theme.Panel.G);
            Theme.Apply(ThemeMode.Branco, AccentMode.Ciano, false);
            Runner.Check("v4.2: tema claro tem fundo claro nos cards de status", Theme.SuccessBg.R > 180 && Theme.WarnBg.R > 200);
            Theme.Apply(ThemeMode.Padrao, AccentMode.Ciano, false);

            // RowList: preserva cache em atualizações com keepScroll=true e não descarta tudo acima de 160 linhas
            using (var rl = new RowList())
            {
                rl.SetBounds(0, 0, 800, 400);
                Func<int, string, Row> mk = delegate(int i, string val)
                {
                    return new Row { Title = "Item " + i, Sub = "C:\\Pasta\\" + i, SizeText = val, Pill = "OK", PillColor = Theme.Green, Tag = "tag_" + i, Icon = 3 };
                };
                var list1 = new List<Row>();
                for (int i = 0; i < 220; i++) list1.Add(mk(i, "10 MB"));
                rl.SetItems(list1, false);
                RowList.PaintedRows = 0;
                using (var bmp = new Bitmap(800, 400))
                using (var g = Graphics.FromImage(bmp))
                {
                    var m = typeof(System.Windows.Forms.Control).GetMethod("OnPaint", BindingFlags.NonPublic | BindingFlags.Instance);
                    m.Invoke(rl, new object[] { new System.Windows.Forms.PaintEventArgs(g, new Rectangle(0, 0, 800, 400)) });
                }
                int firstPaint = RowList.PaintedRows;
                Runner.Check("v4.2: primeira pintura desenhou linhas visíveis", firstPaint > 0 && firstPaint <= 15);

                // Segunda atualização com keepScroll=true onde só a linha 1 mudou
                var list2 = new List<Row>();
                for (int i = 0; i < 220; i++) list2.Add(mk(i, i == 1 ? "99 MB" : "10 MB"));
                rl.SetItems(list2, true);
                RowList.PaintedRows = 0;
                using (var bmp = new Bitmap(800, 400))
                using (var g = Graphics.FromImage(bmp))
                {
                    var m = typeof(System.Windows.Forms.Control).GetMethod("OnPaint", BindingFlags.NonPublic | BindingFlags.Instance);
                    m.Invoke(rl, new object[] { new System.Windows.Forms.PaintEventArgs(g, new Rectangle(0, 0, 800, 400)) });
                }
                Runner.Check("v4.2: atualização preserva bitmaps inalterados", RowList.PaintedRows == 1, "repintou " + RowList.PaintedRows);
            }

            // Segurança, DriverAudit e HUD v4.2
            DateTime now = new DateTime(2026, 6, 1);
            Runner.Check("v4.2: driver Intel data simbólica 1968 não gera falso alerta",
                DriverAudit.Classify(0, true, "SYSTEM", new DateTime(1968, 7, 18), now, "Intel") == "OK");
            Runner.Check("v4.2: ponte USB antiga não é tratada como driver crítico",
                DriverAudit.Classify(0, true, "USB", now.AddYears(-6), now, "ASMedia") == "OK");
            Runner.Check("v4.2: pasta .ssh e Package Cache protegidas pelo Guard",
                Guard.IsSystem(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh")) &&
                Guard.IsSystem(Path.Combine(Environment.GetEnvironmentVariable("ProgramData") ?? "C:\\ProgramData", "Package Cache")));

            var hud = new OverlayConfig();
            hud.ApplyPreset("Afterburner");
            Runner.Check("v4.2: preset Afterburner aplica SemFundo, contorno e métricas",
                hud.BgStyle == "SemFundo" && hud.TextShadow == 2 && !hud.ShowAccentBar && hud.ShowVramPct);
            hud.TextShadow = 9; hud.TempWarnC = 80; hud.TempCritC = 70;
            hud.Sanitize();
            Runner.Check("v4.2: OverlayConfig.Sanitize limita contorno e faixa térmica",
                hud.TextShadow == 2 && hud.TempCritC >= hud.TempWarnC + 5);
            Runner.Check("v4.2: dispositivo código 22 vira Desativado e não crítico",
                DriverAudit.Classify(22, true, "DISPLAY", now, now, "Microsoft") == "Desativado" &&
                DriverAudit.Classify(24, true, "MONITOR", now, now, "Generic") == "Desconectado" &&
                DriverAudit.Classify(28, true, "SYSTEM", now, now, "Intel") == "Sem driver");
            var smbus = new DriverItem { Device = "Controlador de barramento SM", ErrorCode = 28, HardwareId = "PCI\\VEN_8086&DEV_7A23" };
            DriverAudit.DiagnoseDevice(smbus);
            Runner.Check("v4.2: DiagnoseDevice identifica chipset Intel e gera guia de correção",
                smbus.Hint.Contains("Intel") && smbus.FixSteps.Contains("Chipset"));
            hud.ApplyPreset("Afterburner");
            hud.ApplyPreset("Completa");
            Runner.Check("v4.2: voltar de Afterburner para Completa restaura Vidro e sombra 1",
                hud.BgStyle == "Vidro" && hud.TextShadow == 1 && hud.ShowHeader && hud.ShowBorder);

            Color cc;
            Runner.Check("v4.2: TryParseHex aceita qualquer cor #RRGGBB",
                Theme.TryParseHex("#FF55AA", out cc) && cc.R == 0xFF && cc.G == 0x55 && cc.B == 0xAA);
            Theme.ApplyCustomAccent("#FF55AA", false);
            Runner.Check("v4.2: ApplyCustomAccent define destaque exato",
                Theme.CurrentAccent == AccentMode.Personalizada && Theme.Accent.R == 0xFF && Theme.Accent.G == 0x55);

            // v4.4: troca de tema atualiza Extra/BottomCtl ainda não adicionados ao ListPage e ClearLogs remove logs
            Theme.Apply(ThemeMode.Amoled, AccentMode.Ciano, false);
            using (var lp = new ListPage("Teste", ""))
            {
                var ex = new BufferedPanel { BackColor = Theme.Bg };
                var bot = new BufferedPanel { BackColor = Theme.Panel, Tag = "panel" };
                lp.Extra = ex; lp.BottomCtl = bot;
                Theme.Apply(ThemeMode.Branco, AccentMode.Azul, false);
                lp.RefreshTheme();
                Runner.Eq("v4.4: ListPage.RefreshTheme atualiza Extra desconectado", ex.BackColor.ToArgb(), Theme.Bg.ToArgb());
                Runner.Eq("v4.4: ListPage.RefreshTheme atualiza BottomCtl desconectado", bot.BackColor.ToArgb(), Theme.Panel.ToArgb());
            }
            Crash.Info("Teste", "V44", "linha");
            Runner.Check("v4.4: ClearLogs remove app.log criado", File.Exists(Crash.AppLogPath()) && Crash.ClearLogs() >= 1 && !File.Exists(Crash.AppLogPath()));
            Theme.Apply(ThemeMode.Padrao, AccentMode.Ciano, false);
        }
    }

    static class V40Tests
    {
        static void Write(string p, int bytes, byte fill) { Directory.CreateDirectory(Path.GetDirectoryName(p)); byte[] b = new byte[bytes]; for (int i = 0; i < b.Length; i++) b[i] = fill; File.WriteAllBytes(p, b); }

        public static void All(string tmp)
        {
            // --- treemap squarified: áreas proporcionais, dentro dos limites e sem sobreposição
            Random rnd = new Random(7);
            var nodes = new List<TreemapNode>();
            for (int i = 0; i < 30; i++) nodes.Add(new TreemapNode { Name = "n" + i, Size = 1000 + rnd.Next(1, 900000) });
            var box = new RectangleF(0, 0, 1000, 400);
            TreemapView.LayoutSquarified(nodes, box);
            double totalSize = nodes.Sum(n => (double)n.Size), areaSum = 0; bool inside = true, overlap = false;
            foreach (var n in nodes)
            {
                areaSum += n.Rect.Width * n.Rect.Height;
                if (n.Rect.X < -0.5f || n.Rect.Y < -0.5f || n.Rect.Right > 1000.5f || n.Rect.Bottom > 400.5f) inside = false;
                Runner.Near("treemap: área proporcional ao tamanho", n.Rect.Width * n.Rect.Height / (1000.0 * 400.0), n.Size / totalSize, 0.002);
            }
            Runner.Check("treemap: ocupa toda a área", Math.Abs(areaSum - 400000) < 400);
            Runner.Check("treemap: tudo dentro dos limites", inside);
            for (int i = 0; i < nodes.Count && !overlap; i++)
                for (int j = i + 1; j < nodes.Count; j++)
                {
                    var r = RectangleF.Intersect(nodes[i].Rect, nodes[j].Rect);
                    if (r.Width > 0.6f && r.Height > 0.6f) { overlap = true; break; }
                }
            Runner.Check("treemap: sem sobreposição", !overlap);
            double worst = nodes.Max(n => Math.Max(n.Rect.Width / n.Rect.Height, n.Rect.Height / n.Rect.Width));
            Runner.Check("treemap: blocos próximos de quadrados (pior proporção < 6)", worst < 6, "pior " + worst.ToString("0.0"));
            var one = new List<TreemapNode> { new TreemapNode { Size = 5 } };
            TreemapView.LayoutSquarified(one, new RectangleF(0, 0, 100, 50));
            Runner.Check("treemap: um item ocupa tudo", Math.Abs(one[0].Rect.Width - 100) < 0.01 && Math.Abs(one[0].Rect.Height - 50) < 0.01);
            TreemapView.LayoutSquarified(new List<TreemapNode>(), box);

            // --- categorias de arquivo
            Runner.Eq("tipo: mp4", FileKinds.Of("filme.MP4"), 0);
            Runner.Eq("tipo: png", FileKinds.Of("a.png"), 1);
            Runner.Eq("tipo: zip", FileKinds.Of("x.zip"), 4);
            Runner.Eq("tipo: sem extensão", FileKinds.Of("LEIAME"), FileKinds.Other);
            Runner.Eq("tipo: termina em ponto", FileKinds.Of("a."), FileKinds.Other);
            Runner.Eq("tipo: desconhecido", FileKinds.Of("a.qwerty"), FileKinds.Other);
            Runner.Eq("tipo: nomes e cores batem", FileKinds.Names.Length, FileKinds.Colors.Length);

            // --- medição paralela de pastas
            string root = Path.Combine(tmp, "medir");
            Write(Path.Combine(root, "a", "f1.mp4"), 1000, 1);
            Write(Path.Combine(root, "a", "b", "f2.png"), 500, 2);
            Write(Path.Combine(root, "a", "b", "c", "f3.txt"), 250, 3);
            Write(Path.Combine(root, "z", "f4.bin"), 4096, 4);
            Directory.CreateDirectory(Path.Combine(root, "vazia"));
            string[] roots = { Path.Combine(root, "a"), Path.Combine(root, "z"), Path.Combine(root, "vazia") };
            var res = new SizeResult[3]; for (int i = 0; i < 3; i++) res[i] = new SizeResult();
            foreach (int workers in new int[] { 1, 4 })
            {
                for (int i = 0; i < 3; i++) res[i] = new SizeResult();
                FastFs.MeasureTrees(roots, res, System.Threading.CancellationToken.None, workers);
                Runner.Eq("medição (" + workers + " threads): tamanho de a", res[0].Size, 1750L);
                Runner.Eq("medição (" + workers + " threads): arquivos de a", res[0].Files, 3);
                Runner.Eq("medição (" + workers + " threads): subpastas de a", res[0].Dirs, 2);
                Runner.Eq("medição (" + workers + " threads): tamanho de z", res[1].Size, 4096L);
                Runner.Eq("medição (" + workers + " threads): pasta vazia", res[2].Size, 0L);
                Runner.Check("medição (" + workers + " threads): todas concluídas", res[0].Done && res[1].Done && res[2].Done);
                Runner.Eq("medição: vídeos", res[0].Kinds[0], 1000L);
                Runner.Eq("medição: imagens", res[0].Kinds[1], 500L);
                Runner.Eq("medição: documentos", res[0].Kinds[3], 250L);
                Runner.Check("medição: data mais recente preenchida", res[0].Newest > 0);
            }
            var cancel = new System.Threading.CancellationTokenSource(); cancel.Cancel();
            FastFs.MeasureTrees(roots, new SizeResult[] { new SizeResult(), new SizeResult(), new SizeResult() }, cancel.Token, 2);   // não pode travar
            var listed = new List<FsEntry>();
            Runner.Check("FastFs.List: pasta inexistente = false", !FastFs.List(Path.Combine(root, "nao-existe"), listed));
            Runner.Check("FastFs.List: lista a pasta", FastFs.List(root, listed) && listed.Count == 3 && listed.Count(e => e.IsDir) == 3);

            // --- duplicados (ExtraTools)
            string dd = Path.Combine(tmp, "dups");
            Write(Path.Combine(dd, "orig.bin"), 200000, 9);
            Write(Path.Combine(dd, "sub", "copia.bin"), 200000, 9);
            Write(Path.Combine(dd, "sub", "outro.bin"), 200000, 8);   // mesmo tamanho, conteúdo diferente
            Write(Path.Combine(dd, "pequeno1.bin"), 1000, 5);          // abaixo do mínimo
            Write(Path.Combine(dd, "pequeno2.bin"), 1000, 5);
            File.SetLastWriteTimeUtc(Path.Combine(dd, "orig.bin"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(Path.Combine(dd, "sub", "copia.bin"), new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            var groups = ExtraTools.FindDuplicates(dd, new Op());
            Runner.Eq("duplicados: 1 grupo", groups.Count, 1);
            if (groups.Count == 1)
            {
                Runner.Eq("duplicados: 2 arquivos", groups[0].Files.Count, 2);
                Runner.Eq("duplicados: a mais antiga primeiro (a que fica)", Path.GetFileName(groups[0].Files[0].Path), "orig.bin");
                Runner.Eq("duplicados: espaço recuperável", groups[0].WastedBytes, 200000L);
            }
            Runner.Eq("duplicados: mínimo menor acha os pequenos", ExtraTools.FindDuplicates(dd, new Op(), 512).Count, 2);

            // --- S.M.A.R.T.: vereditos
            Func<DiskRaw, DiskCard> ev = DiskSmart.Evaluate;
            Runner.Eq("smart: saudável", ev(new DiskRaw { Health = 0, Media = "SSD", Temp = 40, Wear = 5 }).Verdict, DiskVerdict.Good);
            Runner.Eq("smart: falha prevista = crítico", ev(new DiskRaw { Health = 0, PredictFail = true }).Verdict, DiskVerdict.Critical);
            Runner.Eq("smart: não saudável = crítico", ev(new DiskRaw { Health = 2 }).Verdict, DiskVerdict.Critical);
            Runner.Eq("smart: desgaste 96% = crítico", ev(new DiskRaw { Health = 0, Media = "SSD", Wear = 96 }).Verdict, DiskVerdict.Critical);
            Runner.Eq("smart: desgaste 85% = atenção", ev(new DiskRaw { Health = 0, Media = "SSD", Wear = 85 }).Verdict, DiskVerdict.Warning);
            Runner.Eq("smart: SSD 75 °C = atenção", ev(new DiskRaw { Health = 0, Media = "SSD", Temp = 75 }).Verdict, DiskVerdict.Warning);
            Runner.Eq("smart: HDD 75 °C = crítico", ev(new DiskRaw { Health = 0, Media = "HDD", Temp = 75 }).Verdict, DiskVerdict.Critical);
            Runner.Eq("smart: erros não corrigidos = atenção", ev(new DiskRaw { Health = 0, ReadErrUncorrected = 3 }).Verdict, DiskVerdict.Warning);
            Runner.Eq("smart: sem dados", ev(new DiskRaw()).Verdict, DiskVerdict.Unknown);
            Runner.Eq("smart: pendrive sem dados", ev(new DiskRaw { Bus = "USB" }).Verdict, DiskVerdict.Unknown);
            DiskCard card = ev(new DiskRaw { Index = 1, Model = "Teste", Health = 0, Media = "SSD", Bus = "NVMe", Size = 500000000000, Temp = 41, Wear = 10, PowerOnHours = 480, Letters = "C:" });
            Runner.Check("smart: métricas preenchidas", card.Metrics.Any(m => m.Key == "Temperatura" && m.Value.StartsWith("41")) && card.Metrics.Any(m => m.Key == "Vida útil restante" && m.Value == "90%"));
            Runner.Check("smart: meta com tipo e unidade", card.Meta.Contains("NVMe") && card.Meta.Contains("C:"));
            Runner.Check("relatório de discos cita o disco", DiskHealthPage.BuildReport(new List<DiskCard> { card }, new List<DriveCard>()).Contains("Teste"));
            var dc = new DriveCard { Letter = "C:", Label = "Sistema", Total = 1000, Free = 100 };
            Runner.Near("unidade: fração usada", dc.UsedFraction, 0.9, 0.0001);
            Runner.Eq("unidade: título", dc.Title, "C:  Sistema");

            // --- trilha de navegação e CSV
            var cr = CrumbBar.Crumbs(@"C:\Users\ana\Downloads");
            Runner.Eq("trilha: 4 pedaços", cr.Count, 4);
            Runner.Eq("trilha: raiz", cr[0].Value, @"C:\");
            Runner.Eq("trilha: acumulado", cr[2].Value, @"C:\Users\ana");
            Runner.Eq("trilha: vazia", CrumbBar.Crumbs("").Count, 0);
            Runner.Eq("csv: simples", StorageMapPageCsv("abc"), "abc");
            Runner.Eq("csv: ponto e vírgula", StorageMapPageCsv("a;b"), "\"a;b\"");
            Runner.Eq("csv: aspas", StorageMapPageCsv("diz \"oi\""), "\"diz \"\"oi\"\"\"");

            // --- 4.0.1: consumo (Início e Armazenamento)
            Runner.Eq("nível pasta: leve", UsageMath.ShareLevel(5), 0);
            Runner.Eq("nível pasta: médio", UsageMath.ShareLevel(20), 1);
            Runner.Eq("nível pasta: pesado", UsageMath.ShareLevel(66), 2);
            Runner.Eq("nível disco: tranquilo", UsageMath.DiskLevel(0.5), 0);
            Runner.Eq("nível disco: atenção", UsageMath.DiskLevel(0.8), 1);
            Runner.Eq("nível disco: quase cheio", UsageMath.DiskLevel(0.95), 2);
            Runner.Eq("pasta no disco: muito", UsageMath.FolderOfDiskLevel(30), 2);
            Runner.Eq("lido: GB com vírgula", UsageMath.ParseSize("19,0 GB liberados (32 itens)"), 20401094656L);
            Runner.Eq("lido: MB", UsageMath.ParseSize("512 MB liberados"), 536870912L);
            Runner.Eq("lido: milhar com ponto", UsageMath.ParseSize("1.024 MB"), 1073741824L);
            Runner.Eq("lido: texto sem tamanho", UsageMath.ParseSize("—"), 0L);
            var hist = new List<HistoryEntry> {
                new HistoryEntry { Category = "Limpeza", Result = "Sucesso", Timestamp = "2026-12-20 10:00:00", After = "1,0 GB liberados (2 itens)" },
                new HistoryEntry { Category = "Limpeza", Result = "Sucesso", Timestamp = "2026-12-20 18:00:00", After = "512 MB liberados (2 itens)" },
                new HistoryEntry { Category = "Limpeza", Result = "Cancelado", Timestamp = "2026-12-19 10:00:00", After = "9 GB liberados" },
                new HistoryEntry { Category = "Otimização", Result = "Sucesso", Timestamp = "2026-12-19 10:00:00", After = "5 GB" },
                new HistoryEntry { Category = "Limpeza", Result = "Sucesso", Timestamp = "2026-12-10 09:00:00", After = "100 MB liberados" } };
            long[] fpd = UsageMath.FreedPerDay(hist, 7, new DateTime(2026, 12, 20, 12, 0, 0));
            Runner.Eq("histórico: hoje soma as duas", fpd[6], 1073741824L + 536870912L);
            Runner.Eq("histórico: cancelado e outra categoria não contam", fpd[5], 0L);
            Runner.Eq("histórico: fora do período não entra", fpd.Sum(), 1073741824L + 536870912L);
            Theme.Apply(ThemeMode.Padrao, AccentMode.Ciano, false);
            Runner.Check("tema padrão é o Azul-noite", Theme.ModeName(Theme.CurrentMode) == "Azul-noite" && Theme.Bg.B == 18);

            // --- legibilidade
            Runner.Eq("escala: mínimo", Theme.ClampScale(0.5f), 1f);
            Runner.Eq("escala: máximo", Theme.ClampScale(3f), 1.4f);
            Runner.Eq("escala: nome Normal", Theme.TextScaleName(1f), "Normal");
            Runner.Eq("escala: nome Grande", Theme.TextScaleName(1.12f), "Grande");
            Runner.Eq("escala: nome Muito grande", Theme.TextScaleName(1.25f), "Muito grande");
            Runner.Check("rolagem: linhas por clique > 0", SmoothScroller.NotchPixels(20) > 0);
        }

        static string StorageMapPageCsv(string s) { return StorageMapPage.CsvEscape(s); }
    }

    static class V35Tests
    {
        static void Put(byte[] b, int o, uint v) { BitConverter.GetBytes(v).CopyTo(b, o); }
        static void Ip(byte[] b, int o, int a, int c, int d, int e) { b[o] = (byte)a; b[o + 1] = (byte)c; b[o + 2] = (byte)d; b[o + 3] = (byte)e; }
        static void Port(byte[] b, int o, int p) { b[o] = (byte)(p >> 8); b[o + 1] = (byte)(p & 0xFF); }

        public static void All(string tmp)
        {
            Conn();
            Lock(tmp);
            Tune();
            CleanTargets(tmp);
            Tweaks();
            Restore();
        }

        static void Conn()
        {
            // TCP IPv4: 2 linhas de 24 bytes (estado, local, porta, remoto, porta, pid)
            byte[] t4 = new byte[4 + 2 * 24];
            Put(t4, 0, 2);
            Put(t4, 4, 2); Ip(t4, 8, 0, 0, 0, 0); Port(t4, 12, 8080); Put(t4, 24, 1234);
            Put(t4, 28, 5); Ip(t4, 32, 192, 168, 1, 10); Port(t4, 36, 50123); Ip(t4, 40, 142, 250, 80, 46); Port(t4, 44, 443); Put(t4, 48, 4321);
            List<ConnInfo> l = Connections.ParseTcp4(t4);
            Runner.Eq("TCP4: 2 linhas", l.Count, 2);
            Runner.Check("TCP4: escuta na 8080 aberta para a rede", l[0].IsListening && l[0].LocalPort == 8080 && l[0].Local == "0.0.0.0" && l[0].OpenToNetwork && l[0].Pid == 1234 && l[0].State == "Escutando");
            Runner.Check("TCP4: conexão estabelecida", l[1].StateCode == 5 && l[1].Local == "192.168.1.10" && l[1].LocalPort == 50123 && l[1].Remote == "142.250.80.46" && l[1].RemotePort == 443 && l[1].Pid == 4321 && !l[1].IsListening);
            Runner.Check("TCP4: porta 443 em ordem de rede", l[1].RemotePort == 443 && l[0].LocalPort != 0x901F);

            // buffer cortado não pode estourar: diz 5 linhas, mas só cabe 1
            byte[] cut = new byte[4 + 24]; Put(cut, 0, 5); Put(cut, 4, 2); Port(cut, 12, 80);
            Runner.Eq("TCP4: tabela truncada", Connections.ParseTcp4(cut).Count, 1);
            Runner.Eq("TCP4: buffer nulo", Connections.ParseTcp4(null).Count, 0);
            Runner.Eq("TCP4: buffer vazio", Connections.ParseTcp4(new byte[2]).Count, 0);

            byte[] u4 = new byte[4 + 12]; Put(u4, 0, 1); Ip(u4, 4, 127, 0, 0, 1); Port(u4, 8, 5353); Put(u4, 12, 777);
            List<ConnInfo> u = Connections.ParseUdp4(u4);
            Runner.Check("UDP4: porta 5353 só local", u.Count == 1 && u[0].LocalPort == 5353 && u[0].Pid == 777 && u[0].LocalOnly && !u[0].IsTcp && u[0].Proto == "UDP");

            byte[] t6 = new byte[4 + 56]; Put(t6, 0, 1);
            t6[4 + 15] = 1;                                   // ::1
            Port(t6, 4 + 20, 3000); Put(t6, 4 + 48, 2); Put(t6, 4 + 52, 99);
            List<ConnInfo> s6 = Connections.ParseTcp6(t6);
            Runner.Check("TCP6: ::1 porta 3000 escutando", s6.Count == 1 && s6[0].Local == "::1" && s6[0].LocalPort == 3000 && s6[0].LocalOnly && s6[0].Pid == 99 && s6[0].Proto == "TCP6");

            byte[] u6 = new byte[4 + 28]; Put(u6, 0, 1); Port(u6, 4 + 20, 1900); Put(u6, 4 + 24, 55);
            List<ConnInfo> su6 = Connections.ParseUdp6(u6);
            Runner.Check("UDP6: :: porta 1900", su6.Count == 1 && su6[0].Local == "::" && su6[0].LocalPort == 1900 && su6[0].OpenToNetwork && su6[0].Pid == 55);

            // busca
            l[0].Process = "node"; l[1].Process = "chrome";
            Runner.Eq("busca por porta 8080", Connections.Filter(l, "8080").Count(), 1);
            Runner.Eq("busca por porta remota 443", Connections.Filter(l, "443").Count(), 1);
            Runner.Eq("busca por PID", Connections.Filter(l, "4321").Count(), 1);
            Runner.Eq("busca por nome", Connections.Filter(l, "CHROME").Count(), 1);
            Runner.Eq("busca vazia devolve tudo", Connections.Filter(l, "  ").Count(), 2);
            Runner.Eq("busca sem resultado", Connections.Filter(l, "zzz").Count(), 0);

            // explicações e estados
            Runner.Check("explica porta aberta para a rede", Connections.Explain(l[0]).Contains("rede"));
            Runner.Check("explica porta só local", Connections.Explain(s6[0]).Contains("próprio PC"));
            Runner.Check("explica conexão ativa", Connections.Explain(l[1]).Contains("142.250.80.46"));
            Runner.Check("explica UDP", Connections.Explain(u[0]).Contains("UDP"));
            Runner.Eq("estado 5", Connections.StatePt(5), "Conectada");
            Runner.Eq("estado desconhecido", Connections.StatePt(99), "—");

            // linha MIB_TCPROW para derrubar: estado 12, endereços e portas em ordem de rede
            byte[] row = Connections.BuildCloseRow(l[1]);
            Runner.Check("MIB_TCPROW: 20 bytes, estado 12", row.Length == 20 && row[0] == 12 && row[1] == 0);
            Runner.Check("MIB_TCPROW: endereço local", row[4] == 192 && row[5] == 168 && row[6] == 1 && row[7] == 10);
            Runner.Check("MIB_TCPROW: portas", row[8] == (50123 >> 8) && row[9] == (50123 & 255) && row[16] == (443 >> 8) && row[17] == (443 & 255));
            Runner.Check("MIB_TCPROW: endereço remoto", row[12] == 142 && row[13] == 250 && row[14] == 80 && row[15] == 46);
            if (!Ctx.IsWindows) { Runner.Eq("fora do Windows não há conexões", Connections.Snapshot().Count, 0); Runner.Check("Close fora do Windows recusa", Connections.Close(l[1]) != null); }
        }

        static void Lock(string tmp)
        {
            Runner.Eq("tipo 3 = serviço", FileLock.KindName(3), "Serviço do Windows");
            Runner.Eq("tipo 1000 = crítico", FileLock.KindName(1000), "Processo crítico do sistema");
            Runner.Eq("tipo desconhecido", FileLock.KindName(77), "Processo");
            Runner.Check("serviço, Explorer e crítico nunca são encerráveis", FileLock.IsCritical(3) && FileLock.IsCritical(4) && FileLock.IsCritical(1000));
            Runner.Check("app com janela é encerrável", !FileLock.IsCritical(1) && !FileLock.IsCritical(2) && !FileLock.IsCritical(0));

            string d = Path.Combine(tmp, "lock"); Directory.CreateDirectory(Path.Combine(d, "sub"));
            for (int i = 0; i < 5; i++) File.WriteAllText(Path.Combine(d, "a" + i + ".txt"), "x");
            File.WriteAllText(Path.Combine(d, "sub", "b.txt"), "x");
            bool tr;
            Runner.Eq("pasta: 6 arquivos", FileLock.Collect(d, 100, out tr).Count, 6);
            Runner.Check("pasta: sem truncar", !tr);
            Runner.Eq("limite de 3 arquivos", FileLock.Collect(d, 3, out tr).Count, 3);
            Runner.Check("limite marca truncado", tr);
            Runner.Eq("arquivo único", FileLock.Collect(Path.Combine(d, "a0.txt"), 100, out tr).Count, 1);
            Runner.Eq("caminho inexistente", FileLock.Collect(Path.Combine(d, "nao-existe"), 100, out tr).Count, 0);
            Runner.Eq("caminho vazio", FileLock.Collect("", 100, out tr).Count, 0);
            int n; Runner.Eq("Find sem Windows/sem bloqueio devolve lista vazia", FileLock.Find(d, out n, out tr).Count, 0);
            Runner.Eq("Find conta os arquivos verificados", n, 6);
        }

        static void Tune()
        {
            Runner.Eq("5 níveis de prioridade", ProcTune.PriorityNames.Length, ProcTune.PriorityClasses.Length);
            Runner.Check("ordem: baixa ... alta", ProcTune.PriorityClasses[0] == System.Diagnostics.ProcessPriorityClass.Idle && ProcTune.PriorityClasses[2] == System.Diagnostics.ProcessPriorityClass.Normal && ProcTune.PriorityClasses[4] == System.Diagnostics.ProcessPriorityClass.High);
            int f; Runner.Eq("índice inválido não muda nada", ProcTune.SetPriority("processo-que-nao-existe-xyz", 9, out f), 0);
            Runner.Eq("processo inexistente: 0 alterados", ProcTune.SetPriority("processo-que-nao-existe-xyz", 2, out f), 0);
            Runner.Check("toda prioridade tem nota", Enumerable.Range(0, 5).All(i => ProcTune.PriorityNote(i).Length > 10));
        }

        static void CleanTargets(string tmp)
        {
            string d = Path.Combine(tmp, "thumbs"); Directory.CreateDirectory(d);
            foreach (string n in new[] { "thumbcache_32.db", "thumbcache_idx.db", "iconcache_48.db", "outro.txt", "thumbcache.txt" }) File.WriteAllText(Path.Combine(d, n), "x");
            string[] f = CleanPage.FilesFor(d, "thumbcache_*.db;iconcache_*.db");
            Runner.Eq("padrões achados", f.Length, 3);
            Runner.Check("não pega arquivo que não casa", f.All(x => !x.EndsWith("outro.txt") && !x.EndsWith("thumbcache.txt")));
            Runner.Eq("padrão repetido não duplica", CleanPage.FilesFor(d, "thumbcache_*.db;thumbcache_*.db").Length, 2);
            Runner.Eq("padrão vazio", CleanPage.FilesFor(d, "").Length, 0);
            Runner.Eq("pasta inexistente", CleanPage.FilesFor(Path.Combine(d, "x"), "*.db").Length, 0);
        }

        static void Tweaks()
        {
            List<Tweak> w11 = Optimizer.All(WinInfo.FromBuild(22631)), w10 = Optimizer.All(WinInfo.FromBuild(19045));
            string[] novos = { "welcome_tips", "sync_ads", "start_track", "typing_privacy", "copilot_off", "recall_off", "kbd_fast", "sticky_off", "menu_delay", "shadows_off" };
            foreach (string id in novos) Runner.Check("Win 11 tem o ajuste " + id, w11.Any(t => t.Id == id));
            Runner.Check("Copilot e Recall não aparecem no Win 10", !w10.Any(t => t.Id == "copilot_off" || t.Id == "recall_off"));
            Runner.Check("ajustes de teclado e privacidade aparecem no Win 10", w10.Any(t => t.Id == "kbd_fast") && w10.Any(t => t.Id == "welcome_tips"));
            Runner.Eq("ids únicos no Win 11", w11.Select(t => t.Id).Distinct().Count(), w11.Count);

            foreach (Tweak t in w11)
            {
                Runner.Check("ajuste " + t.Id + " explica o que muda, ganho, risco e como desfazer", t.Title != "" && t.Changes != "" && t.Benefits != "" && t.Risks != "" && t.UndoNote != "");
                if (!t.IsPower) Runner.Check("ajuste " + t.Id + " tem valores", t.Values.Length > 0);
                foreach (RegValue v in t.Values) Runner.Check("chave de " + t.Id + " é do usuário (HKCU)", v.Key != "" && !v.Key.StartsWith("HKEY", StringComparison.OrdinalIgnoreCase) && !v.Key.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase) && v.Name != "");
            }
            // o backup de desfazer guarda só o primeiro valor de cada (chave, nome): dois ajustes no mesmo valor quebrariam o "Desfazer"
            var dup = w11.SelectMany(t => t.Values.Select(v => (v.Key + "|" + v.Name).ToLowerInvariant())).GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Runner.Check("nenhum valor do registro é mexido por dois ajustes", dup.Count == 0, string.Join(", ", dup.ToArray()));
        }

        static void Restore()
        {
            Runner.Check("manutenção tem o ponto de restauração (pede administrador)", Maintenance.All().Any(t => t.Id == "restore_point" && t.Admin && t.Confirm != ""));
            Runner.Check("OK", Maintenance.RestorePointOutcome("OK").Contains("criado"));
            Runner.Check("limite de 24 h", Maintenance.RestorePointOutcome("LIMIT").Contains("24 horas"));
            Runner.Check("erro cita o motivo e a Proteção do Sistema", Maintenance.RestorePointOutcome("ERR|Serviço desligado").Contains("Serviço desligado") && Maintenance.RestorePointOutcome("ERR|x").Contains("Proteção do Sistema"));
            Runner.Check("relatório vazio não afirma sucesso", Maintenance.RestorePointOutcome("").StartsWith("Não consegui confirmar"));
            Runner.Check("ids de manutenção únicos", Maintenance.All().Select(t => t.Id).Distinct().Count() == Maintenance.All().Count);
        }
    }

    static class Phase1Tests
    {
        public static void All(string tmp)
        {
            GuardRules();
            RegistryParsing();
            RegBackupRules();
            ElevationPolicy();
        }

        static void GuardRules()
        {
            string win = Environment.GetEnvironmentVariable("SystemRoot");
            if (string.IsNullOrEmpty(win)) win = @"C:\Windows";
            string sd = win.Length >= 2 ? win.Substring(0, 2) : "C:";
            string pf = Environment.GetEnvironmentVariable("ProgramFiles");
            if (string.IsNullOrEmpty(pf)) pf = sd + @"\Program Files";
            string pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            if (string.IsNullOrEmpty(pf86)) pf86 = sd + @"\Program Files (x86)";
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string pd = Environment.GetEnvironmentVariable("ProgramData");
            if (string.IsNullOrEmpty(pd)) pd = sd + @"\ProgramData";

            // Core/Guard.cs NAO foi afrouxado
            Runner.Check("Guard.IsSystem continua bloqueando Program Files\\MeuApp", Guard.IsSystem(pf + @"\MeuApp"));
            Runner.Check("Guard.IsSystem continua bloqueando Windows", Guard.IsSystem(win));

            // Correcao #1: UninstallGuard PERMITE pastas diretas de apps
            Runner.Check("permite Program Files\\MeuApp", UninstallGuard.ValidateTarget(pf + @"\MeuApp", pf + @"\MeuApp", null, null).Allowed);
            Runner.Check("permite Program Files (x86)\\MeuApp", UninstallGuard.ValidateTarget(pf86 + @"\MeuApp", pf86 + @"\MeuApp", null, null).Allowed);
            Runner.Check("permite subpasta dentro de Program Files\\MeuApp", UninstallGuard.ValidateTarget(pf + @"\MeuApp\bin", pf + @"\MeuApp", null, null).Allowed);
            Runner.Check("permite Common Files\\Vendor\\App", UninstallGuard.ValidateTarget(pf + @"\Common Files\Acme\MeuApp", pf + @"\Common Files\Acme\MeuApp", null, null).Allowed);
            if (!string.IsNullOrEmpty(local) && local.Contains(":\\"))
            {
                Runner.Check("permite LocalAppData\\MeuApp", UninstallGuard.ValidateTarget(local + @"\MeuApp", local + @"\MeuApp", null, null).Allowed);
                Runner.Check("permite LocalAppData\\Programs\\MeuApp", UninstallGuard.ValidateTarget(local + @"\Programs\MeuApp", local + @"\Programs\MeuApp", null, null).Allowed);
            }
            if (!string.IsNullOrEmpty(roaming) && roaming.Contains(":\\"))
                Runner.Check("permite AppData\\Roaming\\MeuApp", UninstallGuard.ValidateTarget(roaming + @"\MeuApp", roaming + @"\MeuApp", null, null).Allowed);
            if (!string.IsNullOrEmpty(pd) && pd.Contains(":\\"))
                Runner.Check("permite ProgramData\\MeuApp", UninstallGuard.ValidateTarget(pd + @"\MeuApp", pd + @"\MeuApp", null, null).Allowed);

            // Raizes e pastas de sistema continuam bloqueadas
            string[] blocked = new string[]
            {
                "",
                sd + "\\",
                pf,
                pf86,
                pf + @"\Common Files",
                pf + @"\Common Files\Acme",
                pf + @"\Common Files\Microsoft Shared\ClickToRun",
                pf + @"\WindowsApps",
                pf + @"\WindowsApps\Microsoft.WindowsStore_1.0",
                pf + @"\Windows Defender",
                pf + @"\Internet Explorer",
                win,
                win + @"\System32",
                win + @"\Installer",
                win + @"\WinSxS",
                sd + @"\Recovery",
                sd + @"\$Recycle.Bin",
                sd + @"\System Volume Information",
                sd + @"\Boot",
                sd + @"\Users",
                sd + @"\Users\Default",
                @"\\servidor\compartilhamento\app",
                pf + @"\MeuApp\..\..\Windows"
            };
            foreach (string b in blocked)
                Runner.Check("bloqueia '" + b + "'", !UninstallGuard.ValidateTarget(b, null, null, null).Allowed);

            if (!string.IsNullOrEmpty(user) && user.Contains(":\\"))
            {
                Runner.Check("bloqueia UserProfile", !UninstallGuard.ValidateTarget(user, null, null, null).Allowed);
                Runner.Check("bloqueia .ssh", !UninstallGuard.ValidateTarget(user + @"\.ssh", null, null, null).Allowed);
            }
            if (!string.IsNullOrEmpty(local) && local.Contains(":\\"))
            {
                Runner.Check("bloqueia LocalAppData raiz", !UninstallGuard.ValidateTarget(local, null, null, null).Allowed);
                Runner.Check("bloqueia LocalAppData\\Programs raiz", !UninstallGuard.ValidateTarget(local + @"\Programs", null, null, null).Allowed);
                Runner.Check("bloqueia LocalAppData\\Microsoft", !UninstallGuard.ValidateTarget(local + @"\Microsoft\Edge", null, null, null).Allowed);
                Runner.Check("bloqueia LocalAppData\\Packages", !UninstallGuard.ValidateTarget(local + @"\Packages\Foo", null, null, null).Allowed);
            }
            if (!string.IsNullOrEmpty(roaming) && roaming.Contains(":\\"))
            {
                Runner.Check("bloqueia Roaming raiz", !UninstallGuard.ValidateTarget(roaming, null, null, null).Allowed);
                Runner.Check("bloqueia Roaming\\Microsoft", !UninstallGuard.ValidateTarget(roaming + @"\Microsoft\Crypto", null, null, null).Allowed);
            }
            if (!string.IsNullOrEmpty(pd) && pd.Contains(":\\"))
            {
                Runner.Check("bloqueia ProgramData raiz", !UninstallGuard.ValidateTarget(pd, null, null, null).Allowed);
                Runner.Check("bloqueia ProgramData\\Microsoft", !UninstallGuard.ValidateTarget(pd + @"\Microsoft\Windows", null, null, null).Allowed);
                Runner.Check("bloqueia ProgramData\\Package Cache", !UninstallGuard.ValidateTarget(pd + @"\Package Cache\{123}", null, null, null).Allowed);
            }

            // Bloqueia fuga fora de allowedAppRoot
            Runner.Check("bloqueia fora da raiz do app", !UninstallGuard.ValidateTarget(pf + @"\OutroApp", pf + @"\MeuApp", null, null).Allowed);

            // Bloqueia pasta compartilhada com outro programa instalado
            InstalledProgram appA = new InstalledProgram { Id = "A", Name = "AppA", InstallLocation = pf + @"\Acme\AppA", FullRegistryPath = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\AppA" };
            InstalledProgram appB = new InstalledProgram { Id = "B", Name = "AppB", InstallLocation = pf + @"\Acme\AppB", FullRegistryPath = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\AppB" };
            InstalledProgram[] all = new InstalledProgram[] { appA, appB };
            Runner.Check("bloqueia pasta compartilhada do editor", !UninstallGuard.ValidateTarget(pf + @"\Acme", pf + @"\Acme", appA, all).Allowed);
            Runner.Check("permite subpasta exclusiva do appA", UninstallGuard.ValidateTarget(pf + @"\Acme\AppA", pf + @"\Acme\AppA", appA, all).Allowed);

            // Respeita lista Protegidos do usuario
            string protPath = pf + @"\AppProtegido";
            Protect.Add(protPath);
            try
            {
                Runner.Check("respeita lista Protegidos", !UninstallGuard.ValidateTarget(protPath, protPath, null, null).Allowed);
            }
            finally { Protect.Remove(protPath); }
        }

        static void RegistryParsing()
        {
            UninstallCommand c1 = UninstallRegistry.SplitCommand("\"C:\\Program Files\\MeuApp\\unins000.exe\" /SILENT", false);
            Runner.Eq("quoted exe", c1.Exe, @"C:\Program Files\MeuApp\unins000.exe");
            Runner.Eq("quoted args", c1.Args, "/SILENT");
            Runner.Check("nao e MSI", !c1.IsMsi);

            UninstallCommand c2 = UninstallRegistry.SplitCommand(@"C:\Program Files\App Legal\uninstall.exe /S", false);
            Runner.Eq("unquoted exe com espacos", c2.Exe, @"C:\Program Files\App Legal\uninstall.exe");
            Runner.Eq("unquoted args", c2.Args, "/S");

            UninstallCommand c3 = UninstallRegistry.SplitCommand("MsiExec.exe /I{12345678-1234-1234-1234-1234567890AB}", true);
            Runner.Check("MSI detectado", c3.IsMsi);
            Runner.Eq("MSI normaliza para /X", c3.Args, "/X {12345678-1234-1234-1234-1234567890AB}");
            Runner.Eq("MSI product code", c3.MsiProductCode, "{12345678-1234-1234-1234-1234567890AB}");

            UninstallCommand c4 = UninstallRegistry.SplitCommand("", false);
            Runner.Eq("comando vazio", c4.Exe, "");

            DateTime? d1 = UninstallRegistry.ParseInstallDate("20250412");
            Runner.Check("ParseInstallDate valido", d1.HasValue && d1.Value.Year == 2025 && d1.Value.Month == 4 && d1.Value.Day == 12);
            Runner.Check("ParseInstallDate invalido", !UninstallRegistry.ParseInstallDate("abc").HasValue);

            string ip; int ii;
            Runner.Check("DisplayIcon com indice", UninstallRegistry.ParseDisplayIcon("\"C:\\App\\foo.exe\",0", out ip, out ii));
            Runner.Eq("DisplayIcon path", ip, @"C:\App\foo.exe");
            Runner.Eq("DisplayIcon idx", ii, 0);
            Runner.Check("DisplayIcon dll negativo", UninstallRegistry.ParseDisplayIcon(@"C:\App\bar.dll,-101", out ip, out ii));
            Runner.Eq("DisplayIcon dll path", ip, @"C:\App\bar.dll");
            Runner.Eq("DisplayIcon dll idx", ii, -101);

            string win = Environment.GetEnvironmentVariable("SystemRoot");
            if (string.IsNullOrEmpty(win)) win = @"C:\Windows";
            Runner.Eq("InferInstallFolder ignora System32", UninstallRegistry.InferInstallFolder(win + @"\System32\msiexec.exe /X{1}", ""), "");
            Runner.Eq("InferInstallFolder aceita pasta de app", UninstallRegistry.InferInstallFolder("\"C:\\Program Files\\FooApp\\uninstall.exe\"", ""), @"C:\Program Files\FooApp");

            InstalledProgram broken = new InstalledProgram { Name = "Ghost", UninstallString = @"C:\Program Files\Ghost\unins.exe", InstallLocation = @"C:\Program Files\Ghost" };
            UninstallRegistry.DetectBroken(broken, delegate { return false; }, delegate { return false; });
            Runner.Check("entrada fantasma marcada quebrada", broken.IsBroken && broken.BrokenReason != "");

            InstalledProgram msiValid = new InstalledProgram { Name = "MsiApp", WindowsInstaller = true, UninstallString = "MsiExec.exe /I{12345678-1234-1234-1234-1234567890AB}" };
            UninstallRegistry.DetectBroken(msiValid, delegate { return false; }, delegate { return false; });
            Runner.Check("MSI valido nao e marcado quebrado", !msiValid.IsBroken);

            InstalledProgram noCmd = new InstalledProgram { Name = "NoCmd", UninstallString = "" };
            UninstallRegistry.DetectBroken(noCmd, delegate { return false; }, delegate { return false; });
            Runner.Check("sem comando e sem NoRemove = quebrado", noCmd.IsBroken);
        }

        static void RegBackupRules()
        {
            string[] blockedKeys = new string[]
            {
                "",
                "HKEY_LOCAL_MACHINE",
                "HKCU",
                @"HKLM\SOFTWARE",
                @"HKLM\SOFTWARE\Microsoft",
                @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"HKLM\SOFTWARE\Policies",
                @"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip",
                @"HKLM\SAM",
                @"HKCU\Software\Acme" // profundidade < 4 fora de Uninstall
            };
            foreach (string k in blockedKeys)
                Runner.Check("RegBackup bloqueia chave '" + k + "'", RegBackup.IsProtectedRegistryKey(k));

            Runner.Check("RegBackup permite Uninstall HKLM64", !RegBackup.IsProtectedRegistryKey(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MeuApp"));
            Runner.Check("RegBackup permite Uninstall HKLM32", !RegBackup.IsProtectedRegistryKey(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{1234}"));
            Runner.Check("RegBackup permite Uninstall HKCU", !RegBackup.IsProtectedRegistryKey(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\MeuApp"));

            List<RegKeySnapshot> snaps = new List<RegKeySnapshot>();
            RegKeySnapshot ks = new RegKeySnapshot { FullPath = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MeuApp" };
            ks.Values.Add(new RegValSnapshot { Name = "", Kind = Microsoft.Win32.RegistryValueKind.String, Value = "Padrao" });
            ks.Values.Add(new RegValSnapshot { Name = "DisplayName", Kind = Microsoft.Win32.RegistryValueKind.String, Value = "App \"X\" \\ Y" });
            ks.Values.Add(new RegValSnapshot { Name = "EstimatedSize", Kind = Microsoft.Win32.RegistryValueKind.DWord, Value = 1024 });
            ks.Values.Add(new RegValSnapshot { Name = "Big", Kind = Microsoft.Win32.RegistryValueKind.QWord, Value = 5L });
            ks.Values.Add(new RegValSnapshot { Name = "Path", Kind = Microsoft.Win32.RegistryValueKind.ExpandString, Value = "%TEMP%" });
            ks.Values.Add(new RegValSnapshot { Name = "List", Kind = Microsoft.Win32.RegistryValueKind.MultiString, Value = new string[] { "a", "b" } });
            ks.Values.Add(new RegValSnapshot { Name = "Bin", Kind = Microsoft.Win32.RegistryValueKind.Binary, Value = new byte[] { 0x0A, 0xFF } });
            snaps.Add(ks);

            string reg = RegBackup.SerializeRegFile(snaps);
            Runner.Check("cabecalho reg v5", reg.StartsWith("Windows Registry Editor Version 5.00\r\n\r\n"));
            Runner.Check("normaliza HKLM no .reg", reg.Contains(@"[HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MeuApp]"));
            Runner.Check("valor padrao @", reg.Contains("@=\"Padrao\""));
            Runner.Check("escape de aspas e barras", reg.Contains("\"DisplayName\"=\"App \\\"X\\\" \\\\ Y\""));
            Runner.Check("DWORD hex", reg.Contains("\"EstimatedSize\"=dword:00000400"));
            Runner.Check("QWORD hex(b)", reg.Contains("\"Big\"=hex(b):05,00,00,00,00,00,00,00"));
            Runner.Check("ExpandString hex(2)", reg.Contains("\"Path\"=hex(2):"));
            Runner.Check("MultiString hex(7)", reg.Contains("\"List\"=hex(7):"));
            Runner.Check("Binary hex", reg.Contains("\"Bin\"=hex:0a,ff"));
        }

        static void ElevationPolicy()
        {
            InstalledProgram hkcu64 = new InstalledProgram { Origin = ProgramOrigin.Hkcu64, IsUserScope = true };
            InstalledProgram hkcu32 = new InstalledProgram { Origin = ProgramOrigin.Hkcu32, IsUserScope = true };
            InstalledProgram hklm64 = new InstalledProgram { Origin = ProgramOrigin.Hklm64, IsUserScope = false };

            Runner.Check("HKCU64 exige aviso explicito", UninstallRunner.RequiresExplicitElevationWarning(hkcu64));
            Runner.Check("HKCU32 exige aviso explicito", UninstallRunner.RequiresExplicitElevationWarning(hkcu32));
            Runner.Check("HKCU64 nunca eleva silencioso", !UninstallRunner.CanRunElevatedSilently(hkcu64));
            Runner.Check("HKCU32 nunca eleva silencioso", !UninstallRunner.CanRunElevatedSilently(hkcu32));
            Runner.Check("HKLM64 nao marca aviso de HKCU", !UninstallRunner.RequiresExplicitElevationWarning(hklm64));
        }
    }

    static class Phase2To7Tests
    {
        public static void All(string tmp)
        {
            Phase2Leftovers();
            Phase3Steam(tmp);
            Phase4Appx();
            Phase5Hunt();
            Phase6Browsers();
            Phase7Inspect();
        }

        static void Phase2Leftovers()
        {
            InstalledProgram a = new InstalledProgram { Id = "A", Name = "Acme Writer", Publisher = "Acme Corp", InstallLocation = @"C:\Program Files\Acme\Writer" };
            InstalledProgram b = new InstalledProgram { Id = "B", Name = "Acme Calc", Publisher = "Acme Corp", InstallLocation = @"C:\Program Files\Acme\Calc" };
            InstalledProgram[] all = new InstalledProgram[] { a, b };

            Runner.Check("container generico bloqueado", LeftoverScanner.IsSharedPublisherContainer("Google", "Google LLC", a, all));
            Runner.Check("container do editor compartilhado bloqueado", LeftoverScanner.IsSharedPublisherContainer("Acme Corp", "Acme Corp", a, all));
            Runner.Check("pasta exclusiva do app nao compartilhada", !LeftoverScanner.IsSharedPublisherContainer("Acme Writer", "Acme Corp", a, all));

            Runner.Check("servico critico WinDefend protegido", RegBackup.IsProtectedService("WinDefend", @"C:\Program Files\Windows Defender\MsMpEng.exe"));
            Runner.Check("servico svchost protegido", RegBackup.IsProtectedService("FooSvc", @"C:\Windows\System32\svchost.exe -k netsvcs"));
            Runner.Check("driver .sys protegido", RegBackup.IsProtectedService("MyDrv", @"C:\Windows\System32\drivers\mydrv.sys"));
            Runner.Check("servico de app terceiro permitido", !RegBackup.IsProtectedService("MeuAppSvc", @"C:\Program Files\MeuApp\svc.exe"));
        }

        static void Phase3Steam(string tmp)
        {
            string modernVdf = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\" \"C:\\\\Program Files (x86)\\\\Steam\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\" \"D:\\\\SteamLibrary\"\n\t}\n}";
            List<string> libs1 = SteamScanner.ParseLibraryFolders(modernVdf, @"C:\Program Files (x86)\Steam");
            Runner.Eq("VDF novo detecta 2 bibliotecas", libs1.Count, 2);
            Runner.Check("VDF novo inclui D:\\SteamLibrary", libs1.Any(x => x.Equals(@"D:\SteamLibrary", StringComparison.OrdinalIgnoreCase)));

            string legacyVdf = "\"LibraryFolders\"\n{\n\t\"1\" \"E:\\\\Games\\\\Steam\"\n}";
            List<string> libs2 = SteamScanner.ParseLibraryFolders(legacyVdf, @"C:\Steam");
            Runner.Eq("VDF legado detecta 2 bibliotecas", libs2.Count, 2);

            string acf = "\"AppState\"\n{\n\t\"appid\" \"620\"\n\t\"name\" \"Portal 2\"\n\t\"installdir\" \"Portal 2\"\n\t\"SizeOnDisk\" \"123456\"\n\t\"LastUpdated\" \"1700000000\"\n}";
            SteamGame g = SteamScanner.ParseAppManifest(acf, @"D:\SteamLibrary", @"D:\SteamLibrary\steamapps\appmanifest_620.acf");
            Runner.Check("ACF parseado", g != null && g.AppId == "620" && g.Name == "Portal 2" && g.SizeOnDisk == 123456);
            Runner.Eq("GameFolder seguro", g.GameFolder, @"D:\SteamLibrary\steamapps\common\Portal 2");
            Runner.Eq("ShaderCacheFolder esperado", g.ShaderCacheFolder, @"D:\SteamLibrary\steamapps\shadercache\620");

            // Correcao #4
            Runner.Eq("installdir vazio rejeitado", SteamScanner.ResolveSafeGameFolder(@"D:\Steam", ""), "");
            Runner.Eq("installdir .. rejeitado", SteamScanner.ResolveSafeGameFolder(@"D:\Steam", "..\\other"), "");
            string mf = Path.Combine(tmp, "appmanifest_999.acf");
            File.WriteAllText(mf, acf);
            Runner.Check("manifest existente bloqueia limpeza pos", !SteamScanner.CanCleanPostUninstall(mf));
            File.Delete(mf);
            Runner.Check("manifest removido libera limpeza pos", SteamScanner.CanCleanPostUninstall(mf));
            Runner.Check("userdata protegido", SteamScanner.IsProtectedSavePath(@"C:\Program Files (x86)\Steam\userdata\12345"));
            Runner.Check("Saved Games protegido", SteamScanner.IsProtectedSavePath(@"C:\Users\Joao\Saved Games\Game"));
            Runner.Check("cliente Steam detectado", SteamScanner.IsSteamClientProgram(new InstalledProgram { Name = "Steam", Publisher = "Valve Corporation" }));
        }

        static void Phase4Appx()
        {
            AppxApp store = new AppxApp { Name = "Microsoft.WindowsStore" };
            AppxManager.EvaluateProtection(store);
            Runner.Check("Store protegida", store.IsProtected);

            AppxApp wv = new AppxApp { Name = "Microsoft.WebView2Runtime" };
            AppxManager.EvaluateProtection(wv);
            Runner.Check("WebView2 protegido", wv.IsProtected);

            AppxApp fw = new AppxApp { Name = "Some.Framework", IsFramework = true };
            AppxManager.EvaluateProtection(fw);
            Runner.Check("Framework protegido", fw.IsProtected);

            AppxApp nonRem = new AppxApp { Name = "Some.SystemApp", NonRemovable = true };
            AppxManager.EvaluateProtection(nonRem);
            Runner.Check("NonRemovable protegido", nonRem.IsProtected);

            AppxApp normal = new AppxApp { Name = "Contoso.MeuApp", SignatureKind = "Developer" };
            AppxManager.EvaluateProtection(normal);
            Runner.Check("App comum removivel", !normal.IsProtected);

            bool can; string expl;
            AppxManager.EvaluateEdgeStatus(true, @"C:\Edge\setup.exe --uninstall", out can, out expl);
            Runner.Check("Edge com NoRemove=1 nao desinstalavel", !can);
            Runner.Check("Edge explica edge://settings/system sem Policies", expl.Contains("edge://settings/system"));
            AppxManager.EvaluateEdgeStatus(false, @"C:\Edge\setup.exe --uninstall", out can, out expl);
            Runner.Check("Edge com NoRemove=0 desinstalavel", can);
        }

        static void Phase5Hunt()
        {
            string r;
            Runner.Check("bloqueia proprio PID", HuntEngine.IsBlockedTarget(1234, 1234, "WinFolderCleaner", @"C:\App\wfc.exe", out r));
            Runner.Check("bloqueia explorer", HuntEngine.IsBlockedTarget(500, 1234, "explorer", @"C:\Windows\explorer.exe", out r));
            Runner.Check("bloqueia System32", HuntEngine.IsBlockedTarget(600, 1234, "tool", @"C:\Windows\System32\tool.exe", out r));
            Runner.Check("permite app terceiro", !HuntEngine.IsBlockedTarget(900, 1234, "MyNotepad", @"C:\Program Files\MyNotepad\app.exe", out r));
            Runner.Check("detecta Shell_TrayWnd", HuntEngine.IsTrayOrTaskbarClass("Shell_TrayWnd"));
            Runner.Check("detecta XAML tray overflow", HuntEngine.IsTrayOrTaskbarClass("TopLevelWindowForOverflowXamlIsland"));
            Runner.Check("janela normal nao e bandeja", !HuntEngine.IsTrayOrTaskbarClass("Notepad"));
        }

        static void Phase6Browsers()
        {
            string ls = "{\"profile\":{\"info_cache\":{\"Default\":{\"name\":\"Pessoal\"},\"Profile 1\":{\"name\":\"Trabalho\"}}}}";
            Dictionary<string, string> profs = BrowserCleaner.ParseChromiumProfiles(ls);
            Runner.Eq("Chromium perfis count", profs.Count, 2);
            Runner.Eq("Chromium Default", profs["Default"], "Pessoal");
            Runner.Eq("Chromium Profile 1", profs["Profile 1"], "Trabalho");

            string ini = "[Profile0]\nName=default-release\nIsRelative=1\nPath=Profiles/abc.default-release\n";
            List<FirefoxProfileInfo> fps = BrowserCleaner.ParseFirefoxProfilesIni(ini, @"C:\AppData\Roaming\Mozilla\Firefox", @"C:\AppData\Local\Mozilla\Firefox");
            Runner.Eq("Firefox perfil detectado", fps.Count, 1);
            Runner.Check("Firefox LocalCachePath mapeado", fps[0].LocalCachePath.EndsWith(@"Profiles\abc.default-release"));

            string[] protectedFiles = new string[]
            {
                @"C:\Profile\Login Data",
                @"C:\Profile\Bookmarks",
                @"C:\Profile\Web Data",
                @"C:\Profile\Extensions\abc\manifest.json",
                @"C:\Profile\key4.db",
                @"C:\Profile\logins.json",
                @"C:\Profile\places.sqlite"
            };
            foreach (string pf in protectedFiles)
                Runner.Check("bloqueia arquivo sensivel " + pf, BrowserCleaner.IsProtectedBrowserFile(pf));
            Runner.Check("nao bloqueia Cache_Data", !BrowserCleaner.IsProtectedBrowserFile(@"C:\Profile\Cache\Cache_Data\f_0001"));
        }

        static void Phase7Inspect()
        {
            Runner.Check("identifica WinSxS", FileInspect.FindSpecialWindowsItem(@"C:\Windows\WinSxS") != null);
            Runner.Check("identifica Windows.old", FileInspect.FindSpecialWindowsItem(@"C:\Windows.old") != null);
            Runner.Check("identifica hiberfil.sys", FileInspect.FindSpecialWindowsItem(@"C:\hiberfil.sys") != null);
            Runner.Check("identifica pagefile.sys", FileInspect.FindSpecialWindowsItem(@"C:\pagefile.sys") != null);
            Runner.Check("identifica Installer", FileInspect.FindSpecialWindowsItem(@"C:\Windows\Installer") != null);
            Runner.Check("pasta comum nao e especial", FileInspect.FindSpecialWindowsItem(@"C:\Users\Joao\Fotos") == null);

            string prev;
            Runner.Check("previa texto UTF-8 aceita", FileInspect.TryBuildTextPreview(Encoding.UTF8.GetBytes("linha 1\nlinha 2"), out prev) && prev.Contains("linha 1"));
            Runner.Check("previa binario rejeitada", !FileInspect.TryBuildTextPreview(new byte[] { 0x4D, 0x5A, 0x00, 0x90 }, out prev));

            // Testes de polimento v4.5: icone Appx, ResolveBrowserExe, OpenablePathOf e CleanPage.OpenMode
            string fakeDir = Path.Combine(Path.GetTempPath(), "wfc-appx-logo-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            try
            {
                string assets = Path.Combine(fakeDir, "Assets");
                Directory.CreateDirectory(assets);
                File.WriteAllText(Path.Combine(fakeDir, "AppxManifest.xml"),
                    "<Package><Applications><Application><VisualElements Square44x44Logo=\"Assets\\Logo.png\" /></Application></Applications></Package>");
                File.WriteAllBytes(Path.Combine(assets, "Logo.scale-200.png"), new byte[] { 137, 80, 78, 71 });
                File.WriteAllBytes(Path.Combine(assets, "Logo.contrast-white.png"), new byte[] { 137, 80, 78, 71 });
                string logo = AppxManager.ResolveAppxLogo(fakeDir);
                Runner.Check("ResolveAppxLogo acha scale-200 e pula contrast-white", logo.EndsWith("Logo.scale-200.png", StringComparison.OrdinalIgnoreCase));
                Runner.Eq("OpenablePathOf pasta existente", LeftoverDialog.OpenablePathOf(new LeftoverItem { Kind = LeftoverKind.Folder, Target = assets }), assets);
                Runner.Eq("OpenablePathOf registro vazio", LeftoverDialog.OpenablePathOf(new LeftoverItem { Kind = LeftoverKind.RegistryKey, Target = @"HKCU\Software\Test" }), "");
            }
            finally { try { if (Directory.Exists(fakeDir)) Directory.Delete(fakeDir, true); } catch { } }

            Runner.Eq("ResolveBrowserExe desconhecido nao lanca excecao", BrowserCleaner.ResolveBrowserExe("BrowserInexistenteXYZ", new string[] { "no_such_browser_xyz" }), "");

            using (CleanPage cp = new CleanPage())
            {
                cp.OpenMode(1, 0, "");
                Runner.Eq("CleanPage OpenMode(1) = Navegadores", cp.ActiveMode, 1);
                cp.OpenMode(0, 1, "");
                Runner.Eq("CleanPage OpenMode(0,1) volta para Sistema e caches", cp.ActiveMode, 0);
                Runner.Eq("CleanPage OpenMode(0,1) filtro Recomendados", cp.ActiveFilter, 1);
            }
        }
    }

    static class AutoTeskTests
    {
        public static void All(string tmp)
        {
            Runner.Check("Dir dentro de AppPaths.Dir", AutoTeskBridge.Dir().StartsWith(AppPaths.Dir(), StringComparison.OrdinalIgnoreCase));
            Runner.Check("ExePath termina em AutoTeskClicker.exe", AutoTeskBridge.ExePath().EndsWith("AutoTeskClicker.exe", StringComparison.OrdinalIgnoreCase));

            AutoTeskBridge.SetQuickOption("SyncThemeWithWinFolder", false);
            AutoTeskBridge.SetQuickOption("SafeModeEnabled", true);
            AutoTeskConfigSummary s1 = AutoTeskBridge.ReadConfigSummary();
            Runner.Check("config.json criado", s1.HasConfigFile);
            Runner.Check("SyncTheme salvo como false", !s1.SyncTheme);
            Runner.Check("SafeMode salvo como true", s1.SafeMode);

            Directory.CreateDirectory(AutoTeskBridge.MacrosDir());
            File.WriteAllText(Path.Combine(AutoTeskBridge.MacrosDir(), "DemoMacro.json"), "{\"Name\":\"DemoMacro\",\"Steps\":[{\"Kind\":8,\"DelayMs\":200}]}", Encoding.UTF8);
            string bundle = Path.Combine(tmp, "atc-bundle.json");
            AutoTeskBridge.ExportConfig(bundle);
            Runner.Check("ExportConfig gerou JSON", File.Exists(bundle));

            File.Delete(Path.Combine(AutoTeskBridge.MacrosDir(), "DemoMacro.json"));
            AutoTeskImportResult imp = AutoTeskBridge.ImportConfig(bundle);
            Runner.Check("ImportConfig JSON ok", imp.Ok);
            Runner.Eq("ImportConfig restaurou macro", imp.MacrosImported, 1);
            Runner.Check("DemoMacro.json restaurada", File.Exists(Path.Combine(AutoTeskBridge.MacrosDir(), "DemoMacro.json")));

            string iniPath = Path.Combine(tmp, "AutoClickerPro.ini");
            File.WriteAllText(iniPath, "[cfg]\r\nms=0\r\nburst=5\r\nbutton=1\r\nhkType=1\r\nhkCode=5\r\nblock=1\r\n", Encoding.UTF8);
            AutoTeskImportResult impIni = AutoTeskBridge.ImportConfig(iniPath);
            Runner.Check("ImportConfig .ini legado ok", impIni.Ok && impIni.FromLegacyIni);
            AutoTeskConfigSummary s2 = AutoTeskBridge.ReadConfigSummary();
            Runner.Check("Modo Seguro mantido apos .ini", s2.SafeMode);

            string sampleRel = "[{\"tag_name\":\"v1.0.0\",\"name\":\"AutoTeskClicker 1.0.0\",\"prerelease\":false,\"draft\":false,\"assets\":[{\"name\":\"AutoTeskClicker.exe\",\"browser_download_url\":\"https://example.com/AutoTeskClicker.exe\",\"size\":237568},{\"name\":\"AutoTeskClicker.exe.sha256\",\"browser_download_url\":\"https://example.com/AutoTeskClicker.exe.sha256\",\"size\":90}]}]";
            List<ReleaseItem> rels = Updater.ParseReleases(sampleRel);
            Runner.Eq("ParseReleases do AutoTeskClicker", rels.Count, 1);
            Runner.Check("Asset exe encontrado", rels[0].ExeUrl.EndsWith(".exe"));
            Runner.Check("Asset sha256 encontrado", rels[0].Sha256Url.EndsWith(".sha256"));

            // Testes de idioma compartilhado (EN padrao / PT / ES)
            string lf = AppPaths.File("lang.txt");
            if (File.Exists(lf)) File.Delete(lf);
            Lang.Load();
            Runner.Eq("Idioma padrao = En", Lang.Current, AppLang.En);
            Runner.Eq("EN Settings", Lang.Tr("Configurações"), "Settings");
            Lang.Set(AppLang.Es, true);
            Lang.Load();
            Runner.Eq("ES persistido", Lang.Current, AppLang.Es);
            Runner.Eq("ES Ajustes", Lang.Tr("Configurações"), "Ajustes");
            Lang.Set(AppLang.Pt, true);
            Lang.Load();
            Runner.Eq("PT persistido", Lang.Current, AppLang.Pt);
            Runner.Eq("PT Configuracoes", Lang.Tr("Configurações"), "Configurações");
        }
    }
}
