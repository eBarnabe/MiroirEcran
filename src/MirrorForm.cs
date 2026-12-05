// La fenêtre de recopie : plein écran sur l'écran de recopie, sans bord, au premier plan,
// traversée par les clics. Fond noir (bandes noires si on garde les proportions).
//
// L'image vient de la duplication du bureau de Windows (RecopieDxgi) : la carte graphique
// la réduit avec lissage dans une fenêtre posée sur celle-ci, et une petite fenêtre dessine
// le pointeur. Si cette méthode n'est pas disponible, la loupe Windows (« Magnifier »)
// est placée dans cette fenêtre et réduit elle-même l'image, sans lissage (version 1.2).
//
// Abandonné en cours de version 1.3 : vignette DWM d'une loupe 1:1 cachée sur l'écran
// source. Les captures d'écran la montraient bien, mais l'écran physique restait noir.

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
        RecopieDxgi dxgi;
        FenetreCurseur pointeur;
        IntPtr hwndMag = IntPtr.Zero;   // la loupe, si la duplication du bureau n'est pas disponible
        Rectangle zoneImage;            // où l'image est affichée, dans cette fenêtre
        readonly Timer timer;
        readonly Timer timerFenetres;
        readonly uint monProcessus = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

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
            timerFenetres = new Timer { Interval = 250 };
            timerFenetres.Tick += delegate { RapatrierFenetres(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetLayeredWindowAttributes(Handle, 0, 255, Native.LWA_ALPHA);

            // Zone de l'image (centrée, avec bandes noires si on garde les proportions).
            zoneImage = new Rectangle(0, 0, dst.Width, dst.Height);
            if (keepRatio)
            {
                float echelle = Math.Min((float)dst.Width / src.Width, (float)dst.Height / src.Height);
                int largeur = (int)Math.Round(src.Width * echelle);
                int hauteur = (int)Math.Round(src.Height * echelle);
                zoneImage = new Rectangle((dst.Width - largeur) / 2, (dst.Height - hauteur) / 2, largeur, hauteur);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, dst.X, dst.Y, dst.Width, dst.Height, Native.SWP_NOACTIVATE);
            Rectangle image = new Rectangle(dst.X + zoneImage.X, dst.Y + zoneImage.Y, zoneImage.Width, zoneImage.Height);
            dxgi = RecopieDxgi.Demarrer(this, src, image);
            if (dxgi != null)
            {
                Diag.Log("recopie par duplication du bureau : image " + image);
                if (showCursor)
                {
                    pointeur = new FenetreCurseur(src, image);
                    pointeur.Show(this);
                    pointeur.Actualiser();
                }
            }
            else
            {
                Diag.Log("recopie par la loupe (sans lissage)");
                AfficherParLoupe();
                if (Failed) return;
            }
            timer.Start();
            RapatrierFenetres();
            timerFenetres.Start();
        }

        // Secours : la loupe dans cette fenêtre, qui réduit elle-même (sans lissage).
        void AfficherParLoupe()
        {
            int style = Native.WS_CHILD | Native.WS_VISIBLE | (showCursor ? Native.MS_SHOWMAGNIFIEDCURSOR : 0);
            hwndMag = Native.CreateWindowEx(0, "Magnifier", "MiroirMag", style,
                zoneImage.X, zoneImage.Y, zoneImage.Width, zoneImage.Height,
                Handle, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
            if (hwndMag == IntPtr.Zero)
            {
                Failed = true;
                return;
            }
            var t = new MAGTRANSFORM { v = new float[9] };
            t.v[0] = (float)zoneImage.Width / src.Width;
            t.v[4] = (float)zoneImage.Height / src.Height;
            t.v[8] = 1f;
            Native.MagSetWindowTransform(hwndMag, ref t);
            Native.MagSetWindowSource(hwndMag, new RECT(src));
        }

        // L'écran de recopie est entièrement couvert par cette fenêtre : une application qui s'y
        // ouvre (beaucoup rouvrent là où on les a fermées) ou qu'on y envoie (Win + Maj + flèche)
        // ne serait visible nulle part. On la ramène sur l'écran source, à la même place en proportion.
        void RapatrierFenetres()
        {
            var aDeplacer = new System.Collections.Generic.List<IntPtr>();
            Native.EnumWindows((h, l) =>
            {
                if (ADeplacer(h)) aDeplacer.Add(h);
                return true;
            }, IntPtr.Zero);
            foreach (IntPtr h in aDeplacer) Deplacer(h);
        }

        bool ADeplacer(IntPtr h)
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return false;
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == monProcessus) return false;
            if ((Native.GetWindowLong(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOOLWINDOW) != 0) return false;
            int cachee;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out cachee, 4) == 0 && cachee != 0) return false;
            var classe = new System.Text.StringBuilder(64);
            Native.GetClassName(h, classe, classe.Capacity);
            switch (classe.ToString())
            {
                case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd": case "Progman": case "WorkerW": return false;
            }
            RECT r;
            if (!Native.GetWindowRect(h, out r) || r.Right <= r.Left || r.Bottom <= r.Top) return false;
            return dst.Contains((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
        }

        void Deplacer(IntPtr h)
        {
            Rectangle zone = Screen.FromRectangle(src).WorkingArea;
            bool agrandie = Native.IsZoomed(h);
            if (agrandie) Native.ShowWindow(h, Native.SW_RESTORE);

            RECT r;
            if (!Native.GetWindowRect(h, out r)) return;
            Rectangle f = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            Rectangle cible;
            if (f == dst)
            {
                cible = src; // plein écran (diaporama, vidéo…) : plein écran sur l'écran source
            }
            else
            {
                int largeur = Math.Min(f.Width, zone.Width);
                int hauteur = Math.Min(f.Height, zone.Height);
                int x = src.X + (int)((long)(f.X - dst.X) * src.Width / dst.Width);
                int y = src.Y + (int)((long)(f.Y - dst.Y) * src.Height / dst.Height);
                x = Math.Max(zone.Left, Math.Min(x, zone.Right - largeur));
                y = Math.Max(zone.Top, Math.Min(y, zone.Bottom - hauteur));
                cible = new Rectangle(x, y, largeur, hauteur);
            }
            Native.SetWindowPos(h, IntPtr.Zero, cible.X, cible.Y, cible.Width, cible.Height,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            if (agrandie) Native.ShowWindow(h, Native.SW_SHOWMAXIMIZED);
        }

        // Environ 60 fois par seconde : la loupe redessine l'écran source (ou le pointeur suit),
        // et la souris reste sur l'écran source.
        void OnTick(object sender, EventArgs e)
        {
            if (pointeur != null) pointeur.Actualiser();
            if (hwndMag != IntPtr.Zero)
            {
                Native.MagSetWindowSource(hwndMag, new RECT(src));
                Native.InvalidateRect(hwndMag, IntPtr.Zero, true);
            }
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
            timerFenetres.Stop();
            timerFenetres.Dispose();
            if (clip) Native.ClipCursor(IntPtr.Zero);
            if (dxgi != null)
            {
                dxgi.Dispose();
                dxgi = null;
            }
            if (pointeur != null)
            {
                pointeur.Close();
                pointeur.Dispose();
                pointeur = null;
            }
            if (hwndMag != IntPtr.Zero) Native.DestroyWindow(hwndMag);
            hwndMag = IntPtr.Zero;
            base.OnFormClosed(e);
        }
    }
}
