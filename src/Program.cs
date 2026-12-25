using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Lumen Debloat")]
[assembly: AssemblyProduct("Lumen Debloat")]
[assembly: AssemblyDescription("A clean, reversible debloat and tuning tool for Windows 10 and Windows 11.")]
[assembly: AssemblyCompany("Lumen")]
[assembly: AssemblyCopyright("Copyright © 2026 Lumen")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
[assembly: ComVisible(false)]

namespace Lumen
{
    internal static class Program
    {
        private static int _crashReporting;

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

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { ReportCrash(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { ReportCrash(e.ExceptionObject as Exception); };

            Ui.Init();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(page));
        }

        private static void ReportCrash(Exception ex)
        {
            if (ex == null) return;
            if (Interlocked.Exchange(ref _crashReporting, 1) == 1) return;
            try
            {
                try { ActivityLog.Write("ERROR", "Unexpected error: " + ex.GetType().Name + ": " + ex.Message); } catch { }
                string message = "Lumen hit an unexpected error but stayed open. Your selection is saved.\n\n" + ex.Message +
                    "\n\nDetails were written to the activity log on the Backup & restore page.";
                Form owner = null;
                foreach (Form f in Application.OpenForms)
                {
                    if (f != null && f.Visible && f.IsHandleCreated && !f.IsDisposed) { owner = f; break; }
                }
                if (owner != null)
                {
                    Form target = owner;
                    try
                    {
                        target.BeginInvoke((MethodInvoker)delegate
                        {
                            try
                            {
                                if (!target.IsDisposed) MessageDialog.Tell(target, "Something went wrong", message, DialogTone.Danger);
                            }
                            catch { }
                        });
                    }
                    catch
                    {
                        MessageBox.Show(message, "Lumen Debloat", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
                else
                {
                    MessageBox.Show(message, "Lumen Debloat", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _crashReporting, 0);
            }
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
