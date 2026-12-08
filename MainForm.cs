using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using NAudio.CoreAudioApi;

namespace DuoAudio
{
    public class MainForm : Form
    {
        private readonly AudioEngine _engine = new();
        private readonly System.Windows.Forms.Timer _meterTimer = new();

        // Controls
        private ComboBox _cboPrimary = null!;
        private ComboBox _cboSecondary = null!;
        private Button _btnRefresh = null!;
        private Button _btnToggleStream = null!;
        private Button _btnSoundPanel = null!;
        private Label _lblStatusBadge = null!;
        private Label _lblStatusDetails = null!;
        private Label _lblQualityWarning = null!;

        // Volume & Mute
        private TrackBar _trkPrimaryVol = null!;
        private Label _lblPrimaryVol = null!;
        private Button _btnMutePrimary = null!;
        private TrackBar _trkSecondaryVol = null!;
        private Label _lblSecondaryVol = null!;
        private Button _btnMuteSecondary = null!;
        private bool _isPrimaryMuted = false;
        private bool _isSecondaryMuted = false;
        private float _previousSecondaryVol = 1.0f;

        // Sync Offset & Latency
        private TrackBar _trkDelayOffset = null!;
        private Label _lblDelayVal = null!;
        private ComboBox _cboBufferMode = null!;

        // Visual VU Meters
        private MeterControl _meterPrimary = null!;
        private MeterControl _meterSecondary = null!;

        // Tray & Options
        private CheckBox _chkMinimizeToTray = null!;
        private NotifyIcon _notifyIcon = null!;

        // Colors
        private readonly Color _bgDark = Color.FromArgb(24, 24, 27);
        private readonly Color _cardBg = Color.FromArgb(39, 39, 42);
        private readonly Color _cardBorder = Color.FromArgb(63, 63, 70);
        private readonly Color _accentIndigo = Color.FromArgb(99, 102, 241);
        private readonly Color _accentGreen = Color.FromArgb(16, 185, 129);
        private readonly Color _accentRed = Color.FromArgb(239, 68, 68);
        private readonly Color _accentAmber = Color.FromArgb(245, 158, 11);
        private readonly Color _textWhite = Color.FromArgb(244, 244, 245);
        private readonly Color _textGray = Color.FromArgb(161, 161, 170);

        private float _dpiScale = 1.0f;
        private int S(int px) => (int)Math.Round(px * _dpiScale);

        public MainForm()
        {
            InitializeComponent();
            RefreshDeviceList();

            _engine.StateChanged += OnEngineStateChanged;
            _engine.ErrorOccurred += OnEngineError;

            _meterTimer.Interval = 33; // ~30 FPS
            _meterTimer.Tick += (s, e) =>
            {
                if (_engine.State == AudioEngineState.Streaming)
                {
                    _meterPrimary.Level = _engine.PeakPrimary;
                    _meterSecondary.Level = _engine.PeakSecondary;
                }
                else
                {
                    _meterPrimary.Level = 0;
                    _meterSecondary.Level = 0;
                }
            };
            _meterTimer.Start();
        }

        private void InitializeComponent()
        {
            _dpiScale = Math.Max(1.0f, DeviceDpi / 96f);
            AutoScaleMode = AutoScaleMode.None;
            Text = "DuoAudio - Dual Bluetooth Movie Sync (HD Edition)";
            var workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
            int targetW = S(640);
            int targetH = Math.Min(S(705), Math.Max(S(520), workArea.Height - S(30)));
            Size = new Size(targetW, targetH);
            MinimumSize = new Size(S(580), S(520));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = _bgDark;
            ForeColor = _textWhite;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            var mainPanel = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(S(20), S(12), S(20), S(16))
            };
            Controls.Add(mainPanel);

            int y = S(10);
            int cw = S(580);

            // 1. Header
            var lblTitle = new Label
            {
                Text = "DuoAudio HD",
                Font = new Font("Segoe UI", 16.5f, FontStyle.Bold),
                ForeColor = _textWhite,
                Location = new Point(S(20), y),
                AutoSize = true
            };
            mainPanel.Controls.Add(lblTitle);

