using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using NAudio.CoreAudioApi;

namespace PanelAudio
{
    public class MainForm : Form
    {
        private FlowLayoutPanel panelApps = new();
        private ComboBox comboMonitores = new();
        private CheckBox chkTopMost = new();
        private Button btnRefrescar = new();
        private System.Windows.Forms.Timer timerAuto = new();
        private MMDeviceEnumerator enumerator = new();
        private HashSet<string> appsCargadas = new();

        public MainForm()
        {
            Text = "Panel de Audio";
            Size = new Size(420, 580);
            MinimumSize = new Size(360, 400);
            BackColor = Color.FromArgb(28, 28, 30);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);

            var lblTitulo = new Label
            {
                Text = "Control de Volumen por App",
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 45,
                TextAlign = ContentAlignment.MiddleCenter
            };

            var barraMonitor = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(12, 4, 12, 4) };
            comboMonitores.DropDownStyle = ComboBoxStyle.DropDownList;
            comboMonitores.Width = 220;
            comboMonitores.Left = 12;
            comboMonitores.Top = 6;
            comboMonitores.SelectedIndexChanged += (s, e) => MoverAMonitor();

            chkTopMost.Text = "Siempre visible";
            chkTopMost.AutoSize = true;
            chkTopMost.Left = 245;
            chkTopMost.Top = 9;
            chkTopMost.CheckedChanged += (s, e) => TopMost = chkTopMost.Checked;

            barraMonitor.Controls.Add(comboMonitores);
            barraMonitor.Controls.Add(chkTopMost);

            btnRefrescar.Text = "↻ Actualizar aplicaciones";
            btnRefrescar.Dock = DockStyle.Top;
            btnRefrescar.Height = 35;
            btnRefrescar.FlatStyle = FlatStyle.Flat;
            btnRefrescar.BackColor = Color.FromArgb(45, 110, 185);
            btnRefrescar.ForeColor = Color.White;
            btnRefrescar.Click += (s, e) => CargarApps();

            panelApps.Dock = DockStyle.Fill;
            panelApps.AutoScroll = true;
            panelApps.FlowDirection = FlowDirection.TopDown;
            panelApps.WrapContents = false;
            panelApps.Padding = new Padding(10);

            Controls.Add(panelApps);
            Controls.Add(btnRefrescar);
            Controls.Add(barraMonitor);
            Controls.Add(lblTitulo);

            CargarMonitores();
            CargarApps();

