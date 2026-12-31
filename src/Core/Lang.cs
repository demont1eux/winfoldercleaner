using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public enum AppLang { En = 0, Pt = 1, Es = 2 }

    // Shared language system (English default, Portuguese, Spanish).
    // Syncs with AutoTeskClicker via %APPDATA%\WinFolderCleaner\lang.txt.
    public static class Lang
    {
        public static AppLang Current = AppLang.En;

        static readonly Dictionary<string, string[]> ByKey = BuildKeys();
        static readonly Dictionary<string, string[]> ByPtText = BuildTextMap();
        static readonly Dictionary<object, string> OriginalText = new Dictionary<object, string>();

        public static string Code(AppLang l)
        {
            if (l == AppLang.Pt) return "pt";
            if (l == AppLang.Es) return "es";
            return "en";
        }

        public static string DisplayName(AppLang l)
        {
            if (l == AppLang.Pt) return "Português";
            if (l == AppLang.Es) return "Español";
            return "English";
        }

        public static AppLang Parse(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return AppLang.En;
            string s = raw.Trim().ToLowerInvariant();
            if (s.StartsWith("pt")) return AppLang.Pt;
            if (s.StartsWith("es")) return AppLang.Es;
            return AppLang.En;
        }

        public static void Load()
        {
            try
            {
                string f = AppPaths.File("lang.txt");
                if (File.Exists(f))
                {
                    Current = Parse(File.ReadAllText(f, Encoding.UTF8));
                    return;
                }
            }
            catch { }
            Current = AppLang.En;
        }

        public static void Set(AppLang lang, bool save)
        {
            Current = lang;
            if (!save) return;
            try
            {
                string f = AppPaths.File("lang.txt");
                string dir = Path.GetDirectoryName(f);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(f, Code(lang), Encoding.UTF8);
            }
            catch { }
        }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string[] arr;
            if (ByKey.TryGetValue(key, out arr) && arr != null && arr.Length >= 3)
                return arr[(int)Current];
            return key;
        }

        public static string Tr(string ptText)
        {
            if (string.IsNullOrEmpty(ptText)) return "";
            if (Current == AppLang.Pt) return ptText;
            string[] arr;
            if (ByPtText.TryGetValue(ptText, out arr) && arr != null && arr.Length >= 3)
                return arr[(int)Current];
            return ptText;
        }

        // Translates known Portuguese labels/buttons/checks in a live control tree cleanly and reversibly
        public static void TranslateTree(Control root)
        {
            if (root == null) return;
            string txt = root.Text;
            if (!string.IsNullOrEmpty(txt))
            {
                string orig;
                if (!OriginalText.TryGetValue(root, out orig))
                {
                    if (ByPtText.ContainsKey(txt))
                    {
                        orig = txt;
                        OriginalText[root] = orig;
                    }
                }
                if (orig != null)
                {
                    string mapped = Tr(orig);
                    if (root.Text != mapped) root.Text = mapped;
                }
            }
            foreach (Control ch in root.Controls) TranslateTree(ch);
        }

        static Dictionary<string, string[]> BuildKeys()
        {
            var d = new Dictionary<string, string[]>(StringComparer.Ordinal);
            Action<string, string, string, string> A = delegate(string k, string en, string pt, string es)
            {
                d[k] = new string[] { en, pt, es };
            };
            A("version", "Version ", "Versão ", "Versión ");
            A("theme_prefix", "Theme: ", "Tema: ", "Tema: ");
            A("updates", "Updates", "Atualizações", "Actualizaciones");
            A("lang_section", "Language", "Idioma", "Idioma");
            A("lang_desc", "Choose the interface language (synced automatically with AutoTeskClicker).", "Escolha o idioma do programa (sincronizado com o AutoTeskClicker).", "Elige el idioma de la interfaz (sincronizado con AutoTeskClicker).");
            A("lang_changed", "Language updated", "Idioma atualizado", "Idioma actualizado");
            return d;
        }

        static Dictionary<string, string[]> BuildTextMap()
        {
            var d = new Dictionary<string, string[]>(StringComparer.Ordinal);
            Action<string, string, string> A = delegate(string pt, string en, string es)
            {
                d[pt] = new string[] { en, pt, es };
            };

            // Sidebar groups
            A("Limpeza & disco", "Cleanup & disk", "Limpieza y disco");
            A("Sistema & saúde", "System & health", "Sistema y salud");
            A("Desempenho & jogos", "Performance & gaming", "Rendimiento y juegos");
            A("Registro", "Logs & settings", "Registro y ajustes");

            // Sidebar tabs
            A("Início", "Home", "Inicio");
            A("Scanner", "Scanner", "Escáner");
            A("Pastas", "Folders", "Carpetas");
            A("Armazenamento", "Storage", "Almacenamiento");
            A("Discos", "Disks", "Discos");
            A("Limpeza", "Cleanup", "Limpieza");
            A("Desinstalador", "Uninstaller", "Desinstalador");
            A("Saúde", "Health", "Salud");
            A("Meu PC", "My PC", "Mi PC");
            A("Inicialização", "Startup", "Inicio");
            A("Processos", "Processes", "Procesos");
            A("Conexões", "Connections", "Conexiones");
            A("Otimização", "Optimization", "Optimización");
            A("Desempenho", "Performance", "Rendimiento");
            A("GPU", "GPU", "GPU");
            A("HUD", "HUD", "HUD");
            A("Histórico", "History", "Historial");
            A("Configurações", "Settings", "Ajustes");
            A("Atualizações", "Updates", "Actualizaciones");

            // Settings page headers & sections
            A("Aparência, temas, cor personalizada, inicialização com o Windows e preferências do programa",
              "Language, themes, custom accent color, Windows startup, AutoTeskClicker and preferences",
              "Idioma, temas, color personalizado, inicio con Windows, AutoTeskClicker y preferencias");
            A("Verificar atualizações", "Check for updates", "Buscar actualizaciones");
            A("Temas e aparência", "Themes & appearance", "Temas y apariencia");
            A("Escolha o tema visual do programa ou defina qualquer cor de destaque personalizada.",
              "Choose the visual theme or pick any custom accent color.",
              "Elige el tema visual o define cualquier color de acento personalizado.");
            A("Cor de destaque (escolha uma pronta ou qualquer cor personalizada):",
              "Accent color (pick a preset or any custom color):",
              "Color de acento (elige uno o cualquier color personalizado):");
            A("Aplicar HEX", "Apply HEX", "Aplicar HEX");
            A("Cor personalizada...", "Custom color...", "Color personalizado...");
            A("Tamanho do texto nas listas:", "List text size:", "Tamaño de texto:");
            A("Normal (100%)", "Normal (100%)", "Normal (100%)");
            A("Grande (112%)", "Large (112%)", "Grande (112%)");
            A("Extra (125%)", "Extra (125%)", "Extra (125%)");
            A("Inicialização e comportamento", "Startup & behavior", "Inicio y comportamiento");
            A("Controle se o programa ou a HUD abrem junto com o Windows e qual aba aparece primeiro.",
              "Control whether the app or HUD starts with Windows and which tab opens first.",
              "Controla si la app o el HUD inician con Windows y qué pestaña abre primero.");
            A("Iniciar o WinFolderCleaner automaticamente ao entrar no Windows",
              "Start WinFolderCleaner automatically with Windows",
              "Iniciar WinFolderCleaner automáticamente con Windows");
            A("Abrir minimizado quando iniciar automaticamente com o Windows",
              "Start minimized when launching with Windows",
              "Abrir minimizado al iniciar con Windows");
            A("Iniciar a HUD de FPS e temperaturas automaticamente ao entrar no Windows",
              "Start the FPS & temperature HUD automatically with Windows",
              "Iniciar el HUD de FPS y temperaturas automáticamente con Windows");
            A("Aba inicial ao abrir o programa:", "Default tab on startup:", "Pestaña inicial al abrir:");

            // AutoTeskClicker integration section
            A("AutoTeskClicker — Auto Clicker, Teclas & Macros",
              "AutoTeskClicker — Auto Clicker, Keys & Macros",
              "AutoTeskClicker — Auto Clicker, Teclas y Macros");
            A("Baixe, atualize e gerencie as configurações (JSON / AutoClickerPro.ini) direto pelo WinFolderCleaner.",
              "Download, update and manage settings (JSON / legacy AutoClickerPro.ini) right inside WinFolderCleaner.",
              "Descarga, actualiza y gestiona ajustes (JSON / AutoClickerPro.ini) dentro de WinFolderCleaner.");
            A("Baixar AutoTeskClicker", "Download AutoTeskClicker", "Descargar AutoTeskClicker");
            A("Abrir AutoTeskClicker", "Open AutoTeskClicker", "Abrir AutoTeskClicker");
            A("Atualizar / Verificar", "Update / Check", "Actualizar / Verificar");
            A("Página no GitHub", "GitHub Page", "Página en GitHub");
            A("Sincronizar tema do AutoTeskClicker com o WinFolderCleaner",
              "Sync AutoTeskClicker theme with WinFolderCleaner",
              "Sincronizar tema de AutoTeskClicker con WinFolderCleaner");
            A("Pausar cliques sobre o AutoTeskClicker (Recomendado)",
              "Pause clicking while hovering AutoTeskClicker (Recommended)",
              "Pausar clics sobre AutoTeskClicker (Recomendado)");
            A("Exportar config (.json)", "Export config (.json)", "Exportar config (.json)");
            A("Importar (.json / .ini)", "Import (.json / .ini)", "Importar (.json / .ini)");
            A("Abrir pasta de config", "Open config folder", "Abrir carpeta config");

            // Updates & data section
            A("Atualizações, permissões e dados", "Updates, permissions & data", "Actualizaciones, permisos y datos");
            A("Verificação de novas versões no GitHub, permissão de administrador e arquivos locais.",
              "GitHub update checks, administrator elevation and local files.",
              "Comprobación en GitHub, permisos de administrador y archivos locales.");
            A("Verificar atualizações automaticamente ao abrir o programa",
              "Check for updates automatically on startup",
              "Buscar actualizaciones automáticamente al abrir");
            A("Abrir pasta de configurações e logs", "Open config & logs folder", "Abrir carpeta de ajustes y logs");
            A("Limpar logs do programa", "Clear program logs", "Limpiar logs del programa");
            A("Executando como Administrador", "Running as Administrator", "Ejecutando como Administrador");
            A("Reiniciar como Administrador", "Restart as Administrator", "Reiniciar como Administrador");
            A("Restaurar configurações padrão", "Restore default settings", "Restaurar ajustes");

            // Home page titles
            A("Visão geral em tempo real, atalhos rápidos e saúde do seu computador",
              "Real-time overview, quick shortcuts and PC health",
              "Resumen en tiempo real, atajos rápidos y salud del PC");
            A("Abrir HUD", "Open HUD", "Abrir HUD");
            A("Procurar o que pesa", "Find big folders", "Buscar qué pesa más");
            A("Liberar RAM", "Free RAM", "Liberar RAM");
            A("Revisar e limpar", "Review & clean", "Revisar y limpiar");

            // Other common pages
            A("Lixeira, temporários e cache de shaders", "Recycle bin, temp files and shader caches", "Papelera, temporales y cachés de shaders");
            A("Explorar e analisar qualquer pasta", "Browse and analyze any folder", "Explorar y analizar cualquier carpeta");
            A("O que mais pesa no PC e está parado", "Largest and unused folders on your PC", "Carpetas más grandes y sin uso");
            A("Registro de limpezas e ações", "Log of cleanups and actions", "Registro de limpiezas y acciones");

            return d;
        }
    }
}