            _lblStatusBadge = new Label
            {
                Text = "● READY",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = _textGray,
                BackColor = Color.FromArgb(45, 45, 50),
                Location = new Point(S(20) + lblTitle.PreferredWidth + S(12), y + S(6)),
                Padding = new Padding(S(8), S(3), S(8), S(3)),
                AutoSize = true
            };
            mainPanel.Controls.Add(_lblStatusBadge);

            y += S(34);
            var lblSubtitle = new Label
            {
                Text = "Stream lossless system audio simultaneously to two Bluetooth or wired headphones.",
                Font = new Font("Segoe UI", 9.2f, FontStyle.Regular),
                ForeColor = _textGray,
                Location = new Point(S(20), y),
                Size = new Size(cw, S(20))
            };
            mainPanel.Controls.Add(lblSubtitle);

            y += S(22);

            // Quality indicator banner
            _lblQualityWarning = new Label
            {
                Text = "HD Stereo Mode Active: Streaming high-bandwidth 32-bit audio.",
                Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                ForeColor = Color.FromArgb(52, 211, 153),
                BackColor = Color.FromArgb(20, 35, 25),
                Location = new Point(S(20), y),
                Size = new Size(cw, S(24)),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(S(8), 0, S(8), 0)
            };
            mainPanel.Controls.Add(_lblQualityWarning);

            y += S(30);

            // 2. Card: Headphone 1 (Primary)
            var card1 = CreateCard("Headphone 1 (Primary / System Output)", S(20), y, cw, S(122));
            mainPanel.Controls.Add(card1);

            var lblH1 = new Label
            {
                Text = "Select Device (Default HD playback device):",
                ForeColor = _textGray,
                Location = new Point(S(14), S(28)),
                AutoSize = true
            };
            card1.Controls.Add(lblH1);

            _cboPrimary = new ComboBox
            {
                Location = new Point(S(14), S(47)),
                Width = S(552),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(30, 30, 33),
                ForeColor = _textWhite,
                FlatStyle = FlatStyle.Flat
            };
            _cboPrimary.SelectedIndexChanged += (s, e) =>
            {
                SyncPrimaryDeviceVolume();
                UpdateQualityWarning();
            };
            card1.Controls.Add(_cboPrimary);

            var lblVol1Tag = new Label { Text = "Volume:", Location = new Point(S(14), S(78)), ForeColor = _textGray, AutoSize = true };
            card1.Controls.Add(lblVol1Tag);

            _trkPrimaryVol = new TrackBar
            {
                AutoSize = false,
                Location = new Point(S(74), S(74)),
                Size = new Size(S(334), S(24)),
                BackColor = _cardBg,
                Minimum = 0,
                Maximum = 100,
                Value = 100,
                TickStyle = TickStyle.None
            };
            _trkPrimaryVol.ValueChanged += (s, e) => OnPrimaryVolumeChanged();
            card1.Controls.Add(_trkPrimaryVol);

            _lblPrimaryVol = new Label { Text = "100%", Location = new Point(S(414), S(78)), Size = new Size(S(48), S(20)), TextAlign = ContentAlignment.MiddleRight, ForeColor = _textWhite };
            card1.Controls.Add(_lblPrimaryVol);

            _btnMutePrimary = CreateSmallButton("Mute", S(472), S(74), S(94));
            _btnMutePrimary.Click += (s, e) => ToggleMutePrimary();
            card1.Controls.Add(_btnMutePrimary);

            _meterPrimary = new MeterControl { Location = new Point(S(14), S(104)), Width = S(552), Height = S(10) };
            card1.Controls.Add(_meterPrimary);

            y += S(128);

            // 3. Card: Headphone 2 (Secondary)
            var card2 = CreateCard("Headphone 2 (Secondary / Mirrored Output)", S(20), y, cw, S(122));
            mainPanel.Controls.Add(card2);

            var lblH2 = new Label
            {
                Text = "Select Device (Mirrored HD stream destination):",
                ForeColor = _textGray,
                Location = new Point(S(14), S(28)),
                AutoSize = true
            };
            card2.Controls.Add(lblH2);

            _cboSecondary = new ComboBox
            {
                Location = new Point(S(14), S(47)),
                Width = S(552),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(30, 30, 33),
                ForeColor = _textWhite,
                FlatStyle = FlatStyle.Flat
            };
            _cboSecondary.SelectedIndexChanged += (s, e) => UpdateQualityWarning();
            card2.Controls.Add(_cboSecondary);

