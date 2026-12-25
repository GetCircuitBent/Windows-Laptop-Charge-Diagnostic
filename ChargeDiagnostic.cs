// Windows Laptop Charge Diagnostic: live plug, charging, and CPU throttle status.
// Copyright (C) 2026 Get Circuit Bent LLC. Licensed under the GNU General Public License v3.0.
// The app itself changes no settings and loads no drivers. Remove Throttling starts a
// separate copy of ThrottleStop, only after the user confirms.
// Build with build.ps1. "--selftest <file>" checks the logic. "--shot <png> [demo]" renders the window.
// "--demo [amd|missing]" opens the window with a simulated throttle; the same words work after "--shot <png>".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.ComponentModel;
using System.Windows.Forms;

class Reading
{
    public bool Known, Plugged, Charging;
    public int Percent;
    public double Cpu = -1;
}

static class Logic
{
    public const int Window = 6;

    // A firmware clamp reads dead flat. Normal speed scaling wanders every second.
    // Returns the clamped percentage, or 0 when nothing is clamping the CPU.
    public static double ThrottledTo(IList<double> cpu)
    {
        if (cpu.Count < Window) return 0;
        double[] s = cpu.Skip(cpu.Count - Window).ToArray();
        if (s.Any(v => v <= 0)) return 0;
        if (s.Max() - s.Min() > 0.6) return 0;
        double avg = s.Average();
        return avg < 95 ? avg : 0;
    }

    // Intel Core processors from the 1st through the 11th Gen, by CPUID family 6 model.
    // Newer ones usually do not let software ignore BD PROCHOT. Unknown models count as unsupported.
    static readonly int[] Models = {
        0x1A, 0x1E, 0x1F, 0x25, 0x2C, 0x2A, 0x2D, 0x3A, 0x3E, 0x3C, 0x3F, 0x45, 0x46, 0x3D, 0x47,
        0x4E, 0x5E, 0x55, 0x8E, 0x9E, 0xA5, 0xA6, 0x66, 0x7D, 0x7E, 0x8C, 0x8D, 0xA7 };

    // Why Remove Throttling cannot work on this computer, or null when nothing rules it out.
    public static string Blocker(string vendor, string identifier, bool memoryIntegrity)
    {
        if (vendor != "GenuineIntel") return "it needs an Intel processor.";
        var m = System.Text.RegularExpressions.Regex.Match(identifier ?? "", @"Family (\d+) Model (\d+)");
        if (!m.Success || m.Groups[1].Value != "6" || !Models.Contains(int.Parse(m.Groups[2].Value)))
            return "it needs an 11th Gen Intel Core processor or older.";
        if (memoryIntegrity) return "Windows Memory Integrity is on and can block it.";
        return null;
    }

    public enum Force { Disabled, GetTool, Waiting, Ready }

    // Only point to ThrottleStop when it is the one thing missing.
    public static Force ForceState(string blocker, bool installed, double throttled)
    {
        if (blocker != null) return Force.Disabled;
        if (!installed) return Force.GetTool;
        return throttled > 0 ? Force.Ready : Force.Waiting;
    }

    public static bool ChargeFault(Reading r)
    {
        return r.Known && r.Plugged && !r.Charging && r.Percent < 95;
    }
}

// Walks through a replug and checks the result.
class Guide
{
    public enum Step { Idle, Unplug, Wait, Plug, Check, Fixed, Failed }
    public Step State = Step.Idle;
    DateTime at;

    public bool Running { get { return State >= Step.Unplug && State <= Step.Check; } }
    public void Start(DateTime now) { Go(Step.Unplug, now); }
    public void Cancel() { State = Step.Idle; }
    void Go(Step s, DateTime now) { State = s; at = now; }

    public string Update(Reading r, double throttled, DateTime now)
    {
        double secs = (now - at).TotalSeconds;
        if (State == Step.Unplug && !r.Plugged) { Go(Step.Wait, now); secs = 0; }
        else if (State == Step.Wait && r.Plugged) { Go(Step.Unplug, now); secs = 0; }
        else if (State == Step.Wait && secs >= 5) { Go(Step.Plug, now); secs = 0; }
        else if (State == Step.Plug && r.Plugged) { Go(Step.Check, now); secs = 0; }
        else if (State == Step.Check && !r.Plugged) { Go(Step.Plug, now); secs = 0; }
        else if (State == Step.Check && secs >= 20)
            Go(throttled > 0 || Logic.ChargeFault(r) ? Step.Failed : Step.Fixed, now);

        switch (State)
        {
            case Step.Unplug: return "Save your work, then unplug the charger from the laptop.";
            case Step.Wait: return "Unplugged. Wait " + Math.Max(1, (int)Math.Ceiling(5 - secs)) + "...";
            case Step.Plug: return "Plug it back in firmly, then let go.";
            case Step.Check: return "Hands off. Checking: " + Math.Max(1, (int)Math.Ceiling(20 - secs)) + "...";
            case Step.Fixed: return "It worked. The throttling is gone.";
            case Step.Failed: return "Still not right. Try the replug again.";
        }
        return null;
    }
}

