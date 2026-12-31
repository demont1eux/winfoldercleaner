using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public class AppxApp
    {
        public string Name = "";
        public string DisplayName = "";
        public string PackageFullName = "";
        public string PackageFamilyName = "";
        public string Publisher = "";
        public string Version = "";
        public string InstallLocation = "";
        public string IconPath = "";
        public string SignatureKind = "";
        public bool IsFramework;
        public bool NonRemovable;
        public bool IsProtected;
        public string ProtectedReason = "";

        public bool IsEdge;
        public bool EdgeUninstallable;
        public string EdgeUninstallCmd = "";
        public string EdgeExplanation = "";

        public string ShownName { get { return !string.IsNullOrWhiteSpace(DisplayName) ? DisplayName : Name; } }
    }

    // Gerenciador oficial de pacotes Appx/MSIX e verificação ética do Microsoft Edge (Fase 4).
    // Nunca altera políticas de região, nunca grava em Software\Policies e nunca força exclusão do Edge.
    public static class AppxManager
    {
        static readonly string[] ProtectedNames = new string[]
        {
            "Microsoft.WindowsStore",
            "Microsoft.StorePurchaseApp",
            "Microsoft.DesktopAppInstaller",
            "Microsoft.WebView2*",
            "Microsoft.Win32WebViewHost",
            "Microsoft.UI.Xaml",
            "Microsoft.VCLibs",
            "Microsoft.NET.Native",
            "Microsoft.WindowsAppRuntime",
            "Microsoft.SecHealthUI",
            "MicrosoftWindows.Client.",
            "Microsoft.AAD.BrokerPlugin",
            "Microsoft.AccountsControl",
            "Microsoft.LockApp",
            "Microsoft.Windows.ShellExperienceHost",
            "Microsoft.Windows.StartMenuExperienceHost",
            "Microsoft.Windows.Search",
            "Microsoft.Services.Store.Engagement",
            "Microsoft.Windows.CloudExperienceHost",
            "Microsoft.Windows.ContentDeliveryManager",
            "Microsoft.Windows.OOBENetwork",
            "Microsoft.XboxIdentityProvider",
            "Microsoft.HEIFImageExtension",
            "Microsoft.VP9VideoExtensions",
            "Microsoft.WebMediaExtensions"
        };

        public static void EvaluateProtection(AppxApp app)
        {
            if (app == null) return;
            app.IsProtected = false;
            app.ProtectedReason = "";

            if (app.IsEdge)
            {
                if (!app.EdgeUninstallable)
                {
                    app.IsProtected = true;
                    app.ProtectedReason = app.EdgeExplanation;
                }
                return;
            }

            if (app.NonRemovable)
            {
                app.IsProtected = true;
                app.ProtectedReason = "Marcado pelo Windows como não removível (NonRemovable).";
                return;
            }
            if (app.IsFramework)
            {
                app.IsProtected = true;
                app.ProtectedReason = "Framework/biblioteca compartilhada exigida por outros aplicativos.";
                return;
            }
            if (string.Equals(app.SignatureKind, "System", StringComparison.OrdinalIgnoreCase))
            {
                app.IsProtected = true;
                app.ProtectedReason = "Componente assinado como parte essencial do Windows.";
                return;
            }
            string n = app.Name ?? "";
            for (int i = 0; i < ProtectedNames.Length; i++)
            {
                string pat = ProtectedNames[i];
                if (pat.EndsWith("*"))
                {
                    string prefix = pat.Substring(0, pat.Length - 1);
                    if (n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        app.IsProtected = true;
                        app.ProtectedReason = "Componente protegido (Store, WebView2 ou runtime necessário pelo Windows).";
                        return;
                    }
                }
                else if (pat.EndsWith("."))
                {
                    if (n.StartsWith(pat, StringComparison.OrdinalIgnoreCase))
                    {
                        app.IsProtected = true;
                        app.ProtectedReason = "Componente crítico da interface/experiência do Windows.";
                        return;
                    }
                }
                else if (n.Equals(pat, StringComparison.OrdinalIgnoreCase) || n.StartsWith(pat + ".", StringComparison.OrdinalIgnoreCase))
                {
                    app.IsProtected = true;
                    app.ProtectedReason = "Componente protegido (Store, WebView2 ou runtime necessário pelo Windows).";
                    return;
                }
            }
        }

        // Correção #6: nunca gravar em Software\Policies nem falsificar região.
        public static void EvaluateEdgeStatus(bool noRemove, string uninstallString, out bool canUninstall, out string explanation)
        {
            canUninstall = !noRemove && !string.IsNullOrWhiteSpace(uninstallString);
            if (canUninstall)
            {
                explanation = "O próprio Windows/Edge disponibiliza a opção oficial de desinstalação neste sistema.";
            }
            else
            {
                explanation =
                    "Neste Windows, o Microsoft Edge não oferece desinstalação oficial (NoRemove=1).\n\n" +
                    "Por segurança, este app NÃO altera políticas do sistema, NÃO falsifica região e NÃO apaga pastas à força.\n\n" +
                    "Para reduzir o impacto do Edge sem quebrar o WebView2 ou Widgets, desative dentro do próprio Edge:\n" +
                    "1. Abra edge://settings/system (botão abaixo)\n" +
                    "2. Desligue \"Inicialização rápida\" (Startup Boost)\n" +
                    "3. Desligue \"Continuar executando extensões e aplicativos em segundo plano quando o Microsoft Edge estiver fechado\".";
            }
        }

        public static List<AppxApp> LoadAll()
        {
            List<AppxApp> list = new List<AppxApp>();
            if (!Ctx.IsWindows) return list;

            try
            {
                string cmd = "Get-AppxPackage | Select-Object Name,PackageFullName,PackageFamilyName,Publisher,Version,InstallLocation,IsFramework,NonRemovable,SignatureKind | ConvertTo-Json -Compress";
                ProcessStartInfo si = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + cmd + "\"");
                si.UseShellExecute = false;
                si.RedirectStandardOutput = true;
                si.CreateNoWindow = true;
                si.StandardOutputEncoding = Encoding.UTF8;
                using (Process p = Process.Start(si))
                {
                    string json = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(30000);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        json = json.Trim();
                        if (json.StartsWith("{")) json = "[" + json + "]";
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        ser.MaxJsonLength = 16 * 1024 * 1024;
                        List<Dictionary<string, object>> rows = ser.Deserialize<List<Dictionary<string, object>>>(json);
                        if (rows != null)
                        {
                            for (int i = 0; i < rows.Count; i++)
                            {
                                Dictionary<string, object> r = rows[i];
                                AppxApp a = new AppxApp();
                                a.Name = Str(r, "Name");
                                a.PackageFullName = Str(r, "PackageFullName");
                                a.PackageFamilyName = Str(r, "PackageFamilyName");
                                a.Publisher = CleanPublisher(Str(r, "Publisher"));
                                a.Version = Str(r, "Version");
                                a.InstallLocation = Str(r, "InstallLocation");
                                a.SignatureKind = Str(r, "SignatureKind");
                                a.IsFramework = Bool(r, "IsFramework");
                                a.NonRemovable = Bool(r, "NonRemovable");
                                a.DisplayName = ReadFriendlyName(a.InstallLocation, a.Name);
                                a.IconPath = ResolveAppxLogo(a.InstallLocation);
                                EvaluateProtection(a);
                                list.Add(a);
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { Crash.Log("Appx", "Listar", ex); }

            AppxApp edge = DetectEdge();
            if (edge != null) list.Insert(0, edge);

            return list.OrderByDescending(x => x.IsEdge).ThenBy(x => x.IsProtected).ThenBy(x => x.ShownName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static AppxApp DetectEdge()
        {
            try
            {
                using (RegistryKey bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                using (RegistryKey k = bk.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge", false))
                {
                    if (k == null) return null;
                    string ver = Convert.ToString(k.GetValue("DisplayVersion") ?? "");
                    string loc = Convert.ToString(k.GetValue("InstallLocation") ?? "");
                    string uninst = Convert.ToString(k.GetValue("UninstallString") ?? "");
                    bool noRemove = false;
                    object nr = k.GetValue("NoRemove");
                    if (nr != null) { try { noRemove = Convert.ToInt32(nr) == 1; } catch { } }

                    bool can; string expl;
                    EvaluateEdgeStatus(noRemove, uninst, out can, out expl);

                    AppxApp a = new AppxApp();
                    a.Name = "Microsoft.Edge";
                    a.DisplayName = "Microsoft Edge";
                    a.PackageFullName = "Microsoft Edge (Win32)";
                    a.Publisher = "Microsoft Corporation";
                    a.Version = ver;
                    a.InstallLocation = loc;
                    a.IsEdge = true;
                    a.IconPath = BrowserCleaner.ResolveBrowserExe("Microsoft Edge", new string[] { "msedge" });
                    if (string.IsNullOrEmpty(a.IconPath) && !string.IsNullOrEmpty(loc))
                    {
                        string ec = Path.Combine(loc, "msedge.exe");
                        if (File.Exists(ec)) a.IconPath = ec;
                    }
                    a.EdgeUninstallable = can;
                    a.EdgeUninstallCmd = uninst;
                    a.EdgeExplanation = expl;
                    EvaluateProtection(a);
                    return a;
                }
            }
            catch { return null; }
        }

        public static string OpenEdgeSystemSettings()
        {
            if (!Ctx.IsWindows) return "Disponível apenas no Windows.";
            try
            {
                Process.Start(new ProcessStartInfo("microsoft-edge:edge://settings/system") { UseShellExecute = true });
                return null;
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo("msedge.exe", "edge://settings/system") { UseShellExecute = true });
                    return null;
                }
                catch (Exception ex) { return "Não foi possível abrir as configurações do Edge: " + ex.Message; }
            }
        }

        // Apenas desativa entrada existente em HKCU\Run / StartupApproved (sem tocar em Software\Policies).
        public static string DisableEdgeUserStartup(out bool found)
        {
            found = false;
            try
            {
                List<StartupItem> items = SysInfo.Startup();
                int changed = 0;
                foreach (StartupItem s in items)
                {
                    if (!s.Key.StartsWith("HKCU")) continue;
                    string n = (s.Name ?? "").ToLowerInvariant();
                    string e = (s.Exe ?? "").ToLowerInvariant();
                    if (n.Contains("microsoftedge") || n.Contains("msedge") || e.EndsWith(@"\msedge.exe"))
                    {
                        found = true;
                        if (s.Enabled)
                        {
                            string err = SysInfo.SetStartup(s, false);
                            if (err != null) return err;
                            changed++;
                        }
                    }
                }
                if (changed > 0)
                    HistoryLog.Add("Desinstalador", "Desativar inicialização do Edge (HKCU)", "Microsoft Edge", "Sucesso", "Ativado", "Desativado", false, "");
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static string RemovePackage(AppxApp app, bool allUsers)
        {
            if (app == null) return "Pacote inválido.";
            if (app.IsProtected) return app.ProtectedReason != "" ? app.ProtectedReason : "Este pacote é protegido pelo Windows.";
            if (app.IsEdge) return "Use o fluxo oficial do Edge ou abra edge://settings/system.";
            if (!Ctx.IsWindows) return "Remoção Appx disponível apenas no Windows.";

            string pkg = (app.PackageFullName ?? "").Replace("'", "''");
            if (pkg == "") return "PackageFullName vazio.";

            if (!allUsers)
            {
                try
                {
                    ProcessStartInfo si = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"Remove-AppxPackage -Package '" + pkg + "'\"");
                    si.UseShellExecute = false;
                    si.RedirectStandardError = true;
                    si.CreateNoWindow = true;
                    using (Process p = Process.Start(si))
                    {
                        string err = p.StandardError.ReadToEnd();
                        p.WaitForExit(120000);
                        if (p.ExitCode != 0)
                            return string.IsNullOrWhiteSpace(err) ? "Remove-AppxPackage retornou código " + p.ExitCode : err.Trim();
                    }
                    HistoryLog.Add("Desinstalador", "Remover app da Store (só você)", app.ShownName, "Sucesso", app.PackageFullName, "Removido para o usuário atual", false, "");
                    return null;
                }
                catch (Exception ex) { return ex.Message; }
            }

            string dir = Path.Combine(Path.GetTempPath(), "wfc-appx-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(dir);
                string ps1 = Path.Combine(dir, "rmappx.ps1");
                string rep = Path.Combine(dir, "status.txt");
                string script =
                    "$ErrorActionPreference = 'Stop'\r\n" +
                    "try {\r\n" +
                    "  Remove-AppxPackage -AllUsers -Package '" + pkg + "'\r\n" +
                    "  Set-Content -LiteralPath '" + rep.Replace("'", "''") + "' -Value 'OK' -Encoding UTF8\r\n" +
                    "} catch {\r\n" +
                    "  Set-Content -LiteralPath '" + rep.Replace("'", "''") + "' -Value ('ERR|' + $_.Exception.Message) -Encoding UTF8\r\n" +
                    "}\r\n";
                File.WriteAllText(ps1, script, new UTF8Encoding(true));

                ProcessStartInfo si = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps1 + "\"");
                si.UseShellExecute = true;
                si.Verb = "runas";
                using (Process p = Process.Start(si))
                {
                    if (p != null) p.WaitForExit(180000);
                }

                string status = File.Exists(rep) ? File.ReadAllText(rep).Trim() : "";
                if (status.StartsWith("OK", StringComparison.Ordinal))
                {
                    HistoryLog.Add("Desinstalador", "Remover app da Store (todos os usuários)", app.ShownName, "Sucesso", app.PackageFullName, "Removido para todos os usuários", false, "");
                    return null;
                }
                if (status.StartsWith("ERR|", StringComparison.Ordinal)) return status.Substring(4);
                return "Não foi possível confirmar a remoção do pacote.";
            }
            catch (Win32Exception wex) { return Maintenance.Explain(wex); }
            catch (Exception ex) { return ex.Message; }
            finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
        }

        public static string ResolveAppxLogo(string installLocation)
        {
            if (string.IsNullOrWhiteSpace(installLocation)) return "";
            try
            {
                string mf = Path.Combine(installLocation, "AppxManifest.xml");
                if (!File.Exists(mf)) return "";
                XmlDocument doc = new XmlDocument();
                doc.Load(mf);

                string rel = "";
                XmlNode ve = doc.SelectSingleNode("//*[local-name()='VisualElements']");
                if (ve != null && ve.Attributes != null)
                {
                    XmlAttribute a44 = ve.Attributes["Square44x44Logo"];
                    XmlAttribute al = ve.Attributes["Logo"];
                    if (a44 != null && !string.IsNullOrWhiteSpace(a44.Value)) rel = a44.Value;
                    else if (al != null && !string.IsNullOrWhiteSpace(al.Value)) rel = al.Value;
                }
                if (rel == "")
                {
                    XmlNode pl = doc.SelectSingleNode("//*[local-name()='Properties']/*[local-name()='Logo']");
                    if (pl != null && !string.IsNullOrWhiteSpace(pl.InnerText)) rel = pl.InnerText.Trim();
                }
                if (rel == "") return "";

                rel = rel.Replace('/', '\\').TrimStart('\\');
                string direct = Path.Combine(installLocation, rel);
                if (File.Exists(direct)) return direct;

                string dir = Path.GetDirectoryName(direct);
                string stem = Path.GetFileNameWithoutExtension(direct);
                string ext = Path.GetExtension(direct);
                if (string.IsNullOrEmpty(ext)) ext = ".png";
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "";

                string[] suffixes = new string[] { ".targetsize-48", ".targetsize-32", ".targetsize-24", ".scale-200", ".scale-150", ".scale-125", ".scale-100" };
                for (int i = 0; i < suffixes.Length; i++)
                {
                    string cand = Path.Combine(dir, stem + suffixes[i] + ext);
                    if (File.Exists(cand)) return cand;
                }

                string[] matches = Directory.GetFiles(dir, stem + "*" + ext);
                string best = "";
                for (int i = 0; i < matches.Length; i++)
                {
                    string fn = Path.GetFileName(matches[i]).ToLowerInvariant();
                    if (fn.Contains("contrast-white") || fn.Contains("contrast-black") || fn.Contains("altform-unplated"))
                    {
                        if (best == "") best = matches[i];
                        continue;
                    }
                    return matches[i];
                }
                return best;
            }
            catch { return ""; }
        }

        static string ReadFriendlyName(string installLocation, string fallbackName)
        {
            try
            {
                if (string.IsNullOrEmpty(installLocation)) return fallbackName;
                string mf = Path.Combine(installLocation, "AppxManifest.xml");
                if (!File.Exists(mf)) return fallbackName;
                XmlDocument doc = new XmlDocument();
                doc.Load(mf);
                XmlNode dn = doc.SelectSingleNode("//*[local-name()='Properties']/*[local-name()='DisplayName']");
                if (dn != null && !string.IsNullOrWhiteSpace(dn.InnerText) && !dn.InnerText.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                    return dn.InnerText.Trim();
            }
            catch { }
            return fallbackName;
        }

        static string CleanPublisher(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            if (raw.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
            {
                int comma = raw.IndexOf(',');
                return comma > 3 ? raw.Substring(3, comma - 3).Trim() : raw.Substring(3).Trim();
            }
            return raw.Trim();
        }

        static string Str(Dictionary<string, object> d, string k)
        {
            object o;
            return d.TryGetValue(k, out o) && o != null ? Convert.ToString(o).Trim() : "";
        }

        static bool Bool(Dictionary<string, object> d, string k)
        {
            object o;
            if (!d.TryGetValue(k, out o) || o == null) return false;
            if (o is bool) return (bool)o;
            return string.Equals(Convert.ToString(o), "true", StringComparison.OrdinalIgnoreCase);
        }
    }
}
