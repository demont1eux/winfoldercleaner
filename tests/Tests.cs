using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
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
            Runner.Eq("limita atualização", bad.RefreshMs, 250);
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
            Runner.Eq("AssemblyVersion", ver, "3.0.0.0");
            Runner.Eq("Updater.CurrentVersion", Updater.CurrentVersion(), "3.0.0");

            string ch = Path.Combine(Runner.RepoRoot, "CHANGELOG.md");
            if (File.Exists(ch))
            {
                string[] lines = File.ReadAllLines(ch, Encoding.UTF8);
                string first = lines.FirstOrDefault(l => l.StartsWith("## "));
                Runner.Eq("primeira seção do CHANGELOG", (first ?? "").Trim(), "## 3.0.0");
            }
            else Runner.Check("CHANGELOG.md existe", false, ch);

            string readme = Path.Combine(Runner.RepoRoot, "README.md");
            if (File.Exists(readme)) Runner.Check("README cita 3.0", File.ReadAllText(readme, Encoding.UTF8).Contains("3.0"));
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
}
