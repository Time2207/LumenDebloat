using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("Lumen Debloat")]
[assembly: AssemblyProduct("Lumen Debloat")]
[assembly: AssemblyDescription("A clean, reversible debloat and tuning tool for Windows 10 and Windows 11.")]
[assembly: AssemblyCompany("Lumen")]
[assembly: AssemblyCopyright("Copyright © 2026 Lumen")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: ComVisible(false)]

namespace Lumen
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool noElevate = false;
            string page = "overview";
            foreach (string raw in args)
            {
                string a = (raw ?? "").Trim();
                if (string.Equals(a, "--no-elevate", StringComparison.OrdinalIgnoreCase)) noElevate = true;
                else if (a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase)) page = a.Substring("--page=".Length).Trim();
            }

            if (!Elevation.IsAdministrator() && !noElevate)
            {
                string forward = "--page=" + page;
                if (noElevate) forward += " --no-elevate";
                if (TryRelaunchElevated(forward)) return;
            }

            Ui.Init();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(page));
        }

        public static bool TryRelaunchElevated(string extraArgs)
        {
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(exe)) return false;
                ProcessStartInfo psi = new ProcessStartInfo(exe);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.Arguments = extraArgs ?? "";
                psi.WorkingDirectory = System.IO.Path.GetDirectoryName(exe) ?? "";
                Process p = Process.Start(psi);
                return p != null;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }
}
