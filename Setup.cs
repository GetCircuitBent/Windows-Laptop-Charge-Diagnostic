// Installer and uninstaller for Windows Laptop Charge Diagnostic.
// Copyright (C) 2026 Get Circuit Bent LLC. Licensed under the GNU General Public License v3.0.
// Installs for the current user only, so it never asks for administrator approval.
// Switches: "--silent" installs without a window, "--desktop" adds a desktop shortcut in silent mode,
// "--dir <folder>" installs somewhere else, "--uninstall" removes the app, "--shot <png>" renders the window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Installer
{
    public const string App = "ChargeDiagnostic.exe";
    const string Remover = "Uninstall.exe";
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GCB.WindowsLaptopChargeDiagnostic";
    static readonly string[] Payload = { App, "LICENSE.txt", "Saira-OFL.txt" };

    public static string DefaultDir()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", Product.Name);
    }

    static string Link(Environment.SpecialFolder folder)
    {
        return Path.Combine(Environment.GetFolderPath(folder), Product.Name + ".lnk");
    }

    public static bool Running(string dir)
    {
        string exe = Path.Combine(dir, App);
        if (!File.Exists(exe)) return false;
        try { using (File.Open(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false; }
        catch (IOException) { return true; }
    }

    public static void Install(string dir, bool desktop)
    {
        Directory.CreateDirectory(dir);
        foreach (string name in Payload)
            using (Stream from = typeof(Installer).Assembly.GetManifestResourceStream(name))
            using (Stream to = File.Create(Path.Combine(dir, name)))
                from.CopyTo(to);
        string self = Application.ExecutablePath, remover = Path.Combine(dir, Remover);
        if (!string.Equals(self, remover, StringComparison.OrdinalIgnoreCase)) File.Copy(self, remover, true);

        string exe = Path.Combine(dir, App);
        Shortcut(Link(Environment.SpecialFolder.Programs), exe);
        if (desktop) Shortcut(Link(Environment.SpecialFolder.DesktopDirectory), exe);

        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
        {
            k.SetValue("DisplayName", Product.Name);
            k.SetValue("DisplayVersion", Product.Version);
            k.SetValue("Publisher", "Get Circuit Bent LLC");
            k.SetValue("DisplayIcon", exe);
            k.SetValue("InstallLocation", dir);
            k.SetValue("UninstallString", "\"" + remover + "\" --uninstall");
            k.SetValue("QuietUninstallString", "\"" + remover + "\" --uninstall --silent");
            k.SetValue("EstimatedSize", (int)(Payload.Sum(n => new FileInfo(Path.Combine(dir, n)).Length) / 1024), RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }

    static void Shortcut(string path, string target)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link = shell.CreateShortcut(path);
        link.TargetPath = target;
        link.WorkingDirectory = Path.GetDirectoryName(target);
        link.Description = "Charger, battery, and CPU throttle status";
        link.Save();
    }

    // Removes only what Install added. Returns false when other files, such as ThrottleStop, were left in the folder.
    public static bool Uninstall(string dir)
    {
        string exe = Path.Combine(dir, App);
        foreach (var f in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory })
            if (File.Exists(Link(f)) && PointsTo(Link(f), exe)) File.Delete(Link(f));
        foreach (string name in Payload) File.Delete(Path.Combine(dir, name));
        Registry.CurrentUser.DeleteSubKeyTree(Key, false);

        bool clean = !Directory.EnumerateFileSystemEntries(dir)
            .Any(f => !string.Equals(Path.GetFileName(f), Remover, StringComparison.OrdinalIgnoreCase));

        // A running program cannot delete itself, so a temporary copy does it once this one closes.
        string helper = Path.Combine(Path.GetTempPath(), "GCB-" + Guid.NewGuid().ToString("N") + ".exe");
        File.Copy(Application.ExecutablePath, helper);
        var start = new ProcessStartInfo(helper, "--finish \"" + dir + "\"");
        start.UseShellExecute = false;
        start.WorkingDirectory = Path.GetTempPath();
        Process.Start(start);
        return clean;
    }

    // Deletes the uninstaller itself, then the folder if nothing else is in it.
    public static void Finish(string dir)
    {
        string remover = Path.Combine(dir, Remover);
        for (int i = 0; i < 40 && File.Exists(remover); i++)
        {
            try { File.Delete(remover); }
            catch (IOException) { Thread.Sleep(250); }
            catch (UnauthorizedAccessException) { Thread.Sleep(250); }
        }
        try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); }
        catch (IOException) { }
    }

    static bool PointsTo(string path, string target)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        return string.Equals((string)shell.CreateShortcut(path).TargetPath, target, StringComparison.OrdinalIgnoreCase);
    }
}

