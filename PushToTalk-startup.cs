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
        Controls.Add(info);
        status.SetBounds(16, 115, 490, 28);
        status.Text = "未启用（麦克风不受控制）";
        Controls.Add(status);
        toggle.SetBounds(16, 155, 160, 38);
        toggle.Text = "启用按住说话";
        Controls.Add(toggle);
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
            status.Text = "已启用：松开 F8，麦克风静音";
            toggle.Text = "停用并恢复";
            timer.Start();
        } catch (Exception ex) {
            StopGate();
            MessageBox.Show("无法启用：" + ex.Message, "按住说话");
        }
    }
    private void UpdateGate() {
        try {
            bool down = (GetAsyncKeyState(0x77) & 0x8000) != 0;
            bool muted;
            mic.GetMute(out muted);
            if (muted != !down) {
                Guid context = Guid.Empty;
                mic.SetMute(!down, ref context);
            }
            status.Text = down ? "F8 按住：麦克风开启" : "F8 松开：麦克风静音";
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