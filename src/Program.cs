// Miroir d'écran : dupliquer l'écran sur un vidéoprojecteur ou un 2e écran,
// en gardant la résolution native de chacun.
//
// Argument « /tray » : démarrer réduit dans la zone de notification (lancement avec Windows).
// Une seule instance : en lancer une deuxième rouvre la fenêtre de la première.

using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Miroir d'écran")]
[assembly: AssemblyProduct("Miroir d'écran")]
[assembly: AssemblyVersion("1.3.0.0")]

namespace MiroirEcran
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool dpiOk = false;
            try { dpiOk = Native.SetProcessDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); }
            catch (EntryPointNotFoundException) { } // avant Windows 10 1703
            if (!dpiOk)
            {
                try { Native.SetProcessDPIAware(); } catch { }
            }

            if (!Native.MagInitialize())
            {
                MessageBox.Show("Impossible d'initialiser l'API Magnification de Windows.", "Miroir d'écran",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            bool tray = false;
            foreach (string a in args)
                if (a.ToLowerInvariant() == "/tray") tray = true;

            Diag.Log("démarrage de Miroir d'écran " + Assembly.GetExecutingAssembly().GetName().Version
                + " sur " + Environment.OSVersion.VersionString + (tray ? " (réduit près de l'horloge)" : ""));

            bool premiere;
            using (Mutex instance = new Mutex(true, "Local\\MiroirEcran_Instance", out premiere))
            {
                if (!premiere)
                {
                    if (!tray) Native.PostMessage(Native.HWND_BROADCAST, MainForm.WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
                    Native.MagUninitialize();
                    return;
                }
                Run(tray);
                GC.KeepAlive(instance);
            }
            Native.MagUninitialize();
        }

        static void Run(bool tray)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(tray));
        }
    }
}
