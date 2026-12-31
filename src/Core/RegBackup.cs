using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public class RegValSnapshot
    {
        public string Name = "";
        public RegistryValueKind Kind = RegistryValueKind.String;
        public object Value;
    }

    public class RegKeySnapshot
    {
        public string FullPath = "";
        public List<RegValSnapshot> Values = new List<RegValSnapshot>();
    }

    // Backup automático de chaves do Registro em formato padrão .reg (UTF-16LE) antes de qualquer exclusão.
    public static class RegBackup
    {
        public static string BackupDir()
        {
            return AppPaths.File(Path.Combine("backups", "reg"));
        }

        public static string ServicesBackupDir()
        {
            return AppPaths.File(Path.Combine("backups", "services"));
        }

        public static string TasksBackupDir()
        {
            return AppPaths.File(Path.Combine("backups", "tasks"));
        }

        static readonly string[] CoreProtectedServices = new string[]
        {
            "WinDefend", "WdNisSvc", "Sense", "SecurityHealthService", "wscsvc",
            "TrustedInstaller", "wuauserv", "BITS", "UsoSvc", "DoSvc",
            "EventLog", "RpcSs", "RpcEptMapper", "DcomLaunch", "Dhcp", "Dnscache",
            "mpssvc", "BFE", "PlugPlay", "Power", "LSM", "SamSs", "LanmanServer",
            "LanmanWorkstation", "Themes", "AudioSrv", "AudioEndpointBuilder",
            "CryptSvc", "ProfSvc", "Schedule", "StateRepository", "TermService",
            "Winmgmt", "nsi", "netprofm", "WlanSvc", "NlaSvc", "Spooler", "SysMain"
        };

        public static bool IsProtectedService(string serviceName, string imagePath)
        {
            if (string.IsNullOrWhiteSpace(serviceName)) return true;
            string name = serviceName.Trim();
            for (int i = 0; i < CoreProtectedServices.Length; i++)
                if (name.Equals(CoreProtectedServices[i], StringComparison.OrdinalIgnoreCase)) return true;

            if (string.IsNullOrWhiteSpace(imagePath)) return true;
            string expanded = imagePath.Trim();
            try { if (expanded.IndexOf('%') >= 0) expanded = Environment.ExpandEnvironmentVariables(expanded); } catch { }
            UninstallCommand cmd = UninstallRegistry.SplitCommand(expanded, false);
            string exe = (cmd.Exe ?? "").Replace('/', '\\').Trim();
            if (exe == "") return true;

            string low = exe.ToLowerInvariant();
            if (low.EndsWith(".sys") || low.Contains(@"\drivers\") || low.Contains("svchost.exe")) return true;
            if (low.StartsWith(@"\systemroot\") || low.StartsWith(@"system32\")) return true;

            string dir = "";
            try { dir = Path.GetDirectoryName(exe); } catch { }
            if (string.IsNullOrEmpty(dir)) return true;
            return UninstallGuard.IsBlockedSystemOrRoot(dir);
        }

        public static string ExportServiceBackup(string serviceName, out string backupPath)
        {
            backupPath = "";
            if (!Ctx.IsWindows) return "Exportação de serviço disponível apenas no Windows.";
            try
            {
                string subKey = @"SYSTEM\CurrentControlSet\Services\" + serviceName;
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey key = baseKey.OpenSubKey(subKey, false))
                {
                    if (key == null) return "Serviço não encontrado no Registro.";
                    List<RegKeySnapshot> list = new List<RegKeySnapshot>();
                    CollectSnapshot(key, @"HKEY_LOCAL_MACHINE\" + subKey, list);
                    string dir = ServicesBackupDir();
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "_" + SafeFileName(serviceName) + ".reg");
                    File.WriteAllText(file, SerializeRegFile(list), new UnicodeEncoding(false, true));
                    backupPath = file;
                    return null;
                }
            }
            catch (Exception ex) { return "Falha ao exportar backup do serviço: " + ex.Message; }
        }

        public static string DeleteServiceWithBackup(string serviceName, string imagePath, out string backupPath, out string error)
        {
            backupPath = "";
            error = null;
            if (IsProtectedService(serviceName, imagePath))
            {
                error = "Bloqueado: este serviço é protegido ou pertence ao Windows.";
                return error;
            }
            string expErr = ExportServiceBackup(serviceName, out backupPath);
            if (expErr != null)
            {
                error = expErr + " Serviço não removido.";
                return error;
            }
            if (!Ctx.IsWindows) { error = "Ação disponível apenas no Windows."; return error; }
            try
            {
                string args = "/c sc stop \"" + serviceName.Replace("\"", "") + "\" >nul 2>&1 & sc delete \"" + serviceName.Replace("\"", "") + "\"";
                ProcessStartInfo si = new ProcessStartInfo("cmd.exe", args);
                si.UseShellExecute = true;
                si.Verb = "runas";
                si.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(si))
                {
                    if (p != null)
                    {
                        p.WaitForExit(30000);
                        if (p.ExitCode != 0)
                        {
                            error = "O comando sc delete terminou com código " + p.ExitCode + ".";
                            return error;
                        }
                    }
                }
                return null;
            }
            catch (Win32Exception wex) { error = Maintenance.Explain(wex); return error; }
            catch (Exception ex) { error = ex.Message; return error; }
        }

        public static string ExportScheduledTaskXml(string taskPath, out string backupPath)
        {
            backupPath = "";
            if (!Ctx.IsWindows) return "Exportação de tarefa disponível apenas no Windows.";
            if (string.IsNullOrWhiteSpace(taskPath)) return "Caminho da tarefa inválido.";
            try
            {
                ProcessStartInfo si = new ProcessStartInfo("schtasks.exe", "/Query /TN \"" + taskPath.Replace("\"", "") + "\" /XML");
                si.UseShellExecute = false;
                si.RedirectStandardOutput = true;
                si.RedirectStandardError = true;
                si.CreateNoWindow = true;
                using (Process p = Process.Start(si))
                {
                    string xml = p.StandardOutput.ReadToEnd();
                    string err = p.StandardError.ReadToEnd();
                    p.WaitForExit(15000);
                    if (p.ExitCode != 0 || string.IsNullOrWhiteSpace(xml))
                        return "Falha ao exportar XML da tarefa: " + (string.IsNullOrWhiteSpace(err) ? "código " + p.ExitCode : err.Trim());
                    string dir = TasksBackupDir();
                    Directory.CreateDirectory(dir);
                    string safe = SafeFileName(taskPath.Replace('\\', '_'));
                    string file = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "_" + safe + ".xml");
                    File.WriteAllText(file, xml, new UTF8Encoding(true));
                    backupPath = file;
                    return null;
                }
            }
            catch (Exception ex) { return "Falha ao exportar tarefa agendada: " + ex.Message; }
        }

        public static string DeleteScheduledTaskWithBackup(string taskPath, out string backupPath, out string error)
        {
            backupPath = "";
            error = null;
            if (string.IsNullOrWhiteSpace(taskPath)) { error = "Tarefa inválida."; return error; }
            if (taskPath.Trim().StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase))
            {
                error = "Bloqueado: tarefas em \\Microsoft\\Windows\\ são protegidas.";
                return error;
            }
            string expErr = ExportScheduledTaskXml(taskPath, out backupPath);
            if (expErr != null)
            {
                error = expErr + " Tarefa não removida.";
                return error;
            }
            if (!Ctx.IsWindows) { error = "Ação disponível apenas no Windows."; return error; }
            try
            {
                ProcessStartInfo si = new ProcessStartInfo("schtasks.exe", "/Delete /TN \"" + taskPath.Replace("\"", "") + "\" /F");
                si.UseShellExecute = true;
                si.Verb = "runas";
                si.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(si))
                {
                    if (p != null)
                    {
                        p.WaitForExit(30000);
                        if (p.ExitCode != 0)
                        {
                            error = "schtasks /Delete terminou com código " + p.ExitCode + ".";
                            return error;
                        }
                    }
                }
                return null;
            }
            catch (Win32Exception wex) { error = Maintenance.Explain(wex); return error; }
            catch (Exception ex) { error = ex.Message; return error; }
        }

        public static string NormalizeFullKey(string fullRegPath)
        {
            if (string.IsNullOrWhiteSpace(fullRegPath)) return "";
            string p = fullRegPath.Trim().Replace('/', '\\').TrimEnd('\\');
            if (p.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase))
                p = @"HKEY_LOCAL_MACHINE\" + p.Substring(5);
            else if (p.Equals("HKLM", StringComparison.OrdinalIgnoreCase))
                p = "HKEY_LOCAL_MACHINE";
            else if (p.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase))
                p = @"HKEY_CURRENT_USER\" + p.Substring(5);
            else if (p.Equals("HKCU", StringComparison.OrdinalIgnoreCase))
                p = "HKEY_CURRENT_USER";
            else if (p.StartsWith(@"HKCR\", StringComparison.OrdinalIgnoreCase))
                p = @"HKEY_CLASSES_ROOT\" + p.Substring(5);
            else if (p.Equals("HKCR", StringComparison.OrdinalIgnoreCase))
                p = "HKEY_CLASSES_ROOT";
            return p;
        }

        public static bool IsProtectedRegistryKey(string fullRegPath)
        {
            string p = NormalizeFullKey(fullRegPath);
            if (p == "") return true;

            string[] exactBlocked = new string[]
            {
                "HKEY_LOCAL_MACHINE",
                "HKEY_CURRENT_USER",
                "HKEY_CLASSES_ROOT",
                "HKEY_USERS",
                "HKEY_CURRENT_CONFIG",
                @"HKEY_LOCAL_MACHINE\SOFTWARE",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Classes",
                @"HKEY_CURRENT_USER\SOFTWARE",
                @"HKEY_CURRENT_USER\SOFTWARE\Microsoft",
                @"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows",
                @"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion",
                @"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"HKEY_CURRENT_USER\SOFTWARE\WOW6432Node",
                @"HKEY_CURRENT_USER\SOFTWARE\WOW6432Node\Microsoft",
                @"HKEY_CURRENT_USER\SOFTWARE\WOW6432Node\Microsoft\Windows",
                @"HKEY_CURRENT_USER\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion",
                @"HKEY_CURRENT_USER\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                @"HKEY_CURRENT_USER\SOFTWARE\Policies",
                @"HKEY_CURRENT_USER\SOFTWARE\Classes"
            };
            for (int i = 0; i < exactBlocked.Length; i++)
                if (p.Equals(exactBlocked[i], StringComparison.OrdinalIgnoreCase)) return true;

            string[] prefixBlocked = new string[]
            {
                @"HKEY_LOCAL_MACHINE\SYSTEM",
                @"HKEY_LOCAL_MACHINE\SAM",
                @"HKEY_LOCAL_MACHINE\SECURITY",
                @"HKEY_LOCAL_MACHINE\HARDWARE",
                @"HKEY_LOCAL_MACHINE\BCD00000000"
            };
            for (int i = 0; i < prefixBlocked.Length; i++)
            {
                if (p.Equals(prefixBlocked[i], StringComparison.OrdinalIgnoreCase) ||
                    p.StartsWith(prefixBlocked[i] + "\\", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            // Chaves dentro de Uninstall precisam ter uma subchave específica do programa
            int idxUninst = p.IndexOf(@"\CurrentVersion\Uninstall", StringComparison.OrdinalIgnoreCase);
            if (idxUninst >= 0)
            {
                string after = p.Substring(idxUninst + @"\CurrentVersion\Uninstall".Length).Trim('\\');
                if (after == "") return true;
                return false;
            }

            // Para outras chaves, exigir profundidade mínima (pelo menos 3 segmentos além da hive)
            string[] segs = p.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (segs.Length < 4) return true;

            return false;
        }

        static string EscapeRegString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        static string BytesToHex(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            StringBuilder sb = new StringBuilder(bytes.Length * 3);
            for (int i = 0; i < bytes.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(bytes[i].ToString("x2"));
            }
            return sb.ToString();
        }

        public static string FormatRegValue(RegValSnapshot v)
        {
            if (v == null) return "";
            string lhs = string.IsNullOrEmpty(v.Name) ? "@" : "\"" + EscapeRegString(v.Name) + "\"";
            switch (v.Kind)
            {
                case RegistryValueKind.String:
                    return lhs + "=\"" + EscapeRegString(Convert.ToString(v.Value ?? "")) + "\"";
                case RegistryValueKind.DWord:
                    uint dw = 0;
                    if (v.Value != null) dw = unchecked((uint)Convert.ToInt32(v.Value));
                    return lhs + "=dword:" + dw.ToString("x8");
                case RegistryValueKind.QWord:
                    ulong qw = 0;
                    if (v.Value != null) qw = unchecked((ulong)Convert.ToInt64(v.Value));
                    return lhs + "=hex(b):" + BytesToHex(BitConverter.GetBytes(qw));
                case RegistryValueKind.ExpandString:
                    {
                        string s = Convert.ToString(v.Value ?? "") + "\0";
                        return lhs + "=hex(2):" + BytesToHex(Encoding.Unicode.GetBytes(s));
                    }
                case RegistryValueKind.MultiString:
                    {
                        string[] arr = v.Value as string[];
                        StringBuilder ms = new StringBuilder();
                        if (arr != null)
                        {
                            for (int i = 0; i < arr.Length; i++)
                            {
                                ms.Append(arr[i] ?? "");
                                ms.Append('\0');
                            }
                        }
                        ms.Append('\0');
                        return lhs + "=hex(7):" + BytesToHex(Encoding.Unicode.GetBytes(ms.ToString()));
                    }
                case RegistryValueKind.Binary:
                    return lhs + "=hex:" + BytesToHex(v.Value as byte[]);
                default:
                    return lhs + "=\"" + EscapeRegString(Convert.ToString(v.Value ?? "")) + "\"";
            }
        }

        public static string SerializeRegFile(IList<RegKeySnapshot> keys)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("Windows Registry Editor Version 5.00\r\n\r\n");
            if (keys == null) return sb.ToString();
            for (int i = 0; i < keys.Count; i++)
            {
                RegKeySnapshot k = keys[i];
                if (k == null || string.IsNullOrEmpty(k.FullPath)) continue;
                sb.Append('[').Append(NormalizeFullKey(k.FullPath)).Append("]\r\n");
                for (int j = 0; j < k.Values.Count; j++)
                {
                    string line = FormatRegValue(k.Values[j]);
                    if (line != "") sb.Append(line).Append("\r\n");
                }
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        static string SafeFileName(string label)
        {
            string s = string.IsNullOrWhiteSpace(label) ? "chave" : label.Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length && sb.Length < 48; i++)
            {
                char ch = s[i];
                if (Array.IndexOf(invalid, ch) >= 0 || ch == ' ') sb.Append('_');
                else sb.Append(ch);
            }
            string res = sb.ToString().Trim('_');
            return res == "" ? "chave" : res;
        }

        static void CollectSnapshot(RegistryKey key, string fullPath, List<RegKeySnapshot> list)
        {
            RegKeySnapshot snap = new RegKeySnapshot();
            snap.FullPath = fullPath;
            string[] valNames = key.GetValueNames();
            for (int i = 0; i < valNames.Length; i++)
            {
                string vn = valNames[i];
                try
                {
                    RegValSnapshot rv = new RegValSnapshot();
                    rv.Name = vn;
                    rv.Kind = key.GetValueKind(vn);
                    rv.Value = key.GetValue(vn, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    snap.Values.Add(rv);
                }
                catch { }
            }
            list.Add(snap);

            string[] subNames = key.GetSubKeyNames();
            for (int i = 0; i < subNames.Length; i++)
            {
                string sn = subNames[i];
                try
                {
                    using (RegistryKey sub = key.OpenSubKey(sn, false))
                    {
                        if (sub != null) CollectSnapshot(sub, fullPath + "\\" + sn, list);
                    }
                }
                catch { }
            }
        }

        public static string HiveName(RegistryHive hive)
        {
            if (hive == RegistryHive.CurrentUser) return "HKEY_CURRENT_USER";
            if (hive == RegistryHive.ClassesRoot) return "HKEY_CLASSES_ROOT";
            if (hive == RegistryHive.Users) return "HKEY_USERS";
            return "HKEY_LOCAL_MACHINE";
        }

        public static string BuildDisplayPath(RegistryHive hive, RegistryView view, string subKeyPath)
        {
            string s = (subKeyPath ?? "").Trim('\\');
            if (view == RegistryView.Registry32 &&
                hive == RegistryHive.LocalMachine &&
                s.StartsWith(@"Software\", StringComparison.OrdinalIgnoreCase) &&
                !s.StartsWith(@"Software\WOW6432Node\", StringComparison.OrdinalIgnoreCase))
            {
                return HiveName(hive) + @"\SOFTWARE\WOW6432Node\" + s.Substring(9);
            }
            return HiveName(hive) + (s == "" ? "" : "\\" + s);
        }

        public static string ExportKey(RegistryHive hive, RegistryView view, string subKeyPath, string label, out string backupFilePath)
        {
            backupFilePath = "";
            if (!Ctx.IsWindows) return "Exportação de registro disponível apenas no Windows.";
            try
            {
                string cleanSub = (subKeyPath ?? "").Trim('\\');
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(cleanSub, false))
                {
                    if (key == null) return "A chave do Registro não foi encontrada.";
                    List<RegKeySnapshot> list = new List<RegKeySnapshot>();
                    string fullDisplay = BuildDisplayPath(hive, view, cleanSub);
                    CollectSnapshot(key, fullDisplay, list);

                    string dir = BackupDir();
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "_" + SafeFileName(label) + ".reg");
                    string content = SerializeRegFile(list);
                    File.WriteAllText(file, content, new UnicodeEncoding(false, true));
                    backupFilePath = file;
                    return null;
                }
            }
            catch (Exception ex) { return "Falha ao criar backup .reg: " + ex.Message; }
        }

        public static string DeleteKeyWithBackup(RegistryHive hive, RegistryView view, string subKeyPath, string fullDisplayPath, string label, out string backupPath, out bool needsElevation)
        {
            backupPath = "";
            needsElevation = false;

            if (IsProtectedRegistryKey(fullDisplayPath))
                return "Bloqueado: esta chave do Registro é protegida e não pode ser removida.";

            string expErr = ExportKey(hive, view, subKeyPath, label, out backupPath);
            if (expErr != null)
                return expErr + "\nPor segurança, a chave NÃO foi removida sem backup.";

            string cleanSub = (subKeyPath ?? "").Trim('\\');
            int lastSlash = cleanSub.LastIndexOf('\\');
            if (lastSlash <= 0) return "Caminho de subchave inválido.";
            string parentPath = cleanSub.Substring(0, lastSlash);
            string leafName = cleanSub.Substring(lastSlash + 1);

            if (hive == RegistryHive.LocalMachine && !UninstallRunner.IsElevated())
            {
                needsElevation = true;
                return "Backup .reg salvo. Remover chave em HKLM exige permissão de administrador.";
            }

            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey parent = baseKey.OpenSubKey(parentPath, true))
                {
                    if (parent == null) return "Chave pai não encontrada no Registro.";
                    parent.DeleteSubKeyTree(leafName, false);
                }
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                needsElevation = true;
                return "Sem permissão para remover a chave. É necessário administrador.";
            }
            catch (System.Security.SecurityException)
            {
                needsElevation = true;
                return "Sem permissão para remover a chave. É necessário administrador.";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static string DeleteHklmKeyElevated(RegistryView view, string subKeyPath, string fullDisplayPath)
        {
            if (IsProtectedRegistryKey(fullDisplayPath))
                return "Bloqueado: esta chave do Registro é protegida e não pode ser removida.";
            if (!Ctx.IsWindows) return "Elevação disponível apenas no Windows.";

            string cleanSub = (subKeyPath ?? "").Trim('\\');
            int lastSlash = cleanSub.LastIndexOf('\\');
            if (lastSlash <= 0) return "Caminho de subchave inválido.";
            string parentPath = cleanSub.Substring(0, lastSlash);
            string leafName = cleanSub.Substring(lastSlash + 1);
            string viewName = view == RegistryView.Registry32 ? "Registry32" : "Registry64";

            string dir = Path.Combine(Path.GetTempPath(), "wfc-reg-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(dir);
                string ps1 = Path.Combine(dir, "delkey.ps1");
                string rep = Path.Combine(dir, "status.txt");
                string script =
                    "$ErrorActionPreference = 'Stop'\r\n" +
                    "try {\r\n" +
                    "  $base = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, [Microsoft.Win32.RegistryView]::" + viewName + ")\r\n" +
                    "  $parent = $base.OpenSubKey('" + parentPath.Replace("'", "''") + "', $true)\r\n" +
                    "  if ($parent -ne $null) { $parent.DeleteSubKeyTree('" + leafName.Replace("'", "''") + "', $false); $parent.Close() }\r\n" +
                    "  $base.Close()\r\n" +
                    "  Set-Content -LiteralPath '" + rep.Replace("'", "''") + "' -Value 'OK' -Encoding UTF8\r\n" +
                    "} catch {\r\n" +
                    "  Set-Content -LiteralPath '" + rep.Replace("'", "''") + "' -Value ('ERR|' + $_.Exception.Message) -Encoding UTF8\r\n" +
                    "}\r\n";
                File.WriteAllText(ps1, script, new UTF8Encoding(true));

                ProcessStartInfo si = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps1 + "\"");
                si.UseShellExecute = true;
                si.Verb = "runas";
                using (Process proc = Process.Start(si))
                {
                    if (proc != null) proc.WaitForExit(60000);
                }

                string status = File.Exists(rep) ? File.ReadAllText(rep).Trim() : "";
                if (status.StartsWith("OK", StringComparison.Ordinal)) return null;
                if (status.StartsWith("ERR|", StringComparison.Ordinal)) return status.Substring(4);
                return "Não foi possível confirmar a exclusão da chave no Registro.";
            }
            catch (Win32Exception wex) { return Maintenance.Explain(wex); }
            catch (Exception ex) { return ex.Message; }
            finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
        }
    }
}