// Brand fonts built into the app: VCR OSD Mono for labels and readouts, Saira for messages.
static class Fonts
{
    static readonly PrivateFontCollection all = new PrivateFontCollection();
    public static readonly FontFamily Header = Load("VCR_OSD_MONO.ttf", "VCR OSD Mono");
    public static readonly FontFamily Body = Load("Saira-Regular.ttf", "Saira");

    static FontFamily Load(string file, string name)
    {
        try
        {
            using (Stream s = typeof(Fonts).Assembly.GetManifestResourceStream(file))
            {
                var data = new byte[s.Length];
                s.Read(data, 0, data.Length);
                // Windows reads this memory for as long as the font is in use, so it is never freed.
                IntPtr p = Marshal.AllocCoTaskMem(data.Length);
                Marshal.Copy(data, 0, p, data.Length);
                all.AddMemoryFont(p, data.Length);
            }
            return all.Families.First(f => f.Name == name);
        }
        catch (Exception) { return new FontFamily("Verdana"); }
    }
}

class MainForm : Form
{
    static readonly Color Bg = ColorTranslator.FromHtml("#1A242D");
    static readonly Color Panel = ColorTranslator.FromHtml("#283845");
    static readonly Color Module = ColorTranslator.FromHtml("#384E60");
    static readonly Color Muted = ColorTranslator.FromHtml("#A5B0B7");
    static readonly Color Good = ColorTranslator.FromHtml("#61CE70");
    static readonly Color Warn = ColorTranslator.FromHtml("#FF4F00");

    readonly Label plug, charge, throttle, speed, message;
    readonly Button force, replug;
    readonly string blocker;
    readonly bool? installedOverride;
    Logic.Force state = Logic.Force.Waiting;
    DateTime forcedAt = DateTime.MinValue;
    readonly List<double> cpu = new List<double>();
    readonly Guide guide = new Guide();
    volatile bool closing;
    Reading last = new Reading();
    double throttled;

    public MainForm(bool live, string demo)
    {
        blocker = demo == "amd" ? Logic.Blocker("AuthenticAMD", "", false) : demo != null ? null : FindBlocker();
        if (demo != null) installedOverride = demo != "missing";
        Text = "Windows Laptop Charge Diagnostic";
        BackColor = Bg;
        ForeColor = Color.White;
        Font = new Font(Fonts.Body, 11f);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(480, 484);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        plug = Row("Charger", 16);
        charge = Row("Battery", 76);
        throttle = Row("CPU Throttled To", 136);
        speed = Row("CPU Speed Now", 196);

        force = MakeButton("Remove Throttling", 264);
        force.Click += delegate { OnForce(); };
        SetForce(Logic.ForceState(blocker, Installed(), 0));
        replug = MakeButton("Replug Guide", 324);
        replug.Click += delegate { OnReplug(); };

        message = new Label();
        message.UseCompatibleTextRendering = true;
        message.SetBounds(16, 384, 448, 92);
        message.ForeColor = Muted;
        message.TextAlign = ContentAlignment.MiddleCenter;
        message.Text = "Reading...";
        Controls.Add(message);

        // Fonts follow the screen's scaling by themselves. The layout has to be scaled to match.
        using (Graphics g = CreateGraphics()) Scale(new SizeF(g.DpiX / 96f, g.DpiY / 96f));

        if (live) Shown += delegate { var t = new Thread(Poll); t.IsBackground = true; t.Start(); };
        FormClosing += delegate { closing = true; };
    }

    Button MakeButton(string text, int y)
    {
        var b = new Button();
        b.Text = text;
        b.SetBounds(16, y, 448, 52);
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = Module;
        b.Font = new Font(Fonts.Header, 13f);
        b.UseCompatibleTextRendering = true;
        // Windows draws disabled text almost black, which cannot be read on this background.
        b.Paint += delegate(object o, PaintEventArgs e)
        {
            if (b.Enabled) return;
            e.Graphics.Clear(b.BackColor);
            using (var brush = new SolidBrush(Muted))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                e.Graphics.DrawString(b.Text, b.Font, brush, b.ClientRectangle, center);
        };
        Controls.Add(b);
        return b;
    }

