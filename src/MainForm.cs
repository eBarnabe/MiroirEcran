// La fenêtre des réglages, l'icône près de l'horloge, le raccourci Ctrl+Alt+M,
// le passage de Windows en « Étendre » / « Dupliquer », l'attente du 2e écran,
// le lancement avec Windows et le fichier de réglages.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MiroirEcran
{
    internal class MainForm : Form
    {
        const int HOTKEY_ID = 1;
        const string RUN_KEY = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        const string APP_NAME = "MiroirEcran";

        // Message envoyé par une deuxième instance pour rouvrir cette fenêtre.
        public static readonly uint WM_SHOWME = Native.RegisterWindowMessage("MiroirEcran_ShowMe");

        ComboBox cbSrc;
        ComboBox cbDst;
        RadioButton rbRatio;
        RadioButton rbStretch;
        CheckBox chkCursor;
        CheckBox chkClip;
        CheckBox chkAuto;
        CheckBox chkBoot;
        Button btnDup;
        Button btnStart;
        Button btnClone;
        Label lblStatus;
        NotifyIcon tray;
        Timer watchTimer;

        Screen[] screens = new Screen[0];
        MirrorForm mirror;
        bool allowShow;          // faux tant qu'on démarre caché (/tray)
        bool wantMirror;         // l'utilisateur veut la recopie : on la (re)lance dès que possible
        DateTime lastDisplayChange = DateTime.MinValue;
        DateTime lastExtendTry = DateTime.MinValue;
        bool loading = true;

        readonly string cfgPath;
        readonly Dictionary<string, string> cfg = new Dictionary<string, string>();

        public MainForm(bool startInTray)
        {
            allowShow = !startInTray;
            cfgPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiroirEcran", "config.ini");
            Text = "Miroir d'écran — résolution native sur chaque écran";
            Font = new Font("Segoe UI", 9f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.Manual;
            Icon = AppIcon.Get(32);

            // Menus
            MenuStrip menu = new MenuStrip();
            ToolStripMenuItem fichier = new ToolStripMenuItem("&Fichier");
            fichier.DropDownItems.Add("Réduire dans la zone de notification", null, delegate { Hide(); });
            fichier.DropDownItems.Add(new ToolStripSeparator());
            fichier.DropDownItems.Add("&Quitter", null, delegate { Close(); });
            ToolStripMenuItem aide = new ToolStripMenuItem("&Aide");
            aide.DropDownItems.Add(new ToolStripMenuItem("&Mode d'emploi", null,
                delegate { HelpForm.ShowGuide(this, SourceScreen()); }) { ShortcutKeys = Keys.F1 });
            aide.DropDownItems.Add("&À propos de Miroir d'écran", null, delegate { HelpForm.ShowAbout(this, SourceScreen()); });
            menu.Items.Add(fichier);
            menu.Items.Add(aide);
            MainMenuStrip = menu;
            Controls.Add(menu);

            // Réglages, de haut en bas
            int y = 36;
            Add(new Label { Text = "Écran source (celui sur lequel vous travaillez) :" }, 12, y, 456, 18);
            y += 20;
            cbSrc = Add(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 12, y, 456, 24);
            y += 34;
            Add(new Label { Text = "Écran de recopie (vidéoprojecteur, 2e écran…) :" }, 12, y, 456, 18);
            y += 20;
            cbDst = Add(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 12, y, 456, 24);
            y += 36;
            rbRatio = Add(new RadioButton { Text = "Conserver les proportions (bandes noires si besoin)", Checked = true, AutoSize = true }, 12, y, 456, 22);
            y += 24;
            rbStretch = Add(new RadioButton { Text = "Étirer sur tout l'écran de recopie", AutoSize = true }, 12, y, 456, 22);
            y += 30;
            chkCursor = Add(new CheckBox { Text = "Afficher le curseur sur la recopie", Checked = true, AutoSize = true }, 12, y, 456, 22);
            y += 24;
            chkClip = Add(new CheckBox { Text = "Bloquer la souris sur l'écran source", Checked = true, AutoSize = true }, 12, y, 456, 22);
            y += 24;
            chkAuto = Add(new CheckBox { Text = "Dupliquer automatiquement dès l'ouverture du logiciel", AutoSize = true }, 12, y, 456, 22);
            y += 24;
            chkBoot = Add(new CheckBox { Text = "Lancer avec Windows (réduit près de l'horloge)", AutoSize = true }, 12, y, 456, 22);
            y += 34;
            btnDup = Add(new Button { Text = "Dupliquer (résolution native sur chaque écran)", Font = new Font("Segoe UI", 10f, FontStyle.Bold) }, 12, y, 456, 40);
            y += 48;
            btnStart = Add(new Button { Text = "Arrêter la recopie", Enabled = false }, 12, y, 224, 32);
            btnClone = Add(new Button { Text = "Revenir au Dupliquer Windows" }, 244, y, 224, 32);
            y += 42;
            lblStatus = Add(new Label { ForeColor = Color.DarkBlue }, 12, y, 456, 38);
            y += 42;
            Add(new Label { Text = "Ctrl + Alt + M : dupliquer / arrêter     •     F1 : mode d'emploi", ForeColor = Color.Gray }, 12, y, 456, 18);
            y += 26;
            ClientSize = new Size(480, y);

            btnDup.Click += delegate { DuplicateNative(false); };
            btnStart.Click += delegate { CancelMirror(); };
            btnClone.Click += delegate { BackToWindowsClone(); };
            chkBoot.CheckedChanged += delegate { if (!loading) SetBoot(chkBoot.Checked); };
            Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };

            // Icône près de l'horloge
            tray = new NotifyIcon { Icon = AppIcon.Get(16), Text = "Miroir d'écran", Visible = true };
            ContextMenuStrip menuTray = new ContextMenuStrip();
            menuTray.Items.Add("Afficher les réglages", null, delegate { ShowFromTray(); });
            menuTray.Items.Add("Dupliquer / arrêter", null, delegate { ToggleMirror(); });
            menuTray.Items.Add("Revenir au Dupliquer Windows", null, delegate { BackToWindowsClone(); });
            menuTray.Items.Add(new ToolStripSeparator());
            menuTray.Items.Add("Mode d'emploi", null, delegate { HelpForm.ShowGuide(null, SourceScreen()); });
            menuTray.Items.Add("Quitter", null, delegate { Close(); });
            tray.ContextMenuStrip = menuTray;
            tray.DoubleClick += delegate { ShowFromTray(); };

            // Toutes les 2 s : relancer la recopie si elle est voulue mais pas active (2e écran rallumé…).
            watchTimer = new Timer { Interval = 2000 };
            watchTimer.Tick += delegate { if (wantMirror && mirror == null) TryEngage(true); };
            watchTimer.Start();

            LoadCfg();
            RefreshScreens(Get("src"), Get("dst"));
            rbStretch.Checked = Get("ratio") == "0";
            rbRatio.Checked = !rbStretch.Checked;
            if (Get("cursor") == "0") chkCursor.Checked = false;
            if (Get("clip") == "0") chkClip.Checked = false;
            chkAuto.Checked = Get("auto") == "1";
            chkBoot.Checked = IsBootEnabled();
            loading = false;
            // Ancienne inscription par la clé Run : on la remplace par une tâche planifiée (plus rapide).
            if (chkBoot.Checked && Get("boot") != "task") SetBoot(true);

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        }

        T Add<T>(T c, int x, int y, int w, int h) where T : Control
        {
            c.SetBounds(x, y, w, h);
            Controls.Add(c);
            return c;
        }

        Screen SourceScreen()
        {
            int i = cbSrc.SelectedIndex;
            if (i >= 0 && i < screens.Length) return screens[i];
            string nom = Get("src");
            foreach (Screen s in Screen.AllScreens)
                if (DevName(s) == nom) return s;
            return Screen.PrimaryScreen;
        }

        public static void CenterOn(Form f, Screen s)
        {
            Rectangle zone = s.WorkingArea;
            f.Location = new Point(zone.X + Math.Max(0, (zone.Width - f.Width) / 2),
                                   zone.Y + Math.Max(0, (zone.Height - f.Height) / 2));
        }

        // La fenêtre des réglages ne doit pas rester sur l'écran de recopie (elle y serait cachée).
        void EnsureOnSource()
        {
            if (!Visible) return;
            Screen ici = Screen.FromControl(this);
            Screen source = SourceScreen();
            if (ici.DeviceName != source.DeviceName || !ici.WorkingArea.IntersectsWith(Bounds))
                CenterOn(this, source);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CenterOn(this, SourceScreen());
        }

        // Démarrage avec /tray : la fenêtre est créée (pour le raccourci clavier) mais pas affichée.
        protected override void SetVisibleCore(bool value)
        {
            if (!allowShow)
            {
                value = false;
                if (!IsHandleCreated) CreateHandle();
            }
            base.SetVisibleCore(value);
        }

        void ShowFromTray()
        {
            allowShow = true;
            Show();
            WindowState = FormWindowState.Normal;
            CenterOn(this, SourceScreen());
            Activate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!Native.RegisterHotKey(Handle, HOTKEY_ID, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.M))
                SetStatus("Raccourci Ctrl+Alt+M indisponible (déjà utilisé par un autre logiciel).");
            BeginInvoke((MethodInvoker)delegate
            {
                UpdateButtons();
                if (chkAuto.Checked) DuplicateNative(true);
            });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID) ToggleMirror();
            else if (m.Msg == (int)WM_SHOWME) ShowFromTray();
            base.WndProc(ref m);
        }

        // « \\.\DISPLAY1 » → « DISPLAY1 »
        static string DevName(Screen s)
        {
            return s.DeviceName.Replace("\\\\.\\", "");
        }

        void RefreshScreens(string keepSrc, string keepDst)
        {
            screens = Screen.AllScreens;
            cbSrc.Items.Clear();
            cbDst.Items.Clear();
            int iSrc = -1, iDst = -1, iPrincipal = 0, iAutre = -1;
            for (int i = 0; i < screens.Length; i++)
            {
                Screen s = screens[i];
                string texte = string.Format("{0} — {1} × {2}{3}", DevName(s), s.Bounds.Width, s.Bounds.Height,
                    s.Primary ? "  (principal)" : "");
                cbSrc.Items.Add(texte);
                cbDst.Items.Add(texte);
                if (DevName(s) == keepSrc) iSrc = i;
                if (DevName(s) == keepDst) iDst = i;
                if (s.Primary) iPrincipal = i;
                else if (iAutre < 0) iAutre = i;
            }
            // Par défaut : l'écran principal recopié sur le premier autre écran.
            if (iSrc < 0) iSrc = iPrincipal;
            if (iDst < 0 || iDst == iSrc)
                iDst = (iAutre >= 0 && iAutre != iSrc) ? iAutre : (iSrc == 0 ? 1 : 0);
            if (screens.Length > 0) cbSrc.SelectedIndex = iSrc;
            if (screens.Length > 1) cbDst.SelectedIndex = iDst;

            if (screens.Length < 2)
                SetStatus(ActiveDisplays() >= 2
                    ? "Windows est en mode Dupliquer. Cliquez sur « Dupliquer » ci-dessus pour obtenir la résolution native."
                    : "Un seul écran détecté. Cliquez sur « Dupliquer » : la recopie démarrera dès que le 2e écran sera allumé.");
            else if (mirror == null && !wantMirror)
                SetStatus("Prêt. " + screens.Length + " écrans détectés.");
        }

        string SelDev(ComboBox cb)
        {
            int i = cb.SelectedIndex;
            return i < 0 || i >= screens.Length ? "" : DevName(screens[i]);
        }

        // Écran branché, débranché, rallumé ou résolution changée : on arrête la recopie,
        // le minuteur la relance (si elle est voulue) une fois l'affichage stabilisé.
        void OnDisplayChanged(object sender, EventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new EventHandler(OnDisplayChanged), sender, e);
                return;
            }
            lastDisplayChange = DateTime.Now;
            Diag.Log("affichage modifié : " + string.Join(" ; ", Array.ConvertAll(Screen.AllScreens, s => DevName(s) + " " + s.Bounds)));
            string keepSrc = screens.Length >= 2 ? SelDev(cbSrc) : Get("src");
            string keepDst = screens.Length >= 2 ? SelDev(cbDst) : Get("dst");
            StopMirror();
            RefreshScreens(keepSrc, keepDst);
            if (wantMirror) SetStatus("Affichage modifié, reprise de la recopie…");
        }

        // Nombre d'écrans allumés, même quand Windows les montre comme un seul (mode Dupliquer).
        static int ActiveDisplays()
        {
            try
            {
                uint chemins, modes;
                if (Native.GetDisplayConfigBufferSizes(Native.QDC_ONLY_ACTIVE_PATHS, out chemins, out modes) == 0)
                    return (int)chemins;
            }
            catch { }
            return Screen.AllScreens.Length;
        }

        bool SetTopology(uint topo, string nom)
        {
            int code = Native.SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, Native.SDC_APPLY | topo);
            if (code != 0) SetStatus("Impossible de passer en mode « " + nom + " » (code " + code + "). Utilisez Win + P.");
            return code == 0;
        }

        void DuplicateNative(bool silent)
        {
            wantMirror = true;
            lastExtendTry = DateTime.MinValue;
            UpdateButtons();
            TryEngage(silent);
        }

        void TryEngage(bool silent)
        {
            if (!wantMirror || mirror != null || (DateTime.Now - lastDisplayChange).TotalMilliseconds < 1500) return;
            if (Screen.AllScreens.Length >= 2)
            {
                StartMirror(silent);
            }
            else if (ActiveDisplays() >= 2)
            {
                // Windows est en Dupliquer : passer en Étendre (au plus une fois toutes les 8 s).
                if ((DateTime.Now - lastExtendTry).TotalSeconds >= 8)
                {
                    lastExtendTry = DateTime.Now;
                    SetStatus("Passage en mode Étendre…");
                    Diag.Log("passage en mode Étendre");
                    SetTopology(Native.SDC_TOPOLOGY_EXTEND, "Étendre");
                }
            }
            else
            {
                SetStatus("En attente du 2e écran… La recopie démarrera dès qu'il sera allumé.");
                UpdateButtons();
            }
        }

        void CancelMirror()
        {
            wantMirror = false;
            StopMirror();
            SetStatus("Recopie arrêtée.");
        }

        void BackToWindowsClone()
        {
            wantMirror = false;
            StopMirror();
            if (SetTopology(Native.SDC_TOPOLOGY_CLONE, "Dupliquer")) SetStatus("Retour au mode Dupliquer de Windows.");
        }

        void ToggleMirror()
        {
            if (wantMirror) CancelMirror();
            else DuplicateNative(false);
        }

        void StartMirror(bool silent)
        {
            if (mirror != null) return;
            if (screens.Length != Screen.AllScreens.Length) RefreshScreens(Get("src"), Get("dst"));
            int iSrc = cbSrc.SelectedIndex;
            int iDst = cbDst.SelectedIndex;
            string erreur = null;
            if (screens.Length < 2) erreur = "Un seul écran détecté.";
            else if (iSrc < 0 || iDst < 0) erreur = "Choisissez l'écran source et l'écran de recopie.";
            else if (iSrc == iDst) erreur = "L'écran source et l'écran de recopie doivent être différents.";
            if (erreur != null)
            {
                SetStatus(erreur);
                if (!silent) MessageBox.Show(this, erreur, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Rectangle source = screens[iSrc].Bounds;
            Rectangle recopie = screens[iDst].Bounds;
            Diag.Log("recopie démarrée : " + DevName(screens[iSrc]) + " " + source + " → " + DevName(screens[iDst]) + " " + recopie);
            mirror = new MirrorForm(source, recopie, rbRatio.Checked, chkCursor.Checked, chkClip.Checked);
            mirror.Show();
            if (mirror.Failed)
            {
                wantMirror = false;
                StopMirror();
                SetStatus("Échec de l'initialisation de la loupe Windows (Magnification).");
                return;
            }
            UpdateButtons();
            EnsureOnSource();
            SetStatus(string.Format("Recopie active : {0} ({1}×{2}) → {3} ({4}×{5}).",
                DevName(screens[iSrc]), source.Width, source.Height, DevName(screens[iDst]), recopie.Width, recopie.Height));
            SaveCfg();
        }

        void StopMirror()
        {
            if (mirror != null)
            {
                Diag.Log("recopie arrêtée");
                mirror.Close();
                mirror.Dispose();
                mirror = null;
            }
            Native.ClipCursor(IntPtr.Zero);
            UpdateButtons();
        }

        void UpdateButtons()
        {
            btnDup.Enabled = !wantMirror;
            btnStart.Enabled = wantMirror;
            btnStart.Text = wantMirror && mirror == null ? "Annuler l'attente" : "Arrêter la recopie";
            tray.Text = mirror != null ? "Miroir d'écran — recopie active"
                      : wantMirror ? "Miroir d'écran — en attente du 2e écran"
                      : "Miroir d'écran";
        }

        void SetStatus(string s)
        {
            lblStatus.Text = s;
        }

        // ── Lancement avec Windows ──────────────────────────────────────────────
        // De préférence une tâche planifiée « à l'ouverture de session » (démarre vite) ;
        // sinon la clé Run du registre (Windows peut la retarder).

        bool IsBootEnabled()
        {
            if (Get("boot") == "task") return true;
            using (RegistryKey cle = Registry.CurrentUser.OpenSubKey(RUN_KEY))
                return cle != null && cle.GetValue(APP_NAME) != null;
        }

        static int RunSchtasks(string args)
        {
            try
            {
                var info = new ProcessStartInfo("schtasks.exe", args) { CreateNoWindow = true, UseShellExecute = false };
                using (Process p = Process.Start(info))
                {
                    p.WaitForExit(10000);
                    return p.HasExited ? p.ExitCode : -1;
                }
            }
            catch
            {
                return -1;
            }
        }

        static string Xml(string s)
        {
            return SecurityElement.Escape(s);
        }

        bool CreateLogonTask()
        {
            string utilisateur = Environment.UserDomainName + "\\" + Environment.UserName;
            string exe = Application.ExecutablePath;
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                " <RegistrationInfo><Description>Miroir d'écran : recopie en résolution native</Description></RegistrationInfo>\r\n" +
                " <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + Xml(utilisateur) + "</UserId></LogonTrigger></Triggers>\r\n" +
                " <Principals><Principal id=\"Author\"><UserId>" + Xml(utilisateur) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\r\n" +
                " <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority><Enabled>true</Enabled></Settings>\r\n" +
                " <Actions Context=\"Author\"><Exec><Command>" + Xml(exe) + "</Command><Arguments>/tray</Arguments><WorkingDirectory>" + Xml(Path.GetDirectoryName(exe)) + "</WorkingDirectory></Exec></Actions>\r\n" +
                "</Task>\r\n";
            string fichier = Path.Combine(Path.GetTempPath(), "MiroirEcran_task.xml");
            try
            {
                File.WriteAllText(fichier, xml, Encoding.Unicode);
                return RunSchtasks("/create /tn \"MiroirEcran\" /xml \"" + fichier + "\" /f") == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                try { File.Delete(fichier); } catch { }
            }
        }

        void SetBoot(bool on)
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                using (RegistryKey cle = Registry.CurrentUser.CreateSubKey(RUN_KEY))
                {
                    cle.DeleteValue(APP_NAME, false);
                    RunSchtasks("/delete /tn \"MiroirEcran\" /f");
                    cfg["boot"] = "";
                    if (on)
                    {
                        if (CreateLogonTask())
                        {
                            cfg["boot"] = "task";
                            SetStatus("Lancement avec Windows activé (démarrage rapide à l'ouverture de session).");
                        }
                        else
                        {
                            cle.SetValue(APP_NAME, "\"" + Application.ExecutablePath + "\" /tray");
                            cfg["boot"] = "run";
                            SetStatus("Lancement avec Windows activé (Windows peut le retarder de quelques secondes).");
                        }
                    }
                    else
                    {
                        SetStatus("Lancement avec Windows désactivé.");
                    }
                }
                SaveCfg();
            }
            catch (Exception ex)
            {
                SetStatus("Réglage impossible : " + ex.Message);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        // ── Réglages : %APPDATA%\MiroirEcran\config.ini (lignes « clé=valeur ») ──

        string Get(string key)
        {
            string valeur;
            return cfg.TryGetValue(key, out valeur) ? valeur : "";
        }

        void LoadCfg()
        {
            try
            {
                if (!File.Exists(cfgPath)) return;
                foreach (string ligne in File.ReadAllLines(cfgPath))
                {
                    int i = ligne.IndexOf('=');
                    if (i > 0) cfg[ligne.Substring(0, i).Trim()] = ligne.Substring(i + 1).Trim();
                }
            }
            catch { }
        }

        void SaveCfg()
        {
            try
            {
                if (screens.Length >= 2)
                {
                    cfg["src"] = SelDev(cbSrc);
                    cfg["dst"] = SelDev(cbDst);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(cfgPath));
                File.WriteAllLines(cfgPath, new[]
                {
                    "src=" + Get("src"),
                    "dst=" + Get("dst"),
                    "ratio=" + (rbRatio.Checked ? "1" : "0"),
                    "cursor=" + (chkCursor.Checked ? "1" : "0"),
                    "clip=" + (chkClip.Checked ? "1" : "0"),
                    "auto=" + (chkAuto.Checked ? "1" : "0"),
                    "boot=" + Get("boot")
                });
            }
            catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SaveCfg();
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            Native.UnregisterHotKey(Handle, HOTKEY_ID);
            watchTimer.Stop();
            wantMirror = false;
            StopMirror();
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }
    }
}
