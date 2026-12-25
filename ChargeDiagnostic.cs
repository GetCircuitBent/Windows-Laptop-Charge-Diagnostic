// Intel Laptop Charge Diagnostic: live plug, charging and CPU throttle status.
// Copyright (C) 2026 Get Circuit Bent LLC. Licensed under the GNU General Public License v3.0.
// The app itself changes no settings and loads no drivers. Remove Throttling starts a
// separate copy of ThrottleStop, only after the user confirms.
// Build with build.ps1. "--selftest <file>" checks the logic. "--shot <png> [demo]" renders the window.
// "--demo" opens the window with a simulated throttle.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Management;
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

    // Only offer to force the throttle off when there is one, on a processor ThrottleStop supports.
    public static bool CanForce(double throttled, bool intel) { return throttled > 0 && intel; }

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
            case Step.Check: return "Hands off. Checking for " + Math.Max(1, (int)Math.Ceiling(20 - secs)) + " more seconds...";
            case Step.Fixed: return "It worked. The throttling is gone.";
            case Step.Failed: return "Still not right. Try the replug again.";
        }
        return null;
    }
}

class MainForm : Form
{
    static readonly Color Bg = ColorTranslator.FromHtml("#1A242D");
    static readonly Color Panel = ColorTranslator.FromHtml("#283845");
    static readonly Color Muted = ColorTranslator.FromHtml("#A5B0B7");
    static readonly Color Good = ColorTranslator.FromHtml("#61CE70");
    static readonly Color Warn = ColorTranslator.FromHtml("#FF4F00");
    static readonly Color Green = ColorTranslator.FromHtml("#179E19");

    readonly Label plug, charge, throttle, speed, message;
    readonly Button force, replug;
    readonly bool intel = IsIntel();
    DateTime forcedAt = DateTime.MinValue;
    readonly List<double> cpu = new List<double>();
    readonly Guide guide = new Guide();
    volatile bool closing;
    Reading last = new Reading();
    double throttled;

    public MainForm(bool live)
    {
        string face = FontFamily.Families.Any(f => f.Name == "Saira") ? "Saira" : "Verdana";
        Text = "Intel Laptop Charge Diagnostic";
        BackColor = Bg;
        ForeColor = Color.White;
        Font = new Font(face, 11f);
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(480, 460);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        plug = Row("Charger", 16);
        charge = Row("Battery", 76);
        throttle = Row("CPU Throttled To", 136);
        speed = Row("CPU Speed Now", 196);

        force = MakeButton("Remove Throttling", 264, face);
        force.Click += delegate { OnForce(); };
        SetForce(false);
        replug = MakeButton("Replug Guide", 324, face);
        replug.Click += delegate { OnReplug(); };

        message = new Label();
        message.SetBounds(16, 384, 448, 68);
        message.ForeColor = Muted;
        message.TextAlign = ContentAlignment.MiddleCenter;
        message.Text = "Reading...";
        Controls.Add(message);

        // Fonts follow the screen's scaling by themselves. The layout has to be scaled to match.
        using (Graphics g = CreateGraphics()) Scale(new SizeF(g.DpiX / 96f, g.DpiY / 96f));

        if (live) Shown += delegate { var t = new Thread(Poll); t.IsBackground = true; t.Start(); };
        FormClosing += delegate { closing = true; };
    }

    Button MakeButton(string text, int y, string face)
    {
        var b = new Button();
        b.Text = text;
        b.SetBounds(16, y, 448, 52);
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = Panel;
        b.Font = new Font(face, 13f, FontStyle.Bold);
        // Windows draws disabled text almost black, which cannot be read on this background.
        b.Paint += delegate(object o, PaintEventArgs e)
        {
            if (b.Enabled) return;
            e.Graphics.Clear(b.BackColor);
            TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, Color.FromArgb(110, 125, 135),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
        Controls.Add(b);
        return b;
    }

    void SetForce(bool on)
    {
        force.Enabled = on;
        force.BackColor = on ? Warn : Panel;
    }

    static bool IsIntel()
    {
        object v = Microsoft.Win32.Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "VendorIdentifier", "");
        return (v as string) == "GenuineIntel";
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
        var value = new Label();
        value.Text = "...";
        value.SetBounds(182, 0, 254, 52);
        value.TextAlign = ContentAlignment.MiddleRight;
        value.Font = new Font(Font, FontStyle.Bold);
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
        SetForce(Logic.CanForce(throttled, intel) && !guide.Running);

        double waited = (now - forcedAt).TotalSeconds;
        if (step != null) message.Text = step;
        else if (waited < 60 && throttled <= 0 && waited > 8) message.Text = "The throttling is gone. Restart Windows to undo the change.";
        else if (waited < 60) message.Text = "ThrottleStop is open. Uncheck BD PROCHOT there if it is checked, then press Save.";
        else if (throttled > 0) message.Text = intel
            ? "Throttled. Try the Replug Guide first."
            : "Throttled. Try the Replug Guide. ThrottleStop supports Intel processors only.";
        else if (Logic.ChargeFault(r)) message.Text = "Plugged in but not charging. Try the Replug Guide.";
        else if (cpu.Count >= Logic.Window) message.Text = "Everything looks normal.";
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
        string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ThrottleStop", "ThrottleStop.exe");
        if (!File.Exists(exe))
        {
            if (MessageBox.Show(this, "ThrottleStop is not set up yet. Put ThrottleStop.exe in this folder:\n\n" +
                Path.GetDirectoryName(exe) + "\n\nOpen its download page now?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Process.Start(Page);
            return;
        }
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
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 1 && args[0] == "--selftest") return SelfTest(args[1]);
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length > 1 && args[0] == "--shot") { Shot(args[1], args.Length > 2); return 0; }
        if (args.Length > 0 && args[0] == "--demo")
        {
            var f = new MainForm(false);
            f.Shown += delegate { Simulate(f); };
            Application.Run(f);
            return 0;
        }
        bool first;
        using (var m = new Mutex(true, "GCB.IntelLaptopChargeDiagnostic", out first))
        {
            if (!first) { MessageBox.Show("Intel Laptop Charge Diagnostic is already open."); return 0; }
            Application.Run(new MainForm(true));
        }
        return 0;
    }

    static void Simulate(MainForm f)
    {
        for (int i = 0; i < Logic.Window; i++)
            f.Apply(new Reading { Known = true, Plugged = true, Percent = 49, Cpu = 30.0 }, DateTime.Now);
    }

    static void Shot(string path, bool demo)
    {
        using (var f = new MainForm(!demo))
        {
            f.Show();
            if (demo) Simulate(f);
            DateTime end = DateTime.Now.AddSeconds(demo ? 1 : 20);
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
        check("button off when not throttled", !Logic.CanForce(0, true));
        check("button on when throttled", Logic.CanForce(30, true));
        check("button off without an Intel processor", !Logic.CanForce(30, false));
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