class SetupForm : Form
{
    readonly string dir;
    readonly Label text;
    readonly CheckBox desktop;
    readonly Button go;
    bool done;

    public SetupForm(string dir)
    {
        this.dir = dir;
        Text = "Install " + Product.Name;
        BackColor = ColorTranslator.FromHtml("#1A242D");
        ForeColor = Color.White;
        Font = new Font(Fonts.Body, 11f);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(520, 300);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var title = new Label();
        title.Text = Product.Name;
        title.Font = new Font(Fonts.Header, 13f);
        title.UseCompatibleTextRendering = true;
        title.SetBounds(16, 16, 488, 32);
        Controls.Add(title);

        text = new Label();
        text.Text = "Shows what your charger, battery, and CPU are doing, and helps when a laptop is plugged in but slow or not charging.\n\n" +
            "Version " + Product.Version + ". Installs for your account only.";
        text.ForeColor = ColorTranslator.FromHtml("#A5B0B7");
        text.UseCompatibleTextRendering = true;
        text.SetBounds(16, 56, 488, 112);
        Controls.Add(text);

        desktop = new CheckBox();
        desktop.Text = "Add a desktop shortcut";
        desktop.Checked = true;
        desktop.UseCompatibleTextRendering = true;
        desktop.SetBounds(20, 176, 484, 32);
        Controls.Add(desktop);

        go = new Button();
        go.Text = "Install";
        go.Font = new Font(Fonts.Header, 13f);
        go.UseCompatibleTextRendering = true;
        go.FlatStyle = FlatStyle.Flat;
        go.FlatAppearance.BorderSize = 0;
        go.BackColor = ColorTranslator.FromHtml("#179E19");
        go.SetBounds(16, 228, 488, 52);
        go.Click += delegate { Go(); };
        Controls.Add(go);
        using (Graphics g = CreateGraphics()) Scale(new SizeF(g.DpiX / 96f, g.DpiY / 96f));
    }

    void Go()
    {
        if (done)
        {
            Process.Start(Path.Combine(dir, Installer.App));
            Close();
            return;
        }
        if (Installer.Running(dir)) { text.Text = "The app is open. Close it, then press Install again."; return; }
        try { Installer.Install(dir, desktop.Checked); }
        catch (Exception e) { text.Text = "The install did not finish: " + e.Message; return; }
        done = true;
        text.Text = "Installed. You can open it from the Start menu at any time.\n\nTo remove it later, use Apps in Windows Settings.";
        desktop.Visible = false;
        go.Text = "Open the App";
    }
}

static class SetupProgram
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool silent = args.Contains("--silent");
        int at = Array.IndexOf(args, "--dir");
        string dir = at >= 0 && at + 1 < args.Length ? Path.GetFullPath(args[at + 1]) : Installer.DefaultDir();

        if (args.Length == 2 && args[0] == "--finish") { Installer.Finish(args[1]); return 0; }
        if (args.Contains("--uninstall")) return Remove(Path.GetDirectoryName(Application.ExecutablePath), silent);
        if (args.Length > 1 && args[0] == "--shot") { Shot(args[1], dir); return 0; }
        if (!silent) { Application.Run(new SetupForm(dir)); return 0; }
        if (Installer.Running(dir)) return 2;
        try { Installer.Install(dir, args.Contains("--desktop")); return 0; }
        catch (Exception) { return 1; }
    }

    static int Remove(string dir, bool silent)
    {
        if (!silent && MessageBox.Show("Remove " + Product.Name + "?", Product.Name, MessageBoxButtons.YesNo,
            MessageBoxIcon.Question) != DialogResult.Yes) return 0;
        while (Installer.Running(dir))
            if (silent || MessageBox.Show("The app is open. Close it, then press Retry.", Product.Name,
                MessageBoxButtons.RetryCancel) != DialogResult.Retry) return 2;
        try
        {
            bool clean = Installer.Uninstall(dir);
            if (!silent) MessageBox.Show(clean ? "Removed." : "Removed. Files you added, such as ThrottleStop, are still in:\n\n" + dir, Product.Name);
            return 0;
        }
        catch (Exception e)
        {
            if (!silent) MessageBox.Show("The app was not fully removed: " + e.Message, Product.Name);
            return 1;
        }
    }

    static void Shot(string path, string dir)
    {
        using (var f = new SetupForm(dir))
        {
            f.Show();
            Application.DoEvents();
            using (var b = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                b.Save(path, ImageFormat.Png);
            }
        }
    }
}
