using System;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator {
    void EnumAudioEndpoints(int flow, int stateMask, out IntPtr devices);
    void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice {
    void Activate(ref Guid id, int context, IntPtr param, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
}
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume {
    void RegisterControlChangeNotify(IntPtr p);
    void UnregisterControlChangeNotify(IntPtr p);
    void GetChannelCount(out uint n);
    void SetMasterVolumeLevel(float f, ref Guid g);
    void SetMasterVolumeLevelScalar(float f, ref Guid g);
    void GetMasterVolumeLevel(out float f);
    void GetMasterVolumeLevelScalar(out float f);
    void SetChannelVolumeLevel(uint n, float f, ref Guid g);
    void SetChannelVolumeLevelScalar(uint n, float f, ref Guid g);
    void GetChannelVolumeLevel(uint n, out float f);
    void GetChannelVolumeLevelScalar(uint n, out float f);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid g);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}

// Controls only the Windows default recording endpoint; no audio is recorded.
public sealed class PushToTalk : Form {
    private Keys talkKey = Keys.F8;
    private bool waitForRelease;
    private readonly Button keyButton = new Button();
    private static readonly string keyFile = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SkydiveF8", "key.txt");
    private sealed class KeyInput : TextBox {
        protected override bool IsInputKey(Keys keyData) { return true; }
    }
    private void InitKeyUI() {
        try {
            int value;
            if (System.IO.File.Exists(keyFile) && int.TryParse(System.IO.File.ReadAllText(keyFile).Trim(), out value) && value > 0 && value <= 255)
                talkKey = (Keys)value;
        } catch { talkKey = Keys.F8; }
        keyButton.SetBounds(190, 155, 300, 38);
        keyButton.Text = "按键：" + talkKey + "（点击修改）";
        keyButton.Click += delegate { ConfigureKey(); };
        Controls.Add(keyButton);
    }
    private void ConfigureKey() {
        if (active) {
            timer.Stop();
            try { Guid context = Guid.Empty; mic.SetMute(true, ref context); }
            catch (Exception ex) { StopGate(); MessageBox.Show("无法静音：" + ex.Message); return; }
        }
        Keys picked = Keys.None;
        using (Form prompt = new Form()) {
            prompt.Text = "设置按住说话的按键";
            prompt.ClientSize = new Size(360, 105);
            prompt.StartPosition = FormStartPosition.CenterParent;
            prompt.FormBorderStyle = FormBorderStyle.FixedDialog;
            prompt.MaximizeBox = false; prompt.MinimizeBox = false; prompt.ShowInTaskbar = false;
            Label hint = new Label();
            hint.SetBounds(16, 12, 330, 28);
            hint.Text = "按下一个键，Esc 取消";
            prompt.Controls.Add(hint);
            KeyInput input = new KeyInput();
            input.SetBounds(16, 48, 328, 28);
            input.ReadOnly = true;
            prompt.Controls.Add(input);
            input.KeyDown += delegate(object sender, KeyEventArgs e) {
                e.SuppressKeyPress = true;
                if (e.KeyCode != Keys.Escape) picked = e.KeyCode;
                prompt.Close();
            };
            prompt.Shown += delegate { input.Focus(); };
            prompt.ShowDialog(this);
        }
        if (picked != Keys.None) {
            try {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(keyFile));
                System.IO.File.WriteAllText(keyFile, ((int)picked).ToString());
                talkKey = picked;
            } catch (Exception ex) { MessageBox.Show("无法保存按键：" + ex.Message); }
        }
        keyButton.Text = "按键：" + talkKey + "（点击修改）";
        if (active) { waitForRelease = true; timer.Start(); UpdateGate(); }
    }

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    private IAudioEndpointVolume mic;
    private bool active, originalMute;
    private readonly Timer timer = new Timer();
    private readonly Button toggle = new Button();
    private readonly Label status = new Label();
    public PushToTalk() {
        Text = "Skydive 按住说话";
        ClientSize = new Size(520, 245);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        Label info = new Label();
        info.SetBounds(16, 14, 490, 95);
        info.Text = "按住 F8 说话，松开静音。此工具控制 Windows 默认麦克风，影响所有使用它的应用。切换麦克风后请重新启动控制。";
        Controls.Add(info); info.Text = info.Text.Replace("F8", "所选按键");
        status.SetBounds(16, 115, 490, 28);
        status.Text = "未启用（麦克风不受控制）";
        Controls.Add(status);
        toggle.SetBounds(16, 155, 160, 38);
        toggle.Text = "启用按住说话";
        Controls.Add(toggle); InitKeyUI();
        toggle.Click += delegate { if (active) StopGate(); else StartGate(); };
        timer.Interval = 70;
        timer.Tick += delegate { UpdateGate(); };
    NotifyIcon tray = new NotifyIcon();
    ContextMenuStrip trayMenu = new ContextMenuStrip();
    bool exitRequested = false;
    tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); Icon = tray.Icon;
    tray.Text = "Skydive F8";
    trayMenu.Items.Add("显示窗口", null, delegate { Show(); WindowState = FormWindowState.Normal; Activate(); });
    trayMenu.Items.Add("退出", null, delegate { exitRequested = true; Close(); });
    tray.ContextMenuStrip = trayMenu;
    tray.DoubleClick += delegate { Show(); WindowState = FormWindowState.Normal; Activate(); };
    tray.Visible = true;
    FormClosing += delegate(object sender, FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing && !exitRequested) { e.Cancel = true; Hide(); } else { StopGate(); tray.Visible = false; tray.Dispose(); trayMenu.Dispose(); } };
    }
    private bool startHidden = Environment.GetCommandLineArgs().Length > 1 && Environment.GetCommandLineArgs()[1] == "--background";
    protected override void SetVisibleCore(bool value) { if (startHidden && value) { startHidden = false; if (!IsHandleCreated) CreateHandle(); StartGate(); base.SetVisibleCore(false); return; } base.SetVisibleCore(value); }
    private void StartGate() {
        try {
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice device;
            enumerator.GetDefaultAudioEndpoint(1, 0, out device);
            Guid id = typeof(IAudioEndpointVolume).GUID;
            object obj;
            device.Activate(ref id, 23, IntPtr.Zero, out obj);
            mic = (IAudioEndpointVolume)obj;
            mic.GetMute(out originalMute);
            active = true;
            Guid context = Guid.Empty;
            mic.SetMute(true, ref context);
            status.Text = "已启用：松开 F8，麦克风静音"; status.Text = status.Text.Replace("F8", talkKey.ToString());
            toggle.Text = "停用并恢复";
            timer.Start();
        } catch (Exception ex) {
            StopGate();
            MessageBox.Show("无法启用：" + ex.Message, "按住说话");
        }
    }
    private void UpdateGate() {
        try {
            bool down = (GetAsyncKeyState((int)talkKey) & 0x8000) != 0;
            if (waitForRelease) { if (!down) waitForRelease = false; down = false; }
            bool muted;
            mic.GetMute(out muted);
            if (muted != !down) {
                Guid context = Guid.Empty;
                mic.SetMute(!down, ref context);
            }
            status.Text = down ? "F8 按住：麦克风开启" : "F8 松开：麦克风静音"; status.Text = status.Text.Replace("F8", talkKey.ToString());
        } catch (Exception ex) {
            StopGate();
            MessageBox.Show("麦克风控制中断：" + ex.Message, "按住说话");
        }
    }
    private void StopGate() {
        timer.Stop();
        string failure = null;
        try {
            if (active && mic != null) {
                Guid context = Guid.Empty;
                mic.SetMute(originalMute, ref context);
            }
        } catch (Exception ex) {
            failure = ex.Message;
        } finally {
            active = false;
            if (mic != null) {
                try { Marshal.ReleaseComObject(mic); } catch { }
                mic = null;
            }
            status.Text = "未启用（麦克风不受控制）";
            toggle.Text = "启用按住说话";
        }
        if (failure != null) MessageBox.Show("无法恢复麦克风原状态：" + failure, "按住说话");
    }

    [STAThread]
    public static void Main() {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new PushToTalk());
    }
}