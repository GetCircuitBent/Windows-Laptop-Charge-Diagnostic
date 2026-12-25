// Shared by the app and its installer.
// Copyright (C) 2026 Get Circuit Bent LLC. Licensed under the GNU General Public License v3.0.
using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("Windows Laptop Charge Diagnostic")]
[assembly: AssemblyProduct("Windows Laptop Charge Diagnostic")]
[assembly: AssemblyCompany("Get Circuit Bent LLC")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Get Circuit Bent LLC")]
[assembly: AssemblyVersion(Product.Version)]

static class Product
{
    public const string Name = "Windows Laptop Charge Diagnostic";
    public const string Version = "0.1.0";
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
