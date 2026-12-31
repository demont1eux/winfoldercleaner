using System;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public enum ProgramOrigin
    {
        Hklm64,
        Hklm32,
        Hkcu64,
        Hkcu32
    }

    public class InstalledProgram
    {
        public string Id = "";
        public string Name = "";
        public string Publisher = "";
        public string Version = "";
        public string InstallDateRaw = "";
        public string InstallLocation = "";
        public string InferredLocation = "";
        public string UninstallString = "";
        public string QuietUninstallString = "";
        public string DisplayIcon = "";
        public string RegistrySubKey = "";
        public string RegistryKeyName = "";
        public string FullRegistryPath = "";
        public string ParentKeyName = "";
        public string ReleaseType = "";
        public string BrokenReason = "";

        public DateTime? InstallDate;
        public long EstimatedSizeBytes;
        public ProgramOrigin Origin;
        public RegistryHive Hive = RegistryHive.LocalMachine;
        public RegistryView View = RegistryView.Registry64;

        public bool Is64Bit;
        public bool IsUserScope;
        public bool IsSystemComponent;
        public bool IsUpdate;
        public bool WindowsInstaller;
        public bool NoRemove;
        public bool IsBroken;

        public string EffectiveFolder
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(InstallLocation)) return InstallLocation;
                return InferredLocation ?? "";
            }
        }

        public string OriginLabel
        {
            get
            {
                switch (Origin)
                {
                    case ProgramOrigin.Hklm64: return "HKLM · 64 bits";
                    case ProgramOrigin.Hklm32: return "HKLM · 32 bits";
                    case ProgramOrigin.Hkcu64: return "HKCU · 64 bits";
                    case ProgramOrigin.Hkcu32: return "HKCU · 32 bits";
                    default: return "Desconhecido";
                }
            }
        }

        public string ScopeLabel
        {
            get { return IsUserScope ? "Só você (HKCU)" : "Todos os usuários (HKLM)"; }
        }
    }

    public class UninstallCommand
    {
        public string Exe = "";
        public string Args = "";
        public string Raw = "";
        public bool IsMsi;
        public string MsiProductCode = "";
        public bool ExeExists;
    }

    public class GuardCheck
    {
        public bool Allowed;
        public string Reason = "";

        public static GuardCheck Allow()
        {
            GuardCheck c = new GuardCheck();
            c.Allowed = true;
            c.Reason = "";
            return c;
        }

        public static GuardCheck Deny(string reason)
        {
            GuardCheck c = new GuardCheck();
            c.Allowed = false;
            c.Reason = reason ?? "Bloqueado por segurança.";
            return c;
        }
    }
}