            var lblVol2Tag = new Label { Text = "Volume:", Location = new Point(S(14), S(78)), ForeColor = _textGray, AutoSize = true };
            card2.Controls.Add(lblVol2Tag);

            _trkSecondaryVol = new TrackBar
            {
                AutoSize = false,
                Location = new Point(S(74), S(74)),
                Size = new Size(S(334), S(24)),
                BackColor = _cardBg,
                Minimum = 0,
                Maximum = 150,
                Value = 100,
                TickStyle = TickStyle.None
            };
            _trkSecondaryVol.ValueChanged += (s, e) => OnSecondaryVolumeChanged();
            card2.Controls.Add(_trkSecondaryVol);

            _lblSecondaryVol = new Label { Text = "100%", Location = new Point(S(414), S(78)), Size = new Size(S(48), S(20)), TextAlign = ContentAlignment.MiddleRight, ForeColor = _textWhite };
            card2.Controls.Add(_lblSecondaryVol);

            _btnMuteSecondary = CreateSmallButton("Mute", S(472), S(74), S(94));
            _btnMuteSecondary.Click += (s, e) => ToggleMuteSecondary();
            card2.Controls.Add(_btnMuteSecondary);

            _meterSecondary = new MeterControl { Location = new Point(S(14), S(104)), Width = S(552), Height = S(10) };
            card2.Controls.Add(_meterSecondary);

            y += S(128);

            // 4. Card: Movie Sync & Timing Offset
            var cardSync = CreateCard("Dialogue & Movie Sync (Latency Offset)", S(20), y, cw, S(124));
            mainPanel.Controls.Add(cardSync);

            var lblSyncExpl = new Label
            {
                Text = "Compensate for Bluetooth latency differences between headphones (eliminates echo):",
                ForeColor = _textGray,
                Location = new Point(S(14), S(27)),
                Size = new Size(S(552), S(18))
            };
            cardSync.Controls.Add(lblSyncExpl);

            _trkDelayOffset = new TrackBar
            {
                AutoSize = false,
                Location = new Point(S(14), S(48)),
                Size = new Size(S(372), S(30)),
                BackColor = _cardBg,
                Minimum = 0,
                Maximum = 400,
                Value = 0,
                SmallChange = 5,
                LargeChange = 25,
                TickFrequency = 50,
                TickStyle = TickStyle.BottomRight
            };
            _trkDelayOffset.ValueChanged += (s, e) =>
            {
                _lblDelayVal.Text = $"+{_trkDelayOffset.Value} ms";
                _engine.SetSyncDelayMs(_trkDelayOffset.Value);
            };
            cardSync.Controls.Add(_trkDelayOffset);

            _lblDelayVal = new Label
            {
                Text = "+0 ms",
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = _accentIndigo,
                Location = new Point(S(392), S(52)),
                Size = new Size(S(72), S(22)),
                TextAlign = ContentAlignment.MiddleRight
            };
            cardSync.Controls.Add(_lblDelayVal);

            var btnResetDelay = CreateSmallButton("Reset (0 ms)", S(472), S(50), S(94));
            btnResetDelay.Click += (s, e) => _trkDelayOffset.Value = 0;
            cardSync.Controls.Add(btnResetDelay);

            var lblBuffer = new Label { Text = "Buffer / Stability:", Location = new Point(S(14), S(90)), ForeColor = _textGray, AutoSize = true };
            cardSync.Controls.Add(lblBuffer);

            _cboBufferMode = new ComboBox
            {
                Location = new Point(S(136), S(86)),
                Width = S(430),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(30, 30, 33),
                ForeColor = _textWhite,
                FlatStyle = FlatStyle.Flat
            };
            _cboBufferMode.Items.AddRange(new object[] { 
                "Cinema / Movie HD (100 ms) - [Recommended]", 
                "Ultra-Smooth / Max Range (150 ms)", 
                "Low Latency Gaming (50 ms)" 
            });
            _cboBufferMode.SelectedIndex = 0;
            cardSync.Controls.Add(_cboBufferMode);

            y += S(132);

            // 5. Action Buttons Panel
            _btnToggleStream = new Button
            {
                Text = "Start Dual Audio",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                BackColor = _accentIndigo,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Location = new Point(S(20), y),
                Size = new Size(S(268), S(38)),
                Cursor = Cursors.Hand
            };
            _btnToggleStream.FlatAppearance.BorderSize = 0;
            _btnToggleStream.Click += (s, e) => ToggleStream();
            mainPanel.Controls.Add(_btnToggleStream);

