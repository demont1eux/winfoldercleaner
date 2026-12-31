using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace WinFolderCleanerApp
{
    // Política de execução e elevação por ação do Desinstalador:
    // - O programa roda sem administrador por padrão.
    // - Um UninstallString vindo de HKCU NUNCA é executado como administrador sem aviso explícito
    //   e exibição do comando exato para o usuário conferir antes.
    // - Comandos de HKLM também rodam sem elevação primeiro e só pedem UAC se o Windows retornar
    //   ERROR_ELEVATION_REQUIRED (740) ou se o usuário confirmar a elevação para aquela ação.
    public static class UninstallRunner
    {
        public static bool IsElevated()
        {
            if (!Ctx.IsWindows) return false;
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static bool RequiresExplicitElevationWarning(InstalledProgram app)
        {
            return app != null && app.IsUserScope;
        }

        public static bool CanRunElevatedSilently(InstalledProgram app)
        {
            if (app == null || app.IsUserScope) return false;
            return IsElevated();
        }

        public static string RunOfficialUninstaller(InstalledProgram app, bool forceElevate, out int exitCode, out bool needsElevation, out bool userCancelledUac)
        {
            exitCode = -1;
            needsElevation = false;
            userCancelledUac = false;

            if (app == null) return "Programa inválido.";
            string raw = !string.IsNullOrWhiteSpace(app.UninstallString) ? app.UninstallString : app.QuietUninstallString;
            if (string.IsNullOrWhiteSpace(raw)) return "Este programa não possui comando de desinstalação oficial registrado.";

            UninstallCommand cmd = UninstallRegistry.SplitCommand(raw, app.WindowsInstaller);
            if (!cmd.IsMsi && !cmd.ExeExists && (cmd.Exe.IndexOf('\\') >= 0 || cmd.Exe.IndexOf('/') >= 0))
                return "O executável do desinstalador não foi encontrado:\n" + cmd.Exe;

            if (!Ctx.IsWindows) return "Execução de desinstalador disponível apenas no Windows.";

            try
            {
                ProcessStartInfo si = new ProcessStartInfo();
                si.FileName = cmd.Exe;
                si.Arguments = cmd.Args ?? "";
                si.UseShellExecute = true;
                if (forceElevate) si.Verb = "runas";

                using (Process p = Process.Start(si))
                {
                    if (p == null) return "O Windows não conseguiu iniciar o desinstalador.";
                    p.WaitForExit();
                    exitCode = p.ExitCode;
                }
                return null;
            }
            catch (Win32Exception wex)
            {
                if (wex.NativeErrorCode == 740) // ERROR_ELEVATION_REQUIRED
                {
                    needsElevation = true;
                    return "Este desinstalador pediu permissão de administrador para continuar.";
                }
                if (wex.NativeErrorCode == 1223) // ERROR_CANCELLED
                {
                    userCancelledUac = true;
                    return "Você cancelou o aviso de administrador do Windows. Nada foi executado.";
                }
                return wex.Message;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }
}
