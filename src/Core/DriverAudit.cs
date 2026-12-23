using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;

namespace WinFolderCleanerApp
{
    public class DriverItem
    {
        public string Device = "", Class = "", Maker = "", Version = "", Problem = "";
        public string DeviceId = "", HardwareId = "", Hint = "", FixSteps = "";
        public DateTime Date = DateTime.MinValue;
        public bool Signed = true;
        public int ErrorCode;                 // CM_PROB_* do Gerenciador de Dispositivos (0 = sem erro)
        public string Status = "OK";          // OK, Antigo, Sem assinatura, Desativado, Desconectado, Com problema
        public int AgeDays { get { return Date == DateTime.MinValue ? -1 : (int)(DateTime.Now - Date).TotalDays; } }
    }

    // Auditoria de drivers só de leitura: dispositivos com erro, drivers sem assinatura e drivers de classes críticas muito antigos.
    // Não instala nem remove nada. A atualização é feita pelo Windows Update / site do fabricante.
    public static class DriverAudit
    {
        // classes em que a idade do driver realmente importa (vídeo, rede, áudio, Bluetooth).
        // Pontes PCI/chipset (SYSTEM), USB genérico e controladores padrão usam datas simbólicas (ex.: 1968-07-18 da Intel) e não precisam ser atualizados.
        static readonly HashSet<string> Critical = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DISPLAY", "NET", "MEDIA", "BLUETOOTH" };

        // regra pura (testável)
        public static string Classify(int errorCode, bool signed, string cls, DateTime date, DateTime now, string maker)
        {
            if (errorCode == 22) return "Desativado";
            if (errorCode == 24 || errorCode == 45) return "Desconectado";
            if (errorCode == 28) return "Sem driver";
            if (errorCode != 0) return "Com problema";
            if (!signed) return "Sem assinatura";
            string mk = maker ?? "";
            if (mk.IndexOf("microsoft", StringComparison.OrdinalIgnoreCase) >= 0 ||
                mk.IndexOf("standard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                mk.IndexOf("genérico", StringComparison.OrdinalIgnoreCase) >= 0 ||
                mk.IndexOf("generic", StringComparison.OrdinalIgnoreCase) >= 0) return "OK";
            // datas simbólicas antigas (1968 Intel INF, 2006 Microsoft base) não indicam driver desatualizado
            if (date == DateTime.MinValue || date.Year <= 2008) return "OK";
            if (Critical.Contains(cls ?? ""))
            {
                double maxDays = string.Equals(cls, "DISPLAY", StringComparison.OrdinalIgnoreCase) ? 2.5 * 365 : 4.0 * 365;
                if ((now - date).TotalDays > maxDays) return "Antigo";
            }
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
                case 24: return "Dispositivo não está presente ou ainda está inicializando (código 24).";
                case 28: return "Os drivers deste dispositivo não estão instalados (código 28).";
                case 31: return "O Windows não conseguiu carregar o driver (código 31).";
                case 43: return "O Windows parou o dispositivo porque ele relatou problemas (código 43): comum em GPU/USB com driver ou energia instável.";
                case 45: return "Dispositivo desconectado no momento (código 45).";
                case 52: return "O Windows não consegue verificar a assinatura digital do driver (código 52).";
                default: return "O Gerenciador de Dispositivos reporta o erro " + code + ".";
            }
        }