    void SetForce(Logic.Force f)
    {
        state = f;
        force.Text = f == Logic.Force.Disabled ? "ThrottleStop Unavailable"
            : f == Logic.Force.GetTool ? "Get ThrottleStop" : "Remove Throttling";
        force.Enabled = f == Logic.Force.GetTool || f == Logic.Force.Ready;
        force.BackColor = f == Logic.Force.Ready ? Warn : force.Enabled ? Module : Panel;
    }

    static string ToolPath()
    {
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ThrottleStop", "ThrottleStop.exe");
    }

    bool Installed() { return installedOverride ?? File.Exists(ToolPath()); }

    static string FindBlocker()
    {
        const string key = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0";
        bool integrity = false;
        try
        {
            using (var q = new ManagementObjectSearcher("root\\Microsoft\\Windows\\DeviceGuard",
                "SELECT SecurityServicesRunning FROM Win32_DeviceGuard"))
            using (var results = q.Get())
                foreach (ManagementObject o in results)
                {
                    // Service 2 is Memory Integrity.
                    var running = o["SecurityServicesRunning"] as uint[];
                    integrity |= running != null && running.Contains(2u);
                }
        }
        catch (ManagementException) { }  // Older Windows versions do not have this class.
        return Logic.Blocker(Microsoft.Win32.Registry.GetValue(key, "VendorIdentifier", "") as string,
            Microsoft.Win32.Registry.GetValue(key, "Identifier", "") as string, integrity);
    }

    Label Row(string title, int y)
    {
        var box = new System.Windows.Forms.Panel();
        box.SetBounds(16, y, 448, 52);
        box.BackColor = Panel;
        var name = new Label();
        name.Text = title;
        name.ForeColor = Muted;
        name.SetBounds(12, 0, 170, 52);
        name.TextAlign = ContentAlignment.MiddleLeft;
        name.Font = new Font(Fonts.Header, 11f);
        name.UseCompatibleTextRendering = true;
        var value = new Label();
        value.Text = "...";
        value.SetBounds(182, 0, 254, 52);
        value.TextAlign = ContentAlignment.MiddleRight;
        value.Font = new Font(Fonts.Header, 11f);
        value.UseCompatibleTextRendering = true;
        box.Controls.Add(name);
        box.Controls.Add(value);
        Controls.Add(box);
        return value;
    }

    void Poll()
    {
        PerformanceCounter pc = null;
        while (!closing)
        {
            var r = new Reading();
            try
            {
                if (pc == null)
                {
                    pc = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total");
                    pc.NextValue();
                    Thread.Sleep(1000);
                }
                r.Cpu = pc.NextValue();
            }
            catch (Exception) { pc = null; r.Cpu = -1; }
            try
            {
                using (var q = new ManagementObjectSearcher("root\\wmi", "SELECT PowerOnline, Charging, ChargeRate FROM BatteryStatus"))
                using (var results = q.Get())
                    foreach (ManagementObject o in results)
                    {
                        // Some laptops have two batteries.
                        r.Known = true;
                        r.Plugged |= (bool)o["PowerOnline"];
                        r.Charging |= (bool)o["Charging"];
                    }
                r.Percent = (int)Math.Round(SystemInformation.PowerStatus.BatteryLifePercent * 100);
            }
            catch (Exception) { r.Known = false; }
            try { if (!closing) BeginInvoke((Action)(() => Apply(r, DateTime.Now))); }
            catch (InvalidOperationException) { return; }
            Thread.Sleep(1000);
        }
    }

