using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public class RegValue
    {
        public string Key, Name, StrValue; public int Value; public bool IsString;
        public RegValue(string key, string name, int value) { Key = key; Name = name; Value = value; }
        public RegValue(string key, string name, string value) { Key = key; Name = name; StrValue = value; IsString = true; }
    }

    public class Tweak
    {
        public string Id = "", Title = "", Sub = "", Changes = "", Category = "Desempenho";
        public string Benefits = "", Risks = "", UndoNote = "";
        public bool Recommended, IsPower, IsRestore;
        public int Os;                       // 0 = qualquer Windows, 10 = só Windows 10, 11 = só Windows 11
        public Func<string> Blocked;         // texto do motivo se algo (política) impede o ajuste; null = livre
        public RegValue[] Values = new RegValue[0];
        public string BlockedReason() { try { return Blocked == null ? null : Blocked(); } catch { return null; } }
    }

    // Ajustes reversíveis do usuário (HKCU) e plano de energia, além de restauração de recursos
    // desativados por ferramentas de debloat (Widgets, Clima/Notícias, Win+V, Snap).
    // Nenhum serviço essencial ou componente de segurança é desativado.
    public static class Optimizer
    {
        const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";

        static string BackupFile() { return AppPaths.File("otimizacao-backup.txt"); }

        public static bool HasBattery()
        {
            try { return (System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0; }
            catch { return true; }
        }

        // Só aparecem os ajustes que existem na versão do Windows em uso (Win 11 não vê opções do Win 10 e vice-versa).
        public static List<Tweak> All() { return All(WinInfo.Current()); }
        public static List<Tweak> All(WinInfo w)
        {
            List<Tweak> r = new List<Tweak>();
            foreach (Tweak t in AllRaw())
                if (t.Os == 0 || (t.Os == 11 && w.IsWin11) || (t.Os == 10 && w.IsWin10)) r.Add(t);
            return r;
        }

        static string WidgetsBlock()
        {
            List<WinInfo.Blocker> b = WinInfo.WidgetBlockers();
            if (b.Count == 0) return null;
            return "Bloqueado por política do sistema (" + b.Count + "): " + b[0].Reason + ". Use Manutenção > Reparar Widgets.";
        }

        static List<Tweak> AllRaw()
        {
            bool battery = HasBattery();
            return new List<Tweak>
            {
                new Tweak { Id = "gamemode", Category = "Desempenho", Title = "Ligar o Modo de Jogo do Windows", Sub = "O Windows dá prioridade ao jogo em primeiro plano", Recommended = true,
                    Changes = "Ativa o Modo de Jogo nativo em Configurações > Jogos > Modo de Jogo.",
                    Benefits = "Reduz interrupções de atualização e melhora estabilidade de FPS durante jogos.",
                    Risks = "Baixo: afeta apenas processos em segundo plano enquanto um jogo está aberto.",
                    UndoNote = "Reversível pelo botão Desfazer ou na Central de Histórico.",
                    Values = new[] { new RegValue(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) } },

                new Tweak { Id = "power", Category = "Desempenho", Title = "Plano de energia: Alto desempenho", IsPower = true, Recommended = !battery,
                    Sub = battery ? "Notebook detectado: gasta mais bateria e esquenta mais" : "PC de mesa detectado: recomendado",
                    Changes = "Troca o plano de energia ativo para Alto Desempenho.",
                    Benefits = "Mantém clock da CPU mais responsivo e reduz quedas de desempenho.",
                    Risks = battery ? "Aumenta consumo de bateria e temperatura em notebooks." : "Consumo elétrico ligeiramente maior em repouso.",
                    UndoNote = "Restaura automaticamente o plano de energia anterior." },

                new Tweak { Id = "suggestions", Category = "Privacidade", Title = "Parar apps e sugestões automáticas", Sub = "Impede a instalação silenciosa de apps promovidos", Recommended = true,
                    Changes = "Desliga sugestões no Menu Iniciar e instalação automática de apps patrocinados.",
                    Benefits = "Evita bloatware automático e reduz uso de disco/rede em segundo plano.",
                    Risks = "Nenhum: você continua instalando o que quiser pela Microsoft Store.",
                    UndoNote = "Reversível a qualquer momento.",
                    Values = new[] { new RegValue(Cdm, "SilentInstalledAppsEnabled", 0), new RegValue(Cdm, "SystemPaneSuggestionsEnabled", 0), new RegValue(Cdm, "SubscribedContent-338389Enabled", 0) } },

                new Tweak { Id = "bingsearch", Category = "Privacidade", Title = "Desativar busca web (Bing) no Menu Iniciar", Sub = "Menu Iniciar busca só arquivos e apps locais, muito mais rápido", Recommended = true,
                    Changes = "Desliga a integração do Bing na caixa de pesquisa do Menu Iniciar.",
                    Benefits = "Pesquisa local instantânea sem enviar o que você digita para a web.",
                    Risks = "Pesquisas na web passam a ser feitas direto no navegador.",
                    UndoNote = "Reversível restaurando o valor anterior do registro.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0) } },

                new Tweak { Id = "adid", Category = "Privacidade", Title = "Desativar ID de publicidade do Windows", Sub = "Impede rastreamento de anúncios entre aplicativos", Recommended = true,
                    Changes = "Desativa o identificador de publicidade do usuário em Privacidade.",
                    Benefits = "Mais privacidade sem impactar nenhum aplicativo.",
                    Risks = "Nenhum.",
                    UndoNote = "Reversível restaurando o valor anterior.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0) } },

                new Tweak { Id = "bgapps", Category = "Desempenho", Title = "Reduzir apps da Store em segundo plano", Sub = "Impede que apps UWP rodem sem necessidade quando fechados",
                    Changes = "Define GlobalUserDisabled = 1 em BackgroundAccessApplications (apenas apps UWP/Store).",
                    Benefits = "Economiza RAM, CPU e bateria em segundo plano.",
                    Risks = "Notificações de alguns apps da Microsoft Store podem só chegar ao abri-los.",
                    UndoNote = "Reversível restaurando a permissão em segundo plano.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1) } },

                new Tweak { Id = "dvr", Category = "Desempenho", Title = "Desligar gravação de jogos da Xbox Game Bar", Sub = "Você PERDE a gravação pela Game Bar (NVIDIA e OBS continuam)",
                    Changes = "Desliga a captura contínua em segundo plano da Game Bar.",
                    Benefits = "Reduz uso de VRAM/GPU e evita quedas de FPS em jogos.",
                    Risks = "Atalhos de gravação da Xbox Game Bar param de gravar.",
                    UndoNote = "Reversível restaurando os valores anteriores.",
                    Values = new[] { new RegValue(@"System\GameConfigStore", "GameDVR_Enabled", 0),
                        new RegValue(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
                        new RegValue(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0) } },

                new Tweak { Id = "transparency", Category = "Interface", Title = "Desligar transparência do Windows", Sub = "Muda o visual; alivia um pouco a placa de vídeo (DWM)",
                    Changes = "Barra de tarefas e menus ficam sólidos em vez de translúcidos.",
                    Benefits = "Pequena redução de uso da GPU pelo compositor de janelas.",
                    Risks = "Apenas visual.",
                    UndoNote = "Reversível restaurando a transparência.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0) } },

                new Tweak { Id = "taskbaranim", Category = "Interface", Title = "Desligar animações da barra de tarefas", Sub = "Resposta visual mais direta ao abrir e alternar janelas",
                    Changes = "Define TaskbarAnimations = 0 em Explorer\\Advanced.",
                    Benefits = "Sensação de maior agilidade na barra de tarefas.",
                    Risks = "Apenas visual.",
                    UndoNote = "Reversível restaurando o valor anterior.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 0) } },

                // --- Restauração de recursos desativados por debloat ---
                new Tweak { Id = "restore_widgets", Category = "Restauração", IsRestore = true, Os = 11, Blocked = WidgetsBlock, Title = "Mostrar Widgets na barra de tarefas", Sub = "Reativa o ícone de Clima/Widgets caso tenha sido removido por debloat",
                    Changes = "Define TaskbarDa = 1 em Explorer\\Advanced.",
                    Benefits = "Traz de volta o painel de Widgets e previsão do tempo no Windows 11.",
                    Risks = "Nenhum. Se o botão de Widgets estiver cinza com \"gerenciado pela organização\" (comum no AtlasOS), é política do sistema: use Manutenção > Reparar Widgets.",
                    UndoNote = "Reversível ocultando os Widgets novamente.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 1) } },

                new Tweak { Id = "restore_feeds", Category = "Restauração", IsRestore = true, Os = 10, Blocked = WidgetsBlock, Title = "Mostrar Clima e Notícias na barra de tarefas", Sub = "Reativa Notícias e Interesses na barra de tarefas do Windows 10",
                    Changes = "Define ShellFeedsTaskbarViewMode = 0 em Explorer\\Feeds.",
                    Benefits = "Restaura o widget de clima e notícias removido por scripts de debloat.",
                    Risks = "Nenhum.",
                    UndoNote = "Reversível desativando novamente.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Feeds", "ShellFeedsTaskbarViewMode", 0) } },

                new Tweak { Id = "restore_clipboard", Category = "Restauração", IsRestore = true, Title = "Restaurar Histórico da Área de Transferência (Win+V)", Sub = "Reativa o histórico de textos e imagens copiados",
                    Changes = "Define EnableClipboardHistory = 1 em Microsoft\\Clipboard.",
                    Benefits = "Permite acessar vários itens copiados pressionando Win + V.",
                    Risks = "Nenhum.",
                    UndoNote = "Reversível desativando o histórico.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Clipboard", "EnableClipboardHistory", 1) } },

                new Tweak { Id = "restore_snap", Category = "Restauração", IsRestore = true, Os = 11, Title = "Restaurar Assistente de Ajuste (Snap Layouts)", Sub = "Reativa sugestões de organização de janelas ao encostar nas bordas",
                    Changes = "Define EnableSnapAssistFlyout = 1 em Explorer\\Advanced.",
                    Benefits = "Facilita dividir a tela entre vários aplicativos no Windows 11.",
                    Risks = "Nenhum.",
                    UndoNote = "Reversível desativando o Snap Assist.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "EnableSnapAssistFlyout", 1) } },

                new Tweak { Id = "taskbar_left", Category = "Interface", Os = 11, Title = "Alinhar a barra de tarefas à esquerda", Sub = "Ícones começam na esquerda, como no Windows 10",
                    Changes = "Define TaskbarAl = 0 em Explorer\\Advanced.",
                    Benefits = "Posição previsível dos ícones; o Menu Iniciar fica no canto.",
                    Risks = "Apenas visual.",
                    UndoNote = "Reversível: volta ao centro.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", 0) } },

                new Tweak { Id = "show_ext", Category = "Interface", Recommended = true, Title = "Mostrar extensões de arquivos (.exe, .pdf, .zip)", Sub = "Evita cair em arquivos falsos como 'fatura.pdf.exe'",
                    Changes = "Define HideFileExt = 0 em Explorer\\Advanced.",
                    Benefits = "Mais segurança e clareza no Explorer ao identificar o tipo real de cada arquivo.",
                    Risks = "Nenhum.",
                    UndoNote = "Reversível ocultando novamente.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0) } },

                new Tweak { Id = "feedback", Category = "Privacidade", Recommended = true, Title = "Desativar pedidos de feedback do Windows", Sub = "Impede notificações pedindo avaliação do sistema",
                    Changes = "Define NumberOfSIUFInPeriod = 0 em Siuf\\Rules.",
                    Benefits = "Menos interrupções e coleta de feedback em segundo plano.",
                    Risks = "Nenhum.",
                    UndoNote = "Reversível restaurando o valor anterior.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0) } },

                new Tweak { Id = "mouse_accel", Category = "Desempenho", Title = "Desativar aceleração do mouse (precisão 1:1)", Sub = "Desliga 'Aprimorar precisão do ponteiro' para mira consistente em jogos",
                    Changes = "Define MouseSpeed = 0 e zera os limiares em Control Panel\\Mouse.",
                    Benefits = "Movimento do mouse 100% linear (essencial em jogos de tiro / FPS).",
                    Risks = "No começo o cursor pode parecer um pouco mais direto na área de trabalho.",
                    UndoNote = "Reversível restaurando a configuração anterior do mouse.",
                    Values = new[] { new RegValue(@"Control Panel\Mouse", "MouseSpeed", "0"), new RegValue(@"Control Panel\Mouse", "MouseThreshold1", "0"), new RegValue(@"Control Panel\Mouse", "MouseThreshold2", "0") } },

                new Tweak { Id = "windowed_opt", Category = "Desempenho", Os = 11, Recommended = true, Title = "Otimizações para jogos em janela (Flip Model)", Sub = "Reduz latência em jogos sem borda (borderless) no Windows 11",
                    Changes = "Ativa SwapEffectUpgradeEnable=1 em DirectX\\UserGpuPreferences.",
                    Benefits = "Menor input lag e suporte melhor a VRR/G-Sync/FreeSync em modo janela sem borda.",
                    Risks = "Nenhum: recurso oficial do Windows 11.",
                    UndoNote = "Reversível restaurando o valor anterior.",
                    Values = new[] { new RegValue(@"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", "SwapEffectUpgradeEnable=1;") } },

                new Tweak { Id = "lock_ads", Category = "Privacidade", Recommended = true, Title = "Remover dicas e anúncios da Tela de Bloqueio", Sub = "Limpa textos promocionais e curiosidades na tela de bloqueio",
                    Changes = "Desliga RotatingLockScreenOverlayEnabled e SubscribedContent-338387Enabled.",
                    Benefits = "Tela de bloqueio limpa e sem conteúdo baixado em segundo plano.",
                    Risks = "Nenhum.",
                    UndoNote = "Reversível restaurando os valores anteriores.",
                    Values = new[] { new RegValue(Cdm, "RotatingLockScreenOverlayEnabled", 0), new RegValue(Cdm, "SubscribedContent-338387Enabled", 0) } },

                new Tweak { Id = "tailored_exp", Category = "Privacidade", Recommended = true, Title = "Desativar experiências personalizadas", Sub = "Impede uso de dados de diagnóstico para recomendações e anúncios",
                    Changes = "Define TailoredExperiencesWithDiagnosticDataEnabled = 0 em Privacy.",
                    Benefits = "Mais privacidade sem afetar nenhum programa.",
                    Risks = "Nenhum.",
                    UndoNote = "Reversível restaurando o valor anterior.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0) } },

                // --- v3.5: ajustes novos (todos só do seu usuário, sem administrador, 100% reversíveis) ---
                new Tweak { Id = "welcome_tips", Category = "Privacidade", Recommended = true, Title = "Desativar dicas, sugestões e boas-vindas do Windows", Sub = "Chega de \"Aproveite ao máximo o Windows\" e de dicas nas Configurações",
                    Changes = "Desliga ContentDeliveryAllowed, SoftLandingEnabled e as assinaturas de conteúdo 310093, 338388, 338393, 353694, 353696 e 353698 do ContentDeliveryManager.",
                    Benefits = "Menos telas de boas-vindas, notificações promocionais e sugestões nas Configurações.",
                    Risks = "Nenhum: só deixa de mostrar propaganda e dicas.",
                    UndoNote = "Reversível restaurando os valores anteriores.",
                    Values = new[] { new RegValue(Cdm, "ContentDeliveryAllowed", 0), new RegValue(Cdm, "SoftLandingEnabled", 0),
                        new RegValue(Cdm, "SubscribedContent-310093Enabled", 0), new RegValue(Cdm, "SubscribedContent-338388Enabled", 0), new RegValue(Cdm, "SubscribedContent-338393Enabled", 0),
                        new RegValue(Cdm, "SubscribedContent-353694Enabled", 0), new RegValue(Cdm, "SubscribedContent-353696Enabled", 0), new RegValue(Cdm, "SubscribedContent-353698Enabled", 0) } },

                new Tweak { Id = "sync_ads", Category = "Privacidade", Recommended = true, Title = "Remover anúncios do OneDrive e Microsoft 365 no Explorer", Sub = "Some a faixa promocional no topo das pastas",
                    Changes = "Define ShowSyncProviderNotifications = 0 em Explorer\\Advanced.",
                    Benefits = "Explorer limpo, sem propaganda de armazenamento e assinaturas.",
                    Risks = "Nenhum. O OneDrive continua funcionando normalmente.",
                    UndoNote = "Reversível restaurando o valor anterior.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications", 0) } },

                new Tweak { Id = "start_track", Category = "Privacidade", Recommended = true, Title = "Parar de registrar os apps que você mais abre", Sub = "O Menu Iniciar deixa de montar \"Mais usados\" com base no seu histórico",
                    Changes = "Define Start_TrackProgs = 0 em Explorer\\Advanced.",
                    Benefits = "Menos rastreamento local de hábitos de uso.",
                    Risks = "A lista \"Mais usados\" do Menu Iniciar para de se atualizar.",
                    UndoNote = "Reversível restaurando o valor anterior.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0) } },

                new Tweak { Id = "typing_privacy", Category = "Privacidade", Recommended = true, Title = "Não coletar o que você digita e escreve", Sub = "Desliga a personalização de digitação, caneta e contatos",
                    Changes = "Define RestrictImplicitInkCollection = 1, RestrictImplicitTextCollection = 1, HarvestContacts = 0 e HttpAcceptLanguageOptOut = 1.",
                    Benefits = "O Windows para de aprender com sua escrita e de enviar a lista de idiomas aos sites.",
                    Risks = "As sugestões de texto do teclado do Windows ficam menos personalizadas.",
                    UndoNote = "Reversível restaurando os valores anteriores.",
                    Values = new[] { new RegValue(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1), new RegValue(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1),
                        new RegValue(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", 0), new RegValue(@"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", 1) } },

                new Tweak { Id = "copilot_off", Category = "Privacidade", Os = 11, Title = "Desativar o Copilot do Windows", Sub = "Tira o botão da barra de tarefas e desliga o Copilot para o seu usuário",
                    Changes = "Define TurnOffWindowsCopilot = 1 (política do usuário) e ShowCopilotButton = 0 em Explorer\\Advanced.",
                    Benefits = "Barra de tarefas mais limpa e menos processos de IA em segundo plano.",
                    Risks = "Você perde o atalho do Copilot. O app pode continuar instalado e ser aberto pela Store.",
                    UndoNote = "Reversível restaurando os valores anteriores.",
                    Values = new[] { new RegValue(@"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1), new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", 0) } },

                new Tweak { Id = "recall_off", Category = "Privacidade", Os = 11, Title = "Impedir análise de tela por IA (Recall e Click to Do)", Sub = "Política do seu usuário: não guardar capturas nem analisar o que está na tela",
                    Changes = "Define DisableAIDataAnalysis = 1 e DisableClickToDo = 1 em Policies\\Microsoft\\Windows\\WindowsAI (usuário atual).",
                    Benefits = "Mais privacidade em PCs com Recall e Click to Do (Windows 11 24H2 ou mais novo). Em outros PCs não faz diferença.",
                    Risks = "Você perde esses recursos de IA. A garantia total é a política do computador, que exige administrador.",
                    UndoNote = "Reversível restaurando os valores anteriores.",
                    Values = new[] { new RegValue(@"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1), new RegValue(@"Software\Policies\Microsoft\Windows\WindowsAI", "DisableClickToDo", 1) } },

                new Tweak { Id = "kbd_fast", Category = "Desempenho", Title = "Teclado com resposta mais rápida", Sub = "Menor atraso para repetir uma tecla e velocidade máxima de repetição",
                    Changes = "Define KeyboardDelay = 0 e KeyboardSpeed = 31 em Control Panel\\Keyboard.",
                    Benefits = "Teclas respondem e repetem mais rápido: menos latência em jogos e na digitação.",
                    Risks = "Pode causar letras repetidas se você segura as teclas sem querer. Vale após sair e entrar de novo no Windows.",
                    UndoNote = "Reversível restaurando os valores anteriores.",
                    Values = new[] { new RegValue(@"Control Panel\Keyboard", "KeyboardDelay", "0"), new RegValue(@"Control Panel\Keyboard", "KeyboardSpeed", "31") } },

                new Tweak { Id = "sticky_off", Category = "Desempenho", Title = "Não abrir o aviso de Teclas de Aderência em jogos", Sub = "Apertar Shift 5 vezes deixa de abrir a janela que tira o jogo da tela",
                    Changes = "Define Flags de StickyKeys = 26, Keyboard Response = 2 e ToggleKeys = 34 em Control Panel\\Accessibility.",
                    Benefits = "Evita minimizar o jogo por acidente ao apertar Shift, Num Lock ou outras teclas várias vezes.",
                    Risks = "Se você usa os atalhos de acessibilidade (Shift 5 vezes), eles deixam de funcionar. Vale após sair e entrar de novo no Windows.",
                    UndoNote = "Reversível restaurando os valores anteriores.",
                    Values = new[] { new RegValue(@"Control Panel\Accessibility\StickyKeys", "Flags", "26"), new RegValue(@"Control Panel\Accessibility\Keyboard Response", "Flags", "2"), new RegValue(@"Control Panel\Accessibility\ToggleKeys", "Flags", "34") } },

                new Tweak { Id = "menu_delay", Category = "Interface", Title = "Menus abrem sem espera", Sub = "Tira o atraso antes dos submenus aparecerem",
                    Changes = "Define MenuShowDelay = 0 em Control Panel\\Desktop.",
                    Benefits = "Sensação de interface mais ágil nos menus clássicos do Windows.",
                    Risks = "Apenas visual. Submenus abrem assim que o mouse passa por cima.",
                    UndoNote = "Reversível restaurando o valor anterior (padrão: 400).",
                    Values = new[] { new RegValue(@"Control Panel\Desktop", "MenuShowDelay", "0") } },

                new Tweak { Id = "shadows_off", Category = "Interface", Title = "Desligar sombras de lista e a prévia Aero Peek", Sub = "Menos efeitos para o Windows desenhar",
                    Changes = "Define ListviewShadow = 0 em Explorer\\Advanced, EnableAeroPeek = 0 em DWM e VisualFXSetting = 3 (personalizado).",
                    Benefits = "Pequena economia de GPU e memória de vídeo pelo compositor de janelas.",
                    Risks = "Apenas visual: some a sombra dos nomes na área de trabalho e a prévia ao passar o mouse na barra de tarefas.",
                    UndoNote = "Reversível restaurando os valores anteriores.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 3), new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ListviewShadow", 0), new RegValue(@"Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0) } },
            };
        }

        public static bool IsApplied(Tweak t)
        {
            if (!Ctx.IsWindows) return false;
            try
            {
                if (t.IsPower) return ActiveScheme() == HighPerf;
                foreach (RegValue v in t.Values)
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(v.Key))
                    {
                        object o = k == null ? null : k.GetValue(v.Name);
                        if (v.IsString) { if (!string.Equals(o as string, v.StrValue, StringComparison.OrdinalIgnoreCase)) return false; }
                        else { if (!(o is int) || (int)o != v.Value) return false; }
                    }
                return true;
            }
            catch { return false; }
        }

        static string PowerCfg(string args, out int code)
        {
            ProcessStartInfo si = new ProcessStartInfo("powercfg.exe", args);
            si.UseShellExecute = false; si.RedirectStandardOutput = true; si.CreateNoWindow = true;
            using (Process p = Process.Start(si)) { string s = p.StandardOutput.ReadToEnd(); p.WaitForExit(); code = p.ExitCode; return s; }
        }

        static string ActiveScheme()
        {
            int code; string s = PowerCfg("/getactivescheme", out code);
            Match m = Regex.Match(s, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            return code == 0 && m.Success ? m.Value.ToLowerInvariant() : "";
        }

        static void Remember(string line, string prefix)
        {
            List<string> lines = File.Exists(BackupFile()) ? File.ReadAllLines(BackupFile()).ToList() : new List<string>();
            if (lines.Any(l => l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) return;
            lines.Add(line);
            Directory.CreateDirectory(Path.GetDirectoryName(BackupFile()));
            File.WriteAllLines(BackupFile(), lines.ToArray());
        }

        public static string Apply(Tweak t)
        {
            try
            {
                string blocked = t.BlockedReason();
                if (blocked != null) return blocked;
                if (t.IsPower)
                {
                    string old = ActiveScheme();
                    if (old == "") return "não consegui ler o plano atual";
                    if (old == HighPerf) return null;
                    Remember("power|" + old, "power|");
                    int code; PowerCfg("/setactive " + HighPerf, out code);
                    if (code != 0) return "este PC não tem o plano Alto desempenho";
                    HistoryLog.Add("Otimização", t.Title, "Plano de Energia", "Sucesso", old, HighPerf, true, old, "power");
                    return null;
                }
                List<string> undoItems = new List<string>();
                List<string> beforeDesc = new List<string>();
                foreach (RegValue v in t.Values)
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(v.Key))
                    {
                        object o = k.GetValue(v.Name);
                        if (v.IsString)
                        {
                            if (o != null && k.GetValueKind(v.Name) != RegistryValueKind.String) return "valor com formato inesperado, não alterei";
                            string oldStr = o == null ? "-" : (o.ToString() ?? "").Replace("|", "").Replace("\r", "").Replace("\n", "");
                            string prefix = "regstr|" + v.Key + "|" + v.Name + "|";
                            Remember(prefix + oldStr, prefix);
                            undoItems.Add(v.Key + "|" + v.Name + "|" + oldStr);
                            beforeDesc.Add(v.Name + "=" + oldStr);
                            k.SetValue(v.Name, v.StrValue, RegistryValueKind.String);
                        }
                        else
                        {
                            if (o != null && k.GetValueKind(v.Name) != RegistryValueKind.DWord) return "valor com formato inesperado, não alterei";
                            string oldStr = o == null ? "-" : ((int)o).ToString();
                            string prefix = "reg|" + v.Key + "|" + v.Name + "|";
                            Remember(prefix + oldStr, prefix);
                            undoItems.Add(v.Key + "|" + v.Name + "|" + oldStr);
                            beforeDesc.Add(v.Name + "=" + oldStr);
                            k.SetValue(v.Name, v.Value, RegistryValueKind.DWord);
                        }
                    }
                HistoryLog.Add(t.IsRestore ? "Restauração" : "Otimização", t.Title, t.Category, "Sucesso", string.Join(", ", beforeDesc.ToArray()), "Aplicado", true, string.Join(";;", undoItems.ToArray()), "reg_hkcu");
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static bool CanUndo { get { return File.Exists(BackupFile()); } }

        public static string Undo()
        {
            if (!CanUndo) return null;
            List<string> failed = new List<string>();
            int ok = 0;
            foreach (string line in File.ReadAllLines(BackupFile()))
            {
                string[] p = line.Split(new[] { '|' });
                try
                {
                    if (p[0] == "power") { int code; PowerCfg("/setactive " + p[1], out code); if (code != 0) failed.Add(line); else ok++; }
                    else if (p[0] == "reg")
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(p[1]))
                        {
                            if (p[3] == "-") k.DeleteValue(p[2], false);
                            else k.SetValue(p[2], int.Parse(p[3]), RegistryValueKind.DWord);
                            ok++;
                        }
                    else if (p[0] == "regstr")
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(p[1]))
                        {
                            if (p[3] == "-") k.DeleteValue(p[2], false);
                            else k.SetValue(p[2], p[3], RegistryValueKind.String);
                            ok++;
                        }
                }
                catch { failed.Add(line); }
            }
            if (ok > 0) HistoryLog.Add("Reversão", "Desfazer todos os ajustes", "Registro / Energia", failed.Count == 0 ? "Sucesso" : "Parcial", "Ajustes aplicados", "Restaurado (" + ok + " itens)", false, "");
            if (failed.Count == 0) { File.Delete(BackupFile()); return null; }
            File.WriteAllLines(BackupFile(), failed.ToArray());
            return failed.Count + " item(ns) não puderam ser restaurados. Tente de novo.";
        }
    }
}
