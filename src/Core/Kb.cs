using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WinFolderCleanerApp
{
    public class Known
    {
        public string Key, App, Desc, Risk, Kind;
        public string[] Keys;
        public bool User;
    }

    // Base de conhecimento: chaves;separadas | App | Descrição | Risco (Baixo/Medio/Alto) | Tipo (cache, regen, user, system, browser, game, dev, driver, app)
    public static class KB
    {
        static readonly string[] Lines = new string[] {
            "microsoft|Microsoft / Windows|Dados do Windows e de apps Microsoft (Office, Edge, Teams, credenciais). Não apague.|Alto|system",
            "packages|Apps da Microsoft Store|Dados de todos os apps da Store (Fotos, WhatsApp, Xbox...). Não apague.|Alto|system",
            "programs|Programas instalados só para você|Discord, VS Code, Python e outros. Apagar quebra os programas.|Alto|system",
            "temp|Temporários do Windows|Arquivos temporários. O que estiver em uso é ignorado.|Baixo|cache",
            "d3dscache;dxcache;glcache;nv_cache;optixcache;computecache|Cache de shaders|Cache gráfico. O driver ou o jogo recria.|Baixo|cache",
            "crashdumps|Relatórios de travamento|Despejos de memória de apps que travaram. Inúteis no dia a dia.|Baixo|cache",
            "cef;inetcache;webcache;fontcache;diagnostics|Cache do Windows/Chromium|Cache recriado automaticamente.|Baixo|cache",
            "nvidia;nvidia corporation|NVIDIA (driver e NVIDIA App)|Pasta do driver NVIDIA. Consome muito espaço porque guarda CACHE de shaders dos jogos (DXCache, GLCache, ComputeCache) e instaladores antigos de driver. Use \"Limpar cache de dentro\" para apagar só os shaders/instaladores com segurança (os jogos recriam o cache ao abrir). Perfis e configs (NvBackend, Drs) são pequenos: mantenha.|Medio|driver",
            "amd|AMD (Radeon Software / Adrenalin)|Pasta do driver AMD Radeon. Consome muito espaço principalmente por causa do CACHE de shaders (DxCache, DxcCache, GLCache, VkCache) e instaladores antigos do Adrenalin. Use \"Limpar cache de dentro\" para liberar GBs com segurança (o driver recria os shaders ao jogar). Perfis de jogos/overclock são pequenos: mantenha.|Medio|driver",
            "intel|Intel (Gráficos / Arc / UHD)|Pasta de drivers gráficos Intel. O que pesa é o cache de shaders (ShaderCache, DXCache), que pode ser limpo com segurança.|Medio|driver",
            "realtek;dolby;nahimic;logitech;razer;corsair;steelseries;hyperx|Periféricos / Áudio|Drivers e perfis de mouse, teclado, headset ou áudio.|Medio|driver",
            "google|Google (Chrome e outros)|Perfil do Chrome: senhas, extensões, histórico. Os caches ficam dentro e podem ser limpos; o perfil não.|Alto|browser",
            "mozilla|Firefox|Perfis do Firefox (senhas, favoritos). O cache pode ser limpo.|Alto|browser",
            "opera software;opera stable|Opera|Perfil do Opera (senhas, favoritos).|Alto|browser",
            "brave software|Brave|Perfil do Brave (senhas, favoritos).|Alto|browser",
            "discord|Discord|Login e configurações do Discord. O cache de dentro pode ser limpo.|Medio|app",
            "spotify|Spotify|Músicas em cache/offline e login. O cache pode ser limpo.|Medio|app",
            "steam|Steam|Em AppData fica só cache, logs e config. Os jogos ficam na pasta de bibliotecas Steam.|Baixo|game",
            "epicgameslauncher;epic games|Epic Games Launcher|Cache e config do launcher. Os jogos ficam em Program Files.|Baixo|game",
            ".minecraft;minecraft;mojang|Minecraft|Mundos (saves), mods e resource packs. IMPORTANTE.|Alto|game",
            "modrinthapp;com.modrinth.theseus;modrinth|Modrinth App (launcher de Minecraft)|Launcher do Minecraft. Cada subpasta tem um papel: profiles = suas instâncias (mods, mundos, configs: NÃO apague); meta = Minecraft/Java/bibliotecas baixados (recriável); caches = cache (pode limpar).|Medio|game",
            "curseforge|CurseForge (modpacks)|Instâncias e modpacks. Instances = seus mundos e mods (não apague); cache = pode limpar.|Medio|game",
            "prismlauncher;prism launcher|Prism Launcher (Minecraft)|Instâncias Minecraft. instances = seus mundos e mods; libraries/assets/meta/java = recriáveis; cache = pode limpar.|Medio|game",
            "gdlauncher;gdlauncher_next;multimc;atlauncher;.technic;.lunarclient;lunarclient;tlauncher|Launcher de Minecraft|Launcher/cliente Minecraft. As instâncias têm seus mundos e mods.|Medio|game",
            "roblox|Roblox|Versões baixadas do Roblox e logs. O jogo baixa de novo.|Baixo|game",
            "riot client;riotgames;riot games;league of legends;valorant;vanguard|Riot Client / Riot Games|Launcher e dados de jogos da Riot (Valorant, LoL). Guarda login, configurações e metadados de instalação: NÃO apague a pasta inteira. Se houver cache/logs dentro, limpe só o cache.|Alto|game",
            "battle.net;ubisoft game launcher;overwolf;electronic arts;ea desktop;rockstar games;gog.com;itch|Launcher de jogos|Config, saves locais e cache de launcher de jogos.|Medio|game",
            "retroarch;dolphin emulator;pcsx2;rpcs3;ppsspp;cemu;yuzu;ryujinx;citra|Emulador de jogos|Saves (memory cards), BIOS, configurações e cache de shaders de emulador. NÃO apague sem backup dos saves.|Alto|game",
            "unity;unrealengine;godot|Unity / Unreal / Godot|Cache, saves de jogos ou configs das engines.|Medio|game",
            "code;vscode|Visual Studio Code|Configurações, extensões e cache do VS Code. Caches podem ser limpos.|Medio|dev",
            "cursor|Cursor (editor)|Configurações e cache do Cursor.|Medio|dev",
            "jetbrains|JetBrains (IntelliJ, PyCharm...)|Config e cache das IDEs JetBrains.|Medio|dev",
            "npm;npm-cache;yarn;pnpm;.npm|Cache de pacotes JavaScript|Pacotes baixados. Recriável.|Baixo|cache",
            "pip;.cache;huggingface;torch|Cache Python / modelos de IA|Pacotes e modelos baixados. Recriável, mas pode demorar para baixar.|Baixo|regen",
            "python|Python|Pacotes e pip instalados. Apagar quebra scripts.|Medio|dev",
            "nuget;.nuget|NuGet (.NET)|Pacotes NuGet baixados. O dotnet baixa de novo.|Baixo|regen",
            "ms-playwright|Playwright|Navegadores de teste baixados. Recriável.|Baixo|regen",
            "docker;docker desktop|Docker Desktop|Discos virtuais com imagens, volumes e containers. Podem ter dados seus.|Alto|dev",
            "ollama|Ollama (modelos de IA)|Modelos baixados. Recriável, mas grande e demorado.|Medio|dev",
            "lm-studio;.lmstudio|LM Studio|Modelos de IA baixados.|Medio|dev",
            "anthropic;claude|Claude|Config, login e cache do app Claude.|Medio|app",
            "whatsapp;telegram desktop;zoom;slack;notion;figma;postman|Aplicativo de comunicação|Login, histórico e cache do app.|Medio|app",
            "obs-studio|OBS Studio|Cenas e perfis do OBS. Não apague.|Medio|app",
            "adobe|Adobe|Config e cache de mídia (Premiere, Photoshop...). O cache pode ser limpo.|Medio|app",
            "capcut|CapCut|Projetos e cache do CapCut. Projetos não voltam.|Medio|app",
            "davinci resolve;blackmagic design|DaVinci Resolve|Projetos, bibliotecas e cache.|Medio|app",
            "blender;blenderfoundation|Blender|Config e add-ons do Blender.|Medio|app",
            "dropbox;onedrive;google drive;drivefs;megasync|Sincronização na nuvem|Config e cache. Seus arquivos ficam na pasta de sincronização, não aqui.|Medio|app",
            "ssh;.ssh|OpenSSH|Chaves SSH. Apagar pode tirar seu acesso a servidores/GitHub.|Alto|system",
            "icloud;apple computer;apple|Apple / iCloud / iTunes|Backups de iPhone e config do iCloud. Podem ser insubstituíveis.|Alto|app",
            "avast;avg;kaspersky lab;malwarebytes;mcafee;norton;symantec;eset;bitdefender;avira|Antivírus|Config e quarentena do antivírus.|Medio|app",
            "vlc;7-zip;winrar;ccleaner|Utilitário|Configurações do programa.|Baixo|app",
            "maxon|Maxon (Cinema 4D / Red Giant)|Configurações, plugins e cache de mídia/render do Maxon Cinema 4D. O cache dentro pode ser limpo.|Medio|app",
            "flowframes|Flowframes (interpolação de vídeo)|Modelos de IA, configs e arquivos temporários de vídeo. Frames temporários ocupam muito espaço.|Medio|app",
            "tiktok live studio;bytedance|TikTok LIVE Studio|Cenas, login, recursos baixados e cache de transmissão.|Medio|app",
            "vivaldi|Vivaldi|Perfil do Vivaldi (senhas, favoritos, extensões). O cache dentro pode ser limpo.|Alto|browser",
            "microsoft\\edge;edge|Microsoft Edge|Perfil do Edge (senhas, favoritos). O cache interno pode ser limpo; o perfil não.|Alto|browser",
            "windsurf;antigravity|Editor / IDE com IA|Configurações, extensões e cache do editor. Caches podem ser limpos; perfis não.|Medio|dev",
            ".cargo;cargo;.rustup;rustup|Rust (Cargo / Rustup)|Toolchains e cache de crates compilados. Recriável via cargo/rustup, mas pode demorar.|Medio|dev",
            ".gradle;gradle;.m2|Java (Gradle / Maven)|Cache de dependências e builds Java/Android. Recriável ao compilar.|Baixo|regen",
            "go;gopath|Go (Golang)|Cache de módulos e compilação Go. Recriável via go build/mod.|Baixo|regen",
            "comfyui;stable-diffusion;automatic1111|ComfyUI / Stable Diffusion|Modelos de IA, LoRAs, workflows e saídas geradas. NÃO apague sem verificar.|Alto|dev",
            "openai;chatgpt|ChatGPT Desktop|Login, cache e configurações do app ChatGPT.|Medio|app",
            "obsidian;logseq|Obsidian / Logseq|Configurações e cache de notas. Seus cofres (vaults) ficam na pasta escolhida.|Medio|app",
        };

        static readonly Dictionary<string, Known> map = new Dictionary<string, Known>();
        static List<KeyValuePair<string, Known>> byLen = new List<KeyValuePair<string, Known>>();
        public static int Count;

        public static string UserFile()
        {
            return AppPaths.File("ensinado.txt");
        }
        public static string RulesDir()
        {
            return AppPaths.File("rules");
        }

        static KB() { Reload(); }

        public static void Reload()
        {
            lock (map)
            {
                map.Clear(); Count = 0;
                List<string> lines = new List<string>();
                try { if (File.Exists(UserFile())) foreach (string l in File.ReadAllLines(UserFile())) if (l.Trim().Length > 0 && l.Contains("|")) lines.Add("U" + l); } catch { }
                try
                {
                    string rdir = RulesDir();
                    if (Directory.Exists(rdir))
                        foreach (string rf in Directory.GetFiles(rdir, "*.txt"))
                            foreach (string l in File.ReadAllLines(rf))
                                if (l.Trim().Length > 0 && !l.TrimStart().StartsWith("#") && l.Contains("|")) lines.Add("U" + l);
                }
                catch { }
                foreach (string l in Lines) lines.Add("B" + l);
                foreach (string raw in lines)
                {
                    string[] p = raw.Substring(1).Split(new[] { '|' });
                    if (p.Length < 5) continue;
                    Known k = new Known();
                    k.User = raw[0] == 'U';
                    k.Keys = p[0].Split(new[] { ';' }).Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0).ToArray();
                    if (k.Keys.Length == 0) continue;
                    k.Key = k.Keys[0]; k.App = p[1]; k.Desc = p[2]; k.Risk = p[3]; k.Kind = p[4];
                    bool added = false;
                    foreach (string key in k.Keys) if (!map.ContainsKey(key)) { map[key] = k; added = true; }
                    if (added) Count++;
                }
                byLen = map.OrderByDescending(x => x.Key.Length).ToList();
            }
        }

        public static Known Find(string nl)
        {
            lock (map)
            {
                Known k;
                if (map.TryGetValue(nl, out k)) return k;
                foreach (var kv in byLen)
                {
                    string key = kv.Key;
                    if (key.Length >= 4 && (nl.StartsWith(key + " ") || nl.StartsWith(key + "-") || nl.StartsWith(key + "_") || nl.StartsWith(key + "."))) return kv.Value;
                    if (key.Length >= 8 && nl.Contains(key)) return kv.Value;
                }
                return null;
            }
        }

        // grava o que o usuário ensinou
        public static void Teach(string folder, string app, string desc, string kind)
        {
            string risk = kind == "cache" ? "Baixo" : (kind == "regen" ? "Medio" : "Alto");
            string line = folder.ToLowerInvariant().Replace("|", " ") + "|" + app.Replace("|", " ") + "|" + desc.Replace("|", " ").Replace("\n", " ") + "|" + risk + "|" + kind;
            Directory.CreateDirectory(Path.GetDirectoryName(UserFile()));
            List<string> keep = new List<string>();
            try { if (File.Exists(UserFile())) keep.AddRange(File.ReadAllLines(UserFile()).Where(l => !l.StartsWith(folder.ToLowerInvariant() + "|"))); } catch { }
            keep.Add(line);
            File.WriteAllLines(UserFile(), keep.ToArray());
            Reload();
        }
    }

    public class ChildRule { public string Kind, Note; }

    // Regras por subpasta: dentro de NVIDIA, Modrinth etc. o que é cache, recriável, dado seu ou configuração.
    public static class ChildKb
    {
        static readonly string[] Raw = new string[] {
            "nvidia|dxcache;glcache;computecache;nv_cache;optixcache;shadercache|cache|Cache de shaders dos jogos. O driver recria automaticamente ao abrir cada jogo; é a parte que mais ocupa e pode ser limpa com segurança.",
            "nvidia|downloader;installer2;nvidia installer;update|cache|Instaladores antigos de driver já baixados. Pode apagar com segurança.",
            "nvidia|cefcache;webcache;logs|cache|Cache interno do NVIDIA App/GeForce Experience. Pode limpar.",
            "nvidia|nvbackend;drs;nvidia app;nvidia geforce experience;nvtelemetry;nvstreamsvc|config|Perfis de jogos, login e configurações da NVIDIA. São pequenos: mantenha.",
            "amd|dxcache;dxccache;glcache;vkcache;oclcache;shadercache;radeoncache|cache|Cache de shaders da placa AMD Radeon. O driver recria ao jogar; pode limpar com segurança.",
            "amd|install;packages;download;amd_install;logs|cache|Instaladores antigos do AMD Adrenalin e logs. Pode apagar.",
            "amd|cn;radeonsoftware;profiles;settings|config|Perfis de jogos, fan e configurações do AMD Adrenalin. Mantenha.",
            "intel|shadercache;dxcache;glcache;logs|cache|Cache de shaders gráficos Intel. Pode limpar.",
            "riot client;riotgames;riot games|logs;crashes;cache;webcache;gpu_cache;code cache|cache|Logs e cache do Riot Client. Pode limpar.",
            "riot client;riotgames;riot games|data;config;metadata;install;privatesettings.yaml;riotgamesprivatesettings.yaml|config|Login, configurações e metadados do Riot Client. NÃO apague.",
            "modrinthapp;com.modrinth.theseus;modrinth|profiles;instances|user|Suas instâncias do Minecraft: mods, mundos (saves) e configurações. NÃO apague.",
            "modrinthapp;com.modrinth.theseus;modrinth|meta|regen|Minecraft, Java e bibliotecas baixados. O app baixa de novo ao abrir um perfil; só apague se precisar de espaço.",
            "modrinthapp;com.modrinth.theseus;modrinth|caches|cache|Cache do app. Pode limpar.",
            "modrinthapp;com.modrinth.theseus;modrinth|app.db;settings.json;theseus.db|config|Login e configurações do launcher.",
            "curseforge|instances;minecraft|user|Seus modpacks e mundos. NÃO apague.",
            "curseforge|cache;temp;overwolf|cache|Cache. Pode limpar.",
            "prismlauncher;prism launcher|instances|user|Suas instâncias: mundos e mods. NÃO apague.",
            "prismlauncher;prism launcher|libraries;assets;meta;java;cache|regen|Baixado pelo launcher: recriável.",
            ".minecraft;minecraft|saves;mods;resourcepacks;shaderpacks;screenshots;config|user|Seus mundos, mods e configs. NÃO apague.",
            ".minecraft;minecraft|versions;libraries;assets;runtime;bin|regen|Arquivos do jogo baixados. Recriável.",
            ".minecraft;minecraft|logs;crash-reports|cache|Logs. Pode apagar.",
            "discord|local storage;session storage;indexeddb;sentry|config|Login e preferências do Discord.",
            "spotify|users;prefs|config|Login e preferências do Spotify.",
            "spotify|data;storage;browser|cache|Músicas em cache. O Spotify baixa de novo.",
            "google|user data;chrome|config|Perfil do navegador: senhas, favoritos, extensões. Não apague.",
            "steam|steamapps|regen|Jogos instalados. Dá para baixar de novo, mas é pesado.",
            "steam|userdata|user|Saves na nuvem local, configs de controle e screenshots da Steam. NÃO apague.",
            "steam|htmlcache;logs;dumps;depotcache;appcache;shadercache|cache|Cache do Steam e shaders pré-compilados. Pode limpar (o Steam recria).",
            "epicgameslauncher;epic games|webcache;webcache_4430;logs;crashes|cache|Cache web e logs da Epic Games. Pode limpar.",
            "epicgameslauncher;epic games|vaultcache|user|Assets baixados do Marketplace/Fab (Unreal). NÃO apague se você usa projetos Unreal.",
            "epicgameslauncher;epic games|manifests;config|config|Manifestos de jogos instalados e configurações da Epic. NÃO apague.",
            "discord|cache;code cache;gpucache;dawncache;crashpad;logs|cache|Cache de mídia e interface do Discord. Pode limpar.",
            "obs-studio|logs;crashes;profiler_data|cache|Logs e relatórios de travamento do OBS. Pode limpar.",
            "obs-studio|basic;global.ini;plugin_config|config|Suas cenas, fontes e perfis do OBS Studio. NÃO apague.",
            "google;mozilla;opera software;opera stable;brave software;vivaldi|cache;code cache;gpucache;grshadercache;dawngraphitecache;shadercache;crashpad;cache2|cache|Cache de navegação do navegador. Pode limpar sem perder senhas ou favoritos.",
            "cursor;windsurf;antigravity|cacheddata;cachedextensions;logs;crashpad;gpucache;code cache;cache;workspacestorage|cache|Cache do editor. Pode limpar.",
            "cursor;windsurf;antigravity|user|config|Suas configurações, atalhos e snippets.",
            "jetbrains|caches;log;tmp|cache|Cache e índices das IDEs JetBrains. Recriável ao abrir o projeto.",
            "jetbrains|options;keymaps;codestyles;templates|config|Suas configurações da IDE JetBrains. NÃO apague.",
            "roblox|versions|regen|Versões do Roblox. Baixa de novo ao jogar.",
            "docker;docker desktop|wsl;data|user|Discos virtuais: imagens, volumes e containers. Pode ter dados seus.",
            "ollama|models|regen|Modelos baixados. Baixa de novo, mas é grande.",
            "lm-studio;.lmstudio|models|regen|Modelos baixados. Baixa de novo, mas é grande.",
            "code;vscode|cacheddata;cachedextensions;cachedextensionvsixs;logs;crashpad;gpucache;code cache;cache;workspacestorage|cache|Cache do VS Code. Pode limpar.",
            "code;vscode|user|config|Suas configurações, atalhos e snippets.",
            "obs-studio|basic;global.ini|config|Suas cenas, fontes e perfis do OBS Studio. NÃO apague.",
            "adobe|media cache files;media cache;peak files;common|cache|Cache de mídia do Adobe. Pode limpar.",
            "pip;.cache;huggingface;torch|hub;models;http|regen|Modelos e pacotes baixados. Recriável.",
        };

        static readonly Dictionary<string, Dictionary<string, ChildRule>> rules = Build();
        static readonly HashSet<string> cacheNames = new HashSet<string>(new string[] {
            "cache", "caches", "code cache", "gpucache", "dawncache", "grshadercache", "shadercache", "cache2", "media cache", "media cache files",
            "temp", "tmp", "logs", "log", "crash reports", "crashpad", "crashes", "dumps", "d3dscache", "dxcache", "glcache", "computecache", "nv_cache",
            "inetcache", "webcache", "htmlcache", "service worker", "blob_storage", "component_crx_cache", "cacheddata", "__pycache__", "optixcache", "thumbcache" });

        static readonly HashSet<string> saveNames = new HashSet<string>(new string[] {
            "saves", "save", "savedgames", "saved games", "savegames", "savedata", "save_data", "worlds", "userdata", "replays", "memcards", "memorycards", "profiles", "instances", "shaderpacks", "resourcepacks", "vaultcache" });

        static readonly HashSet<string> configNames = new HashSet<string>(new string[] {
            "config", "configs", "configuration", "settings", "prefs", "preferences", "user data", "keybinds", "presets", "themes", "plugins", "addons", "extensions" });

        static Dictionary<string, Dictionary<string, ChildRule>> Build()
        {
            var d = new Dictionary<string, Dictionary<string, ChildRule>>();
            foreach (string r in Raw)
            {
                string[] p = r.Split(new[] { '|' });
                foreach (string par in p[0].Split(new[] { ';' }))
                {
                    Dictionary<string, ChildRule> m;
                    if (!d.TryGetValue(par, out m)) { m = new Dictionary<string, ChildRule>(); d[par] = m; }
                    foreach (string ch in p[1].Split(new[] { ';' })) m[ch] = new ChildRule { Kind = p[2], Note = p[3] };
                }
            }
            return d;
        }

        public static bool IsCacheName(string nl) { return cacheNames.Contains(nl); }
        public static bool IsSaveName(string nl) { return saveNames.Contains(nl); }
        public static bool IsConfigName(string nl) { return configNames.Contains(nl); }

        public static ChildRule Find(string parentKey, string child)
        {
            Dictionary<string, ChildRule> m; ChildRule r;
            string cl = child.ToLowerInvariant();
            if (parentKey != null && rules.TryGetValue(parentKey, out m) && m.TryGetValue(cl, out r)) return r;
            if (cacheNames.Contains(cl)) return new ChildRule { Kind = "cache", Note = "Cache ou arquivos temporários. O app recria." };
            if (saveNames.Contains(cl)) return new ChildRule { Kind = "user", Note = "Provável save de jogo, mundos ou perfis. NÃO apague sem backup." };
            if (configNames.Contains(cl)) return new ChildRule { Kind = "config", Note = "Configurações, preferências ou extensões do programa." };
            return null;
        }
    }
}