    public void Apply(Reading r, DateTime now)
    {
        // A plug change starts the flat-reading check over.
        if (r.Known && last.Known && r.Plugged != last.Plugged) cpu.Clear();
        last = r;
        cpu.Add(r.Cpu);
        if (cpu.Count > 60) cpu.RemoveAt(0);
        throttled = Logic.ThrottledTo(cpu);

        if (!r.Known) { Set(plug, "Cannot Read", Warn); Set(charge, "Cannot Read", Warn); }
        else
        {
            Set(plug, r.Plugged ? "Plugged In" : "Unplugged", r.Plugged ? Good : Muted);
            if (r.Charging) Set(charge, r.Percent + "%, Charging", Good);
            else if (Logic.ChargeFault(r)) Set(charge, r.Percent + "%, Not Charging", Warn);
            else if (r.Plugged) Set(charge, r.Percent + "%, Full", Good);
            else Set(charge, r.Percent + "%, On Battery", Muted);
        }

        if (r.Cpu < 0) { Set(throttle, "Cannot Read", Warn); Set(speed, "Cannot Read", Warn); }
        else
        {
            if (cpu.Count < Logic.Window) Set(throttle, "Checking...", Muted);
            else if (throttled > 0) Set(throttle, throttled.ToString("0") + "%", Warn);
            else Set(throttle, "Not Throttled", Good);
            Set(speed, r.Cpu.ToString("0") + "%", Color.White);
        }

        string step = r.Known ? guide.Update(r, throttled, now) : null;
        replug.Text = guide.Running ? "Cancel" : "Replug Guide";
        var next = Logic.ForceState(blocker, Installed(), throttled);
        SetForce(guide.Running && next == Logic.Force.Ready ? Logic.Force.Waiting : next);

        double waited = (now - forcedAt).TotalSeconds;
        if (step != null) message.Text = step;
        else if (waited < 60 && throttled <= 0 && waited > 8) message.Text = "The throttling is gone. Restart Windows to undo the change.";
        else if (waited < 60) message.Text = "ThrottleStop is open. Uncheck BD PROCHOT there if it is checked, then press Save.";
        else if (throttled > 0) message.Text = "Throttled. Try the Replug Guide first.";
        else if (Logic.ChargeFault(r)) message.Text = "Plugged in but not charging. Try the Replug Guide.";
        else if (cpu.Count >= Logic.Window) message.Text = "Everything looks normal.";
        else return;
        if (blocker != null && step == null) message.Text += "\nThrottleStop Unavailable: " + blocker;
    }

    void OnReplug()
    {
        if (guide.Running) { guide.Cancel(); message.Text = "Canceled."; return; }
        if (!last.Known) { message.Text = "Cannot read the battery on this computer."; return; }
        if (!last.Plugged) { guide.Cancel(); message.Text = "The charger is unplugged. Plug it in first."; return; }
        forcedAt = DateTime.MinValue;
        guide.Start(DateTime.Now);
        Apply(last, DateTime.Now);
    }

    public const string Page = "https://www.techpowerup.com/download/techpowerup-throttlestop/";
    public const string Question =
        "Are you sure you want to force the throttling off?\n\n" +
        "This starts ThrottleStop, which can tell the processor to ignore BD PROCHOT, a slowdown signal from the laptop. " +
        "That signal can be a real overheating or power warning.\n\n" +
        "ThrottleStop's driver also has a known security flaw (CVE-2025-7771) that malware has used. " +
        "It will not make the battery charge.\n\n" +
        "Save your work first. Restarting Windows undoes the change.";

