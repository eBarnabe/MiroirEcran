// Recopie par la « duplication du bureau » de Windows (DXGI), comme les logiciels
// d'enregistrement d'écran : Windows fournit l'image de l'écran source à la carte graphique,
// on la copie dans une chaîne d'échange (swap chain) de la taille de l'écran source,
// affichée dans une fenêtre de la taille de l'image recopiée : c'est la carte graphique
// qui réduit l'image, avec lissage.
// Le pointeur de la souris ne fait pas partie de l'image : une petite fenêtre le dessine.
//
// Appels COM « à la main » (table des méthodes) : pas de dépendance, et utilisables
// depuis le fil de recopie.

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MiroirEcran
{
    internal sealed class RecopieDxgi : IDisposable
    {
        // ── API ─────────────────────────────────────────────────────────────────

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DXGI_OUTPUT_DESC
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            public RECT DesktopCoordinates;
            public int AttachedToDesktop;
            public int Rotation;
            public IntPtr Monitor;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DXGI_OUTDUPL_FRAME_INFO
        {
            public long LastPresentTime;
            public long LastMouseUpdateTime;
            public uint AccumulatedFrames;
            public int RectsCoalesced;
            public int ProtectedContentMaskedOut;
            public int PointerX, PointerY, PointerVisible;
            public uint TotalMetadataBufferSize;
            public uint PointerShapeBufferSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DXGI_SWAP_CHAIN_DESC1
        {
            public uint Width, Height, Format;
            public int Stereo;
            public uint SampleCount, SampleQuality;
            public uint BufferUsage, BufferCount, Scaling, SwapEffect, AlphaMode, Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct D3D11_TEXTURE2D_DESC
        {
            public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality;
            public uint Usage, BindFlags, CPUAccessFlags, MiscFlags;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnQueryInterface(IntPtr self, ref Guid iid, out IntPtr obj);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint FnRelease(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnEnum(IntPtr self, uint index, out IntPtr obj);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnOutputGetDesc(IntPtr self, out DXGI_OUTPUT_DESC desc);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnDuplicateOutput(IntPtr self, IntPtr device, out IntPtr dup);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnAcquireNextFrame(IntPtr self, uint timeout, out DXGI_OUTDUPL_FRAME_INFO info, out IntPtr resource);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnReleaseFrame(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnCreateSwapChainForHwnd(IntPtr self, IntPtr device, IntPtr hwnd, ref DXGI_SWAP_CHAIN_DESC1 desc, IntPtr fullscreen, IntPtr restrict, out IntPtr swap);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnGetBuffer(IntPtr self, uint index, ref Guid iid, out IntPtr surface);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnPresent(IntPtr self, uint sync, uint flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnResizeBuffers(IntPtr self, uint count, uint width, uint height, uint format, uint flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FnCopyResource(IntPtr self, IntPtr dst, IntPtr src);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FnTextureGetDesc(IntPtr self, out D3D11_TEXTURE2D_DESC desc);

        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr levels,
            uint nLevels, uint sdkVersion, out IntPtr device, out int level, out IntPtr context);

        static Guid IID_IDXGIFactory2 = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
        static Guid IID_IDXGIOutput1 = new Guid("00cddea8-939b-4b83-a340-a685226666cc");
        static Guid IID_ID3D11Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

        const int DXGI_ERROR_NOT_FOUND = unchecked((int)0x887A0002);
        const int DXGI_ERROR_WAIT_TIMEOUT = unchecked((int)0x887A0027);
        const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87;

        static T Methode<T>(IntPtr obj, int rang) where T : class
        {
            IntPtr table = Marshal.ReadIntPtr(obj);
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, rang * IntPtr.Size), typeof(T)) as T;
        }

        static void Liberer(ref IntPtr obj)
        {
            if (obj == IntPtr.Zero) return;
            Methode<FnRelease>(obj, 2)(obj);
            obj = IntPtr.Zero;
        }

        static IntPtr Interface(IntPtr obj, Guid iid)
        {
            IntPtr r;
            return Methode<FnQueryInterface>(obj, 0)(obj, ref iid, out r) == 0 ? r : IntPtr.Zero;
        }

        // ── État ────────────────────────────────────────────────────────────────

        IntPtr fabrique, adaptateur, sortie, appareil, contexte, duplication, chaine;
        uint largeurChaine, hauteurChaine, formatChaine;
        readonly FenetreImage fenetre;
        readonly Rectangle src;
        Thread fil;
        volatile bool arret;

        RecopieDxgi(Rectangle src, FenetreImage fenetre)
        {
            this.src = src;
            this.fenetre = fenetre;
        }

        // Renvoie null si la méthode n'est pas disponible (la recopie passe alors par la loupe).
        public static RecopieDxgi Demarrer(Form proprietaire, Rectangle src, Rectangle zoneEcran)
        {
            RecopieDxgi r = null;
            try
            {
                var f = new FenetreImage(zoneEcran);
                f.Show(proprietaire);
                r = new RecopieDxgi(src, f);
                r.Preparer();
                r.fil = new Thread(r.Boucle) { IsBackground = true, Name = "Recopie DXGI" };
                r.fil.Start();
                return r;
            }
            catch (Exception ex)
            {
                Diag.Log("duplication du bureau impossible : " + ex.Message);
                if (r != null) r.Dispose();
                return null;
            }
        }

        void Preparer()
        {
            Guid iid = IID_IDXGIFactory2;
            Verifier(CreateDXGIFactory1(ref iid, out fabrique), "CreateDXGIFactory1");

            // La sortie (écran) qui correspond à l'écran source, et sa carte graphique.
            var enumAdaptateurs = Methode<FnEnum>(fabrique, 12);
            for (uint a = 0; sortie == IntPtr.Zero; a++)
            {
                IntPtr ad;
                if (enumAdaptateurs(fabrique, a, out ad) != 0) break;
                var enumSorties = Methode<FnEnum>(ad, 7);
                for (uint s = 0; ; s++)
                {
                    IntPtr so;
                    if (enumSorties(ad, s, out so) != 0) break;
                    DXGI_OUTPUT_DESC d;
                    Methode<FnOutputGetDesc>(so, 7)(so, out d);
                    Rectangle r = Rectangle.FromLTRB(d.DesktopCoordinates.Left, d.DesktopCoordinates.Top,
                                                     d.DesktopCoordinates.Right, d.DesktopCoordinates.Bottom);
                    if (r == src)
                    {
                        if (d.Rotation > 1) throw new InvalidOperationException("écran source pivoté");
                        sortie = Interface(so, IID_IDXGIOutput1);
                        Liberer(ref so);
                        adaptateur = ad;
                        ad = IntPtr.Zero;
                        Diag.Log("duplication du bureau : " + d.DeviceName + " " + r);
                        break;
                    }
                    Liberer(ref so);
                }
                Liberer(ref ad);
            }
            if (sortie == IntPtr.Zero) throw new InvalidOperationException("écran source introuvable");

            int niveau;
            Verifier(D3D11CreateDevice(adaptateur, 0 /* UNKNOWN */, IntPtr.Zero, 0x20 /* BGRA */, IntPtr.Zero, 0, 7,
                out appareil, out niveau, out contexte), "D3D11CreateDevice");

            CreerChaine((uint)src.Width, (uint)src.Height, DXGI_FORMAT_B8G8R8A8_UNORM);
            Verifier(Methode<FnDuplicateOutput>(sortie, 22)(sortie, appareil, out duplication), "DuplicateOutput");
        }

        void CreerChaine(uint largeur, uint hauteur, uint format)
        {
            var desc = new DXGI_SWAP_CHAIN_DESC1
            {
                Width = largeur, Height = hauteur, Format = format,
                SampleCount = 1,
                BufferUsage = 0x20,     // DXGI_USAGE_RENDER_TARGET_OUTPUT
                BufferCount = 2,
                Scaling = 0,            // DXGI_SCALING_STRETCH : réduite à la taille de la fenêtre
                SwapEffect = 3,         // DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL
            };
            Verifier(Methode<FnCreateSwapChainForHwnd>(fabrique, 15)(fabrique, appareil, fenetre.Handle, ref desc,
                IntPtr.Zero, IntPtr.Zero, out chaine), "CreateSwapChainForHwnd");
            largeurChaine = largeur;
            hauteurChaine = hauteur;
            formatChaine = format;
        }

        static void Verifier(int hr, string quoi)
        {
            if (hr != 0) throw new InvalidOperationException(quoi + " : erreur 0x" + hr.ToString("X8"));
        }

        // ── Fil de recopie ──────────────────────────────────────────────────────

        void Boucle()
        {
            var acquerir = Methode<FnAcquireNextFrame>(duplication, 8);
            var relacher = Methode<FnReleaseFrame>(duplication, 14);
            var copier = Methode<FnCopyResource>(contexte, 47);
            var tampon = Methode<FnGetBuffer>(chaine, 9);
            var presenter = Methode<FnPresent>(chaine, 8);
            bool premiere = true;
            int erreurs = 0;

            while (!arret)
            {
                if (duplication == IntPtr.Zero)
                {
                    // Accès perdu (écran de sécurité de Windows, changement de mode…) : on réessaie.
                    Thread.Sleep(250);
                    if (Methode<FnDuplicateOutput>(sortie, 22)(sortie, appareil, out duplication) != 0)
                    {
                        duplication = IntPtr.Zero;
                        continue;
                    }
                    acquerir = Methode<FnAcquireNextFrame>(duplication, 8);
                    relacher = Methode<FnReleaseFrame>(duplication, 14);
                    premiere = true;
                    Diag.Log("duplication du bureau rétablie");
                }

                DXGI_OUTDUPL_FRAME_INFO info;
                IntPtr ressource;
                int hr = acquerir(duplication, 200, out info, out ressource);
                if (hr == DXGI_ERROR_WAIT_TIMEOUT) continue;
                if (hr != 0)
                {
                    if (erreurs++ < 5) Diag.Log("duplication du bureau interrompue (0x" + hr.ToString("X8") + "), reprise…");
                    Liberer(ref duplication);
                    continue;
                }

                try
                {
                    // Seule la souris a bougé : l'image n'a pas changé.
                    if (info.LastPresentTime == 0 && !premiere) continue;
                    IntPtr texture = Interface(ressource, IID_ID3D11Texture2D);
                    if (texture == IntPtr.Zero) continue;
                    try
                    {
                        D3D11_TEXTURE2D_DESC d;
                        Methode<FnTextureGetDesc>(texture, 10)(texture, out d);
                        if (d.Width != largeurChaine || d.Height != hauteurChaine || d.Format != formatChaine)
                        {
                            hr = Methode<FnResizeBuffers>(chaine, 13)(chaine, 2, d.Width, d.Height, d.Format, 0);
                            if (hr != 0)
                            {
                                if (erreurs++ < 5) Diag.Log("format d'image non pris en charge : " + d.Format + " (0x" + hr.ToString("X8") + ")");
                                continue;
                            }
                            largeurChaine = d.Width;
                            hauteurChaine = d.Height;
                            formatChaine = d.Format;
                        }
                        Guid iid = IID_ID3D11Texture2D;
                        IntPtr arriere;
                        if (tampon(chaine, 0, ref iid, out arriere) != 0) continue;
                        copier(contexte, arriere, texture);
                        Liberer(ref arriere);
                    }
                    finally
                    {
                        Liberer(ref texture);
                    }
                    premiere = false;
                }
                finally
                {
                    Liberer(ref ressource);
                    relacher(duplication);
                }
                presenter(chaine, 1, 0);
            }
        }

        public void Dispose()
        {
            arret = true;
            if (fil != null && !fil.Join(2000)) Diag.Log("le fil de recopie ne s'est pas arrêté");
            if (fil == null || !fil.IsAlive)
            {
                Liberer(ref duplication);
                Liberer(ref chaine);
                Liberer(ref contexte);
                Liberer(ref appareil);
                Liberer(ref sortie);
                Liberer(ref adaptateur);
                Liberer(ref fabrique);
            }
            if (!fenetre.IsDisposed)
            {
                fenetre.Close();
                fenetre.Dispose();
            }
        }
    }

    // Fenêtre où la carte graphique affiche l'image réduite (sans surface GDI).
    internal sealed class FenetreImage : Form
    {
        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST
                           | 0x00200000; // WS_EX_NOREDIRECTIONBITMAP
                return p;
            }
        }

        public FenetreImage(Rectangle zone)
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Text = "Miroir d'écran (image)";
            Bounds = zone;
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) // WM_NCHITTEST : les clics la traversent
            {
                m.Result = new IntPtr(-1); // HTTRANSPARENT
                return;
            }
            base.WndProc(ref m);
        }
    }

    // Le pointeur de la souris sur la recopie (l'image fournie par Windows ne le contient pas).
    internal sealed class FenetreCurseur : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        struct ICONINFO { public int fIcon, xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public short bmPlanes, bmBitsPixel; public IntPtr bmBits; }

        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int cx, int cy, int step, IntPtr brush, int flags);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr obj, int size, out BITMAP bm);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        static readonly Color Cle = Color.FromArgb(0, 0, 1);

        readonly Rectangle src, image;
        IntPtr curseur;
        int pointX, pointY, largeur, hauteur;
        bool affiche;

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

        // image : où l'image est affichée, en coordonnées d'écran.
        public FenetreCurseur(Rectangle src, Rectangle image)
        {
            this.src = src;
            this.image = image;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Text = "Miroir d'écran (pointeur)";
            BackColor = Cle;
            TransparencyKey = Cle;
            Bounds = new Rectangle(image.X, image.Y, 1, 1);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        // Appelée régulièrement : suit la position et la forme du pointeur.
        public void Actualiser()
        {
            var ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) };
            bool visible = GetCursorInfo(ref ci) && (ci.flags & 1) != 0 && ci.hCursor != IntPtr.Zero
                           && src.Contains(ci.x, ci.y);
            if (!visible)
            {
                if (affiche) Native.ShowWindow(Handle, 0);
                affiche = false;
                return;
            }

            double ex = (double)image.Width / src.Width, ey = (double)image.Height / src.Height;
            if (ci.hCursor != curseur)
            {
                curseur = ci.hCursor;
                ICONINFO ii;
                int l = 32, h = 32, px = 0, py = 0;
                if (GetIconInfo(curseur, out ii))
                {
                    BITMAP bm;
                    if (GetObject(ii.hbmMask, Marshal.SizeOf(typeof(BITMAP)), out bm) != 0)
                    {
                        l = bm.bmWidth;
                        h = ii.hbmColor == IntPtr.Zero ? bm.bmHeight / 2 : bm.bmHeight;
                    }
                    px = ii.xHotspot;
                    py = ii.yHotspot;
                    if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                    if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
                }
                largeur = Math.Max(1, (int)Math.Round(l * ex));
                hauteur = Math.Max(1, (int)Math.Round(h * ey));
                pointX = (int)Math.Round(px * ex);
                pointY = (int)Math.Round(py * ey);
                Invalidate();
            }
            int x = image.X + (int)Math.Round((ci.x - src.X) * ex) - pointX;
            int y = image.Y + (int)Math.Round((ci.y - src.Y) * ey) - pointY;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, largeur, hauteur,
                Native.SWP_NOACTIVATE | (affiche ? 0u : 0x40u /* SWP_SHOWWINDOW */));
            affiche = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Cle);
            if (curseur == IntPtr.Zero) return;
            IntPtr hdc = e.Graphics.GetHdc();
            try { DrawIconEx(hdc, 0, 0, curseur, largeur, hauteur, 0, IntPtr.Zero, 3 /* DI_NORMAL */); }
            finally { e.Graphics.ReleaseHdc(hdc); }
        }
    }
}
