using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Janela de configuração da Sobreposição HUD (estilo MSI Afterburner) e Limitador de FPS.
    public class OverlayDialog : Form
    {
        readonly OverlayConfig cfg;
        readonly ComboBox cbPreset, cbCorner, cbAccent, cbFps;
        readonly TrackBar tbOpacity, tbFont;
        readonly CheckBox ckCpu, ckCpuTemp, ckCpuClock, ckGpu, ckGpuTemp, ckVram, ckRam, ckDisk, ckFps, ckClock, ckHoriz;
        readonly Label lblRtss;
        readonly FlatBtn btnToggle, btnApplyFps, btnSave;

        public OverlayDialog()
        {
            cfg = OverlayConfig.Load();
            Text = "HUD Sobreposição & Limitador de FPS";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ClientSize = new Size(Theme.Px(540), Theme.Px(540));
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            HandleCreated += delegate { Theme.DarkTitle(this); };

            int pad = Theme.Px(18), y = Theme.Px(16);

            Label h1 = new Label { Text = "Sobreposição HUD (estilo MSI Afterburner)", Font = Theme.F(12f, FontStyle.Bold), ForeColor = Theme.Text, AutoSize = false };
            h1.SetBounds(pad, y, Theme.Px(500), Theme.Px(26)); Controls.Add(h1); y += Theme.Px(28);

            Label sub = new Label { Text = "Flutua sobre jogos em modo janela/sem bordas sem injetar DLLs (seguro contra anti-cheats).", Font = Theme.F(8.6f, FontStyle.Regular), ForeColor = Theme.Muted, AutoSize = false };
            sub.SetBounds(pad, y, Theme.Px(500), Theme.Px(20)); Controls.Add(sub); y += Theme.Px(28);

            cbPreset = AddCombo(pad, y, "Predefinição:", new[] { "Minimalista", "Gamer Completo", "Barra Compacta (Horizontal)", "Diagnóstico Térmico", "Personalizado" }, cfg.Preset);
            cbCorner = AddCombo(pad + Theme.Px(256), y, "Posição:", new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight" }, cfg.Corner);
            y += Theme.Px(52);

            cbAccent = AddCombo(pad, y, "Cor destaque:", new[] { "Ciano", "Verde", "Ambar", "Coral", "Branco" }, cfg.AccentName);
            Label lOp = new Label { Text = "Opacidade (" + cfg.OpacityPct + "%):", ForeColor = Theme.Muted, AutoSize = false };
            lOp.SetBounds(pad + Theme.Px(256), y, Theme.Px(240), Theme.Px(18)); Controls.Add(lOp);
            tbOpacity = new TrackBar { Minimum = 50, Maximum = 95, Value = Math.Max(50, Math.Min(95, cfg.OpacityPct)), TickStyle = TickStyle.None, BackColor = Theme.Bg };
            tbOpacity.SetBounds(pad + Theme.Px(256), y + Theme.Px(20), Theme.Px(120), Theme.Px(26)); Controls.Add(tbOpacity);
            tbOpacity.ValueChanged += delegate { lOp.Text = "Opacidade (" + tbOpacity.Value + "%):"; };

            Label lFn = new Label { Text = "Fonte:", ForeColor = Theme.Muted, AutoSize = false };
            lFn.SetBounds(pad + Theme.Px(386), y, Theme.Px(110), Theme.Px(18)); Controls.Add(lFn);
            tbFont = new TrackBar { Minimum = 9, Maximum = 14, Value = Math.Max(9, Math.Min(14, (int)cfg.FontSize)), TickStyle = TickStyle.None, BackColor = Theme.Bg };
            tbFont.SetBounds(pad + Theme.Px(386), y + Theme.Px(20), Theme.Px(110), Theme.Px(26)); Controls.Add(tbFont);
            y += Theme.Px(56);

            Label lMet = new Label { Text = "Métricas exibidas na tela:", Font = Theme.F(9.2f, FontStyle.Bold), ForeColor = Theme.Text, AutoSize = false };
            lMet.SetBounds(pad, y, Theme.Px(500), Theme.Px(20)); Controls.Add(lMet); y += Theme.Px(24);

            ckCpu = AddCk(pad, y, "Uso da CPU (%)", cfg.ShowCpu);
            ckCpuTemp = AddCk(pad + Theme.Px(170), y, "Temp CPU (°C)", cfg.ShowCpuTemp);
            ckCpuClock = AddCk(pad + Theme.Px(340), y, "Clock CPU (MHz)", cfg.ShowCpuClock); y += Theme.Px(26);

            ckGpu = AddCk(pad, y, "Uso da GPU (%)", cfg.ShowGpu);
            ckGpuTemp = AddCk(pad + Theme.Px(170), y, "Temp GPU (°C)", cfg.ShowGpuTemp);
            ckVram = AddCk(pad + Theme.Px(340), y, "Uso de VRAM", cfg.ShowVram); y += Theme.Px(26);

            ckRam = AddCk(pad, y, "Memória RAM", cfg.ShowRam);
            ckDisk = AddCk(pad + Theme.Px(170), y, "Temp SSD/Disco", cfg.ShowDiskTemp);
            ckFps = AddCk(pad + Theme.Px(340), y, "Taxa Tela / RTSS", cfg.ShowRefreshFps); y += Theme.Px(26);

            ckClock = AddCk(pad, y, "Relógio", cfg.ShowClock);
            ckHoriz = AddCk(pad + Theme.Px(170), y, "Barra Horizontal", cfg.Horizontal); y += Theme.Px(36);

            cbPreset.SelectedIndexChanged += delegate
            {
                string sel = cbPreset.SelectedItem as string;
                if (sel != null && sel != "Personalizado")
                {
                    cfg.ApplyPreset(sel);
                    SyncCheckboxes();
                }
            };

            // Limitador de FPS
            Panel fpsBox = new Panel { BackColor = Theme.Panel };
            fpsBox.SetBounds(pad, y, Theme.Px(504), Theme.Px(106));
            fpsBox.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(Theme.Border)) pe.Graphics.DrawRectangle(p, 0, 0, fpsBox.Width - 1, fpsBox.Height - 1);
            };
            Controls.Add(fpsBox);

            FpsLimiterStatus st = FpsLimiter.GetStatus();
            Label h2 = new Label { Text = "Limitador de FPS (Predefinições & Personalizado)", Font = Theme.F(9.5f, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = false };
            h2.SetBounds(Theme.Px(12), Theme.Px(10), Theme.Px(480), Theme.Px(20)); fpsBox.Controls.Add(h2);

            lblRtss = new Label
            {
                Text = st.RtssInstalled
                    ? "RTSS detectado! Limite atual: " + (st.CurrentRtssLimit == 0 ? "Ilimitado" : st.CurrentRtssLimit + " FPS") + " (Monitor: " + st.MonitorHz + " Hz)"
                    : "Monitor: " + st.MonitorHz + " Hz · RTSS não instalado (use limitador do driver NVIDIA/AMD ou instale o RTSS).",
                Font = Theme.F(8.3f, FontStyle.Regular), ForeColor = Theme.Muted, BackColor = Theme.Panel, AutoSize = false
            };
            lblRtss.SetBounds(Theme.Px(12), Theme.Px(32), Theme.Px(480), Theme.Px(22)); fpsBox.Controls.Add(lblRtss);

            cbFps = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, BackColor = Theme.Panel2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat };
            cbFps.Items.AddRange(new object[] { "Ilimitado (0)", "30", "60", "90", "120", "144", "165", "240" });
            cbFps.Text = st.CurrentRtssLimit > 0 ? st.CurrentRtssLimit.ToString() : "60";
            cbFps.SetBounds(Theme.Px(12), Theme.Px(62), Theme.Px(140), Theme.Px(26)); fpsBox.Controls.Add(cbFps);

            btnApplyFps = new FlatBtn("Aplicar limite FPS", 1, Ico.Check);
            btnApplyFps.SetBounds(Theme.Px(162), Theme.Px(60), Theme.Px(150), Theme.Px(30));
            btnApplyFps.Click += delegate { ApplyFps(); };
            fpsBox.Controls.Add(btnApplyFps);

            FlatBtn btnDisplay = new FlatBtn("Config. Tela Windows", 0, Ico.External);
            btnDisplay.SetBounds(Theme.Px(320), Theme.Px(60), Theme.Px(170), Theme.Px(30));
            btnDisplay.Click += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:display-advanced") { UseShellExecute = true }); } catch { } };
            fpsBox.Controls.Add(btnDisplay);

            y += Theme.Px(120);

            btnToggle = new FlatBtn(OverlayForm.IsActive ? "Desligar HUD" : "Ligar HUD na tela", OverlayForm.IsActive ? 2 : 4, Ico.Monitor);
            btnToggle.SetBounds(pad, y, Theme.Px(190), Theme.Px(36));
            btnToggle.Click += delegate
            {
                ReadFromUi();
                cfg.Save();
                OverlayForm.Toggle(cfg);
                btnToggle.Text = OverlayForm.IsActive ? "Desligar HUD" : "Ligar HUD na tela";
                btnToggle.Style = OverlayForm.IsActive ? 2 : 4;
                btnToggle.Invalidate();
            };
            Controls.Add(btnToggle);

            btnSave = new FlatBtn("Salvar e Aplicar", 1, Ico.Check);
            btnSave.SetBounds(Theme.Px(372), y, Theme.Px(150), Theme.Px(36));
            btnSave.Click += delegate
            {
                ReadFromUi();
                cfg.Save();
                OverlayForm.UpdateIfActive(cfg);
                Close();
            };
            Controls.Add(btnSave);
        }

        ComboBox AddCombo(int x, int y, string label, string[] items, string val)
        {
            Label l = new Label { Text = label, ForeColor = Theme.Muted, AutoSize = false };
            l.SetBounds(x, y, Theme.Px(240), Theme.Px(18)); Controls.Add(l);
            ComboBox cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Panel2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat };
            cb.Items.AddRange(items);
            cb.SelectedItem = val;
            if (cb.SelectedIndex < 0 && items.Length > 0) cb.SelectedIndex = 0;
            cb.SetBounds(x, y + Theme.Px(20), Theme.Px(240), Theme.Px(26)); Controls.Add(cb);
            return cb;
        }

        CheckBox AddCk(int x, int y, string text, bool val)
        {
            CheckBox ck = new CheckBox { Text = text, Checked = val, ForeColor = Theme.Text, BackColor = Theme.Bg, AutoSize = false };
            ck.SetBounds(x, y, Theme.Px(165), Theme.Px(22));
            Controls.Add(ck);
            return ck;
        }

        void SyncCheckboxes()
        {
            ckCpu.Checked = cfg.ShowCpu; ckCpuTemp.Checked = cfg.ShowCpuTemp; ckCpuClock.Checked = cfg.ShowCpuClock;
            ckGpu.Checked = cfg.ShowGpu; ckGpuTemp.Checked = cfg.ShowGpuTemp; ckVram.Checked = cfg.ShowVram;
            ckRam.Checked = cfg.ShowRam; ckDisk.Checked = cfg.ShowDiskTemp; ckFps.Checked = cfg.ShowRefreshFps;
            ckClock.Checked = cfg.ShowClock; ckHoriz.Checked = cfg.Horizontal;
        }

        void ReadFromUi()
        {
            cfg.Preset = (cbPreset.SelectedItem as string) ?? "Personalizado";
            cfg.Corner = (cbCorner.SelectedItem as string) ?? "TopLeft";
            cfg.AccentName = (cbAccent.SelectedItem as string) ?? "Ciano";
            cfg.OpacityPct = tbOpacity.Value;
            cfg.FontSize = tbFont.Value;
            cfg.ShowCpu = ckCpu.Checked; cfg.ShowCpuTemp = ckCpuTemp.Checked; cfg.ShowCpuClock = ckCpuClock.Checked;
            cfg.ShowGpu = ckGpu.Checked; cfg.ShowGpuTemp = ckGpuTemp.Checked; cfg.ShowVram = ckVram.Checked;
            cfg.ShowRam = ckRam.Checked; cfg.ShowDiskTemp = ckDisk.Checked; cfg.ShowRefreshFps = ckFps.Checked;
            cfg.ShowClock = ckClock.Checked; cfg.Horizontal = ckHoriz.Checked;
        }

        void ApplyFps()
        {
            string raw = cbFps.Text.Trim();
            int fps = 0;
            if (raw.StartsWith("Ilimitado", StringComparison.OrdinalIgnoreCase)) fps = 0;
            else if (!int.TryParse(raw, out fps) || fps < 0 || fps > 1000)
            {
                MessageBox.Show(this, "Digite um limite de FPS válido (ex.: 60, 120, 144 ou 0 para ilimitado).", "Limitador de FPS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string err = FpsLimiter.SetRtssLimit(fps);
            if (err != null) { MessageBox.Show(this, err, "Limitador de FPS", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            lblRtss.Text = "RTSS atualizado! Limite ativo: " + (fps == 0 ? "Ilimitado" : fps + " FPS");
            MessageBox.Show(this, "Limite de FPS definido para " + (fps == 0 ? "Ilimitado" : fps + " FPS") + " no RTSS.", "Sucesso", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