    void OnForce()
    {
        string exe = ToolPath();
        if (state == Logic.Force.GetTool)
        {
            if (MessageBox.Show(this, "This laptop looks compatible. The only thing missing is ThrottleStop, a free tool from TechPowerUp.\n\n" +
                "Its driver has a known security flaw (CVE-2025-7771) that malware has used, so get it only if the Replug Guide does not help.\n\n" +
                "After downloading, put ThrottleStop.exe in this folder:\n" + Path.GetDirectoryName(exe) +
                "\n\nOpen the download page?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes) Process.Start(Page);
            return;
        }
        if (state != Logic.Force.Ready) return;
        if (MessageBox.Show(this, Question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            if (Process.GetProcessesByName("ThrottleStop").Length == 0)
            {
                var start = new ProcessStartInfo(exe);
                start.WorkingDirectory = Path.GetDirectoryName(exe);
                start.UseShellExecute = true;
                start.Verb = "runas";
                Process.Start(start);
            }
            forcedAt = DateTime.Now;
        }
        catch (Win32Exception e)
        {
            // 1223: the administrator prompt was declined.
            MessageBox.Show(this, e.NativeErrorCode == 1223 ? "Canceled. Nothing was changed."
                : "ThrottleStop did not start: " + e.Message, Text);
        }
    }

    static void Set(Label l, string text, Color c) { l.Text = text; l.ForeColor = c; }
}

static class Program
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 1 && args[0] == "--selftest") return SelfTest(args[1]);
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length > 1 && args[0] == "--shot") { Shot(args[1], args.Length > 2 ? args[2] : null); return 0; }
        if (args.Length > 0 && args[0] == "--demo")
        {
            var f = new MainForm(false, args.Length > 1 ? args[1] : "");
            f.Shown += delegate { Simulate(f); };
            Application.Run(f);
            return 0;
        }
        bool first;
        using (var m = new Mutex(true, "GCB.WindowsLaptopChargeDiagnostic", out first))
        {
            if (!first) { MessageBox.Show("Windows Laptop Charge Diagnostic is already open."); return 0; }
            Application.Run(new MainForm(true, null));
        }
        return 0;
    }

    static void Simulate(MainForm f)
    {
        for (int i = 0; i < Logic.Window; i++)
            f.Apply(new Reading { Known = true, Plugged = true, Percent = 49, Cpu = 30.0 }, DateTime.Now);
    }

    static void Shot(string path, string demo)
    {
        using (var f = new MainForm(demo == null, demo))
        {
            f.Show();
            if (demo != null) Simulate(f);
            DateTime end = DateTime.Now.AddSeconds(demo != null ? 1 : 20);
            while (DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(50); }
            using (var b = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                b.Save(path, ImageFormat.Png);
            }
        }
    }

    static int SelfTest(string path)
    {
        var log = new StringBuilder();
        int bad = 0;
        Action<string, bool> check = (n, ok) => { log.AppendLine((ok ? "PASS " : "FAIL ") + n); if (!ok) bad++; };

        // Real readings from 2026-12-25.
        check("clamp reads 30", Math.Round(Logic.ThrottledTo(new[] { 30.0, 30.0, 30.0, 29.998, 30.005, 30.0 })) == 30);
        check("light load is not a clamp", Logic.ThrottledTo(new[] { 34.7, 33.3, 34.3, 37.6, 38.5, 43.0 }) == 0);
        check("full speed is not a clamp", Logic.ThrottledTo(new[] { 99.5, 99.5, 99.5, 99.5, 99.5, 99.5 }) == 0);
        check("too few samples", Logic.ThrottledTo(new[] { 30.0, 30.0 }) == 0);
        check("read errors are not a clamp", Logic.ThrottledTo(new[] { -1.0, -1, -1, -1, -1, -1 }) == 0);
        string i7 = Logic.Blocker("GenuineIntel", "Intel64 Family 6 Model 94 Stepping 3", false);
        string ryzen = Logic.Blocker("AuthenticAMD", "AMD64 Family 23 Model 104 Stepping 1", false);
        check("6th gen Intel is compatible", i7 == null);
        check("11th gen Intel is compatible", Logic.Blocker("GenuineIntel", "Intel64 Family 6 Model 140 Stepping 1", false) == null);
        check("12th gen Intel is blocked", Logic.Blocker("GenuineIntel", "Intel64 Family 6 Model 154 Stepping 3", false) != null);
        check("Ryzen is blocked", ryzen != null);
        check("unreadable processor is blocked", Logic.Blocker("GenuineIntel", null, false) != null);
        check("Memory Integrity is blocked", Logic.Blocker("GenuineIntel", "Intel64 Family 6 Model 94 Stepping 3", true) != null);
        check("blocked never points to the tool", Logic.ForceState(ryzen, false, 30) == Logic.Force.Disabled);
        check("blocked stays off with the tool", Logic.ForceState(ryzen, true, 30) == Logic.Force.Disabled);
        check("compatible without the tool points to it", Logic.ForceState(i7, false, 0) == Logic.Force.GetTool);
        check("off when not throttled", Logic.ForceState(i7, true, 0) == Logic.Force.Waiting);
        check("on when throttled", Logic.ForceState(i7, true, 30) == Logic.Force.Ready);
        check("full battery is not a fault", !Logic.ChargeFault(new Reading { Known = true, Plugged = true, Percent = 100 }));

        var t = new DateTime(2026, 1, 1);
        var on = new Reading { Known = true, Plugged = true, Charging = true, Percent = 50 };
        var dead = new Reading { Known = true, Plugged = true, Percent = 50 };
        var off = new Reading { Known = true, Percent = 50 };
        var g = new Guide();
        g.Start(t); g.Update(off, 0, t.AddSeconds(1)); g.Update(off, 0, t.AddSeconds(7));
        g.Update(on, 0, t.AddSeconds(9)); g.Update(on, 0, t.AddSeconds(16));
        check("does not call it early", g.State == Guide.Step.Check);
        g.Update(on, 0, t.AddSeconds(30));
        check("good replug is fixed", g.State == Guide.Step.Fixed);
        g.Start(t); g.Update(off, 0, t.AddSeconds(1)); g.Update(off, 0, t.AddSeconds(7));
        g.Update(on, 0, t.AddSeconds(9)); g.Update(dead, 30, t.AddSeconds(30));
        check("false start is failed", g.State == Guide.Step.Failed);
        g.Start(t); g.Update(off, 0, t.AddSeconds(1)); g.Update(on, 0, t.AddSeconds(3));
        check("replugged too soon starts over", g.State == Guide.Step.Unplug);
        File.WriteAllText(path, log.ToString());
        return bad;
    }
}