            timerAuto.Interval = 3000;
            timerAuto.Tick += (s, e) => VerificarCambios();
            timerAuto.Start();
        }

        private void CargarMonitores()
        {
            comboMonitores.Items.Clear();
            var screens = Screen.AllScreens;
            int idxPrincipal = 0;
            for (int i = 0; i < screens.Length; i++)
            {
                var sc = screens[i];
                string texto = $"Pantalla {i + 1} ({sc.Bounds.Width}x{sc.Bounds.Height})";
                if (sc.Primary)
                {
                    texto += " [Principal]";
                    idxPrincipal = i;
                }
                comboMonitores.Items.Add(texto);
            }
            if (comboMonitores.Items.Count > 0)
                comboMonitores.SelectedIndex = idxPrincipal;
        }

        private void MoverAMonitor()
        {
            int idx = comboMonitores.SelectedIndex;
            if (idx >= 0 && idx < Screen.AllScreens.Length)
            {
                var area = Screen.AllScreens[idx].WorkingArea;
                Location = new Point(area.Right - Width - 20, area.Top + 30);
            }
        }

        private void VerificarCambios()
        {
            try
            {
                using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                var sesiones = device.AudioSessionManager.Sessions;
                var actuales = new HashSet<string>();
                for (int i = 0; i < sesiones.Count; i++)
                {
                    var s = sesiones[i];
                    if (s.GetProcessID > 0)
                        actuales.Add(s.GetSessionIdentifier);
                }
                if (!actuales.SetEquals(appsCargadas))
                    CargarApps();
            }
            catch { }
        }

        private void CargarApps()
        {
            panelApps.SuspendLayout();
            panelApps.Controls.Clear();
            appsCargadas.Clear();

            try
            {
                var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                var masterVol = device.AudioEndpointVolume;

                // Volumen Maestro
                AgregarControl(
                    "🔊 Volumen Maestro",
                    (int)(masterVol.MasterVolumeLevelScalar * 100),
                    masterVol.Mute,
                    v => masterVol.MasterVolumeLevelScalar = v / 100f,
                    m => masterVol.Mute = m,
                    true
                );

                // Volumen por App
                var sesiones = device.AudioSessionManager.Sessions;
                int encontradas = 0;
                for (int i = 0; i < sesiones.Count; i++)
                {
                    var s = sesiones[i];
                    if (s.GetProcessID == 0) continue;

                    string nombre = "App";
                    try
                    {
                        var proc = System.Diagnostics.Process.GetProcessById((int)s.GetProcessID);
                        nombre = proc.ProcessName;
                    }
                    catch { continue; }

                    var vol = s.SimpleAudioVolume;
                    AgregarControl(
                        nombre,
                        (int)(vol.Volume * 100),
                        vol.Mute,
                        v => vol.Volume = v / 100f,
                        m => vol.Mute = m,
                        false
                    );
                    appsCargadas.Add(s.GetSessionIdentifier);
                    encontradas++;
                }

                if (encontradas == 0)
                {
                    panelApps.Controls.Add(new Label
                    {
                        Text = "No hay apps reproduciendo audio ahora mismo.",
                        ForeColor = Color.Gray,
                        AutoSize = true,
                        Padding = new Padding(10)
                    });
                }
            }
            catch (Exception ex)
            {
                panelApps.Controls.Add(new Label { Text = "Error: " + ex.Message, AutoSize = true, ForeColor = Color.IndianRed });
            }

            panelApps.ResumeLayout();
        }

        private void AgregarControl(string nombre, int nivel, bool muteado, Action<int> onVol, Action<bool> onMute, bool esMaestro)
        {
            var card = new Panel
            {
                Width = 365,
                Height = 76,
                BackColor = esMaestro ? Color.FromArgb(31, 59, 92) : Color.FromArgb(44, 44, 46),
                Margin = new Padding(0, 0, 0, 8),
                Padding = new Padding(10, 6, 10, 6)
            };

            var lblNombre = new Label
            {
                Text = nombre,
                Font = new Font("Segoe UI", 10f, esMaestro ? FontStyle.Bold : FontStyle.Regular),
                Left = 10,
                Top = 8,
                Width = 280
            };

            var lblPct = new Label
            {
                Text = $"{nivel}%",
                Left = 305,
                Top = 8,
                Width = 48,
                TextAlign = ContentAlignment.MiddleRight
            };

            var slider = new TrackBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = Math.Clamp(nivel, 0, 100),
                TickStyle = TickStyle.None,
                Left = 6,
                Top = 34,
                Width = 295
            };

            var btnMute = new Button
            {
                Text = muteado ? "🔇" : "🔊",
                Left = 310,
                Top = 32,
                Width = 42,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = muteado ? Color.FromArgb(168, 50, 50) : Color.FromArgb(62, 62, 66),
                ForeColor = Color.White,
                Tag = muteado
            };

            slider.Scroll += (s, e) =>
            {
                lblPct.Text = $"{slider.Value}%";
                onVol(slider.Value);
            };

            btnMute.Click += (s, e) =>
            {
                bool nuevoEstado = !(bool)btnMute.Tag;
                btnMute.Tag = nuevoEstado;
                onMute(nuevoEstado);
                btnMute.Text = nuevoEstado ? "🔇" : "🔊";
                btnMute.BackColor = nuevoEstado ? Color.FromArgb(168, 50, 50) : Color.FromArgb(62, 62, 66);
            };

            card.Controls.Add(lblNombre);
            card.Controls.Add(lblPct);
            card.Controls.Add(slider);
            card.Controls.Add(btnMute);
            panelApps.Controls.Add(card);
        }

        [STAThread]
        static void Main()
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
    }
}
