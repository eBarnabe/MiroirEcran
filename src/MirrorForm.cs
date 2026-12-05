// La fenêtre de recopie : plein écran sur l'écran de recopie, sans bord, au premier plan,
// traversée par les clics. Elle contient une fenêtre « Magnifier » (loupe Windows) qui
// affiche l'écran source, mis à l'échelle par la carte graphique.

using System;
using System.Drawing;
using System.Windows.Forms;

namespace MiroirEcran
{
    internal class MirrorForm : Form
    {
        readonly Rectangle src;
        readonly Rectangle dst;
        readonly bool keepRatio;
        readonly bool showCursor;
        readonly bool clip;
        IntPtr hwndMag = IntPtr.Zero;
        readonly Timer timer;

        public bool Failed;

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW
                           | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST;
                return p;
            }
        }

        public MirrorForm(Rectangle src, Rectangle dst, bool keepRatio, bool showCursor, bool clip)
        {
            this.src = src;
            this.dst = dst;
            this.keepRatio = keepRatio;
            this.showCursor = showCursor;
            this.clip = clip;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.Black;
            Text = "Miroir d'écran";
            Bounds = dst;
            timer = new Timer { Interval = 15 };
            timer.Tick += OnTick;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetLayeredWindowAttributes(Handle, 0, 255, Native.LWA_ALPHA);

            // Échelle et position de l'image (centrée, avec bandes noires si on garde les proportions).
            float echelleX = (float)dst.Width / src.Width;
            float echelleY = (float)dst.Height / src.Height;
            int x = 0, y = 0, largeur = dst.Width, hauteur = dst.Height;
            if (keepRatio)
            {
                float echelle = Math.Min(echelleX, echelleY);
                echelleX = echelleY = echelle;
                largeur = (int)Math.Round(src.Width * echelle);
                hauteur = (int)Math.Round(src.Height * echelle);
                x = (dst.Width - largeur) / 2;
                y = (dst.Height - hauteur) / 2;
            }

            int style = Native.WS_CHILD | Native.WS_VISIBLE | (showCursor ? Native.MS_SHOWMAGNIFIEDCURSOR : 0);
            hwndMag = Native.CreateWindowEx(0, "Magnifier", "MiroirMag", style, x, y, largeur, hauteur,
                Handle, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
            if (hwndMag == IntPtr.Zero)
            {
                Failed = true;
                return;
            }
            var t = new MAGTRANSFORM { v = new float[9] };
            t.v[0] = echelleX;
            t.v[4] = echelleY;
            t.v[8] = 1f;
            Native.MagSetWindowTransform(hwndMag, ref t);
            Native.MagSetWindowSource(hwndMag, new RECT(src));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, dst.X, dst.Y, dst.Width, dst.Height, Native.SWP_NOACTIVATE);
            timer.Start();
        }

        // Environ 60 images par seconde : la loupe redessine l'écran source.
        void OnTick(object sender, EventArgs e)
        {
            if (hwndMag == IntPtr.Zero) return;
            Native.MagSetWindowSource(hwndMag, new RECT(src));
            Native.InvalidateRect(hwndMag, IntPtr.Zero, true);
            if (clip)
            {
                RECT r = new RECT(src);
                Native.ClipCursor(ref r);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            timer.Dispose();
            if (clip) Native.ClipCursor(IntPtr.Zero);
            if (hwndMag != IntPtr.Zero)
            {
                Native.DestroyWindow(hwndMag);
                hwndMag = IntPtr.Zero;
            }
            base.OnFormClosed(e);
        }
    }
}
