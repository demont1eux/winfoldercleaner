using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;

namespace WinFolderCleanerApp
{
    public class DriverItem
    {
        public string Device = "", Class = "", Maker = "", Version = "", Problem = "";
        public DateTime Date = DateTime.MinValue;
        public bool Signed = true;
        public int ErrorCode;                 // CM_PROB_* do Gerenciador de Dispositivos (0 = sem erro)
        public string Status = "OK";          // OK, Antigo, Sem assinatura, Com problema
        public int AgeDays { get { return Date == DateTime.MinValue ? -1 : (int)(DateTime.Now - Date).TotalDays; } }
    }

    // Auditoria de drivers só de leitura: dispositivos com erro, drivers sem assinatura e drivers de classes críticas muito antigos.
    // Não instala nem remove nada. A atualização é feita pelo Windows Update / site do fabricante.
    public static class DriverAudit
    {
        // classes em que um driver antigo costuma pesar (vídeo, rede, áudio, armazenamento, chipset/sistema, Bluetooth, USB)
        static readonly HashSet<string> Critical = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DISPLAY", "NET", "MEDIA", "HDC", "SCSIADAPTER", "SYSTEM", "BLUETOOTH", "USB", "AUDIOENDPOINT" };

        // regra pura (testável)
        public static string Classify(int errorCode, bool signed, string cls, DateTime date, DateTime now, string maker)
        {
            if (errorCode != 0) return "Com problema";
            if (!signed) return "Sem assinatura";
            bool ms = (maker ?? "").IndexOf("microsoft", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!ms && date != DateTime.MinValue && Critical.Contains(cls ?? "") && (now - date).TotalDays > 3 * 365) return "Antigo";
            return "OK";
        }

        // texto em português para os códigos mais comuns do Gerenciador de Dispositivos
        public static string ProblemText(int code)
        {
            switch (code)
            {
                case 0: return "";
                case 1: return "Dispositivo não configurado corretamente (código 1).";
                case 10: return "O dispositivo não consegue iniciar (código 10): driver incompatível ou dispositivo com defeito.";
                case 22: return "Dispositivo desativado no Gerenciador de Dispositivos (código 22).";
                case 28: return "Os drivers deste dispositivo não estão instalados (código 28).";
                case 31: return "O Windows não conseguiu carregar o driver (código 31).";
                case 43: return "O Windows parou o dispositivo porque ele relatou problemas (código 43): comum em GPU/USB com driver ou energia instável.";
                case 52: return "O Windows não consegue verificar a assinatura digital do driver (código 52).";
                default: return "O Gerenciador de Dispositivos reporta o erro " + code + ".";
            }
        }

        public static List<DriverItem> Scan(out string note)
        {
            note = "";
            List<DriverItem> list = new List<DriverItem>();
            if (!Ctx.IsWindows) { note = "Disponível somente no Windows."; return list; }
            Dictionary<string, int> errs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                    foreach (ManagementObject o in s.Get()) { try { errs[Convert.ToString(o["DeviceID"])] = Convert.ToInt32(o["ConfigManagerErrorCode"]); } catch { } }
            }
            catch (Exception ex) { note = "Não consegui ler o estado dos dispositivos: " + ex.Message; }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceID, DeviceName, DeviceClass, Manufacturer, DriverVersion, DriverDate, IsSigned FROM Win32_PnPSignedDriver WHERE DeviceName IS NOT NULL"))
                    foreach (ManagementObject o in s.Get())
                    {
                        DriverItem d = new DriverItem();
                        string id = Convert.ToString(o["DeviceID"]);
                        d.Device = Convert.ToString(o["DeviceName"]); d.Class = Convert.ToString(o["DeviceClass"] ?? ""); d.Maker = Convert.ToString(o["Manufacturer"] ?? ""); d.Version = Convert.ToString(o["DriverVersion"] ?? "");
                        try { d.Date = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["DriverDate"])); } catch { }
                        try { object sg = o["IsSigned"]; d.Signed = sg == null || Convert.ToBoolean(sg); } catch { }
                        int code; if (id != null && errs.TryGetValue(id, out code)) d.ErrorCode = code;
                        d.Problem = ProblemText(d.ErrorCode);
                        d.Status = Classify(d.ErrorCode, d.Signed, d.Class, d.Date, DateTime.Now, d.Maker);
                        if (!seen.Add(d.Device + "|" + d.Version + "|" + id)) continue;
                        list.Add(d);
                    }
            }
            catch (Exception ex) { note = "Não consegui listar os drivers: " + ex.Message; }
            // problemas primeiro, depois antigos, depois o resto
            return list.OrderBy(x => x.Status == "Com problema" ? 0 : (x.Status == "Sem assinatura" ? 1 : (x.Status == "Antigo" ? 2 : 3))).ThenBy(x => x.Class).ThenBy(x => x.Device).ToList();
        }
    }
}