        public static void DiagnoseDevice(DriverItem d)
        {
            if (d == null) return;
            string name = (d.Device ?? "").ToLowerInvariant();
            string hw = (d.HardwareId ?? "").ToUpperInvariant();
            bool isIntel = hw.Contains("VEN_8086");
            bool isAmd = hw.Contains("VEN_1022") || hw.Contains("VEN_1002");
            bool isNv = hw.Contains("VEN_10DE");
            string vendor = isIntel ? "Intel" : (isAmd ? "AMD" : (isNv ? "NVIDIA" : ""));

            if (name.Contains("barramento sm") || name.Contains("sm bus") || name.Contains("dispositivo pci") || name.Contains("pci device") ||
                name.Contains("pci simple") || name.Contains("data acquisition") || name.Contains("serial io") || name.Contains("management engine"))
            {
                d.Hint = (vendor != "" ? "Controlador de chipset " + vendor : "Controlador da placa-mãe/chipset") +
                    ". Não indica defeito físico nem prejudica o Windows: após formatar, esses dispositivos do chipset só exibem nome genérico (código 28) até instalar o pacote INF da placa-mãe.";
                d.FixSteps = isIntel
                    ? "1. Clique em 'Tentar buscar via Windows PnP' ou 'Windows Update (drivers)' e instale tudo em Atualizações Opcionais > Atualizações de driver.\n2. Se continuar pendente, baixe e instale o 'Intel Chipset Device Software' (+ 'Intel Serial IO' / 'Management Engine') no site da placa-mãe ou Intel.\n3. Você também pode pesquisar o Hardware ID oficial no Microsoft Catalog."
                    : (isAmd
                        ? "1. Clique em 'Tentar buscar via Windows PnP' ou 'Windows Update (drivers)' e verifique Atualizações Opcionais.\n2. Instale o pacote oficial 'AMD Chipset Drivers' no site da AMD ou da fabricante da placa-mãe."
                        : "1. Confira as Atualizações Opcionais do Windows Update.\n2. Baixe o pacote de Chipset no site oficial da fabricante da placa-mãe.");
                return;
            }
            if (name.Contains("kernel debug"))
            {
                d.Hint = "Adaptador virtual nativo do Windows usado para depuração de kernel pela rede.";
                d.FixSteps = d.ErrorCode == 22
                    ? "Está apenas desativado (comum e inofensivo). Não afeta jogos nem internet; não precisa mexer."
                    : "Adaptador de depuração interno do Windows. Se não usa depuração de kernel, pode ignorar ou desabilitar no Gerenciador de Dispositivos.";
                return;
            }
            if (name.Contains("generic pnp monitor") || string.Equals(d.Class, "MONITOR", StringComparison.OrdinalIgnoreCase))
            {
                d.Hint = "Registro de monitor Plug & Play ou saída de vídeo desconectada/virtual.";
                d.FixSteps = d.ErrorCode == 22
                    ? "Monitor marcado como desativado (código 22). Se sua tela está funcionando normal, é uma saída/monitor secundário antigo; se quiser reativar, use o Gerenciador de Dispositivos > Monitores > Habilitar."
                    : "Confira cabos de vídeo e atualize o driver da placa de vídeo (NVIDIA/AMD/Intel) ou clique com o botão direito no Gerenciador de Dispositivos > Atualizar driver.";
                return;
            }
            if (d.ErrorCode == 22)
            {
                d.Hint = "Este dispositivo está desativado manualmente ou pelo próprio sistema (código 22).";
                d.FixSteps = "Não é uma falha crítica. Se você usa este recurso, abra o Gerenciador de Dispositivos, clique com o botão direito nele e escolha 'Habilitar dispositivo'.";
            }
            else if (d.ErrorCode == 24 || d.ErrorCode == 45)
            {
                d.Hint = "O dispositivo não está conectado agora (dispositivo fantasma/desconectado).";
                d.FixSteps = "Se não está conectado no momento, é normal. Reconecte o hardware se precisar ou ignore.";
            }
            else if (d.ErrorCode == 28)
            {
                d.Hint = "O Windows detectou o hardware, mas ainda não há driver instalado para ele.";
                d.FixSteps = "1. Abra 'Windows Update (drivers)' > Atualizações Opcionais.\n2. Use 'Pesquisar driver (Catalog)' abaixo para buscar pelo Hardware ID oficial.\n3. Ou baixe o driver no site da fabricante da placa-mãe/notebook.";
            }
            else if (d.ErrorCode != 0)
            {
                d.Hint = "O Windows reportou erro ao iniciar ou operar este dispositivo.";
                d.FixSteps = "Abra o Gerenciador de Dispositivos, tente 'Atualizar driver' (ou Desinstalar dispositivo e reiniciar o PC) e verifique cabos/energia.";
            }
        }

        class ErrEntity { public int Code; public string Name = "", Class = "", Maker = "", HwId = ""; }

