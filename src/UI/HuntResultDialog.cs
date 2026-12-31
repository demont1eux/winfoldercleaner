using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public enum HuntAction
    {
        None,
        UninstallProgram,
        OpenProcesses,
        OpenStartup
    }

    // Exibe o que o Modo Caça identificou antes de executar qualquer ação.
    public class HuntResultDialog : Form
    {
        readonly HuntTarget target;
        public HuntAction ChosenAction = HuntAction.None;

        public HuntResultDialog(HuntTarget t)
        {
            target = t;
            Text = "Alvo identificado — Modo Caça";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.F(9.4f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(540), Theme.Px(390));
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };

            DetailView dv = new DetailView();
            Bitmap appIcon = !string.IsNullOrEmpty(t.ExePath) ? IconCache.Get(t.ExePath, false) : null;
            if (appIcon != null)
            {
                PictureBox pic = new PictureBox { Image = appIcon, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Panel };
                pic.SetBounds(Theme.Px(18), Theme.Px(14), Theme.Px(32), Theme.Px(32));
                Controls.Add(pic);
                Label lHead = new Label();
                lHead.Text = t.MatchedProgram != null ? t.MatchedProgram.Name : (t.ProcessName != "" ? t.ProcessName : "Janela identificada");
                lHead.Font = Theme.FSU(10.8f);
                lHead.ForeColor = Theme.Text;
                lHead.BackColor = Theme.Panel;
                lHead.TextAlign = ContentAlignment.MiddleLeft;
                lHead.AutoEllipsis = true;
                lHead.SetBounds(Theme.Px(58), Theme.Px(14), Theme.Px(464), Theme.Px(32));
                Controls.Add(lHead);
            }

            Detail d = new Detail();
            d.Title = t.MatchedProgram != null ? t.MatchedProgram.Name : (t.ProcessName != "" ? t.ProcessName : "Janela identificada");
            d.Pill = t.IsBlocked ? "Protegido / bloqueado" : (t.MatchedProgram != null ? "Programa instalado" : "Processo identificado");
            d.PillColor = t.IsBlocked ? Theme.Amber : Theme.Green;
            d.AdviceHead = t.IsBlocked ? "AVISO DE SEGURANÇA" : "REVISE ANTES DE AGIR";
            d.Advice = t.IsBlocked
                ? t.BlockedReason
                : "Escolha abaixo o que deseja fazer com este aplicativo. Nenhuma ação é executada sem sua confirmação.";
            if (t.WindowTitle != "") d.Add("JANELA", t.WindowTitle);
            if (t.Pid > 0) d.Add("PROCESSO", t.ProcessName + " (PID " + t.Pid + ")");
            if (t.ExePath != "") d.Add("EXECUTÁVEL", t.ExePath);
            if (t.ShortcutPath != "") d.Add("ATALHO", t.ShortcutPath);
            if (t.MatchedProgram != null)
            {
                d.Add("PROGRAMA ASSOCIADO", t.MatchedProgram.Name + (t.MatchedProgram.Publisher != "" ? " (" + t.MatchedProgram.Publisher + ")" : ""));
                d.Add("ORIGEM", t.MatchedProgram.OriginLabel);
            }
            if (t.MatchedStartup != null)
                d.Add("INICIALIZAÇÃO", t.MatchedStartup.Name + " (" + (t.MatchedStartup.Enabled ? "Ativado" : "Desativado") + ")");

            dv.SetBounds(Theme.Px(18), appIcon != null ? Theme.Px(54) : Theme.Px(16), Theme.Px(504), appIcon != null ? Theme.Px(222) : Theme.Px(260));
            Controls.Add(dv);
            dv.Show(d);

            int by1 = Theme.Px(290), by2 = Theme.Px(334), bw = Theme.Px(246), bh = Theme.Px(36);

            if (t.IsTrayOrTaskbar)
            {
                FlatBtn bProc = new FlatBtn("Abrir Processos", 1, Ico.Activity);
                bProc.SetBounds(Theme.Px(18), by1, bw, bh);
                bProc.Click += delegate { ChosenAction = HuntAction.OpenProcesses; DialogResult = DialogResult.OK; Close(); };
                Controls.Add(bProc);

                FlatBtn bStart = new FlatBtn("Abrir Inicialização", 0, Ico.Power);
                bStart.SetBounds(Theme.Px(276), by1, bw, bh);
                bStart.Click += delegate { ChosenAction = HuntAction.OpenStartup; DialogResult = DialogResult.OK; Close(); };
                Controls.Add(bStart);
            }
            else
            {
                FlatBtn bUninst = new FlatBtn("Desinstalar programa", 2, Ico.Trash);
                bUninst.SetBounds(Theme.Px(18), by1, bw, bh);
                bUninst.Enabled = !t.IsBlocked && t.MatchedProgram != null;
                bUninst.Click += delegate { ChosenAction = HuntAction.UninstallProgram; DialogResult = DialogResult.OK; Close(); };
                Controls.Add(bUninst);

                FlatBtn bKill = new FlatBtn("Encerrar processo", 0, Ico.Close);
                bKill.SetBounds(Theme.Px(276), by1, bw, bh);
                bKill.Enabled = !t.IsBlocked && t.Pid > 0;
                bKill.Click += delegate { KillProcess(); };
                Controls.Add(bKill);

                FlatBtn bOpen = new FlatBtn("Abrir pasta", 0, Ico.External);
                bOpen.SetBounds(Theme.Px(18), by2, bw, bh);
                bOpen.Enabled = !string.IsNullOrEmpty(t.FolderPath) && Directory.Exists(t.FolderPath);
                bOpen.Click += delegate { ListPage.OpenInExplorer(t.ExePath != "" && File.Exists(t.ExePath) ? t.ExePath : t.FolderPath); };
                Controls.Add(bOpen);

                FlatBtn bStart = new FlatBtn("Desativar inicialização", 0, Ico.Power);
                bStart.SetBounds(Theme.Px(276), by2, bw, bh);
                bStart.Enabled = !t.IsBlocked && t.MatchedStartup != null && t.MatchedStartup.Enabled;
                bStart.Click += delegate { DisableStartup(); };
                Controls.Add(bStart);
            }

            HandleCreated += delegate { Theme.DarkTitle(this); };
        }

        void KillProcess()
        {
            if (target.IsBlocked || target.Pid <= 0) return;
            if (!AppDialog.Ask(this, "Encerrar \"" + target.ProcessName + "\" (PID " + target.Pid + ")?\n\nQualquer trabalho não salvo será perdido.", "Encerrar processo", "Encerrar", "Cancelar", true))
                return;
            try
            {
                using (Process p = Process.GetProcessById(target.Pid)) p.Kill();
                HistoryLog.Add("Desinstalador", "Modo Caça: encerrar processo", target.ProcessName, "Sucesso", "PID " + target.Pid, "Encerrado", false, "");
                AppDialog.Info(this, "Processo encerrado.", "Modo Caça", Ico.Check, Theme.Green);
            }
            catch (Exception ex) { AppDialog.Info(this, "Não foi possível encerrar: " + ex.Message, "Modo Caça", Ico.Close, Theme.Red); }
        }

        void DisableStartup()
        {
            if (target.MatchedStartup == null || target.IsBlocked) return;
            string err = SysInfo.SetStartup(target.MatchedStartup, false);
            if (err != null) { AppDialog.Info(this, err, "Modo Caça", Ico.Close, Theme.Amber); return; }
            HistoryLog.Add("Desinstalador", "Modo Caça: desativar inicialização", target.MatchedStartup.Name, "Sucesso", "Ativado", "Desativado", false, "");
            AppDialog.Info(this, "\"" + target.MatchedStartup.Name + "\" desativado na inicialização.", "Modo Caça", Ico.Check, Theme.Green);
        }
    }
}