            _btnRefresh = new Button
            {
                Text = "Refresh Devices",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                BackColor = _cardBg,
                ForeColor = _textWhite,
                FlatStyle = FlatStyle.Flat,
                Location = new Point(S(296), y),
                Size = new Size(S(126), S(38)),
                Cursor = Cursors.Hand
            };
            _btnRefresh.FlatAppearance.BorderColor = _cardBorder;
            _btnRefresh.Click += (s, e) => RefreshDeviceList();
            mainPanel.Controls.Add(_btnRefresh);

            _btnSoundPanel = new Button
            {
                Text = "Windows Sound Panel",
                Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                BackColor = _cardBg,
                ForeColor = _textGray,
                FlatStyle = FlatStyle.Flat,
                Location = new Point(S(430), y),
                Size = new Size(S(170), S(38)),
                Cursor = Cursors.Hand
            };
            _btnSoundPanel.FlatAppearance.BorderColor = _cardBorder;
            _btnSoundPanel.Click += (s, e) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo("mmsys.cpl") { UseShellExecute = true });
                }
                catch { }
            };
            mainPanel.Controls.Add(_btnSoundPanel);

            y += S(44);

            _chkMinimizeToTray = new CheckBox
            {
                Text = "Minimize to System Tray while watching movie",
                ForeColor = _textGray,
                Location = new Point(S(20), y),
                AutoSize = true,
                Checked = true
            };
            mainPanel.Controls.Add(_chkMinimizeToTray);

            y += S(22);

            _lblStatusDetails = new Label
            {
                Text = "Tip: Choose \"[HD Stereo]\" for Bluetooth headphones and avoid \"Hands-Free\" mode for movies.",
                ForeColor = Color.FromArgb(140, 140, 150),
                Location = new Point(S(20), y),
                Size = new Size(cw, S(24))
            };
            mainPanel.Controls.Add(_lblStatusDetails);

            // System Tray Setup
            _notifyIcon = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "DuoAudio HD",
                Visible = true
            };
            _notifyIcon.DoubleClick += (s, e) =>
            {
                Show();
                WindowState = FormWindowState.Normal;
                BringToFront();
            };

            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Open DuoAudio HD", null, (s, e) =>
            {
                Show();
                WindowState = FormWindowState.Normal;
                BringToFront();
            });
            trayMenu.Items.Add("Toggle Streaming", null, (s, e) => ToggleStream());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Exit", null, (s, e) =>
            {
                _engine.Stop();
                Application.Exit();
            });
            _notifyIcon.ContextMenuStrip = trayMenu;

            Resize += (s, e) =>
            {
                if (WindowState == FormWindowState.Minimized && _chkMinimizeToTray.Checked)
                {
                    Hide();
                    _notifyIcon.ShowBalloonTip(1500, "DuoAudio HD Active", "Running in tray for uninterrupted movie viewing.", ToolTipIcon.Info);
                }
            };

            FormClosing += (s, e) =>
            {
                _meterTimer.Stop();
                _engine.Dispose();
                _notifyIcon.Dispose();
            };
        }

        private Panel CreateCard(string title, int x, int y, int width, int height)
        {
            var pnl = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(width, height),
                BackColor = _cardBg
            };
            pnl.Paint += (s, e) =>
            {
                using var pen = new Pen(_cardBorder, 1);
                e.Graphics.DrawRectangle(pen, 0, 0, width - 1, height - 1);
            };

            var lblTitle = new Label
            {
                Text = title,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = _textWhite,
                Location = new Point(S(14), S(8)),
                AutoSize = true
            };
            pnl.Controls.Add(lblTitle);

            return pnl;
        }

        private Button CreateSmallButton(string text, int x, int y, int width)
        {
            var btn = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, S(26)),
                BackColor = Color.FromArgb(50, 50, 56),
                ForeColor = _textWhite,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = _cardBorder;
            return btn;
        }

        private void RefreshDeviceList()
        {
            var devices = AudioEngine.GetPlaybackDevices();
            _cboPrimary.Items.Clear();
            _cboSecondary.Items.Clear();

            int defIdx = -1;
            int secondIdx = -1;

            for (int i = 0; i < devices.Count; i++)
            {
                _cboPrimary.Items.Add(devices[i]);
                _cboSecondary.Items.Add(devices[i]);

                if (devices[i].IsDefault)
                {
                    defIdx = i;
                }
                // Auto-pick secondary: Prefer Bluetooth HD Stereo that is not default
                else if (devices[i].IsBluetooth && !devices[i].IsHandsFree && secondIdx == -1)
                {
                    secondIdx = i;
                }
            }

            if (_cboPrimary.Items.Count > 0)
            {
                _cboPrimary.SelectedIndex = defIdx != -1 ? defIdx : 0;
            }

            if (_cboSecondary.Items.Count > 0)
            {
                if (secondIdx != -1)
                {
                    _cboSecondary.SelectedIndex = secondIdx;
                }
                else if (_cboSecondary.Items.Count > 1)
                {
                    _cboSecondary.SelectedIndex = defIdx == 0 ? 1 : 0;
                }
                else
                {
                    _cboSecondary.SelectedIndex = 0;
                }
            }

            UpdateQualityWarning();
        }

        private void UpdateQualityWarning()
        {
            var prim = _cboPrimary.SelectedItem as AudioDeviceInfo;
            var sec = _cboSecondary.SelectedItem as AudioDeviceInfo;

            if ((prim != null && prim.IsHandsFree) || (sec != null && sec.IsHandsFree))
            {
                _lblQualityWarning.Text = "⚠️ WARNING: \"Hands-Free\" device selected! Restricted to telephone quality. Switch to \"[HD Stereo]\"!";
                _lblQualityWarning.ForeColor = _accentAmber;
                _lblQualityWarning.BackColor = Color.FromArgb(45, 30, 15);
            }
            else
            {
                _lblQualityWarning.Text = "✨ HD Stereo Mode Active: Streaming high-bandwidth 32-bit audio with anti-clipping protection.";
                _lblQualityWarning.ForeColor = Color.FromArgb(52, 211, 153);
                _lblQualityWarning.BackColor = Color.FromArgb(20, 35, 25);
            }
        }

        private void SyncPrimaryDeviceVolume()
        {
            if (_cboPrimary.SelectedItem is AudioDeviceInfo info)
            {
                try
                {
                    int volPercent = (int)Math.Round(info.Device.AudioEndpointVolume.MasterVolumeLevelScalar * 100);
                    _trkPrimaryVol.Value = Math.Clamp(volPercent, 0, 100);
                    _lblPrimaryVol.Text = $"{_trkPrimaryVol.Value}%";
                }
                catch { }
            }
        }

        private void OnPrimaryVolumeChanged()
        {
            _lblPrimaryVol.Text = $"{_trkPrimaryVol.Value}%";
            if (_cboPrimary.SelectedItem is AudioDeviceInfo info)
            {
                try
                {
                    info.Device.AudioEndpointVolume.MasterVolumeLevelScalar = _trkPrimaryVol.Value / 100f;
                }
                catch { }
            }
        }

        private void ToggleMutePrimary()
        {
            if (_cboPrimary.SelectedItem is AudioDeviceInfo info)
            {
                try
                {
                    _isPrimaryMuted = !_isPrimaryMuted;
                    info.Device.AudioEndpointVolume.Mute = _isPrimaryMuted;
                    _btnMutePrimary.Text = _isPrimaryMuted ? "Unmute" : "Mute";
                    _btnMutePrimary.ForeColor = _isPrimaryMuted ? _accentRed : _textWhite;
                }
                catch { }
            }
        }

        private void OnSecondaryVolumeChanged()
        {
            _lblSecondaryVol.Text = $"{_trkSecondaryVol.Value}%";
            float multiplier = _trkSecondaryVol.Value / 100f;
            _engine.SetSecondaryVolume(multiplier);
        }

        private void ToggleMuteSecondary()
        {
            _isSecondaryMuted = !_isSecondaryMuted;
            if (_isSecondaryMuted)
            {
                _previousSecondaryVol = _trkSecondaryVol.Value / 100f;
                _engine.SetSecondaryVolume(0f);
                _btnMuteSecondary.Text = "Unmute";
                _btnMuteSecondary.ForeColor = _accentRed;
            }
            else
            {
                _engine.SetSecondaryVolume(_previousSecondaryVol);
                _btnMuteSecondary.Text = "Mute";
                _btnMuteSecondary.ForeColor = _textWhite;
            }
        }

        private void ToggleStream()
        {
            if (_engine.State == AudioEngineState.Streaming)
            {
                _engine.Stop();
                return;
            }

            var prim = _cboPrimary.SelectedItem as AudioDeviceInfo;
            var sec = _cboSecondary.SelectedItem as AudioDeviceInfo;

            if (prim == null || sec == null)
            {
                MessageBox.Show("Please select both Headphone 1 and Headphone 2.", "DuoAudio HD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (prim.Id == sec.Id)
            {
                var res = MessageBox.Show("Headphone 1 and Headphone 2 are the same device. Are you sure you want to mirror audio to the same output?",
                    "Duplicate Devices", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (res != DialogResult.Yes) return;
            }

            int latencyMs = _cboBufferMode.SelectedIndex switch
            {
                0 => 100, // HD Movie / Cinema (100 ms) - [Recommended]
                1 => 150, // Ultra-Smooth / Max Range (150 ms)
                _ => 50   // Low Latency Gaming (50 ms)
            };

            int delayOffsetMs = _trkDelayOffset.Value;
            float secVol = _isSecondaryMuted ? 0f : (_trkSecondaryVol.Value / 100f);

            _engine.Start(prim.Device, sec.Device, latencyMs, delayOffsetMs, secVol);
        }

        private void OnEngineStateChanged(AudioEngineState state)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => OnEngineStateChanged(state));
                return;
            }

            switch (state)
            {
                case AudioEngineState.Streaming:
                    _lblStatusBadge.Text = "● HD STREAMING ACTIVE";
                    _lblStatusBadge.ForeColor = _accentGreen;
                    _lblStatusBadge.BackColor = Color.FromArgb(20, 50, 35);
                    _btnToggleStream.Text = "⏹  Stop Dual Audio";
                    _btnToggleStream.BackColor = _accentRed;
                    _lblStatusDetails.Text = $"🟢 {_engine.StreamDetails}";
                    break;

                case AudioEngineState.Stopped:
                    _lblStatusBadge.Text = "● READY";
                    _lblStatusBadge.ForeColor = _textGray;
                    _lblStatusBadge.BackColor = Color.FromArgb(45, 45, 50);
                    _btnToggleStream.Text = "▶  Start Dual Audio";
                    _btnToggleStream.BackColor = _accentIndigo;
                    _lblStatusDetails.Text = "💡 Ready. Click 'Start Dual Audio' whenever you are ready to begin.";
                    break;

                case AudioEngineState.Error:
                    _lblStatusBadge.Text = "● ERROR";
                    _lblStatusBadge.ForeColor = _accentRed;
                    _lblStatusBadge.BackColor = Color.FromArgb(55, 25, 25);
                    _btnToggleStream.Text = "▶  Retry Dual Audio";
                    _btnToggleStream.BackColor = _accentIndigo;
                    _lblStatusDetails.Text = $"⚠️ Error: {_engine.LastErrorMessage}";
                    break;
            }
        }

        private void OnEngineError(string err)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => OnEngineError(err));
                return;
            }
            MessageBox.Show(err, "DuoAudio HD Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Custom lightweight smooth VU level bar
    /// </summary>
    public class MeterControl : Control
    {
        private float _level = 0f;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public float Level
        {
            get => _level;
            set
            {
                _level = Math.Clamp(value, 0f, 1f);
                Invalidate();
            }
        }

        public MeterControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Background
            using var bgBrush = new SolidBrush(Color.FromArgb(30, 30, 33));
            g.FillRectangle(bgBrush, ClientRectangle);

            if (_level > 0.005f)
            {
                int fillWidth = (int)(Width * _level);
                var fillRect = new Rectangle(0, 0, fillWidth, Height);

                Color col = _level switch
                {
                    > 0.85f => Color.FromArgb(239, 68, 68), // Red (Clipping)
                    > 0.65f => Color.FromArgb(245, 158, 11), // Yellow
                    _ => Color.FromArgb(16, 185, 129)       // Green
                };

                using var fillBrush = new SolidBrush(col);
                g.FillRectangle(fillBrush, fillRect);
            }

            // Outline
            using var pen = new Pen(Color.FromArgb(63, 63, 70), 1);
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