        public static List<DriverItem> Scan(out string note)
        {
            note = "";
            List<DriverItem> list = new List<DriverItem>();
            if (!Ctx.IsWindows) { note = "Disponível somente no Windows."; return list; }
            Dictionary<string, ErrEntity> errs = new Dictionary<string, ErrEntity>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceID, Name, PNPClass, Manufacturer, HardwareID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                    foreach (ManagementObject o in s.Get())
                    {
                        try
                        {
                            string id = Convert.ToString(o["DeviceID"]) ?? "";
                            if (id == "") continue;
                            string[] hws = o["HardwareID"] as string[];
                            errs[id] = new ErrEntity
                            {
                                Code = Convert.ToInt32(o["ConfigManagerErrorCode"]),
                                Name = Convert.ToString(o["Name"] ?? ""),
                                Class = Convert.ToString(o["PNPClass"] ?? ""),
                                Maker = Convert.ToString(o["Manufacturer"] ?? ""),
                                HwId = (hws != null && hws.Length > 0) ? (hws[0] ?? "") : ""
                            };
                        }
                        catch { }
                    }
            }
            catch (Exception ex) { note = "Não consegui ler o estado dos dispositivos: " + ex.Message; }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceID, DeviceName, DeviceClass, Manufacturer, DriverVersion, DriverDate, IsSigned FROM Win32_PnPSignedDriver WHERE DeviceName IS NOT NULL"))
                    foreach (ManagementObject o in s.Get())
                    {
                        DriverItem d = new DriverItem();
                        string id = Convert.ToString(o["DeviceID"]) ?? "";
                        d.DeviceId = id;
                        d.Device = Convert.ToString(o["DeviceName"]); d.Class = Convert.ToString(o["DeviceClass"] ?? ""); d.Maker = Convert.ToString(o["Manufacturer"] ?? ""); d.Version = Convert.ToString(o["DriverVersion"] ?? "");
                        try { d.Date = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["DriverDate"])); } catch { }
                        try { object sg = o["IsSigned"]; d.Signed = sg == null || Convert.ToBoolean(sg); } catch { }
                        ErrEntity ee;
                        if (id != "" && errs.TryGetValue(id, out ee))
                        {
                            d.ErrorCode = ee.Code;
                            if (d.HardwareId == "") d.HardwareId = ee.HwId;
                            seenIds.Add(id);
                        }
                        d.Problem = ProblemText(d.ErrorCode);
                        d.Status = Classify(d.ErrorCode, d.Signed, d.Class, d.Date, DateTime.Now, d.Maker);
                        DiagnoseDevice(d);
                        if (!seen.Add(d.Device + "|" + d.Version + "|" + id)) continue;
                        list.Add(d);
                    }
            }
            catch (Exception ex) { note = "Não consegui listar os drivers: " + ex.Message; }

            // dispositivos com erro que ainda não apareceram em Win32_PnPSignedDriver (ex.: código 28 sem driver nenhum)
            foreach (var kv in errs)
            {
                if (seenIds.Contains(kv.Key)) continue;
                ErrEntity ee = kv.Value;
                if (string.IsNullOrEmpty(ee.Name)) continue;
                DriverItem d = new DriverItem
                {
                    DeviceId = kv.Key,
                    Device = ee.Name,
                    Class = ee.Class,
                    Maker = ee.Maker,
                    HardwareId = ee.HwId,
                    ErrorCode = ee.Code,
                    Problem = ProblemText(ee.Code)
                };
                d.Status = Classify(d.ErrorCode, true, d.Class, DateTime.MinValue, DateTime.Now, d.Maker);
                DiagnoseDevice(d);
                list.Add(d);
            }

            return list.OrderBy(x =>
                x.Status == "Com problema" ? 0 :
                x.Status == "Sem assinatura" ? 1 :
                x.Status == "Sem driver" ? 2 :
                x.Status == "Antigo" ? 3 :
                (x.Status == "Desativado" || x.Status == "Desconectado") ? 4 : 5)
                .ThenBy(x => x.Class).ThenBy(x => x.Device).ToList();
        }
    }
}
